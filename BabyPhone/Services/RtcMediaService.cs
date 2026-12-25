using WebRTCme;

namespace BabyPhone;

public enum SenderCamera { Front, Back }

public sealed class RtcMediaService
{
    const string CameraPreferenceKey = "sender_camera";
    const string SenderSoundPreferenceKey = "sender_sound_enabled";
    const string SenderScreenDimPreferenceKey = "sender_screen_dim_seconds";
    public static readonly int[] ScreenDimOptions = [30, 60, 120, 300, 0];
    readonly IWebRtc _webRtc = CrossWebRtc.Current;
    readonly SemaphoreSlim _cameraGate = new(1, 1);
    IMediaStream? _localStream;

    public SenderCamera CurrentCamera { get; private set; } =
        Preferences.Default.Get(CameraPreferenceKey, "front") == "back"
            ? SenderCamera.Back : SenderCamera.Front;
    public IMediaStream? LocalStream => _localStream;
    public bool SenderSoundEnabled { get; private set; } =
        Preferences.Default.Get(SenderSoundPreferenceKey, true);
    public int SenderScreenDimSeconds { get; private set; } = LoadScreenDimSeconds();
    public event Action<SenderCamera>? CameraChanged;

    public async Task<IMediaStream> StartLocalCameraAndMicrophoneAsync(SenderCamera camera)
    {
        var window = _webRtc.Window();
        _localStream = await window.Navigator().MediaDevices.GetUserMedia(
            new MediaStreamConstraints
            {
                Audio = new MediaStreamContraintsUnion { Value = true },
                Video = new MediaStreamContraintsUnion
                {
                    Object = new MediaTrackConstraints
                    {
                        FacingMode = new ConstrainDOMString
                        {
                            Ideal = new ConstrainDOMStringUnion
                            {
                                Value = camera == SenderCamera.Front ? "user" : "environment"
                            }
                        },
                        Width = new ConstrainULong { Object = new ConstrainULongRange { Ideal = 1280 } },
                        Height = new ConstrainULong { Object = new ConstrainULongRange { Ideal = 720 } },
                        FrameRate = new ConstrainDouble { Object = new ConstrainDoubleRange { Ideal = 15 } }
                    }
                }
            });

        foreach (var track in _localStream.GetAudioTracks())
            track.Enabled = SenderSoundEnabled;

#if ANDROID
        // Keep the sender visible and its camera available during an unattended
        // baby-monitor session. This does not override a manual power-button lock.
        DeviceDisplay.Current.KeepScreenOn = true;
        MainActivity.SetSenderStreaming(true, SenderScreenDimSeconds);
#endif

        CurrentCamera = camera;
        Preferences.Default.Set(CameraPreferenceKey, camera == SenderCamera.Back ? "back" : "front");
        return _localStream;
    }

    public void SetSenderSoundEnabled(bool enabled)
    {
        if (_localStream is not null)
        {
            foreach (var track in _localStream.GetAudioTracks())
                track.Enabled = enabled;
        }

        SenderSoundEnabled = enabled;
        Preferences.Default.Set(SenderSoundPreferenceKey, enabled);
    }

    public void SetSenderScreenDimSeconds(int seconds)
    {
        if (!ScreenDimOptions.Contains(seconds))
            throw new ArgumentOutOfRangeException(nameof(seconds));

        SenderScreenDimSeconds = seconds;
        Preferences.Default.Set(SenderScreenDimPreferenceKey, seconds);
#if ANDROID
        MainActivity.SetSenderDimDelay(seconds);
#endif
    }

    static int LoadScreenDimSeconds()
    {
        var seconds = Preferences.Default.Get(SenderScreenDimPreferenceKey, 60);
        return ScreenDimOptions.Contains(seconds) ? seconds : 60;
    }

    public async Task SelectCameraAsync(SenderCamera camera)
    {
        await _cameraGate.WaitAsync();
        try
        {
            if (camera == CurrentCamera)
                return;

            if (_localStream is not null)
            {
                var videoTrack = _localStream.GetVideoTracks().FirstOrDefault()
                    ?? throw new InvalidOperationException("The sender has no active video track.");
#if ANDROID
                await AndroidSupport.SwitchCameraAsync(videoTrack, camera == SenderCamera.Front);
#else
                throw new PlatformNotSupportedException("Live camera switching is available on Android.");
#endif
            }

            CurrentCamera = camera;
            Preferences.Default.Set(CameraPreferenceKey, camera == SenderCamera.Back ? "back" : "front");
            CameraChanged?.Invoke(camera);
        }
        finally
        {
            _cameraGate.Release();
        }
    }

    public void StopLocalMedia()
    {
#if ANDROID
        MainActivity.SetSenderStreaming(false);
        DeviceDisplay.Current.KeepScreenOn = false;
#endif
        var stream = _localStream;
        _localStream = null;
        if (stream is null)
            return;

        foreach (var track in stream.GetTracks())
        {
            track.Stop();
            track.Dispose();
        }

        stream.Dispose();
    }
}
