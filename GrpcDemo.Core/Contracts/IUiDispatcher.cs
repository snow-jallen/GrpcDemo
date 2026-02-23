namespace GrpcDemo.Core.Contracts;

/// <summary>
/// Abstracts UI-thread dispatch so ViewModels in the platform-agnostic Core
/// library can marshal ObservableCollection mutations to the UI thread without
/// depending on any platform API (MAUI, WPF, etc.).
/// </summary>
public interface IUiDispatcher
{
    /// <summary>
    /// Runs <paramref name="action"/> on the UI thread. Returns immediately if the
    /// caller is already on the UI thread; otherwise queues the work.
    /// </summary>
    void Dispatch(Action action);
}
