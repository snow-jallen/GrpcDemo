using Google.Protobuf.WellKnownTypes;
using Grpc.Core;
using GrpcDemo.Protos;

// Use an alias so the class name "MarketDataService" doesn't shadow the
// generated outer class GrpcDemo.Protos.MarketData.
using ProtoBase = GrpcDemo.Protos.MarketData;

namespace GrpcDemo.Api.Services;

/// <summary>
/// Implements all four gRPC communication patterns against a simulated market data feed.
/// Follows the standard .NET naming convention: proto service "MarketData" → implementation "MarketDataService".
/// </summary>
public sealed class MarketDataService : ProtoBase.MarketDataBase
{
    // Simulated base prices for a handful of well-known symbols
    private static readonly Dictionary<string, double> BasePrices = new(StringComparer.OrdinalIgnoreCase)
    {
        ["AAPL"]  = 195.50,
        ["GOOGL"] = 175.25,
        ["MSFT"]  = 420.75,
        ["TSLA"]  = 245.30,
        ["AMZN"]  = 198.60,
        ["NVDA"]  = 875.00,
    };

    private readonly ILogger<MarketDataService> _logger;

    // Random is not thread-safe; the service is registered as scoped/transient
    // so each request gets its own instance.
    private readonly Random _rng = new();

    public MarketDataService(ILogger<MarketDataService> logger) => _logger = logger;

    // ── 1. UNARY ──────────────────────────────────────────────────────────────
    // One request → one response. Identical in spirit to a REST GET, but benefits
    // from binary serialization, strongly-typed contracts, and built-in deadline /
    // cancellation propagation through the call context.

    public override Task<QuoteResponse> GetQuote(
        GetQuoteRequest request, ServerCallContext context)
    {
        var basePrice = GetBasePrice(request.Symbol);
        var price = ApplyNoise(basePrice, spreadPct: 0.5);
        var change = price - basePrice;

        _logger.LogInformation("Unary GetQuote for {Symbol} → ${Price:F2}", request.Symbol, price);

        return Task.FromResult(new QuoteResponse
        {
            Symbol        = request.Symbol.ToUpperInvariant(),
            Price         = Round(price),
            Change        = Round(change),
            ChangePercent = Round(change / basePrice * 100),
            Volume        = _rng.NextInt64(1_000_000, 50_000_000),
            Timestamp     = Timestamp.FromDateTime(DateTime.UtcNow),
        });
    }

    // ── 2. SERVER STREAMING ───────────────────────────────────────────────────
    // One request → N responses streamed over time.
    // Advantage over polling: no wasted round-trips when nothing has changed; the
    // client simply awaits the next message on the already-open HTTP/2 stream.

    public override async Task StreamQuotes(
        StreamQuotesRequest request,
        IServerStreamWriter<QuoteResponse> responseStream,
        ServerCallContext context)
    {
        var intervalMs   = request.UpdateIntervalMs > 0 ? request.UpdateIntervalMs : 500;
        var maxUpdates   = request.MaxUpdates;
        var basePrice    = GetBasePrice(request.Symbol);
        var currentPrice = basePrice;
        var sent         = 0;

        _logger.LogInformation(
            "Server streaming StreamQuotes started for {Symbol} @ {Interval}ms", request.Symbol, intervalMs);

        while (!context.CancellationToken.IsCancellationRequested)
        {
            try
            {
                // Random-walk price simulation
                currentPrice = Math.Max(0.01, currentPrice + (_rng.NextDouble() - 0.5) * 2.0);
                var change = currentPrice - basePrice;

                await responseStream.WriteAsync(new QuoteResponse
                {
                    Symbol        = request.Symbol.ToUpperInvariant(),
                    Price         = Round(currentPrice),
                    Change        = Round(change),
                    ChangePercent = Round(change / basePrice * 100),
                    Volume        = _rng.NextInt64(1_000_000, 50_000_000),
                    Timestamp     = Timestamp.FromDateTime(DateTime.UtcNow),
                }, context.CancellationToken);

                sent++;
                if (maxUpdates > 0 && sent >= maxUpdates)
                {
                    _logger.LogInformation("StreamQuotes reached maxUpdates={Max}, closing stream", maxUpdates);
                    break;
                }

                await Task.Delay(intervalMs, context.CancellationToken);
            }
            catch (OperationCanceledException) { break; }
        }
    }

    // ── 3. CLIENT STREAMING ───────────────────────────────────────────────────
    // N requests streamed to the server → one response.
    // Advantage: batch work over a single HTTP/2 stream without opening N connections
    // or waiting for a per-item round-trip.

    public override async Task<TradesSummary> SubmitTrades(
        IAsyncStreamReader<TradeRequest> requestStream,
        ServerCallContext context)
    {
        int totalTrades = 0, buyCount = 0, sellCount = 0;
        double totalValue = 0;

        await foreach (var trade in requestStream.ReadAllAsync(context.CancellationToken))
        {
            totalTrades++;
            totalValue += trade.Quantity * trade.Price;

            if (trade.Direction == TradeDirection.Buy)
                buyCount++;
            else if (trade.Direction == TradeDirection.Sell)
                sellCount++;

            _logger.LogInformation(
                "Received trade: {Dir} {Qty} {Symbol} @ {Price}",
                trade.Direction, trade.Quantity, trade.Symbol, trade.Price);
        }

        _logger.LogInformation(
            "SubmitTrades complete: {Total} trades, ${Value:F2} total value", totalTrades, totalValue);

        return new TradesSummary
        {
            TotalTrades = totalTrades,
            BuyCount    = buyCount,
            SellCount   = sellCount,
            TotalValue  = Round(totalValue),
        };
    }

    // ── 4. BIDIRECTIONAL STREAMING ────────────────────────────────────────────
    // Both sides stream concurrently and independently over one HTTP/2 stream.
    // Advantage: full-duplex without request/response coupling. The client can
    // send orders while simultaneously receiving fills and market data updates —
    // impossible to model cleanly with REST, and trivial to express in protobuf.

    public override async Task LiveTradingSession(
        IAsyncStreamReader<ClientMessage> requestStream,
        IServerStreamWriter<ServerMessage> responseStream,
        ServerCallContext context)
    {
        var ct = context.CancellationToken;
        var subscribedSymbols = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        // Greet the client
        await responseStream.WriteAsync(new ServerMessage
        {
            Alert = new AlertMessage { Text = "Welcome to the Live Trading Session!", Severity = "INFO" }
        }, ct);

        // Background task: periodically push price updates for subscribed symbols.
        // This loop runs concurrently with the message-reading loop — that is the
        // defining characteristic of bidirectional streaming.
        using var linkedCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        var priceUpdateLoop = Task.Run(async () =>
        {
            while (!linkedCts.Token.IsCancellationRequested)
            {
                try { await Task.Delay(1_000, linkedCts.Token).ConfigureAwait(false); }
                catch (OperationCanceledException) { return; }

                string[] symbols;
                lock (subscribedSymbols)
                    symbols = [.. subscribedSymbols];

                foreach (var symbol in symbols)
                {
                    if (linkedCts.Token.IsCancellationRequested) return;

                    var basePrice = GetBasePrice(symbol);
                    var price = ApplyNoise(basePrice, spreadPct: 1.5);
                    var changePct = (price - basePrice) / basePrice * 100;

                    try
                    {
                        await responseStream.WriteAsync(new ServerMessage
                        {
                            PriceUpdate = new PriceUpdate
                            {
                                Symbol        = symbol,
                                Price         = Round(price),
                                ChangePercent = Round(changePct),
                                Timestamp     = Timestamp.FromDateTime(DateTime.UtcNow),
                            }
                        }, linkedCts.Token);
                    }
                    catch (OperationCanceledException) { return; }
                }
            }
        }, linkedCts.Token);

        // Main loop: process client messages
        try
        {
            await foreach (var msg in requestStream.ReadAllAsync(ct))
            {
                switch (msg.PayloadCase)
                {
                    case ClientMessage.PayloadOneofCase.Subscribe:
                        lock (subscribedSymbols)
                            foreach (var s in msg.Subscribe.Symbols)
                                subscribedSymbols.Add(s);

                        await responseStream.WriteAsync(new ServerMessage
                        {
                            Alert = new AlertMessage
                            {
                                Text     = $"Now tracking: {string.Join(", ", msg.Subscribe.Symbols)}",
                                Severity = "INFO",
                            }
                        }, ct);
                        break;

                    case ClientMessage.PayloadOneofCase.PlaceOrder:
                        await HandleOrderAsync(msg.PlaceOrder, responseStream, ct);
                        break;
                }
            }
        }
        catch (OperationCanceledException) { /* client disconnected gracefully */ }
        finally
        {
            await linkedCts.CancelAsync();
            await priceUpdateLoop.ConfigureAwait(false);
        }
    }

    // ── Helpers ───────────────────────────────────────────────────────────────

    private async Task HandleOrderAsync(
        PlaceOrderRequest order,
        IServerStreamWriter<ServerMessage> stream,
        CancellationToken ct)
    {
        var serverOrderId = Guid.NewGuid().ToString("N")[..8].ToUpperInvariant();

        // Immediately acknowledge receipt
        await stream.WriteAsync(new ServerMessage
        {
            OrderAck = new OrderAck
            {
                ClientOrderId = order.ClientOrderId,
                ServerOrderId = serverOrderId,
                Status        = "ACCEPTED",
            }
        }, ct);

        _logger.LogInformation(
            "Order accepted: {ServerId} {Dir} {Qty} {Symbol}", serverOrderId, order.Direction, order.Quantity, order.Symbol);

        // Simulate an async fill arriving after a short delay
        _ = Task.Run(async () =>
        {
            try
            {
                await Task.Delay(_rng.Next(300, 800), ct);

                var basePrice = GetBasePrice(order.Symbol);
                var fillPrice = order.LimitPrice > 0
                    ? order.LimitPrice
                    : ApplyNoise(basePrice, spreadPct: 0.1);

                await stream.WriteAsync(new ServerMessage
                {
                    OrderFill = new OrderFill
                    {
                        ServerOrderId  = serverOrderId,
                        Symbol         = order.Symbol,
                        Direction      = order.Direction,
                        FilledQuantity = order.Quantity,
                        FillPrice      = Round(fillPrice),
                        FillTime       = Timestamp.FromDateTime(DateTime.UtcNow),
                    }
                }, ct);
            }
            catch (OperationCanceledException) { }
        }, ct);
    }

    private double GetBasePrice(string symbol) =>
        BasePrices.TryGetValue(symbol, out var p) ? p : 100.0;

    private double ApplyNoise(double basePrice, double spreadPct) =>
        basePrice + (_rng.NextDouble() - 0.5) * 2 * basePrice * (spreadPct / 100.0);

    private static double Round(double v) => Math.Round(v, 2);
}
