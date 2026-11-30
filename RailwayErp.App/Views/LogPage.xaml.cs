using RailwayErp.Core.ViewModels;

namespace RailwayErp.App.Views;

public partial class LogPage : ContentPage
{
    public LogPage(LogViewModel viewModel)
    {
        InitializeComponent();
        BindingContext = viewModel;
    }

    protected override void OnAppearing()
    {
        base.OnAppearing();
        (BindingContext as LogViewModel)?.RefreshCommand.Execute(null);
    }
}
