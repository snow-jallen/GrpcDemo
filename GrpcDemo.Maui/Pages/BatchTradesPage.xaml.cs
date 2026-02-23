using GrpcDemo.Core.ViewModels;

namespace GrpcDemo.Maui.Pages;

public partial class BatchTradesPage : ContentPage
{
    public BatchTradesPage(BatchTradesViewModel viewModel)
    {
        InitializeComponent();
        BindingContext = viewModel;
    }
}
