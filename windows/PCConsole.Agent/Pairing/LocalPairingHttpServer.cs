using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using System.Web;
using Microsoft.Extensions.Logging;
using PCConsole.Core.Connectivity;
using PCConsole.Core.Interfaces;
using PCConsole.Core.Security;

namespace PCConsole.Agent.Pairing;

/// <summary>
/// Loopback-only (127.0.0.1) lightweight pairing web UI for displaying single-use QR pairing codes,
/// certificate check code (AB12 CD34), active private LAN addresses, and paired-device revocation.
/// Never exposed on LAN interfaces; enforces Host and Origin checks to block DNS rebinding &amp; CSRF.
/// </summary>
public sealed class LocalPairingHttpServer : ILocalPairingServer
{
    public const int DefaultPort = 48921;

    private readonly ILogger<LocalPairingHttpServer> _logger;
    private readonly QrPairingService _qrPairingService;
    private readonly ICertificateManager _certificateManager;
    private readonly IDeviceStorage _deviceStorage;
    private readonly IAuthenticationManager _authManager;
    private readonly int _requestedPort;

    private TcpListener? _listener;
    private CancellationTokenSource? _cts;
    private int _wssLanPort = 48920;

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase
    };

    public int Port => (_listener?.LocalEndpoint as IPEndPoint)?.Port ?? 0;

    public LocalPairingHttpServer(
        ILogger<LocalPairingHttpServer> logger,
        QrPairingService qrPairingService,
        ICertificateManager certificateManager,
        IDeviceStorage deviceStorage,
        IAuthenticationManager authManager,
        int port = DefaultPort)
    {
        _logger = logger;
        _qrPairingService = qrPairingService;
        _certificateManager = certificateManager;
        _deviceStorage = deviceStorage;
        _authManager = authManager;
        _requestedPort = port;
    }

    public Task StartAsync(int wssLanPort, CancellationToken cancellationToken = default)
    {
        _wssLanPort = wssLanPort;
        try
        {
            _listener = new TcpListener(IPAddress.Loopback, _requestedPort);
            _listener.Start();
            _cts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            _ = AcceptLoopAsync(_cts.Token);
            _logger.LogInformation("Local pairing portal listening exclusively on http://127.0.0.1:{Port}/", Port);
        }
        catch (SocketException ex)
        {
            _logger.LogWarning(ex, "Could not bind local pairing UI port {Port}; continuing agent without local browser UI.", _requestedPort);
            _listener = null;
        }
        return Task.CompletedTask;
    }

    private async Task AcceptLoopAsync(CancellationToken token)
    {
        while (!token.IsCancellationRequested && _listener != null)
        {
            try
            {
                var client = await _listener.AcceptTcpClientAsync(token);
                _ = HandleClientAsync(client, token);
            }
            catch (Exception ex) when (token.IsCancellationRequested || ex is ObjectDisposedException or SocketException)
            {
                break;
            }
            catch (Exception ex)
            {
                _logger.LogDebug(ex, "Local pairing UI accept error.");
            }
        }
    }

    private async Task HandleClientAsync(TcpClient client, CancellationToken token)
    {
        try
        {
            using (client)
            {
                if (client.Client.RemoteEndPoint is IPEndPoint remote && !IPAddress.IsLoopback(remote.Address))
                {
                    return;
                }

                using var stream = client.GetStream();
                var req = await ReadHttpRequestAsync(stream, token);
                if (req == null) return;

                if (!IsAllowedLocalRequest(req, Port))
                {
                    await WriteResponseAsync(stream, 403, "text/plain; charset=utf-8", "Forbidden", token);
                    return;
                }

                switch ($"{req.Method} {req.Path}")
                {
                    case "GET /":
                    {
                        var html = BuildIndexHtml();
                        await WriteResponseAsync(stream, 200, "text/html; charset=utf-8", html, token);
                        break;
                    }
                    case "GET /api/info":
                    {
                        var fp = _certificateManager.GetSha256Fingerprint();
                        var payload = new
                        {
                            pcId = _certificateManager.GetOrCreatePcId(),
                            pcName = Environment.MachineName,
                            wssPort = _wssLanPort,
                            fingerprint = fp,
                            checkCode = CertificateFingerprint.FormatCheckCode(fp),
                            addresses = NetworkAddressResolver.GetUsablePrivateIPv4Addresses(),
                            status = _qrPairingService.GetStatus()
                        };
                        await WriteJsonAsync(stream, 200, payload, token);
                        break;
                    }
                    case "GET /api/pair/status":
                    {
                        var current = _qrPairingService.GetCurrentView();
                        var status = _qrPairingService.GetStatus();
                        await WriteJsonAsync(stream, 200, new
                        {
                            status.HasActiveCode,
                            status.ExpiresAt,
                            status.AttemptId,
                            status.ClaimsCount,
                            status.IsLockedOut,
                            status.LockoutSecondsRemaining,
                            currentAttemptActive = current?.HasActiveCode ?? false
                        }, token);
                        break;
                    }
                    case "POST /api/pair/start":
                    {
                        try
                        {
                            var view = _qrPairingService.StartSession(_wssLanPort);
                            await WriteJsonAsync(stream, 200, new
                            {
                                ok = true,
                                view.AttemptId,
                                view.PcId,
                                view.PcName,
                                view.CheckCode,
                                view.Fingerprint,
                                view.Port,
                                view.Addresses,
                                view.ExpiresAt,
                                view.ClaimsCount,
                                view.QrSvg,
                                view.Uri
                            }, token);
                        }
                        catch (Exception ex)
                        {
                            await WriteJsonAsync(stream, 400, new { ok = false, error = ex.Message }, token);
                        }
                        break;
                    }
                    case "POST /api/pair/cancel":
                    {
                        long attemptId = 0;
                        if (!string.IsNullOrWhiteSpace(req.Body))
                        {
                            using var doc = JsonDocument.Parse(req.Body);
                            if (doc.RootElement.TryGetProperty("attemptId", out var prop) && prop.TryGetInt64(out var parsed))
                            {
                                attemptId = parsed;
                            }
                        }
                        _qrPairingService.CancelSession(attemptId);
                        await WriteJsonAsync(stream, 200, new { ok = true }, token);
                        break;
                    }
                    case "GET /api/devices":
                    {
                        var devices = await _deviceStorage.GetAllDevicesAsync(token);
                        var safeList = devices.Select(d => new
                        {
                            d.DeviceId,
                            d.DeviceName,
                            d.PairedAt,
                            d.LastAuthenticatedAt,
                            d.IsRevoked
                        });
                        await WriteJsonAsync(stream, 200, new { devices = safeList }, token);
                        break;
                    }
                    case "POST /api/devices/revoke":
                    {
                        string? deviceId = null;
                        if (!string.IsNullOrWhiteSpace(req.Body))
                        {
                            using var doc = JsonDocument.Parse(req.Body);
                            if (doc.RootElement.TryGetProperty("deviceId", out var prop))
                            {
                                deviceId = prop.GetString();
                            }
                        }

                        if (string.IsNullOrWhiteSpace(deviceId))
                        {
                            await WriteJsonAsync(stream, 400, new { ok = false, error = "deviceId is required" }, token);
                            break;
                        }

                        await _authManager.RevokeDeviceAsync(deviceId, token);
                        await WriteJsonAsync(stream, 200, new { ok = true }, token);
                        break;
                    }
                    default:
                        await WriteResponseAsync(stream, 404, "text/plain; charset=utf-8", "Not Found", token);
                        break;
                }
            }
        }
        catch (Exception ex) when (!token.IsCancellationRequested)
        {
            _logger.LogDebug(ex, "Local pairing UI request handling error.");
        }
    }

    public static bool IsAllowedLocalRequest(HttpRequestData req, int boundPort)
    {
        if (!req.Headers.TryGetValue("host", out var hostHeader))
        {
            return false;
        }

        string normalizedHost = hostHeader.Trim().ToLowerInvariant();
        if (normalizedHost != $"127.0.0.1:{boundPort}" &&
            normalizedHost != $"localhost:{boundPort}" &&
            normalizedHost != "127.0.0.1" &&
            normalizedHost != "localhost")
        {
            return false;
        }

        if (req.Headers.TryGetValue("origin", out var origin) && !string.IsNullOrWhiteSpace(origin))
        {
            string o = origin.Trim().ToLowerInvariant();
            if (o != $"http://127.0.0.1:{boundPort}" && o != $"http://localhost:{boundPort}")
            {
                return false;
            }
        }

        if (!string.Equals(req.Method, "GET", StringComparison.OrdinalIgnoreCase) &&
            req.Headers.TryGetValue("sec-fetch-site", out var sfs))
        {
            string site = sfs.Trim().ToLowerInvariant();
            if (site != "same-origin" && site != "none")
            {
                return false;
            }
        }

        return true;
    }

    public sealed record HttpRequestData(
        string Method,
        string Path,
        Dictionary<string, string> Headers,
        string Body
    );

    private static async Task<HttpRequestData?> ReadHttpRequestAsync(Stream stream, CancellationToken token)
    {
        var buffer = new List<byte>(2048);
        byte[] chunk = new byte[1024];
        int headerEnd = -1;

        while (headerEnd == -1)
        {
            int read = await stream.ReadAsync(chunk, 0, chunk.Length, token);
            if (read == 0) return null;
            buffer.AddRange(chunk.Take(read));
            if (buffer.Count > 16384) return null;

            for (int i = 0; i <= buffer.Count - 4; i++)
            {
                if (buffer[i] == 0x0D && buffer[i + 1] == 0x0A &&
                    buffer[i + 2] == 0x0D && buffer[i + 3] == 0x0A)
                {
                    headerEnd = i + 4;
                    break;
                }
            }
        }

        var headerText = Encoding.UTF8.GetString(buffer.ToArray(), 0, headerEnd);
        var lines = headerText.Split("\r\n", StringSplitOptions.RemoveEmptyEntries);
        if (lines.Length == 0) return null;

        var requestParts = lines[0].Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (requestParts.Length < 2) return null;

        string method = requestParts[0].ToUpperInvariant();
        string rawTarget = requestParts[1];
        int qIdx = rawTarget.IndexOf('?');
        string path = qIdx >= 0 ? rawTarget[..qIdx] : rawTarget;

        var headers = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        for (int i = 1; i < lines.Length; i++)
        {
            int colon = lines[i].IndexOf(':');
            if (colon > 0)
            {
                headers[lines[i][..colon].Trim()] = lines[i][(colon + 1)..].Trim();
            }
        }

        int contentLength = 0;
        if (headers.TryGetValue("content-length", out var lenStr) && int.TryParse(lenStr, out int parsedLen))
        {
            contentLength = Math.Clamp(parsedLen, 0, 8192);
        }

        var bodyBytes = new List<byte>(buffer.Skip(headerEnd));
        while (bodyBytes.Count < contentLength)
        {
            int read = await stream.ReadAsync(chunk, 0, Math.Min(chunk.Length, contentLength - bodyBytes.Count), token);
            if (read == 0) break;
            bodyBytes.AddRange(chunk.Take(read));
        }

        string body = bodyBytes.Count > 0 ? Encoding.UTF8.GetString(bodyBytes.Take(contentLength).ToArray()) : string.Empty;
        return new HttpRequestData(method, path, headers, body);
    }

    private static Task WriteJsonAsync(Stream stream, int statusCode, object payload, CancellationToken token)
    {
        var json = JsonSerializer.Serialize(payload, JsonOptions);
        return WriteResponseAsync(stream, statusCode, "application/json; charset=utf-8", json, token);
    }

    private static async Task WriteResponseAsync(Stream stream, int statusCode, string contentType, string body, CancellationToken token)
    {
        string reason = statusCode switch
        {
            200 => "OK",
            400 => "Bad Request",
            403 => "Forbidden",
            404 => "Not Found",
            _ => "Error"
        };

        byte[] bodyBytes = Encoding.UTF8.GetBytes(body);
        string header =
            $"HTTP/1.1 {statusCode} {reason}\r\n" +
            $"Content-Type: {contentType}\r\n" +
            $"Content-Length: {bodyBytes.Length}\r\n" +
            "Cache-Control: no-store\r\n" +
            "X-Content-Type-Options: nosniff\r\n" +
            "Connection: close\r\n\r\n";

        byte[] headerBytes = Encoding.UTF8.GetBytes(header);
        await stream.WriteAsync(headerBytes, token);
        await stream.WriteAsync(bodyBytes, token);
        await stream.FlushAsync(token);
    }

    private static string BuildIndexHtml()
    {
        string machine = HttpUtility.HtmlEncode(Environment.MachineName);
        return $$"""
<!DOCTYPE html>
<html lang="en">
<head>
<meta charset="utf-8" />
<meta name="viewport" content="width=device-width, initial-scale=1" />
<title>PC Console — Secure QR Pairing ({{machine}})</title>
<style>
  :root { color-scheme: dark; --bg: #070B14; --card: #0F172A; --border: #1E293B; --cyan: #00F5FF; --green: #22C55E; --amber: #F59E0B; --red: #EF4444; --text: #F8FAFC; --muted: #94A3B8; }
  body { margin: 0; font-family: system-ui, -apple-system, Segoe UI, Roboto, sans-serif; background: var(--bg); color: var(--text); padding: 24px; }
  .wrap { max-width: 820px; margin: 0 auto; display: grid; gap: 18px; }
  .card { background: var(--card); border: 1px solid var(--border); border-radius: 16px; padding: 20px; }
  h1 { margin: 0 0 6px; font-size: 22px; color: var(--cyan); letter-spacing: 0.4px; }
  h2 { margin: 0 0 12px; font-size: 16px; }
  .muted { color: var(--muted); font-size: 13px; }
  .qr-grid { display: grid; grid-template-columns: 320px 1fr; gap: 20px; align-items: start; }
  @media (max-width: 720px) { .qr-grid { grid-template-columns: 1fr; } }
  .qr-box { background: #FFFFFF; border: 2px solid #E2E8F0; border-radius: 16px; padding: 16px; display: flex; align-items: center; justify-content: center; min-height: 300px; color: #334155; text-align: center; }
  .qr-box svg { width: 100%; height: auto; max-width: 288px; display: block; }
  .check { font-family: ui-monospace, SFMono-Regular, Consolas, monospace; font-size: 28px; font-weight: 800; letter-spacing: 3px; color: var(--cyan); background: rgba(0,245,255,0.08); border: 1px solid rgba(0,245,255,0.3); padding: 10px 14px; border-radius: 10px; display: inline-block; margin: 6px 0 10px; }
  .mono { font-family: ui-monospace, Consolas, monospace; font-size: 12px; word-break: break-all; }
  .pill { display: inline-block; padding: 3px 10px; border-radius: 999px; font-size: 12px; font-weight: 700; }
  .pill-ok { background: rgba(34,197,94,0.15); color: var(--green); }
  .pill-wait { background: rgba(0,245,255,0.15); color: var(--cyan); }
  .pill-err { background: rgba(239,68,68,0.15); color: var(--red); }
  button { background: var(--cyan); color: #07101C; border: 0; border-radius: 10px; padding: 10px 16px; font-weight: 700; cursor: pointer; font-size: 13px; }
  button.secondary { background: #1E293B; color: var(--text); }
  button.danger { background: rgba(239,68,68,0.18); color: var(--red); border: 1px solid rgba(239,68,68,0.35); padding: 6px 10px; font-size: 12px; }
  .dev-row { display: flex; justify-content: space-between; align-items: center; padding: 10px 12px; border: 1px solid var(--border); border-radius: 10px; margin-top: 8px; }
</style>
</head>
<body>
<div class="wrap">
  <div class="card">
    <h1>PC CONSOLE — WI-FI QR PAIRING</h1>
    <div class="muted">Loopback-only local portal on 127.0.0.1. Scan this QR code in the PC Console Android app under <strong>Settings &rarr; Scan QR Code</strong>.</div>
  </div>

  <div class="card">
    <div class="qr-grid">
      <div class="qr-box" id="qrBox"><span>Generating QR code...</span></div>
      <div>
        <div id="statusBadge" class="pill pill-wait">READY</div>
        <div class="muted" style="margin-top:10px;">Verification Check Code (confirm matches phone):</div>
        <div class="check" id="checkCode">---- ----</div>
        <div><strong>PC:</strong> <span id="pcName">{{machine}}</span> (<span class="mono" id="pcId">...</span>)</div>
        <div style="margin-top:6px;"><strong>WSS Port:</strong> <span id="wssPort">48920</span></div>
        <div style="margin-top:6px;"><strong>LAN Addresses:</strong> <span class="mono" id="hosts">...</span></div>
        <div style="margin-top:6px;"><strong>Full SHA-256 Pin:</strong><br><span class="mono muted" id="fullFp">...</span></div>
        <div style="margin-top:10px;" class="muted" id="expiryLine">Expires in: --:--</div>
        <div style="margin-top:14px; display:flex; gap:8px; flex-wrap:wrap;">
          <button onclick="startQr()">Generate New QR Code</button>
          <button class="secondary" onclick="copyUri()">Copy pcconsole:// Link</button>
        </div>
        <div id="errBox" class="muted" style="color:var(--red); margin-top:8px;"></div>
      </div>
    </div>
  </div>

  <div class="card">
    <h2>Paired Devices (Individual Revocation)</h2>
    <div id="devicesList" class="muted">Loading paired devices...</div>
  </div>
</div>

<script>
let currentAttempt = 0;
let initialClaims = null;
let expiresAtMs = 0;
let currentUri = "";

async function startQr() {
  document.getElementById("errBox").textContent = "";
  const res = await fetch("/api/pair/start", { method: "POST" });
  const data = await res.json();
  if (!data.ok) {
    document.getElementById("errBox").textContent = data.error || "Unable to generate QR code.";
    document.getElementById("qrBox").innerHTML = "<span class='muted'>Unavailable</span>";
    return;
  }
  currentAttempt = data.attemptId;
  initialClaims = data.claimsCount;
  expiresAtMs = new Date(data.expiresAt).getTime();
  currentUri = data.uri;
  document.getElementById("qrBox").innerHTML = data.qrSvg;
  document.getElementById("checkCode").textContent = data.checkCode;
  document.getElementById("pcName").textContent = data.pcName;
  document.getElementById("pcId").textContent = data.pcId;
  document.getElementById("wssPort").textContent = data.port;
  document.getElementById("hosts").textContent = (data.addresses || []).join(", ");
  document.getElementById("fullFp").textContent = data.fingerprint;
  setBadge("pill-wait", "WAITING FOR SCAN (SINGLE-USE)");
}

function setBadge(cls, text) {
  const b = document.getElementById("statusBadge");
  b.className = "pill " + cls;
  b.textContent = text;
}

async function copyUri() {
  if (!currentUri) return;
  try { await navigator.clipboard.writeText(currentUri); alert("Copied pcconsole:// pairing URI"); }
  catch { prompt("Copy pairing URI:", currentUri); }
}

async function refreshDevices() {
  const res = await fetch("/api/devices");
  const data = await res.json();
  const root = document.getElementById("devicesList");
  const devs = data.devices || [];
  if (devs.length === 0) { root.textContent = "No devices paired yet."; return; }
  root.innerHTML = devs.map(d => `
    <div class="dev-row">
      <div>
        <div><strong>${escapeHtml(d.deviceName)}</strong> ${d.isRevoked ? "<span class='pill pill-err'>REVOKED</span>" : "<span class='pill pill-ok'>TRUSTED</span>"}</div>
        <div class="mono muted">${escapeHtml(d.deviceId)}</div>
      </div>
      ${d.isRevoked ? "" : `<button class="danger" onclick="revokeDevice('${escapeHtml(d.deviceId)}')">Revoke</button>`}
    </div>`).join("");
}

async function revokeDevice(id) {
  await fetch("/api/devices/revoke", { method: "POST", headers: {"Content-Type":"application/json"}, body: JSON.stringify({ deviceId: id }) });
  refreshDevices();
}

function escapeHtml(s) {
  return String(s).replace(/[&<>"']/g, c => ({'&':'&amp;','<':'&lt;','>':'&gt;','"':'&quot;',"'":'&#39;'}[c]));
}

setInterval(async () => {
  if (expiresAtMs > 0) {
    const rem = Math.max(0, Math.floor((expiresAtMs - Date.now()) / 1000));
    const m = String(Math.floor(rem / 60)).padStart(2, '0');
    const s = String(rem % 60).padStart(2, '0');
    document.getElementById("expiryLine").textContent = rem > 0 ? `Expires in: ${m}:${s}` : "Code expired — click Generate New QR Code.";
  }
  try {
    const res = await fetch("/api/pair/status");
    const st = await res.json();
    if (st.isLockedOut) {
      setBadge("pill-err", `LOCKED OUT (${st.lockoutSecondsRemaining}s)`);
    } else if (initialClaims !== null && st.claimsCount > initialClaims) {
      setBadge("pill-ok", "PAIRED SUCCESSFULLY");
      document.getElementById("qrBox").innerHTML = "<span style='color:#15803D;font-weight:700;'>Claimed — single-use code invalidated</span>";
      currentUri = "";
      initialClaims = st.claimsCount;
      refreshDevices();
    } else if (!st.hasActiveCode && currentAttempt > 0) {
      setBadge("pill-err", "EXPIRED / INACTIVE");
    }
  } catch {}
}, 1500);

startQr();
refreshDevices();
</script>
</body>
</html>
""";
    }

    public Task StopAsync(CancellationToken cancellationToken = default)
    {
        _cts?.Cancel();
        try { _listener?.Stop(); } catch { }
        _listener = null;
        return Task.CompletedTask;
    }

    public async ValueTask DisposeAsync()
    {
        await StopAsync();
        _cts?.Dispose();
    }
}
