using Android.App;
using Android.Content.PM;
using Android.OS;
using Android.Views;

namespace BabyPhone;

[Activity(Theme = "@style/Maui.SplashTheme", MainLauncher = true, LaunchMode = LaunchMode.SingleTop, ConfigurationChanges = ConfigChanges.ScreenSize | ConfigChanges.Orientation | ConfigChanges.UiMode | ConfigChanges.ScreenLayout | ConfigChanges.SmallestScreenSize | ConfigChanges.Density)]
public class MainActivity : MauiAppCompatActivity
{
    const float DimBrightness = 0.01f;
    CancellationTokenSource? _dimTimer;
    bool _senderStreaming;
    bool _resumed;
    bool _dimmed;
    int _dimAfterSeconds = 60;
    float _normalBrightness;

    public static void SetSenderStreaming(bool streaming, int dimAfterSeconds = 60)
    {
        if (Platform.CurrentActivity is not MainActivity activity)
            return;

        activity._senderStreaming = streaming;
        activity._dimAfterSeconds = dimAfterSeconds;
        activity.RestoreBrightness();
        activity.RestartDimTimer();
    }

    public static void SetSenderDimDelay(int seconds)
    {
        if (Platform.CurrentActivity is not MainActivity activity)
            return;

        activity._dimAfterSeconds = seconds;
        activity.RestoreBrightness();
        activity.RestartDimTimer();
    }

    protected override void OnResume()
    {
        base.OnResume();
        _resumed = true;
        RestartDimTimer();
    }

    protected override void OnPause()
    {
        _resumed = false;
        CancelDimTimer();
        RestoreBrightness();
        base.OnPause();
    }

    protected override void OnDestroy()
    {
        CancelDimTimer();
        RestoreBrightness();
        base.OnDestroy();
    }

    public override bool DispatchTouchEvent(MotionEvent? ev)
    {
        if (ev?.ActionMasked == MotionEventActions.Down && _senderStreaming)
        {
            var wasDimmed = _dimmed;
            RestoreBrightness();
            RestartDimTimer();
            if (wasDimmed)
                return true; // Wake without also activating the control beneath the finger.
        }

        return base.DispatchTouchEvent(ev);
    }

    void RestartDimTimer()
    {
        CancelDimTimer();
        if (!_senderStreaming || !_resumed || _dimAfterSeconds <= 0)
            return;

        var cancellation = new CancellationTokenSource();
        _dimTimer = cancellation;
        _ = DimAfterDelayAsync(TimeSpan.FromSeconds(_dimAfterSeconds), cancellation.Token);
    }

    void CancelDimTimer()
    {
        _dimTimer?.Cancel();
        _dimTimer?.Dispose();
        _dimTimer = null;
    }

    async Task DimAfterDelayAsync(TimeSpan delay, CancellationToken cancellationToken)
    {
        try
        {
            await Task.Delay(delay, cancellationToken);
            await MainThread.InvokeOnMainThreadAsync(() =>
            {
                if (!cancellationToken.IsCancellationRequested && _senderStreaming &&
                    _resumed)
                    DimScreen();
            });
        }
        catch (System.OperationCanceledException)
        {
        }
    }

    void DimScreen()
    {
        var window = Window;
        if (_dimmed || window is null)
            return;

        var attributes = window.Attributes;
        _normalBrightness = attributes.ScreenBrightness;
        attributes.ScreenBrightness = DimBrightness;
        window.Attributes = attributes;
        _dimmed = true;
    }

    void RestoreBrightness()
    {
        if (!_dimmed)
            return;

        var window = Window;
        if (window is not null)
        {
            var attributes = window.Attributes;
            attributes.ScreenBrightness = _normalBrightness;
            window.Attributes = attributes;
        }

        _dimmed = false;
    }
}
