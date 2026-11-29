// Copyright (c) DGP Studio. All rights reserved.
// Licensed under the MIT license.

using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using WinUI.LiquidGlass;

namespace Snap.Hutao.Remastered.UI.Xaml.Control;

/// <summary>
/// Applies a reveal state to both halves of a password material swap. The liquid glass
/// password box hosts a native <see cref="PasswordBox"/>, so the mode must be mirrored
/// onto it as well.
/// </summary>
internal static class PasswordRevealHelper
{
    private const string RevealGlyphKey = "FontIconContentViewPassword";
    private const string HideGlyphKey = "FontIconContentHidePassword";

    internal static void Apply(ToggleButton toggleButton, FontIcon icon, PasswordBox nativePasswordBox, LiquidGlassPasswordBox glassPasswordBox)
    {
        bool isRevealed = toggleButton.IsChecked is true;

        icon.Glyph = GetGlyph(isRevealed ? HideGlyphKey : RevealGlyphKey);
        ToolTipService.SetToolTip(toggleButton, isRevealed ? SH.ViewPageHutaoPassportPasswordHideAction : SH.ViewPageHutaoPassportPasswordRevealAction);

        Apply(nativePasswordBox, isRevealed);
        Apply(glassPasswordBox, isRevealed);
    }

    internal static void Apply(PasswordBox passwordBox, bool isRevealed)
    {
        passwordBox.PasswordRevealMode = isRevealed ? PasswordRevealMode.Visible : PasswordRevealMode.Hidden;
    }

    internal static void Apply(LiquidGlassPasswordBox passwordBox, bool isRevealed)
    {
        if (passwordBox.InnerPasswordBox is { } innerPasswordBox)
        {
            Apply(innerPasswordBox, isRevealed);
        }
    }

    private static string GetGlyph(string key)
    {
        return Application.Current.Resources.TryGetValue(key, out object value) && value is string glyph ? glyph : string.Empty;
    }
}
