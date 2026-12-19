// Copyright (c) DGP Studio. All rights reserved.
// Licensed under the MIT license.

using Microsoft.UI.Xaml.Controls;
using Snap.Hutao.Remastered.Factory.ContentDialog;
using Snap.Hutao.Remastered.Model.Entity;
using Snap.Hutao.Remastered.Service.Game.Preset;
using System.Collections.Immutable;
using System.Globalization;

namespace Snap.Hutao.Remastered.UI.Xaml.View.Dialog;

public sealed partial class LaunchGamePresetConfigDialog : ContentDialog
{
    private readonly IContentDialogFactory contentDialogFactory;

    private ImmutableArray<LaunchGamePresetConfig> savedConfigs = [];
    private readonly List<Guid> deletedConfigIds = [];
    private LaunchGamePresetConfig currentConfig = default!;
    private string currentSettingsSnapshotJson = "{}";
    private Action<Guid>? deleteCallback;
    private bool isNewConfig;
    private bool isUpdating;

    [GeneratedConstructor(InitializeComponent = true)]
    public partial LaunchGamePresetConfigDialog(IServiceProvider serviceProvider);

    public async ValueTask<LaunchGamePresetConfig?> GetInputAsync(
        ImmutableArray<LaunchGamePresetConfig> allConfigs,
        LaunchGamePresetConfig? activeConfig,
        string currentSettingsJson,
        Action<Guid> deleteConfigCallback)
    {
        savedConfigs = allConfigs;
        currentSettingsSnapshotJson = currentSettingsJson;
        deleteCallback = deleteConfigCallback;
        deletedConfigIds.Clear();
        isNewConfig = false;

        LaunchGamePresetConfig? initialConfig = activeConfig?.InnerId is { } activeId && activeId != Guid.Empty
            ? (savedConfigs.FirstOrDefault(c => c.InnerId == activeId) ?? activeConfig).Clone()
            : activeConfig?.Clone();
        currentConfig = initialConfig ?? new LaunchGamePresetConfig { SettingsJson = currentSettingsJson };

        isUpdating = true;
        PresetComboBox.ItemsSource = ItemsSourceHelper.Create(savedConfigs, savedConfigs.IsDefaultOrEmpty);
        isUpdating = false;

        BindConfigToControls();

        ContentDialogResult result = await contentDialogFactory.EnqueueAndShowAsync(this).ShowTask.ConfigureAwait(false);
        await contentDialogFactory.TaskContext.SwitchToMainThreadAsync();

        if (result is ContentDialogResult.Primary)
        {
            if ((isNewConfig || currentConfig.InnerId != Guid.Empty) && string.IsNullOrWhiteSpace(currentConfig.Name))
            {
                currentConfig.Name = CreateDefaultName();
            }

            foreach (Guid deletedConfigId in deletedConfigIds)
            {
                deleteCallback?.Invoke(deletedConfigId);
            }

            currentConfig.IsActive = true;
            return currentConfig;
        }

        return null;
    }

    private string CreateDefaultName()
    {
        for (int index = 1; ; index++)
        {
            string candidate = SH.FormatViewDialogLaunchGamePresetDefaultName(index);
            if (!savedConfigs.Any(c => string.Equals(c.Name, candidate, StringComparison.Ordinal)))
            {
                return candidate;
            }
        }
    }

    private void BindConfigToControls()
    {
        isUpdating = true;
        try
        {
            NameTextBox.Text = currentConfig.Name;

            LaunchGamePresetConfig? match = currentConfig.InnerId == Guid.Empty
                ? null
                : savedConfigs.FirstOrDefault(c => c.InnerId == currentConfig.InnerId);
            PresetComboBox.SelectedItem = match;

            bool isSaved = currentConfig.InnerId != Guid.Empty;
            DeleteButton.Visibility = isSaved ? Microsoft.UI.Xaml.Visibility.Visible : Microsoft.UI.Xaml.Visibility.Collapsed;

            UpdateSummaryText();
        }
        finally
        {
            isUpdating = false;
        }
    }

    private void UpdateSummaryText()
    {
        LaunchGamePresetSettings? settings = LaunchGamePresetSettings.TryFromJson(currentConfig.SettingsJson);
        if (settings is null)
        {
            SummaryTextBlock.Text = string.Empty;
            return;
        }

        string windowMode = settings.IsExclusive
            ? SH.ViewDialogLaunchGamePresetWindowModeExclusive
            : settings.IsBorderless
                ? SH.ViewDialogLaunchGamePresetWindowModeBorderless
                : settings.IsFullScreen
                    ? SH.ViewDialogLaunchGamePresetWindowModeFullScreen
                    : SH.ViewDialogLaunchGamePresetWindowModeWindowed;

        string width = settings.IsScreenWidthEnabled
            ? settings.ScreenWidth.ToString(CultureInfo.CurrentCulture)
            : SH.ViewDialogLaunchGamePresetDefaultValue;
        string height = settings.IsScreenHeightEnabled
            ? settings.ScreenHeight.ToString(CultureInfo.CurrentCulture)
            : SH.ViewDialogLaunchGamePresetDefaultValue;
        string resolution = SH.FormatViewDialogLaunchGamePresetSummaryResolution(width, height);
        string targetFps = SH.FormatViewDialogLaunchGamePresetSummaryTargetFps(
            settings.IsSetTargetFrameRateEnabled
                ? settings.TargetFps.ToString(CultureInfo.CurrentCulture)
                : SH.ViewDialogLaunchGamePresetDefaultValue);
        string platform = SH.FormatViewDialogLaunchGamePresetSummaryPlatform(
            settings.IsPlatformTypeEnabled
                ? settings.PlatformType.ToString()
                : SH.ViewDialogLaunchGamePresetDefaultValue);
        string touch = SH.FormatViewDialogLaunchGamePresetSummaryTouch(
            settings.UsingTouchScreen
                ? SH.ViewDialogLaunchGamePresetEnabled
                : SH.ViewDialogLaunchGamePresetDisabled);

        SummaryTextBlock.Text = string.Join(
            Environment.NewLine,
            SH.FormatViewDialogLaunchGamePresetSummaryWindowMode(windowMode),
            resolution,
            targetFps,
            platform,
            touch);
    }

    private void OnPresetComboBoxSelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (isUpdating || PresetComboBox.SelectedItem is not LaunchGamePresetConfig selected)
        {
            return;
        }

        LaunchGamePresetConfig? saved = savedConfigs.FirstOrDefault(c => c.InnerId == selected.InnerId);
        if (saved is not null)
        {
            isNewConfig = false;
            currentConfig = saved.Clone();
            BindConfigToControls();
        }
    }

    private void OnNameTextChanged(object sender, TextChangedEventArgs e)
    {
        if (isUpdating)
        {
            return;
        }

        currentConfig.Name = NameTextBox.Text;
    }

    private void OnNewConfigClick(object sender, Microsoft.UI.Xaml.RoutedEventArgs e)
    {
        isNewConfig = true;
        currentConfig = new LaunchGamePresetConfig
        {
            SettingsJson = currentSettingsSnapshotJson,
        };

        BindConfigToControls();
        NameTextBox.Focus(Microsoft.UI.Xaml.FocusState.Programmatic);
    }

    private void OnDeleteConfigClick(object sender, Microsoft.UI.Xaml.RoutedEventArgs e)
    {
        if (currentConfig.InnerId == Guid.Empty)
        {
            return;
        }

        Guid configId = currentConfig.InnerId;
        deletedConfigIds.Add(configId);
        savedConfigs = savedConfigs.Where(c => c.InnerId != configId).ToImmutableArray();

        isUpdating = true;
        try
        {
            PresetComboBox.ItemsSource = ItemsSourceHelper.Create(savedConfigs, savedConfigs.IsDefaultOrEmpty);
        }
        finally
        {
            isUpdating = false;
        }

        isNewConfig = false;
        currentConfig = savedConfigs.FirstOrDefault()?.Clone() ?? new LaunchGamePresetConfig
        {
            SettingsJson = currentSettingsSnapshotJson,
        };

        BindConfigToControls();
    }
}
