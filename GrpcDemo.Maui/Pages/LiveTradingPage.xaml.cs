using GrpcDemo.Core.ViewModels;

namespace GrpcDemo.Maui.Pages;

public partial class LiveTradingPage : ContentPage
{
    private readonly LiveTradingViewModel _vm;

    public LiveTradingPage(LiveTradingViewModel viewModel)
    {
        InitializeComponent();
        BindingContext = _vm = viewModel;
    }

    // Disconnect gracefully when the user navigates away
    protected override async void OnDisappearing()
    {
        base.OnDisappearing();
        if (_vm.IsConnected)
            await _vm.DisconnectCommand.ExecuteAsync(null);
    }
}
