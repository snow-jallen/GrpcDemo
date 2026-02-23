using System.Collections.ObjectModel;
using System.Threading.Channels;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Grpc.Core;
using GrpcDemo.Core.Contracts;
using GrpcDemo.Core.Models;

namespace GrpcDemo.Core.ViewModels;

/// <summary>
/// Demonstrates BIDIRECTIONAL STREAMING.
/// <para>
/// The client and server exchange messages independently over a single HTTP/2
/// stream. While the user places orders (client → server), the server
/// simultaneously pushes fills, price updates, and alerts (server → client).
/// Neither side has to wait for the other — that is what makes bidirectional
/// streaming uniquely powerful.
/// </para>
/// </summary>
public sealed partial class LiveTradingViewModel : ObservableObject
{
    private readonly IMarketDataClient _client;
    private readonly IUiDispatcher _dispatcher;

    // Commands are written here and read by RunLiveTradingSessionAsync
    private Channel<TradingCommand>? _commandChannel;
    private CancellationTokenSource? _sessionCts;
    private Task? _sessionTask;

    public LiveTradingViewModel(IMarketDataClient client, IUiDispatcher dispatcher)
    {
        _client     = client;
        _dispatcher = dispatcher;
    }

    // ── Connection state ──────────────────────────────────────────────────────

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(ConnectCommand))]
    [NotifyCanExecuteChangedFor(nameof(DisconnectCommand))]
    [NotifyCanExecuteChangedFor(nameof(SubscribeCommand))]
    [NotifyCanExecuteChangedFor(nameof(BuyCommand))]
    [NotifyCanExecuteChangedFor(nameof(SellCommand))]
    private bool _isConnected;

    [ObservableProperty]
    private string? _errorMessage;

    // ── Order entry fields ────────────────────────────────────────────────────

    [ObservableProperty] private string _orderSymbol   = "AAPL";
    [ObservableProperty] private int    _orderQuantity = 100;
    [ObservableProperty] private double _limitPrice;   // 0 = market order

    /// <summary>Comma-separated list of symbols to subscribe to, e.g. "AAPL,MSFT".</summary>
    [ObservableProperty] private string _subscribeSymbols = "AAPL,MSFT";

    // ── Live data collections ─────────────────────────────────────────────────

    /// <summary>Rolling event log (fills, acks, alerts) — newest first.</summary>
    public ObservableCollection<string> EventLog { get; } = [];

    /// <summary>Current prices for all subscribed symbols.</summary>
    public ObservableCollection<PriceUpdatedEvent> LivePrices { get; } = [];

    // ── Commands ──────────────────────────────────────────────────────────────

    private bool CanConnect    => !IsConnected;
    private bool CanDisconnect => IsConnected;

    [RelayCommand(CanExecute = nameof(CanConnect))]
    private async Task ConnectAsync()
    {
        _commandChannel = Channel.CreateUnbounded<TradingCommand>(
            new UnboundedChannelOptions { SingleWriter = false, SingleReader = true });

        _sessionCts = new CancellationTokenSource();
        IsConnected  = true;
        ErrorMessage = null;

        _dispatcher.Dispatch(() =>
        {
            EventLog.Clear();
            LivePrices.Clear();
        });

        try
        {
            _sessionTask = _client.RunLiveTradingSessionAsync(
                _commandChannel.Reader.ReadAllAsync(_sessionCts.Token),
                OnEventReceivedAsync,
                _sessionCts.Token);

            await _sessionTask;
        }
        catch (OperationCanceledException)
        {
            // Graceful disconnect
        }
        catch (RpcException ex) when (ex.StatusCode == StatusCode.Cancelled)
        {
            // Server confirmed the cancellation — treat identically to a local disconnect
        }
        catch (Exception ex)
        {
            ErrorMessage = $"Session error: {ex.Message}";
        }
        finally
        {
            IsConnected = false;
        }
    }

    [RelayCommand(CanExecute = nameof(CanDisconnect))]
    private async Task DisconnectAsync()
    {
        // Complete the command channel to tell the server we are done sending
        _commandChannel?.Writer.TryComplete();
        // Wait for the session to drain cleanly, then cancel if it takes too long
        if (_sessionTask is not null)
        {
            var timeout = Task.Delay(TimeSpan.FromSeconds(3));
            await Task.WhenAny(_sessionTask, timeout);
        }
        _sessionCts?.Cancel();
    }

    [RelayCommand(CanExecute = nameof(CanDisconnect))]
    private async Task SubscribeAsync()
    {
        if (_commandChannel is null) return;

        var symbols = SubscribeSymbols
            .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(s => s.ToUpperInvariant())
            .ToList();

        await _commandChannel.Writer.WriteAsync(new SubscribeCommand(symbols));
    }

    [RelayCommand(CanExecute = nameof(CanDisconnect))]
    private async Task BuyAsync()  => await PlaceOrderAsync(TradeDirection.Buy);

    [RelayCommand(CanExecute = nameof(CanDisconnect))]
    private async Task SellAsync() => await PlaceOrderAsync(TradeDirection.Sell);

    // ── Event handler (called from the background reading loop) ───────────────

    private Task OnEventReceivedAsync(TradingEvent evt)
    {
        _dispatcher.Dispatch(() =>
        {
            var logEntry = evt switch
            {
                AlertEvent alert =>
                    $"[{alert.Severity}] {alert.Text}",

                OrderAcknowledgedEvent ack =>
                    $"✓ Order {ack.ClientOrderId} {ack.Status} (Server ID: {ack.ServerOrderId})",

                OrderFilledEvent fill =>
                    $"● FILLED {fill.Direction} {fill.FilledQuantity} {fill.Symbol} @ ${fill.FillPrice:F2}",

                PriceUpdatedEvent price => null, // handled separately below

                _ => null,
            };

            if (logEntry is not null)
            {
                EventLog.Insert(0, $"{DateTime.Now:HH:mm:ss}  {logEntry}");
                if (EventLog.Count > 100)
                    EventLog.RemoveAt(100);
            }

            if (evt is PriceUpdatedEvent priceEvt)
            {
                var existing = LivePrices.FirstOrDefault(p => p.Symbol == priceEvt.Symbol);
                if (existing is not null)
                    LivePrices[LivePrices.IndexOf(existing)] = priceEvt;
                else
                    LivePrices.Add(priceEvt);
            }
        });

        return Task.CompletedTask;
    }

    // ── Private helpers ───────────────────────────────────────────────────────

    private async Task PlaceOrderAsync(TradeDirection direction)
    {
        if (_commandChannel is null) return;

        var orderId = Guid.NewGuid().ToString("N")[..8].ToUpperInvariant();

        await _commandChannel.Writer.WriteAsync(new PlaceOrderCommand(
            ClientOrderId: orderId,
            Symbol:        OrderSymbol.Trim().ToUpperInvariant(),
            Direction:     direction,
            Quantity:      OrderQuantity,
            LimitPrice:    LimitPrice));
    }
}
