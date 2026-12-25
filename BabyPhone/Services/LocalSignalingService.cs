using System.Net;
using System.Net.Http.Json;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using WebRTCme;

namespace BabyPhone;

public sealed record SenderBatteryStatus(int? Percent, bool IsCharging);

/// <summary>
/// Small authenticated HTTP signaling channel for the local-network MVP.
/// The media itself stays peer-to-peer and is transported by WebRTC DTLS-SRTP.
/// </summary>
public sealed class LocalSignalingService
{
    public const int DefaultPort = 8765;
    const int MaxSenderReceivers = 2;
    const string SecretHeader = "X-BabyPhone-Secret";
    const string ReceiverSoundPreferenceKey = "receiver_sound_enabled";
    static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    readonly IWebRtc _webRtc = CrossWebRtc.Current;
    readonly RtcMediaService _media;
    readonly PairingService _pairing;
    readonly object _sync = new();
    TcpListener? _listener;
    CancellationTokenSource? _cts;
    Task? _acceptLoop;
    PairingQrPayload? _senderPayload;
    IMediaStream? _senderStream;
    readonly Dictionary<string, SenderPeerSession> _senderPeers = [];
    IRTCPeerConnection? _receiverPeer;
    IMediaStream? _receiverStream;

    public bool IsRunning { get; private set; }
    public string? LastError { get; private set; }
    public bool ReceiverSoundEnabled { get; private set; } =
        Preferences.Default.Get(ReceiverSoundPreferenceKey, true);
    public RTCPeerConnectionState ReceiverConnectionState =>
        _receiverPeer?.ConnectionState ?? RTCPeerConnectionState.Closed;
    public event Action<IMediaStream>? RemoteStreamAvailable;
    public event Action<RTCPeerConnectionState>? ReceiverConnectionStateChanged;
    public event Action? TrustedReceiverAdded;
    EventHandler? _receiverConnectionStateHandler;

    public LocalSignalingService(RtcMediaService media, PairingService pairing)
    {
        _media = media;
        _pairing = pairing;
    }

    public void SetReceiverSoundEnabled(bool enabled)
    {
        if (_receiverStream is not null)
        {
            foreach (var track in _receiverStream.GetAudioTracks())
                track.Enabled = enabled;
        }

        ReceiverSoundEnabled = enabled;
        Preferences.Default.Set(ReceiverSoundPreferenceKey, enabled);
    }

    public Task StartAsync(PairingQrPayload payload, IMediaStream localStream,
        CancellationToken cancellationToken = default)
    {
        StopAsync().GetAwaiter().GetResult();
        _senderPayload = payload;
        _senderStream = localStream;
        _cts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        try
        {
            _listener = new TcpListener(IPAddress.Any, payload.SignalingPort);
            _listener.Start(8);
        }
        catch (Exception ex)
        {
            LastError = ex.ToString();
            throw;
        }
        _acceptLoop = AcceptLoopAsync(_cts.Token);
        IsRunning = true;
        return Task.CompletedTask;
    }

    public async Task<IMediaStream> ConnectAsync(PairingProfile profile,
        CancellationToken cancellationToken = default)
    {
        DisposeReceiverPeer();

        // Check reachability before allocating native WebRTC objects. A stopped sender is
        // otherwise reported as a generic peer-connection failure on Windows.
        using var client = new HttpClient { BaseAddress = new Uri($"http://{profile.Host}:{profile.SignalingPort}/"), Timeout = TimeSpan.FromSeconds(10) };
        client.DefaultRequestHeaders.Add(SecretHeader, profile.PairingSecret);
        using var offerResponse = await client.GetAsync("offer", cancellationToken);
        if (offerResponse.StatusCode == HttpStatusCode.Unauthorized)
            throw new InvalidOperationException("Pairing is no longer valid. Scan the current sender QR code again.");
        offerResponse.EnsureSuccessStatusCode();
        var offer = await offerResponse.Content.ReadFromJsonAsync<SignalDescription>(JsonOptions, cancellationToken)
            ?? throw new InvalidOperationException("The sender returned no WebRTC offer.");
        if (!string.Equals(offer.Type, nameof(RTCSdpType.Offer), StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException($"The sender returned an invalid WebRTC offer ({offer.Type}). Update and restart the sender app.");

        var peer = _webRtc.Window().RTCPeerConnection(new RTCConfiguration());
        _receiverPeer = peer;
        _receiverConnectionStateHandler = (_, _) =>
            ReceiverConnectionStateChanged?.Invoke(peer.ConnectionState);
        peer.OnConnectionStateChanged += _receiverConnectionStateHandler;
        peer.AddTransceiver(MediaStreamTrackKind.Audio,
            new RTCRtpTransceiverInit { Direction = RTCRtpTransceiverDirection.RecvOnly });
        peer.AddTransceiver(MediaStreamTrackKind.Video,
            new RTCRtpTransceiverInit { Direction = RTCRtpTransceiverDirection.RecvOnly });

        var remoteStream = _webRtc.Window().MediaStream();
        _receiverStream = remoteStream;
        peer.OnTrack += (_, args) =>
        {
            if (args.Track.Kind == MediaStreamTrackKind.Audio)
                args.Track.Enabled = ReceiverSoundEnabled;
            remoteStream.AddTrack(args.Track);
            if (remoteStream.GetVideoTracks().Length > 0)
                RemoteStreamAvailable?.Invoke(remoteStream);
        };

        await peer.SetRemoteDescription(offer.ToWebRtc());
        foreach (var candidate in offer.Candidates ?? [])
            await peer.AddIceCandidate(candidate);
        using var ice = new IceCollector(peer);
        var answer = await peer.CreateAnswer();
        await peer.SetLocalDescription(answer);
        await ice.WaitAsync(cancellationToken);

        // JsonContent streams using chunked transfer encoding on some handlers; the
        // minimal sender HTTP parser expects a Content-Length body.
        using var answerContent = new StringContent(JsonSerializer.Serialize(
            new SignalDescription(nameof(RTCSdpType.Answer), answer.Sdp, ice.Candidates, offer.SessionId,
                _pairing.GetLocalDeviceId(), _pairing.GetLocalDeviceName()), JsonOptions),
            Encoding.UTF8, "application/json");
        using var answerResponse = await client.PostAsync("answer", answerContent, cancellationToken);
        if (!answerResponse.IsSuccessStatusCode)
        {
            var detail = await answerResponse.Content.ReadAsStringAsync(cancellationToken);
            throw new InvalidOperationException($"Sender rejected the WebRTC answer ({(int)answerResponse.StatusCode}): {detail}");
        }
        return remoteStream;
    }

    public async Task SelectRemoteCameraAsync(PairingProfile profile, SenderCamera camera,
        CancellationToken cancellationToken = default)
    {
        using var client = new HttpClient
        {
            BaseAddress = new Uri($"http://{profile.Host}:{profile.SignalingPort}/"),
            Timeout = TimeSpan.FromSeconds(10)
        };
        client.DefaultRequestHeaders.Add(SecretHeader, profile.PairingSecret);
        using var content = new StringContent(
            JsonSerializer.Serialize(new CameraCommand(camera.ToString()), JsonOptions),
            Encoding.UTF8, "application/json");
        using var response = await client.PostAsync("camera", content, cancellationToken);
        if (response.StatusCode == HttpStatusCode.Unauthorized)
            throw new InvalidOperationException("Pairing is no longer valid. Scan the current sender QR code again.");
        if (!response.IsSuccessStatusCode)
        {
            var detail = await response.Content.ReadAsStringAsync(cancellationToken);
            throw new InvalidOperationException($"Camera switch failed ({(int)response.StatusCode}): {detail}");
        }
    }

    public async Task<SenderBatteryStatus> GetSenderBatteryAsync(PairingProfile profile,
        CancellationToken cancellationToken = default)
    {
        using var client = new HttpClient
        {
            BaseAddress = new Uri($"http://{profile.Host}:{profile.SignalingPort}/"),
            Timeout = TimeSpan.FromSeconds(10)
        };
        client.DefaultRequestHeaders.Add(SecretHeader, profile.PairingSecret);
        using var response = await client.GetAsync("battery", cancellationToken);
        if (response.StatusCode == HttpStatusCode.Unauthorized)
            throw new InvalidOperationException("Pairing is no longer valid. Scan the current sender QR code again.");
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadFromJsonAsync<SenderBatteryStatus>(JsonOptions, cancellationToken)
            ?? throw new InvalidDataException("The sender returned no battery status.");
    }

    public async Task StopAsync()
    {
        IsRunning = false;
        _cts?.Cancel();
        _listener?.Stop();
        if (_acceptLoop is not null)
        {
            try { await _acceptLoop; } catch (OperationCanceledException) { }
        }

        lock (_sync)
        {
            DisposeSenderPeers();
            DisposeReceiverPeer();
        }

        _cts?.Dispose();
        _cts = null;
        _listener = null;
        _acceptLoop = null;
    }

    void DisposeSenderPeers()
    {
        foreach (var session in _senderPeers.Values)
        {
            session.Peer.OnConnectionStateChanged -= session.StateChangedHandler;
            session.Peer.Close();
            session.Peer.Dispose();
        }

        _senderPeers.Clear();
    }

    void DisposeReceiverPeer()
    {
        lock (_sync)
        {
            if (_receiverPeer is not null && _receiverConnectionStateHandler is not null)
                _receiverPeer.OnConnectionStateChanged -= _receiverConnectionStateHandler;
            _receiverConnectionStateHandler = null;
            _receiverPeer?.Close();
            _receiverPeer?.Dispose();
            _receiverPeer = null;
            _receiverStream = null;
        }
    }

    async Task AcceptLoopAsync(CancellationToken cancellationToken)
    {
        while (!cancellationToken.IsCancellationRequested)
        {
            TcpClient client;
            try { client = await _listener!.AcceptTcpClientAsync(cancellationToken); }
            catch (OperationCanceledException) { break; }
            catch (ObjectDisposedException) { break; }
            _ = HandleClientAsync(client, cancellationToken);
        }
    }

    async Task HandleClientAsync(TcpClient client, CancellationToken cancellationToken)
    {
        using (client)
        try
        {
            var request = await ReadRequestAsync(client.GetStream(), cancellationToken);
            if (_senderPayload is null ||
                !request.Headers.TryGetValue(SecretHeader, out var secret) ||
                !CryptographicEquals(secret, _senderPayload.PairingSecret))
            {
                await WriteResponseAsync(client.GetStream(), 401, "Unauthorized", "");
                return;
            }

            if (request.Method == "GET" && request.Path == "/offer")
            {
                var offer = await CreateSenderOfferAsync(cancellationToken);
                await WriteJsonAsync(client.GetStream(), 200, offer);
                return;
            }

            if (request.Method == "GET" && request.Path == "/battery")
            {
                await WriteJsonAsync(client.GetStream(), 200, ReadBatteryStatus());
                return;
            }

            if (request.Method == "POST" && request.Path == "/answer")
            {
                var answer = JsonSerializer.Deserialize<SignalDescription>(request.Body, JsonOptions)
                    ?? throw new InvalidOperationException("The answer is empty.");

                if (string.IsNullOrWhiteSpace(answer.SessionId))
                    throw new InvalidOperationException("The receiver session is missing.");

                SenderPeerSession session;
                lock (_sync)
                {
                    if (!_senderPeers.TryGetValue(answer.SessionId, out session!))
                        throw new InvalidOperationException("The receiver session is no longer available.");
                }

                if (!string.IsNullOrWhiteSpace(answer.ReceiverId))
                {
                    _pairing.SaveTrustedReceiver(new TrustedReceiver(
                        answer.ReceiverId,
                        string.IsNullOrWhiteSpace(answer.ReceiverName) ? "Receiver" : answer.ReceiverName,
                        DateTimeOffset.UtcNow));
                    TrustedReceiverAdded?.Invoke();
                }

                await session.Peer.SetRemoteDescription(answer.ToWebRtc());
                foreach (var candidate in answer.Candidates ?? [])
                    await session.Peer.AddIceCandidate(candidate);
                await WriteResponseAsync(client.GetStream(), 204, "No Content", "");
                return;
            }

            if (request.Method == "POST" && request.Path == "/camera")
            {
                var command = JsonSerializer.Deserialize<CameraCommand>(request.Body, JsonOptions);
                if (command is null ||
                    !Enum.TryParse<SenderCamera>(command.Camera, true, out var camera) ||
                    !Enum.IsDefined(camera))
                {
                    await WriteResponseAsync(client.GetStream(), 400, "Bad Request", "Choose Front or Back.");
                    return;
                }

                if (!IsRunning)
                    throw new InvalidOperationException("The sender is not running.");
                await _media.SelectCameraAsync(camera);
                await WriteResponseAsync(client.GetStream(), 204, "No Content", "");
                return;
            }

            await WriteResponseAsync(client.GetStream(), 404, "Not Found", "");
        }
        catch (Exception ex)
        {
            await WriteResponseAsync(client.GetStream(), 500, "Internal Server Error", ex.Message);
        }
    }

    async Task<SignalDescription> CreateSenderOfferAsync(CancellationToken cancellationToken)
    {
        string sessionId;
        SenderPeerSession session;
        lock (_sync)
        {
            if (_senderPeers.Count >= MaxSenderReceivers)
                throw new InvalidOperationException("The sender already serves the maximum of two receivers.");

            sessionId = Guid.NewGuid().ToString("N");
            var peer = _webRtc.Window().RTCPeerConnection(new RTCConfiguration());
            session = new SenderPeerSession(peer, (_, _) => OnSenderConnectionStateChanged(sessionId, peer));
            _senderPeers.Add(sessionId, session);
            peer.AddTrack(_senderStream!.GetAudioTracks().First(), _senderStream);
            peer.AddTrack(_senderStream.GetVideoTracks().First(), _senderStream);
        }

        try
        {
            using var ice = new IceCollector(session.Peer);
            var offer = await session.Peer.CreateOffer();
            await session.Peer.SetLocalDescription(offer);
            await ice.WaitAsync(cancellationToken);
            // WebRTCme's Android LocalDescription wrapper cannot read the native SDP type
            // and defaults it to Answer. The CreateOffer result has the correct type.
            return new SignalDescription(nameof(RTCSdpType.Offer), offer.Sdp, ice.Candidates, sessionId);
        }
        catch
        {
            RemoveSenderPeer(sessionId, session);
            throw;
        }
    }

    void OnSenderConnectionStateChanged(string sessionId, IRTCPeerConnection peer)
    {
        if (peer.ConnectionState is not (RTCPeerConnectionState.Failed or RTCPeerConnectionState.Closed))
            return;

        SenderPeerSession? session;
        lock (_sync)
            _senderPeers.TryGetValue(sessionId, out session);
        if (session is not null)
            RemoveSenderPeer(sessionId, session);
    }

    void RemoveSenderPeer(string sessionId, SenderPeerSession session)
    {
        lock (_sync)
        {
            if (!_senderPeers.Remove(sessionId))
                return;

            session.Peer.OnConnectionStateChanged -= session.StateChangedHandler;
            session.Peer.Close();
            session.Peer.Dispose();
        }
    }

    static bool CryptographicEquals(string left, string right) =>
        System.Security.Cryptography.CryptographicOperations.FixedTimeEquals(
            Encoding.UTF8.GetBytes(left), Encoding.UTF8.GetBytes(right));

    static SenderBatteryStatus ReadBatteryStatus()
    {
        try
        {
            var level = Battery.Default.ChargeLevel;
            var percent = double.IsFinite(level) && level >= 0 && level <= 1
                ? (int?)Math.Round(level * 100)
                : null;
            return new SenderBatteryStatus(percent, Battery.Default.State == BatteryState.Charging);
        }
        catch (NotSupportedException)
        {
            return new SenderBatteryStatus(null, false);
        }
    }

    static async Task<HttpRequest> ReadRequestAsync(NetworkStream stream, CancellationToken cancellationToken)
    {
        using var data = new MemoryStream();
        var buffer = new byte[4096];
        int headerEnd;
        do
        {
            var count = await stream.ReadAsync(buffer, cancellationToken);
            if (count == 0) throw new IOException("The client closed the signaling connection.");
            data.Write(buffer, 0, count);
            headerEnd = FindHeaderEnd(data.GetBuffer(), (int)data.Length);
        } while (headerEnd < 0 && data.Length < 64 * 1024);

        if (headerEnd < 0) throw new InvalidDataException("Invalid HTTP signaling request.");
        var bytes = data.ToArray();
        var headerText = Encoding.ASCII.GetString(bytes, 0, headerEnd);
        var lines = headerText.Split("\r\n", StringSplitOptions.RemoveEmptyEntries);
        var requestLine = lines[0].Split(' ', 3);
        var headers = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var line in lines.Skip(1))
        {
            var separator = line.IndexOf(':');
            if (separator > 0) headers[line[..separator].Trim()] = line[(separator + 1)..].Trim();
        }

        var contentLength = headers.TryGetValue("Content-Length", out var lengthText) &&
            int.TryParse(lengthText, out var length) ? length : 0;
        var bodyStart = headerEnd + 4;
        while (data.Length - bodyStart < contentLength)
        {
            var count = await stream.ReadAsync(buffer, cancellationToken);
            if (count == 0) throw new IOException("The client closed the signaling request early.");
            data.Write(buffer, 0, count);
        }

        bytes = data.ToArray();
        var body = Encoding.UTF8.GetString(bytes, bodyStart, contentLength);
        return new HttpRequest(requestLine[0], requestLine[1], headers, body);
    }

    static int FindHeaderEnd(byte[] buffer, int length)
    {
        for (var i = 3; i < length; i++)
            if (buffer[i - 3] == '\r' && buffer[i - 2] == '\n' && buffer[i - 1] == '\r' && buffer[i] == '\n')
                return i - 3;
        return -1;
    }

    static async Task WriteJsonAsync(NetworkStream stream, int status, object value)
        => await WriteResponseAsync(stream, status, "OK", JsonSerializer.Serialize(value, JsonOptions), "application/json");

    static async Task WriteResponseAsync(NetworkStream stream, int status, string reason, string body,
        string contentType = "text/plain")
    {
        var bytes = Encoding.UTF8.GetBytes(body);
        var header = $"HTTP/1.1 {status} {reason}\r\nContent-Type: {contentType}\r\nContent-Length: {bytes.Length}\r\nConnection: close\r\n\r\n";
        await stream.WriteAsync(Encoding.ASCII.GetBytes(header));
        if (bytes.Length > 0) await stream.WriteAsync(bytes);
    }

    sealed record HttpRequest(string Method, string Path, Dictionary<string, string> Headers, string Body);
    sealed record CameraCommand(string Camera);

    sealed record SignalDescription(string Type, string Sdp, RTCIceCandidateInit[]? Candidates = null,
        string? SessionId = null, string? ReceiverId = null, string? ReceiverName = null)
    {
        public RTCSessionDescriptionInit ToWebRtc() =>
            new() { Type = Enum.Parse<RTCSdpType>(Type, true), Sdp = Sdp };
    }

    sealed class SenderPeerSession
    {
        public SenderPeerSession(IRTCPeerConnection peer, EventHandler stateChangedHandler)
        {
            Peer = peer;
            StateChangedHandler = stateChangedHandler;
            peer.OnConnectionStateChanged += stateChangedHandler;
        }

        public IRTCPeerConnection Peer { get; }
        public EventHandler StateChangedHandler { get; }
    }

    sealed class IceCollector : IDisposable
    {
        readonly IRTCPeerConnection _peer;
        readonly List<RTCIceCandidateInit> _candidates = [];
        readonly TaskCompletionSource _complete = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public IceCollector(IRTCPeerConnection peer)
        {
            _peer = peer;
            peer.OnIceCandidate += OnCandidate;
            peer.OnIceGatheringStateChange += OnGatheringChanged;
        }

        public RTCIceCandidateInit[] Candidates
        {
            get { lock (_candidates) return [.. _candidates]; }
        }

        void OnCandidate(object? sender, IRTCPeerConnectionIceEvent e)
        {
            if (string.IsNullOrWhiteSpace(e.Candidate?.Candidate)) return;
            lock (_candidates)
                _candidates.Add(new RTCIceCandidateInit
                {
                    Candidate = e.Candidate.Candidate,
                    SdpMid = e.Candidate.SdpMid,
                    SdpMLineIndex = e.Candidate.SdpMLineIndex
                });
        }

        void OnGatheringChanged(object? sender, EventArgs e)
        {
            if (_peer.IceGatheringState == RTCIceGatheringState.Complete)
                _complete.TrySetResult();
        }

        public async Task WaitAsync(CancellationToken cancellationToken)
        {
            // Windows' binding currently does not report ICE gathering complete.
            await Task.WhenAny(_complete.Task, Task.Delay(2000, cancellationToken));
            cancellationToken.ThrowIfCancellationRequested();
        }

        public void Dispose()
        {
            _peer.OnIceCandidate -= OnCandidate;
            _peer.OnIceGatheringStateChange -= OnGatheringChanged;
        }
    }
}
