using Google.Protobuf.WellKnownTypes;
using Grpc.Core;
using GrpcDemo.Protos;
using GrpcDemo.Tests.Integration.Infrastructure;

namespace GrpcDemo.Tests.Integration;

/// <summary>
/// Integration tests for the <see cref="MarketData"/> gRPC service.
/// <para>
/// These tests exercise the full request pipeline — proto serialization, service
/// resolution, business logic, and response deserialization — using the in-process
/// <see cref="GrpcTestFactory"/> (no real ports, no sockets).
/// </para>
/// </summary>
public sealed class MarketDataServiceTests : IClassFixture<GrpcTestFactory>
{
    private readonly MarketData.MarketDataClient _client;

    public MarketDataServiceTests(GrpcTestFactory factory)
    {
        _client = factory.CreateMarketDataClient();
    }

    // ── 1. UNARY ──────────────────────────────────────────────────────────────

    [Fact]
    public async Task GetQuote_ReturnsQuoteWithCorrectSymbol()
    {
        var response = await _client.GetQuoteAsync(new GetQuoteRequest { Symbol = "AAPL" });

        Assert.Equal("AAPL", response.Symbol);
    }

    [Fact]
    public async Task GetQuote_ReturnsPositivePrice()
    {
        var response = await _client.GetQuoteAsync(new GetQuoteRequest { Symbol = "MSFT" });

        Assert.True(response.Price > 0, $"Expected positive price, got {response.Price}");
    }

    [Fact]
    public async Task GetQuote_PopulatesTimestamp()
    {
        var before = Timestamp.FromDateTime(DateTime.UtcNow.AddSeconds(-1));

        var response = await _client.GetQuoteAsync(new GetQuoteRequest { Symbol = "TSLA" });

        Assert.True(response.Timestamp.CompareTo(before) >= 0,
            "Timestamp should be >= the time before the call");
    }

    [Fact]
    public async Task GetQuote_NormalizesSymbolToUpperCase()
    {
        var response = await _client.GetQuoteAsync(new GetQuoteRequest { Symbol = "googl" });

        Assert.Equal("GOOGL", response.Symbol);
    }

    [Fact]
    public async Task GetQuote_UnknownSymbol_StillReturnsValidQuote()
    {
        // Unknown symbols fall back to a base price of 100
        var response = await _client.GetQuoteAsync(new GetQuoteRequest { Symbol = "UNKNOWN" });

        Assert.Equal("UNKNOWN", response.Symbol);
        Assert.True(response.Price > 0);
    }

    // ── 2. SERVER STREAMING ───────────────────────────────────────────────────

    [Fact]
    public async Task StreamQuotes_ReturnsRequestedNumberOfUpdates()
    {
        const int expected = 5;
        using var call = _client.StreamQuotes(new StreamQuotesRequest
        {
            Symbol           = "AAPL",
            UpdateIntervalMs = 10, // fast for tests
            MaxUpdates       = expected,
        });

        var received = new List<QuoteResponse>();
        await foreach (var quote in call.ResponseStream.ReadAllAsync())
            received.Add(quote);

        Assert.Equal(expected, received.Count);
    }

    [Fact]
    public async Task StreamQuotes_AllResponsesHaveCorrectSymbol()
    {
        using var call = _client.StreamQuotes(new StreamQuotesRequest
        {
            Symbol = "NVDA", UpdateIntervalMs = 10, MaxUpdates = 3,
        });

        await foreach (var quote in call.ResponseStream.ReadAllAsync())
            Assert.Equal("NVDA", quote.Symbol);
    }

    [Fact]
    public async Task StreamQuotes_CanBeCancelledEarly()
    {
        using var cts = new CancellationTokenSource(TimeSpan.FromMilliseconds(200));
        using var call = _client.StreamQuotes(new StreamQuotesRequest
        {
            Symbol = "AAPL", UpdateIntervalMs = 50, MaxUpdates = 0, // infinite
        }, cancellationToken: cts.Token);

        var count = 0;
        try
        {
            await foreach (var _ in call.ResponseStream.ReadAllAsync(cts.Token))
                count++;
        }
        catch (OperationCanceledException) { /* expected */ }
        catch (RpcException ex) when (ex.StatusCode == StatusCode.Cancelled) { /* also expected */ }

        // We should have received at least one update before cancellation
        Assert.True(count > 0, "Expected at least one quote before cancellation");
    }

    // ── 3. CLIENT STREAMING ───────────────────────────────────────────────────

    [Fact]
    public async Task SubmitTrades_ReturnsSummaryMatchingSubmittedTrades()
    {
        using var call = _client.SubmitTrades();

        var trades = new[]
        {
            new TradeRequest { Symbol = "AAPL", Direction = TradeDirection.Buy,  Quantity = 100, Price = 195.50 },
            new TradeRequest { Symbol = "MSFT", Direction = TradeDirection.Sell, Quantity = 50,  Price = 420.00 },
            new TradeRequest { Symbol = "AAPL", Direction = TradeDirection.Buy,  Quantity = 75,  Price = 196.00 },
        };

        foreach (var trade in trades)
            await call.RequestStream.WriteAsync(trade);

        await call.RequestStream.CompleteAsync();

        var summary = await call.ResponseAsync;

        Assert.Equal(3, summary.TotalTrades);
        Assert.Equal(2, summary.BuyCount);
        Assert.Equal(1, summary.SellCount);
        Assert.True(summary.TotalValue > 0);
    }

    [Fact]
    public async Task SubmitTrades_EmptyStream_ReturnsZeroSummary()
    {
        using var call = _client.SubmitTrades();
        await call.RequestStream.CompleteAsync();

        var summary = await call.ResponseAsync;

        Assert.Equal(0, summary.TotalTrades);
        Assert.Equal(0.0, summary.TotalValue);
    }

    [Fact]
    public async Task SubmitTrades_TotalValueEqualsQuantityTimesPrice()
    {
        using var call = _client.SubmitTrades();

        await call.RequestStream.WriteAsync(new TradeRequest
        {
            Symbol = "AAPL", Direction = TradeDirection.Buy, Quantity = 10, Price = 200.00,
        });
        await call.RequestStream.CompleteAsync();

        var summary = await call.ResponseAsync;

        Assert.Equal(2000.00, summary.TotalValue, precision: 2);
    }

    // ── 4. BIDIRECTIONAL STREAMING ────────────────────────────────────────────

    [Fact]
    public async Task LiveTradingSession_ReceivesWelcomeAlert_OnConnect()
    {
        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        using var call = _client.LiveTradingSession(cancellationToken: cts.Token);

        // The first message from the server should be the welcome alert
        await call.ResponseStream.MoveNext(cts.Token);
        var first = call.ResponseStream.Current;

        Assert.Equal(ServerMessage.PayloadOneofCase.Alert, first.PayloadCase);
        Assert.Contains("Welcome", first.Alert.Text);

        // Close the session cleanly
        await call.RequestStream.CompleteAsync();
    }

    [Fact]
    public async Task LiveTradingSession_PlacingOrder_ReceivesAckAndFill()
    {
        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        using var call = _client.LiveTradingSession(cancellationToken: cts.Token);

        // Skip welcome message
        await call.ResponseStream.MoveNext(cts.Token);

        // Place a buy order
        await call.RequestStream.WriteAsync(new ClientMessage
        {
            PlaceOrder = new PlaceOrderRequest
            {
                ClientOrderId = "TEST-001",
                Symbol        = "AAPL",
                Direction     = TradeDirection.Buy,
                Quantity      = 100,
            }
        }, cts.Token);

        // Collect server messages until we see the ack and fill
        var receivedAck  = false;
        var receivedFill = false;

        while (!receivedAck || !receivedFill)
        {
            if (!await call.ResponseStream.MoveNext(cts.Token)) break;
            var msg = call.ResponseStream.Current;

            if (msg.PayloadCase == ServerMessage.PayloadOneofCase.OrderAck)
            {
                receivedAck = true;
                Assert.Equal("TEST-001", msg.OrderAck.ClientOrderId);
                Assert.Equal("ACCEPTED", msg.OrderAck.Status);
            }
            else if (msg.PayloadCase == ServerMessage.PayloadOneofCase.OrderFill)
            {
                receivedFill = true;
                Assert.Equal("AAPL", msg.OrderFill.Symbol);
                Assert.Equal(100, msg.OrderFill.FilledQuantity);
            }
        }

        await call.RequestStream.CompleteAsync();

        Assert.True(receivedAck,  "Expected to receive an OrderAck");
        Assert.True(receivedFill, "Expected to receive an OrderFill");
    }

    [Fact]
    public async Task LiveTradingSession_SubscribingToSymbols_ReceivesPriceUpdates()
    {
        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        using var call = _client.LiveTradingSession(cancellationToken: cts.Token);

        // Skip welcome message
        await call.ResponseStream.MoveNext(cts.Token);

        // Subscribe to a symbol
        await call.RequestStream.WriteAsync(new ClientMessage
        {
            Subscribe = new SubscribeRequest { Symbols = { "NVDA" } }
        }, cts.Token);

        // We should receive a subscription confirmation
        await call.ResponseStream.MoveNext(cts.Token);
        var confirmation = call.ResponseStream.Current;
        Assert.Equal(ServerMessage.PayloadOneofCase.Alert, confirmation.PayloadCase);
        Assert.Contains("NVDA", confirmation.Alert.Text);

        // After the server's 1-second price loop fires, we should receive a PriceUpdate
        var received = false;
        while (await call.ResponseStream.MoveNext(cts.Token))
        {
            if (call.ResponseStream.Current.PayloadCase == ServerMessage.PayloadOneofCase.PriceUpdate)
            {
                received = true;
                Assert.Equal("NVDA", call.ResponseStream.Current.PriceUpdate.Symbol);
                break;
            }
        }

        await call.RequestStream.CompleteAsync();

        Assert.True(received, "Expected at least one PriceUpdate for NVDA");
    }
}
