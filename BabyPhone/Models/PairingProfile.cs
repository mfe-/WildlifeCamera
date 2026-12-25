namespace BabyPhone;

public sealed record PairingProfile(
    string SenderId,
    string SenderName,
    string Host,
    int SignalingPort,
    string PairingSecret,
    string? CertificateFingerprint,
    DateTimeOffset PairedAt);

public sealed record TrustedReceiver(
    string ReceiverId,
    string ReceiverName,
    DateTimeOffset LastConnectedAt);

public sealed record PairingQrPayload(
    int Version,
    string SenderId,
    string SenderName,
    string Host,
    int SignalingPort,
    string PairingSecret,
    string? CertificateFingerprint,
    DateTimeOffset ExpiresAt)
{
    public const string Scheme = "babyphone";
}
