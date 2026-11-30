// Copyright (c) DGP Studio. All rights reserved.
// Licensed under the MIT license.

using PasswordCharacterSet = DevWinUI.PasswordCharacterSet;
using PasswordGenerator = DevWinUI.PasswordGenerator;
using PasswordOptions = DevWinUI.PasswordOptions;
using PasswordStrengthLevel = DevWinUI.PasswordStrengthLevel;

namespace Snap.Hutao.Remastered.UI.Xaml.Control;

/// <summary>
/// Maps the DevWinUI password strength score to the values a password dialog displays
/// and enforces. Passwords shorter than eight characters stay unacceptable regardless of
/// their character variety because the passport server rejects them.
/// </summary>
internal static class PasswordStrengthPresenter
{
    internal const int MinimumLength = 8;

    internal static string Generate()
    {
        return new PasswordGenerator().Generate(new PasswordOptions
        {
            Length = 16,
            CharacterSets = PasswordCharacterSet.UpperCase | PasswordCharacterSet.LowerCase | PasswordCharacterSet.Numbers | PasswordCharacterSet.Special,
            EnsureEachSelectedSet = true,
            ExcludeAmbiguousCharacters = true,
        });
    }

    internal static (double Value, string Text, bool IsAcceptable) Present(string? password)
    {
        string value = password ?? string.Empty;
        PasswordStrengthLevel level = PasswordGenerator.GetPasswordStrength(value);

        double strengthValue = level switch
        {
            PasswordStrengthLevel.VeryStrong => 4D,
            PasswordStrengthLevel.Strong => 3D,
            PasswordStrengthLevel.Normal => 2D,
            PasswordStrengthLevel.Weak => 1D,
            _ => 0D,
        };

        string text = level switch
        {
            PasswordStrengthLevel.VeryStrong => SH.ViewPageHutaoPassportPasswordStrengthVeryStrong,
            PasswordStrengthLevel.Strong => SH.ViewPageHutaoPassportPasswordStrengthStrong,
            PasswordStrengthLevel.Normal => SH.ViewPageHutaoPassportPasswordStrengthNormal,
            PasswordStrengthLevel.Weak => SH.ViewPageHutaoPassportPasswordStrengthWeak,
            _ => SH.ViewPageHutaoPassportPasswordStrengthVeryWeak,
        };

        bool isAcceptable = value.Length >= MinimumLength && level is not (PasswordStrengthLevel.Weak or PasswordStrengthLevel.VeryWeak);
        return (strengthValue, text, isAcceptable);
    }
}
