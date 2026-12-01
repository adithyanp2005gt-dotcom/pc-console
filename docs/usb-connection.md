# PC Console — USB Connectivity Guide (ADB Reverse Port Forwarding)

## 1. Overview

Connecting the Android smartphone to the Windows PC over a physical USB cable provides near-zero latency (< 1ms), high throughput, and maximum connection reliability. It functions entirely without an active internet connection, Wi-Fi network, or local router.

The connection operates via **ADB (Android Debug Bridge) reverse port forwarding**, mapping port `48920` on the Android device loopback interface (`127.0.0.1:48920`) directly to the Windows Agent WebSocket server (`localhost:48920`).

---

## 2. Architecture & Data Flow

```
┌──────────────────────────────────────────────┐
│                Android Device                │
│                                              │
│  [PC Console App]                            │
│         │                                    │
│         ▼ wss://127.0.0.1:48920/ (Pinned)    │
│  [Android Linux Kernel Loopback]             │
│         │                                    │
│         ▼ (adb daemon / adbd)                │
└─────────┼────────────────────────────────────┘
          │ (USB Data Cable)
┌─────────┼────────────────────────────────────┐
│         ▼                                    │
│  [Windows Host ADB Server]                   │
│         │                                    │
│         ▼ Reverse Forward: tcp:48920 -> usb  │
│  [PC Console Windows Agent (.NET 8)]         │
│  (Dedicated 127.0.0.1 WSS Loopback Listener) │
│                                              │
│               Windows PC                     │
└──────────────────────────────────────────────┘
```

---

## 3. Step-by-Step Setup

### Step 1: Enable Developer Options on Android
1. Open the **Settings** app on your Android device.
2. Scroll to **About phone** (or **About device**).
3. Find **Build number** (often under *Software information*).
4. Tap **Build number** rapidly **7 times** until you see the message: *"You are now a developer!"*.

### Step 2: Enable USB Debugging
1. Go back to main **Settings** > **System** (or **Additional settings**).
2. Tap **Developer options**.
3. Scroll down to the **Debugging** section.
4. Toggle **USB debugging** to **ON**.
5. Tap **OK** on the warning dialog.

### Step 3: Connect USB Cable & Authorize Host PC
1. Connect your phone to your Windows PC using a high-quality USB data cable (ensure the cable supports data transfer, not charge-only).
2. Unlock your phone.
3. When prompted on your phone screen with **"Allow USB debugging?"**:
   - Check **"Always allow from this computer"**.
   - Tap **Allow**.

### Step 4: Windows Agent Automatic Configuration
The Windows PC Console Agent continuously monitors USB connections:
- It locates `adb.exe` automatically on the Windows host.
- When an authorized Android phone is connected, it automatically executes:
  ```powershell
  adb reverse tcp:48920 tcp:48920
  ```
- The phone's PC Console app will immediately detect `USB_DETECTED` and allow tapping **"CONNECT OVER USB"**.

---

## 4. Windows ADB & Driver Requirements

### 1. ADB Installation
The PC Console Windows Agent searches for `adb.exe` in the following locations:
1. `ADB_PATH` environment variable override (if configured).
2. `%ANDROID_HOME%\platform-tools\adb.exe` or `%ANDROID_SDK_ROOT%\platform-tools\adb.exe`.
3. `%LOCALAPPDATA%\Android\Sdk\platform-tools\adb.exe`.
4. `%ProgramFiles%\Android\platform-tools\adb.exe`.
5. Any directory listed in the system `PATH` environment variable.

If you do not have Android Studio installed, install the standalone **Android SDK Platform-Tools**:
- Download from Google: [developer.android.com/tools/releases/platform-tools](https://developer.android.com/tools/releases/platform-tools).
- Extract to `C:\platform-tools\` and add `C:\platform-tools` to your system `PATH`.

### 2. Windows USB Drivers
Windows requires OEM USB drivers to communicate with Android devices via ADB:
- **Google Pixel:** Automatically installed via Windows Update or downloadable via SDK Manager (*Google USB Driver*).
- **Samsung:** Samsung Android USB Driver for Windows.
- **Xiaomi / Redmi:** Mi PC Suite / Xiaomi USB drivers.
- **OnePlus / Motorola / Sony:** Respective OEM USB driver packages.

Verify driver installation in Windows **Device Manager**:
- Under *Universal Serial Bus devices* or *Android Device*, look for **Android Composite ADB Interface** without exclamation marks.

---

## 5. Manual CLI Verification

To verify the USB link manually in PowerShell or Command Prompt:

```powershell
# 1. Verify ADB detects your device
adb devices -l
# Expected output:
# List of devices attached
# <serial>    device product:<name> model:<model>

# 2. Establish reverse port forwarding
adb reverse tcp:48920 tcp:48920

# 3. List active reverse forwards
adb reverse --list
# Expected output:
# (reverse) tcp:48920 tcp:48920

# 4. Remove forward when done
adb reverse --remove tcp:48920
```

---

## 6. Connection States & Diagnostics

The Android application implements a robust state machine covering USB diagnostics:

| State | Badge Color | Meaning & Required Action |
|:---|:---|:---|
| `DISCONNECTED` | Gray / Red | No active connection. Cable unplugged or disconnected by user. |
| `USB_DETECTED` | Cyan / Accent | USB cable physically detected. Ready to connect. |
| `DEVICE_UNAUTHORIZED` | Amber | Phone is connected, but USB debugging is disabled or unauthorized. Unlock phone and tap "Allow USB debugging". |
| `ADB_UNAVAILABLE` | Amber | ADB executable was not found on Windows, or connection to `127.0.0.1:48920` was refused. Ensure Agent is running. |
| `FORWARDING` | Amber | Establishing ADB reverse port tunnel `tcp:48920`. |
| `CONNECTING` | Amber | WebSocket handshake in progress on `ws://127.0.0.1:48920/`. |
| `AUTHENTICATING` | Amber | Challenge-response authentication (HMAC-SHA256) verifying session token. |
| `CONNECTED` | Green | Online. Real-time telemetry streaming and PC management commands active. |
| `CONNECTION_FAILED` | Red | Connection refused or timed out. Check diagnostics banner for details. |

---

## 7. Security Architecture

1. **Tunnel vs. Authentication:**
   - The ADB reverse tunnel is treated strictly as an encrypted transport pipe, **not as proof of identity**.
   - Connecting over USB **does not bypass** device pairing or cryptographic authentication.
2. **Cryptographic Authentication:**
   - Even when connected through `127.0.0.1:48920`, the Android app must present a valid session token issued during the 6-digit PIN pairing exchange.
   - Unauthorized WebSocket packets are rejected with `AUTHENTICATION_FAILED` or `COMMAND_REJECTED`.
3. **No Arbitrary Shell Execution:**
   - The Windows Agent never executes raw command strings received from the network or ADB.
   - All ADB calls use sanitized `ProcessStartInfo.ArgumentList` with fixed argument parameters and hard timeouts.
