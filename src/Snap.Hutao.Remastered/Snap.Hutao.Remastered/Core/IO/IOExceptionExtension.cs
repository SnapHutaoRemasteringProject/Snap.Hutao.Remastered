// Copyright (c) DGP Studio. All rights reserved.
// Licensed under the MIT license.

using Snap.Hutao.Remastered.Win32;
using Snap.Hutao.Remastered.Win32.Foundation;
using System.IO;

namespace Snap.Hutao.Remastered.Core.IO;

internal static class IOExceptionExtension
{
    extension(IOException exception)
    {
        /// <summary>
        /// Whether another process holds the file: ERROR_SHARING_VIOLATION or ERROR_LOCK_VIOLATION.
        /// </summary>
        public bool IsSharingOrLockViolation()
        {
            return HutaoNative.IsWin32(exception.HResult, [WIN32_ERROR.ERROR_SHARING_VIOLATION, WIN32_ERROR.ERROR_LOCK_VIOLATION]);
        }
    }
}
