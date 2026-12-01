# PC Console Unified Communication Protocol Specification

**Specification Version:** 1.0.0  
**Transport:** WebSocket (RFC 6455) over TCP / USB Tunnel  
**Data Serialization:** JSON (UTF-8 encoded)  
**Default Port:** 48920 (TCP)

---

## 1. Overview & Architectural Principles

PC Console relies on a strictly structured, bidirectional, JSON-based messaging protocol. The communication model is designed for:
1. **Low Latency:** Streaming telemetry (CPU, GPU, RAM, Storage, Network) at 1–2 Hz intervals.
2. **Deterministic Framing:** All messages conform to an envelope containing versioning, message type, unique request/correlation identifier, epoch timestamp, and typed payload.
3. **Transport Neutrality:** The protocol operates identically over Wi-Fi / Local Area Network (direct socket/WSS) and USB (ADB reverse port forwarding or direct USB socket bridge).
4. **Zero Gamepad / Non-Gaming Contract:** Commands are strictly administrative and analytical (hardware query, process management, alert thresholds). Gaming control inputs (joysticks, touch gamepads) are prohibited.

---

## 2. Message Envelope Specification

Every packet exchanged between the Android Console and the Windows Agent MUST adhere to the following top-level structure:

```json
{
  "version": "1.0",
  "type": "<MESSAGE_TYPE_STRING>",
  "id": "<UUID_V4_OR_CORRELATION_ID>",
  "timestamp": 1700000000000,
  "payload": { ... }
}
```

### Envelope Fields

| Field | Type | Required | Description |
|---|---|---|---|
| `version` | `string` | Yes | Protocol schema version (e.g. `"1.0"`). |
| `type` | `string` | Yes | Uppercase identifier defining the action or payload structure. |
| `id` | `string` | Yes | Unique UUIDv4 string for request/response correlation. |
| `timestamp` | `int64` | Yes | Milliseconds since Unix Epoch (UTC). |
| `payload` | `object` | Yes | Typed payload specific to the `type`. |

---

## 3. Connection Lifecycle & Handshake

```
 Android Client                                 Windows Agent
       |                                              |
       | ========= TCP / WebSocket Connect =========> |
       |                                              |
       | --- HANDSHAKE_REQUEST ---------------------> |
       | <--- HANDSHAKE_RESPONSE -------------------- |
       |                                              |
       | --- AUTH_REQUEST (PIN / Pairing Token) ----> |
       | <--- AUTH_RESPONSE (Session Token / OK) ---- |
       |                                              |
       | --- METRICS_SUBSCRIPTION (Rate: 1000ms) ---> |
       | <=== METRICS_UPDATE (Streaming 1-2 Hz) ===== |
       |                                              |
       | --- PING (Keepalive) ----------------------> |
       | <--- PONG ---------------------------------- |
```

### 3.1 Handshake Request (`HANDSHAKE_REQUEST`)
Initiated by the client immediately upon establishing the WebSocket connection.
```json
{
  "version": "1.0",
  "type": "HANDSHAKE_REQUEST",
  "id": "e4b2d56a-1b4e-4f76-88cf-f30c33ad78a1",
  "timestamp": 1700000000000,
  "payload": {
    "clientName": "Pixel 8 Pro",
    "clientVersion": "1.0.0",
    "connectionMode": "USB" 
  }
}
```

### 3.2 Handshake Response (`HANDSHAKE_RESPONSE`)
Agent acknowledges the client and states authentication requirements.
```json
{
  "version": "1.0",
  "type": "HANDSHAKE_RESPONSE",
  "id": "e4b2d56a-1b4e-4f76-88cf-f30c33ad78a1",
  "timestamp": 1700000000100,
  "payload": {
    "serverName": "DESKTOP-RYZEN9",
    "serverVersion": "1.0.0",
    "protocolVersion": "1.0",
    "requiresAuth": true
  }
}
```

### 3.3 Authentication Request (`AUTH_REQUEST`)
Transmits client identity and pairing verification.
```json
{
  "version": "1.0",
  "type": "AUTH_REQUEST",
  "id": "3b299e54-5d51-40be-bd66-3d2319c5c165",
  "timestamp": 1700000000200,
  "payload": {
    "deviceId": "android-hw-uuid-1234",
    "tokenOrPin": "849201"
  }
}
```

### 3.4 Authentication Response (`AUTH_RESPONSE`)
```json
{
  "version": "1.0",
  "type": "AUTH_RESPONSE",
  "id": "3b299e54-5d51-40be-bd66-3d2319c5c165",
  "timestamp": 1700000000250,
  "payload": {
    "success": true,
    "sessionToken": "jwt_or_secure_session_token_here",
    "message": "Authenticated successfully"
  }
}
```

---

## 4. Telemetry Streaming Protocol

### 4.1 Metrics Subscription (`METRICS_SUBSCRIPTION`)
Client configures desired sampling rate and module masks.
```json
{
  "version": "1.0",
  "type": "METRICS_SUBSCRIPTION",
  "id": "b0a51c41-9457-41ec-b2c6-3ea1ce7fb683",
  "timestamp": 1700000000300,
  "payload": {
    "intervalMs": 1000,
    "includeCpu": true,
    "includeGpu": true,
    "includeMemory": true,
    "includeStorage": true,
    "includeNetwork": true
  }
}
```

### 4.2 Metrics Broadcast (`METRICS_UPDATE`)
Streamed periodically from Agent to Console. No simulated data is permitted; values reflect real sensors.
```json
{
  "version": "1.0",
  "type": "METRICS_UPDATE",
  "id": "c1f72a91-4560-4963-8a39-bb7d11ef3045",
  "timestamp": 1700000001000,
  "payload": {
    "machineName": "DESKTOP-RYZEN9",
    "osVersion": "Microsoft Windows 11 Pro 10.0.26100",
    "uptimeSeconds": 145920,
    "cpu": {
      "name": "AMD Ryzen 9 7950X 16-Core Processor",
      "totalLoadPercent": 18.4,
      "coreCount": 16,
      "averageTemperatureCelsius": 48.5,
      "powerWatts": 65.2,
      "clockMhz": 4850.0
    },
    "gpu": {
      "name": "NVIDIA GeForce RTX 4090",
      "coreLoadPercent": 34.0,
      "memoryUsedMb": 6144,
      "memoryTotalMb": 24576,
      "temperatureCelsius": 52.0,
      "powerWatts": 180.5,
      "fanSpeedPercent": 42.0
    },
    "memory": {
      "usedBytes": 17179869184,
      "totalBytes": 68719476736,
      "usedPercent": 25.0,
      "availableBytes": 51539607552
    },
    "storageList": [
      {
        "driveLetter": "C:",
        "label": "System-NVMe",
        "usedBytes": 429496729600,
        "totalBytes": 1000204886016,
        "usedPercent": 42.94
      }
    ],
    "networkList": [
      {
        "adapterName": "Intel Ethernet Connection I225-V",
        "bytesReceivedPerSec": 154200,
        "bytesSentPerSec": 45100
      }
    ]
  }
}
```

---

## 5. Process & System Management

### 5.1 Process List Request (`PROCESS_LIST_REQUEST`)
```json
{
  "version": "1.0",
  "type": "PROCESS_LIST_REQUEST",
  "id": "70d37e06-81cf-41cb-bce6-319bcefb659d",
  "timestamp": 1700000002000,
  "payload": {
    "sortBy": "CPU",
    "limit": 50
  }
}
```

### 5.2 Process List Response (`PROCESS_LIST_RESPONSE`)
```json
{
  "version": "1.0",
  "type": "PROCESS_LIST_RESPONSE",
  "id": "70d37e06-81cf-41cb-bce6-319bcefb659d",
  "timestamp": 1700000002050,
  "payload": {
    "processes": [
      {
        "pid": 8124,
        "name": "devenv.exe",
        "cpuPercent": 4.2,
        "memoryWorkingSetBytes": 1284505600,
        "threadCount": 78,
        "priorityClass": "Normal"
      }
    ]
  }
}
```

### 5.3 Process Termination Command (`PROCESS_KILL_COMMAND`)
```json
{
  "version": "1.0",
  "type": "PROCESS_KILL_COMMAND",
  "id": "90e312a0-4217-486a-84fb-9cf901ebcf81",
  "timestamp": 1700000003000,
  "payload": {
    "pid": 8124,
    "force": false
  }
}
```

### 5.4 Command Response (`COMMAND_RESPONSE`)
```json
{
  "version": "1.0",
  "type": "COMMAND_RESPONSE",
  "id": "90e312a0-4217-486a-84fb-9cf901ebcf81",
  "timestamp": 1700000003100,
  "payload": {
    "success": true,
    "message": "Process 8124 terminated successfully"
  }
}
```

---

## 6. Heartbeat & Error Handling

### 6.1 Ping / Pong
Either side can send `PING` every 10–15 seconds to ensure alive status. The receiving end must reply immediately with `PONG` referencing the same or sequential ID.

### 6.2 Error Envelope (`ERROR`)
```json
{
  "version": "1.0",
  "type": "ERROR",
  "id": "error-msg-uuid",
  "timestamp": 1700000004000,
  "payload": {
    "errorCode": "UNAUTHORIZED",
    "message": "Invalid or expired session token",
    "reconnectRequired": true
  }
}
```

