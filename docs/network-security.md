# Network Security & Windows Firewall Configuration

## Overview

PC Console implements defense-in-depth network security across transport encryption, certificate pinning, access control, and host firewall configuration.

---

## 1. Windows Firewall Configuration

The PC Console Agent communicates over two network ports:
1. **TCP Port 48920**: WebSocket / WSS console server.
2. **UDP Port 5353**: Multicast DNS (mDNS) advertisement.

### Recommended Firewall Rules

Open an elevated PowerShell prompt (Run as Administrator) to add explicit inbound firewall rules for private networks:

```powershell
# 1. Allow TCP 48920 for PC Console WSS Server (Private Networks Only)
New-NetFirewallRule -Name "PCConsole_WSS_In" `
    -DisplayName "PC Console Agent Server (TCP 48920)" `
    -Description "Allows incoming authenticated TLS WebSocket connections from Android PC Console app." `
    -Direction Inbound `
    -Action Allow `
    -Protocol TCP `
    -LocalPort 48920 `
    -Profile Private `
    -Enabled True

# 2. Allow UDP 5353 for mDNS Service Discovery (Private Networks Only)
New-NetFirewallRule -Name "PCConsole_mDNS_In" `
    -DisplayName "PC Console Agent mDNS Discovery (UDP 5353)" `
    -Description "Allows multicast DNS queries for automatic PC Console discovery on local network." `
    -Direction Inbound `
    -Action Allow `
    -Protocol UDP `
    -LocalPort 5353 `
    -Profile Private `
    -Enabled True
```

### Removing Firewall Rules (Uninstallation)
```powershell
Remove-NetFirewallRule -Name "PCConsole_WSS_In"
Remove-NetFirewallRule -Name "PCConsole_mDNS_In"
```

---

## 2. Network Profile Recommendation: Private vs. Public

> [!IMPORTANT]
> The PC Console firewall rules MUST only be bound to the **Private** network profile.
> Never open port 48920 on **Public** networks (e.g. coffee shops, airports, hotels).

### Verifying Network Profile in Windows
Run in PowerShell:
```powershell
Get-NetConnectionProfile
```
If your home or office network is listed as `NetworkCategory: Public`, change it to `Private`:
```powershell
Set-NetConnectionProfile -InterfaceAlias "Wi-Fi" -NetworkCategory Private
```

---

## 3. Cryptographic Certificate Security

### RSA-2048 & SHA-256
The server certificate uses RSA 2048-bit key length and SHA-256 signature algorithm. Self-signed certificates are generated dynamically per host.

### Private Key Protection via Windows DPAPI
The server certificate's private key is **never stored unencrypted** on disk.
- Exported as PKCS#12 (PFX) byte stream.
- Encrypted using Windows Data Protection API (`ProtectedData.Protect` with `DataProtectionScope.CurrentUser`).
- Stored at `%LocalAppData%\PCConsole\pc_console_cert.dat`.
- Decryption is only possible by processes running under the same Windows user account.

### Strict Certificate Pinning on Android
Android prevents Man-in-the-Middle (MitM) attacks through `FingerprintTrustManager`:
- The client pins the server's leaf certificate SHA-256 fingerprint.
- The pinning is checked during the TLS handshake before any HTTP or WebSocket data is sent.
- Trust-all managers and validation bypasses are strictly prohibited.

---

## 4. Authentication & Rate-Limiting Defenses

Even if an unauthorized device accesses port 48920 over the local network:

1. **Authentication Requirement**:
   - All management commands (power, volume, brightness, processes, app launcher) require an active, authenticated session token.
   - Unauthenticated messages are immediately rejected with `UNAUTHORIZED_MESSAGE_REJECTED`.

2. **One-Time Pairing PIN**:
   - Generated with `RandomNumberGenerator` (cryptographically secure).
   - Valid for 60 seconds.
   - Max 5 failed attempts before lockout.
   - Single-use: automatically invalidated upon successful pairing or expiration.

3. **HMAC-SHA256 Challenge-Response**:
   - Permanent device secrets are never sent across the network.
   - Proof calculation:
     $$\text{Proof} = \text{HMAC-SHA256}(\text{DerivedSecret}, \text{DeviceId} \mathbin{\Vert} \text{ChallengeNonce})$$

---

## 5. Transport Security Comparison

| Feature | USB Mode (ADB Reverse) | Wi-Fi / LAN Mode (WSS) |
| :--- | :--- | :--- |
| **Transport** | `wss://127.0.0.1:48920/` -> isolated loopback TLS listener | `wss://<PC-IP>:48920/` |
| **Physical Isolation** | High (Physical USB cable + `127.0.0.1` loopback listener) | Medium (Private-network firewall + TLS) |
| **Encryption** | Mandatory TLS 1.3 / 1.2 + `DUMP` pin sync / check code | Mandatory TLS 1.3 / 1.2 with Certificate Pinning |
| **Authentication** | Per-device HMAC-SHA256 secret (Keystore / DPAPI) | Per-device HMAC-SHA256 secret (Keystore / DPAPI) |
| **Onboarding / Discovery** | ADB Reverse + `UsbKeyProvider` pin sync | QR Pairing (`pcconsole://pair#...`) + optional mDNS |
| **Latency** | < 1 ms | 2 – 10 ms |
| **Internet Required** | No | No (Local private subnet only) |
