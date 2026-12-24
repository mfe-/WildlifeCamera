using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text.Json;

namespace BabyPhone;

public sealed class PairingService
{
    const string StoredProfileKey = "paired_sender_profile";

    public PairingQrPayload CreateSenderPayload(string senderName, int signalingPort)
    {
        return new PairingQrPayload(
            Version: 1,
            SenderId: Guid.NewGuid().ToString("N"),
            SenderName: senderName,
            Host: GetLocalIpv4Address(),
            SignalingPort: signalingPort,
            PairingSecret: Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)),
            CertificateFingerprint: null,
            ExpiresAt: DateTimeOffset.UtcNow.AddMinutes(10));
    }

    public string Encode(PairingQrPayload payload) =>
        $"{PairingQrPayload.Scheme}:{Convert.ToBase64String(JsonSerializer.SerializeToUtf8Bytes(payload))}";

    public PairingProfile DecodeAndStore(string value)
    {
        if (!value.StartsWith($"{PairingQrPayload.Scheme}:", StringComparison.OrdinalIgnoreCase))
            throw new FormatException("This is not a BabyPhone pairing QR code.");

        var encoded = value[(PairingQrPayload.Scheme.Length + 1)..];
        var payload = JsonSerializer.Deserialize<PairingQrPayload>(
            Convert.FromBase64String(encoded))
            ?? throw new FormatException("The pairing QR code is empty.");

        if (payload.Version != 1 || payload.ExpiresAt <= DateTimeOffset.UtcNow)
            throw new FormatException("The pairing QR code has expired or is unsupported.");

        var profile = new PairingProfile(
            payload.SenderId, payload.SenderName, payload.Host, payload.SignalingPort,
            payload.PairingSecret, payload.CertificateFingerprint, DateTimeOffset.UtcNow);

        Preferences.Default.Set(StoredProfileKey, JsonSerializer.Serialize(profile));
        return profile;
    }

    public PairingProfile? GetStoredProfile()
    {
        var json = Preferences.Default.Get(StoredProfileKey, string.Empty);
        return string.IsNullOrWhiteSpace(json)
            ? null
            : JsonSerializer.Deserialize<PairingProfile>(json);
    }

    static string GetLocalIpv4Address()
    {
        var adapters = NetworkInterface.GetAllNetworkInterfaces()
            .Where(x => x.OperationalStatus == OperationalStatus.Up)
            .OrderByDescending(x => x.NetworkInterfaceType == NetworkInterfaceType.Wireless80211)
            .ThenByDescending(x => x.NetworkInterfaceType == NetworkInterfaceType.Ethernet);

        foreach (var adapter in adapters)
        {
            foreach (var address in adapter.GetIPProperties().UnicastAddresses)
            {
                if (address.Address.AddressFamily == AddressFamily.InterNetwork &&
                    !IPAddress.IsLoopback(address.Address))
                    return address.Address.ToString();
            }
        }

        return "127.0.0.1";
    }
}
