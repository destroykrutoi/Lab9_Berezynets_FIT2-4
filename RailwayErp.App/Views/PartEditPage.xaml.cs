namespace RailwayErp.App.Views;

public partial class PartEditPage : ContentPage, IQueryAttributable
{
    public PartEditPage(PartEditViewModel viewModel)
    {
        InitializeComponent();
        BindingContext = viewModel;
    }

    public void ApplyQueryAttributes(IDictionary<string, object> query) =>
        ((IQueryReceiver)BindingContext).ApplyQueryAttributes(query);
}
