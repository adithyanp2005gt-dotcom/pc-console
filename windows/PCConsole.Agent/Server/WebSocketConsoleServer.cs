using System.Collections.Concurrent;
using System.Net;
using System.Net.Security;
using System.Net.Sockets;
using System.Net.WebSockets;
using System.Security.Authentication;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using PCConsole.Core.Connectivity;
using PCConsole.Core.Interfaces;
using PCConsole.Core.Models.Protocol;

namespace PCConsole.Agent.Server;

public class WebSocketConsoleServer : IConsoleServer
{
    private readonly ILogger<WebSocketConsoleServer> _logger;
    private readonly IPairingManager _pairingManager;
    private readonly IAuthenticationManager _authManager;
    private readonly ICommandHandler _commandHandler;
    private readonly ICertificateManager _certificateManager;
    private readonly int _requestedUsbPort;

    private readonly ConcurrentDictionary<string, WebSocket> _clients = new();
    private readonly ConcurrentDictionary<string, string> _clientDeviceMap = new(); // clientId -> deviceId (during pairing)
    private readonly ConcurrentDictionary<WebSocket, SemaphoreSlim> _sendLocks = new();
    private TcpListener? _lanListener;
    private TcpListener? _usbListener;
    private CancellationTokenSource? _serverCts;

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull
    };

    public int ConnectedClientsCount => _clients.Count;

    public int AuthenticatedClientsCount
    {
        get
        {
            return _clients.Keys.Count(clientId => _authManager.IsClientAuthenticated(clientId));
        }
    }

    public int LanPort => (_lanListener?.LocalEndpoint as IPEndPoint)?.Port ?? 0;
    public int UsbPort => (_usbListener?.LocalEndpoint as IPEndPoint)?.Port ?? 0;
    public IPAddress? UsbBindAddress => (_usbListener?.LocalEndpoint as IPEndPoint)?.Address;

    public WebSocketConsoleServer(
        ILogger<WebSocketConsoleServer> logger,
        IPairingManager pairingManager,
        IAuthenticationManager authManager,
        ICommandHandler commandHandler,
        ICertificateManager certificateManager,
        int usbLoopbackPort = 0)
    {
        _logger = logger;
        _pairingManager = pairingManager;
        _authManager = authManager;
        _commandHandler = commandHandler;
        _certificateManager = certificateManager;
        _requestedUsbPort = usbLoopbackPort;
    }

    public Task StartAsync(int port, CancellationToken cancellationToken = default)
    {
        // Ensure certificate exists upfront so both listeners immediately serve valid TLS
        _certificateManager.GetOrCreateServerCertificate();

        _lanListener = new TcpListener(IPAddress.Any, port);
        _lanListener.Start();

        _usbListener = new TcpListener(IPAddress.Loopback, _requestedUsbPort);
        _usbListener.Start();

        _logger.LogInformation(
            "PC Console WSS-only server started. LAN TLS port: {LanPort} (0.0.0.0), USB loopback TLS port: {UsbPort} (127.0.0.1)",
            LanPort, UsbPort);

        _serverCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        _ = AcceptConnectionsAsync(_lanListener, isUsbListener: false, _serverCts.Token);
        _ = AcceptConnectionsAsync(_usbListener, isUsbListener: true, _serverCts.Token);

        return Task.CompletedTask;
    }

    private async Task AcceptConnectionsAsync(TcpListener listener, bool isUsbListener, CancellationToken token)
    {
        while (!token.IsCancellationRequested)
        {
            try
            {
                var tcpClient = await listener.AcceptTcpClientAsync(token);
                _ = HandleClientConnectionAsync(tcpClient, isUsbListener, token);
            }
            catch (Exception ex) when (token.IsCancellationRequested || (_lanListener == null && _usbListener == null))
            {
                _logger.LogDebug(ex, "Server listener stopped ({Mode}).", isUsbListener ? "USB" : "LAN");
                break;
            }
            catch (ObjectDisposedException)
            {
                break;
            }
            catch (SocketException) when (token.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error accepting client TCP connection ({Mode}).", isUsbListener ? "USB" : "LAN");
            }
        }
    }

    private async Task HandleClientConnectionAsync(TcpClient tcpClient, bool isUsbListener, CancellationToken token)
    {
        string transportLabel = isUsbListener ? "USB-TLS" : "LAN-TLS";
        try
        {
            using (tcpClient)
            {
                if (isUsbListener &&
                    tcpClient.Client.RemoteEndPoint is IPEndPoint remoteEp &&
                    !IPAddress.IsLoopback(remoteEp.Address))
                {
                    _logger.LogWarning("Rejected non-loopback connection attempt {Address} on USB listener.", remoteEp.Address);
                    return;
                }

                using var rawStream = tcpClient.GetStream();
                using var sslStream = new SslStream(rawStream, leaveInnerStreamOpen: false);

                var cert = _certificateManager.GetOrCreateServerCertificate();
                await sslStream.AuthenticateAsServerAsync(
                    serverCertificate: cert,
                    clientCertificateRequired: false,
                    enabledSslProtocols: SslProtocols.Tls12 | SslProtocols.Tls13,
                    checkCertificateRevocation: false);

                if (!sslStream.IsAuthenticated || !sslStream.IsEncrypted)
                {
                    _logger.LogWarning("Rejected unauthenticated or unencrypted TLS stream ({Mode}).", transportLabel);
                    return;
                }

                // Read HTTP Request & WebSocket Upgrade Headers exclusively over authenticated TLS stream
                var (isWs, wsKey, remaining) = await ReadHandshakeAsync(sslStream, token);

                if (!isWs || string.IsNullOrEmpty(wsKey))
                {
                    byte[] badRequest = Encoding.UTF8.GetBytes("HTTP/1.1 400 Bad Request\r\nConnection: close\r\n\r\n");
                    await sslStream.WriteAsync(badRequest, token);
                    await sslStream.FlushAsync(token);
                    return;
                }

                // Complete RFC 6455 WebSocket Upgrade Handshake
                var acceptKey = Convert.ToBase64String(
                    SHA1.HashData(Encoding.UTF8.GetBytes(wsKey + "258EAFA5-E914-47DA-95CA-C5AB0DC85B11")));

                var upgradeResponse = "HTTP/1.1 101 Switching Protocols\r\n" +
                                      "Upgrade: websocket\r\n" +
                                      "Connection: Upgrade\r\n" +
                                      $"Sec-WebSocket-Accept: {acceptKey}\r\n\r\n";

                await sslStream.WriteAsync(Encoding.UTF8.GetBytes(upgradeResponse), token);
                await sslStream.FlushAsync(token);

                Stream wsStream = remaining != null && remaining.Length > 0
                    ? new PrefixedStream(sslStream, remaining)
                    : sslStream;

                using var webSocket = WebSocket.CreateFromStream(
                    wsStream,
                    isServer: true,
                    subProtocol: null,
                    keepAliveInterval: TimeSpan.FromSeconds(10));

                await ProcessWebSocketSessionAsync(webSocket, transportLabel, token);
            }
        }
        catch (Exception ex) when (!token.IsCancellationRequested)
        {
            _logger.LogDebug(ex, "Client connection ended or failed mandatory TLS handshake ({Mode}).", transportLabel);
        }
    }

    private static async Task<(bool IsWebSocket, string? Key, byte[]? RemainingBytes)> ReadHandshakeAsync(
        Stream stream,
        CancellationToken ct)
    {
        var headerBytes = new List<byte>(1024);
        byte[] temp = new byte[1024];
        int headerEnd = -1;

        while (headerEnd == -1)
        {
            int bytesRead = await stream.ReadAsync(temp, 0, temp.Length, ct);
            if (bytesRead == 0) return (false, null, null);

            headerBytes.AddRange(temp.Take(bytesRead));
            if (headerBytes.Count > 16384)
            {
                return (false, null, null);
            }

            for (int i = 0; i <= headerBytes.Count - 4; i++)
            {
                if (headerBytes[i] == 0x0D && headerBytes[i + 1] == 0x0A &&
                    headerBytes[i + 2] == 0x0D && headerBytes[i + 3] == 0x0A)
                {
                    headerEnd = i + 4;
                    break;
                }
            }
        }

        var headerText = Encoding.UTF8.GetString(headerBytes.ToArray(), 0, headerEnd);
        byte[] remaining = headerBytes.Skip(headerEnd).ToArray();

        string? wsKey = null;
        bool isUpgrade = false;

        var lines = headerText.Split(new[] { "\r\n" }, StringSplitOptions.RemoveEmptyEntries);
        bool isGet = lines.Length > 0 && lines[0].StartsWith("GET ", StringComparison.OrdinalIgnoreCase);

        foreach (var line in lines)
        {
            if (line.StartsWith("Upgrade:", StringComparison.OrdinalIgnoreCase) &&
                line.IndexOf("websocket", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                isUpgrade = true;
            }
            else if (line.StartsWith("Sec-WebSocket-Key:", StringComparison.OrdinalIgnoreCase))
            {
                wsKey = line.Substring("Sec-WebSocket-Key:".Length).Trim();
            }
        }

        return (isGet && isUpgrade && !string.IsNullOrEmpty(wsKey), wsKey, remaining);
    }

    private async Task ProcessWebSocketSessionAsync(WebSocket socket, string transportLabel, CancellationToken token)
    {
        var clientId = Guid.NewGuid().ToString("N");
        _clients.TryAdd(clientId, socket);
        _logger.LogInformation("Client {ClientId} connected via {Transport}. Total active clients: {Count}",
            clientId, transportLabel, _clients.Count);

        var buffer = new byte[8192];
        var messageBuffer = new List<byte>();

        try
        {
            while (socket.State == WebSocketState.Open && !token.IsCancellationRequested)
            {
                var result = await socket.ReceiveAsync(new ArraySegment<byte>(buffer), token);
                if (result.MessageType == WebSocketMessageType.Close)
                {
                    await socket.CloseAsync(WebSocketCloseStatus.NormalClosure, "Closing", CancellationToken.None);
                    break;
                }

                messageBuffer.AddRange(buffer.Take(result.Count));

                if (result.EndOfMessage)
                {
                    string rawJson = Encoding.UTF8.GetString(messageBuffer.ToArray());
                    messageBuffer.Clear();

                    await HandleIncomingMessageAsync(clientId, socket, rawJson, token);
                }
            }
        }
        catch (Exception ex) when (!token.IsCancellationRequested)
        {
            _logger.LogWarning(ex, "Connection closed or error on client {ClientId}: {Message}", clientId, ex.Message);
        }
        finally
        {
            _clients.TryRemove(clientId, out _);
            _clientDeviceMap.TryRemove(clientId, out _);
            _authManager.RemoveSession(clientId);
            if (_sendLocks.TryRemove(socket, out var sendLock))
            {
                sendLock.Dispose();
            }
            _logger.LogInformation("Client {ClientId} disconnected. Remaining clients: {Count}", clientId, _clients.Count);
        }
    }

    private async Task HandleIncomingMessageAsync(
        string clientId,
        WebSocket socket,
        string rawJson,
        CancellationToken cancellationToken)
    {
        try
        {
            using var doc = JsonDocument.Parse(rawJson);
            var root = doc.RootElement;

            if (!root.TryGetProperty("type", out var typeProp))
            {
                return;
            }

            string messageType = typeProp.GetString() ?? string.Empty;
            string? payloadJson = root.TryGetProperty("payload", out var p) ? p.GetRawText() : null;

            switch (messageType)
            {
                case MessageTypes.HandshakeRequest:
                    await HandleHandshakeAsync(clientId, socket, cancellationToken);
                    break;

                case MessageTypes.PairingRequest:
                    await HandlePairingRequestAsync(clientId, socket, payloadJson, cancellationToken);
                    break;

                case MessageTypes.PairingVerify:
                    await HandlePairingVerifyAsync(clientId, socket, payloadJson, cancellationToken);
                    break;

                case MessageTypes.PairingQrClaim:
                    await HandlePairingQrClaimAsync(clientId, socket, payloadJson, cancellationToken);
                    break;

                case MessageTypes.AuthenticationRequest:
                    await HandleAuthenticationRequestAsync(clientId, socket, payloadJson, cancellationToken);
                    break;

                case MessageTypes.RevokeDeviceRequest:
                    await HandleRevokeDeviceRequestAsync(clientId, socket, payloadJson, cancellationToken);
                    break;

                case MessageTypes.PowerAction:
                case MessageTypes.LockPc:
                case MessageTypes.SetVolume:
                case MessageTypes.GetVolume:
                case MessageTypes.SetBrightness:
                case MessageTypes.GetBrightness:
                case MessageTypes.ProcessListRequest:
                case MessageTypes.ProcessKillCommand:
                case MessageTypes.ApplicationLaunch:
                    await HandleManagementCommandAsync(clientId, socket, messageType, payloadJson, cancellationToken);
                    break;

                case MessageTypes.Ping:
                    var pong = new ProtocolMessage<object>
                    {
                        Type = MessageTypes.Pong,
                        Payload = new { timestamp = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() }
                    };
                    await SendToClientAsync(socket, pong, cancellationToken);
                    break;

                default:
                    // Security Enforcement: All other messages require an authenticated session!
                    if (!_authManager.IsClientAuthenticated(clientId))
                    {
                        _logger.LogWarning("Rejected unauthorized message type '{Type}' from unauthenticated client {ClientId}.",
                            messageType, clientId);

                        var reject = new ProtocolMessage<AuthenticationFailedPayload>
                        {
                            Type = MessageTypes.AuthenticationFailed,
                            Payload = new AuthenticationFailedPayload("UNAUTHORIZED_MESSAGE_REJECTED")
                        };
                        await SendToClientAsync(socket, reject, cancellationToken);
                    }
                    break;
            }
        }
        catch (JsonException ex)
        {
            _logger.LogWarning(ex, "Malformed JSON received from client {ClientId}", clientId);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Unexpected error handling message from client {ClientId}", clientId);
        }
    }

    private async Task HandleHandshakeAsync(string clientId, WebSocket socket, CancellationToken cancellationToken)
    {
        var response = new ProtocolMessage<HandshakeResponsePayload>
        {
            Type = MessageTypes.HandshakeResponse,
            Payload = new HandshakeResponsePayload(
                ServerName: Environment.MachineName,
                ServerVersion: "1.0.0",
                ProtocolVersion: "1.0",
                RequiresAuth: true,
                PcId: _certificateManager.GetOrCreatePcId(),
                Addresses: NetworkAddressResolver.GetUsablePrivateIPv4Addresses()
            )
        };

        await SendToClientAsync(socket, response, cancellationToken);
    }

    private async Task HandlePairingRequestAsync(
        string clientId,
        WebSocket socket,
        string? payloadJson,
        CancellationToken cancellationToken)
    {
        var payload = !string.IsNullOrEmpty(payloadJson)
            ? JsonSerializer.Deserialize<PairingRequestPayload>(payloadJson, JsonOptions)
            : null;

        if (payload == null || string.IsNullOrWhiteSpace(payload.DeviceId))
        {
            var err = new ProtocolMessage<PairingFailedPayload>
            {
                Type = MessageTypes.PairingFailed,
                Payload = new PairingFailedPayload("DEVICE_ID_REQUIRED", 0, 0)
            };
            await SendToClientAsync(socket, err, cancellationToken);
            return;
        }

        if (_pairingManager.IsLockedOut(out int lockoutSeconds))
        {
            var err = new ProtocolMessage<PairingFailedPayload>
            {
                Type = MessageTypes.PairingFailed,
                Payload = new PairingFailedPayload("LOCKED_OUT", 0, lockoutSeconds)
            };
            await SendToClientAsync(socket, err, cancellationToken);
            return;
        }

        // Generate a new pairing PIN if none is currently active (never write PIN to logger)
        if (_pairingManager.GetActivePinInfo() == null)
        {
            var pinInfo = _pairingManager.GenerateNewPin();
            if (Environment.UserInteractive)
            {
                Console.WriteLine($"\n========================================\n  NEW PAIRING PIN: {pinInfo.Pin}\n  Expires at: {pinInfo.ExpiresAt:HH:mm:ss} UTC\n========================================\n");
            }
        }

        var challengeResult = _pairingManager.CreateChallenge(payload.DeviceId);
        _clientDeviceMap[clientId] = payload.DeviceId;

        var challengeMsg = new ProtocolMessage<PairingChallengePayload>
        {
            Type = MessageTypes.PairingChallenge,
            Payload = new PairingChallengePayload(
                Challenge: challengeResult.ChallengeHex,
                Salt: challengeResult.SaltHex,
                ExpiresInSeconds: challengeResult.ExpiresInSeconds
            )
        };

        await SendToClientAsync(socket, challengeMsg, cancellationToken);
        _logger.LogInformation("Pairing challenge issued to device '{DeviceId}' ({DeviceName}).", payload.DeviceId, payload.DeviceName);
    }

    private async Task HandlePairingQrClaimAsync(
        string clientId,
        WebSocket socket,
        string? payloadJson,
        CancellationToken cancellationToken)
    {
        var payload = !string.IsNullOrEmpty(payloadJson)
            ? JsonSerializer.Deserialize<PairingQrClaimPayload>(payloadJson, JsonOptions)
            : null;

        if (payload == null || string.IsNullOrWhiteSpace(payload.DeviceId) || string.IsNullOrWhiteSpace(payload.Code))
        {
            var err = new ProtocolMessage<PairingFailedPayload>
            {
                Type = MessageTypes.PairingFailed,
                Payload = new PairingFailedPayload("QR_CLAIM_INVALID_REQUEST", 0, 0)
            };
            await SendToClientAsync(socket, err, cancellationToken);
            return;
        }

        var claimResult = await _pairingManager.ClaimQrPairingAsync(
            payload.DeviceId,
            payload.DeviceName,
            payload.Code,
            cancellationToken);

        if (!claimResult.Success)
        {
            var failed = new ProtocolMessage<PairingFailedPayload>
            {
                Type = MessageTypes.PairingFailed,
                Payload = new PairingFailedPayload(
                    Reason: claimResult.ErrorReason ?? "QR_PAIRING_FAILED",
                    AttemptsRemaining: claimResult.AttemptsRemaining,
                    LockoutSeconds: claimResult.LockoutSecondsRemaining
                )
            };
            await SendToClientAsync(socket, failed, cancellationToken);
            return;
        }

        _authManager.RegisterSession(clientId, payload.DeviceId, claimResult.SessionToken!, TimeSpan.FromSeconds(claimResult.SessionExpiresInSeconds));

        var successMsg = new ProtocolMessage<PairingQrSuccessPayload>
        {
            Type = MessageTypes.PairingQrSuccess,
            Payload = new PairingQrSuccessPayload(
                SessionToken: claimResult.SessionToken!,
                EncryptedDeviceSecret: claimResult.EncryptedDeviceSecret!,
                Salt: claimResult.SaltHex!,
                SessionExpiresInSeconds: claimResult.SessionExpiresInSeconds,
                ServerName: Environment.MachineName,
                PcId: _certificateManager.GetOrCreatePcId(),
                Addresses: NetworkAddressResolver.GetUsablePrivateIPv4Addresses()
            )
        };

        await SendToClientAsync(socket, successMsg, cancellationToken);
        _logger.LogInformation("Device '{DeviceId}' paired via QR code for client {ClientId}.", payload.DeviceId, clientId);
    }

    private async Task HandlePairingVerifyAsync(
        string clientId,
        WebSocket socket,
        string? payloadJson,
        CancellationToken cancellationToken)
    {
        if (!_clientDeviceMap.TryGetValue(clientId, out var deviceId) || string.IsNullOrWhiteSpace(deviceId))
        {
            var err = new ProtocolMessage<PairingFailedPayload>
            {
                Type = MessageTypes.PairingFailed,
                Payload = new PairingFailedPayload("NO_ACTIVE_PAIRING", 0, 0)
            };
            await SendToClientAsync(socket, err, cancellationToken);
            return;
        }

        var verifyPayload = !string.IsNullOrEmpty(payloadJson)
            ? JsonSerializer.Deserialize<PairingVerifyPayload>(payloadJson, JsonOptions)
            : null;

        if (verifyPayload == null || string.IsNullOrWhiteSpace(verifyPayload.Proof))
        {
            var err = new ProtocolMessage<PairingFailedPayload>
            {
                Type = MessageTypes.PairingFailed,
                Payload = new PairingFailedPayload("PROOF_REQUIRED", 0, 0)
            };
            await SendToClientAsync(socket, err, cancellationToken);
            return;
        }

        var verifyResult = await _pairingManager.VerifyProofAsync(
            deviceId,
            verifyPayload.Proof,
            deviceName: "Android Device",
            cancellationToken);

        if (!verifyResult.Success)
        {
            var failed = new ProtocolMessage<PairingFailedPayload>
            {
                Type = MessageTypes.PairingFailed,
                Payload = new PairingFailedPayload(
                    Reason: verifyResult.ErrorReason ?? "VERIFICATION_FAILED",
                    AttemptsRemaining: verifyResult.AttemptsRemaining,
                    LockoutSeconds: verifyResult.LockoutSecondsRemaining
                )
            };
            await SendToClientAsync(socket, failed, cancellationToken);
            return;
        }

        _authManager.RegisterSession(clientId, deviceId, verifyResult.SessionToken!, TimeSpan.FromSeconds(verifyResult.SessionExpiresInSeconds));

        var successMsg = new ProtocolMessage<PairingSuccessPayload>
        {
            Type = MessageTypes.PairingSuccess,
            Payload = new PairingSuccessPayload(
                SessionToken: verifyResult.SessionToken!,
                EncryptedDeviceSecret: verifyResult.EncryptedDeviceSecret!,
                SessionExpiresInSeconds: verifyResult.SessionExpiresInSeconds,
                ServerName: Environment.MachineName,
                PcId: _certificateManager.GetOrCreatePcId(),
                Addresses: NetworkAddressResolver.GetUsablePrivateIPv4Addresses()
            )
        };

        await SendToClientAsync(socket, successMsg, cancellationToken);
        _logger.LogInformation("Device '{DeviceId}' successfully paired and authenticated for client {ClientId}.",
            deviceId, clientId);
    }

    private async Task HandleAuthenticationRequestAsync(
        string clientId,
        WebSocket socket,
        string? payloadJson,
        CancellationToken cancellationToken)
    {
        var authPayload = !string.IsNullOrEmpty(payloadJson)
            ? JsonSerializer.Deserialize<AuthenticationRequestPayload>(payloadJson, JsonOptions)
            : null;

        if (authPayload == null || string.IsNullOrWhiteSpace(authPayload.DeviceId))
        {
            var failed = new ProtocolMessage<AuthenticationFailedPayload>
            {
                Type = MessageTypes.AuthenticationFailed,
                Payload = new AuthenticationFailedPayload("DEVICE_ID_REQUIRED")
            };
            await SendToClientAsync(socket, failed, cancellationToken);
            return;
        }

        var authResult = await _authManager.AuthenticateDeviceAsync(
            authPayload.DeviceId,
            authPayload.Timestamp,
            authPayload.Nonce,
            authPayload.Signature,
            clientId,
            cancellationToken);

        if (!authResult.Success)
        {
            var failed = new ProtocolMessage<AuthenticationFailedPayload>
            {
                Type = MessageTypes.AuthenticationFailed,
                Payload = new AuthenticationFailedPayload(authResult.ErrorReason ?? "AUTH_FAILED")
            };
            await SendToClientAsync(socket, failed, cancellationToken);
            return;
        }

        var success = new ProtocolMessage<AuthenticationSuccessPayload>
        {
            Type = MessageTypes.AuthenticationSuccess,
            Payload = new AuthenticationSuccessPayload(
                SessionToken: authResult.SessionToken!,
                SessionExpiresInSeconds: authResult.SessionExpiresInSeconds,
                ServerName: Environment.MachineName,
                PcId: _certificateManager.GetOrCreatePcId(),
                Addresses: NetworkAddressResolver.GetUsablePrivateIPv4Addresses()
            )
        };

        await SendToClientAsync(socket, success, cancellationToken);
        _logger.LogInformation("Client {ClientId} authenticated for device {DeviceId}.", clientId, authPayload.DeviceId);
    }

    private async Task HandleRevokeDeviceRequestAsync(
        string clientId,
        WebSocket socket,
        string? payloadJson,
        CancellationToken cancellationToken)
    {
        if (!_authManager.IsClientAuthenticated(clientId))
        {
            var reject = new ProtocolMessage<AuthenticationFailedPayload>
            {
                Type = MessageTypes.AuthenticationFailed,
                Payload = new AuthenticationFailedPayload("UNAUTHENTICATED")
            };
            await SendToClientAsync(socket, reject, cancellationToken);
            return;
        }

        var revokePayload = !string.IsNullOrEmpty(payloadJson)
            ? JsonSerializer.Deserialize<RevokeDevicePayload>(payloadJson, JsonOptions)
            : null;

        var deviceId = revokePayload?.DeviceId ?? _authManager.GetSession(clientId)?.DeviceId;
        if (!string.IsNullOrEmpty(deviceId))
        {
            await _authManager.RevokeDeviceAsync(deviceId, cancellationToken);
            var revokedMsg = new ProtocolMessage<SessionRevokedPayload>
            {
                Type = MessageTypes.SessionRevoked,
                Payload = new SessionRevokedPayload(deviceId, "REVOKED_BY_USER")
            };
            await SendToClientAsync(socket, revokedMsg, cancellationToken);
        }

        _authManager.RemoveSession(clientId);
        _logger.LogInformation("Trust revoked for device '{DeviceId}'.", deviceId);
    }

    private async Task HandleManagementCommandAsync(
        string clientId,
        WebSocket socket,
        string messageType,
        string? payloadJson,
        CancellationToken cancellationToken)
    {
        var session = _authManager.GetSession(clientId);
        if (session == null)
        {
            _logger.LogWarning("Command '{Type}' rejected from unauthenticated client {ClientId}", messageType, clientId);
            var reject = new ProtocolMessage<CommandResultPayload>
            {
                Type = MessageTypes.CommandRejected,
                Payload = new CommandResultPayload(messageType, false, "Client is not authenticated.")
            };
            await SendToClientAsync(socket, reject, cancellationToken);
            return;
        }

        var result = await _commandHandler.HandleCommandAsync(
            messageType,
            payloadJson,
            clientId,
            session.DeviceId,
            cancellationToken);

        var response = new ProtocolMessage<CommandResultPayload>
        {
            Type = result.Success ? MessageTypes.CommandSuccess : MessageTypes.CommandFailed,
            Payload = result
        };

        await SendToClientAsync(socket, response, cancellationToken);
    }

    public async Task BroadcastMetricsAsync<T>(T payload, CancellationToken cancellationToken = default)
    {
        if (_clients.IsEmpty) return;

        var message = new ProtocolMessage<T>
        {
            Type = MessageTypes.MetricsUpdate,
            Payload = payload
        };

        var json = JsonSerializer.Serialize(message, JsonOptions);
        var bytes = Encoding.UTF8.GetBytes(json);

        foreach (var (clientId, socket) in _clients)
        {
            if (socket.State == WebSocketState.Open && _authManager.IsClientAuthenticated(clientId))
            {
                try
                {
                    await SendBytesToClientAsync(socket, bytes, cancellationToken);
                }
                catch (Exception ex)
                {
                    _logger.LogWarning(ex, "Failed to send metrics to client {ClientId}", clientId);
                }
            }
        }
    }

    private async Task SendBytesToClientAsync(WebSocket socket, byte[] bytes, CancellationToken cancellationToken)
    {
        if (socket.State != WebSocketState.Open) return;

        var sendLock = _sendLocks.GetOrAdd(socket, _ => new SemaphoreSlim(1, 1));
        await sendLock.WaitAsync(cancellationToken);
        try
        {
            if (socket.State == WebSocketState.Open)
            {
                await socket.SendAsync(new ArraySegment<byte>(bytes), WebSocketMessageType.Text, endOfMessage: true, cancellationToken);
            }
        }
        finally
        {
            sendLock.Release();
        }
    }

    private async Task SendToClientAsync<T>(WebSocket socket, T message, CancellationToken cancellationToken)
    {
        var json = JsonSerializer.Serialize(message, JsonOptions);
        var bytes = Encoding.UTF8.GetBytes(json);
        await SendBytesToClientAsync(socket, bytes, cancellationToken);
    }

    public Task StopAsync(CancellationToken cancellationToken = default)
    {
        _serverCts?.Cancel();

        try { _lanListener?.Stop(); } catch { }
        try { _usbListener?.Stop(); } catch { }
        _lanListener = null;
        _usbListener = null;

        foreach (var (_, sendLock) in _sendLocks)
        {
            sendLock.Dispose();
        }
        _sendLocks.Clear();

        foreach (var (_, socket) in _clients)
        {
            try
            {
                socket.Dispose();
            }
            catch { }
        }
        _clients.Clear();

        return Task.CompletedTask;
    }

    public async ValueTask DisposeAsync()
    {
        await StopAsync();
        _serverCts?.Dispose();
        GC.SuppressFinalize(this);
    }
}
