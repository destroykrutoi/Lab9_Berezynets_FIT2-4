namespace RailwayErp.App.Views;

public partial class InventoryPage : ContentPage
{
    public InventoryPage(InventoryViewModel viewModel)
    {
        InitializeComponent();
        BindingContext = viewModel;
    }

    protected override void OnAppearing()
    {
        base.OnAppearing();
        ((InventoryViewModel)BindingContext).LoadCommand.Execute(null);
    }
}
