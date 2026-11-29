// Copyright (c) DGP Studio. All rights reserved.
// Licensed under the MIT license.

using CommunityToolkit.WinUI.Behaviors;
using Microsoft.UI.Xaml;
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

    private string previousText = string.Empty;
    private int previousSelectionStart;
    private int previousSelectionLength;
    private bool isDeleteKeyDown;
    private bool suppressTextChanged;

    protected override bool Initialize()
    {
        if (!base.Initialize())
        {
            return false;
        }

        previousText = AssociatedObject.Text ?? string.Empty;
        previousSelectionStart = AssociatedObject.SelectionStart;
        previousSelectionLength = AssociatedObject.SelectionLength;
        isDeleteKeyDown = false;
        suppressTextChanged = false;
        AssociatedObject.PreviewKeyDown += OnPreviewKeyDown;
        AssociatedObject.PreviewKeyUp += OnPreviewKeyUp;
        AssociatedObject.TextChanged += OnTextChanged;
        AssociatedObject.SelectionChanged += OnSelectionChanged;
        return true;
    }

    protected override bool Uninitialize()
    {
        AssociatedObject.PreviewKeyDown -= OnPreviewKeyDown;
        AssociatedObject.PreviewKeyUp -= OnPreviewKeyUp;
        AssociatedObject.TextChanged -= OnTextChanged;
        AssociatedObject.SelectionChanged -= OnSelectionChanged;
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

    // The selection a user edit starts from only exists before the edit, and SelectionChanged
    // also reports the collapsed selection the edit leaves behind. Record it only while the
    // text still matches the last edit, so the selection of an edit already in flight survives.
    private void OnSelectionChanged(object sender, RoutedEventArgs args)
    {
        if (suppressTextChanged)
        {
            return;
        }

        if (!string.Equals(AssociatedObject.Text ?? string.Empty, previousText, StringComparison.Ordinal))
        {
            return;
        }

        previousSelectionStart = AssociatedObject.SelectionStart;
        previousSelectionLength = AssociatedObject.SelectionLength;
    }

    private void OnTextChanged(object sender, TextChangedEventArgs args)
    {
        if (suppressTextChanged)
        {
            return;
        }

        string text = AssociatedObject.Text ?? string.Empty;

        // Backspace/Delete must never complete again: deleting one character of a domain
        // leaves another prefix of a known domain (abc@qq.com -> abc@qq.co) and the
        // completion would immediately replace the deleted character. Only a real
        // Backspace/Delete key may suppress the completion; a shorter text is not enough
        // to tell deletion apart from typing over the selected completion (typing "q" over
        // the selected "q.com" also produces the shorter text "abc@qq").
        bool isDeleting = isDeleteKeyDown || IsDeletion(text);
        isDeleteKeyDown = false;

        if (isDeleting || GetSuggestion(text) is not { } suggestion)
        {
            RememberState(text);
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

        previousText = suggestion;
        previousSelectionStart = text.Length;
        previousSelectionLength = suggestion.Length - text.Length;
    }

    // Cut, context menu Undo, drag moves and the touch keyboard never raise a
    // Backspace/Delete key event, so the edit itself has to show that it only removed text.
    // Typing over the selected completion replaces the selection with at least one character,
    // which is the only editing operation that legitimately shortens the text.
    private bool IsDeletion(string text)
    {
        if (text.Length > previousText.Length)
        {
            return false;
        }

        int start = Math.Clamp(previousSelectionStart, 0, previousText.Length);
        int removedLength = Math.Clamp(previousSelectionLength, 0, previousText.Length - start);
        int tailLength = previousText.Length - start - removedLength;

        // The number of characters that stand where the selection used to be; zero means the
        // selection was deleted, and a negative value means even more text disappeared.
        int insertedLength = text.Length - start - tailLength;
        if (insertedLength <= 0)
        {
            return true;
        }

        // A stale selection position (the caret moved without changing the text) does not
        // describe this edit; treat anything that does not fit it as a deletion so deleted
        // text is never completed again.
        return !text.AsSpan().StartsWith(previousText.AsSpan(0, start), StringComparison.Ordinal)
            || !text.AsSpan(start + insertedLength).SequenceEqual(previousText.AsSpan(start + removedLength));
    }

    private void RememberState(string text)
    {
        previousText = text;
        previousSelectionStart = AssociatedObject.SelectionStart;
        previousSelectionLength = AssociatedObject.SelectionLength;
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
