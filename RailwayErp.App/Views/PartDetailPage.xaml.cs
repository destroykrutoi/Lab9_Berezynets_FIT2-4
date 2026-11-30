namespace RailwayErp.App.Views;

public partial class PartDetailPage : ContentPage, IQueryAttributable
{
    public PartDetailPage(PartDetailViewModel viewModel)
    {
        InitializeComponent();
        BindingContext = viewModel;
    }

    // параметри Shell (об'єкт SparePart, id з deep link, результат форми) → ViewModel ядра
    public void ApplyQueryAttributes(IDictionary<string, object> query) =>
        ((IQueryReceiver)BindingContext).ApplyQueryAttributes(query);
}
