namespace RailwayErp.App.Views;

public partial class MovementsPage : ContentPage
{
    public MovementsPage(MovementsViewModel viewModel)
    {
        InitializeComponent();
        BindingContext = viewModel;
    }

    protected override void OnAppearing()
    {
        base.OnAppearing();
        ((MovementsViewModel)BindingContext).LoadCommand.Execute(null);
    }
}
