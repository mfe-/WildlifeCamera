using CommunityToolkit.Maui.Behaviors;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Maui.ApplicationModel.DataTransfer;
using WebRTCme.Middleware;

namespace BabyPhone;

public partial class SenderPage : ContentPage
{
    RtcMediaService? _media;
    PairingService? _pairing;
    LocalSignalingService? _signaling;
    PairingQrPayload? _payload;
    bool _loadingCameraSelection;
    bool _loadingSoundSelection;
    bool _loadingDimSelection;
    bool _switchingCamera;
    bool _allowNavigation;
    bool _backConfirmationInProgress;

    public SenderPage()
    {
        InitializeComponent();
        var copyOnLongPress = new Command(async () => await CopyPairingCodeAsync());
        PairingQrContainer.Behaviors.Add(new TouchBehavior
        {
            LongPressDuration = 650,
            LongPressCommand = copyOnLongPress
        });
        PairingText.Behaviors.Add(new TouchBehavior
        {
            LongPressDuration = 650,
            LongPressCommand = copyOnLongPress
        });
    }

    protected override void OnAppearing()
    {
        base.OnAppearing();
        var services = Handler?.MauiContext?.Services
            ?? IPlatformApplication.Current?.Services
            ?? throw new InvalidOperationException("MAUI services are not available.");
        _media ??= services.GetRequiredService<RtcMediaService>();
        _media.CameraChanged -= OnCameraChanged;
        _media.CameraChanged += OnCameraChanged;
        _pairing ??= services.GetRequiredService<PairingService>();
        _signaling ??= services.GetRequiredService<LocalSignalingService>();
        CameraPicker.IsVisible = OperatingSystem.IsAndroid();
        _loadingCameraSelection = true;
        CameraPicker.SelectedIndex = _media.CurrentCamera == SenderCamera.Back ? 1 : 0;
        _loadingCameraSelection = false;
        _loadingSoundSelection = true;
        SenderSoundSwitch.IsToggled = _media.SenderSoundEnabled;
        _loadingSoundSelection = false;
        ScreenDimLabel.IsVisible = ScreenDimPicker.IsVisible = ScreenDimHint.IsVisible = OperatingSystem.IsAndroid();
        _loadingDimSelection = true;
        ScreenDimPicker.SelectedIndex = Array.IndexOf(RtcMediaService.ScreenDimOptions, _media.SenderScreenDimSeconds);
        _loadingDimSelection = false;
        StartButton.IsEnabled = !_signaling.IsRunning;
        StopButton.IsEnabled = _signaling.IsRunning;
        _payload ??= _pairing.CreateSenderPayload("Kinderzimmer", LocalSignalingService.DefaultPort);
        PairingCode.Value = _pairing.Encode(_payload);
        PairingText.Text = PairingCode.Value;
        PairingActionStatus.Text = string.Empty;
        Shell.Current.Navigating -= OnShellNavigating;
        Shell.Current.Navigating += OnShellNavigating;
    }

    protected override void OnDisappearing()
    {
        if (_media is not null)
            _media.CameraChanged -= OnCameraChanged;
        Shell.Current.Navigating -= OnShellNavigating;
        base.OnDisappearing();
    }

    protected override bool OnBackButtonPressed()
    {
        if (_allowNavigation || _signaling?.IsRunning != true)
            return base.OnBackButtonPressed();

        _ = ConfirmStopAndNavigateBackAsync();
        return true;
    }

    async void OnShellNavigating(object? sender, ShellNavigatingEventArgs e)
    {
        if (_allowNavigation || _signaling?.IsRunning != true ||
            e.Source is not (ShellNavigationSource.Pop or ShellNavigationSource.PopToRoot))
            return;

        e.Cancel();
        await ConfirmStopAndNavigateBackAsync();
    }

    async Task ConfirmStopAndNavigateBackAsync()
    {
        if (_backConfirmationInProgress)
            return;

        _backConfirmationInProgress = true;
        try
        {
            var stop = await DisplayAlert(
                "Übertragung beenden?",
                "Möchten Sie die Übertragung beenden? Kamera, Mikrofon und Verbindungen werden beendet.",
                "Ja",
                "Nein");
            if (!stop)
                return;

            await StopStreamingAsync();
            _allowNavigation = true;
            await Navigation.PopAsync();
        }
        finally
        {
            _backConfirmationInProgress = false;
        }
    }

    void OnCameraChanged(SenderCamera camera)
    {
        MainThread.BeginInvokeOnMainThread(() =>
        {
            _loadingCameraSelection = true;
            CameraPicker.SelectedIndex = camera == SenderCamera.Back ? 1 : 0;
            _loadingCameraSelection = false;
            if (_signaling?.IsRunning == true)
                StatusLabel.Text = $"{camera} camera active. Listening on {_payload!.Host}:{_payload.SignalingPort}.";
        });
    }

    async void OnCameraSelectionChanged(object? sender, EventArgs e)
    {
        if (_loadingCameraSelection || CameraPicker.SelectedIndex < 0)
            return;

        var requested = CameraPicker.SelectedIndex == 1 ? SenderCamera.Back : SenderCamera.Front;
        if (requested == _media?.CurrentCamera || _switchingCamera)
            return;

        _switchingCamera = true;
        CameraPicker.IsEnabled = false;
        if (_signaling?.IsRunning == true)
            StatusLabel.Text = $"Switching to {requested.ToString().ToLowerInvariant()} camera...";
        try
        {
            await _media!.SelectCameraAsync(requested);
        }
        catch (Exception ex)
        {
            _loadingCameraSelection = true;
            CameraPicker.SelectedIndex = _media!.CurrentCamera == SenderCamera.Back ? 1 : 0;
            _loadingCameraSelection = false;
            StatusLabel.Text = $"Could not switch camera: {ex.Message}";
        }
        finally
        {
            CameraPicker.IsEnabled = true;
            _switchingCamera = false;
        }
    }

    void OnSenderSoundToggled(object? sender, ToggledEventArgs e)
    {
        if (_loadingSoundSelection || _media is null)
            return;

        try
        {
            _media.SetSenderSoundEnabled(e.Value);
        }
        catch (Exception ex)
        {
            _loadingSoundSelection = true;
            SenderSoundSwitch.IsToggled = _media.SenderSoundEnabled;
            _loadingSoundSelection = false;
            StatusLabel.Text = $"Could not change microphone state: {ex.Message}";
        }
    }

    void OnScreenDimSelectionChanged(object? sender, EventArgs e)
    {
        if (_loadingDimSelection || _media is null || ScreenDimPicker.SelectedIndex < 0)
            return;

        _media.SetSenderScreenDimSeconds(
            RtcMediaService.ScreenDimOptions[ScreenDimPicker.SelectedIndex]);
    }

    async void OnCopyPairingCodeClicked(object? sender, EventArgs e) =>
        await CopyPairingCodeAsync();

    async Task CopyPairingCodeAsync()
    {
        var code = PairingText.Text;
        if (string.IsNullOrWhiteSpace(code))
        {
            PairingActionStatus.Text = "Pairing code is not available yet.";
            return;
        }

        try
        {
            await Clipboard.Default.SetTextAsync(code);
            PairingActionStatus.Text = "Pairing code copied to clipboard.";
        }
        catch (Exception ex)
        {
            PairingActionStatus.Text = $"Could not copy pairing code: {ex.Message}";
        }
    }

    async void OnSharePairingCodeClicked(object? sender, EventArgs e)
    {
        var code = PairingText.Text;
        if (string.IsNullOrWhiteSpace(code))
        {
            PairingActionStatus.Text = "Pairing code is not available yet.";
            return;
        }

        try
        {
            await Share.Default.RequestAsync(new ShareTextRequest
            {
                Text = code,
                Title = "Share BabyPhone pairing code"
            });
        }
        catch (Exception ex)
        {
            PairingActionStatus.Text = $"Could not share pairing code: {ex.Message}";
        }
    }

    async void OnStartClicked(object? sender, EventArgs e)
    {
        try
        {
            var camera = await Permissions.RequestAsync<Permissions.Camera>();
            var microphone = await Permissions.RequestAsync<Permissions.Microphone>();
            if (camera != PermissionStatus.Granted || microphone != PermissionStatus.Granted)
            {
                StatusLabel.Text = "Camera and microphone permissions are required.";
                return;
            }

            Preview.Stream = await _media!.StartLocalCameraAndMicrophoneAsync(_media.CurrentCamera);
            await _signaling!.StartAsync(_payload!, Preview.Stream);
            StartButton.IsEnabled = false;
            StopButton.IsEnabled = true;
            StatusLabel.Text = $"{_media.CurrentCamera} camera and microphone are active. Listening on {_payload!.Host}:{_payload.SignalingPort}.";
        }
        catch (Exception ex)
        {
            Preview.Stream = null;
            _media?.StopLocalMedia();
            StartButton.IsEnabled = true;
            StopButton.IsEnabled = false;
            StatusLabel.Text = $"Could not start media: {ex.Message}";
        }
    }

    async void OnStopClicked(object? sender, EventArgs e)
    {
        await StopStreamingAsync();
        StartButton.IsEnabled = true;
        StopButton.IsEnabled = false;
        StatusLabel.Text = "Stopped.";
    }

    async Task StopStreamingAsync()
    {
        if (_signaling is not null)
            await _signaling.StopAsync();
        Preview.Stream = null;
        _media?.StopLocalMedia();
        StartButton.IsEnabled = true;
        StopButton.IsEnabled = false;
    }
}
