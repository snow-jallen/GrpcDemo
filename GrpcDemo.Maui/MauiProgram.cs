using CommunityToolkit.Maui;
using Grpc.Net.Client;
using GrpcDemo.Core.Contracts;
using GrpcDemo.Core.Services;
using GrpcDemo.Core.ViewModels;
using GrpcDemo.Maui.Infrastructure;
using GrpcDemo.Maui.Pages;
using Microsoft.Extensions.Logging;

using ProtoClient = GrpcDemo.Protos.MarketData;

namespace GrpcDemo.Maui;

public static class MauiProgram
{
    // ── Change this to match your running API address ─────────────────────────
    // Windows / iOS simulator / macOS:  http://localhost:5092
    // Android emulator:                 http://10.0.2.2:5092  (loopback alias)
    private const string ApiBaseAddress = "http://localhost:5092";

    public static MauiApp CreateMauiApp()
    {
        var builder = MauiApp.CreateBuilder();

        builder
            .UseMauiApp<App>()
            .UseMauiCommunityToolkit()
            .ConfigureFonts(fonts =>
            {
                fonts.AddFont("OpenSans-Regular.ttf", "OpenSansRegular");
                fonts.AddFont("OpenSans-Semibold.ttf", "OpenSansSemibold");
            });

#if DEBUG
        builder.Logging.AddDebug();
#endif

        // ── gRPC channel ─────────────────────────────────────────────────────
        // SocketsHttpHandler supports HTTP/2 on all MAUI platforms (.NET 6+).
        // For Android cleartext HTTP (local dev): add the network security config
        // described in the README, or use 'android:usesCleartextTraffic="true"'
        // in AndroidManifest.xml.
        builder.Services.AddSingleton(_ =>
            GrpcChannel.ForAddress(ApiBaseAddress, new GrpcChannelOptions
            {
                HttpHandler = new SocketsHttpHandler
                {
                    // Allow unencrypted HTTP/2 (h2c) for local development.
                    // In production, remove this and use TLS.
                    EnableMultipleHttp2Connections = true,
                },
            }));

        // ── gRPC generated client ─────────────────────────────────────────────
        builder.Services.AddSingleton(sp =>
            new ProtoClient.MarketDataClient(sp.GetRequiredService<GrpcChannel>()));

        // ── Application services ──────────────────────────────────────────────
        builder.Services.AddSingleton<IMarketDataClient, GrpcMarketDataClient>();
        builder.Services.AddSingleton<IUiDispatcher, MauiDispatcher>();

        // ── ViewModels (transient so each navigation creates a fresh instance) ─
        builder.Services.AddTransient<DashboardViewModel>();
        builder.Services.AddTransient<StreamingViewModel>();
        builder.Services.AddTransient<BatchTradesViewModel>();
        builder.Services.AddTransient<LiveTradingViewModel>();

        // ── Pages ─────────────────────────────────────────────────────────────
        builder.Services.AddTransient<DashboardPage>();
        builder.Services.AddTransient<StreamingPage>();
        builder.Services.AddTransient<BatchTradesPage>();
        builder.Services.AddTransient<LiveTradingPage>();

        return builder.Build();
    }
}
