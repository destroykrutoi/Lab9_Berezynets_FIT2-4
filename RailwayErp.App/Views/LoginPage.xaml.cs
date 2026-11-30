using RailwayErp.Core.ViewModels;

namespace RailwayErp.App.Views;

public partial class LoginPage : ContentPage
{
    public LoginPage(LoginViewModel viewModel)
    {
        InitializeComponent();
        BindingContext = viewModel;
    }

    protected override void OnAppearing()
    {
        base.OnAppearing();
        (BindingContext as LoginViewModel)?.InitializeCommand.Execute(null);
    }
}
