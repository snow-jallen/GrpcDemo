using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using GrpcDemo.Core.Contracts;
using GrpcDemo.Core.Models;

namespace GrpcDemo.Core.ViewModels;

/// <summary>
/// Demonstrates CLIENT STREAMING.
/// The user builds a basket of trades locally and submits them all to the server
/// in one streaming call. The server returns an aggregate summary once the
/// entire stream has been received.
/// </summary>
public sealed partial class BatchTradesViewModel : ObservableObject
{
    private readonly IMarketDataClient _client;

    public BatchTradesViewModel(IMarketDataClient client) => _client = client;

    // ── Pending trade basket ───────────────────────────────────────────────────

    public ObservableCollection<Trade> PendingTrades { get; } = [];

    [ObservableProperty] private string         _tradeSymbol    = "AAPL";
    [ObservableProperty] private TradeDirection _tradeDirection = TradeDirection.Buy;
    [ObservableProperty] private int            _tradeQuantity  = 100;
    [ObservableProperty] private double         _tradePrice     = 195.50;

    // ── Submission state ───────────────────────────────────────────────────────

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(SubmitTradesCommand))]
    private bool _isSubmitting;

    [ObservableProperty]
    private TradesSummary? _lastSummary;

    [ObservableProperty]
    private string? _errorMessage;

    // ── Commands ───────────────────────────────────────────────────────────────

    [RelayCommand]
    private void AddTrade()
    {
        PendingTrades.Add(new Trade(
            TradeSymbol.Trim().ToUpperInvariant(),
            TradeDirection,
            TradeQuantity,
            TradePrice));
        SubmitTradesCommand.NotifyCanExecuteChanged();
    }

    [RelayCommand]
    private void ClearTrades()
    {
        PendingTrades.Clear();
        SubmitTradesCommand.NotifyCanExecuteChanged();
    }

    private bool CanSubmit => !IsSubmitting && PendingTrades.Count > 0;

    [RelayCommand(CanExecute = nameof(CanSubmit))]
    private async Task SubmitTradesAsync(CancellationToken ct)
    {
        IsSubmitting = true;
        ErrorMessage = null;
        LastSummary  = null;

        try
        {
            LastSummary = await _client.SubmitTradesAsync([.. PendingTrades], ct);
            PendingTrades.Clear();
        }
        catch (OperationCanceledException)
        {
            ErrorMessage = "Submission cancelled.";
        }
        catch (Exception ex)
        {
            ErrorMessage = $"Submit error: {ex.Message}";
        }
        finally
        {
            IsSubmitting = false;
        }
    }
}
