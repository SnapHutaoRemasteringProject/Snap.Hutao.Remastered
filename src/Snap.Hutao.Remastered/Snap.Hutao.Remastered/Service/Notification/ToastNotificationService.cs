// Copyright (c) DGP Studio. All rights reserved.
// Licensed under the MIT license.

using Microsoft.Windows.AppNotifications;
using Snap.Hutao.Remastered.Core.LifeCycle.InterProcess;
using Snap.Hutao.Remastered.Core.LifeCycle.InterProcess.Model;

namespace Snap.Hutao.Remastered.Service.Notification;

[Service(ServiceLifetime.Singleton, typeof(IToastNotificationService))]
public sealed partial class ToastNotificationService : IToastNotificationService
{
    public void Show(string rawXml, bool suppressDisplay = false)
    {
        if (Environment.IsPrivilegedProcess)
        {
            // The app notification API is unavailable to elevated processes, so a persistent
            // unelevated host shows the toast and forwards its activation back to us.
            ToastNotificationHostClient.Show(new ToastNotificationRequest(rawXml, suppressDisplay));
            return;
        }

        AppNotification notification = new(rawXml)
        {
            SuppressDisplay = suppressDisplay,
        };
        AppNotificationManager.Default.Show(notification);
    }

    public void ShowText(string text)
    {
        string encoded = System.Net.WebUtility.HtmlEncode(text);
        string rawXml = $"""<toast><visual><binding template="ToastGeneric"><text>{encoded}</text></binding></visual></toast>""";
        Show(rawXml);
    }
}
