// Copyright (c) DGP Studio. All rights reserved.
// Licensed under the MIT license.

using CommunityToolkit.WinUI.Behaviors;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Windows.System;

namespace Snap.Hutao.Remastered.UI.Xaml.Behavior;

/// <summary>
/// Completes the domain of a partially typed e-mail address inside the text box. The
/// completion is appended as selected text, so typing the next character replaces it and
/// keeping it (or pressing Right) accepts it. Only the part after '@' is completed, a
/// local part still being typed is never submitted as an address on its own.
/// </summary>
internal sealed partial class EmailInlineCompletionBehavior : BehaviorBase<TextBox>
{
    private static readonly string[] Domains =
    [
        "qq.com",
        "163.com",
        "126.com",
        "gmail.com",
        "outlook.com",
        "hotmail.com",
        "live.com",
        "yahoo.com",
        "icloud.com",
        "foxmail.com",
        "sina.com",
        "snaphutaorp.org",
    ];

    private bool isDeleteKeyDown;
    private bool suppressTextChanged;

    protected override bool Initialize()
    {
        if (!base.Initialize())
        {
            return false;
        }

        isDeleteKeyDown = false;
        suppressTextChanged = false;
        AssociatedObject.PreviewKeyDown += OnPreviewKeyDown;
        AssociatedObject.PreviewKeyUp += OnPreviewKeyUp;
        AssociatedObject.TextChanged += OnTextChanged;
        return true;
    }

    protected override bool Uninitialize()
    {
        AssociatedObject.PreviewKeyDown -= OnPreviewKeyDown;
        AssociatedObject.PreviewKeyUp -= OnPreviewKeyUp;
        AssociatedObject.TextChanged -= OnTextChanged;
        return base.Uninitialize();
    }

    private static bool IsDeleteKey(VirtualKey key)
    {
        return key is VirtualKey.Back or VirtualKey.Delete;
    }

    private void OnPreviewKeyDown(object sender, KeyRoutedEventArgs args)
    {
        if (IsDeleteKey(args.Key))
        {
            isDeleteKeyDown = true;
        }
    }

    private void OnPreviewKeyUp(object sender, KeyRoutedEventArgs args)
    {
        if (IsDeleteKey(args.Key))
        {
            isDeleteKeyDown = false;
        }
    }

    private void OnTextChanged(object sender, TextChangedEventArgs args)
    {
        if (suppressTextChanged)
        {
            return;
        }

        string text = AssociatedObject.Text ?? string.Empty;

        // Backspace/Delete must never complete again: deleting one character of a
        // domain leaves another prefix of a known domain (abc@qq.com -> abc@qq.co) and
        // the completion would immediately replace the deleted character. Only a real
        // Backspace/Delete key may suppress the completion; a shorter text is not enough
        // to tell deletion apart from typing over the selected completion (typing "q"
        // over the selected "q.com" also produces the shorter text "abc@q").
        bool isDeleting = isDeleteKeyDown;
        isDeleteKeyDown = false;

        if (isDeleting)
        {
            return;
        }

        if (GetSuggestion(text) is not { } suggestion)
        {
            return;
        }

        suppressTextChanged = true;
        try
        {
            AssociatedObject.Text = suggestion;
            AssociatedObject.SelectionStart = text.Length;
            AssociatedObject.SelectionLength = suggestion.Length - text.Length;
        }
        finally
        {
            suppressTextChanged = false;
        }
    }

    private static string? GetSuggestion(string text)
    {
        if (text.Length is 0)
        {
            return null;
        }

        // Addresses typed here are ASCII. Skipping anything else leaves IME composition
        // (for example a Chinese local part) untouched.
        if (text.Any(static c => c > '\u007F' || char.IsWhiteSpace(c)))
        {
            return null;
        }

        int at = text.IndexOf('@');
        if (at < 0 || text.IndexOf('@', at + 1) >= 0)
        {
            return null;
        }

        string domain = text[(at + 1)..];
        if (domain.Length > 40)
        {
            return null;
        }

        foreach (string candidate in Domains)
        {
            if (!candidate.StartsWith(domain, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            return candidate.Length == domain.Length ? null : text + candidate[domain.Length..];
        }

        return null;
    }
}
