using GrpcDemo.Core.ViewModels;

namespace GrpcDemo.Maui.Pages;

public partial class StreamingPage : ContentPage
{
    public StreamingPage(StreamingViewModel viewModel)
    {
        InitializeComponent();
        BindingContext = viewModel;
    }
}
