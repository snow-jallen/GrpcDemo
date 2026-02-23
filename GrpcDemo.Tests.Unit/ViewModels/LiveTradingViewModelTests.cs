using GrpcDemo.Core.Contracts;
using GrpcDemo.Core.Models;
using GrpcDemo.Core.ViewModels;
using GrpcDemo.Tests.Unit.Helpers;
using Moq;

namespace GrpcDemo.Tests.Unit.ViewModels;

/// <summary>
/// Unit tests for <see cref="LiveTradingViewModel"/> — the BIDIRECTIONAL STREAMING pattern.
/// <para>
/// The bidirectional session is mocked by capturing the <c>onEvent</c> callback
/// and invoking it directly, letting us verify ViewModel behaviour in response to
/// each event type without any network or gRPC infrastructure.
/// </para>
/// </summary>
public sealed class LiveTradingViewModelTests
{
    private readonly Mock<IMarketDataClient> _clientMock = new();
    private readonly TestDispatcher _dispatcher = new();

    private LiveTradingViewModel CreateSut() =>
        new(_clientMock.Object, _dispatcher);

    // ── Connection state ───────────────────────────────────────────────────────

    [Fact]
    public async Task Connect_SetsIsConnectedTrue_DuringSession()
    {
        var sessionStarted = new TaskCompletionSource();
        var sessionCanFinish = new TaskCompletionSource();
        bool wasConnected = false;

        _clientMock
            .Setup(c => c.RunLiveTradingSessionAsync(
                It.IsAny<IAsyncEnumerable<TradingCommand>>(),
                It.IsAny<Func<TradingEvent, Task>>(),
                It.IsAny<CancellationToken>()))
            .Returns(async (IAsyncEnumerable<TradingCommand> _, Func<TradingEvent, Task> __, CancellationToken ___) =>
            {
                sessionStarted.SetResult();
                await sessionCanFinish.Task;
            });

        var sut = CreateSut();
        var connectTask = sut.ConnectCommand.ExecuteAsync(null);

        await sessionStarted.Task;
        wasConnected = sut.IsConnected;
        sessionCanFinish.SetResult();
        await connectTask;

        Assert.True(wasConnected);
        Assert.False(sut.IsConnected); // cleaned up after session ends
    }

    // ── Event log ─────────────────────────────────────────────────────────────

    [Fact]
    public async Task AlertEvent_AppendsToEventLog()
    {
        Func<TradingEvent, Task>? capturedHandler = null;

        _clientMock
            .Setup(c => c.RunLiveTradingSessionAsync(
                It.IsAny<IAsyncEnumerable<TradingCommand>>(),
                It.IsAny<Func<TradingEvent, Task>>(),
                It.IsAny<CancellationToken>()))
            .Callback<IAsyncEnumerable<TradingCommand>, Func<TradingEvent, Task>, CancellationToken>(
                (_, handler, _) => capturedHandler = handler)
            .Returns(Task.CompletedTask);

        var sut = CreateSut();
        await sut.ConnectCommand.ExecuteAsync(null);

        await capturedHandler!(new AlertEvent("Test alert", "INFO"));

        Assert.Single(sut.EventLog);
        Assert.Contains("Test alert", sut.EventLog[0]);
    }

    [Fact]
    public async Task OrderFilledEvent_AppendsFillToEventLog()
    {
        Func<TradingEvent, Task>? capturedHandler = null;

        _clientMock
            .Setup(c => c.RunLiveTradingSessionAsync(
                It.IsAny<IAsyncEnumerable<TradingCommand>>(),
                It.IsAny<Func<TradingEvent, Task>>(),
                It.IsAny<CancellationToken>()))
            .Callback<IAsyncEnumerable<TradingCommand>, Func<TradingEvent, Task>, CancellationToken>(
                (_, h, _) => capturedHandler = h)
            .Returns(Task.CompletedTask);

        var sut = CreateSut();
        await sut.ConnectCommand.ExecuteAsync(null);

        await capturedHandler!(new OrderFilledEvent(
            "SRV001", "AAPL", TradeDirection.Buy, 100, 195.50, DateTime.UtcNow));

        Assert.Single(sut.EventLog);
        Assert.Contains("AAPL", sut.EventLog[0]);
        Assert.Contains("195.50", sut.EventLog[0]);
    }

    // ── Live prices ───────────────────────────────────────────────────────────

    [Fact]
    public async Task PriceUpdatedEvent_AddsNewSymbol_ToLivePrices()
    {
        Func<TradingEvent, Task>? capturedHandler = null;

        _clientMock
            .Setup(c => c.RunLiveTradingSessionAsync(
                It.IsAny<IAsyncEnumerable<TradingCommand>>(),
                It.IsAny<Func<TradingEvent, Task>>(),
                It.IsAny<CancellationToken>()))
            .Callback<IAsyncEnumerable<TradingCommand>, Func<TradingEvent, Task>, CancellationToken>(
                (_, h, _) => capturedHandler = h)
            .Returns(Task.CompletedTask);

        var sut = CreateSut();
        await sut.ConnectCommand.ExecuteAsync(null);

        await capturedHandler!(new PriceUpdatedEvent("MSFT", 420.75, 0.25, DateTime.UtcNow));

        Assert.Single(sut.LivePrices);
        Assert.Equal("MSFT", sut.LivePrices[0].Symbol);
        Assert.Equal(420.75, sut.LivePrices[0].Price);
    }

    [Fact]
    public async Task PriceUpdatedEvent_UpdatesExistingSymbol_InLivePrices()
    {
        Func<TradingEvent, Task>? capturedHandler = null;

        _clientMock
            .Setup(c => c.RunLiveTradingSessionAsync(
                It.IsAny<IAsyncEnumerable<TradingCommand>>(),
                It.IsAny<Func<TradingEvent, Task>>(),
                It.IsAny<CancellationToken>()))
            .Callback<IAsyncEnumerable<TradingCommand>, Func<TradingEvent, Task>, CancellationToken>(
                (_, h, _) => capturedHandler = h)
            .Returns(Task.CompletedTask);

        var sut = CreateSut();
        await sut.ConnectCommand.ExecuteAsync(null);

        await capturedHandler!(new PriceUpdatedEvent("AAPL", 195.00, -0.1, DateTime.UtcNow));
        await capturedHandler!(new PriceUpdatedEvent("AAPL", 197.00, +1.0, DateTime.UtcNow));

        // Should still be one entry, updated in place
        Assert.Single(sut.LivePrices);
        Assert.Equal(197.00, sut.LivePrices[0].Price);
    }
}
