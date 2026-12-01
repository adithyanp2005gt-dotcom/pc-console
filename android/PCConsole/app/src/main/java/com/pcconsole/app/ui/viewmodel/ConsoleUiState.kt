package com.pcconsole.app.ui.viewmodel

import com.pcconsole.app.data.connectivity.PendingCertificateVerification
import com.pcconsole.app.data.model.ConnectionState
import com.pcconsole.app.data.model.ConnectionType
import com.pcconsole.app.data.model.DiscoveredPc
import com.pcconsole.app.data.model.GamingStats
import com.pcconsole.app.data.model.ProcessInfo
import com.pcconsole.app.data.model.SystemOverviewMetrics
import com.pcconsole.app.data.model.TelemetryHistory
import com.pcconsole.app.data.repository.PairingStatus
import com.pcconsole.app.data.repository.QrPairingUiState
import com.pcconsole.app.data.security.TrustedPc

data class ConsoleUiState(
    val connectionState: ConnectionState = ConnectionState.DISCONNECTED,
    val connectionType: ConnectionType = ConnectionType.USB,
    val host: String = "127.0.0.1",
    val port: String = "48920",
    val isDemoMode: Boolean = false,
    val metrics: SystemOverviewMetrics = SystemOverviewMetrics(),
    val gamingStats: GamingStats = GamingStats(),
    val history: TelemetryHistory = TelemetryHistory(),
    val processes: List<ProcessInfo> = emptyList(),
    val processSearchQuery: String = "",
    // Management states
    val masterVolume: Float = 68f,
    val isMuted: Boolean = false,
    val displayBrightness: Float = 85f,
    val pendingPowerAction: String? = null,
    val processToKill: ProcessInfo? = null,
    // Settings & Pairing states
    val refreshIntervalMs: Long = 1000L,
    val pairingPin: String = "",
    val isPaired: Boolean = false,
    val pairingStatus: PairingStatus = PairingStatus.Idle,
    val isPairingDialogVisible: Boolean = false,
    val pairingInputPin: String = "",
    val qrPairingState: QrPairingUiState = QrPairingUiState.Idle,
    val isQrScannerVisible: Boolean = false,
    val pendingCertificateVerification: PendingCertificateVerification? = null,
    val deviceId: String = "",
    val pairedHost: String? = null,
    // USB Connectivity & Diagnostics
    val isUsbCableConnected: Boolean = false,
    val isUsbDebuggingEnabled: Boolean = false,
    val connectionDiagnostics: String? = null,
    // Wi-Fi Discovery & TLS states
    val discoveredPcs: List<DiscoveredPc> = emptyList(),
    val isDiscoveringPcs: Boolean = false,
    val trustedPcs: List<TrustedPc> = emptyList(),
    val isTlsActive: Boolean = false,
    val verifiedFingerprint: String? = null,
    // User notice / feedback message
    val userNotice: String? = null
) {
    val isDisconnectedAndNotDemo: Boolean
        get() = connectionState != ConnectionState.CONNECTED && !isDemoMode

    val isConnectedOrDemo: Boolean
        get() = connectionState == ConnectionState.CONNECTED || isDemoMode
}
