// Copyright (c) Millennium-Science-Technology-R-D-Inst. All rights reserved.
// Licensed under the MIT license.

using CommunityToolkit.Mvvm.ComponentModel;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Media.Imaging;
using Snap.Hutao.Remastered.Service.Game.AdvancedStart.Model;

namespace Snap.Hutao.Remastered.UI.Xaml.View.Dialog;

public sealed class InstalledApplicationPickerItem : ObservableObject
{
    private BitmapImage? icon;

    public InstalledApplicationPickerItem(InstalledApplication application, BitmapImage? icon)
    {
        Application = application;
        this.icon = icon;
    }

    public InstalledApplication Application { get; }

    public string Name => Application.Name;

    public string LaunchTarget => Application.LaunchTarget;

    public BitmapImage? Icon
    {
        get => icon;
        set
        {
            if (SetProperty(ref icon, value))
            {
                OnPropertyChanged(nameof(IconVisibility));
                OnPropertyChanged(nameof(FallbackIconVisibility));
            }
        }
    }

    public Visibility IconVisibility => Icon is null ? Visibility.Collapsed : Visibility.Visible;

    public Visibility FallbackIconVisibility => Icon is null ? Visibility.Visible : Visibility.Collapsed;
}
