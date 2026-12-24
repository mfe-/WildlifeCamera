using Microsoft.Extensions.DependencyInjection;
using ZXing.Net.Maui;

namespace BabyPhone;

public partial class PairingScanPage : ContentPage
{
    PairingService? _pairing;
    readonly Action<PairingProfile> _onPaired;
    bool _handled;

    public PairingScanPage(Action<PairingProfile> onPaired)
    {
        InitializeComponent();
        _onPaired = onPaired;
        Scanner.Options = new BarcodeReaderOptions
        {
            Formats = BarcodeFormats.TwoDimensional,
            AutoRotate = true,
            Multiple = false
        };
    }

    protected override void OnAppearing()
    {
        base.OnAppearing();
        var services = Handler?.MauiContext?.Services
            ?? IPlatformApplication.Current?.Services
            ?? throw new InvalidOperationException("MAUI services are not available.");
        _pairing ??= services.GetRequiredService<PairingService>();
    }

    async void OnBarcodesDetected(object? sender, BarcodeDetectionEventArgs e)
    {
        if (_handled)
            return;

        var value = e.Results.FirstOrDefault()?.Value;
        if (string.IsNullOrWhiteSpace(value))
            return;

        _handled = true;
        try
        {
            var profile = _pairing!.DecodeAndStore(value);
            await MainThread.InvokeOnMainThreadAsync(async () =>
            {
                _onPaired(profile);
                await Navigation.PopAsync();
            });
        }
        catch (Exception ex)
        {
            _handled = false;
            await MainThread.InvokeOnMainThreadAsync(() => StatusLabel.Text = ex.Message);
        }
    }
}
