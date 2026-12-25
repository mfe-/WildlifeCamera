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
    bool _allowNavigation;
    bool _backConfirmationInProgress;
    bool _loadingTrustedSenderSelection;
    readonly List<PairingProfile> _trustedSenders = [];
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
        _signaling.ReceiverConnectionStateChanged -= OnReceiverConnectionStateChanged;
        _signaling.ReceiverConnectionStateChanged += OnReceiverConnectionStateChanged;
        _loadingSoundSelection = true;
        ReceiverSoundSwitch.IsToggled = _signaling.ReceiverSoundEnabled;
        _loadingSoundSelection = false;
        LoadTrustedSenders();
        if (_profile is not null && !_connected)
            _ = ConnectToSenderAsync();
        if (_connected)
        {
            ConfigureReceiverAudio();
            StartBatteryUpdates();
        }
        Shell.Current.Navigating -= OnShellNavigating;
        Shell.Current.Navigating += OnShellNavigating;
    }

    protected override void OnDisappearing()
    {
        StopBatteryUpdates();
        ResetReceiverAudio();
        Shell.Current.Navigating -= OnShellNavigating;
        if (_signaling is not null)
        {
            _signaling.RemoteStreamAvailable -= OnRemoteStreamAvailable;
            _signaling.ReceiverConnectionStateChanged -= OnReceiverConnectionStateChanged;
        }
        base.OnDisappearing();
    }

    protected override bool OnBackButtonPressed()
    {
        if (_allowNavigation || !IsReceiverConnectionActive())
            return base.OnBackButtonPressed();

        _ = ConfirmLeaveAndNavigateBackAsync();
        return true;
    }

    async void OnShellNavigating(object? sender, ShellNavigatingEventArgs e)
    {
        if (_allowNavigation || !IsReceiverConnectionActive() ||
            e.Source is not (ShellNavigationSource.Pop or ShellNavigationSource.PopToRoot))
            return;

        e.Cancel();
        await ConfirmLeaveAndNavigateBackAsync();
    }

    bool IsReceiverConnectionActive() =>
        _connected || _signaling?.ReceiverConnectionState is
            RTCPeerConnectionState.Connecting or
            RTCPeerConnectionState.Connected;

    async Task ConfirmLeaveAndNavigateBackAsync()
    {
        if (_backConfirmationInProgress)
            return;

        _backConfirmationInProgress = true;
        try
        {
            var leave = await DisplayAlertAsync(
                "Übertragung verlassen?",
                "Möchten Sie die Übertragung verlassen? Die Verbindung und die Audio-/Video-Ressourcen werden beendet.",
                "Ja",
                "Nein");
            if (!leave)
                return;

            await StopReceivingAsync();
            _allowNavigation = true;
            await Navigation.PopAsync();
        }
        finally
        {
            _backConfirmationInProgress = false;
        }
    }

    void OnReceiverConnectionStateChanged(RTCPeerConnectionState state)
    {
        MainThread.BeginInvokeOnMainThread(() =>
        {
            switch (state)
            {
                case RTCPeerConnectionState.Connected:
                    _connected = true;
                    ConnectionStatusLabel.Text = "Connected";
                    ReconnectButton.IsVisible = false;
                    ReconnectButton.IsEnabled = false;
                    StartBatteryUpdates();
                    break;
                case RTCPeerConnectionState.Connecting:
                    _connected = false;
                    ConnectionStatusLabel.Text = "Connecting...";
                    ReconnectButton.IsVisible = false;
                    ReconnectButton.IsEnabled = false;
                    break;
                case RTCPeerConnectionState.Disconnected:
                case RTCPeerConnectionState.Failed:
                case RTCPeerConnectionState.Closed:
                    _connected = false;
                    ConnectionStatusLabel.Text = "Disconnected";
                    ReconnectButton.IsVisible = _profile is not null;
                    ReconnectButton.IsEnabled = _profile is not null;
                    FrontCameraButton.IsEnabled = false;
                    BackCameraButton.IsEnabled = false;
                    StopBatteryUpdates();
                    break;
            }
        });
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

    void LoadTrustedSenders()
    {
        _trustedSenders.Clear();
        _trustedSenders.AddRange(_pairing!.GetTrustedSenders());
        _loadingTrustedSenderSelection = true;
        TrustedSenderPicker.Items.Clear();
        foreach (var profile in _trustedSenders)
            TrustedSenderPicker.Items.Add($"{profile.SenderName} ({profile.Host}:{profile.SignalingPort})");

        var selected = _profile is null
            ? 0
            : _trustedSenders.FindIndex(x => x.SenderId == _profile.SenderId);
        if (selected >= 0 && selected < _trustedSenders.Count)
        {
            TrustedSenderPicker.SelectedIndex = selected;
            _profile = _trustedSenders[selected];
        }
        else
        {
            TrustedSenderPicker.SelectedIndex = -1;
            _profile = null;
        }
        _loadingTrustedSenderSelection = false;

        RemoveTrustedSenderButton.IsEnabled = _trustedSenders.Count > 0 && TrustedSenderPicker.SelectedIndex >= 0;
        if (_profile is null)
            return;

        ProfileLabel.Text = $"Paired with {_profile.SenderName} ({_profile.Host}:{_profile.SignalingPort})";
        ConnectionStatusLabel.Text = "Disconnected";
        ReconnectButton.IsVisible = true;
        ReconnectButton.IsEnabled = true;
        StatusLabel.Text = "Trusted sender selected. Connecting...";
    }

    void OnTrustedSenderSelected(object? sender, EventArgs e)
    {
        if (_loadingTrustedSenderSelection || TrustedSenderPicker.SelectedIndex < 0 ||
            TrustedSenderPicker.SelectedIndex >= _trustedSenders.Count)
            return;

        _profile = _trustedSenders[TrustedSenderPicker.SelectedIndex];
        RemoveTrustedSenderButton.IsEnabled = true;
        ProfileLabel.Text = $"Paired with {_profile.SenderName} ({_profile.Host}:{_profile.SignalingPort})";
        _ = ConnectToSenderAsync();
    }

    void OnRemoveTrustedSenderClicked(object? sender, EventArgs e)
    {
        if (TrustedSenderPicker.SelectedIndex < 0 ||
            TrustedSenderPicker.SelectedIndex >= _trustedSenders.Count)
            return;

        var removed = _trustedSenders[TrustedSenderPicker.SelectedIndex];
        _pairing!.RemoveTrustedSender(removed.SenderId);
        if (_profile?.SenderId == removed.SenderId)
            _profile = null;
        LoadTrustedSenders();
        StatusLabel.Text = "Trusted sender removed.";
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
        LoadTrustedSenders();
        FrontCameraButton.IsEnabled = false;
        BackCameraButton.IsEnabled = false;
        ProfileLabel.Text = $"Paired with {profile.SenderName} ({profile.Host}:{profile.SignalingPort})";
        ConnectionStatusLabel.Text = "Disconnected";
        ReconnectButton.IsVisible = false;
        ReconnectButton.IsEnabled = false;
        StatusLabel.Text = "Pairing stored. Connecting to sender...";
        _ = ConnectToSenderAsync();
    }

    async void OnReconnectClicked(object? sender, EventArgs e) =>
        await ConnectToSenderAsync();

    async Task ConnectToSenderAsync()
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
            ReconnectButton.IsVisible = false;
            ReconnectButton.IsEnabled = false;
            ConnectionStatusLabel.Text = "Connecting...";
            StatusLabel.Text = "Connecting...";
            var stream = await _signaling!.ConnectAsync(_profile);
            if (stream.GetVideoTracks().Length > 0)
                OnRemoteStreamAvailable(stream);
            else
                StatusLabel.Text = "Signaling complete. Waiting for audio/video...";
            if (_signaling.ReceiverConnectionState == RTCPeerConnectionState.Connected)
                OnReceiverConnectionStateChanged(RTCPeerConnectionState.Connected);
        }
        catch (Exception ex)
        {
            _connected = false;
            ShowBatteryUnavailable("Battery unavailable - not connected.");
            FrontCameraButton.IsEnabled = false;
            BackCameraButton.IsEnabled = false;
            ConnectionStatusLabel.Text = "Disconnected";
            ReconnectButton.IsVisible = true;
            ReconnectButton.IsEnabled = true;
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

    async Task StopReceivingAsync()
    {
        StopBatteryUpdates();
        if (_signaling is not null)
            await _signaling.StopAsync();
        RemotePreview.Stream = null;
        ResetReceiverAudio();
        _connected = false;
        FrontCameraButton.IsEnabled = false;
        BackCameraButton.IsEnabled = false;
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
