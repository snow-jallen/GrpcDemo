using GrpcDemo.Core.Contracts;

namespace GrpcDemo.Tests.Unit.Helpers;

/// <summary>
/// Synchronous IUiDispatcher for unit tests — runs actions inline on the
/// calling thread, removing any async dispatch complexity from assertions.
/// </summary>
public sealed class TestDispatcher : IUiDispatcher
{
    public void Dispatch(Action action) => action();
}
