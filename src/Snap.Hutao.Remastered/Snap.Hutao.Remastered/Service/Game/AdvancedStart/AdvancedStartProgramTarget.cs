// Copyright (c) Millennium-Science-Technology-R-D-Inst. All rights reserved.
// Licensed under the MIT license.

using System.IO;

namespace Snap.Hutao.Remastered.Service.Game.AdvancedStart;

public readonly struct AdvancedStartProgramTarget
{
    public const string AppsFolderPrefix = "shell:AppsFolder\\";

    private AdvancedStartProgramTarget(AdvancedStartProgramTargetKind kind, string value, string argument)
    {
        Kind = kind;
        Value = value;
        Argument = argument;
    }

    public AdvancedStartProgramTargetKind Kind { get; }

    public string Value { get; }

    public string Argument { get; }

    public static AdvancedStartProgramTarget Parse(string target)
    {
        ArgumentNullException.ThrowIfNull(target);
        string normalized = target.Trim();
        if (normalized.StartsWith(AppsFolderPrefix, StringComparison.OrdinalIgnoreCase))
        {
            return new(AdvancedStartProgramTargetKind.PackagedApplication, normalized, normalized[AppsFolderPrefix.Length..]);
        }

        if (normalized.StartsWith("shell:", StringComparison.OrdinalIgnoreCase))
        {
            return new(AdvancedStartProgramTargetKind.Shell, normalized, string.Empty);
        }

        string extension = Path.GetExtension(normalized);
        if (extension.Equals(".lnk", StringComparison.OrdinalIgnoreCase)
            || extension.Equals(".appref-ms", StringComparison.OrdinalIgnoreCase)
            || extension.Equals(".url", StringComparison.OrdinalIgnoreCase))
        {
            return new(AdvancedStartProgramTargetKind.Shortcut, normalized, string.Empty);
        }

        return new(AdvancedStartProgramTargetKind.Executable, normalized, string.Empty);
    }

    public static string CreatePackagedApplication(string appUserModelId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(appUserModelId);
        return $"{AppsFolderPrefix}{appUserModelId}";
    }
}
