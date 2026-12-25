using Microsoft.Extensions.DependencyInjection;
using WebRTCme;

namespace BabyPhone;

public partial class ReceiverPage : ContentPage
{
    PairingService? _pairing;
    LocalSignalingService? _signaling;
    PairingProfile? _profile;
    bool _switchingCamera;
    bool _loadingSoundSelection;
    bool _connected;
    CancellationTokenSource? _batteryUpdates;

    public ReceiverPage()
    {
        InitializeComponent();
    }

    protected override void OnAppearing()
    {
        base.OnAppearing();
        var services = Handler?.MauiContext?.Services
            ?? IPlatformApplication.Current?.Services
            ?? throw new InvalidOperationException("MAUI services are not available.");
        _pairing ??= services.GetRequiredService<PairingService>();
        _signaling ??= services.GetRequiredService<LocalSignalingService>();
        _signaling.RemoteStreamAvailable -= OnRemoteStreamAvailable;
        _signaling.RemoteStreamAvailable += OnRemoteStreamAvailable;
        _loadingSoundSelection = true;
        ReceiverSoundSwitch.IsToggled = _signaling.ReceiverSoundEnabled;
        _loadingSoundSelection = false;
        LoadStoredProfile();
        if (_connected)
        {
            ConfigureReceiverAudio();
            StartBatteryUpdates();
        }
    }

    protected override void OnDisappearing()
    {
        StopBatteryUpdates();
        ResetReceiverAudio();
        if (_signaling is not null)
            _signaling.RemoteStreamAvailable -= OnRemoteStreamAvailable;
        base.OnDisappearing();
    }

    void OnRemoteStreamAvailable(IMediaStream stream)
    {
        MainThread.BeginInvokeOnMainThread(() =>
        {
            ConfigureReceiverAudio();
            // The renderer only reads tracks when Stream is assigned. A video track can
            // arrive after ConnectAsync has returned the initially empty stream.
            RemotePreview.Stream = null;
            RemotePreview.Stream = stream;
            StatusLabel.Text = "Receiving encrypted audio/video.";
            FrontCameraButton.IsEnabled = true;
            BackCameraButton.IsEnabled = true;
        });
    }

    void ConfigureReceiverAudio()
    {
#if ANDROID
        try
        {
            AndroidAudioOutput.UseSpeaker();
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"Could not select receiver speaker: {ex}");
        }
#endif
    }

    void ResetReceiverAudio()
    {
#if ANDROID
        AndroidAudioOutput.Reset();
#endif
    }

    void OnReceiverSoundToggled(object? sender, ToggledEventArgs e)
    {
        if (_loadingSoundSelection || _signaling is null)
            return;

        try
        {
            _signaling.SetReceiverSoundEnabled(e.Value);
        }
        catch (Exception ex)
        {
            _loadingSoundSelection = true;
            ReceiverSoundSwitch.IsToggled = _signaling.ReceiverSoundEnabled;
            _loadingSoundSelection = false;
            StatusLabel.Text = $"Could not change playback state: {ex.Message}";
        }
    }

    void LoadStoredProfile()
    {
        _profile = _pairing!.GetStoredProfile();
        if (_profile is null)
            return;

        ProfileLabel.Text = $"Paired with {_profile.SenderName} ({_profile.Host}:{_profile.SignalingPort})";
        ConnectButton.IsEnabled = true;
        StatusLabel.Text = "Sender pairing is stored.";
    }

    async void OnScanClicked(object? sender, EventArgs e)
    {
        await Navigation.PushAsync(new PairingScanPage(OnPairingScanned));
    }

    void OnPairFromCodeClicked(object? sender, EventArgs e)
    {
        try
        {
            var profile = _pairing!.DecodeAndStore(PairingInput.Text?.Trim() ?? string.Empty);
            PairingInput.Text = string.Empty;
            OnPairingScanned(profile);
        }
        catch (Exception ex)
        {
            StatusLabel.Text = $"Pairing failed: {ex.Message}";
        }
    }

    void OnPairingScanned(PairingProfile profile)
    {
        StopBatteryUpdates();
        _connected = false;
        ShowBatteryUnavailable("Connect to view battery level.");
        _profile = profile;
        FrontCameraButton.IsEnabled = false;
        BackCameraButton.IsEnabled = false;
        ProfileLabel.Text = $"Paired with {profile.SenderName} ({profile.Host}:{profile.SignalingPort})";
        ConnectButton.IsEnabled = true;
        StatusLabel.Text = "Pairing stored."
            + " Press Connect when the sender is running.";
    }

    async void OnConnectClicked(object? sender, EventArgs e)
    {
        if (_profile is null)
            return;

        try
        {
            StopBatteryUpdates();
            _connected = false;
            ShowBatteryUnavailable("Connecting to sender...");
            FrontCameraButton.IsEnabled = false;
            BackCameraButton.IsEnabled = false;
            StatusLabel.Text = "Connecting...";
            var stream = await _signaling!.ConnectAsync(_profile);
            if (stream.GetVideoTracks().Length > 0)
                OnRemoteStreamAvailable(stream);
            else
                StatusLabel.Text = "Signaling complete. Waiting for audio/video...";
            _connected = true;
            StartBatteryUpdates();
        }
        catch (Exception ex)
        {
            ShowBatteryUnavailable("Battery unavailable - not connected.");
            FrontCameraButton.IsEnabled = false;
            BackCameraButton.IsEnabled = false;
            StatusLabel.Text = ex is HttpRequestException { InnerException: System.Net.Sockets.SocketException }
                ? $"Connection refused by {_profile.Host}:{_profile.SignalingPort}. Start the sender on the phone and check its displayed address."
                : $"Connection failed: {ex.Message}";
        }
    }

    void StartBatteryUpdates()
    {
        StopBatteryUpdates();
        if (_profile is null)
            return;

        var updates = new CancellationTokenSource();
        _batteryUpdates = updates;
        _ = PollBatteryAsync(_profile, updates);
    }

    void StopBatteryUpdates()
    {
        _batteryUpdates?.Cancel();
        _batteryUpdates = null;
    }

    async Task PollBatteryAsync(PairingProfile profile, CancellationTokenSource updates)
    {
        using (updates)
        using (var timer = new PeriodicTimer(TimeSpan.FromSeconds(30)))
        {
            try
            {
                do
                {
                    try
                    {
                        var status = await _signaling!.GetSenderBatteryAsync(profile, updates.Token);
                        if (!updates.IsCancellationRequested)
                            await MainThread.InvokeOnMainThreadAsync(() => ShowBattery(status));
                    }
                    catch (OperationCanceledException) when (updates.IsCancellationRequested)
                    {
                        break;
                    }
                    catch (Exception)
                    {
                        if (!updates.IsCancellationRequested)
                            await MainThread.InvokeOnMainThreadAsync(() =>
                                ShowBatteryUnavailable("Sender battery unavailable."));
                    }
                } while (await timer.WaitForNextTickAsync(updates.Token));
            }
            catch (OperationCanceledException) when (updates.IsCancellationRequested)
            {
            }
        }
    }

    void ShowBattery(SenderBatteryStatus status)
    {
        if (status.Percent is not int percent || percent is < 0 or > 100)
        {
            ShowBatteryUnavailable("Sender battery level unavailable.");
            return;
        }

        SenderBatteryLabel.Text = status.IsCharging
            ? $"{percent}% - charging"
            : $"{percent}%";
        SenderBatteryBar.Progress = percent / 100d;
        SenderBatteryBar.IsVisible = true;
    }

    void ShowBatteryUnavailable(string message)
    {
        SenderBatteryLabel.Text = message;
        SenderBatteryBar.IsVisible = false;
    }

    async void OnFrontCameraClicked(object? sender, EventArgs e) =>
        await SelectSenderCameraAsync(SenderCamera.Front);

    async void OnBackCameraClicked(object? sender, EventArgs e) =>
        await SelectSenderCameraAsync(SenderCamera.Back);

    async Task SelectSenderCameraAsync(SenderCamera camera)
    {
        if (_profile is null || _switchingCamera)
            return;

        _switchingCamera = true;
        FrontCameraButton.IsEnabled = false;
        BackCameraButton.IsEnabled = false;
        StatusLabel.Text = $"Switching sender to {camera.ToString().ToLowerInvariant()} camera...";
        try
        {
            await _signaling!.SelectRemoteCameraAsync(_profile, camera);
            StatusLabel.Text = $"Receiving encrypted audio/video. Sender uses {camera.ToString().ToLowerInvariant()} camera.";
        }
        catch (Exception ex)
        {
            StatusLabel.Text = $"Could not switch sender camera: {ex.Message}";
        }
        finally
        {
            FrontCameraButton.IsEnabled = true;
            BackCameraButton.IsEnabled = true;
            _switchingCamera = false;
        }
    }
}
