// Copyright (c) DGP Studio. All rights reserved.
// Licensed under the MIT license.

using JetBrains.Annotations;
using Snap.Hutao.Remastered.Core.IO.Http;
using Snap.Hutao.Remastered.Core.IO.Http.Proxy;
using Snap.Hutao.Remastered.Service.Game.Package.Advanced;
using Snap.Hutao.Remastered.Service.Update;
using Snap.Hutao.Remastered.Web.Hoyolab;
using Snap.Hutao.Remastered.Web.MirrorChyan;
using Snap.Hutao.Remastered.Win32;
using System.Globalization;
using System.Net;
using System.Net.Http;
using System.Net.Mime;
using System.Runtime.CompilerServices;
using System.Text;

namespace Snap.Hutao.Remastered.Core.DependencyInjection;

// ReSharper disable UnusedMember.Local
public static partial class ServiceCollectionExtension
{
    [EditorBrowsable(EditorBrowsableState.Never)]
    public static partial IServiceCollection AddHttpClients(this IServiceCollection services);

    extension(IServiceCollection services)
    {
        public IServiceCollection AddConfiguredHttpClients()
        {
            services
                .ConfigureHttpClientDefaults(clientBuilder =>
                {
                    clientBuilder
                        .ConfigurePrimaryHttpMessageHandler(() => new SocketsHttpHandler())
                        .ConfigurePrimaryHttpMessageHandler((handler, provider) =>
                        {
                            SocketsHttpHandler typedHandler = Unsafe.As<SocketsHttpHandler>(handler);
                            typedHandler.UseProxy = true;
                            typedHandler.Proxy = HttpProxyUsingSystemProxy.Instance;
                            typedHandler.AllowAutoRedirect = false;
                        })
                        .AddHttpMessageHandler<SentryTracingHttpMessageHandler>()
                        .AddHttpMessageHandler<ServerDomainRedirectHandler>()
                        .AddHttpMessageHandler<RetryHttpHandler>();
                })
                .AddHttpClients();

            // The API consumes quota and the CDN URL can carry a signature. Keep both
            // requests out of automatic retries, domain rewriting and request logging.
            AddMirrorChyanHttpClient(services, MirrorChyanClient.ApiClientName, TimeSpan.FromSeconds(15), allowAutoRedirect: false);
            AddMirrorChyanHttpClient(services, MirrorChyanClient.DownloadClientName, Timeout.InfiniteTimeSpan, allowAutoRedirect: true);

            services.AddHttpClient(AlphaUpdateHistoryClient.HttpClientName, client =>
            {
                client.BaseAddress = new($"https://api.github.com/{AlphaUpdateHistoryClient.RepositoryPath}/");
                client.Timeout = TimeSpan.FromSeconds(15);
                client.DefaultRequestHeaders.UserAgent.ParseAdd("Snap.Hutao.Remastered");
                client.DefaultRequestHeaders.Add("X-GitHub-Api-Version", "2022-11-28");
            });

            services
                .AddHttpClient(GamePackageService.HttpClientName)
                .ConfigureHttpClient(httpClient =>
                {
                    httpClient.DefaultRequestVersion = HttpVersion.Version20;
                })
                .ConfigurePrimaryHttpMessageHandler((handler, provider) =>
                {
                    SocketsHttpHandler typedHandler = Unsafe.As<SocketsHttpHandler>(handler);
                    typedHandler.ConnectTimeout = TimeSpan.FromSeconds(30);
                    typedHandler.MaxConnectionsPerServer = 8;
                });

            return services;
        }
    }

    private static void AddMirrorChyanHttpClient(IServiceCollection services, string name, TimeSpan timeout, bool allowAutoRedirect)
    {
        services.AddHttpClient(name, (HttpClient client) => client.Timeout = timeout)
            .RemoveAllLoggers()
            .ConfigureAdditionalHttpMessageHandlers(RemoveTracingAndRetryHandlers)
            .ConfigurePrimaryHttpMessageHandler((handler, _) =>
            {
                SocketsHttpHandler sockets = Unsafe.As<SocketsHttpHandler>(handler);
                sockets.AllowAutoRedirect = allowAutoRedirect;
                sockets.UseCookies = false;
            });
    }

    private static void RemoveTracingAndRetryHandlers(IList<DelegatingHandler> handlers, IServiceProvider _)
    {
        for (int i = handlers.Count - 1; i >= 0; i--)
        {
            if (handlers[i] is RetryHttpHandler or ServerDomainRedirectHandler or SentryTracingHttpMessageHandler)
            {
                handlers.RemoveAt(i);
            }
        }
    }

    [UsedImplicitly]
    private static void DefaultConfiguration(IServiceProvider serviceProvider, HttpClient client)
    {
        client.Timeout = Timeout.InfiniteTimeSpan;
        client.DefaultRequestHeaders.UserAgent.ParseAdd(HutaoRuntime.UserAgent);
        client.DefaultRequestHeaders.Add("x-hutao-device-id", HutaoRuntime.DeviceId);
        client.DefaultRequestHeaders.Add("x-hutao-device-os", $"Windows {HutaoNative.Instance.GetCurrentWindowsVersion()}");
        client.DefaultRequestHeaders.Add("x-hutao-device-name", EncodeNonAsciiChars(Environment.MachineName));
    }

    [UsedImplicitly]
    private static void XRpcConfiguration(HttpClient client)
    {
        client.Timeout = Timeout.InfiniteTimeSpan;
        client.DefaultRequestHeaders.UserAgent.ParseAdd(HoyolabOptions.UserAgent);
        client.DefaultRequestHeaders.Accept.ParseAdd(MediaTypeNames.Application.Json);
        client.DefaultRequestHeaders.Add("x-rpc-app_version", SaltConstants.CNVersion);
        client.DefaultRequestHeaders.Add("x-rpc-client_type", "5");
        client.DefaultRequestHeaders.Add("x-rpc-device_id", HoyolabOptions.DeviceId36);
    }

    [UsedImplicitly]
    private static void XRpc2Configuration(HttpClient client)
    {
        ConfigureMiYouSheAppClient(client);
        client.DefaultRequestHeaders.Add("x-rpc-aigis", string.Empty);
        client.DefaultRequestHeaders.Add("x-rpc-sdk_version", "2.16.0");
    }

    [UsedImplicitly]
    private static void XRpcPassportConfiguration(HttpClient client)
    {
        ConfigureMiYouSheAppClient(client);
        client.DefaultRequestHeaders.Add("x-rpc-sdk_version", HoyolabOptions.PassportSdkVersion);
        client.DefaultRequestHeaders.Add("x-rpc-account_version", HoyolabOptions.PassportSdkVersion);
    }

    private static void ConfigureMiYouSheAppClient(HttpClient client)
    {
        client.Timeout = Timeout.InfiniteTimeSpan;
        client.DefaultRequestHeaders.UserAgent.ParseAdd(HoyolabOptions.UserAgent);
        client.DefaultRequestHeaders.Accept.ParseAdd(MediaTypeNames.Application.Json);
        client.DefaultRequestHeaders.Add("x-rpc-app_id", "bll8iq97cem8");
        client.DefaultRequestHeaders.Add("x-rpc-app_version", SaltConstants.CNVersion);
        client.DefaultRequestHeaders.Add("x-rpc-client_type", "2");
        client.DefaultRequestHeaders.Add("x-rpc-device_id", HoyolabOptions.DeviceId36);
        client.DefaultRequestHeaders.Add("x-rpc-device_name", string.Empty);
        client.DefaultRequestHeaders.Add("x-rpc-game_biz", "bbs_cn");
    }

    [UsedImplicitly]
    private static void XRpc3Configuration(HttpClient client)
    {
        client.Timeout = Timeout.InfiniteTimeSpan;
        client.DefaultRequestHeaders.UserAgent.ParseAdd(HoyolabOptions.UserAgentOversea);
        client.DefaultRequestHeaders.Accept.ParseAdd(MediaTypeNames.Application.Json);
        client.DefaultRequestHeaders.Add("x-rpc-app_version", SaltConstants.OSVersion);
        client.DefaultRequestHeaders.Add("x-rpc-client_type", "5");
        client.DefaultRequestHeaders.Add("x-rpc-language", "zh-cn");
        client.DefaultRequestHeaders.Add("x-rpc-device_id", HoyolabOptions.DeviceId36);
    }

    [UsedImplicitly]
    [SuppressMessage("", "IDE0051")]
    private static void XRpc4Configuration(HttpClient client)
    {
        client.Timeout = Timeout.InfiniteTimeSpan;
        client.DefaultRequestHeaders.UserAgent.ParseAdd(HoyolabOptions.UserAgentOversea);
        client.DefaultRequestHeaders.Accept.ParseAdd(MediaTypeNames.Application.Json);
        client.DefaultRequestHeaders.Add("x-rpc-app_version", "1.5.0");
        client.DefaultRequestHeaders.Add("x-rpc-client_type", "4");
    }

    [UsedImplicitly]
    private static void XRpc5Configuration(HttpClient client)
    {
        client.Timeout = Timeout.InfiniteTimeSpan;
        client.DefaultRequestHeaders.UserAgent.ParseAdd(HoyolabOptions.HoyoPlayUserAgent);
        client.DefaultRequestHeaders.Accept.ParseAdd(MediaTypeNames.Application.Json);
        client.DefaultRequestHeaders.Add("x-rpc-app_id", "ddxf5dufpuyo");
        client.DefaultRequestHeaders.Add("x-rpc-client_type", "3");
    }

    [UsedImplicitly]
    private static void XRpc6Configuration(HttpClient client)
    {
        client.Timeout = Timeout.InfiniteTimeSpan;
        client.DefaultRequestHeaders.UserAgent.ParseAdd(HoyolabOptions.HoyoPlayUserAgent);
        client.DefaultRequestHeaders.Accept.ParseAdd(MediaTypeNames.Application.Json);
        client.DefaultRequestHeaders.Add("x-rpc-app_id", "ddxf6vlr1reo");
        client.DefaultRequestHeaders.Add("x-rpc-client_type", "3");
        client.DefaultRequestHeaders.Add("x-rpc-device_id", HoyolabOptions.DeviceId53);
    }

    private static string EncodeNonAsciiChars(string value)
    {
        StringBuilder sb = new();
        foreach (char c in value)
        {
            if (c > 127)
            {
                sb.Append("\\u").Append(((int)c).ToString("x4", CultureInfo.InvariantCulture));
            }
            else
            {
                sb.Append(c);
            }
        }

        return sb.ToString();
    }
}
