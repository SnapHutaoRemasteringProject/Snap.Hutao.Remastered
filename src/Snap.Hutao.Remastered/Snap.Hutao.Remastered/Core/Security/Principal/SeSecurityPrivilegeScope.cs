// Copyright (c) DGP Studio. All rights reserved.
// Licensed under the MIT license.

using System.Runtime.InteropServices;

namespace Snap.Hutao.Remastered.Core.Security.Principal;

/// <summary>
/// Enables the SE_SECURITY_NAME privilege for the lifetime of the scope. Creating a named
/// object with a system ACL - needed to give the private pipe a medium integrity label so a
/// non-elevated launch can connect to an elevated instance - requires the privilege, and an
/// elevated token holds it without enabling it.
/// </summary>
internal sealed unsafe partial class SeSecurityPrivilegeScope : IDisposable
{
    private const string PrivilegeName = "SeSecurityPrivilege";
    private const uint TokenAdjustPrivileges = 0x0020;
    private const uint TokenQuery = 0x0008;
    private const uint SePrivilegeEnabled = 0x0002;
    private const int ErrorNotAllAssigned = 1300;

    private nint tokenHandle;
    private Luid luid;
    private bool wasEnabled;

    private SeSecurityPrivilegeScope(nint tokenHandle, Luid luid, bool wasEnabled)
    {
        this.tokenHandle = tokenHandle;
        this.luid = luid;
        this.wasEnabled = wasEnabled;
    }

    public static SeSecurityPrivilegeScope? TryEnable()
    {
        Luid privilege;
        fixed (char* name = PrivilegeName)
        {
            if (LookupPrivilegeValueW(null, name, out privilege) is 0)
            {
                return null;
            }
        }

        if (OpenProcessToken(GetCurrentProcess(), TokenAdjustPrivileges | TokenQuery, out nint token) is 0)
        {
            return null;
        }

        TokenPrivileges state = new()
        {
            PrivilegeCount = 1,
            Privileges = new() { Luid = privilege, Attributes = SePrivilegeEnabled },
        };

        TokenPrivileges previous = default;
        if (AdjustTokenPrivileges(token, 0, ref state, (uint)sizeof(TokenPrivileges), ref previous, out _) is 0
            || Marshal.GetLastPInvokeError() is ErrorNotAllAssigned)
        {
            _ = CloseHandle(token);
            return null;
        }

        bool wasEnabled = previous.PrivilegeCount > 0 && (previous.Privileges.Attributes & SePrivilegeEnabled) is not 0;
        return new(token, privilege, wasEnabled);
    }

    public void Dispose()
    {
        if (tokenHandle is 0)
        {
            return;
        }

        if (!wasEnabled)
        {
            TokenPrivileges state = new()
            {
                PrivilegeCount = 1,
                Privileges = new() { Luid = luid, Attributes = 0 },
            };

            TokenPrivileges previous = default;
            _ = AdjustTokenPrivileges(tokenHandle, 0, ref state, (uint)sizeof(TokenPrivileges), ref previous, out _);
        }

        _ = CloseHandle(tokenHandle);
        tokenHandle = 0;
    }

    [LibraryImport("advapi32.dll", EntryPoint = "LookupPrivilegeValueW", SetLastError = true)]
    private static partial int LookupPrivilegeValueW(char* systemName, char* name, out Luid luid);

    [LibraryImport("advapi32.dll", SetLastError = true)]
    private static partial int OpenProcessToken(nint processHandle, uint desiredAccess, out nint tokenHandle);

    [LibraryImport("advapi32.dll", SetLastError = true)]
    private static partial int AdjustTokenPrivileges(nint tokenHandle, int disableAllPrivileges, ref TokenPrivileges newState, uint bufferLength, ref TokenPrivileges previousState, out uint returnLength);

    [LibraryImport("kernel32.dll")]
    private static partial nint GetCurrentProcess();

    [LibraryImport("kernel32.dll", SetLastError = true)]
    private static partial int CloseHandle(nint handle);

    [StructLayout(LayoutKind.Sequential)]
    private struct Luid
    {
        public uint LowPart;
        public uint HighPart;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct LuidAndAttributes
    {
        public Luid Luid;
        public uint Attributes;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct TokenPrivileges
    {
        public uint PrivilegeCount;
        public LuidAndAttributes Privileges;
    }
}
