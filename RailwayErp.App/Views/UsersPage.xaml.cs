using RailwayErp.Core.ViewModels;

namespace RailwayErp.App.Views;

public partial class UsersPage : ContentPage
{
    public UsersPage(UsersViewModel viewModel)
    {
        InitializeComponent();
        BindingContext = viewModel;
    }

    protected override void OnAppearing()
    {
        base.OnAppearing();
        (BindingContext as UsersViewModel)?.LoadCommand.Execute(null);
    }
}
