using FourDApp.Services;

namespace FourDApp;

public partial class MainPage : ContentPage
{
    private readonly CustomerService _service;

    public MainPage(CustomerService service)
    {
        InitializeComponent();
        _service = service;
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        try
        {
            StatusLabel.Text = "Signing in…";
            await _service.SignInAsync();
            var customer = await _service.FirstCustomerAsync();
            StatusLabel.Text = customer.GetRawText();
        }
        catch (Exception ex)
        {
            StatusLabel.Text = ex.Message;
        }
    }
}
