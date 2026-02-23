using GrpcDemo.Api.Services;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddGrpc(options =>
{
    // Enable detailed error messages in development
    options.EnableDetailedErrors = builder.Environment.IsDevelopment();
});

var app = builder.Build();

app.MapGrpcService<MarketDataService>();

app.MapGet("/", () =>
    "gRPC server is running. Use a gRPC client to communicate.\n\n" +
    "Services:\n" +
    "  • GetQuote           (unary)\n" +
    "  • StreamQuotes       (server streaming)\n" +
    "  • SubmitTrades       (client streaming)\n" +
    "  • LiveTradingSession (bidirectional streaming)");

app.Run();

// Expose Program to WebApplicationFactory<Program> in the integration test project
public partial class Program { }
