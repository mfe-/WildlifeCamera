using Android.Content;
using Android.Media;

namespace BabyPhone;

internal static class AndroidAudioOutput
{
    static AudioManager? GetAudioManager() =>
        Platform.CurrentActivity?.GetSystemService(Context.AudioService) as AudioManager;

    public static void UseSpeaker()
    {
        var audio = GetAudioManager();
        if (audio is null)
            return;

        // WebRTC's communication audio defaults to the phone's earpiece. A baby
        // monitor needs audible hands-free playback on the receiver instead.
        if (OperatingSystem.IsAndroidVersionAtLeast(31))
        {
            var speaker = audio.AvailableCommunicationDevices
                .FirstOrDefault(device => device.Type == AudioDeviceType.BuiltinSpeaker);
            if (speaker is not null && !audio.SetCommunicationDevice(speaker))
                System.Diagnostics.Debug.WriteLine("Android rejected the receiver speaker route.");
        }
        else
        {
#pragma warning disable CA1422 // Android 11 and older use the legacy speakerphone route.
            audio.SpeakerphoneOn = true;
#pragma warning restore CA1422
        }
    }

    public static void Reset()
    {
        var audio = GetAudioManager();
        if (audio is null)
            return;

        if (OperatingSystem.IsAndroidVersionAtLeast(31))
            audio.ClearCommunicationDevice();
        else
        {
#pragma warning disable CA1422
            audio.SpeakerphoneOn = false;
#pragma warning restore CA1422
        }
    }
}
