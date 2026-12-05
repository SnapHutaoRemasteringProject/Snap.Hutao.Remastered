// Copyright (c) Millennium-Science-Technology-R&D-Inst. All rights reserved.
// Licensed under the MIT license.

using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using System.Runtime.CompilerServices;
using WinUI.LiquidGlass;
using XamlControl = Microsoft.UI.Xaml.Controls.Control;

namespace Snap.Hutao.Remastered.UI.Xaml.Control.Theme;

/// <summary>
/// Restores the drag interaction of the native toggle switch appearance.
/// <see cref="LiquidGlassToggleSwitch"/> derives from ToggleButton, so the native
/// template hosts a <see cref="Thumb"/> over the switch area and this type moves the
/// knob with the pointer and toggles the switch when the drag ends past the middle of
/// the track. The glass template implements the same interaction itself; the thumb only
/// exists in the native template.
/// </summary>
internal static class NativeToggleSwitchDrag
{
    private const string ThumbName = "NativeSwitchThumb";
    private const string KnobName = "NativeSwitchKnob";
    private const string DraggingOffState = "DraggingOff";
    private const string DraggingOnState = "DraggingOn";
    private const double FallbackTravel = 20.0;

    private static readonly ConditionalWeakTable<LiquidGlassToggleSwitch, DragState> States = new();

    internal static void Attach(LiquidGlassToggleSwitch toggleSwitch)
    {
        if (States.TryGetValue(toggleSwitch, out DragState? existing))
        {
            existing.SyncThumb();
            return;
        }

        DragState state = new(toggleSwitch);
        States.Add(toggleSwitch, state);

        // Applying the native style replaces the template with the one containing the
        // switch thumb, and reloading the control recreates its visual children.
        toggleSwitch.RegisterPropertyChangedCallback(XamlControl.TemplateProperty, state.OnTemplateChanged);
        toggleSwitch.AddHandler(UIElement.PointerEnteredEvent, new PointerEventHandler(state.OnPointerStateChanged), true);
        toggleSwitch.AddHandler(UIElement.PointerExitedEvent, new PointerEventHandler(state.OnPointerStateChanged), true);
        state.SyncThumb();
    }

    private sealed class DragState
    {
        private readonly LiquidGlassToggleSwitch toggleSwitch;
        private Thumb? thumb;
        private bool watchesLayout;
        private bool isDragging;
        private bool wasDragged;
        private double offset;

        internal DragState(LiquidGlassToggleSwitch toggleSwitch)
        {
            this.toggleSwitch = toggleSwitch;
        }

        internal void OnTemplateChanged(DependencyObject sender, DependencyProperty property)
        {
            // The visual children of a new template only exist after the next layout pass.
            toggleSwitch.DispatcherQueue.TryEnqueue(DispatcherQueuePriority.Low, SyncThumb);
            SyncThumb();
        }

        internal void SyncThumb()
        {
            Thumb? current = FindDescendant(toggleSwitch, ThumbName) as Thumb;
            if (!ReferenceEquals(current, thumb))
            {
                // A template change cancels any drag that was in progress on the old thumb.
                isDragging = false;
                wasDragged = false;

                if (thumb is { } previous)
                {
                    previous.DragStarted -= OnDragStarted;
                    previous.DragDelta -= OnDragDelta;
                    previous.DragCompleted -= OnDragCompleted;
                    previous.Tapped -= OnTapped;
                }

                thumb = current;

                if (thumb is not null)
                {
                    thumb.DragStarted += OnDragStarted;
                    thumb.DragDelta += OnDragDelta;
                    thumb.DragCompleted += OnDragCompleted;
                    thumb.Tapped += OnTapped;
                }
            }

            UpdateLayoutWatch();
        }

        private void UpdateLayoutWatch()
        {
            bool watch = thumb is null && toggleSwitch.IsLoaded && !MaterialAppearance.IsGlass(toggleSwitch);
            if (watch == watchesLayout) return;

            watchesLayout = watch;
            if (watch)
            {
                toggleSwitch.LayoutUpdated += OnLayoutUpdated;
            }
            else
            {
                toggleSwitch.LayoutUpdated -= OnLayoutUpdated;
            }
        }

        private void OnLayoutUpdated(object? sender, object args)
        {
            SyncThumb();
        }

        private void OnDragStarted(object sender, DragStartedEventArgs args)
        {
            if (MaterialAppearance.IsGlass(toggleSwitch)) return;

            TranslateTransform? transform = GetKnobTransform();
            if (transform is null) return;

            // Focus first: ButtonBase re-evaluates its visual state on focus and would
            // otherwise leave the dragging state again.
            toggleSwitch.Focus(FocusState.Pointer);

            // Read the current animated position before entering the dragging state:
            // leaving the checked/normal state stops its knob storyboard and reverts the
            // translation to its default.
            double current = Math.Clamp(transform.X, 0.0, GetTravel());
            isDragging = true;
            wasDragged = false;
            offset = current;

            transform.ClearValue(TranslateTransform.XProperty);
            EnterDraggingState(transform);
        }

        private void OnDragDelta(object sender, DragDeltaEventArgs args)
        {
            if (!isDragging) return;

            double change = args.HorizontalChange;
            if (change == 0.0) return;

            wasDragged = true;
            offset = Math.Clamp(offset + change, 0.0, GetTravel());

            TranslateTransform? transform = GetKnobTransform();
            if (transform is null) return;

            EnterDraggingState(transform);
        }

        private void OnDragCompleted(object sender, DragCompletedEventArgs args)
        {
            if (!isDragging) return;
            isDragging = false;

            if (args.Canceled || !wasDragged)
            {
                // A press without horizontal movement is a tap; the thumb's Tapped
                // event toggles the switch. Keep the translation so the state storyboard
                // animates the knob from its current position.
                RestoreVisualState();
                return;
            }

            bool isOn = toggleSwitch.IsOn;
            bool toggled = isOn ? offset <= GetTravel() / 2 : offset >= GetTravel() / 2;

            if (toggled)
            {
                toggleSwitch.IsOn = !isOn;
            }
            else
            {
                RestoreVisualState();
            }
        }

        private void OnTapped(object sender, TappedRoutedEventArgs args)
        {
            if (isDragging) return;

            toggleSwitch.IsOn = !toggleSwitch.IsOn;
        }

        internal void OnPointerStateChanged(object sender, PointerRoutedEventArgs args)
        {
            if (!isDragging) return;

            // ButtonBase changes its visual state from pointer enter/exit. Keep the
            // switch in the dragging state and the knob under the pointer.
            TranslateTransform? transform = GetKnobTransform();
            if (transform is null) return;

            EnterDraggingState(transform);
        }

        private void EnterDraggingState(TranslateTransform transform)
        {
            VisualStateManager.GoToState(toggleSwitch, toggleSwitch.IsOn ? DraggingOnState : DraggingOffState, false);
            transform.X = offset;
        }

        private void RestoreVisualState()
        {
            VisualStateManager.GoToState(toggleSwitch, GetRestingState(), true);
        }

        private string GetRestingState()
        {
            if (!toggleSwitch.IsEnabled) return toggleSwitch.IsOn ? "CheckedDisabled" : "Disabled";
            if (toggleSwitch.IsPointerOver) return toggleSwitch.IsOn ? "CheckedPointerOver" : "PointerOver";
            return toggleSwitch.IsOn ? "Checked" : "Normal";
        }

        private TranslateTransform? GetKnobTransform()
        {
            return FindDescendant(toggleSwitch, KnobName) is { RenderTransform: TranslateTransform transform } ? transform : null;
        }

        private double GetTravel()
        {
            if (FindDescendant(toggleSwitch, KnobName) is { } knob)
            {
                if (VisualTreeHelper.GetParent(knob) is FrameworkElement track && track.ActualWidth > knob.ActualWidth)
                {
                    return track.ActualWidth - knob.ActualWidth;
                }
            }

            return FallbackTravel;
        }

        private static FrameworkElement? FindDescendant(DependencyObject root, string name)
        {
            int count = VisualTreeHelper.GetChildrenCount(root);
            for (int index = 0; index < count; index++)
            {
                DependencyObject child = VisualTreeHelper.GetChild(root, index);
                if (child is FrameworkElement element && element.Name == name)
                {
                    return element;
                }

                if (FindDescendant(child, name) is { } descendant)
                {
                    return descendant;
                }
            }

            return null;
        }
    }
}
