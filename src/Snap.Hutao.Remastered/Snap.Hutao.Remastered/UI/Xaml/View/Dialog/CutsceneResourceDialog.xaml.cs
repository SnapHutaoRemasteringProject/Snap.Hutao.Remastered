// Copyright (c) DGP Studio. All rights reserved.
// Licensed under the MIT license.

using CommunityToolkit.Common;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Snap.Hutao.Remastered.Factory.ContentDialog;
using Snap.Hutao.Remastered.Model.Metadata;
using Snap.Hutao.Remastered.Service.Game.Package.Resource;
using System.Collections.Immutable;

namespace Snap.Hutao.Remastered.UI.Xaml.View.Dialog;

public sealed partial class CutsceneResourceDialog : ContentDialog
{
    private readonly IContentDialogFactory contentDialogFactory;

    private ImmutableArray<CutsceneResource> resources = [];
    private bool isBulkSelecting;

    [GeneratedConstructor(InitializeComponent = true)]
    public partial CutsceneResourceDialog(IServiceProvider serviceProvider);

    /// <summary>
    /// Shows the list and returns what to remove or restore, or <see langword="null"/> when cancelled.
    /// Removing applies to the selected cutscenes that are not removed yet; restoring to those that are not on disk.
    /// </summary>
    public async ValueTask<CutsceneResourceRequest?> GetRequestAsync(ImmutableArray<CutsceneResource> resources)
    {
        await contentDialogFactory.TaskContext.SwitchToMainThreadAsync();
        this.resources = resources;

        SelectBoyButton.Content = SH.FormatViewDialogCutsceneResourceSelectTraveler(SH.ServiceGameCutsceneTravelerBoy);
        SelectGirlButton.Content = SH.FormatViewDialogCutsceneResourceSelectTraveler(SH.ServiceGameCutsceneTravelerGirl);
        ResourceListView.ItemsSource = ItemsSourceHelper.Create(resources, resources.IsDefaultOrEmpty);
        UpdateSummary();
        UpdateSelection();

        ContentDialogResult result = await contentDialogFactory.EnqueueAndShowAsync(this).ShowTask.ConfigureAwait(false);
        await contentDialogFactory.TaskContext.SwitchToMainThreadAsync();

        ImmutableArray<CutsceneResource> selected = GetSelectedResources();
        return result switch
        {
            ContentDialogResult.Primary => new(CutsceneResourceRequestKind.Remove, GetRemovable(selected)),
            ContentDialogResult.Secondary => new(CutsceneResourceRequestKind.Restore, GetRestorable(selected)),
            _ => null,
        };
    }

    private static ImmutableArray<CutsceneResource> GetRemovable(ImmutableArray<CutsceneResource> selected)
    {
        return [.. selected.Where(static resource => resource.State is not CutsceneResourceState.Removed)];
    }

    private static ImmutableArray<CutsceneResource> GetRestorable(ImmutableArray<CutsceneResource> selected)
    {
        return [.. selected.Where(static resource => resource.State is not CutsceneResourceState.Present)];
    }

    private ImmutableArray<CutsceneResource> GetSelectedResources()
    {
        return [.. ResourceListView.SelectedItems.OfType<CutsceneResource>()];
    }

    private void UpdateSummary()
    {
        long presentSize = resources.Where(static resource => resource.State is CutsceneResourceState.Present).Sum(static resource => resource.Size);
        long removedSize = resources.Where(static resource => resource.State is CutsceneResourceState.Removed).Sum(static resource => resource.Size);
        SummaryTextBlock.Text = SH.FormatViewDialogCutsceneResourceSummary(resources.Length, Converters.ToFileSizeString(presentSize), Converters.ToFileSizeString(removedSize));
    }

    private void UpdateSelection()
    {
        ImmutableArray<CutsceneResource> selected = GetSelectedResources();
        ImmutableArray<CutsceneResource> removable = GetRemovable(selected);
        ImmutableArray<CutsceneResource> restorable = GetRestorable(selected);

        IsPrimaryButtonEnabled = !removable.IsEmpty;
        IsSecondaryButtonEnabled = !restorable.IsEmpty;
        SelectionTextBlock.Text = SH.FormatViewDialogCutsceneResourceSelection(selected.Length, Converters.ToFileSizeString(removable.Sum(static resource => resource.Size)));
    }

    private void Select(Func<CutsceneResource, bool> predicate)
    {
        isBulkSelecting = true;
        try
        {
            ResourceListView.SelectedItems.Clear();
            foreach (CutsceneResource resource in resources)
            {
                if (predicate(resource))
                {
                    ResourceListView.SelectedItems.Add(resource);
                }
            }
        }
        finally
        {
            isBulkSelecting = false;
        }

        UpdateSelection();
    }

    private void OnSelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (isBulkSelecting)
        {
            return;
        }

        UpdateSelection();
    }

    private void OnSelectPresentClick(object sender, RoutedEventArgs e)
    {
        Select(static resource => resource.State is CutsceneResourceState.Present);
    }

    private void OnSelectBoyClick(object sender, RoutedEventArgs e)
    {
        Select(static resource => resource.Traveler is CutsceneTraveler.Boy && resource.State is CutsceneResourceState.Present);
    }

    private void OnSelectGirlClick(object sender, RoutedEventArgs e)
    {
        Select(static resource => resource.Traveler is CutsceneTraveler.Girl && resource.State is CutsceneResourceState.Present);
    }

    private void OnClearSelectionClick(object sender, RoutedEventArgs e)
    {
        Select(static _ => false);
    }
}
