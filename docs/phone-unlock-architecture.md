# PC Console — Phone Unlock Architecture & Investigation Report

> **Document Status:** Research & Architecture Design Only (No runtime files, Windows login configuration, Credential Providers, or LSA packages were modified or registered.)
> **Target Repository:** `D:\pc console\`
> **Baseline Architecture Preserved:** Kotlin + Jetpack Compose (`minSdk 26`, `targetSdk 35`), .NET 8 Worker Service (`PCConsole.Agent`), Android Keystore, Windows DPAPI, pinned TLS (`WSS`), QR pairing, and per-device HMAC-SHA256 authentication.

---

## Executive Summary & Core Feasibility Verdict

Unlocking a locked Windows 10/11 PC using an Android phone's screen-lock authentication (`Fingerprint`, `Face`, `PIN`, `Pattern`, `Password`) **cannot be performed safely or legitimately by the existing `.NET 8` user-mode agent alone**:

1. **Windows Isolation Boundary (`WinSta0\Winlogon`):** Calling `LockWorkStation()` (already implemented in `WindowsPowerManager.cs`) transitions the console to the isolated `Winlogon` secure desktop (`LogonUI.exe`). User-mode `.NET` services and desktop agents cannot dismiss the lock screen or inject input into `LogonUI.exe`, and Microsoft deprecated the UWP **Companion Device Framework (CDF)** starting in Windows 10 v2004.
2. **Credential Provider vs. LSA Separation:** A **Windows Credential Provider (`ICredentialProvider` / `ICredentialProviderCredential2`)** renders the *"Unlock with PC Console"* tile on the lock screen, collects an assertion, and packages it—but a Credential Provider **cannot** grant authentication or create a Windows access token on its own. Authentication is evaluated exclusively inside **`lsass.exe`** via an **LSA Authentication Package (`LsaLogonUser` -> `LsaApLogonUserEx2`)**.
3. **Zero-Password-Storage Constraint & Windows 11 `RunAsPPL` Reality:**
   - Standard built-in LSA packages (`MSV1_0`, `Kerberos`) require a real Windows password, NT hash, or domain/Entra PKI certificate to unlock a local account. Storing the user's Windows password on disk (even encrypted with DPAPI) violates the non-negotiable requirement: *"Never store the Windows account password in plaintext or reversibly encrypted form."*
   - Therefore, true passwordless cryptographic phone-unlock verification on a local Windows 10/11 account requires **both** a native C++ **Credential Provider V2 COM DLL** (`LogonUI.exe`) **and** a native C++ **Custom LSA Authentication Package** (`lsass.exe`) that verifies the phone's Android Keystore **ECDSA P-256** challenge signature inside `lsass.exe` using Windows CNG (`BCryptVerifySignature`).
   - **Critical Deployment Constraint Observed on This Host:** Inspection of the target Windows 11 host (`Microsoft Windows 11 Home Single Language`, build `10.0.26300`, local account `ADITHYAN`) shows **`RunAsPPL = 0x2`** and **`RunAsPPLBoot = 0x2`** active under `HKLM\SYSTEM\CurrentControlSet\Control\Lsa`. When LSA Protection (`RunAsPPL`) is enabled, Windows Kernel Code Integrity **blocks any LSA authentication package DLL that is not digitally signed by Microsoft's official LSA attestation program** (`Event IDs 3033 / 3063`). Thus, a Custom LSA Authentication Package is **only deployable in two forms**:
     1. **Production / Hardened Windows 11:** Digitally attested/signed through Microsoft's LSA plug-in program, **or**
     2. **Controlled Lab / Hyper-V VM Testing:** Validated inside an isolated VM with snapshots (`RunAsPPL = 0` during engineering validation, keeping the main PC untouched until signed).

---

## 1. Complete Authentication Flow Diagram

### 1.1 Component Trust Boundaries

```mermaid
flowchart LR
    subgraph Android["Android Smartphone (minSdk 26 / targetSdk 35)"]
        UI["Compose Approval UI\n(Shows PC Name, CheckCode, Request ID)"]
        BIO["AndroidX BiometricPrompt\n(BIOMETRIC_STRONG | DEVICE_CREDENTIAL)"]
        KS["Android Keystore (TEE / StrongBox)\nECDSA P-256 Private Key (Auth-per-Use)"]
        WSS_C["OkHttp WSS Client\n(Pinned to PC Leaf Cert SHA-256)"]
        UI --> BIO --> KS --> WSS_C
    end

    subgraph WinUser["Windows Session / Service Host"]
        AGENT["PCConsole.Agent (.NET 8 Worker Service)\nWebSocketConsoleServer (WSS 48920)\nSession Monitor & Rate Limiter"]
    end

    subgraph WinSecure["WinSta0\\Winlogon & Protected LSA"]
        CP["PCConsoleCredentialProvider.dll (Native x64 C++)\nICredentialProvider + ICredentialProviderCredential2\n(Hosted inside LogonUI.exe as SYSTEM)"]
        PIPE["Named Pipe: \\\\.\\pipe\\PCConsoleUnlockIpc\nDACL: SYSTEM + Service SID + Locked User SID"]
        LSA["lsass.exe + PCConsoleAuthPkg.dll\n(LsaApLogonUserEx2 + CNG BCryptVerifySignature)"]
        LOGON["Winlogon.exe -> Unlocks Existing Session"]
        CP <--> PIPE
        CP -->|"LsaLogonUser(Unlock)"| LSA
        LSA -->|"STATUS_SUCCESS + LogonId/SID Match"| LOGON
    end

    WSS_C <==>|"TLS 1.2/1.3 WSS + Device HMAC Session"| AGENT
    AGENT <-->|"ACL-Protected Local Pipe (No Passwords)"| PIPE
```

### 1.2 End-to-End Unlock Sequence (`CPUS_UNLOCK_WORKSTATION`)

```mermaid
sequenceDiagram
    autonumber
    actor User
    participant Winlogon as LogonUI.exe / PCConsoleCredentialProvider
    participant Agent as PCConsole.Agent (.NET 8)
    participant Phone as Android App (WSS + Compose)
    participant Prompt as AndroidX BiometricPrompt + Keystore
    participant LSA as lsass.exe (PCConsoleAuthPkg)

    Note over Winlogon: PC is locked (CPUS_UNLOCK_WORKSTATION).<br/>Credential Provider reads locked User SID via ICredentialProviderUser::GetSid.
    User->>Winlogon: Selects "Unlock with PC Console" tile & clicks unlock command
    Winlogon->>Agent: Pipe RPC: RequestUnlockChallenge(userSid, consoleSessionId, targetDeviceId?)
    Agent->>Agent: Verify session locked, device paired & not revoked,<br/>rate limit check, generate 256-bit challengeId + nonce (TTL 45s)
    Agent-->>Winlogon: Returns challengeId + status "Waiting for phone confirmation"
    Agent->>Phone: WSS PUSH: UNLOCK_CHALLENGE_OFFER(challengeId, nonce, pcId, pcName, checkCode, userSid, sessionId, expiresAt)

    Phone->>Phone: Verify TLS cert pin & pcId match stored TrustedPc
    Phone->>User: Display Approval Modal ("Unlock ADITHYANP? Verify 4FDE 9AAD")
    User->>Phone: Taps "Approve & Authenticate"
    Phone->>Prompt: Signature.initSign(ecdsaP256Key) -> authenticate(PromptInfo, CryptoObject)
    User->>Prompt: Authenticates via Fingerprint / Face / PIN / Pattern / Password
    Prompt-->>Phone: Hardware TEE unlocks key for this single signature operation
    Phone->>Phone: Sign canonical transcript UTF8("PCCONSOLE-UNLOCK-V1|pcId|fp|userSid|sessionId|deviceId|challengeId|nonce|exp")
    Phone->>Agent: WSS: UNLOCK_ASSERTION(challengeId, deviceId, signatureBase64, publicKeyId)

    Agent->>Agent: Check challengeId active, not expired, not used (consume once),<br/>per-device auth valid, not revoked; forward to waiting CP request
    Agent->>Winlogon: Pipe RPC: UnlockAssertionReady(challengeId, userSid, sessionId, deviceId, canonicalPayload, signatureBytes)
    Winlogon->>Winlogon: Store assertion in CMyCredential -> call ICredentialProviderEvents::CredentialsChanged()
    Winlogon->>Winlogon: LogonUI calls GetSerialization() -> package (userSid, sessionId, deviceId, challenge, signature) for PCConsoleAuthPkg
    Winlogon->>LSA: LsaLogonUser(LogonType = Unlock, AuthPackage = PCConsoleAuthPkg)
    LSA->>LSA: Validate caller is Winlogon/LogonUI (SeTcbPrivilege),<br/>lookup trusted ECDSA public key bound to (userSid, deviceId) in ACL-protected store,<br/>verify challenge freshness/non-replay, BCryptVerifySignature(SHA-256), confirm User SID matches locked session
    LSA-->>Winlogon: STATUS_SUCCESS (Matched Session Token)
    Winlogon-->>User: Windows Desktop Unlocks (Password & Windows Hello remain untouched)
```

---

## 2. Android Implementation Architecture

### 2.1 Alignment with Existing Android Codebase

Inspecting the existing project under `d:\pc console\android\PCConsole\`:
- **`compileSdk = 35`**, **`targetSdk = 35`**, **`minSdk = 26`** (`app/build.gradle.kts`).
- **`MainActivity.kt`:** Currently extends `androidx.activity.ComponentActivity` (`line 14`). **Required design change in implementation stage:** AndroidX `BiometricPrompt` requires a `FragmentActivity` (or `AppCompatActivity`, which subclasses `FragmentActivity`) or `Fragment`; `MainActivity` must inherit from `androidx.fragment.app.FragmentActivity`.
- **Existing Keystore / Auth Layer:**
  - `SecureTokenStorage.kt` uses `AndroidKeyStore` AES-GCM (`pc_console_auth_key_v1`) to protect the 256-bit HMAC device secret.
  - `AuthenticationManager.kt` implements HMAC-SHA256 (`computeAuthSignature`) and AES-256-GCM pairing secret decryption.
  - `TrustedPcStorage.kt` persists verified `TrustedPc` metadata (`hostName`, `ipAddresses`, `port`, `certificateFingerprint`, `pcId`).
  - `WebSocketManager.kt` and `FingerprintTrustManager.kt` enforce TLS 1.2/1.3 `wss://` with strict leaf certificate SHA-256 pinning and `checkCode` (`AB12 CD34`) confirmation.

### 2.2 BiometricPrompt & Authenticator Matrix

Add dependency: `androidx.biometric:biometric:1.1.0` (stable) or `1.2.0-alpha05+`.

To satisfy both strong hardware key binding and support across **Fingerprint, Face recognition, Device PIN, Device pattern, and Device password**:

1. **Allowed Authenticators (`BiometricManager.Authenticators`):**
   - `BIOMETRIC_STRONG` (Class 3 strong biometrics: capacitive/ultrasonic/optical fingerprint sensors, 3D IR strong face unlock that passes Android CDD spoofing tests).
   - `DEVICE_CREDENTIAL` (System lock-screen UI for Device PIN, Pattern, and Password — completely isolated in Android SystemUI/LockSettings so the PC Console app **never** sees, reads, collects, or stores the user's PIN/pattern/password or biometric templates).
   - **Class 2 (`BIOMETRIC_WEAK`) Exclusion Note:** Android's 2D camera-based face recognition on many devices is classified as `BIOMETRIC_WEAK`. `BIOMETRIC_WEAK` **cannot** unlock an Android Keystore `CryptoObject`. When a device only has `BIOMETRIC_WEAK` face unlock, `BiometricPrompt` configured with `BIOMETRIC_STRONG | DEVICE_CREDENTIAL` will automatically route to Fingerprint (if enrolled) or Device PIN/Pattern/Password (`DEVICE_CREDENTIAL`), preserving hardware-backed cryptographic signing guarantees.

2. **Explicit User Approval Before System Prompt:**
   - Never trigger `BiometricPrompt` silently on background socket traffic without showing what is being unlocked.
   - When `UNLOCK_CHALLENGE_OFFER` arrives over an authenticated `WSS` connection, Android renders an explicit high-visibility prompt/sheet displaying:
     - **PC Hostname** (`ADITHYANP`) and **Check Code** (`4FDE 9AAD`, matched against the pinned TLS session fingerprint).
     - **Target Windows Account** (e.g., `ADITHYAN`).
     - **Challenge Expiry Countdown** (`<= 45s`).
     - Button **"APPROVE & AUTHENTICATE"** -> launches `BiometricPrompt.authenticate(promptInfo, cryptoObject)` and **"DENY"** -> sends explicit `UNLOCK_DENIED` so the Windows lock-screen tile clears immediately.

### 2.3 Android Keystore Auth-Bound ECDSA P-256 Signing Key

A **dedicated asymmetric signing key** (`pcconsole_unlock_ecdsa_v1_<pcId_or_device>`) separate from `pc_console_auth_key_v1` must be generated inside the Android Keystore (`KeyPairGenerator.getInstance(KeyProperties.KEY_ALGORITHM_EC, "AndroidKeyStore")`):

| KeyGenParameterSpec Property | Value / Setting | Security Purpose |
| :--- | :--- | :--- |
| **Algorithm & Curve** | `KEY_ALGORITHM_EC`, `ECGenParameterSpec("secp256r1")` (NIST P-256) | Asymmetric proof-of-possession; Windows stores only the **public key**, never a shared secret for OS unlock. |
| **Purposes** | `KeyProperties.PURPOSE_SIGN` | Restricts private key exclusively to signing (no decryption misuse). |
| **Digests** | `KeyProperties.DIGEST_SHA256` | Signature algorithm `"SHA256withECDSA"`. |
| **Hardware Backing** | Try `setIsStrongBoxBacked(true)` (API 28+) -> catch `StrongBoxUnavailableException` and fall back to TEE | Keeps private key non-exportable in dedicated HSM/TEE. |
| **User Authentication** | `setUserAuthenticationRequired(true)` | Hardware Keymaster/StrongBox refuses all `Signature.sign()` calls without OS-verified user auth. |
| **Per-Operation Auth (API 30+)** | `setUserAuthenticationParameters(0, AUTH_BIOMETRIC_STRONG or AUTH_DEVICE_CREDENTIAL)` | Timeout `0` enforces **per-operation cryptographic binding** (`CryptoObject` must be unlocked right before every single unlock signature). |
| **Per-Operation Auth (API 28–29)** | `setUserAuthenticationValidityDurationSeconds(-1)` | Enforces per-operation `CryptoObject` on Android 9–10 (`BIOMETRIC_STRONG` only; see Section 9 for `DEVICE_CREDENTIAL` caveat on API 26–29). |
| **Enrollment Invalidation** | `setInvalidatedByBiometricEnrollment(true)` (API 24+) | Adding a new fingerprint on the phone permanently invalidates the unlock key (`KeyPermanentlyInvalidatedException`), requiring re-enrollment on the PC. |
| **Unlocked Device Check** | `setUnlockedDeviceRequired(false)` or `true` | Careful: if user unlocks their phone *to open PC Console*, the phone is already unlocked; `setUnlockedDeviceRequired(true)` reinforces lock-screen policy cleanly. |

**ECDSA Signature Format Normalization:**
Android `"SHA256withECDSA"` emits an **ASN.1 DER-encoded** `SEQUENCE { INTEGER r, INTEGER s }` (`70–72` bytes). Windows CNG (`BCryptVerifySignature`) expects raw **IEEE P1363 `r || s`** (`64` bytes fixed, 32-byte big-endian `r` + 32-byte big-endian `s`). The protocol layer should explicitly standardize on **IEEE P1363 (`64` bytes Base64)** (normalized cleanly in Kotlin or `.NET` `ECDsa.VerifyData(..., DSASignatureFormat.Rfc3279DerSequence)` / `IeeeP1363FixedFieldConcatenation` before forwarding to LSA).

---

## 3. Windows Implementation Architecture

### 3.1 Windows Host Context & Existing Agent Inspection

Observed properties on target workstation (`D:\pc console\`):
- **OS:** `Microsoft Windows 11 Home Single Language`, version `10.0.26300`, 64-bit.
- **Account:** Local account `ADITHYAN`, SID `S-1-5-21-1889239740-1988720399-4111043994-1001`.
- **LSA State:** `RunAsPPL = 0x2`, `RunAsPPLBoot = 0x2`, `Authentication Packages = msv1_0`.
- **Current Agent (`PCConsole.Agent`):**
  - Worker Service hosted via `Microsoft.Extensions.Hosting.WindowsServices` (`ServiceName = "PCConsoleAgent"` in `Program.cs`), currently executed in console mode in Session 1.
  - `DpapiDeviceStorage.cs` & `CertificateManager.cs` store `paired_devices.dat`, `pc_console_cert.dat`, and `pc_identity.dat` under `%LOCALAPPDATA%\PCConsole\` protected with `DataProtectionScope.CurrentUser`.

### 3.2 Agent Execution Model During Lock Screen

| Execution Mode | Behavior on Lock (`Win+L` / `LockWorkStation()`) | Impact on Phone Unlock Architecture |
| :--- | :--- | :--- |
| **Interactive Session 1 Agent (`PCConsole.Agent.exe` under user)** | **Remains alive** while locked (`WinSta0\Winlogon` covers `WinSta0\Default`, Wi-Fi/WSS and `LocalApplicationData` DPAPI keys stay accessible). | Supports **Workstation Unlock (`CPUS_UNLOCK_WORKSTATION`)** for an already logged-in session without migrating existing user-profile DPAPI paths. |
| **Windows Service (`Session 0`, `LocalSystem`)** | Alive both while locked and after reboot before login (`CPUS_LOGON`). | Requires relocating `pc_console_cert.dat` & `paired_devices.dat` from `%LOCALAPPDATA%` (`CurrentUser`) to `%ProgramData%\PCConsole` with **`SYSTEM`/`Administrators`-only ACLs** + `DataProtectionScope.LocalMachine` (otherwise `LocalSystem` cannot decrypt user DPAPI blobs). |

**Design Rule:** For **Workstation Unlock** (`CPUS_UNLOCK_WORKSTATION`, Section 1 desire *"When my Windows PC is locked... unlocks the currently logged-in user session"*), `PCConsole.Agent` works in **either** mode, provided the Credential Provider (`LogonUI.exe` running as `NT AUTHORITY\SYSTEM`) and LSA (`lsass.exe` running as `NT AUTHORITY\SYSTEM`) store and verify trusted phone ECDSA public keys in a **system-protected, non-user-writable store** (`%ProgramData%\PCConsole\UnlockTrust\` or `HKLM\SOFTWARE\PCConsole\UnlockTrust` writable only by `SYSTEM` and `Administrators`).

> **Why Public Keys Must NOT Live Unprotected in User `%LOCALAPPDATA%`:** Any malware running under the standard user account could modify `%LOCALAPPDATA%` files and insert its own rogue ECDSA public key if LSA trusted user-writable files. Only `Administrators` (via UAC elevation during enrollment) / `SYSTEM` may add or revoke an unlock public key bound to a user SID!

### 3.3 Session Monitoring & Secure Named Pipe IPC

1. **Lock State Detection (`ISessionStateMonitor` in `PCConsole.Hardware`):**
   - Subscribe to `Microsoft.Win32.SystemEvents.SessionSwitch` (`SessionLock`, `SessionUnlock`) on a dedicated hidden message-pump thread (if console/interactive) **combined with** periodic polling via Win32 `WTSQuerySessionInformationW(WTS_CURRENT_SERVER_HANDLE, sessionId, WTSSessionInfoEx, ...)` (`SessionFlags == WTS_SESSIONSTATE_LOCK` on Win8+/10/11) and `WTSEnumerateSessions` / `WTSGetActiveConsoleSessionId()`.
   - Expose `IsWorkstationLocked`, `ActiveConsoleSessionId`, and `LockedUserSid` reliably even from Session 0 Windows Services.

2. **Named Pipe Channel (`\\.\pipe\PCConsoleUnlockIpc`):**
   - **Pipe Owner (Server):** Created inside `PCConsole.Agent` (or better, a dedicated **SYSTEM** pipe created by `PCConsoleCredentialProvider.dll` ONLY while `LogonUI.exe` is active on an interactive unlock prompt, OR a persistent ACL-hardened server in `PCConsoleAgent` when running as Windows Service).
   - **Recommended Pipe Topology:**
     - If `PCConsole.Agent` runs as `PCConsoleAgent` (`LocalSystem` Service): `PCConsole.Agent` hosts `\\.\pipe\PCConsoleUnlockIpc` with `PIPE_REJECT_REMOTE_CLIENTS` (`PIPE_TYPE_MESSAGE | PIPE_READMODE_MESSAGE`) and an explicit Windows `SECURITY_DESCRIPTOR` DACL granting `GENERIC_READ | GENERIC_WRITE` **strictly to `NT AUTHORITY\SYSTEM`** (`LogonUI.exe` / `lsass.exe`), denying `Everyone`, `NETWORK`, and `Authenticated Users`.
     - If `PCConsole.Agent` runs in user mode (`Session 1` as `ADITHYAN`): `PCConsoleCredentialProvider.dll` (hosted inside `LogonUI.exe` as `SYSTEM`) opens the pipe **only while the user tile is active**, sets a **DACL allowing only `NT AUTHORITY\SYSTEM` + the exact locked user SID `ADITHYAN`**, checks `GetNamedPipeClientProcessId` + `QueryFullProcessImageName` to verify the peer is the signed/expected `PCConsole.Agent.exe` path, and enforces strict `FILE_FLAG_FIRST_PIPE_INSTANCE` so no rogue process can squat on the pipe name (`CWE-421` pipe squatting defense)!
   - **No Passwords Cross the Pipe:** Only opaque `challengeId`, `userSid`, `sessionId`, `deviceId`, and the raw signed assertion bytes cross the pipe—never secrets or Windows passwords.

---

## 4. Credential Provider Requirements

To appear cleanly as a native sign-in option on the Windows 10/11 Lock Screen without altering normal password or Windows Hello tiles:

1. **Binary & COM Requirements:**
   - Must be a **native 64-bit (`x64`) C++ COM DLL** (e.g., `PCConsoleCredentialProvider.dll`), deployed in `%SystemRoot%\System32\PCConsoleCredentialProvider.dll` with zero external runtime DLL dependencies (static CRT `/MT` or `-static` on MinGW-w64) because `LogonUI.exe` runs in `WinSta0\Winlogon` as `SYSTEM`.
   - Implements `IClassFactory`, `DllGetClassObject`, `DllCanUnloadNow`, `DllRegisterServer`/`DllUnregisterServer`.
   - Registry entries (applied ONLY during implementation installation with UAC Administrator consent):
     - `HKLM\SOFTWARE\Microsoft\Windows\CurrentVersion\Authentication\Credential Providers\{CLSID}`
     - `HKLM\SOFTWARE\Classes\CLSID\{CLSID}\InprocServer32` (`ThreadingModel = "Both"` or `"Apartment"`).

2. **Required Interfaces:**
   - **`ICredentialProvider`:**
     - `SetUsageScenario(CREDENTIAL_PROVIDER_USAGE_SCENARIO cpus, DWORD dwFlags)`: Return `S_OK` **exclusively** for `CPUS_UNLOCK_WORKSTATION` (and optionally `CPUS_LOGON` only if running `PCConsoleAgent` as a Session 0 service). Return `E_NOTIMPL` for `CPUS_CREDUI` and `CPUS_CHANGE_PASSWORD`.
     - `SetUserArray(ICredentialProviderUserArray *users)`: Enumerate `ICredentialProviderUser` entries and retrieve the exact target user's **SID** via `GetSid(LPWSTR *sid)` (plus `CPUS` account name/provider state).
     - `Advise` / `UnAdvise`: Store `ICredentialProviderEvents *` + `UINT_PTR upAdviseContext` strictly to fire `CredentialsChanged(upAdviseContext)` when the signed phone assertion arrives from the IPC listener thread.
     - `GetCredentialCount` / `GetCredentialAt`: Expose 1 credential tile per paired user SID (`CPGSR` / `CREDENTIAL_PROVIDER_NO_DEFAULT` so standard Windows Hello / Password tiles remain the default active focus unless the user picks PC Console!).
   - **`ICredentialProviderCredential2`** (Mandatory for Windows 10/11 user-tile association):
     - `GetUserSid(LPWSTR *sid)`: Returns the exact SID string (`S-1-5-21-...`) matching the locked session user so *"Unlock with PC Console"* attaches inside that user's **Sign-in options** cleanly instead of showing a generic "Other user" tile.
     - `GetFieldDescriptorCount` / `GetFieldDescriptorAt`: Define tile icon (`CPFT_TILE_IMAGE`), label (`"Unlock with PC Console"`), dynamic status label (`"Tap below to challenge paired phone"` -> `"Waiting for phone approval..."` -> `"Verified, unlocking..."`), and command link (`CPFT_COMMAND_LINK`: `"Send Unlock Challenge"`).
     - `SetSelected` / `CommandLinkClicked`: When user selects the tile or clicks `"Send Unlock Challenge"`, initiates async Pipe request to `PCConsole.Agent` -> phone `BiometricPrompt`. Uses `ICredentialProviderCredentialEvents::SetFieldString` (via `ICredentialProviderCredentialEvents2` batching `BeginFieldUpdates`/`EndFieldUpdates` in Win8+) for smooth UI updates without screen flashing.
     - `GetSerialization`: Once `PCConsole.Agent` delivers the verified phone signature payload, packages a binary `PCCONSOLE_UNLOCK_LOGON_SUBMIT` buffer containing:
       - Header / Version / Auth Package Name (`"PCConsoleAuthPkg"`)
       - `UserSid` + `ConsoleSessionId`
       - `DeviceId` + `ChallengeId` + `Nonce` + `ExpiresAtUtcFileTime`
       - `PublicKeyId` + `Signature[64]` (`ECDSA P-256`)
       - Sets `*pcpgsr = CPGSR_RETURN_CREDENTIAL_FINISHED`, resolves target package ID via `LsaLookupAuthenticationPackage(hLsa, &"PCConsoleAuthPkg", &ulAuthPackage)`, returns `*pcpcs` -> `S_OK`.

---

## 5. LSA Authentication Requirements & Approach Comparison

### 5.1 Why a Credential Provider Alone Cannot Grant Authentication

By Windows security design:
- **`LogonUI.exe` is untrusted UI relative to token creation.** Its job stops once `GetSerialization()` returns a byte buffer and an authentication package ID (`CREDENTIAL_PROVIDER_CREDENTIAL_SERIALIZATION.ulAuthenticationPackage`).
- **`Winlogon.exe`** passes that serialized buffer directly to **`LsaLogonUser()`** inside **`lsass.exe` (Local Security Authority)**.
- **`lsass.exe`** routes `LogonUser` to the registered **LSA Authentication Package** matching `ulAuthenticationPackage`. Only an LSA Authentication Package (`LsaApLogonUserEx2`) executes inside `lsass.exe`'s TCB (`NT AUTHORITY\SYSTEM`), verifies the credential assertion against trusted authorities, validates security policy (`SeInteractiveLogonRight`, account disabled/locked-out checks, SID matching), calls **`LsaCreateLogonSession`**, constructs the Windows Access Token (`LSA_TOKEN_INFORMATION_V3`), and returns `STATUS_SUCCESS` to `Winlogon` so the locked session is unlocked.

### 5.2 Custom LSA Authentication Package (`PCConsoleAuthPkg.dll`) Validation Logic

Inside `lsass.exe` (`LsaApInitializePackage` + `LsaApLogonUserEx2`):
1. **Verify Caller & LogonType:**
   - Confirm `ClientRequest` originates from a trusted TCB caller (`Winlogon.exe`) and strictly require `LogonType == Unlock` (reject `Network`, `Batch`, `Service`, and optionally restrict `Interactive` until explicit enrollment/service support).
2. **Parse & Bound-Check `ProtocolSubmitBuffer`:**
   - Validate struct size, version, non-empty `DeviceId`, `ChallengeId`, `Nonce`, `64`-byte ECDSA P-256 signature, and target `UserSid`.
3. **Challenge Replay & Freshness Verification Inside `lsass.exe`:**
   - **Critical Defense:** Never blindly trust `PCConsole.Agent` telling LSA "yes, it unlocked." Inside `LsaApCallPackage` / `LsaApLogonUserEx2`:
     - Either LSA itself generated the random challenge (`LsaCallAuthenticationPackage` called by `PCConsoleCredentialProvider` before sending it over the pipe to `PCConsole.Agent` -> Android!), **or** LSA tracks consumed `ChallengeId` nonces in an in-memory replay ring inside `lsass.exe` with strict TTL enforcement (`<= 45s`).
     - **Preferred Strongest Design:** **LSA (`PCConsoleAuthPkg.dll`) generates the cryptographic unlock challenge** via `LsaCallAuthenticationPackage(CP_CREATE_CHALLENGE)` called directly by `PCConsoleCredentialProvider.dll`, caches `(challengeId, challengeBytes, userSid, sessionId, expiresAt)` inside `lsass.exe` RAM, hands only the challenge to the Credential Provider -> Pipe -> Agent -> Phone, and then verifies the signature directly against that cached challenge inside `LsaApLogonUserEx2`! That prevents even a compromised user-mode `PCConsole.Agent.exe` from forging or replaying challenges!
4. **Verify Device Public Key & Revocation Inside Protected Store:**
   - Read trusted device record `(DeviceId, EcdsaP256PublicKeySpki, BoundUserSid, IsRevoked)` from an **Administrator/SYSTEM-ACL-protected store** (`HKLM\SOFTWARE\PCConsole\UnlockDevices\<UserSid>\<DeviceId>` or `%ProgramData%\PCConsole\Trust\`).
   - Confirm `IsRevoked == false` and `BoundUserSid == requestedUserSid`.
5. **Cryptographic Verification (Windows CNG):**
   - `BCryptOpenAlgorithmProvider(&hAlg, BCRYPT_ECDSA_P256_ALGORITHM, ...)`
   - `BCryptImportKeyPair(..., BCRYPT_ECCPUBLIC_BLOB, ...)`
   - `BCryptHashData` (SHA-256 of canonical transcript) -> `BCryptVerifySignature` (`STATUS_SUCCESS`).
6. **Account Status & Token Construction:**
   - Query local SAM / LSA account status (`SamOpenUser` / `NetUserGetInfo` or `USER_ALL_INFORMATION`) to verify the local account exists, is **not disabled** (`USER_ACCOUNT_DISABLED`), and is **not locked out** (`USER_ACCOUNT_AUTO_LOCKED`).
   - Populate `LSA_TOKEN_INFORMATION_V3` (`User` SID, `Groups` including `Authenticated Users`, `Users`, local groups, `IntegrityLevel`, `PrimaryGroup`, `Owner`, `Privileges`) and allocate via `AllocateClientBuffer` / `LsaCreateLogonSession` so `Winlogon` verifies that the token's User SID matches the locked workstation owner and dismisses `LogonUI.exe`.

### 5.3 Comparison of Possible Windows Authentication Approaches

| Approach | Stores Password? | Works on Local Accounts / Win 11 Home? | Respects `RunAsPPL = 2` Without MS Signing? | Real Security Level | Verdict |
| :--- | :--- | :--- | :--- | :--- | :--- |
| **1. Credential Provider + DPAPI Password Vault -> `MSV1_0` / `Kerberos`** | **Yes (Reversible via DPAPI)** | Yes | Yes (No LSA plugin needed) | Medium-Low (stores Windows password locally) | **DISQUALIFIED** — violates *"Never store the Windows account password in plaintext or reversibly encrypted form."* |
| **2. Credential Provider V2 + Custom LSA Auth Package (`LsaApLogonUserEx2` + CNG ECDSA)** | **No (Zero password storage)** | Yes (All Win 10/11 SKUs incl. Home) | **No** (Requires Microsoft LSA attestation signing when `RunAsPPL` is active; needs VM with `RunAsPPL=0` for dev testing) | **Highest** (LSA itself verifies Keystore hardware signature & binds to User SID) | **RECOMMENDED ARCHITECTURE** — only cryptographically pure, password-free design for local accounts. |
| **3. Virtual Smart Card (TPM VSC) / `KERB_CERTIFICATE_UNLOCK_LOGON`** | No | **No** (Requires AD DS / Entra ID PKI; unsupported for standalone local accounts) | Yes | High (in Domain) | **NOT VIABLE** — standalone local SAM accounts (`Windows 11 Home Single Language`) lack AD certificate mapping. |
| **4. Microsoft Companion Device Framework (CDF)** | No | Deprecated | N/A | Deprecated | **OBSOLETE** — removed/deprecated since Windows 10 v2004. |
| **5. FIDO2 / WebAuthn External Security Key** | No | **No** (Native OS sign-in requires Entra ID / AD) | Yes | High (in Entra/AD) | **NOT VIABLE** for standalone local accounts. |
| **6. Virtual UMDF2 Biometric Sensor (`WBF/WBDI`)** | No | Restricted (ESS blocks non-compliant sensors; needs WHQL EV driver signing) | No (Requires kernel/UMDF driver signing) | Low-Medium (mimics biometric sensor rather than asymmetric auth) | **NOT RECOMMENDED** — fragile and high maintenance across Win 11 ESS updates. |

**Safest Viable Implementation Recommendation:**
Adopt **Approach 2 (Credential Provider V2 + Custom LSA Authentication Package `PCConsoleAuthPkg.dll` restricted to `SECURITY_LOGON_TYPE::Unlock`)**, where:
- LSA (`lsass.exe`) generates the challenge, verifies the Android Keystore ECDSA P-256 signature via Windows CNG (`BCryptVerifySignature`), enforces User SID matching, and issues the unlock token without any Windows password ever existing in memory or storage.
- Because modern Windows 11 enables `RunAsPPL = 2` (`RunAsPPLBoot = 2`), **Stage 1–6 engineering validation must run inside an isolated Windows 10/11 Hyper-V VM** (where `RunAsPPL = 0` can be toggled safely inside a snapshot), and **host installation on your daily Windows 11 machine must only proceed if either officially Microsoft LSA-signed or after explicit security-posture acceptance**.

---

## 6. Cryptographic Challenge-Response Protocol

### 6.1 Enrollment (Post-Pairing ECDSA Public Key Registration)

Occurs once per paired phone after QR pairing (`PAIRING_QR_CLAIM`) + existing authenticated session, **gated by UAC Administrator approval on Windows** so unprivileged processes cannot enroll unlock keys:

1. Android creates non-exportable Keystore ECDSA P-256 key (`pcconsole_unlock_ecdsa_v1_<pcId>`), exports X.509 `SubjectPublicKeyInfo` (`publicKeySpkiBase64`), and proves possession by signing `"PCCONSOLE-ENROLL-V1|" + pcId + "|" + certFp + "|" + deviceId + "|" + nonce` via `BiometricPrompt`.
2. Windows Agent verifies the authenticated WSS session + PoP signature, presents a UAC-elevated registration helper (or writes via `LocalSystem` Admin service) storing `{ deviceId, publicKeyId, publicKeySpkiBase64, boundUserSid, enrolledAt, isRevoked: false }` under `HKLM\SOFTWARE\PCConsole\UnlockTrust\<UserSid>\<DeviceId>` (ACL: `SYSTEM: Full`, `Administrators: Full`, `Users: Read`).

### 6.2 Runtime Unlock Protocol Messages

Extends `ProtocolMessage<T>` (`MessageTypes` in `ProtocolMessage.cs` & `ProtocolMessage.kt`) exclusively over the already-authenticated TLS (`wss://`) channel:

| Message Type | Direction | Key Fields |
| :--- | :--- | :--- |
| `UNLOCK_CHALLENGE_OFFER` | PC -> Phone | `challengeId` (UUID), `challengeNonceBase64` (`32` bytes from `BCryptGenRandom` inside LSA), `pcId`, `pcCertFingerprint`, `pcName`, `checkCode` (`AB12 CD34`), `userSid`, `userName`, `sessionId`, `expiresAtUnixMs` (`+45_000 ms`), `publicKeyId` |
| `UNLOCK_ASSERTION` | Phone -> PC | `challengeId`, `deviceId`, `publicKeyId`, `signatureP1363Base64` (`64` bytes raw `r||s` ECDSA P-256), `authenticatorType` (`"BIOMETRIC_STRONG"` or `"DEVICE_CREDENTIAL"`) |
| `UNLOCK_DENIED` | Phone -> PC | `challengeId`, `deviceId`, `reason` (`"USER_REJECTED"` \| `"BIOMETRIC_CANCELED"` \| `"KEY_INVALIDATED"`) |
| `UNLOCK_RESULT` | PC -> Phone | `challengeId`, `success` (`bool`), `statusCode` (`"UNLOCKED"` \| `"EXPIRED"` \| `"REVOKED"` \| `"SIG_INVALID"` \| `"RATE_LIMITED"` \| `"SID_MISMATCH"`), `message` |

### 6.3 Canonical Transcript Signed by Android Keystore

To prevent cross-protocol confusion, cross-PC replay, or session-substitution attacks, Android's `Signature` signs the exact UTF-8 byte encoding of:

```text
PCCONSOLE-UNLOCK-V1|<pcId>|<pcLeafCertSha256HexUpper>|<userSid>|<consoleSessionId>|<deviceId>|<challengeId>|<challengeNonceBase64>|<expiresAtUnixMs>
```

---

## 7. Security Threat Model

| Threat / Attack Vector | Mitigation Built Into Architecture |
| :--- | :--- |
| **Proximity / Auto-Unlock Without User Intent** ("nearby Wi-Fi/USB unlocks PC") | Explicitly forbidden. Unlock only initiates when user interacts with lock screen tile AND phone user explicitly approves the modal AND completes `BiometricPrompt` (`CryptoObject` bound to hardware key). |
| **Stolen Unlocked Phone** | Even if someone picks up an unlocked phone, `setUserAuthenticationParameters(0, ...)` requires fresh per-operation fingerprint/face/PIN/pattern/password immediately before signing. |
| **Adding Rogue Fingerprint on Phone (`adb` / shoulder-surfer)** | `setInvalidatedByBiometricEnrollment(true)` permanently destroys usability of the unlock Keystore key upon any biometric enrollment change (`KeyPermanentlyInvalidatedException`). |
| **Lost / Compromised Phone** | Immediate per-device revocation (`RevokeDeviceAsync` in `AuthenticationManager.cs` + `IsRevoked = true` in `UnlockTrust` store) checked inside **`lsass.exe`** before `BCryptVerifySignature`. |
| **Replay Attack / Stale Challenge** | `32`-byte random challenge generated inside `lsass.exe`, `45s` max lifetime, marked consumed atomically on first `LsaApLogonUserEx2` verification (whether valid or invalid). |
| **Cross-PC / MITM Attack (`Evil Twin` Agent)** | Phone pins leaf TLS cert SHA-256 (`FingerprintTrustManager.kt`), checks `pcId + checkCode` before prompting, and binds `<pcId>|<pcLeafCertSha256HexUpper>` directly into the signed ECDSA transcript. |
| **Cross-User / Session Confusion** (`Fast User Switching`) | `ICredentialProviderCredential2::GetUserSid` + `userSid` + `consoleSessionId` are bound inside the signed transcript and re-verified by `lsass.exe` against the locked workstation session owner. |
| **Compromised User-Mode `PCConsole.Agent` Process Forging Unlock** | Because **LSA (`lsass.exe`)** owns challenge generation (`LsaCallAuthenticationPackage`), stores trusted device ECDSA public keys in `SYSTEM`/`Admins`-ACL storage, and executes `BCryptVerifySignature` itself, a compromised user-mode `PCConsole.Agent` **cannot** fabricate an unlock without the phone's physical Keystore private key. |
| **Named Pipe Squatting / Rogue IPC Client (`CWE-421`)** | Pipe created with `FILE_FLAG_FIRST_PIPE_INSTANCE` + `PIPE_REJECT_REMOTE_CLIENTS` + explicit DACL (`SYSTEM` + expected `Agent` SID) + caller image path verification (`GetNamedPipeClientProcessId`). |
| **Brute-Force / Lock-Screen DoS** | Strict rate limiting (`max 5` failed/denied unlock attempts in `60s` -> `5-minute` lockout for PC Console unlock tile; fallback Windows Password/Hello unaffected). |
| **Phone Biometric / PIN Data Leakage** | Zero access to biometric templates, PIN, pattern, or password; Android Keystore + SystemUI isolate lock verification completely from app memory. |

---

## 8. Windows 10 & Windows 11 Compatibility

| Dimension | Windows 10 (1809–22H2) | Windows 11 (21H2–24H2 / Build `26300`) | Design Implication |
| :--- | :--- | :--- | :--- |
| **Credential Provider V2 (`ICredentialProviderCredential2`)** | Full support (`CPUS_UNLOCK_WORKSTATION` & `CPUS_LOGON` unified handling). | Full support (`GetUserSid` maps tile cleanly under user Sign-in options). | Must implement V2 (`ICredentialProviderCredential2`), not deprecated V1. |
| **Home vs. Pro/Enterprise SKUs** | Custom CP + LSA works on Home & Pro; Smart Card/AD PKI fails on Home. | Target host is `Windows 11 Home Single Language` (`26300`). Custom CP + LSA works architecturally across SKUs. | Avoid AD/Entra-only solutions (VSC, FIDO2 Windows login). |
| **LSA Protection (`RunAsPPL`)** | Disabled by default on many consumer installs; optional via Registry/GPO. | **Enabled by default (`RunAsPPL = 2`, `RunAsPPLBoot = 2` observed on this host).** Blocks unsigned LSA DLLs (`Event 3033/3063`). | Production host deployment requires Microsoft LSA signing; VM lab testing toggles `RunAsPPL = 0` inside VM only. |
| **Power / Modern Standby (`S0 Low Power Idle` vs `S3`)** | Wi-Fi stays active only on Connected Standby or woken machines. | Many Win 11 laptops drop Wi-Fi or suspend TCP sockets in Modern Standby / Sleep. | PC Console Unlock targets **locked & awake** state (or woken lock screen); USB ADB reverse or user waking screen reconnects WSS before challenge. |
| **Build Toolchain** | MSVC (`Visual Studio 2022 BuildTools` + Win10/11 SDK) or `MinGW-w64` (`WinLibs`). | Only `.NET 8.0.426` + `winget` currently installed (`cl.exe` missing). | Stage 0 VM/toolchain setup must install MSVC Build Tools (preferred for official `credentialprovider.h` / `ntsecapi.h` / WinSDK SAL) or MinGW-w64. |

---

## 9. Android Compatibility (`minSdk 26` – `targetSdk 35`)

Existing project config (`app/build.gradle.kts`): `minSdk = 26` (Android 8.0), `targetSdk = 35` (Android 15), tested physical device `vivo V2334` running Android 16 (API 36).

| Android API Range | Auth Factors Supported with `CryptoObject` (`ECDSA P-256`) | Keystore Spec Configuration | Behavior & Compatibility Rule |
| :--- | :--- | :--- | :--- |
| **API 30+ (Android 11+)** *(Primary Target)* | **All 5 factors:** Fingerprint, Class 3 Face, Device PIN, Pattern, Password | `setUserAuthenticationParameters(0, AUTH_BIOMETRIC_STRONG or AUTH_DEVICE_CREDENTIAL)` + `PromptInfo.setAllowedAuthenticators(BIOMETRIC_STRONG or DEVICE_CREDENTIAL)` | Per-operation `CryptoObject(signature)` works seamlessly across biometrics and lock-screen credentials. |
| **API 28–29 (Android 9–10)** | **Strong Biometrics only (`BIOMETRIC_STRONG`)** for per-op `CryptoObject` | `setUserAuthenticationValidityDurationSeconds(-1)` + `PromptInfo.setAllowedAuthenticators(BIOMETRIC_STRONG)` + `setNegativeButtonText("Cancel")` | Android 9–10 throws `IllegalArgumentException` if `DEVICE_CREDENTIAL` is combined with `CryptoObject`. **PIN/Pattern/Password cannot unlock a `setUserAuthenticationValidityDurationSeconds(-1)` key directly on API 28–29**; if user has no enrolled Class 3 biometric on API 28–29, either require a `5s` auth validity fallback key unlocked via `KeyguardManager.createConfirmDeviceCredentialIntent` (weaker than per-op) or clearly disclose **API 30+ requirement for PIN/Pattern/Password crypto unlock**. |
| **API 26–27 (Android 8.0–8.1)** | Fingerprint only (`FingerprintManager` compat via AndroidX `BiometricPrompt`) | `setUserAuthenticationValidityDurationSeconds(-1)` + AndroidX `BiometricPrompt` `BIOMETRIC_STRONG` | Supported cleanly via `androidx.biometric:biometric` compat layer (`BIOMETRIC_STRONG` fingerprint + negative cancel button). |

**Required Manifest / Activity Notes:**
- Upgrade `MainActivity` from `ComponentActivity` -> `FragmentActivity` (fully compatible with Jetpack Compose `setContent { ... }`).
- `AndroidManifest.xml` already uses `usesCleartextTraffic="false"`; add `<uses-permission android:name="android.permission.USE_BIOMETRIC" />` (AndroidX `biometric` merges this automatically, declared explicitly for clarity).

---

## 10. Development Stages

| Stage | Scope | Verification Gate |
| :--- | :--- | :--- |
| **Stage 0: Lab VM & Native Toolchain** | Provision isolated Windows 11 Hyper-V VM with clean Snapshot; install VS 2022 C++ Build Tools + Windows SDK inside VM; verify `credentialprovider.h` + `ntsecapi.h` compile cleanly. | Snapshot taken; sample HelloWorld x64 DLL builds cleanly. |
| **Stage 1: Unlock Protocol & Key Enrollment** | Add `UNLOCK_*` message records (`PCConsole.Core` & Android `ProtocolMessage.kt`), ECDSA P-256 SPKI trust store (`Administrators`/`SYSTEM` ACLs), rate limiting, SQLite/Room audit logging. | Unit tests verify P-256 signature verification, expiry, replay rejection, SID mismatch, revocation. |
| **Stage 2: Android Biometric Keystore Module** | Migrate `MainActivity` to `FragmentActivity`, add `androidx.biometric:biometric`, implement `UnlockKeystoreManager` (TEE/StrongBox ECDSA P-256, API 26–29 vs 30+ branching), Compose Approval + `BiometricPrompt` UI. | Tested on API 35/36 physical device (`Fingerprint` + `PIN` + `Pattern` + key invalidation on new biometric). |
| **Stage 3: Windows Session Monitor & Pipe IPC** | Implement `ISessionStateMonitor` (`SessionSwitch` + `WTSSessionInfoEx`), hard-ACL Named Pipe client/server bridge in `PCConsole.Agent`, audit logging (`SQLite`), timeout/lockout enforcement. | Integration test verifies lock-state transitions and ACL denial for unprivileged pipe clients. |
| **Stage 4: Native C++ Credential Provider V2** | Implement `PCConsoleCredentialProvider.dll` (`ICredentialProvider` + `ICredentialProviderCredential2` + `GetUserSid`), UI tile `"Unlock with PC Console"`, async challenge flow (`CredentialsChanged`). | Loaded safely in VM `LogonUI.exe`; standard Password & Windows Hello tiles stay intact. |
| **Stage 5: Custom LSA Package (`PCConsoleAuthPkg`)** | Implement `LsaApInitializePackage`, `LsaCallAuthenticationPackage` (challenge generation), `LsaApLogonUserEx2` (`Unlock` only, CNG `BCryptVerifySignature`, `LSA_TOKEN_INFORMATION_V3` builder). | Tested in VM via standalone `LsaLogonUser` harness first, then full `Win+L` unlock from phone! |
| **Stage 6: Security Hardening & Recovery Drill** | Run negative tests (wrong SID, expired/replayed challenge, revoked device, broken DLL simulation, Safe Mode rollback test) inside VM. | All security invariants and VM rollback verified before considering signing/release. |

---

## 11. Testing Strategy (Including VM Safe Testing)

1. **Automated Unit Tests (No OS Risk):**
   - **Windows (`PCConsole.Tests`):** Extend xUnit tests to verify `.NET ECDsa.Create(ECCurve.NamedCurves.nistP256)` + CNG `BCryptVerifySignature` vector parity with IEEE P1363 signatures from Android, `45s` expiry, single-use replay rejection, `5`-attempt rate-limit lockout, device revocation blocking, and SID mismatch rejection.
   - **Android (`app/src/test` & `androidTest`):** Canonical transcript builder tests, API-level `PromptInfo`/`KeyGenParameterSpec` configuration unit tests, and instrumented `AndroidKeyStore` ECDSA signing test on physical device.

2. **Pre-Hook User-Mode LSA Harness:**
   - Before registering `PCConsoleAuthPkg.dll` under `HKLM\...\Control\Lsa\Authentication Packages`, test `LsaApLogonUserEx2` logic in a standalone C++ test executable (`GoogleTest` / console runner) against real CNG `BCryptVerifySignature` and SAM lookup APIs so zero null-pointer or heap bugs ever enter `lsass.exe`.

3. **Isolated Windows Virtual Machine Testing (Mandatory Before Main PC):**
   - **Setup:** Windows 10 + Windows 11 VMs in **Hyper-V / VMware** (clean local user account + secondary local Admin recovery account).
   - **Snapshot Discipline:** Take VM **Checkpoint 1 ("Clean Baseline")** before any registry write; configure test signing / `RunAsPPL = 0` inside VM only -> **Checkpoint 2 ("Lab Pre-Install")**.
   - **Debugging:** Attach **WinDbg** (`windbg -pn LogonUI.exe` or kernel debugger over COM/Net for `lsass.exe`) so any Credential Provider or LSA crash yields an immediate stack trace instead of guesswork.
   - **VM-to-Phone Connectivity:** Bridge VM virtual switch onto local LAN (`External Switch` in Hyper-V) or forward ADB over TCP/USB passthrough to test real `BiometricPrompt` -> VM unlock end-to-end.

---

## 12. Recovery and Rollback Strategy

Because `LogonUI.exe` and `lsass.exe` sit directly on the Windows critical logon path:

1. **Non-Destructive Guarantee:**
   - **Never** modify `ExcludeCredentialProviders`, disable `PasswordProvider` (`{60b78e88-ead8-445c-9cfd-0b87f74ea6cd}`), or disable Windows Hello (`NGC`). Standard Password and Windows Hello PIN remain immediately clickable on every lock screen.

2. **Isolated Component Blast Radius:**
   - **Credential Provider Failure (`PCConsoleCredentialProvider.dll` crash):** `LogonUI.exe` catches/restarts UI or skips faulty third-party providers in modern Windows builds; user still signs in using Password/Windows Hello normally, then removes `{CLSID}` from `HKLM\...\Credential Providers`.
   - **LSA Package Failure (`PCConsoleAuthPkg.dll`):** Unhandled exceptions in `lsass.exe` crash Windows (`STATUS_CRITICAL_PROCESS_DIED` / `0xC0000374`). Strict defensive C++, zero exceptions across C boundaries, SEH guards, and bounded input buffers are mandatory.

3. **Clean Rollback & Emergency Recovery Runbook:**
   - **Normal Uninstall Script (`Uninstall-PhoneUnlock.ps1`):** Removes `{CLSID}` from `Credential Providers`, removes `PCConsoleAuthPkg` from `Authentication Packages`, deletes `UnlockTrust` entries, reboots cleanly before deleting DLLs from `System32`.
   - **Safe Mode Recovery:** Boot **Windows Recovery Environment (WinRE) -> Safe Mode** (or Command Prompt). Note: Third-party Credential Providers still do not load cleanly in Safe Mode minimal UI / Built-in Administrator fallback restores standard logon.
   - **Offline Registry Recovery (Zero-Boot Lockout Escape via WinRE Command Prompt):**
     ```cmd
     reg load HKLM\OFFLINE_SYSTEM C:\Windows\System32\config\SYSTEM
     reg load HKLM\OFFLINE_SOFTWARE C:\Windows\System32\config\SOFTWARE
     :: Restore Authentication Packages strictly to msv1_0
     reg add "HKLM\OFFLINE_SYSTEM\ControlSet001\Control\Lsa" /v "Authentication Packages" /t REG_MULTI_SZ /d "msv1_0" /f
     :: Remove Credential Provider CLSID
     reg delete "HKLM\OFFLINE_SOFTWARE\Microsoft\Windows\CurrentVersion\Authentication\Credential Providers\{PCCONSOLE-CP-GUID}" /f
     reg unload HKLM\OFFLINE_SOFTWARE
     reg unload HKLM\OFFLINE_SYSTEM
     ```
   - **Self-Disabling Startup Canary:** On `DllMain` / `LsaApInitializePackage`, check a clean boot-counter canary flag; if a previous `lsass` initialization did not mark clean boot completion, skip package activation (`STATUS_SUCCESS` no-op or fast fail before registering handlers) until an Administrator re-enables it.

---

## 13. Technical Limitations & Open Constraints

1. **Windows 11 LSA Protection (`RunAsPPL = 0x2`) Blocks Unsigned LSA Packages:** Observed directly on this Windows 11 Home (`10.0.26300`) PC. Without Microsoft's official LSA attestation code signing (unavailable to standard personal/developer certs), an unsigned custom `LsaApLogonUserEx2` package **will not load** on a hardened production Windows 11 PC unless `RunAsPPL` is explicitly lowered (not recommended on a primary daily-driver machine).
2. **Pre-Login Cold Boot vs. Locked Session (`CPUS_UNLOCK_WORKSTATION`):** If `PCConsole.Agent` runs interactively as the logged-in user (current setup), it is **not running after a reboot before first login** and stores DPAPI data under `CurrentUser`. Supporting cold-boot logon (`CPUS_LOGON`) would require converting `PCConsoleAgent` to a persistent `LocalSystem` Windows Service (`Session 0`) and migrating trust/cert DPAPI storage to ACL-protected `%ProgramData%\PCConsole` (`LocalMachine`), while still keeping unlock keys under `SYSTEM`/`Admin` ACLs.
3. **Sleep / Modern Standby Disconnects Wi-Fi & USB:** When Windows enters Sleep/Hibernate, `PCConsole.Agent` stops processing sockets until the user wakes the machine (power button / mouse / keyboard / WoL) to the Lock Screen.
4. **Android API 26–29 `DEVICE_CREDENTIAL` Restriction:** On Android 8.0–10 (API 26–29), `KeyGenParameterSpec` + `BiometricPrompt.CryptoObject` does **not** allow per-operation (`timeout = 0 / -1`) signing authenticated by PIN/Pattern/Password (`DEVICE_CREDENTIAL` throws `IllegalArgumentException` with `CryptoObject`). Per-operation cryptographic PIN/Pattern/Password unlock strictly requires **Android 11 (API 30+)**; API 26–29 supports per-operation **Strong Biometric** (`Fingerprint`) only.
5. **2D Camera Face Recognition Excluded (`BIOMETRIC_WEAK`):** Phones whose face unlock is Class 2 (`BIOMETRIC_WEAK`) cannot authorize Android Keystore `CryptoObject` signatures; Android falls back to Fingerprint or `DEVICE_CREDENTIAL` on API 30+.
6. **C++ Build Toolchain Absent on Current Host:** Neither MSVC Build Tools (`cl.exe`) nor MinGW-w64 is installed on `D:\pc console\` currently; native DLL development requires installing C++ build tools inside a development VM first.
