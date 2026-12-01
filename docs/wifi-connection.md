# Wi-Fi Connection & Automatic PC Discovery

## Overview

The PC Console architecture provides secure wireless communication between the Android console application and the Windows PC Console Agent. This replaces direct cable-dependent workflows while maintaining end-to-end cryptographic security, zero-configuration local discovery, and strict certificate pinning.

```
+----------------------------+                     +----------------------------+
|        Android App         |                     |     Windows .NET 8 Agent   |
|                            |                     |                            |
| 1. NsdManager (mDNS)       |  _pcconsole._tcp    | 1. Makaretu Multicast DNS  |
|    Discovery Scan -------->|-------------------->|    Advertises:             |
|                            |                     |    - Hostname, Port 48920  |
|                            |<--------------------|    - Protocol version 1.0  |
|    Resolves IP & Cert FP   |   (TXT Record)      |    - SHA-256 Fingerprint   |
|                            |                     |                            |
| 2. WSS Connection          |  TLS 1.2 / TLS 1.3  | 2. Dual TcpListener Stream |
|    wss://<PC-IP>:48920/    |-------------------->|    Wraps in SslStream      |
|    Pins Server Fingerprint |                     |    using self-signed cert  |
|                            |                     |                            |
| 3. Cryptographic Auth      |  HMAC-SHA256 Nonce  | 3. Authentication Manager  |
|    Challenge/Response ---->|<------------------->|    Session Token Issued    |
|                            |                     |                            |
| 4. Real-time Telemetry     |  Bi-directional WS  | 4. Telemetry Broadcast     |
|    and PC Controls <------>|<------------------->|    Hardware & Processes    |
+----------------------------+                     +----------------------------+
```

---

## 1. Automatic PC Discovery (mDNS / Zeroconf)

### Service Specification
- **Service Type**: `_pcconsole._tcp` (or `_pcconsole._tcp.local.`)
- **Port**: `48920`
- **Instance Name**: `PCConsole-<MachineName>`
- **TXT Record Attributes**:
  - `version`: Protocol version (e.g. `1.0`)
  - `tls`: Whether TLS is enabled (`true`)
  - `fingerprint`: Full SHA-256 fingerprint of the PC's server certificate (`XX:XX:XX:...:XX`)
  - `host`: NetBIOS / DNS Machine Name

### Windows Advertisement Implementation
The Windows Agent utilizes `Makaretu.Dns.Multicast` to advertise the service profile over multicast UDP (port 5353) across all active non-loopback network adapters.
- Advertisements start automatically when the `PCConsoleAgent` background worker starts.
- Advertisements are cleanly unadvertised and multicast sockets disposed when the service stops.
- Sensitive credentials or secrets are **never** broadcast over mDNS.

### Android Discovery Implementation
Android discovers agents via the native platform `android.net.nsd.NsdManager`:
- The user taps **"DISCOVER PCS"** in Settings.
- When an `_pcconsole._tcp.` service is detected, `NsdManager.resolveService()` resolves the IP address, port, and TXT record attributes.
- Discovered PCs are displayed with their hostname, IP, port, TLS security status, and fingerprint badge.
- Automatic battery-conserving timeout stops scanning after 15 seconds.

---

## 2. Secure Wi-Fi Communication (TLS / WSS)

### Endpoint
```
wss://<PC-IP>:48920/
```

### Self-Signed Server Certificate Generation
On first launch, `CertificateManager` generates an X.509 server certificate:
- **Algorithm**: RSA 2048-bit key
- **Signature Hash**: SHA-256 (`RSASignaturePadding.Pkcs1`)
- **Validity**: 5 years
- **Subject**: `CN=PCConsoleAgent, OU=<MachineName>, O=PC Console`
- **Subject Alternative Names (SAN)**:
  - DNS: `localhost`, `<MachineName>`
  - IP: `127.0.0.1`, `::1`, and all active local IPv4 / IPv6 network interface addresses.
- **Enhanced Key Usage (EKU)**: Server Authentication (`1.3.6.1.5.5.7.3.1`)
- **Key Usage**: Digital Signature, Key Encipherment
- **Storage**: The certificate and private key are exported as PKCS#12 (PFX), encrypted using Windows **DPAPI** (`DataProtectionScope.CurrentUser`), and persisted at `%LocalAppData%\PCConsole\pc_console_cert.dat`.

### Certificate Pinning & Trust Architecture
1. **Zero Trust Default**: Android **never** uses a trust-all `X509TrustManager` and never disables SSL certificate validation.
2. **Fingerprint Verification**: `FingerprintTrustManager` extracts the server's leaf certificate and computes its SHA-256 fingerprint:
   $$\text{Fingerprint} = \text{Hex}(\text{SHA-256}(\text{Certificate.RawBytes}))$$
3. **Pinning**: During connection, `FingerprintTrustManager` verifies that the computed fingerprint matches the expected pinned fingerprint:
   - For discovered PCs: Matches the fingerprint advertised in the signed TXT record.
   - For paired PCs: Matches the pinned fingerprint saved in `TrustedPcStorage`.
   - If a mismatch occurs (e.g. man-in-the-middle proxy or spoofed IP), the handshake is aborted immediately with `CertificateException`.
4. **Renewal & IP Changes**: When a PC's IP address changes via DHCP, the Android app updates the stored IP for the matching certificate fingerprint automatically.

---

## 3. Fallback to Manual IP Entry

If local network router isolation or mDNS filtering prevents Zeroconf discovery:
1. Navigate to Android **Settings > PC Connection Interface**.
2. Select **Wi-Fi / LAN**.
3. Under **Manual Connection (Fallback)**, enter the PC's IP address (e.g. `192.168.1.150`) and port `48920`.
4. Tap **CONNECT TO PC**.
5. During the initial pairing handshake, verify the certificate fingerprint displayed on the phone against the PC console log before confirming the 6-digit PIN.

---

## 4. Reconnection Strategy & Exponential Backoff

To handle router reboots, temporary packet loss, and Wi-Fi handoffs:
- When a connection drops unexpectedly (and not by explicit user disconnect), `ConnectionManager` initiates exponential backoff:
  $$T_{\text{delay}} = \min(1000 \times 2^{\text{attempt} - 1},\, 30000)\,\text{ms}$$
- Attempt sequence: 1s, 2s, 4s, 8s, 16s, 30s.
- When connection succeeds, backoff attempt counter resets to 0.
- **Transport Priority**: If an authorized USB cable connection is detected while attempting Wi-Fi reconnection, the manager prioritizes USB and switches seamlessly to low-latency USB mode (`ws://127.0.0.1:48920/`).

---

## 5. Troubleshooting Common Issues

| Issue | Cause | Solution |
| :--- | :--- | :--- |
| **PC Not Discovered** | mDNS blocked by Windows Firewall | Run `netsh advfirewall` command to allow UDP port 5353 (see [network-security.md](file:///d:/pc%20console/docs/network-security.md)). |
| **PC Not Discovered** | Router AP isolation enabled | Disable "Client Isolation" or "AP Isolation" in Wi-Fi router settings. |
| **TLS Pinning Failure** | Certificate was regenerated on PC | Remove the PC from "Saved Trusted PCs" in Android Settings and re-pair. |
| **Connection Refused** | Agent not running | Start `PCConsoleAgent` Windows service or console app. |
| **Connection Timeout** | Windows network set to "Public" | Change network profile from Public to **Private** in Windows Network Settings. |
