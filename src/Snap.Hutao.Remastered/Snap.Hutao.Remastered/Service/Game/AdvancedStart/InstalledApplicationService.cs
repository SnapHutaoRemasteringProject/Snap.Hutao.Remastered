// Copyright (c) Millennium-Science-Technology-R-D-Inst. All rights reserved.
// Licensed under the MIT license.

using Microsoft.Win32;
using Snap.Hutao.Remastered.Service.Game.AdvancedStart.Model;
using System.Collections.Immutable;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;
using System.Xml.Linq;
using Windows.ApplicationModel.Core;
using Windows.Management.Deployment;
using Windows.Storage.Streams;
using WindowsPackage = Windows.ApplicationModel.Package;

namespace Snap.Hutao.Remastered.Service.Game.AdvancedStart;

[Service(ServiceLifetime.Singleton, typeof(IInstalledApplicationService))]
public sealed partial class InstalledApplicationService : IInstalledApplicationService
{
    private readonly ITaskContext taskContext;
    private readonly ILogger<InstalledApplicationService> logger;

    private Task<ImmutableArray<InstalledApplication>>? cachedApplicationsTask;

    [GeneratedConstructor]
    public partial InstalledApplicationService(IServiceProvider serviceProvider);

    public ValueTask<ImmutableArray<InstalledApplication>> GetInstalledApplicationsAsync()
    {
        Task<ImmutableArray<InstalledApplication>> task = cachedApplicationsTask ??= LoadInstalledApplicationsAsync();
        return new(task);
    }

    private async Task<ImmutableArray<InstalledApplication>> LoadInstalledApplicationsAsync()
    {
        try
        {
            await taskContext.SwitchToBackgroundAsync();

            List<InstalledApplication> applications = [];
            HashSet<string> seenLaunchTargets = new(StringComparer.OrdinalIgnoreCase);

            int packagedApplicationCount = applications.Count;
            if (!await CollectPackagedApplicationsAsync(applications, seenLaunchTargets).ConfigureAwait(false)
                || applications.Count == packagedApplicationCount)
            {
                CollectPackagedApplicationsFromRepository(applications, seenLaunchTargets);
            }

            CollectStartMenuApplications(applications, seenLaunchTargets);

            return
            [
                .. applications
                    .OrderBy(static application => application.Name, StringComparer.CurrentCultureIgnoreCase)
                    .ThenBy(static application => application.LaunchTarget, StringComparer.OrdinalIgnoreCase)
            ];
        }
        catch
        {
            cachedApplicationsTask = null;
            throw;
        }
    }

    private async Task<bool> CollectPackagedApplicationsAsync(List<InstalledApplication> applications, HashSet<string> seenLaunchTargets)
    {
        try
        {
            PackageManager packageManager = new();
            foreach (WindowsPackage package in packageManager.FindPackagesForUser(string.Empty))
            {
                try
                {
                    if (package.IsFramework)
                    {
                        continue;
                    }

                    IReadOnlyList<AppListEntry> entries = await package.GetAppListEntriesAsync();
                    foreach (AppListEntry entry in entries)
                    {
                        string appUserModelId = entry.AppUserModelId;
                        if (string.IsNullOrWhiteSpace(appUserModelId))
                        {
                            continue;
                        }

                        string launchTarget = AdvancedStartProgramTarget.CreatePackagedApplication(appUserModelId);
                        if (!seenLaunchTargets.Add(launchTarget))
                        {
                            continue;
                        }

                        byte[]? iconData = await GetPackagedApplicationIconAsync(entry);
                        applications.Add(new(GetPackagedApplicationDisplayName(package, entry), launchTarget, InstalledApplicationKind.PackagedApplication, iconData));
                    }
                }
                catch (Exception ex) when (ex is not OutOfMemoryException)
                {
                    logger.LogDebug(ex, "Failed to inspect package {PackageName}", package.Id.Name);
                }
            }

            return true;
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            logger.LogWarning(ex, "Failed to enumerate packaged applications for the current user; falling back to the package repository");
            return false;
        }
    }

    private string GetPackagedApplicationDisplayName(WindowsPackage package, AppListEntry entry)
    {
        try
        {
            string displayName = entry.DisplayInfo.DisplayName;
            if (!string.IsNullOrWhiteSpace(displayName))
            {
                return displayName;
            }
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            // Some packages do not have a resolvable display name resource.
            logger.LogDebug(ex, "Failed to read the display name for package {PackageName}", package.Id.Name);
        }

        return package.Id.Name;
    }

    private async Task<byte[]?> GetPackagedApplicationIconAsync(AppListEntry entry)
    {
        try
        {
            RandomAccessStreamReference logo = entry.DisplayInfo.GetLogo(new Windows.Foundation.Size(32, 32));
            using IRandomAccessStreamWithContentType stream = await logo.OpenReadAsync();
            return NormalizePackageIcon(await ReadStreamBytesAsync(stream));
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            logger.LogDebug(ex, "Failed to read the logo for app {AppUserModelId}", entry.AppUserModelId);
            return null;
        }
    }

    private static async Task<byte[]?> ReadStreamBytesAsync(IRandomAccessStreamWithContentType stream)
    {
        const ulong MaxIconSize = 4 * 1024 * 1024;
        if (stream.Size == 0 || stream.Size > MaxIconSize)
        {
            return null;
        }

        byte[] bytes = new byte[(int)stream.Size];
        using DataReader reader = new(stream.GetInputStreamAt(0));
        uint loaded = await reader.LoadAsync((uint)bytes.Length);
        if (loaded != bytes.Length)
        {
            return null;
        }

        reader.ReadBytes(bytes);
        return bytes;
    }

    private byte[]? TryReadPackageLogo(string packageRoot, XElement visualElements, XElement? properties, XNamespace ns)
    {
        const long MaxIconSize = 4 * 1024 * 1024;
        string?[] candidates =
        [
            visualElements.Attribute("Square44x44Logo")?.Value,
            visualElements.Attribute("Square150x150Logo")?.Value,
            properties?.Element(ns + "Logo")?.Value,
        ];

        foreach (string? candidate in candidates)
        {
            if (string.IsNullOrWhiteSpace(candidate))
            {
                continue;
            }

            try
            {
                string relativePath = candidate.Replace('\\', Path.DirectorySeparatorChar).Replace('/', Path.DirectorySeparatorChar);
                string logoPath = Path.Combine(packageRoot, relativePath);
                if (!File.Exists(logoPath))
                {
                    continue;
                }

                FileInfo fileInfo = new(logoPath);
                if (fileInfo.Length == 0 || fileInfo.Length > MaxIconSize)
                {
                    continue;
                }

                return NormalizePackageIcon(File.ReadAllBytes(logoPath));
            }
            catch (Exception ex) when (ex is not OutOfMemoryException)
            {
                logger.LogDebug(ex, "Failed to read package logo {LogoPath}", candidate);
            }
        }

        return null;
    }

    private unsafe byte[]? TryExtractShellIcon(string path)
    {
        SHFILEINFO info = default;
        fixed (char* pPath = path)
        {
            nint result = SHGetFileInfo(pPath, 0, &info, (uint)sizeof(SHFILEINFO), SHGFI_ICON | SHGFI_LARGEICON);
            if (result == nint.Zero || info.hIcon == nint.Zero)
            {
                return null;
            }
        }

        try
        {
            using Icon icon = Icon.FromHandle(info.hIcon);
            using Bitmap bitmap = icon.ToBitmap();
            using MemoryStream stream = new();
            bitmap.Save(stream, ImageFormat.Png);
            return stream.ToArray();
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            logger.LogDebug(ex, "Failed to extract the shell icon for {Path}", path);
            return null;
        }
        finally
        {
            _ = DestroyIcon(info.hIcon);
        }
    }

    private byte[]? NormalizePackageIcon(byte[]? logo)
    {
        if (logo is null || logo.Length == 0)
        {
            return null;
        }

        const int TargetSize = 64;
        const int Padding = 4;
        const int ContentSize = TargetSize - (Padding * 2);

        try
        {
            using MemoryStream input = new(logo, writable: false);
            using Bitmap source = new(input);
            using Bitmap argb = new(source.Width, source.Height, PixelFormat.Format32bppArgb);
            using (Graphics graphics = Graphics.FromImage(argb))
            {
                graphics.CompositingMode = CompositingMode.SourceCopy;
                graphics.DrawImage(source, new Rectangle(0, 0, source.Width, source.Height));
            }

            Rectangle bounds = FindOpaqueBounds(argb);
            if (bounds.Width <= 0 || bounds.Height <= 0)
            {
                return logo;
            }

            double scale = Math.Min((double)ContentSize / bounds.Width, (double)ContentSize / bounds.Height);
            int width = Math.Max(1, (int)Math.Round(bounds.Width * scale));
            int height = Math.Max(1, (int)Math.Round(bounds.Height * scale));
            int x = (TargetSize - width) / 2;
            int y = (TargetSize - height) / 2;

            using Bitmap result = new(TargetSize, TargetSize, PixelFormat.Format32bppArgb);
            using (Graphics graphics = Graphics.FromImage(result))
            {
                graphics.Clear(Color.Transparent);
                graphics.InterpolationMode = InterpolationMode.HighQualityBicubic;
                graphics.PixelOffsetMode = PixelOffsetMode.HighQuality;
                graphics.SmoothingMode = SmoothingMode.HighQuality;
                graphics.DrawImage(argb, new Rectangle(x, y, width, height), bounds, GraphicsUnit.Pixel);
            }

            using MemoryStream output = new();
            result.Save(output, ImageFormat.Png);
            return output.ToArray();
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            logger.LogDebug(ex, "Failed to normalize a packaged application logo");
            return logo;
        }
    }

    private static unsafe Rectangle FindOpaqueBounds(Bitmap bitmap)
    {
        const int AlphaThreshold = 8;
        BitmapData data = bitmap.LockBits(new Rectangle(0, 0, bitmap.Width, bitmap.Height), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
        try
        {
            int minX = bitmap.Width;
            int minY = bitmap.Height;
            int maxX = -1;
            int maxY = -1;
            for (int y = 0; y < bitmap.Height; y++)
            {
                int* row = (int*)((byte*)data.Scan0 + (y * data.Stride));
                for (int x = 0; x < bitmap.Width; x++)
                {
                    int alpha = (row[x] >> 24) & 0xFF;
                    if (alpha <= AlphaThreshold)
                    {
                        continue;
                    }

                    if (x < minX)
                    {
                        minX = x;
                    }

                    if (x > maxX)
                    {
                        maxX = x;
                    }

                    if (y < minY)
                    {
                        minY = y;
                    }

                    if (y > maxY)
                    {
                        maxY = y;
                    }
                }
            }

            return maxX < 0 ? Rectangle.Empty : Rectangle.FromLTRB(minX, minY, maxX + 1, maxY + 1);
        }
        finally
        {
            bitmap.UnlockBits(data);
        }
    }

    private void CollectPackagedApplicationsFromRepository(List<InstalledApplication> applications, HashSet<string> seenLaunchTargets)
    {
        const string RepositoryPath = @"Software\Classes\Local Settings\Software\Microsoft\Windows\CurrentVersion\AppModel\Repository\Packages";

        try
        {
            using RegistryKey? repository = Registry.CurrentUser.OpenSubKey(RepositoryPath);
            if (repository is null)
            {
                return;
            }

            foreach (string packageKeyName in repository.GetSubKeyNames())
            {
                try
                {
                    using RegistryKey? packageKey = repository.OpenSubKey(packageKeyName);
                    if (packageKey is null)
                    {
                        continue;
                    }

                    string? packageRoot = packageKey.GetValue("PackageRootFolder") as string;
                    if (string.IsNullOrWhiteSpace(packageRoot))
                    {
                        continue;
                    }

                    string manifestPath = Path.Combine(packageRoot, "AppxManifest.xml");
                    if (!File.Exists(manifestPath))
                    {
                        continue;
                    }

                    string packageFullName = packageKey.GetValue("PackageID") as string ?? packageKeyName;
                    string? repositoryDisplayName = packageKey.GetValue("DisplayName") as string;
                    XDocument manifest = XDocument.Load(manifestPath);

                    XNamespace ns = "http://schemas.microsoft.com/appx/manifest/foundation/windows10";
                    XNamespace uap = "http://schemas.microsoft.com/appx/manifest/uap/windows10";
                    XElement? root = manifest.Root;
                    XElement? properties = root?.Element(ns + "Properties");
                    if (string.Equals(properties?.Element(ns + "Framework")?.Value, "true", StringComparison.OrdinalIgnoreCase)
                        || string.Equals(properties?.Element(ns + "ResourcePackage")?.Value, "true", StringComparison.OrdinalIgnoreCase))
                    {
                        continue;
                    }

                    XElement? identity = root?.Element(ns + "Identity");
                    string? identityName = identity?.Attribute("Name")?.Value;
                    string packageName = identityName ?? GetPackageName(packageFullName);
                    string familyName = GetPackageFamilyName(packageFullName, packageName);
                    string? packageVisualName = properties?.Element(ns + "DisplayName")?.Value ?? repositoryDisplayName;

                    XElement? applicationsElement = root?.Element(ns + "Applications");
                    if (applicationsElement is null)
                    {
                        continue;
                    }

                    foreach (XElement application in applicationsElement.Elements(ns + "Application"))
                    {
                        string? applicationId = application.Attribute("Id")?.Value;
                        if (string.IsNullOrWhiteSpace(applicationId))
                        {
                            continue;
                        }

                        XElement? visualElements = application.Element(uap + "VisualElements");
                        if (visualElements is null
                            || string.Equals(visualElements.Attribute("AppListEntry")?.Value, "none", StringComparison.OrdinalIgnoreCase))
                        {
                            continue;
                        }

                        string launchTarget = AdvancedStartProgramTarget.CreatePackagedApplication($"{familyName}!{applicationId}");
                        if (!seenLaunchTargets.Add(launchTarget))
                        {
                            continue;
                        }

                        string? visualName = visualElements.Attribute("DisplayName")?.Value;
                        string displayName = ResolvePackageDisplayName(visualName, packageFullName, packageName)
                            ?? ResolvePackageDisplayName(packageVisualName, packageFullName, packageName)
                            ?? packageName;
                        byte[]? iconData = TryReadPackageLogo(packageRoot, visualElements, properties, ns);
                        applications.Add(new(displayName, launchTarget, InstalledApplicationKind.PackagedApplication, iconData));
                    }
                }
                catch (Exception ex) when (ex is not OutOfMemoryException)
                {
                    logger.LogDebug(ex, "Failed to read package {PackageName} from the package repository", packageKeyName);
                }
            }
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            logger.LogDebug(ex, "Failed to enumerate packaged applications from the package repository");
        }
    }

    private static string GetPackageName(string packageFullName)
    {
        int index = packageFullName.IndexOf('_');
        return index >= 0 ? packageFullName[..index] : packageFullName;
    }

    private static string GetPackageFamilyName(string packageFullName, string packageName)
    {
        int lastUnderscore = packageFullName.LastIndexOf('_');
        string publisherId = lastUnderscore >= 0 ? packageFullName[(lastUnderscore + 1)..] : string.Empty;
        return string.IsNullOrEmpty(publisherId) ? packageName : $"{packageName}_{publisherId}";
    }

    private static string? ResolvePackageDisplayName(string? displayName, string packageFullName, string packageName)
    {
        if (string.IsNullOrWhiteSpace(displayName))
        {
            return null;
        }

        string source;
        if (displayName.StartsWith("@{", StringComparison.Ordinal))
        {
            source = displayName;
        }
        else if (displayName.StartsWith("ms-resource://", StringComparison.OrdinalIgnoreCase))
        {
            source = $"@{{{packageFullName}?{displayName}}}";
        }
        else if (displayName.StartsWith("ms-resource:", StringComparison.OrdinalIgnoreCase))
        {
            string resourceKey = displayName["ms-resource:".Length..];
            source = $"@{{{packageFullName}?ms-resource://{packageName}/Resources/{resourceKey}}}";
        }
        else
        {
            return displayName;
        }

        return ResolveIndirectString(source);
    }

    private static unsafe string? ResolveIndirectString(string source)
    {
        const int BufferLength = 512;
        fixed (char* pSource = source)
        {
            char* buffer = stackalloc char[BufferLength];
            buffer[0] = '\0';
            int hr = SHLoadIndirectString(pSource, buffer, BufferLength, nint.Zero);
            return hr >= 0 && buffer[0] != '\0' ? new string(buffer) : null;
        }
    }

    [DllImport("shlwapi.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    private static extern unsafe int SHLoadIndirectString(char* pszSource, char* pszOutBuf, int cchOutBuf, nint ppvReserved);

    [StructLayout(LayoutKind.Sequential)]
    private unsafe struct SHFILEINFO
    {
        public nint hIcon;
        public int iIcon;
        public uint dwAttributes;
        public fixed char szDisplayName[260];
        public fixed char szTypeName[80];
    }

    [DllImport("shell32.dll", EntryPoint = "SHGetFileInfoW", ExactSpelling = true)]
    private static extern unsafe nint SHGetFileInfo(char* pszPath, uint dwFileAttributes, SHFILEINFO* psfi, uint cbFileInfo, uint uFlags);

    [DllImport("user32.dll", EntryPoint = "DestroyIcon", ExactSpelling = true)]
    private static extern nint DestroyIcon(nint hIcon);

    private const uint SHGFI_ICON = 0x000000100;
    private const uint SHGFI_LARGEICON = 0x000000000;

    private void CollectStartMenuApplications(List<InstalledApplication> applications, HashSet<string> seenLaunchTargets)
    {
        string[] roots =
        [
            Environment.GetFolderPath(Environment.SpecialFolder.StartMenu),
            Environment.GetFolderPath(Environment.SpecialFolder.CommonStartMenu),
        ];

        EnumerationOptions options = new()
        {
            RecurseSubdirectories = true,
            IgnoreInaccessible = true,
            MatchCasing = MatchCasing.CaseInsensitive,
        };

        List<(string Name, string ShortcutPath)> shortcuts = [];

        foreach (string root in roots)
        {
            if (string.IsNullOrWhiteSpace(root) || !Directory.Exists(root))
            {
                continue;
            }

            try
            {
                foreach (string shortcutPath in Directory.EnumerateFiles(root, "*", options))
                {
                    string extension = Path.GetExtension(shortcutPath);
                    if (!extension.Equals(".lnk", StringComparison.OrdinalIgnoreCase)
                        && !extension.Equals(".appref-ms", StringComparison.OrdinalIgnoreCase))
                    {
                        continue;
                    }

                    if (!IsStartMenuShortcutApplication(shortcutPath, extension))
                    {
                        continue;
                    }

                    if (!seenLaunchTargets.Add(shortcutPath))
                    {
                        continue;
                    }

                    string name = Path.GetFileNameWithoutExtension(shortcutPath);
                    if (string.IsNullOrWhiteSpace(name))
                    {
                        name = shortcutPath;
                    }

                    shortcuts.Add((name, shortcutPath));
                }
            }
            catch (Exception ex) when (ex is not OutOfMemoryException)
            {
                logger.LogDebug(ex, "Failed to enumerate Start Menu shortcuts under {Root}", root);
            }
        }

        byte[]?[] icons = new byte[]?[shortcuts.Count];
        ParallelOptions parallelOptions = new()
        {
            MaxDegreeOfParallelism = Math.Clamp(Environment.ProcessorCount, 1, 4),
        };
        Parallel.For(0, shortcuts.Count, parallelOptions, index => icons[index] = TryExtractShellIcon(shortcuts[index].ShortcutPath));

        for (int index = 0; index < shortcuts.Count; index++)
        {
            (string name, string shortcutPath) = shortcuts[index];
            applications.Add(new(name, shortcutPath, InstalledApplicationKind.Shortcut, icons[index]));
        }
    }

    private bool IsStartMenuShortcutApplication(string shortcutPath, string extension)
    {
        if (extension.Equals(".appref-ms", StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        string? resolvedTarget;
        try
        {
            resolvedTarget = Snap.Hutao.Remastered.Core.IO.FileSystem.ResolveLink(shortcutPath);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            logger.LogDebug(ex, "Failed to resolve Start Menu shortcut {ShortcutPath}", shortcutPath);
            return false;
        }

        if (string.IsNullOrWhiteSpace(resolvedTarget))
        {
            // Shell namespace shortcuts such as File Explorer and Control Panel do not expose a file target.
            return true;
        }

        return IsLaunchableTargetExtension(Path.GetExtension(resolvedTarget));
    }

    private static bool IsLaunchableTargetExtension(string extension)
    {
        return extension.Equals(".exe", StringComparison.OrdinalIgnoreCase)
            || extension.Equals(".com", StringComparison.OrdinalIgnoreCase)
            || extension.Equals(".bat", StringComparison.OrdinalIgnoreCase)
            || extension.Equals(".cmd", StringComparison.OrdinalIgnoreCase)
            || extension.Equals(".msc", StringComparison.OrdinalIgnoreCase)
            || extension.Equals(".cpl", StringComparison.OrdinalIgnoreCase);
    }
}
