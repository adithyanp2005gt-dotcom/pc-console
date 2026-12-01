using Microsoft.Extensions.Logging;
using PCConsole.Core.Connectivity;
using PCConsole.Core.Interfaces;
using PCConsole.Core.Security;
using QRCoder;

namespace PCConsole.Agent.Pairing;

public sealed record QrPairingSessionView(
    long AttemptId,
    string PcId,
    string PcName,
    string Fingerprint,
    string CheckCode,
    int Port,
    IReadOnlyList<string> Addresses,
    string Uri,
    string QrSvg,
    DateTimeOffset ExpiresAt,
    int ClaimsCount,
    bool HasActiveCode,
    bool IsLockedOut,
    int LockoutSecondsRemaining
);

public class QrPairingService
{
    private readonly ILogger<QrPairingService> _logger;
    private readonly IPairingManager _pairingManager;
    private readonly ICertificateManager _certificateManager;
    private readonly Func<IReadOnlyList<string>> _addressProvider;
    private readonly object _lock = new();

    private QrPairingSessionView? _currentView;

    public QrPairingService(
        ILogger<QrPairingService> logger,
        IPairingManager pairingManager,
        ICertificateManager certificateManager,
        Func<IReadOnlyList<string>>? addressProvider = null)
    {
        _logger = logger;
        _pairingManager = pairingManager;
        _certificateManager = certificateManager;
        _addressProvider = addressProvider ?? NetworkAddressResolver.GetUsablePrivateIPv4Addresses;
    }

    public QrPairingSessionView StartSession(int wssLanPort)
    {
        var addresses = _addressProvider();
        if (addresses.Count == 0)
        {
            throw new InvalidOperationException("No active Ethernet or Wi-Fi private IPv4 network address found for LAN QR pairing.");
        }

        string pcId = _certificateManager.GetOrCreatePcId();
        string pcName = Environment.MachineName;
        string fingerprint = _certificateManager.GetSha256Fingerprint();
        string checkCode = CertificateFingerprint.FormatCheckCode(fingerprint);

        var codeInfo = _pairingManager.GenerateQrPairingCode();
        string uri = QrPairingUri.Build(
            pcId: pcId,
            pcName: pcName,
            fingerprint: fingerprint,
            port: wssLanPort,
            addresses: addresses,
            oneTimeCode: codeInfo.OneTimeCode,
            expiresAt: codeInfo.ExpiresAt);

        string svg = GenerateSvg(uri);
        var status = _pairingManager.GetQrPairingStatus();

        var view = new QrPairingSessionView(
            AttemptId: codeInfo.AttemptId,
            PcId: pcId,
            PcName: pcName,
            Fingerprint: fingerprint,
            CheckCode: checkCode,
            Port: wssLanPort,
            Addresses: addresses,
            Uri: uri,
            QrSvg: svg,
            ExpiresAt: codeInfo.ExpiresAt,
            ClaimsCount: status.ClaimsCount,
            HasActiveCode: status.HasActiveCode,
            IsLockedOut: status.IsLockedOut,
            LockoutSecondsRemaining: status.LockoutSecondsRemaining
        );

        lock (_lock)
        {
            _currentView = view;
        }

        // Security: Never log the pairing code or full QR URI.
        _logger.LogInformation(
            "Prepared QR pairing session #{AttemptId} for {PcName} (CheckCode: {CheckCode}, Port: {Port}, Interfaces: {Count}).",
            codeInfo.AttemptId, pcName, checkCode, wssLanPort, addresses.Count);

        return view;
    }

    public QrPairingSessionView? GetCurrentView()
    {
        var status = _pairingManager.GetQrPairingStatus();
        lock (_lock)
        {
            if (_currentView == null) return null;

            bool activeForCurrentAttempt = status.HasActiveCode && status.AttemptId == _currentView.AttemptId;
            return _currentView with
            {
                Uri = activeForCurrentAttempt ? _currentView.Uri : string.Empty,
                QrSvg = activeForCurrentAttempt ? _currentView.QrSvg : string.Empty,
                ClaimsCount = status.ClaimsCount,
                HasActiveCode = activeForCurrentAttempt,
                IsLockedOut = status.IsLockedOut,
                LockoutSecondsRemaining = status.LockoutSecondsRemaining
            };
        }
    }

    public void CancelSession(long attemptId)
    {
        _pairingManager.CancelQrPairingCode(attemptId);
        lock (_lock)
        {
            if (_currentView?.AttemptId == attemptId)
            {
                _currentView = _currentView with
                {
                    HasActiveCode = false,
                    Uri = string.Empty,
                    QrSvg = string.Empty
                };
            }
        }
    }

    public QrPairingStatusInfo GetStatus() => _pairingManager.GetQrPairingStatus();

    public static string GenerateSvg(string payload)
    {
        using var generator = new QRCodeGenerator();
        using var data = generator.CreateQrCode(payload, QRCodeGenerator.ECCLevel.M);
        return new SvgQRCode(data).GetGraphic(10, "#000000", "#FFFFFF", drawQuietZones: true);
    }

    public static string GenerateAscii(string payload)
    {
        using var generator = new QRCodeGenerator();
        using var data = generator.CreateQrCode(payload, QRCodeGenerator.ECCLevel.M);
        return new AsciiQRCode(data).GetGraphic(1, "##", "  ");
    }
}
