// Copyright (c) Millennium-Science-Technology-R-D-Inst. All rights reserved.
// Licensed under the MIT license.

using Snap.Hutao.Remastered.Factory.Process;
using System.IO;

namespace Snap.Hutao.Remastered.Service.Game.AdvancedStart;

[Service(ServiceLifetime.Singleton, typeof(IAdvancedStartProgramLauncher))]
public sealed class AdvancedStartProgramLauncher : IAdvancedStartProgramLauncher
{
    public bool IsAvailable(string target)
    {
        if (string.IsNullOrWhiteSpace(target))
        {
            return false;
        }

        AdvancedStartProgramTarget programTarget = AdvancedStartProgramTarget.Parse(target);
        return programTarget.Kind switch
        {
            // Packaged apps are addressed by their AUMID and are not backed by an accessible executable path.
            AdvancedStartProgramTargetKind.PackagedApplication => !string.IsNullOrWhiteSpace(programTarget.Argument),
            // Shell namespace targets are resolved by the shell rather than by checking a file path.
            AdvancedStartProgramTargetKind.Shell => true,
            // Shortcuts and executables are resolved by ShellExecute.
            _ => IsFileTargetAvailable(programTarget.Value),
        };
    }

    public void Launch(string target)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(target);

        AdvancedStartProgramTarget programTarget = AdvancedStartProgramTarget.Parse(target);
        switch (programTarget.Kind)
        {
            case AdvancedStartProgramTargetKind.PackagedApplication:
                // Activate the packaged app by AUMID through the shell so the install location never has to be accessed.
                ProcessFactory.StartUsingShellExecute(string.Empty, programTarget.Value);
                break;
            case AdvancedStartProgramTargetKind.Shell:
                // Let the shell resolve shell namespace targets.
                ProcessFactory.StartUsingShellExecute(string.Empty, programTarget.Value);
                break;
            default:
                // ShellExecute handles both executable paths and shortcut files with their saved arguments.
                ProcessFactory.StartUsingShellExecute(string.Empty, programTarget.Value);
                break;
        }
    }

    private static bool IsFileTargetAvailable(string path)
    {
        if (File.Exists(path))
        {
            return true;
        }

        try
        {
            FileAttributes attributes = File.GetAttributes(path);
            return (attributes & FileAttributes.Directory) == 0;
        }
        catch (FileNotFoundException)
        {
            return false;
        }
        catch (DirectoryNotFoundException)
        {
            return false;
        }
        catch (UnauthorizedAccessException)
        {
            // The path may exist but deny directory/file access while ShellExecute can still resolve it.
            return true;
        }
        catch (IOException)
        {
            return true;
        }
        catch (ArgumentException)
        {
            return false;
        }
        catch (NotSupportedException)
        {
            return false;
        }
    }
}
