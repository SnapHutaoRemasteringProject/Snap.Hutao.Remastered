// Copyright (c) DGP Studio. All rights reserved.
// Licensed under the MIT license.
// Copyright (c) Snap Hutao RP. All rights reserved.
// Licensed under the MIT license.

using CommunityToolkit.Mvvm.ComponentModel;
using Microsoft.UI.Xaml.Controls;
using Snap.Hutao.Remastered.Core.DataTransfer;
using Snap.Hutao.Remastered.Core.ExceptionService;
using Snap.Hutao.Remastered.Core.Graphics;
using Snap.Hutao.Remastered.Core.IO;
using Snap.Hutao.Remastered.Core.LifeCycle;
using Snap.Hutao.Remastered.Core.Logging;
using Snap.Hutao.Remastered.Core.Setting;
using Snap.Hutao.Remastered.Factory.ContentDialog;
using Snap.Hutao.Remastered.Factory.Picker;
using Snap.Hutao.Remastered.Service.Game;
using Snap.Hutao.Remastered.Service.Game.FileSystem;
using Snap.Hutao.Remastered.Service.Game.Package.Advanced;
using Snap.Hutao.Remastered.Service.Game.Package.Advanced.Model;
using Snap.Hutao.Remastered.Service.Game.Scheme;
using Snap.Hutao.Remastered.Service.Hutao;
using Snap.Hutao.Remastered.Service.Metadata;
using Snap.Hutao.Remastered.Service.Notification;
using Snap.Hutao.Remastered.UI.Windowing;
using Snap.Hutao.Remastered.UI.Xaml.View.Window;
using Snap.Hutao.Remastered.ViewModel.Game;
using Snap.Hutao.Remastered.ViewModel.Guide;
using Snap.Hutao.Remastered.Web.Hoyolab.HoyoPlay.Connect;
using Snap.Hutao.Remastered.Web.Hoyolab.HoyoPlay.Connect.Branch;
using Snap.Hutao.Remastered.Web.Hoyolab.Takumi.Downloader.Proto;
using Snap.Hutao.Remastered.Web.Hutao.HutaoAsAService;
using Snap.Hutao.Remastered.Service.Update;
using Snap.Hutao.Remastered.Web.Hutao.Redeem;
using Snap.Hutao.Remastered.Web.Hutao.Response;
using Snap.Hutao.Remastered.Web.Response;
using System.IO;
using System.Text.RegularExpressions;

// ReSharper disable LocalizableElement
namespace Snap.Hutao.Remastered.ViewModel;

[BindableCustomPropertyProvider]
[Service(ServiceLifetime.Scoped)]
public sealed partial class TestViewModel : Abstraction.ViewModel
{
    private readonly IFileSystemPickerInteraction fileSystemPickerInteraction;
    private readonly ICurrentXamlWindowReference currentXamlWindowReference;
    private readonly IContentDialogFactory contentDialogFactory;
    private readonly IClipboardProvider clipboardProvider;
    private readonly HutaoUserOptions hutaoUserOptions;
    private readonly IServiceProvider serviceProvider;
    private readonly ILogger<TestViewModel> logger;
    private readonly ITaskContext taskContext;
    private readonly IMessenger messenger;
    private readonly IMetadataService metadataService;
    private readonly IToastNotificationService toastNotificationService;
    private string metadataBundlePath = LocalSetting.Get(SettingKeys.MetadataBundlePath, string.Empty);

    [GeneratedConstructor]
    public partial TestViewModel(IServiceProvider serviceProvider);

    public AnnouncementEditor Announcement { get; set => SetProperty(ref field, value); } = new();

    public ExtractOptions ExtractExeOptions { get; } = new();

    public int GachaLogCompensationDays { get; set => SetProperty(ref field, value); } = 15;

    public DesignationOptions GachaLogDesignationOptions { get; } = new();

    public int CdnCompensationDays { get; set => SetProperty(ref field, value); } = 15;

    public DesignationOptions CdnDesignationOptions { get; } = new();

    public RedeemCodeGenerateOptions RedeemCodeGenerateOption { get; set => SetProperty(ref field, value); } = new();

    public string MetadataBundlePath
    {
        get => metadataBundlePath;
        set => SetProperty(ref metadataBundlePath, value);
    }

    public bool OverrideElevationRequirement
    {
        get => LocalSetting.Get(SettingKeys.OverrideElevationRequirement, false);
        set
        {
            if (OverrideElevationRequirement == value) return;
            LocalSetting.Set(SettingKeys.OverrideElevationRequirement, value);
            OnPropertyChanged(nameof(OverrideElevationRequirement));
        }
    }

    public bool OverrideUpdateVersionComparison
    {
        get => LocalSetting.Get(SettingKeys.OverrideUpdateVersionComparison, false);
        set
        {
            if (OverrideUpdateVersionComparison == value) return;
            LocalSetting.Set(SettingKeys.OverrideUpdateVersionComparison, value);
            OnPropertyChanged(nameof(OverrideUpdateVersionComparison));
        }
    }

    public bool OverridePackageConvertDirectoryPermissionsRequirement
    {
        get => LocalSetting.Get(SettingKeys.LaunchOverridePackageConvertDirectoryPermissions, false);
        set
        {
            if (OverridePackageConvertDirectoryPermissionsRequirement == value) return;
            LocalSetting.Set(SettingKeys.LaunchOverridePackageConvertDirectoryPermissions, value);
            OnPropertyChanged(nameof(OverridePackageConvertDirectoryPermissionsRequirement));
        }
    }

    public bool OverrideHardDriveType
    {
        get => LocalSetting.Get(SettingKeys.OverridePhysicalDriverType, false);
        set
        {
            if (OverrideHardDriveType == value) return;
            LocalSetting.Set(SettingKeys.OverridePhysicalDriverType, value);
            OnPropertyChanged(nameof(OverrideHardDriveType));
        }
    }

    public bool OverrideHardDriveTypeIsSolidState
    {
        get => LocalSetting.Get(SettingKeys.PhysicalDriverIsAlwaysSolidState, false);
        set
        {
            if (OverrideHardDriveTypeIsSolidState == value) return;
            LocalSetting.Set(SettingKeys.PhysicalDriverIsAlwaysSolidState, value);
            OnPropertyChanged(nameof(OverrideHardDriveTypeIsSolidState));
        }
    }

    public bool AlwaysIsFirstRunAfterUpdate
    {
        get => LocalSetting.Get(SettingKeys.AlwaysIsFirstRunAfterUpdate, false);
        set
        {
            if (AlwaysIsFirstRunAfterUpdate == value) return;
            LocalSetting.Set(SettingKeys.AlwaysIsFirstRunAfterUpdate, value);
            OnPropertyChanged(nameof(AlwaysIsFirstRunAfterUpdate));
        }
    }

    public bool AlphaBuildUseCNPatchEndpoint
    {
        get => LocalSetting.Get(SettingKeys.AlphaBuildUseCnPatchEndpoint, false);
        set
        {
            if (AlphaBuildUseCNPatchEndpoint == value) return;
            LocalSetting.Set(SettingKeys.AlphaBuildUseCnPatchEndpoint, value);
            OnPropertyChanged(nameof(AlphaBuildUseCNPatchEndpoint));
        }
    }

    public bool AlphaBuildUseFJPatchEndpoint
    {
        get => LocalSetting.Get(SettingKeys.AlphaBuildUseFjPatchEndpoint, false);
        set
        {
            if (AlphaBuildUseFJPatchEndpoint == value) return;
            LocalSetting.Set(SettingKeys.AlphaBuildUseFjPatchEndpoint, value);
            OnPropertyChanged(nameof(AlphaBuildUseFJPatchEndpoint));
        }
    }

    public bool TreatPredownloadAsMain
    {
        get => LocalSetting.Get(SettingKeys.TreatPredownloadAsMain, false);
        set
        {
            if (TreatPredownloadAsMain == value) return;
            LocalSetting.Set(SettingKeys.TreatPredownloadAsMain, value);
            OnPropertyChanged(nameof(TreatPredownloadAsMain));
        }
    }

    public bool EnableBetaGameInstall
    {
        get => LocalSetting.Get(SettingKeys.EnableBetaGameInstall, false);
        set
        {
            if (EnableBetaGameInstall == value) return;
            LocalSetting.Set(SettingKeys.EnableBetaGameInstall, value);
            OnPropertyChanged(nameof(EnableBetaGameInstall));
        }
    }

    [GeneratedRegex(@"AssetBundles.*\.blk$", RegexOptions.IgnoreCase)]
    private static partial Regex AssetBundlesBlockRegex { get; }

    [GeneratedRegex(@"^(Yuanshen|GenshinImpact)\.exe$", RegexOptions.IgnoreCase)]
    private static partial Regex GameExecutableFileRegex { get; }

    [Command("ResetGuideStateCommand")]
    private static void ResetGuideState()
    {
        SentrySdk.AddBreadcrumb(BreadcrumbFactory.CreateUI("Reset guide state", "TestViewModel.Command"));
        UnsafeLocalSetting.Set(SettingKeys.GuideState, GuideState.Language);
    }

    [Command("ExceptionCommand")]
    private static void ThrowTestException()
    {
        SentrySdk.AddBreadcrumb(BreadcrumbFactory.CreateUI("Throw test exception", "TestViewModel.Command"));

        InvalidOperationException inner = new()
        {
            HResult = 0x12345678,
        };
        HutaoException.Throw("Test Exception", inner);
    }

    [Command("FileOperationRenameCommand")]
    private static void FileOperationRename()
    {
        SentrySdk.AddBreadcrumb(BreadcrumbFactory.CreateUI("Test file operation rename", "TestViewModel.Command"));

        string desktop = Environment.GetFolderPath(Environment.SpecialFolder.Desktop);
        string source = Path.Combine(desktop, "TestFolder");
        DirectoryOperation.UnsafeRename(source, "TestFolder1");
    }

    [Command("ResetMainWindowSizeCommand")]
    private void ResetMainWindowSize()
    {
        SentrySdk.AddBreadcrumb(BreadcrumbFactory.CreateUI("Resize MainWindow", "TestViewModel.Command"));

        if (currentXamlWindowReference.Window is MainWindow mainWindow)
        {
            double scale = mainWindow.RasterizationScale;
            mainWindow.AppWindow.Resize(new Windows.Graphics.SizeInt32(1372, 772).Scale(scale));
        }
    }

    [Command("UploadAnnouncementCommand")]
    private async Task UploadAnnouncementAsync()
    {
        SentrySdk.AddBreadcrumb(BreadcrumbFactory.CreateUI("Upload Hutao announcement", "TestViewModel.Command"));

        using (IServiceScope scope = serviceProvider.CreateScope())
        {
            string? accessToken = await hutaoUserOptions.GetAccessTokenAsync().ConfigureAwait(false);
            HutaoAsAServiceClient hutaoAsAServiceClient = scope.ServiceProvider.GetRequiredService<HutaoAsAServiceClient>();
            Response response = await hutaoAsAServiceClient.UploadAnnouncementAsync(accessToken, Announcement.ToRequest()).ConfigureAwait(false);
            if (ResponseValidator.TryValidate(response, scope.ServiceProvider))
            {
                messenger.Send(InfoBarMessage.Success(response.Message));
                await taskContext.SwitchToMainThreadAsync();
                Announcement = new();
            }
        }
    }

    [Command("CompensationGachaLogServiceTimeCommand")]
    private async Task CompensationGachaLogServiceTimeAsync()
    {
        SentrySdk.AddBreadcrumb(BreadcrumbFactory.CreateUI("Compensation gachalog service time", "TestViewModel.Command"));

        ContentDialogResult result = await contentDialogFactory.CreateForConfirmCancelAsync(
            "Hutao Cloud",
            $"Compensation Gacha Log Service Time For {GachaLogCompensationDays} Days?").ConfigureAwait(false);

        if (result is not ContentDialogResult.Primary)
        {
            return;
        }

        using (IServiceScope scope = serviceProvider.CreateScope())
        {
            string? accessToken = await hutaoUserOptions.GetAccessTokenAsync().ConfigureAwait(false);
            HutaoAsAServiceClient hutaoAsAServiceClient = scope.ServiceProvider.GetRequiredService<HutaoAsAServiceClient>();
            Response response = await hutaoAsAServiceClient.GachaLogCompensationAsync(accessToken, GachaLogCompensationDays).ConfigureAwait(false);
            if (ResponseValidator.TryValidate(response, scope.ServiceProvider))
            {
                messenger.Send(InfoBarMessage.Success(response.Message));
            }
        }
    }

    [Command("DesignationGachaLogServiceTimeCommand")]
    private async Task DesignationGachaLogServiceTimeAsync()
    {
        SentrySdk.AddBreadcrumb(BreadcrumbFactory.CreateUI("Designation gachalog service time", "TestViewModel.Command"));

        ContentDialogResult result = await contentDialogFactory.CreateForConfirmCancelAsync(
            "Hutao Cloud",
            $"Designation Gacha Log Service Time To {GachaLogDesignationOptions.UserName} For {GachaLogDesignationOptions.Days} Days?").ConfigureAwait(false);

        if (result is not ContentDialogResult.Primary)
        {
            return;
        }

        using (IServiceScope scope = serviceProvider.CreateScope())
        {
            string? accessToken = await hutaoUserOptions.GetAccessTokenAsync().ConfigureAwait(false);
            HutaoAsAServiceClient hutaoAsAServiceClient = scope.ServiceProvider.GetRequiredService<HutaoAsAServiceClient>();
            Response response = await hutaoAsAServiceClient.GachaLogDesignationAsync(accessToken, GachaLogDesignationOptions.UserName, GachaLogDesignationOptions.Days).ConfigureAwait(false);
            if (ResponseValidator.TryValidate(response, scope.ServiceProvider))
            {
                messenger.Send(InfoBarMessage.Success(response.Message));
            }
        }
    }

    [Command("CompensationCdnServiceTimeCommand")]
    private async Task CompensationCdnServiceTimeAsync()
    {
        SentrySdk.AddBreadcrumb(BreadcrumbFactory.CreateUI("Compensation CDN service time", "TestViewModel.Command"));

        ContentDialogResult result = await contentDialogFactory.CreateForConfirmCancelAsync(
            "Hutao Cloud",
            $"Compensation CDN Service Time For {CdnCompensationDays} Days?").ConfigureAwait(false);

        if (result is not ContentDialogResult.Primary)
        {
            return;
        }

        using (IServiceScope scope = serviceProvider.CreateScope())
        {
            string? accessToken = await hutaoUserOptions.GetAccessTokenAsync().ConfigureAwait(false);
            HutaoAsAServiceClient hutaoAsAServiceClient = scope.ServiceProvider.GetRequiredService<HutaoAsAServiceClient>();
            Response response = await hutaoAsAServiceClient.CdnCompensationAsync(accessToken, CdnCompensationDays).ConfigureAwait(false);
            if (ResponseValidator.TryValidate(response, scope.ServiceProvider))
            {
                messenger.Send(InfoBarMessage.Success(response.Message));
            }
        }
    }

    [Command("DesignationCdnServiceTimeCommand")]
    private async Task DesignationCdnServiceTimeAsync()
    {
        SentrySdk.AddBreadcrumb(BreadcrumbFactory.CreateUI("Designation CDN service time", "TestViewModel.Command"));

        ContentDialogResult result = await contentDialogFactory.CreateForConfirmCancelAsync(
            "Hutao Cloud",
            $"Designation CDN Service Time To {CdnDesignationOptions.UserName} For {CdnDesignationOptions.Days} Days?").ConfigureAwait(false);

        if (result is not ContentDialogResult.Primary)
        {
            return;
        }

        using (IServiceScope scope = serviceProvider.CreateScope())
        {
            string? accessToken = await hutaoUserOptions.GetAccessTokenAsync().ConfigureAwait(false);
            HutaoAsAServiceClient hutaoAsAServiceClient = scope.ServiceProvider.GetRequiredService<HutaoAsAServiceClient>();
            Response response = await hutaoAsAServiceClient.CdnDesignationAsync(accessToken, CdnDesignationOptions.UserName, CdnDesignationOptions.Days).ConfigureAwait(false);
            if (ResponseValidator.TryValidate(response, scope.ServiceProvider))
            {
                messenger.Send(InfoBarMessage.Success(response.Message));
            }
        }
    }

    [Command("SendRandomInfoBarNotificationCommand")]
    private void SendRandomInfoBarNotification()
    {
        SentrySdk.AddBreadcrumb(BreadcrumbFactory.CreateUI("Send random infobar notification", "TestViewModel.Command"));

        messenger.Send(new InfoBarMessage
        {
            Severity = (InfoBarSeverity)Random.Shared.Next((int)InfoBarSeverity.Error) + 1,
            Title = "Lorem ipsum dolor sit amet",
            Message = "Consectetur adipiscing elit. Nullam nec purus nec elit ultricies tincidunt. Donec nec sapien nec elit ultricies tincidunt. Donec nec sapien nec elit ultricies tincidunt.",
        });
    }

    [Command("SendToastNotificationCommand")]
    private void SendToastNotification()
    {
        SentrySdk.AddBreadcrumb(BreadcrumbFactory.CreateUI("Send toast notification", "TestViewModel.Command"));

        toastNotificationService.ShowText("Lorem ipsum dolor sit amet");
    }

    [Command("CheckPathBelongsToSSDCommand")]
    private void CheckPathBelongsToSSD()
    {
        SentrySdk.AddBreadcrumb(BreadcrumbFactory.CreateUI("Test SSD path", "TestViewModel.Command"));

        (bool isOk, ValueFile file) = fileSystemPickerInteraction.PickFile("Pick any file!", default, default);
        if (isOk)
        {
            bool isSolidState = PhysicalDrive.DangerousGetIsSolidState(file);
            messenger.Send(InfoBarMessage.Success($"The path '{file}' belongs to a {(isSolidState ? "solid state" : "hard disk")} drive."));
        }
    }

    [Command("PickMetadataBundlePathCommand")]
    private void PickMetadataBundlePath()
    {
        if (fileSystemPickerInteraction.PickFile("Select metadata bundle", null, "HutaoBin", "*.hutaobin") is not (true, { HasValue: true } file))
        {
            return;
        }

        MetadataBundlePath = file;
        ApplyMetadataBundlePath();
    }

    [Command("ApplyMetadataBundlePathCommand")]
    private void ApplyMetadataBundlePath()
    {
        TryApplyMetadataBundlePath();
    }

    private bool TryApplyMetadataBundlePath()
    {
        if (string.IsNullOrWhiteSpace(MetadataBundlePath))
        {
            LocalSetting.Set(SettingKeys.MetadataBundlePath, string.Empty);
            messenger.Send(InfoBarMessage.Success("Metadata bundle path override cleared"));
            return true;
        }

        string path;
        try
        {
            path = Path.GetFullPath(MetadataBundlePath);
        }
        catch (Exception exception) when (exception is ArgumentException or IOException or NotSupportedException)
        {
            messenger.Send(InfoBarMessage.Warning("Metadata bundle path is invalid"));
            return false;
        }

        if (!File.Exists(path))
        {
            messenger.Send(InfoBarMessage.Warning("Metadata bundle file does not exist"));
            return false;
        }

        MetadataBundlePath = path;
        LocalSetting.Set(SettingKeys.MetadataBundlePath, path);
        messenger.Send(InfoBarMessage.Success("Metadata bundle path override saved"));
        return true;
    }

    [Command("ReloadMetadataCommand")]
    private async Task ReloadMetadataAsync()
    {
        if (!TryApplyMetadataBundlePath())
        {
            return;
        }

        bool initialized = await metadataService.ReloadAsync(MetadataSourceKind.Proto).ConfigureAwait(false);
        InfoBarMessage message = initialized && metadataService.ActiveSource is MetadataSourceKind.Proto
            ? InfoBarMessage.Success("Proto metadata reloaded")
            : InfoBarMessage.Warning(initialized
                ? $"Proto metadata unavailable; active source is {metadataService.ActiveSource}"
                : "Proto metadata reload failed");
        messenger.Send(message);
    }

    [Command("ForceUpdateDialogCommand")]
    private async Task ForceUpdateDialogAsync()
    {
        SentrySdk.AddBreadcrumb(BreadcrumbFactory.CreateUI("Force update dialog", "TestViewModel.Command"));

        using (IServiceScope scope = serviceProvider.CreateScope())
        {
            IUpdateService updateService = scope.ServiceProvider.GetRequiredService<IUpdateService>();
            CheckUpdateResult result = new()
            {
                Kind = CheckUpdateResultKind.UpdateAvailable,
                PackageInformation = null,
            };
            await updateService.TriggerUpdateAsync(result).ConfigureAwait(false);
        }
    }

    [Command("OpenAlphaUpdatePreviewCommand")]
    private void OpenAlphaUpdatePreview()
    {
        SentrySdk.AddBreadcrumb(BreadcrumbFactory.CreateUI("Open Alpha update preview", "TestViewModel.Command"));
        AlphaUpdateWindow.ShowBuildPreview(serviceProvider);
    }

    [Command("OpenSpeedGraphTestWindowCommand")]
    private void OpenSpeedGraphTestWindow()
    {
        SentrySdk.AddBreadcrumb(BreadcrumbFactory.CreateUI("Open speed graph test window", "TestViewModel.Command"));
        SpeedGraphTestWindow window = new(serviceProvider);
        window.Activate();
    }

    [Command("OpenGamePackageWindowCommand")]
    private void OpenGamePackageWindow()
    {
        SentrySdk.AddBreadcrumb(BreadcrumbFactory.CreateUI("Open game package window", "TestViewModel.Command"));
        GamePackageOperationWindow window = new(serviceProvider);
        window.Activate();
    }

    [Command("ExtractGameBlocksCommand")]
    private async Task ExtractGameBlocksAsync()
    {
        SentrySdk.AddBreadcrumb(BreadcrumbFactory.CreateUI("Test extract game blocks", "TestViewModel.Command"));

        using (IServiceScope scope = serviceProvider.CreateScope())
        {
            IGamePackageService gamePackageService = scope.ServiceProvider.GetRequiredService<IGamePackageService>();
            LaunchGameShared launchGameShared = scope.ServiceProvider.GetRequiredService<LaunchGameShared>();
            HoyoPlayClient hoyoPlayClient = scope.ServiceProvider.GetRequiredService<HoyoPlayClient>();
            LaunchOptions launchOptions = scope.ServiceProvider.GetRequiredService<LaunchOptions>();

            if (launchGameShared.GetCurrentLaunchSchemeFromConfigurationFile() is not { } launchScheme)
            {
                return;
            }

            Response<GameBranchesWrapper> branchResp = await hoyoPlayClient.GetBranchesAsync(launchScheme).ConfigureAwait(false);
            if (!ResponseValidator.TryValidate(branchResp, serviceProvider, out GameBranchesWrapper? branchesWrapper))
            {
                return;
            }

            if (branchesWrapper.GameBranches.FirstOrDefault(b => b.Game.Id == launchScheme.GameId) is not { } gameBranch)
            {
                return;
            }

            if (gameBranch.PreDownload is null)
            {
                messenger.Send(InfoBarMessage.Warning("PreDownload not available"));
                return;
            }

            const string LockTrace = $"{nameof(TestViewModel)}.{nameof(ExtractGameBlocksAsync)}";
            if (launchOptions.TryGetGameFileSystem(LockTrace, out IGameFileSystem? gameFileSystem) is not GameFileSystemErrorKind.None)
            {
                return;
            }

            ArgumentNullException.ThrowIfNull(gameFileSystem);
            using (gameFileSystem)
            {
                if (!gameFileSystem.TryGetGameVersion(out string? localVersion))
                {
                    return;
                }

                (bool isOk, string? extractDirectory) = fileSystemPickerInteraction.PickFolder("Select directory to extract the game blks");
                if (!isOk)
                {
                    return;
                }

                string message = $"""
                    Local: {localVersion}
                    Remote: {gameBranch.PreDownload.Tag}
                    Extract Directory: {extractDirectory}

                    Please ensure local game is integrated.
                    We need some of old blocks to patch up.
                    """;

                ContentDialogResult result = await contentDialogFactory.CreateForConfirmCancelAsync(
                        "Extract Game Blocks",
                        message)
                    .ConfigureAwait(false);

                if (result is not ContentDialogResult.Primary)
                {
                    return;
                }

                BranchWrapper localBranch = gameBranch.Main.GetTaggedCopy(localVersion);
                BranchWrapper remoteBranch = gameBranch.PreDownload;

                ContentDialog dialog = await contentDialogFactory
                    .CreateForIndeterminateProgressAsync(SH.UIXamlViewSpecializedSophonProgressDefault)
                    .ConfigureAwait(false);

                SophonDecodedBuild? localBuild;
                SophonDecodedBuild? remoteBuild;
                SophonDecodedPatchBuild? patchBuild;
                using (await contentDialogFactory.BlockAsync(dialog).ConfigureAwait(false))
                {
                    localBuild = await gamePackageService.DecodeManifestsAsync(gameFileSystem, localBranch).ConfigureAwait(false);
                    remoteBuild = await gamePackageService.DecodeManifestsAsync(gameFileSystem, remoteBranch).ConfigureAwait(false);
                    patchBuild = await gamePackageService.DecodeDiffManifestsAsync(gameFileSystem, remoteBranch).ConfigureAwait(false);
                    if (localBuild is null || remoteBuild is null || patchBuild is null)
                    {
                        messenger.Send(InfoBarMessage.Error(SH.ServiceGamePackageAdvancedDecodeManifestFailed));
                        return;
                    }
                }

                GamePackageOperationContext context = new(serviceProvider, GamePackageOperationKind.ExtractBlocks, gameFileSystem, extractDirectory)
                {
                    LocalBuild = ExtractGameAssetBundles(localBuild),
                    RemoteBuild = ExtractGameAssetBundles(remoteBuild),
                    PatchBuild = ExtractGameAssetBundlesPatched(patchBuild),
                };

                await gamePackageService.ExecuteOperationAsync(context).ConfigureAwait(false);
            }

            SophonDecodedBuild ExtractGameAssetBundles(SophonDecodedBuild decodedBuild)
            {
                SophonDecodedManifest manifest = decodedBuild.Manifests.First();
                SophonManifestProto proto = new();
                proto.Assets.AddRange(manifest.Data.Assets.Where(asset => AssetBundlesBlockRegex.IsMatch(asset.AssetName)));
                return new(decodedBuild.Tag, proto.Assets.Sum(a => a.AssetChunks.Sum(c => c.ChunkSize)), proto.Assets.Sum(a => a.AssetSize), [new(manifest.UrlPrefix, manifest.UrlSuffix, proto)]);
            }

            SophonDecodedPatchBuild ExtractGameAssetBundlesPatched(SophonDecodedPatchBuild patchBuild)
            {
                SophonDecodedPatchManifest manifest = patchBuild.Manifests.First();
                PatchManifest proto = new();
                proto.FileDatas.AddRange(manifest.Data.FileDatas.Where(fd => AssetBundlesBlockRegex.IsMatch(fd.FileName)));
                return new(patchBuild.OriginalTag, patchBuild.Tag, proto.FileDatas.Sum(fd => fd.PatchesEntries.Where(pe => pe.Key == patchBuild.OriginalTag).Sum(pe => pe.PatchInfo.PatchFileSize)), proto.FileDatas.Sum(fd => fd.PatchesEntries.Count(pe => pe.Key == patchBuild.OriginalTag)), proto.FileDatas.Where(fd => fd.PatchesEntries.SingleOrDefault(pe => pe.Key == patchBuild.OriginalTag) is not null).Sum(fd => fd.FileSize), proto.FileDatas.Count(fd => fd.PatchesEntries.SingleOrDefault(pe => pe.Key == patchBuild.OriginalTag) is not null), [new(patchBuild.OriginalTag, patchBuild.Tag, manifest.UrlPrefix, manifest.UrlSuffix, proto)]);
            }
        }
    }

    [Command("ExtractGameExeCommand")]
    private async Task ExtractGameExeAsync()
    {
        SentrySdk.AddBreadcrumb(BreadcrumbFactory.CreateUI("Test extract game executable", "TestViewModel.Command"));

        using (IServiceScope scope = serviceProvider.CreateScope())
        {
            IGamePackageService gamePackageService = serviceProvider.GetRequiredService<IGamePackageService>();
            HoyoPlayClient hoyoPlayClient = serviceProvider.GetRequiredService<HoyoPlayClient>();

            // TODO: Refactor
            LaunchScheme launchScheme = KnownLaunchSchemes.Values.First(s => s.IsOversea == ExtractExeOptions.IsOversea);

            Response<GameBranchesWrapper> branchResp = await hoyoPlayClient.GetBranchesAsync(launchScheme).ConfigureAwait(false);
            if (!ResponseValidator.TryValidate(branchResp, serviceProvider, out GameBranchesWrapper? branchesWrapper))
            {
                return;
            }

            if (branchesWrapper.GameBranches.FirstOrDefault(b => b.Game.Id == launchScheme.GameId) is not { } gameBranch)
            {
                return;
            }

            BranchWrapper? branch = ExtractExeOptions.IsPreDownload ? gameBranch.PreDownload : gameBranch.Main;

            if (branch is null)
            {
                messenger.Send(InfoBarMessage.Warning("PreDownload not available"));
                return;
            }

            if (fileSystemPickerInteraction.PickFolder("Select directory to extract the game blks") is not (true, { } extractDirectory))
            {
                return;
            }

            string message = $"""
                Version: {branch.Tag}
                IsOversea: {ExtractExeOptions.IsOversea}
                Extract Directory: {extractDirectory}
                """;

            ContentDialogResult result = await contentDialogFactory.CreateForConfirmCancelAsync(
                    "Extract Game Blocks",
                    message)
                .ConfigureAwait(false);

            if (result is ContentDialogResult.Primary)
            {
                IGameFileSystem gameFileSystem = GameFileSystem.CreateForPackageOperation(Path.Combine(extractDirectory, ExtractExeOptions.IsOversea ? GameConstants.GenshinImpactFileName : GameConstants.YuanShenFileName));

                ContentDialog dialog = await contentDialogFactory
                    .CreateForIndeterminateProgressAsync(SH.UIXamlViewSpecializedSophonProgressDefault)
                    .ConfigureAwait(false);

                SophonDecodedBuild? build;
                using (await contentDialogFactory.BlockAsync(dialog).ConfigureAwait(false))
                {
                    build = await gamePackageService.DecodeManifestsAsync(gameFileSystem, branch).ConfigureAwait(false);
                    if (build is null)
                    {
                        messenger.Send(InfoBarMessage.Error(SH.ServiceGamePackageAdvancedDecodeManifestFailed));
                        return;
                    }
                }

                GamePackageOperationContext context = new(serviceProvider, GamePackageOperationKind.ExtractExecutable, gameFileSystem)
                {
                    RemoteBuild = ExtractGameExecutable(build),
                };

                await gamePackageService.ExecuteOperationAsync(context).ConfigureAwait(false);
            }

            SophonDecodedBuild ExtractGameExecutable(SophonDecodedBuild decodedBuild)
            {
                SophonDecodedManifest manifest = decodedBuild.Manifests.First();
                SophonManifestProto proto = new();
                proto.Assets.Add(manifest.Data.Assets.Single(a => GameExecutableFileRegex.IsMatch(a.AssetName)));
                return new(decodedBuild.Tag, proto.Assets.Sum(a => a.AssetChunks.Sum(c => c.ChunkSize)), proto.Assets.Sum(a => a.AssetSize), [new(manifest.UrlPrefix, manifest.UrlSuffix, proto)]);
            }
        }
    }

    [Command("GenerateRedeemCodeCommand")]
    private async Task GenerateRedeemCodeAsync()
    {
        SentrySdk.AddBreadcrumb(BreadcrumbFactory.CreateUI("Generate redeem code", "TestViewModel.Command"));

        RedeemCodeType type = RedeemCodeType.None;
        if (RedeemCodeGenerateOption.IsTimeLimited)
        {
            type |= RedeemCodeType.TimeLimited;
        }

        if (RedeemCodeGenerateOption.IsTimesLimited)
        {
            type |= RedeemCodeType.TimesLimited;
        }

        if (type is RedeemCodeType.None)
        {
            messenger.Send(InfoBarMessage.Warning("Please select at least one type"));
            return;
        }

        if (RedeemCodeGenerateOption.ServiceType is RedeemCodeTargetServiceType.None)
        {
            messenger.Send(InfoBarMessage.Warning("Please select a service type"));
            return;
        }

        RedeemGenerateRequest request = new()
        {
            Count = RedeemCodeGenerateOption.Count,
            Type = type,
            ServiceType = RedeemCodeGenerateOption.ServiceType,
            Value = RedeemCodeGenerateOption.Value,
            Description = RedeemCodeGenerateOption.Description,
            ExpireTime = DateTimeOffset.UtcNow.AddHours(RedeemCodeGenerateOption.ExpireHours),
            Times = RedeemCodeGenerateOption.Times,
        };

        using (IServiceScope scope = serviceProvider.CreateScope())
        {
            string? accessToken = await hutaoUserOptions.GetAccessTokenAsync().ConfigureAwait(false);
            HutaoAsAServiceClient hutaoAsAServiceClient = scope.ServiceProvider.GetRequiredService<HutaoAsAServiceClient>();
            HutaoResponse<RedeemGenerateResult> response = await hutaoAsAServiceClient.GenerateRedeemCodesAsync(accessToken, request).ConfigureAwait(false);
            if (ResponseValidator.TryValidate(response, scope.ServiceProvider, out RedeemGenerateResult? generateResponse))
            {
                string message = $"""
                    {response.Message}
                    {string.Join(Environment.NewLine, generateResponse.Codes)}
                    Copied to clipboard
                    """;
                await clipboardProvider.SetTextAsync(string.Join(", ", generateResponse.Codes)).ConfigureAwait(false);
                messenger.Send(new InfoBarMessage
                {
                    Severity = InfoBarSeverity.Success,
                    Message = message,
                });
                await taskContext.SwitchToMainThreadAsync();
                RedeemCodeGenerateOption = new();
            }
        }
    }

    // Keep the wire DTO unchanged; the editable UI model supplies notifications
    // so inactive native/glass branches also observe edits to announcement fields.
    public sealed partial class AnnouncementEditor : ObservableObject
    {
        public string Title { get; set => SetProperty(ref field, value); } = default!;

        public string Content { get; set => SetProperty(ref field, value); } = default!;

        public InfoBarSeverity Severity
        {
            get;
            set
            {
                if (SetProperty(ref field, value))
                {
                    OnPropertyChanged(nameof(SeverityName));
                }
            }
        } = InfoBarSeverity.Informational;

        public string SeverityName
        {
            get => Severity.ToString();
            set
            {
                if (Enum.TryParse(value, out InfoBarSeverity severity))
                {
                    Severity = severity;
                }
            }
        }

        public string Link { get; set => SetProperty(ref field, value); } = default!;

        public string? MaxPresentVersion { get; set => SetProperty(ref field, value); }

        public UploadAnnouncement ToRequest() => new()
        {
            Title = Title,
            Content = Content,
            Severity = Severity,
            Link = Link,
            MaxPresentVersion = MaxPresentVersion,
        };
    }

    public sealed partial class ExtractOptions : ObservableObject
    {
        public bool IsOversea { get; set => SetProperty(ref field, value); }

        public bool IsPreDownload { get; set => SetProperty(ref field, value); }
    }

    public sealed partial class DesignationOptions : ObservableObject
    {
        public string UserName { get; set => SetProperty(ref field, value); } = default!;

        public int Days { get; set => SetProperty(ref field, value); }
    }

    public sealed partial class RedeemCodeGenerateOptions : ObservableObject
    {
        public uint Count { get; set => SetProperty(ref field, value); }

        [ObservableProperty]
        public partial bool IsTimeLimited { get; set; }

        [ObservableProperty]
        public partial bool IsTimesLimited { get; set; }

        public RedeemCodeTargetServiceType ServiceType
        {
            get;
            set
            {
                if (SetProperty(ref field, value))
                {
                    OnPropertyChanged(nameof(ServiceTypeName));
                }
            }
        }

        public string ServiceTypeName
        {
            get => ServiceType.ToString();
            set
            {
                if (Enum.TryParse(value, out RedeemCodeTargetServiceType type))
                {
                    ServiceType = type;
                }
            }
        }

        public int Value { get; set => SetProperty(ref field, value); }

        public string Description { get; set => SetProperty(ref field, value); } = default!;

        public int ExpireHours { get; set => SetProperty(ref field, value); }

        public uint Times { get; set => SetProperty(ref field, value); }
    }
}
