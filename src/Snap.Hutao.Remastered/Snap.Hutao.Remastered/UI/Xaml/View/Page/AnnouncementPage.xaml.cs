// Copyright (c) DGP Studio. All rights reserved.
// Licensed under the MIT license.

using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls.Primitives;
using Snap.Hutao.Remastered.UI.Xaml.Control;
using Snap.Hutao.Remastered.ViewModel.Home;
using Snap.Hutao.Remastered.Web.Hoyolab.Hk4e.Common.Announcement;
using System.Runtime.CompilerServices;

namespace Snap.Hutao.Remastered.UI.Xaml.View.Page;

public sealed partial class AnnouncementPage : ScopedPage
{
    private readonly DispatcherQueueTimer announcementTimer;

    public AnnouncementPage()
    {
        InitializeComponent();
        announcementTimer = DispatcherQueue.CreateTimer();
        announcementTimer.Interval = TimeSpan.FromMinutes(1);
        Loaded += OnPageLoaded;
        Unloaded += OnPageUnloaded;
    }

    protected override void LoadingOverride()
    {
        InitializeDataContext<AnnouncementViewModel>();
    }

    public new AnnouncementViewModel DataContext { get => Unsafe.As<AnnouncementViewModel>(base.DataContext); set => base.DataContext = value; }

    private void OnPageLoaded(object sender, RoutedEventArgs args)
    {
        announcementTimer.Tick += OnAnnouncementTimerTick;
        OnAnnouncementTimerTick(announcementTimer, args);
        announcementTimer.Start();
    }

    private void OnPageUnloaded(object sender, RoutedEventArgs args)
    {
        announcementTimer.Stop();
        announcementTimer.Tick -= OnAnnouncementTimerTick;
    }

    private void OnAnnouncementTimerTick(DispatcherQueueTimer sender, object args)
    {
        if (base.DataContext is not AnnouncementViewModel { Announcement: { } wrapper } || wrapper.List.IsDefaultOrEmpty)
        {
            return;
        }

        foreach (AnnouncementListWrapper category in wrapper.List)
        {
            if (category.List.IsDefaultOrEmpty)
            {
                continue;
            }

            foreach (Announcement announcement in category.List)
            {
                if (announcement.Type == 1)
                {
                    announcement.RefreshActivityTime();
                }
            }
        }
    }

    private AnnouncementListWrapper? GetAnnouncementCategory(AnnouncementWrapper? wrapper, int index)
    {
        return wrapper is not null && !wrapper.List.IsDefaultOrEmpty && (uint)index < (uint)wrapper.List.Length
            ? wrapper.List[index]
            : null;
    }

    private string? GetAnnouncementHeader(AnnouncementWrapper? wrapper, int index)
    {
        return wrapper?.TypeList is { } types && (uint)index < (uint)types.Count
            ? types[index].MI18NName
            : null;
    }

    // A DataTemplate has its own binding scope. Give its button the existing
    // command directly so ButtonBase retains async CanExecute handling.
    [WinRT.DynamicWindowsRuntimeCast(typeof(global::Microsoft.UI.Xaml.Controls.Primitives.ButtonBase))]
    private void OnCopyCodeLoaded(object sender, RoutedEventArgs args)
    {
        if (sender is ButtonBase button && base.DataContext is AnnouncementViewModel viewModel)
        {
            button.Command = viewModel.CopyCodeCommand;
        }
    }

    [WinRT.DynamicWindowsRuntimeCast(typeof(global::Microsoft.UI.Xaml.Controls.Primitives.ButtonBase))]
    private void OnCopyCodeUnloaded(object sender, RoutedEventArgs args)
    {
        if (sender is ButtonBase button)
        {
            button.Command = null;
        }
    }
}
