# PC Console

[![.NET 8](https://img.shields.io/badge/.NET-8.0-blue.svg)](https://dotnet.microsoft.com/)
[![Android 35](https://img.shields.io/badge/Android-API%2035-brightgreen.svg)](https://developer.android.com/)
[![Kotlin](https://img.shields.io/badge/Kotlin-2.0.21-purple.svg)](https://kotlinlang.org/)
[![Compose](https://img.shields.io/badge/Jetpack%20Compose-Material%203-teal.svg)](https://developer.android.com/jetpack/compose)

> **Transform your Android smartphone into an encrypted, real-time Windows PC hardware telemetry, process, and system management console over USB and Wi-Fi.**

---

## ⚠️ Project Scope Notice

**PC Console is NOT a mobile gaming controller.**
- Virtual joysticks, touch-based gamepads, and game input injection are strictly prohibited in this codebase.
- Built exclusively for **hardware sensor monitoring, live telemetry visualization, secure remote system administration, and process management**.

---

## 📦 Quick Install (End Users — No .NET SDK Required)

### 1. Windows PC Agent
Download from **Releases** (or build using [`windows/build-release.ps1`](windows/build-release.ps1)):
- **`PCConsoleSetup-v1.0.1.exe`** (Installer wizard: adds Start Menu/Desktop shortcuts including `Full Sensors - Admin`, optional auto-start on login, and uninstaller), **or**
- **`PCConsole.Agent.exe`** (Standalone self-contained Windows x64 `.exe` — double-click and run immediately).

On first launch:
1. Approve Windows Defender Firewall if prompted for **Private networks** (needed only for Wi-Fi LAN connections on port `48920`).
2. `PCConsole.Agent.exe` automatically opens the local QR Pairing Portal at `http://127.0.0.1:48921/`.
3. **Full Hardware Telemetry (CPU Power, MSR Clocks, Laptop/EC Fan RPMs):** Standard non-admin runs already read CPU Temperature (ACPI thermal zones), Base Clock, Active Clock, GPU telemetry, RAM, Storage, and Network. To unlock **CPU Package Power (W)** and **Laptop/ASUS EC Fan RPMs**, install the signed **PawnIO** driver (`winget install --exact --id namazso.PawnIO`) and launch **`PC Console Agent (Full Sensors - Admin)`** (or pass `--elevated`).
4. **Optional USB Mode:** If you have Android SDK `platform-tools` (`adb.exe`) installed or placed next to `PCConsole.Agent.exe` (`platform-tools/adb.exe`), plug in your phone via USB with USB Debugging enabled for zero-Wi-Fi WSS over ADB reverse.

### 2. Android App
Install the APK (`app-debug.apk` / Release APK) on Android 8.0+ (API 26+):
1. Open **Settings -> Scan QR Code** and scan the QR code shown at `http://127.0.0.1:48921/`.
2. Verify the displayed **`AB12 CD34`** certificate check code matches your PC and tap **Pair**.
3. Switch freely between **Wi-Fi / LAN** (`wss://<pc-ip>:48920`) and **USB Link** (`wss://127.0.0.1:48920` via ADB reverse).

---

## 🔒 Security Architecture

- **TLS-Only (`WSS`):** Cleartext `ws://` connections are strictly rejected on both Windows and Android.
- **Certificate Pinning:** Android pins the PC's leaf X.509 certificate SHA-256 fingerprint (`AB12 CD34` check code) via QR pairing, explicit manual check-code confirmation, or ADB-verified `UsbKeyProvider` (`android.permission.DUMP`-restricted).
- **Single-Use QR Pairing:** Cryptographically random 5-minute single-use pairing code with 5-attempt lockout, delivering a 256-bit per-device secret encrypted with AES-256-GCM.
- **Per-Device Authentication & Revocation:** Replay-protected HMAC-SHA256 authentication (`deviceId:timestamp:nonce`), DPAPI storage on Windows, Android Keystore hardware encryption on Android, and individual device revocation.
- **Phone Unlock Research Design:** Architecture specification for OS-level biometric Windows unlock (`Credential Provider V2` + `LSA`) is documented in [`docs/phone-unlock-architecture.md`](docs/phone-unlock-architecture.md).

---

## 🏛️ Monorepo Structure

```text
pc-console/
├── android/
│   └── PCConsole/               # Kotlin + Jetpack Compose Android app (CameraX + ML Kit QR, OkHttp WSS, Room)
├── windows/
│   ├── PCConsole.sln            # .NET 8 Solution
│   ├── PCConsole.Core/          # Protocol contracts, QR URI, DPAPI & SQLite storage, network filtering
│   ├── PCConsole.Hardware/      # LibreHardwareMonitorLib, process & power/audio/app launcher services
│   ├── PCConsole.Agent/         # Dual-listener WSS agent, ADB manager, local QR pairing UI, mDNS
│   ├── PCConsole.Tests/         # xUnit security, protocol, pairing, and hardware tests
│   ├── installer/PCConsole.iss  # Inno Setup 6 Windows installer script
│   ├── build-release.ps1        # Builds portable PCConsole.Agent.exe & PCConsoleSetup.exe
│   └── Install-PCConsoleAgent.bat
├── shared/
│   └── protocol/                # JSON schemas & protocol specifications
├── docs/                        # Architecture, security, USB/Wi-Fi, and phone-unlock specifications
└── README.md
```

---

## 🛠️ Build From Source

### Windows (.NET 8 SDK)
```powershell
cd windows
dotnet test PCConsole.sln
.\build-release.ps1
```
- Portable self-contained output: `windows/dist/portable/PCConsole.Agent.exe`
- Windows installer output (when Inno Setup 6 is installed): `windows/dist/installer/PCConsoleSetup-v1.0.1.exe`

### Android (JDK 17/21 + Android SDK API 35)
```powershell
cd android/PCConsole
.\gradlew.bat testDebugUnitTest assembleDebug
```
- APK output: `android/PCConsole/app/build/outputs/apk/debug/app-debug.apk`
