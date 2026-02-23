using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using GrpcDemo.Core.Contracts;
using GrpcDemo.Core.Models;

namespace GrpcDemo.Core.ViewModels;

/// <summary>
/// Demonstrates the UNARY gRPC pattern.
/// One request → one response, exactly like a REST call but with binary
/// framing, generated types, and propagated deadlines.
/// </summary>
public sealed partial class DashboardViewModel : ObservableObject
{
    private readonly IMarketDataClient _client;

    public DashboardViewModel(IMarketDataClient client) => _client = client;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(FetchQuoteCommand))]
    private string _symbol = "AAPL";

    [ObservableProperty]
    private StockQuote? _currentQuote;

    [ObservableProperty]
    private bool _isLoading;

    [ObservableProperty]
    private string? _errorMessage;

    private bool CanFetchQuote => !IsLoading && !string.IsNullOrWhiteSpace(Symbol);

    [RelayCommand(CanExecute = nameof(CanFetchQuote))]
    private async Task FetchQuoteAsync(CancellationToken ct)
    {
        IsLoading    = true;
        ErrorMessage = null;
        CurrentQuote = null;

        try
        {
            CurrentQuote = await _client.GetQuoteAsync(Symbol.Trim(), ct);
        }
        catch (OperationCanceledException)
        {
            ErrorMessage = "Request cancelled.";
        }
        catch (Exception ex)
        {
            ErrorMessage = $"Error: {ex.Message}";
        }
        finally
        {
            IsLoading = false;
        }
    }
}
