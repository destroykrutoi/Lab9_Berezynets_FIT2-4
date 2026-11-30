namespace RailwayErp.App.Views;

public partial class MovementEditPage : ContentPage, IQueryAttributable
{
    public MovementEditPage(MovementEditViewModel viewModel)
    {
        InitializeComponent();
        BindingContext = viewModel;
    }

    public void ApplyQueryAttributes(IDictionary<string, object> query) =>
        ((IQueryReceiver)BindingContext).ApplyQueryAttributes(query);
}
