using GrpcDemo.Core.Contracts;
using GrpcDemo.Core.Models;
using GrpcDemo.Core.ViewModels;
using Moq;

namespace GrpcDemo.Tests.Unit.ViewModels;

/// <summary>
/// Unit tests for <see cref="DashboardViewModel"/> — the UNARY gRPC pattern.
/// <para>
/// The ViewModel depends on <see cref="IMarketDataClient"/> which is mocked here,
/// so these tests run instantly with no server, no network, and no generated gRPC stubs.
/// This is exactly the benefit of putting gRPC calls behind an interface.
/// </para>
/// </summary>
public sealed class DashboardViewModelTests
{
    private readonly Mock<IMarketDataClient> _clientMock = new();
    private DashboardViewModel CreateSut() => new(_clientMock.Object);

    // ── FetchQuote happy path ──────────────────────────────────────────────────

    [Fact]
    public async Task FetchQuote_PopulatesCurrentQuote_WhenServerResponds()
    {
        var expected = new StockQuote("AAPL", 195.50, 0.50, 0.26, 10_000_000, DateTime.UtcNow);
        _clientMock
            .Setup(c => c.GetQuoteAsync("AAPL", It.IsAny<CancellationToken>()))
            .ReturnsAsync(expected);

        var sut = CreateSut();
        sut.Symbol = "AAPL";

        await sut.FetchQuoteCommand.ExecuteAsync(null);

        Assert.Equal(expected, sut.CurrentQuote);
        Assert.Null(sut.ErrorMessage);
        Assert.False(sut.IsLoading);
    }

    [Fact]
    public async Task FetchQuote_UpperCasesSymbol_BeforeSendingToServer()
    {
        _clientMock
            .Setup(c => c.GetQuoteAsync("MSFT", It.IsAny<CancellationToken>()))
            .ReturnsAsync(new StockQuote("MSFT", 420, 0, 0, 1, DateTime.UtcNow));

        var sut = CreateSut();
        sut.Symbol = "msft"; // lowercase input

        await sut.FetchQuoteCommand.ExecuteAsync(null);

        _clientMock.Verify(c => c.GetQuoteAsync("msft", It.IsAny<CancellationToken>()), Times.Once);
    }

    // ── Error handling ─────────────────────────────────────────────────────────

    [Fact]
    public async Task FetchQuote_SetsErrorMessage_WhenClientThrows()
    {
        _clientMock
            .Setup(c => c.GetQuoteAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new InvalidOperationException("Server unreachable"));

        var sut = CreateSut();

        await sut.FetchQuoteCommand.ExecuteAsync(null);

        Assert.NotNull(sut.ErrorMessage);
        Assert.Contains("Server unreachable", sut.ErrorMessage);
        Assert.Null(sut.CurrentQuote);
        Assert.False(sut.IsLoading);
    }

    [Fact]
    public async Task FetchQuote_SetsErrorMessage_WhenCancelled()
    {
        _clientMock
            .Setup(c => c.GetQuoteAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new OperationCanceledException());

        var sut = CreateSut();

        await sut.FetchQuoteCommand.ExecuteAsync(null);

        Assert.Equal("Request cancelled.", sut.ErrorMessage);
    }

    // ── Loading state ──────────────────────────────────────────────────────────

    [Fact]
    public async Task FetchQuote_ResetsIsLoading_AfterCompletion()
    {
        _clientMock
            .Setup(c => c.GetQuoteAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new StockQuote("X", 1, 0, 0, 0, DateTime.UtcNow));

        var sut = CreateSut();
        await sut.FetchQuoteCommand.ExecuteAsync(null);

        Assert.False(sut.IsLoading);
    }

    // ── CanExecute ────────────────────────────────────────────────────────────

    [Fact]
    public void FetchQuoteCommand_IsDisabled_WhenSymbolIsEmpty()
    {
        var sut = CreateSut();
        sut.Symbol = string.Empty;

        Assert.False(sut.FetchQuoteCommand.CanExecute(null));
    }
}
