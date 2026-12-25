using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text.Json;

namespace BabyPhone;

public sealed class PairingService
{
    const string StoredProfileKey = "paired_sender_profile";
    const string TrustedSendersKey = "trusted_senders";
    const string TrustedReceiversKey = "trusted_receivers";
    const string LocalDeviceIdKey = "local_device_id";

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

    public PairingQrPayload RefreshSenderPayload(PairingQrPayload payload) =>
        payload with { ExpiresAt = DateTimeOffset.UtcNow.AddMinutes(10) };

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

        SaveTrustedSender(profile);
        return profile;
    }

    public PairingProfile? GetStoredProfile()
    {
        return GetTrustedSenders().FirstOrDefault();
    }

    public IReadOnlyList<PairingProfile> GetTrustedSenders()
    {
        var json = Preferences.Default.Get(TrustedSendersKey, string.Empty);
        if (!string.IsNullOrWhiteSpace(json))
            return JsonSerializer.Deserialize<List<PairingProfile>>(json) ?? [];

        // Migrate the original single-profile storage used by the MVP.
        var legacy = Preferences.Default.Get(StoredProfileKey, string.Empty);
        if (string.IsNullOrWhiteSpace(legacy))
            return [];

        var profile = JsonSerializer.Deserialize<PairingProfile>(legacy);
        if (profile is null)
            return [];

        Preferences.Default.Set(TrustedSendersKey, JsonSerializer.Serialize(new[] { profile }));
        return [profile];
    }

    public void SaveTrustedSender(PairingProfile profile)
    {
        var profiles = GetTrustedSendersInternal();
        profiles.RemoveAll(x => x.SenderId == profile.SenderId);
        profiles.Insert(0, profile);
        Preferences.Default.Set(TrustedSendersKey, JsonSerializer.Serialize(profiles));
        Preferences.Default.Set(StoredProfileKey, JsonSerializer.Serialize(profile));
    }

    public void RemoveTrustedSender(string senderId)
    {
        var profiles = GetTrustedSendersInternal();
        profiles.RemoveAll(x => x.SenderId == senderId);
        Preferences.Default.Set(TrustedSendersKey, JsonSerializer.Serialize(profiles));
        if (GetStoredProfile()?.SenderId == senderId)
            Preferences.Default.Remove(StoredProfileKey);
    }

    public IReadOnlyList<TrustedReceiver> GetTrustedReceivers()
    {
        var json = Preferences.Default.Get(TrustedReceiversKey, string.Empty);
        return string.IsNullOrWhiteSpace(json)
            ? []
            : JsonSerializer.Deserialize<List<TrustedReceiver>>(json) ?? [];
    }

    public void SaveTrustedReceiver(TrustedReceiver receiver)
    {
        var receivers = GetTrustedReceivers().ToList();
        receivers.RemoveAll(x => x.ReceiverId == receiver.ReceiverId);
        receivers.Insert(0, receiver);
        Preferences.Default.Set(TrustedReceiversKey, JsonSerializer.Serialize(receivers));
    }

    public void RemoveTrustedReceiver(string receiverId)
    {
        var receivers = GetTrustedReceivers().Where(x => x.ReceiverId != receiverId).ToList();
        Preferences.Default.Set(TrustedReceiversKey, JsonSerializer.Serialize(receivers));
    }

    public string GetLocalDeviceId()
    {
        var id = Preferences.Default.Get(LocalDeviceIdKey, string.Empty);
        if (!string.IsNullOrWhiteSpace(id))
            return id;

        id = Guid.NewGuid().ToString("N");
        Preferences.Default.Set(LocalDeviceIdKey, id);
        return id;
    }

    public string GetLocalDeviceName() => DeviceInfo.Current.Name;

    List<PairingProfile> GetTrustedSendersInternal() => GetTrustedSenders().ToList();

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
