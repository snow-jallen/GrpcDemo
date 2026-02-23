using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Grpc.Core;
using GrpcDemo.Core.Contracts;
using GrpcDemo.Core.Models;

namespace GrpcDemo.Core.ViewModels;

/// <summary>
/// Demonstrates SERVER STREAMING.
/// The client sends one request and the server pushes price updates
/// continuously — no polling required.
/// </summary>
public sealed partial class StreamingViewModel : ObservableObject
{
    private readonly IMarketDataClient _client;
    private readonly IUiDispatcher _dispatcher;
    private CancellationTokenSource? _streamCts;

    public StreamingViewModel(IMarketDataClient client, IUiDispatcher dispatcher)
    {
        _client     = client;
        _dispatcher = dispatcher;
    }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(StartStreamingCommand))]
    [NotifyCanExecuteChangedFor(nameof(StopStreamingCommand))]
    private bool _isStreaming;

    [ObservableProperty]
    private string _symbol = "MSFT";

    [ObservableProperty]
    private int _updateIntervalMs = 500;

    [ObservableProperty]
    private StockQuote? _latestQuote;

    [ObservableProperty]
    private string? _errorMessage;

    /// <summary>Keeps a rolling window of the last 50 quotes for display.</summary>
    public ObservableCollection<StockQuote> QuoteHistory { get; } = [];

    private bool CanStart => !IsStreaming;
    private bool CanStop  => IsStreaming;

    [RelayCommand(CanExecute = nameof(CanStart))]
    private async Task StartStreamingAsync()
    {
        _streamCts = new CancellationTokenSource();
        IsStreaming = true;
        ErrorMessage = null;

        _dispatcher.Dispatch(() => QuoteHistory.Clear());

        try
        {
            await foreach (var quote in _client.StreamQuotesAsync(
                Symbol.Trim(), UpdateIntervalMs, maxUpdates: 0, _streamCts.Token))
            {
                LatestQuote = quote;

                _dispatcher.Dispatch(() =>
                {
                    QuoteHistory.Insert(0, quote);
                    if (QuoteHistory.Count > 50)
                        QuoteHistory.RemoveAt(50);
                });
            }
        }
        catch (OperationCanceledException)
        {
            // Expected when the user presses Stop
        }
        catch (RpcException ex) when (ex.StatusCode == StatusCode.Cancelled)
        {
            // Server confirmed the cancellation — treat identically to a local stop
        }
        catch (Exception ex)
        {
            ErrorMessage = $"Stream error: {ex.Message}";
        }
        finally
        {
            IsStreaming = false;
            _streamCts.Dispose();
            _streamCts = null;
        }
    }

    [RelayCommand(CanExecute = nameof(CanStop))]
    private void StopStreaming()
    {
        _streamCts?.Cancel();
    }
}
