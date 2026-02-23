using GrpcDemo.Core.Contracts;
using GrpcDemo.Core.Models;
using GrpcDemo.Core.ViewModels;
using GrpcDemo.Tests.Unit.Helpers;
using Moq;

namespace GrpcDemo.Tests.Unit.ViewModels;

/// <summary>
/// Unit tests for <see cref="StreamingViewModel"/> — the SERVER STREAMING gRPC pattern.
/// </summary>
public sealed class StreamingViewModelTests
{
    private readonly Mock<IMarketDataClient> _clientMock = new();
    private readonly TestDispatcher _dispatcher = new();

    private StreamingViewModel CreateSut() =>
        new(_clientMock.Object, _dispatcher);

    private static StockQuote Quote(double price) =>
        new("AAPL", price, 0, 0, 0, DateTime.UtcNow);

    // ── Streaming updates ─────────────────────────────────────────────────────

    [Fact]
    public async Task StartStreaming_PopulatesQuoteHistory_FromStream()
    {
        var quotes = new[] { Quote(100), Quote(101), Quote(102) };
        _clientMock
            .Setup(c => c.StreamQuotesAsync(
                It.IsAny<string>(), It.IsAny<int>(), It.IsAny<int>(),
                It.IsAny<CancellationToken>()))
            .Returns(TestAsyncEnumerable.From(quotes));

        var sut = CreateSut();
        await sut.StartStreamingCommand.ExecuteAsync(null);

        Assert.Equal(3, sut.QuoteHistory.Count);
        Assert.Equal(102, sut.QuoteHistory[0].Price); // newest first
        Assert.Equal(100, sut.QuoteHistory[2].Price);
    }

    [Fact]
    public async Task StartStreaming_UpdatesLatestQuote_WithMostRecentPrice()
    {
        var quotes = new[] { Quote(50), Quote(60), Quote(70) };
        _clientMock
            .Setup(c => c.StreamQuotesAsync(
                It.IsAny<string>(), It.IsAny<int>(), It.IsAny<int>(),
                It.IsAny<CancellationToken>()))
            .Returns(TestAsyncEnumerable.From(quotes));

        var sut = CreateSut();
        await sut.StartStreamingCommand.ExecuteAsync(null);

        Assert.Equal(70, sut.LatestQuote!.Price);
    }

    [Fact]
    public async Task StartStreaming_CapsHistoryAt50Entries()
    {
        var quotes = Enumerable.Range(1, 60).Select(i => Quote(i)).ToArray();
        _clientMock
            .Setup(c => c.StreamQuotesAsync(
                It.IsAny<string>(), It.IsAny<int>(), It.IsAny<int>(),
                It.IsAny<CancellationToken>()))
            .Returns(TestAsyncEnumerable.From(quotes));

        var sut = CreateSut();
        await sut.StartStreamingCommand.ExecuteAsync(null);

        Assert.Equal(50, sut.QuoteHistory.Count);
    }

    // ── Stop streaming ────────────────────────────────────────────────────────

    [Fact]
    public async Task StopStreaming_SetsIsStreamingFalse()
    {
        // Return an infinite-like stream that only stops on cancellation
        _clientMock
            .Setup(c => c.StreamQuotesAsync(
                It.IsAny<string>(), It.IsAny<int>(), It.IsAny<int>(),
                It.IsAny<CancellationToken>()))
            // Moq cannot use async delegates for IAsyncEnumerable returns;
            // pass a synchronous delegate that yields an async generator instead.
            .Returns((string _, int __, int ___, CancellationToken ct) =>
                InfiniteQuoteStream(ct));

        var sut = CreateSut();

        var streamTask = sut.StartStreamingCommand.ExecuteAsync(null);

        // Give the stream a moment to start, then stop it
        await Task.Delay(50);
        sut.StopStreamingCommand.Execute(null);

        await streamTask;

        Assert.False(sut.IsStreaming);
    }

    private static async IAsyncEnumerable<StockQuote> InfiniteQuoteStream(
        [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken ct)
    {
        while (true)
        {
            ct.ThrowIfCancellationRequested();
            yield return Quote(100);
            await Task.Delay(10, ct).ConfigureAwait(false);
        }
    }

    // ── CanExecute logic ──────────────────────────────────────────────────────

    [Fact]
    public void StopStreamingCommand_IsDisabled_WhenNotStreaming()
    {
        var sut = CreateSut();
        Assert.False(sut.StopStreamingCommand.CanExecute(null));
    }

    // ── Error handling ────────────────────────────────────────────────────────

    [Fact]
    public async Task StartStreaming_SetsErrorMessage_WhenStreamThrows()
    {
        _clientMock
            .Setup(c => c.StreamQuotesAsync(
                It.IsAny<string>(), It.IsAny<int>(), It.IsAny<int>(),
                It.IsAny<CancellationToken>()))
            .Throws(new InvalidOperationException("Connection lost"));

        var sut = CreateSut();
        await sut.StartStreamingCommand.ExecuteAsync(null);

        Assert.NotNull(sut.ErrorMessage);
        Assert.Contains("Connection lost", sut.ErrorMessage);
        Assert.False(sut.IsStreaming);
    }
}
