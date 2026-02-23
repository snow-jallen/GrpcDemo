using GrpcDemo.Core.Contracts;

namespace GrpcDemo.Maui.Infrastructure;

/// <summary>
/// Implements <see cref="IUiDispatcher"/> using MAUI's <see cref="MainThread"/>,
/// keeping the Core ViewModels free of any platform dependencies.
/// </summary>
public sealed class MauiDispatcher : IUiDispatcher
{
    public void Dispatch(Action action)
    {
        if (MainThread.IsMainThread)
            action();
        else
            MainThread.BeginInvokeOnMainThread(action);
    }
}
