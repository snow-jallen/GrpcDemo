using System.Runtime.CompilerServices;
using Grpc.Core;
using GrpcDemo.Core.Contracts;
using GrpcDemo.Core.Models;
using GrpcDemo.Protos;

// Aliases to disambiguate between identically-named app models and proto types
using ProtoClient    = GrpcDemo.Protos.MarketData;
using ProtoDirection = GrpcDemo.Protos.TradeDirection;
using ProtoSummary   = GrpcDemo.Protos.TradesSummary;

namespace GrpcDemo.Core.Services;

/// <summary>
/// Wraps the gRPC-generated <see cref="MarketData.MarketDataClient"/> and maps
/// proto types to the app-level models used by the ViewModels.
/// This is the only place in the Core library that knows about gRPC.
/// </summary>
public sealed class GrpcMarketDataClient : IMarketDataClient
{
    private readonly ProtoClient.MarketDataClient _grpcClient;

    public GrpcMarketDataClient(ProtoClient.MarketDataClient grpcClient)
        => _grpcClient = grpcClient;

    // ── Unary ─────────────────────────────────────────────────────────────────

    public async Task<StockQuote> GetQuoteAsync(
        string symbol, CancellationToken cancellationToken = default)
    {
        var response = await _grpcClient.GetQuoteAsync(
            new GetQuoteRequest { Symbol = symbol },
            cancellationToken: cancellationToken);

        return MapQuote(response);
    }

    // ── Server streaming ──────────────────────────────────────────────────────

    public async IAsyncEnumerable<StockQuote> StreamQuotesAsync(
        string symbol,
        int updateIntervalMs = 500,
        int maxUpdates = 0,
        [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        using var call = _grpcClient.StreamQuotes(
            new StreamQuotesRequest
            {
                Symbol           = symbol,
                UpdateIntervalMs = updateIntervalMs,
                MaxUpdates       = maxUpdates,
            },
            cancellationToken: cancellationToken);

        await foreach (var response in call.ResponseStream.ReadAllAsync(cancellationToken))
            yield return MapQuote(response);
    }

    // ── Client streaming ──────────────────────────────────────────────────────

    public async Task<Models.TradesSummary> SubmitTradesAsync(
        IEnumerable<Trade> trades,
        CancellationToken cancellationToken = default)
    {
        using var call = _grpcClient.SubmitTrades(cancellationToken: cancellationToken);

        foreach (var trade in trades)
        {
            await call.RequestStream.WriteAsync(new TradeRequest
            {
                Symbol    = trade.Symbol,
                Direction = ToProtoDirection(trade.Direction),
                Quantity  = trade.Quantity,
                Price     = trade.Price,
            }, cancellationToken);
        }

        await call.RequestStream.CompleteAsync();

        var summary = await call.ResponseAsync;

        return new Models.TradesSummary(
            summary.TotalTrades,
            summary.BuyCount,
            summary.SellCount,
            summary.TotalValue);
    }

    // ── Bidirectional streaming ───────────────────────────────────────────────

    public async Task RunLiveTradingSessionAsync(
        IAsyncEnumerable<TradingCommand> commands,
        Func<TradingEvent, Task> onEvent,
        CancellationToken cancellationToken = default)
    {
        using var call = _grpcClient.LiveTradingSession(cancellationToken: cancellationToken);

        // Read responses concurrently with writing commands.
        // This is the key advantage of bidirectional streaming — both directions
        // are independent; neither has to wait for the other.
        var readTask = ReadResponsesAsync(call.ResponseStream, onEvent, cancellationToken);

        await foreach (var command in commands.WithCancellation(cancellationToken))
        {
            var proto = command switch
            {
                SubscribeCommand sub => new ClientMessage
                {
                    Subscribe = new SubscribeRequest { Symbols = { sub.Symbols } },
                },
                PlaceOrderCommand order => new ClientMessage
                {
                    PlaceOrder = new PlaceOrderRequest
                    {
                        ClientOrderId = order.ClientOrderId,
                        Symbol        = order.Symbol,
                        Direction     = ToProtoDirection(order.Direction),
                        Quantity      = order.Quantity,
                        LimitPrice    = order.LimitPrice,
                    }
                },
                _ => null,
            };

            if (proto is not null)
                await call.RequestStream.WriteAsync(proto, cancellationToken);
        }

        await call.RequestStream.CompleteAsync();
        await readTask;
    }

    // ── Helpers ───────────────────────────────────────────────────────────────

    private static async Task ReadResponsesAsync(
        IAsyncStreamReader<ServerMessage> stream,
        Func<TradingEvent, Task> onEvent,
        CancellationToken ct)
    {
        await foreach (var msg in stream.ReadAllAsync(ct))
        {
            var evt = msg.PayloadCase switch
            {
                ServerMessage.PayloadOneofCase.Alert => (TradingEvent)new AlertEvent(
                    msg.Alert.Text, msg.Alert.Severity),

                ServerMessage.PayloadOneofCase.OrderAck => new OrderAcknowledgedEvent(
                    msg.OrderAck.ClientOrderId,
                    msg.OrderAck.ServerOrderId,
                    msg.OrderAck.Status,
                    msg.OrderAck.Reason.Length > 0 ? msg.OrderAck.Reason : null),

                ServerMessage.PayloadOneofCase.OrderFill => new OrderFilledEvent(
                    msg.OrderFill.ServerOrderId,
                    msg.OrderFill.Symbol,
                    FromProtoDirection(msg.OrderFill.Direction),
                    msg.OrderFill.FilledQuantity,
                    msg.OrderFill.FillPrice,
                    msg.OrderFill.FillTime.ToDateTime()),

                ServerMessage.PayloadOneofCase.PriceUpdate => new PriceUpdatedEvent(
                    msg.PriceUpdate.Symbol,
                    msg.PriceUpdate.Price,
                    msg.PriceUpdate.ChangePercent,
                    msg.PriceUpdate.Timestamp.ToDateTime()),

                _ => null,
            };

            if (evt is not null)
                await onEvent(evt);
        }
    }

    private static StockQuote MapQuote(QuoteResponse r) =>
        new(r.Symbol, r.Price, r.Change, r.ChangePercent, r.Volume, r.Timestamp.ToDateTime());

    // Proto enum values are prefix-stripped by the C# generator:
    //   TRADE_DIRECTION_BUY  → TradeDirection.Buy
    //   TRADE_DIRECTION_SELL → TradeDirection.Sell
    private static ProtoDirection ToProtoDirection(Models.TradeDirection d) =>
        d == Models.TradeDirection.Buy ? ProtoDirection.Buy : ProtoDirection.Sell;

    private static Models.TradeDirection FromProtoDirection(ProtoDirection d) =>
        d == ProtoDirection.Buy ? Models.TradeDirection.Buy : Models.TradeDirection.Sell;
}
