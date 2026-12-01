# PC Console Architecture Guide

## 1. Executive Summary

**PC Console** is a distributed systems utility designed to transform an Android mobile smartphone into an external real-time monitoring and administrative dashboard for Windows PCs.

### Core Non-Functional Requirements & Vision
- **Dedicated Telemetry & Control:** PC Console is strictly a performance analysis, sensor monitoring, and operating system management platform. Gamepad emulation, virtual joysticks, and touch controllers are explicitly excluded.
- **Strict Separation of Concerns:** The Android app and Windows agent share only the transport protocol contract. Neither platform has compile-time or binary dependencies on the other.
- **Zero Synthetic Telemetry:** Sensor values are extracted directly from hardware registers and OS counters using LibreHardwareMonitor and `System.Diagnostics`. Simulated or hardcoded dummy metrics are forbidden.

---

## 2. System Architecture

```mermaid
flowchart TB
    subgraph WindowsPC["Windows Host (Target Machine)"]
        subgraph HardwareSensors["Hardware & OS Layer"]
            HW["LibreHardwareMonitorLib\n(CPU, GPU, RAM, Disks, Fans)"]
            PROC["System.Diagnostics\n(Process Table, Thread Count)"]
        end

        subgraph CoreLib["PCConsole.Core"]
            MODELS["Domain Models\n(SystemMetrics, ProcessItem)"]
            PROTO["Protocol Serialization\n(JSON Envelopes)"]
            STORAGE["SQLite Event Storage\n(Local Event Audit Log)"]
        end

        subgraph AgentService["PCConsole.Agent (Windows Service)"]
            WORKER["Worker Background Service"]
            WS_SERVER["WebSocket Server\n(Port 48920)"]
            AUTH["Security & Pairing Engine"]
        end

        HW --> CoreLib
        PROC --> CoreLib
        CoreLib --> AgentService
    end

    subgraph Transports["Communication Transports"]
        USB["USB Link\n(ADB Reverse / USB Socket Tunnel)\n127.0.0.1:48920"]
        WIFI["Wi-Fi / LAN\n(Direct Socket / WSS)\n192.168.x.x:48920"]
    end

    subgraph AndroidDevice["Android Smartphone (PC Console App)"]
        subgraph NetLayer["Network & Protocol Layer"]
            OKHTTP["OkHttp WebSocket Client"]
            RETROFIT["Retrofit HTTP Client"]
            PARSER["JSON Message Parser"]
        end

        subgraph DataLayer["Data & Persistence"]
            REPO["ConsoleRepository"]
            ROOM["Room Database\n(Local Event Logs)"]
        end

        subgraph UiLayer["Presentation (Jetpack Compose)"]
            VM["DashboardViewModel (StateFlow)"]
            COMPOSE["Compose UI + Material 3\n(Real-time Dashboard)"]
        end

        NetLayer --> REPO
        ROOM --> REPO
        REPO --> VM
        VM --> COMPOSE
    end

    WS_SERVER <===> USB
    WS_SERVER <===> WIFI
    USB <===> OKHTTP
    WIFI <===> OKHTTP
```

---

## 3. Windows Service Architecture

The Windows solution comprises 4 decoupled projects:

1. **PCConsole.Core (.NET 8):**
   - Pure domain models (`SystemMetrics`, `ProcessItem`, `ProtocolMessage`).
   - Abstraction interfaces (`IHardwareMonitor`, `IProcessManager`, `IEventStorage`, `IConsoleServer`).
   - Local audit logging backed by `Microsoft.Data.Sqlite`.

2. **PCConsole.Hardware (.NET 8 Windows):**
   - `LibreHardwareService`: Encapsulates LibreHardwareMonitorLib to access sensor trees (thermals, clock speeds, wattages, fan percentages).
   - `WindowsProcessService`: Encapsulates `System.Diagnostics.Process` to query real-time running processes and manage termination.

3. **PCConsole.Agent (.NET 8 Windows Worker Service):**
   - Hosts `WebSocketConsoleServer` (default port 48920).
   - Runs as a headless Windows Service via `Microsoft.Extensions.Hosting.WindowsServices`.
   - Dispatches continuous metrics broadcasts (1–2 Hz) to connected Android clients.

4. **PCConsole.Tests (.NET 8 xUnit):**
   - Automated verification of protocol serialization, SQLite storage operations, and process manager interactions.

---

## 4. Android Client Architecture

The Android application is structured according to modern Android Architecture Components:

1. **Presentation Layer:**
   - **Jetpack Compose & Material 3:** Declarative UI with dark console aesthetic.
   - **MVVM Pattern:** `DashboardViewModel` exposes immutable `StateFlow<DashboardUiState>`.
   - Reactive UI rendering updates automatically as telemetry flows into the StateFlow.

2. **Domain & Data Layer:**
   - **Repository Pattern:** `ConsoleRepository` aggregates transport events, handles reconnection logic, and persists connection logs.
   - **Room Database (`pc_console.db`):** Stores timestamped connection events, alerts, and diagnostic traces locally on the device.

3. **Transport Layer:**
   - **OkHttp WebSocket:** Persistent low-latency duplex streaming.
   - **Retrofit:** REST client for initial discovery and authentication negotiation.

---

## 5. Security & Safety Model

1. **Pairing & Authentication:**
   - On first connection, the Windows Agent generates a 6-digit one-time PIN displayed in the host tray or console logs.
   - The Android client transmits this PIN in an `AUTH_REQUEST` payload.
   - Upon successful verification, a cryptographically signed session token is issued for subsequent requests.

2. **Administrative Command Verification:**
   - Critical commands (e.g. `PROCESS_KILL_COMMAND`) require an active authenticated session token.
   - All management commands are logged with millisecond timestamps to SQLite on both host and device.

