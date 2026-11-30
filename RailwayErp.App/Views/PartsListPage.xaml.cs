namespace RailwayErp.App.Views;

// code-behind лише передає події життєвого циклу сторінки у ViewModel
public partial class PartsListPage : ContentPage, IQueryAttributable
{
    private readonly PartsListViewModel _vm;

    public PartsListPage(PartsListViewModel viewModel)
    {
        InitializeComponent();
        BindingContext = _vm = viewModel;
    }

    protected override void OnAppearing()
    {
        base.OnAppearing();
        _vm.UpdateSession();
        _vm.LoadCommand.Execute(null);
        _vm.StartSensors(); // акселерометр — лише поки список на екрані
    }

    protected override void OnDisappearing()
    {
        _vm.StopSensors();
        base.OnDisappearing();
    }

    public void ApplyQueryAttributes(IDictionary<string, object> query) => _vm.ApplyQueryAttributes(query);
}
