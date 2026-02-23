using Grpc.Net.Client;
using GrpcDemo.Protos;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;

namespace GrpcDemo.Tests.Integration.Infrastructure;

/// <summary>
/// WebApplicationFactory that starts the gRPC API in-process and exposes a
/// helper to create the generated gRPC client pointed at the test server.
/// <para>
/// Using the test server's <see cref="HttpMessageHandler"/> means the gRPC calls
/// go through the full ASP.NET Core pipeline (middleware, routing, service
/// resolution) without opening a real network socket.
/// </para>
/// </summary>
public sealed class GrpcTestFactory : WebApplicationFactory<Program>
{
    protected override void ConfigureWebHost(Microsoft.AspNetCore.Hosting.IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");
    }

    /// <summary>
    /// Creates a <see cref="GrpcChannel"/> wired to the in-process test server.
    /// The channel bypasses the network stack entirely.
    /// </summary>
    public GrpcChannel CreateGrpcChannel()
    {
        // Server.CreateHandler() returns an HttpMessageHandler that dispatches
        // requests directly to the Kestrel pipeline in memory.
        var handler = Server.CreateHandler();

        return GrpcChannel.ForAddress("http://localhost", new GrpcChannelOptions
        {
            HttpHandler        = handler,
            DisposeHttpClient  = true,
        });
    }

    /// <summary>Creates a typed gRPC stub client for <see cref="MarketData"/>.</summary>
    public MarketData.MarketDataClient CreateMarketDataClient()
        => new(CreateGrpcChannel());
}
