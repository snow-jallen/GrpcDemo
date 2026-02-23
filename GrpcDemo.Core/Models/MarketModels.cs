namespace GrpcDemo.Core.Models;

// ── Read models (immutable records returned by the service) ───────────────────

public record StockQuote(
    string   Symbol,
    double   Price,
    double   Change,
    double   ChangePercent,
    long     Volume,
    DateTime Timestamp);

public record TradesSummary(
    int    TotalTrades,
    int    BuyCount,
    int    SellCount,
    double TotalValue);

// ── Command / domain models used for write operations ─────────────────────────

public enum TradeDirection { Buy, Sell }

public record Trade(
    string         Symbol,
    TradeDirection Direction,
    int            Quantity,
    double         Price);

// ── Bidirectional streaming — commands sent TO the server ─────────────────────

public abstract record TradingCommand;

public record SubscribeCommand(IReadOnlyList<string> Symbols) : TradingCommand;

public record PlaceOrderCommand(
    string         ClientOrderId,
    string         Symbol,
    TradeDirection Direction,
    int            Quantity,
    double         LimitPrice = 0)   // 0 = market order
    : TradingCommand;

// ── Bidirectional streaming — events received FROM the server ─────────────────

public abstract record TradingEvent;

public record AlertEvent(
    string Text,
    string Severity)
    : TradingEvent;

public record OrderAcknowledgedEvent(
    string ClientOrderId,
    string ServerOrderId,
    string Status,
    string? Reason = null)
    : TradingEvent;

public record OrderFilledEvent(
    string         ServerOrderId,
    string         Symbol,
    TradeDirection Direction,
    int            FilledQuantity,
    double         FillPrice,
    DateTime       FillTime)
    : TradingEvent;

public record PriceUpdatedEvent(
    string   Symbol,
    double   Price,
    double   ChangePercent,
    DateTime Timestamp)
    : TradingEvent;
