// Copyright (c) DGP Studio. All rights reserved.
// Licensed under the MIT license.

using System.Runtime.InteropServices;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.Security;

namespace Snap.Hutao.Remastered.Core.Security.Principal;

/// <summary>
/// Enables the SE_SECURITY_NAME privilege for the lifetime of the scope. Creating a named
/// object with a system ACL - needed to give the private pipe a medium integrity label so a
/// non-elevated launch can connect to an elevated instance - requires the privilege, and an
/// elevated token holds it without enabling it.
/// </summary>
internal sealed unsafe class SeSecurityPrivilegeScope : IDisposable
{
    private const string PrivilegeName = "SeSecurityPrivilege";

    private HANDLE tokenHandle;
    private LUID luid;
    private bool changed;

    private SeSecurityPrivilegeScope(HANDLE tokenHandle, LUID luid, bool changed)
    {
        this.tokenHandle = tokenHandle;
        this.luid = luid;
        this.changed = changed;
    }

    public static SeSecurityPrivilegeScope? TryEnable()
    {
        LUID privilege;
        fixed (char* name = PrivilegeName)
        {
            if (!PInvoke.LookupPrivilegeValue(default, name, &privilege))
            {
                return null;
            }
        }

        if (!PInvoke.OpenProcessToken(PInvoke.GetCurrentProcess(), TOKEN_ACCESS_MASK.TOKEN_ADJUST_PRIVILEGES | TOKEN_ACCESS_MASK.TOKEN_QUERY, out HANDLE token))
        {
            return null;
        }

        TOKEN_PRIVILEGES state = default;
        state.PrivilegeCount = 1;
        state.Privileges.e0 = new() { Luid = privilege, Attributes = TOKEN_PRIVILEGES_ATTRIBUTES.SE_PRIVILEGE_ENABLED };

        TOKEN_PRIVILEGES previous = default;
        uint previousLength;
        if (!PInvoke.AdjustTokenPrivileges(token, false, &state, (uint)sizeof(TOKEN_PRIVILEGES), &previous, &previousLength)
            || Marshal.GetLastPInvokeError() is (int)WIN32_ERROR.ERROR_NOT_ALL_ASSIGNED)
        {
            _ = PInvoke.CloseHandle(token);
            return null;
        }

        // PreviousState contains only privileges whose attributes actually changed.
        return new(token, privilege, previous.PrivilegeCount > 0);
    }

    public void Dispose()
    {
        if (tokenHandle.IsNull)
        {
            return;
        }

        if (changed)
        {
            TOKEN_PRIVILEGES state = default;
            state.PrivilegeCount = 1;
            state.Privileges.e0 = new() { Luid = luid, Attributes = 0 };

            _ = PInvoke.AdjustTokenPrivileges(tokenHandle, false, &state, (uint)sizeof(TOKEN_PRIVILEGES), null, null);
        }

        _ = PInvoke.CloseHandle(tokenHandle);
        tokenHandle = default;
    }
}
