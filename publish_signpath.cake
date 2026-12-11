#load "./build-runtime.cake"

var target = Argument("target", "BuildAndZip");
var configuration = Argument("configuration", "Release");

// Paths

var repoDir = GitHubActions.IsRunningOnGitHubActions
    ? GitHubActions.Environment.Workflow.Workspace.FullPath
    : System.Environment.CurrentDirectory;

var project = System.IO.Path.Combine(repoDir, "src", "Snap.Hutao.Remastered", "Snap.Hutao.Remastered", "Snap.Hutao.Remastered.csproj");
var manifest = System.IO.Path.Combine(repoDir, "src", "Snap.Hutao.Remastered", "Snap.Hutao.Remastered", "Package.appxmanifest");

var targetFramework = XmlPeek(project, "/Project/PropertyGroup/TargetFramework/text()").Trim();
var runtimeIdentifier = XmlPeek(project, "/Project/PropertyGroup/RuntimeIdentifier/text()").Trim();
var binPath = System.IO.Path.Combine(repoDir, "src", "Snap.Hutao.Remastered", "Snap.Hutao.Remastered", "bin", "x64", configuration, targetFramework, runtimeIdentifier, publishFolder);
var outputPath = System.IO.Path.Combine(repoDir, "src", "output");

// Version: read from Package.appxmanifest
var version = XmlPeek(manifest, "appx:Package/appx:Identity/@Version", new XmlPeekSettings
{
    Namespaces = new Dictionary<string, string> { { "appx", "http://schemas.microsoft.com/appx/manifest/foundation/windows10" } }
});

Information($"Version: {version}");

if (GitHubActions.IsRunningOnGitHubActions)
{
    GitHubActions.Commands.SetOutputParameter("version", version);
}

// The MSIX Identity Publisher must match the signing certificate subject. The
// loose ZIP and Setup.exe do not carry it.
var signingPolicy = Argument("signingPolicy", "release-signing");
var signPathPublisher = signingPolicy == "test-signing"
    // SignPath test certificate "Test certificate 2026" for Snap.Hutao.Remastered [OSS].
    ? "CN=Test certificate for 'Snap.Hutao.Remastered [OSS]'"
    : "CN=SignPath Foundation, O=SignPath Foundation, L=Lewes, S=Delaware, C=US";
Information($"Signing policy: {signingPolicy}");

// Windows SDK

var winsdkRegistry = new WindowsRegistry().LocalMachine.OpenKey(@"SOFTWARE\Microsoft\Windows Kits\Installed Roots");
var winsdkVersion = winsdkRegistry.GetSubKeyNames().MaxBy(key => int.Parse(key.Split(".")[2]));
var winsdkPath = (string)winsdkRegistry.GetValue("KitsRoot10");
var winsdkBinPath = System.IO.Path.Combine(winsdkPath, "bin", winsdkVersion, "x64");
Information($"Windows SDK: {winsdkPath}");

var zipPath = System.IO.Path.Combine(outputPath, $"Snap.Hutao.Remastered-{version}-unsigned.zip");
var msixZipPath = System.IO.Path.Combine(outputPath, $"Snap.Hutao.Remastered-{version}-unsigned-msix.zip");

// ============================================================
// BuildAndZip (default target): build project and zip loose files
// ============================================================

Task("BuildAndZip")
    .IsDependentOn("Build binary package")
    .IsDependentOn("Copy files")
    .IsDependentOn("Remove unused files")
    .IsDependentOn("Zip loose files");

Task("Generate AppxManifest")
    .Does(() =>
{
    var content = System.IO.File.ReadAllText(manifest);
    content = System.Text.RegularExpressions.Regex.Replace(
        content,
        "  Publisher=\"([^\"]*)\"",
        $"  Publisher=\"{signPathPublisher}\"");
    System.IO.File.WriteAllText(manifest, content);
    Information($"SignPath MSIX Publisher: {signPathPublisher}");
});

Task("Build binary package")
    .IsDependentOn("Generate AppxManifest")
    .Does(() =>
{
    Information("Building...");

    var settings = new DotNetPublishSettings
    {
        Configuration = configuration,
        Runtime = runtimeIdentifier,
        OutputDirectory = binPath
    };

    settings.MSBuildSettings = new DotNetMSBuildSettings
    {
        ArgumentCustomization = args => withRuntimeProperties(args)
                                            .Append("/p:UapAppxPackageBuildMode=SideloadOnly")
                                            .Append("/p:AppxPackageSigningEnabled=false")
                                            .Append("/p:AppxBundle=Never")
                                            .Append("/p:AppxPackageOutput=" + outputPath)
    };

    DotNetPublish(project, settings);
});

Task("Copy files")
    .IsDependentOn("Build binary package")
    .Does(() =>
{
    CopyFileToDirectory(System.IO.Path.Combine(System.IO.Path.GetDirectoryName(binPath), "AppxManifest.xml"), binPath);
    CopyDirectory(
        System.IO.Path.Combine(repoDir, "src", "Snap.Hutao.Remastered", "Snap.Hutao.Remastered", "Assets"),
        System.IO.Path.Combine(binPath, "Assets"));

    CopyDirectory(
        System.IO.Path.Combine(repoDir, "src", "Snap.Hutao.Remastered", "Snap.Hutao.Remastered", "Resource"),
        System.IO.Path.Combine(binPath, "Resource"));

    Information("Assets and resource copied.");
});

Task("Remove unused files")
    .IsDependentOn("Build binary package")
    .Does(() =>
{
    var files = new[]
    {
        System.IO.Path.Combine(binPath, "App.xbf"),
        System.IO.Path.Combine(binPath, "Snap.Hutao.Remastered.build.appxrecipe"),
        System.IO.Path.Combine(binPath, "onnxruntime.dll"),
    };

    foreach (var file in files.Where(file => !publishAot || System.IO.Path.GetFileName(file) != "App.xbf"))
    {
        if (System.IO.File.Exists(file))
        {
            System.IO.File.Delete(file);
        }
    }
    separateNativeAotSymbols(repoDir, binPath);
    verifyPublishRuntime(repoDir, binPath);
});

Task("Zip loose files")
    .IsDependentOn("Build binary package")
    .IsDependentOn("Copy files")
    .IsDependentOn("Remove unused files")
    .Does(() =>
{
    if (!System.IO.Directory.Exists(outputPath))
    {
        System.IO.Directory.CreateDirectory(outputPath);
    }

    if (System.IO.File.Exists(zipPath))
    {
        System.IO.File.Delete(zipPath);
    }
 System.IO.Compression.ZipFile.CreateFromDirectory(binPath, zipPath, System.IO.Compression.CompressionLevel.Optimal, false);
    Information($"Unsigned zip: {zipPath}");

    if (GitHubActions.IsRunningOnGitHubActions)
    {
        GitHubActions.Commands.SetOutputParameter("zip-path", zipPath);
    }
});

// ============================================================
// PackageFromSigned: extract signed zip, build installer + MSIX
// ============================================================

var signedZipDir = Argument<string>("signedZipDir", null);

Task("PackageFromSigned")
    .IsDependentOn("Extract signed zip")
    .IsDependentOn("Prepare installer output")
    .IsDependentOn("Compile installer")
    .IsDependentOn("Build MSIX")
    .IsDependentOn("Zip MSIX")
    .IsDependentOn("Validate MSIX");

Task("Extract signed zip")
    .Does(() =>
{
    if (string.IsNullOrEmpty(signedZipDir))
    {
        throw new Exception("--signedZipDir argument is required for PackageFromSigned target");
    }

    var signedZip = System.IO.Directory.GetFiles(signedZipDir, "*.zip").FirstOrDefault();
    if (signedZip == null)
    {
        throw new Exception($"No signed zip found in: {signedZipDir}");
    }

    Information($"Extracting signed zip: {signedZip}");

    if (System.IO.Directory.Exists(binPath))
    {
        System.IO.Directory.Delete(binPath, true);
    }

    System.IO.Compression.ZipFile.ExtractToDirectory(signedZip, binPath);
    Information($"Extracted to: {binPath}");
    verifyPublishRuntime(repoDir, binPath);
});

Task("Prepare installer output")
    .IsDependentOn("Extract signed zip")
    .Does(() =>
{
    var publishDir = System.IO.Path.Combine(repoDir, "Installer", "Publish");
    if (System.IO.Directory.Exists(publishDir))
    {
        System.IO.Directory.Delete(publishDir, true);
    }

    System.IO.Directory.CreateDirectory(publishDir);
    CopyDirectory(binPath, publishDir);
    Information("Installer publish directory prepared.");
});

Task("Compile installer")
    .IsDependentOn("Prepare installer output")
    .Does(() =>
{
    var iscc = Context.Tools.Resolve("iscc.exe")?.FullPath;
    if (string.IsNullOrEmpty(iscc))
    {
        var pf = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86);
        iscc = System.IO.Directory.GetDirectories(pf, "Inno Setup*")
            .Select(d => System.IO.Path.Combine(d, "iscc.exe"))
            .FirstOrDefault(System.IO.File.Exists);
    }

    if (string.IsNullOrEmpty(iscc)) { throw new Exception("Inno Setup not found"); }

    var iss = System.IO.Path.Combine(repoDir, "Installer", "installer.iss");
    var p = StartProcess(iscc, new ProcessSettings { Arguments = $"/dMyAppVersion=\"{version}\" \"{iss}\"", WorkingDirectory = repoDir });

    if (p != 0) { throw new InvalidOperationException($"Inno Setup failed ({p})"); }
    if (System.IO.File.Exists(System.IO.Path.Combine(repoDir, "Installer", "Publish", "BundledImages", "manifest.json")))
    {
        p = StartProcess(iscc, new ProcessSettings { Arguments = $"/dIncludeBundledImages=1 /dMyAppVersion=\"{version}\" \"{iss}\"", WorkingDirectory = repoDir });
        if (p != 0) { throw new InvalidOperationException($"Cache installer failed ({p})"); }
    }
    Information("Installer compiled.");

    if (GitHubActions.IsRunningOnGitHubActions)
    {
        var installerDir = System.IO.Path.Combine(repoDir, "publish");
        var installer = System.IO.Directory.GetFiles(installerDir, "Snap.Hutao.Remastered-*.exe").FirstOrDefault();
        if (installer != null)
        {
            GitHubActions.Commands.SetOutputParameter("installer-path", System.IO.Path.Combine(installerDir, "Snap.Hutao.Remastered-*.exe"));
        }
    }
});

Task("Build MSIX")
    .IsDependentOn("Extract signed zip")
    .Does(() =>
{
    var makeappx = System.IO.Path.Combine(winsdkBinPath, "makeappx.exe");
    var msix = System.IO.Path.Combine(outputPath, $"Snap.Hutao.Remastered-{version}.msix");
    var p = StartProcess(makeappx, new ProcessSettings { Arguments = $"pack /d \"{binPath}\" /p \"{msix}\"" });

    if (p != 0) { throw new InvalidOperationException($"MSIX build failed ({p})"); }
    Information($"MSIX: {msix}");

    if (GitHubActions.IsRunningOnGitHubActions)
    {
        GitHubActions.Commands.SetOutputParameter("msix-path", msix);
    }
});

// SignPath's `msix` artifact configuration is rooted at <zip-file>, so the MSIX
// is submitted inside a ZIP and SignPath deep-signs the package and its PE files.
Task("Zip MSIX")
    .IsDependentOn("Build MSIX")
    .Does(() =>
{
    var msix = System.IO.Path.Combine(outputPath, $"Snap.Hutao.Remastered-{version}.msix");
    if (System.IO.File.Exists(msixZipPath))
    {
        System.IO.File.Delete(msixZipPath);
    }

    using (var archive = System.IO.Compression.ZipFile.Open(msixZipPath, System.IO.Compression.ZipArchiveMode.Create))
    {
        var entry = archive.CreateEntry(System.IO.Path.GetFileName(msix));
        using (var entryStream = entry.Open())
        using (var fileStream = System.IO.File.OpenRead(msix))
        {
            fileStream.CopyTo(entryStream);
        }
    }

    Information($"MSIX archive for SignPath: {msixZipPath}");

    if (GitHubActions.IsRunningOnGitHubActions)
    {
        GitHubActions.Commands.SetOutputParameter("msix-zip-path", msixZipPath);
    }
});

Task("Validate MSIX")
    .IsDependentOn("Build MSIX")
    .Does(() =>
{
    var packageManifest = new System.Xml.XmlDocument();
    packageManifest.Load(System.IO.Path.Combine(binPath, "AppxManifest.xml"));
    var packagePublisher = packageManifest.DocumentElement.SelectSingleNode("*[local-name()='Identity']").Attributes["Publisher"].Value;
    if (!string.Equals(packagePublisher, signPathPublisher, System.StringComparison.Ordinal))
    {
        throw new InvalidOperationException($"MSIX Publisher '{packagePublisher}' does not match SignPath's signing certificate '{signPathPublisher}'.");
    }
    Information("MSIX Publisher matches SignPath's signing certificate; the package is signed by SignPath after packaging.");
});

RunTarget(target);
