package com.pcconsole.app.data.repository

import com.pcconsole.app.data.connectivity.PendingCertificateVerification
import com.pcconsole.app.data.model.CommandResultPayload
import com.pcconsole.app.data.model.ConnectionState
import com.pcconsole.app.data.model.ConnectionType
import com.pcconsole.app.data.model.DiscoveredPc
import com.pcconsole.app.data.model.ProcessInfo
import com.pcconsole.app.data.model.QrPairingPayload
import com.pcconsole.app.data.model.SystemOverviewMetrics
import com.pcconsole.app.data.security.TrustedPc
import kotlinx.coroutines.flow.Flow
import kotlinx.coroutines.flow.StateFlow

sealed class PairingStatus {
    data object Idle : PairingStatus()
    data object WaitingForPin : PairingStatus()
    data object Verifying : PairingStatus()
    data object Success : PairingStatus()
    data class Error(val reason: String, val attemptsRemaining: Int, val lockoutSeconds: Int) : PairingStatus()
}

sealed class QrPairingUiState {
    data object Idle : QrPairingUiState()
    data class Confirming(val payload: QrPairingPayload) : QrPairingUiState()
    data class Claiming(val payload: QrPairingPayload, val stage: String = "Connecting over pinned TLS...") : QrPairingUiState()
    data class Success(val pcName: String, val checkCode: String) : QrPairingUiState()
    data class Error(val message: String, val canRetry: Boolean = true) : QrPairingUiState()
}

interface ConsoleRepository {
    val connectionState: StateFlow<ConnectionState>
    val activeConnectionType: StateFlow<ConnectionType>
    val connectionDiagnostics: StateFlow<String?>
    val isUsbCableConnected: StateFlow<Boolean>
    val isUsbDebuggingEnabled: StateFlow<Boolean>
    val metricsFlow: Flow<SystemOverviewMetrics>
    val processListFlow: Flow<List<ProcessInfo>>
    val isPaired: StateFlow<Boolean>
    val pairingStatus: StateFlow<PairingStatus>
    val qrPairingState: StateFlow<QrPairingUiState>
    val pendingCertificateVerification: StateFlow<PendingCertificateVerification?>
    val commandResultFlow: Flow<CommandResultPayload>
    val masterVolume: StateFlow<Float>
    val isMuted: StateFlow<Boolean>
    val displayBrightness: StateFlow<Float>

    val discoveredPcs: StateFlow<List<DiscoveredPc>>
    val isDiscovering: StateFlow<Boolean>
    val trustedPcs: StateFlow<List<TrustedPc>>
    val isTlsActive: StateFlow<Boolean>
    val verifiedFingerprint: StateFlow<String?>

    fun setConnectionType(type: ConnectionType)
    fun refreshUsbStatus()
    fun startPcDiscovery()
    fun stopPcDiscovery()
    fun refreshPcDiscovery()
    suspend fun connect(type: ConnectionType, host: String = "127.0.0.1", port: Int = 48920)
    suspend fun connectToDiscoveredPc(pc: DiscoveredPc)
    suspend fun connectToTrustedPc(pc: TrustedPc)
    suspend fun removeTrustedPc(fingerprint: String)
    suspend fun confirmCertificateVerification()
    suspend fun rejectCertificateVerification()
    fun handleScannedQrUri(rawUri: String)
    suspend fun confirmAndClaimQrPairing()
    fun cancelQrPairing()
    suspend fun disconnect()
    suspend fun startPairing()
    suspend fun submitPairingPin(pin: String)
    suspend fun revokeDeviceTrust()
    suspend fun executePowerAction(action: String, confirmed: Boolean = true): Boolean
    suspend fun lockPc(): Boolean
    suspend fun setVolume(volumePercent: Float, isMuted: Boolean? = null): Boolean
    suspend fun getVolume(): Boolean
    suspend fun setBrightness(brightnessPercent: Int): Boolean
    suspend fun getBrightness(): Boolean
    suspend fun killProcess(pid: Int, force: Boolean = false): Boolean
    suspend fun launchApplication(appKey: String): Boolean
    suspend fun requestProcessList(): Boolean
    suspend fun sendPing()
    fun getDeviceId(): String
    fun getPairedHost(): String?
}
