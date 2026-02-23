using GrpcDemo.Core.Models;

namespace GrpcDemo.Core.Contracts;

/// <summary>
/// Abstraction over the market data back-end.
/// <para>
/// Placing the gRPC calls behind this interface decouples the ViewModels from
/// the generated gRPC stubs, making ViewModels fully unit-testable without a
/// running server or any network infrastructure.
/// </para>
/// </summary>
public interface IMarketDataClient
{
    // ── Unary ─────────────────────────────────────────────────────────────────

    /// <summary>Fetches the current quote for <paramref name="symbol"/> (single call).</summary>
    Task<StockQuote> GetQuoteAsync(string symbol, CancellationToken cancellationToken = default);

    // ── Server streaming ──────────────────────────────────────────────────────

    /// <summary>
    /// Streams live price updates for <paramref name="symbol"/>.
    /// The server pushes a new <see cref="StockQuote"/> every
    /// <paramref name="updateIntervalMs"/> milliseconds.
    /// Set <paramref name="maxUpdates"/> to a positive value to cap the stream,
    /// or leave at 0 to stream until <paramref name="cancellationToken"/> is cancelled.
    /// </summary>
    IAsyncEnumerable<StockQuote> StreamQuotesAsync(
        string             symbol,
        int                updateIntervalMs  = 500,
        int                maxUpdates        = 0,
        CancellationToken  cancellationToken = default);

    // ── Client streaming ──────────────────────────────────────────────────────

    /// <summary>
    /// Sends a batch of trades to the server in a single streaming call and
    /// receives an aggregate <see cref="TradesSummary"/> when all trades have been
    /// delivered.
    /// </summary>
    Task<TradesSummary> SubmitTradesAsync(
        IEnumerable<Trade> trades,
        CancellationToken  cancellationToken = default);

    // ── Bidirectional streaming ───────────────────────────────────────────────

    /// <summary>
    /// Opens a full-duplex live trading session.
    /// <list type="bullet">
    ///   <item>Write <see cref="TradingCommand"/> values to <paramref name="commands"/>
    ///   to subscribe to symbols or place orders.</item>
    ///   <item><paramref name="onEvent"/> is called for every <see cref="TradingEvent"/>
    ///   received from the server (fills, price updates, alerts).</item>
    /// </list>
    /// Complete the <paramref name="commands"/> enumerable (e.g. call
    /// <c>Channel.Writer.Complete()</c>) to close the session gracefully.
    /// </summary>
    Task RunLiveTradingSessionAsync(
        IAsyncEnumerable<TradingCommand>   commands,
        Func<TradingEvent, Task>           onEvent,
        CancellationToken                  cancellationToken = default);
}
