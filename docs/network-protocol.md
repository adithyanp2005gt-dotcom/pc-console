# PC Console Network & Transport Protocol

## 1. Transport Layer Specifications

- **Protocol:** WebSocket over TCP (RFC 6455)
- **Port:** `48920` (Configurable via `appsettings.json` or CLI flag)
- **Message Framing:** Text frames containing valid UTF-8 JSON envelopes.
- **Heartbeat:** Ping/Pong frames every 10 seconds. Inactivity timeout after 30 seconds triggers auto-reconnect.

---

## 2. Reconnection & Resilience State Machine

```mermaid
stateDiagram-v2
    [*] --> DISCONNECTED
    DISCONNECTED --> CONNECTING : Connect Requested
    CONNECTING --> AUTHENTICATING : WebSocket Opened
    AUTHENTICATING --> CONNECTED : Auth Handshake Verified
    CONNECTED --> RECONNECTING : Socket Disconnected / Ping Timeout
    RECONNECTING --> CONNECTING : Retry Interval (Exponential Backoff)
    RECONNECTING --> ERROR : Max Retries Exceeded
    ERROR --> DISCONNECTED : User Reset
    CONNECTED --> DISCONNECTED : User Disconnect
```

### Exponential Backoff Parameters
- Initial delay: 1,000 ms
- Multiplier: 1.5x
- Maximum delay: 15,000 ms
- Jitter: ±20% randomized jitter

---

## 3. Strict Non-Gaming Policy

PC Console is strictly dedicated to PC monitoring, telemetry, and OS management. The following packet types and features are explicitly rejected:

| Feature / Packet Category | Status | Rationale |
|---|---|---|
| Virtual Gamepad / Joysticks | **PROHIBITED** | Incompatible with product architecture. |
| Simulated Mouse / Touchpad | **PROHIBITED** | Security risk; outside telemetry scope. |
| Real-time Game Macro Injection | **PROHIBITED** | Security hazard and anti-cheat trigger. |
| Hardware Telemetry Streaming | **AUTHORIZED** | Core functional requirement. |
| Process Diagnostic Inspection | **AUTHORIZED** | Core functional requirement. |
| Authenticated Process Termination | **AUTHORIZED** | Core management capability. |

