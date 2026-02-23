using GrpcDemo.Core.Contracts;
using GrpcDemo.Core.Models;
using GrpcDemo.Core.ViewModels;
using Moq;

namespace GrpcDemo.Tests.Unit.ViewModels;

/// <summary>
/// Unit tests for <see cref="BatchTradesViewModel"/> — the CLIENT STREAMING gRPC pattern.
/// </summary>
public sealed class BatchTradesViewModelTests
{
    private readonly Mock<IMarketDataClient> _clientMock = new();
    private BatchTradesViewModel CreateSut() => new(_clientMock.Object);

    // ── Adding trades ─────────────────────────────────────────────────────────

    [Fact]
    public void AddTrade_AppendsToPendingTrades()
    {
        var sut = CreateSut();
        sut.TradeSymbol    = "AAPL";
        sut.TradeDirection = TradeDirection.Buy;
        sut.TradeQuantity  = 100;
        sut.TradePrice     = 195.50;

        sut.AddTradeCommand.Execute(null);

        Assert.Single(sut.PendingTrades);
        Assert.Equal("AAPL", sut.PendingTrades[0].Symbol);
        Assert.Equal(TradeDirection.Buy, sut.PendingTrades[0].Direction);
    }

    [Fact]
    public void AddTrade_NormalizesSymbolToUppercase()
    {
        var sut = CreateSut();
        sut.TradeSymbol = "aapl";

        sut.AddTradeCommand.Execute(null);

        Assert.Equal("AAPL", sut.PendingTrades[0].Symbol);
    }

    [Fact]
    public void ClearTrades_RemovesAllPendingTrades()
    {
        var sut = CreateSut();
        sut.AddTradeCommand.Execute(null);
        sut.AddTradeCommand.Execute(null);

        sut.ClearTradesCommand.Execute(null);

        Assert.Empty(sut.PendingTrades);
    }

    // ── Submit trades ─────────────────────────────────────────────────────────

    [Fact]
    public async Task SubmitTrades_CallsClientWithAllPendingTrades()
    {
        var expectedSummary = new TradesSummary(2, 1, 1, 390.00);
        IEnumerable<Trade>? capturedTrades = null;

        _clientMock
            .Setup(c => c.SubmitTradesAsync(It.IsAny<IEnumerable<Trade>>(), It.IsAny<CancellationToken>()))
            .Callback<IEnumerable<Trade>, CancellationToken>((trades, _) => capturedTrades = trades)
            .ReturnsAsync(expectedSummary);

        var sut = CreateSut();
        sut.TradeSymbol = "AAPL"; sut.TradeQuantity = 10; sut.TradePrice = 195; sut.TradeDirection = TradeDirection.Buy;
        sut.AddTradeCommand.Execute(null);
        sut.TradeSymbol = "MSFT"; sut.TradeQuantity = 5;  sut.TradePrice = 195; sut.TradeDirection = TradeDirection.Sell;
        sut.AddTradeCommand.Execute(null);

        await sut.SubmitTradesCommand.ExecuteAsync(null);

        Assert.NotNull(capturedTrades);
        Assert.Equal(2, capturedTrades!.Count());
    }

    [Fact]
    public async Task SubmitTrades_PopulatesLastSummary_OnSuccess()
    {
        var expected = new TradesSummary(3, 2, 1, 1000.00);
        _clientMock
            .Setup(c => c.SubmitTradesAsync(It.IsAny<IEnumerable<Trade>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(expected);

        var sut = CreateSut();
        sut.AddTradeCommand.Execute(null); // add at least one trade

        await sut.SubmitTradesCommand.ExecuteAsync(null);

        Assert.Equal(expected, sut.LastSummary);
    }

    [Fact]
    public async Task SubmitTrades_ClearsPendingTrades_AfterSuccess()
    {
        _clientMock
            .Setup(c => c.SubmitTradesAsync(It.IsAny<IEnumerable<Trade>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new TradesSummary(1, 1, 0, 100));

        var sut = CreateSut();
        sut.AddTradeCommand.Execute(null);
        sut.AddTradeCommand.Execute(null);

        await sut.SubmitTradesCommand.ExecuteAsync(null);

        Assert.Empty(sut.PendingTrades);
    }

    [Fact]
    public async Task SubmitTrades_SetsErrorMessage_OnFailure()
    {
        _clientMock
            .Setup(c => c.SubmitTradesAsync(It.IsAny<IEnumerable<Trade>>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new Exception("gRPC unavailable"));

        var sut = CreateSut();
        sut.AddTradeCommand.Execute(null);

        await sut.SubmitTradesCommand.ExecuteAsync(null);

        Assert.NotNull(sut.ErrorMessage);
        Assert.Contains("gRPC unavailable", sut.ErrorMessage);
    }

    // ── CanExecute ────────────────────────────────────────────────────────────

    [Fact]
    public void SubmitTradesCommand_IsDisabled_WhenBasketIsEmpty()
    {
        var sut = CreateSut();
        Assert.False(sut.SubmitTradesCommand.CanExecute(null));
    }
}
