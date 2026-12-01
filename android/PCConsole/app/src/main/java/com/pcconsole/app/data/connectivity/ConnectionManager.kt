package com.pcconsole.app.data.connectivity

import com.pcconsole.app.data.local.AppDatabase
import com.pcconsole.app.data.local.entity.EventLogEntity
import com.pcconsole.app.data.model.ConnectionState
import com.pcconsole.app.data.model.ConnectionType
import com.pcconsole.app.data.model.DiscoveredPc
import com.pcconsole.app.data.model.QrPairingPayload
import com.pcconsole.app.data.remote.WebSocketManager
import com.pcconsole.app.data.security.CertificateProbe
import com.pcconsole.app.data.security.FingerprintTrustManager
import com.pcconsole.app.data.security.SecureTokenStorage
import com.pcconsole.app.data.security.TrustedPc
import com.pcconsole.app.data.security.TrustedPcStorage
import com.pcconsole.app.data.security.UsbPinStorage
import kotlinx.coroutines.CoroutineScope
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.Job
import kotlinx.coroutines.SupervisorJob
import kotlinx.coroutines.delay
import kotlinx.coroutines.flow.MutableStateFlow
import kotlinx.coroutines.flow.StateFlow
import kotlinx.coroutines.flow.asStateFlow
import kotlinx.coroutines.launch
import kotlin.math.min

data class PendingCertificateVerification(
    val connectionType: ConnectionType,
    val host: String,
    val port: Int,
    val hostName: String,
    val observedFingerprint: String,
    val checkCode: String,
    val candidateHosts: List<String> = listOf(host),
    val mDnsClaimedFingerprint: String? = null
)

class ConnectionManager(
    private val usbConnectionManager: UsbConnectionManager,
    private val webSocketManager: WebSocketManager,
    private val secureTokenStorage: SecureTokenStorage,
    private val trustedPcStorage: TrustedPcStorage,
    private val mdnsDiscoveryManager: MdnsDiscoveryManager,
    private val database: AppDatabase,
    private val usbPinStorage: UsbPinStorage
) {
    private val scope = CoroutineScope(SupervisorJob() + Dispatchers.IO)

    private val _connectionState = MutableStateFlow(ConnectionState.DISCONNECTED)
    val connectionState: StateFlow<ConnectionState> = _connectionState.asStateFlow()

    private val _activeConnectionType = MutableStateFlow(ConnectionType.USB)
    val activeConnectionType: StateFlow<ConnectionType> = _activeConnectionType.asStateFlow()

    private val _diagnostics = MutableStateFlow<String?>(null)
    val diagnostics: StateFlow<String?> = _diagnostics.asStateFlow()

    private val _pendingCertificateVerification = MutableStateFlow<PendingCertificateVerification?>(null)
    val pendingCertificateVerification: StateFlow<PendingCertificateVerification?> =
        _pendingCertificateVerification.asStateFlow()

    val discoveredPcs: StateFlow<List<DiscoveredPc>> = mdnsDiscoveryManager.discoveredPcs
    val isDiscovering: StateFlow<Boolean> = mdnsDiscoveryManager.isDiscovering
    val isTlsActive: StateFlow<Boolean> = webSocketManager.isTlsActive
    val verifiedFingerprint: StateFlow<String?> = webSocketManager.verifiedFingerprint

    private val _trustedPcs = MutableStateFlow<List<TrustedPc>>(emptyList())
    val trustedPcs: StateFlow<List<TrustedPc>> = _trustedPcs.asStateFlow()

    private var currentHost: String = "127.0.0.1"
    private var currentPort: Int = 48920
    private var currentFingerprint: String? = null
    private var currentTargetHostName: String = "PC Console Agent"
    private var candidateWifiHosts: List<String> = emptyList()
    private var activeCandidateIndex: Int = 0
    private var triedHostsInPass: Int = 0
    private var userRequestedDisconnect: Boolean = false
    private var isQrClaimConnectActive: Boolean = false

    private var probeJob: Job? = null
    private var reconnectJob: Job? = null
    private var reconnectAttempt: Int = 0

    var onTerminalTlsOrSweepFailure: ((reason: String) -> Unit)? = null

    companion object {
        private const val INITIAL_BACKOFF_MS = 1000L
        private const val MAX_BACKOFF_MS = 30000L
    }

    init {
        refreshTrustedPcs()

        scope.launch {
            webSocketManager.connectionState.collect { wsState ->
                handleWebSocketStateChange(wsState)
            }
        }

        scope.launch {
            usbConnectionManager.isUsbCableConnected.collect { cableConnected ->
                if (_activeConnectionType.value == ConnectionType.USB) {
                    if (!cableConnected && _connectionState.value.isOnline) {
                        _diagnostics.value = "USB cable disconnected."
                        _connectionState.value = ConnectionState.DISCONNECTED
                        webSocketManager.disconnect()
                    } else if (cableConnected && _connectionState.value == ConnectionState.DISCONNECTED && !userRequestedDisconnect) {
                        _connectionState.value = ConnectionState.USB_DETECTED
                        _diagnostics.value = "USB cable connected. Ready for encrypted USB link."
                    }
                }
            }
        }
    }

    fun getCurrentHost(): String = currentHost
    fun getCurrentPort(): Int = currentPort

    fun refreshTrustedPcs() {
        _trustedPcs.value = trustedPcStorage.getAllTrustedPcs()
    }

    fun startDiscovery() {
        mdnsDiscoveryManager.startDiscovery()
    }

    fun stopDiscovery() {
        mdnsDiscoveryManager.stopDiscovery()
    }

    fun refreshDiscovery() {
        mdnsDiscoveryManager.refreshDiscovery()
    }

    fun setConnectionType(type: ConnectionType) {
        if (_activeConnectionType.value != type) {
            _activeConnectionType.value = type
            _pendingCertificateVerification.value = null
            probeJob?.cancel()
            cancelReconnect()
            if (_connectionState.value.isOnline || _connectionState.value == ConnectionState.CONNECTING) {
                disconnect()
            }
            if (type == ConnectionType.USB) {
                currentHost = "127.0.0.1"
                candidateWifiHosts = listOf("127.0.0.1")
                currentFingerprint = usbPinStorage.getPinnedFingerprint()
                val usbStatus = usbConnectionManager.refreshStatus()
                if (usbStatus.isCableConnected) {
                    _connectionState.value = ConnectionState.USB_DETECTED
                    _diagnostics.value = "USB cable detected. Tap Connect to establish WSS reverse link."
                } else {
                    _connectionState.value = ConnectionState.DISCONNECTED
                    _diagnostics.value = "Connect phone to PC with USB cable."
                }
            } else {
                val pairedIp = secureTokenStorage.getPairedHost()?.takeIf { it.isNotBlank() && it != "127.0.0.1" }
                val knownPc = pairedIp?.let { trustedPcStorage.getTrustedPcForHost(it) }
                    ?: trustedPcStorage.getAllTrustedPcs().firstOrNull()
                if (knownPc != null) {
                    val addrs = knownPc.allAddresses().filter { it != "127.0.0.1" }
                    currentHost = addrs.firstOrNull() ?: pairedIp ?: "192.168.1.100"
                    candidateWifiHosts = addrs.ifEmpty { listOf(currentHost) }
                    currentPort = knownPc.port
                    currentFingerprint = knownPc.certificateFingerprint
                    currentTargetHostName = knownPc.hostName
                } else {
                    currentHost = pairedIp ?: "192.168.1.100"
                    candidateWifiHosts = listOf(currentHost)
                    currentFingerprint = null
                }
                _connectionState.value = ConnectionState.DISCONNECTED
                _diagnostics.value = null
            }
        }
    }

    fun connect(
        type: ConnectionType,
        host: String = "127.0.0.1",
        port: Int = 48920,
        expectedFingerprint: String? = null,
        candidateHosts: List<String>? = null,
        hostName: String? = null
    ) {
        userRequestedDisconnect = false
        isQrClaimConnectActive = false
        _pendingCertificateVerification.value = null
        probeJob?.cancel()
        cancelReconnect()
        webSocketManager.forceCancelForRetry()

        _activeConnectionType.value = type
        currentPort = port

        if (type == ConnectionType.USB) {
            currentHost = "127.0.0.1"
            candidateWifiHosts = listOf("127.0.0.1")
            activeCandidateIndex = 0
            triedHostsInPass = 1
            currentTargetHostName = hostName ?: "USB PC Console Agent"

            val status = usbConnectionManager.refreshStatus()
            if (!status.isCableConnected) {
                _connectionState.value = ConnectionState.DISCONNECTED
                _diagnostics.value = "No USB cable connection detected. Please connect your phone to the PC."
                return
            }
            if (!status.isAdbDebuggingEnabled) {
                _connectionState.value = ConnectionState.DEVICE_UNAUTHORIZED
                _diagnostics.value = "USB debugging is disabled. Enable Developer options > USB Debugging in Android Settings."
                return
            }

            val explicitOrAdbPin = FingerprintTrustManager.toColonHex(expectedFingerprint)
                ?: usbPinStorage.getPinnedFingerprint()

            if (explicitOrAdbPin != null) {
                currentFingerprint = explicitOrAdbPin
                _connectionState.value = ConnectionState.FORWARDING
                _diagnostics.value = "Connecting via verified WSS ADB tunnel (Check: ${FingerprintTrustManager.formatCheckCode(explicitOrAdbPin)})..."
                executeConnectionAttempt()
            } else {
                inspectCertificateBeforeTrust(
                    connectionType = ConnectionType.USB,
                    host = "127.0.0.1",
                    port = port,
                    hostName = "USB PC Console Agent",
                    candidates = listOf("127.0.0.1"),
                    mDnsClaimedFp = null
                )
            }
            return
        }

        // Wi-Fi / LAN mode: NEVER allow unpinned trust or automatic unknown cert trust
        val cleanHost = host.trim()
        val storedByExplicit = expectedFingerprint?.let { trustedPcStorage.getTrustedPcByFingerprint(it) }
        val storedByHost = trustedPcStorage.getTrustedPcForHost(cleanHost)
        val trustedMatch = storedByExplicit ?: storedByHost

        val hosts = ((listOf(cleanHost) + (candidateHosts ?: emptyList()) + (trustedMatch?.allAddresses() ?: emptyList())))
            .map { it.trim() }
            .filter { it.isNotEmpty() }
            .distinct()

        currentHost = hosts.firstOrNull() ?: cleanHost
        candidateWifiHosts = hosts
        activeCandidateIndex = 0
        triedHostsInPass = 1
        currentTargetHostName = hostName ?: trustedMatch?.hostName ?: cleanHost

        val verifiedPin = FingerprintTrustManager.toColonHex(expectedFingerprint)
            ?: trustedMatch?.let { FingerprintTrustManager.toColonHex(it.certificateFingerprint) }

        if (verifiedPin != null) {
            currentFingerprint = verifiedPin
            _connectionState.value = ConnectionState.CONNECTING
            _diagnostics.value = "Connecting securely via WSS to $currentHost:$port (Check: ${FingerprintTrustManager.formatCheckCode(verifiedPin)})..."
            executeConnectionAttempt()
        } else {
            // Manual IP connect without prior explicit verification: inspect and require confirmation
            inspectCertificateBeforeTrust(
                connectionType = ConnectionType.WIFI,
                host = currentHost,
                port = port,
                hostName = currentTargetHostName,
                candidates = hosts,
                mDnsClaimedFp = null
            )
        }
    }

    fun connectToTrustedPc(pc: TrustedPc) {
        val addrs = pc.allAddresses().filter { it != "127.0.0.1" }
        val primary = addrs.firstOrNull() ?: pc.ipAddress
        connect(
            type = ConnectionType.WIFI,
            host = primary,
            port = pc.port,
            expectedFingerprint = pc.certificateFingerprint,
            candidateHosts = addrs.ifEmpty { listOf(primary) },
            hostName = pc.hostName
        )
    }

    /**
     * Connects to a discovered mDNS host without blindly trusting the mDNS TXT fingerprint.
     * Already-trusted PCs connect immediately using stored fingerprint + saved multi-address list;
     * unknown hosts require explicit user verification against the AB12 CD34 check code.
     */
    fun connectToDiscoveredPc(pc: DiscoveredPc) {
        val trusted = trustedPcStorage.getTrustedPcByFingerprint(pc.certificateFingerprint)
        if (trusted != null) {
            val allHosts = (listOf(pc.ipAddress) + trusted.allAddresses()).distinct()
            trustedPcStorage.updatePcAddresses(
                fingerprint = trusted.certificateFingerprint,
                addresses = allHosts,
                preferredIp = pc.ipAddress,
                port = pc.port,
                hostName = pc.hostName
            )
            refreshTrustedPcs()
            connect(
                type = ConnectionType.WIFI,
                host = pc.ipAddress,
                port = pc.port,
                expectedFingerprint = trusted.certificateFingerprint,
                candidateHosts = allHosts,
                hostName = pc.hostName
            )
            return
        }

        // Security: mDNS alone cannot establish trust
        userRequestedDisconnect = false
        isQrClaimConnectActive = false
        cancelReconnect()
        webSocketManager.forceCancelForRetry()
        _activeConnectionType.value = ConnectionType.WIFI
        currentHost = pc.ipAddress
        currentPort = pc.port
        currentTargetHostName = pc.hostName
        candidateWifiHosts = listOf(pc.ipAddress)

        inspectCertificateBeforeTrust(
            connectionType = ConnectionType.WIFI,
            host = pc.ipAddress,
            port = pc.port,
            hostName = pc.hostName,
            candidates = listOf(pc.ipAddress),
            mDnsClaimedFp = FingerprintTrustManager.toColonHex(pc.certificateFingerprint)
        )
    }

    /**
     * Initiates a strictly pinned WSS connection using verified parameters scanned from a PC Console QR code.
     */
    fun connectForQrPairing(payload: QrPairingPayload) {
        userRequestedDisconnect = false
        isQrClaimConnectActive = true
        _pendingCertificateVerification.value = null
        probeJob?.cancel()
        cancelReconnect()
        webSocketManager.forceCancelForRetry()

        val validHosts = payload.hosts.filter { it.isNotBlank() }.distinct()
        if (validHosts.isEmpty()) {
            _connectionState.value = ConnectionState.CONNECTION_FAILED
            _diagnostics.value = "QR pairing payload contains no reachable host addresses."
            onTerminalTlsOrSweepFailure?.invoke("No usable private network addresses in QR payload.")
            return
        }

        _activeConnectionType.value = ConnectionType.WIFI
        candidateWifiHosts = validHosts
        activeCandidateIndex = 0
        triedHostsInPass = 1
        currentHost = validHosts[0]
        currentPort = payload.port
        currentFingerprint = payload.fingerprint
        currentTargetHostName = payload.pcName

        _connectionState.value = ConnectionState.CONNECTING
        _diagnostics.value = "Verifying pinned TLS certificate (${payload.checkCode}) at $currentHost:${payload.port}..."
        executeConnectionAttempt()
    }

    private fun inspectCertificateBeforeTrust(
        connectionType: ConnectionType,
        host: String,
        port: Int,
        hostName: String,
        candidates: List<String>,
        mDnsClaimedFp: String?
    ) {
        probeJob?.cancel()
        _connectionState.value = ConnectionState.CONNECTING
        _diagnostics.value = "Inspecting PC TLS certificate for $host:$port..."

        probeJob = scope.launch {
            val result = CertificateProbe.inspect(host, port)
            result.onSuccess { inspected ->
                _connectionState.value = ConnectionState.DISCONNECTED
                _diagnostics.value = "Verification required: Confirm check code ${inspected.checkCode} matches your PC."
                _pendingCertificateVerification.value = PendingCertificateVerification(
                    connectionType = connectionType,
                    host = host,
                    port = port,
                    hostName = hostName,
                    observedFingerprint = inspected.fingerprint,
                    checkCode = inspected.checkCode,
                    candidateHosts = candidates,
                    mDnsClaimedFingerprint = mDnsClaimedFp
                )
            }.onFailure { err ->
                if (connectionType == ConnectionType.USB) {
                    _connectionState.value = ConnectionState.ADB_UNAVAILABLE
                    _diagnostics.value = "Unable to inspect USB WSS tunnel at 127.0.0.1:$port: ${err.message}"
                } else {
                    _connectionState.value = ConnectionState.CONNECTION_FAILED
                    _diagnostics.value = "TLS certificate inspection failed for $host:$port: ${err.message}"
                }
            }
        }
    }

    fun confirmPendingCertificateVerification() {
        val pending = _pendingCertificateVerification.value ?: return
        _pendingCertificateVerification.value = null

        val normalizedFp = FingerprintTrustManager.toColonHex(pending.observedFingerprint) ?: return
        if (pending.connectionType == ConnectionType.USB) {
            usbPinStorage.savePinnedFingerprint(normalizedFp)
        } else {
            trustedPcStorage.saveTrustedPc(
                TrustedPc(
                    hostName = pending.hostName,
                    ipAddress = pending.host,
                    ipAddresses = pending.candidateHosts.ifEmpty { listOf(pending.host) },
                    port = pending.port,
                    certificateFingerprint = normalizedFp
                )
            )
            refreshTrustedPcs()
        }

        connect(
            type = pending.connectionType,
            host = pending.host,
            port = pending.port,
            expectedFingerprint = normalizedFp,
            candidateHosts = pending.candidateHosts,
            hostName = pending.hostName
        )
    }

    fun rejectPendingCertificateVerification() {
        _pendingCertificateVerification.value = null
        probeJob?.cancel()
        _connectionState.value = ConnectionState.DISCONNECTED
        _diagnostics.value = "Certificate verification cancelled. Untrusted PC was not saved."
    }

    private fun executeConnectionAttempt() {
        scope.launch {
            val fp = FingerprintTrustManager.toColonHex(currentFingerprint)
            if (fp == null) {
                _connectionState.value = ConnectionState.CONNECTION_FAILED
                _diagnostics.value = "Refusing connection without verified certificate fingerprint."
                logEvent("WARN", _activeConnectionType.value.name, "TLS_PIN_MISSING", "Blocked unpinned connection attempt")
                return@launch
            }

            val url = "wss://$currentHost:$currentPort/"
            logEvent(
                "INFO",
                _activeConnectionType.value.name,
                "CONNECT_REQUEST",
                "Connecting to $url (Check: ${FingerprintTrustManager.formatCheckCode(fp)})"
            )
            _connectionState.value = ConnectionState.CONNECTING
            webSocketManager.connect(url, expectedFingerprint = fp)
        }
    }

    fun disconnect() {
        userRequestedDisconnect = true
        isQrClaimConnectActive = false
        _pendingCertificateVerification.value = null
        probeJob?.cancel()
        cancelReconnect()
        webSocketManager.disconnect()
        _connectionState.value = ConnectionState.DISCONNECTED
        _diagnostics.value = "Disconnected by user."
        scope.launch {
            logEvent("INFO", _activeConnectionType.value.name, "DISCONNECT", "Disconnected by user")
        }
    }

    fun notifyAuthenticationStarted() {
        _connectionState.value = ConnectionState.AUTHENTICATING
        _diagnostics.value = "Authenticating cryptographic session with PC Agent..."
    }

    fun notifyAuthenticationSucceeded(
        hostName: String? = null,
        pcId: String? = null,
        addresses: List<String>? = null
    ) {
        reconnectAttempt = 0
        isQrClaimConnectActive = false
        triedHostsInPass = 1
        cancelReconnect()
        _connectionState.value = ConnectionState.CONNECTED

        val verifiedFp = FingerprintTrustManager.toColonHex(webSocketManager.verifiedFingerprint.value ?: currentFingerprint)
        if (_activeConnectionType.value == ConnectionType.USB) {
            if (verifiedFp != null) {
                usbPinStorage.savePinnedFingerprint(verifiedFp)
            }
            val check = FingerprintTrustManager.formatCheckCode(verifiedFp)
            _diagnostics.value = "Connected securely via USB WSS reverse tunnel (127.0.0.1:$currentPort, Check: $check)."
        } else {
            if (verifiedFp != null) {
                val cleanAddresses = addresses?.let { PrivateNetworkAddressFilter.filterUsablePrivateIPv4(it) }.orEmpty()
                val existing = trustedPcStorage.getTrustedPcByFingerprint(verifiedFp)
                val mergedHosts = (listOf(currentHost) + cleanAddresses + (existing?.allAddresses() ?: candidateWifiHosts))
                    .map { it.trim() }
                    .filter { it.isNotEmpty() }
                    .distinct()
                candidateWifiHosts = mergedHosts

                if (existing != null) {
                    trustedPcStorage.updatePcAddresses(
                        fingerprint = verifiedFp,
                        addresses = mergedHosts,
                        preferredIp = currentHost,
                        port = currentPort,
                        pcId = pcId,
                        hostName = hostName
                    )
                } else {
                    trustedPcStorage.saveTrustedPc(
                        TrustedPc(
                            hostName = hostName ?: currentTargetHostName,
                            ipAddress = currentHost,
                            ipAddresses = mergedHosts,
                            port = currentPort,
                            certificateFingerprint = verifiedFp,
                            pcId = pcId
                        )
                    )
                }
                refreshTrustedPcs()
            }
            val check = FingerprintTrustManager.formatCheckCode(verifiedFp)
            _diagnostics.value = "Connected securely via WSS ($currentHost:$currentPort, Check: $check)."
        }
    }

    fun notifyAuthenticationFailed(reason: String) {
        isQrClaimConnectActive = false
        cancelReconnect()
        _connectionState.value = ConnectionState.CONNECTION_FAILED
        _diagnostics.value = "Authentication failed: $reason"
    }

    fun removeTrustedPc(fingerprint: String) {
        trustedPcStorage.removeTrustedPc(fingerprint)
        refreshTrustedPcs()
    }

    private fun handleWebSocketStateChange(wsState: ConnectionState) {
        when (wsState) {
            ConnectionState.CONNECTED -> {
                reconnectAttempt = 0
                _connectionState.value = ConnectionState.AUTHENTICATING
                _diagnostics.value = "WSS TLS link verified. Authenticating session..."
            }
            ConnectionState.ERROR -> {
                val errorMsg = webSocketManager.lastError.value ?: "Connection refused"
                val isCertError = webSocketManager.lastErrorWasCertificateFailure

                if (isCertError) {
                    isQrClaimConnectActive = false
                    cancelReconnect()
                    _connectionState.value = ConnectionState.CONNECTION_FAILED
                    _diagnostics.value = "TLS Verification Rejected: $errorMsg"
                    onTerminalTlsOrSweepFailure?.invoke(errorMsg)
                    return
                }

                // Multi-address Wi-Fi failover across available PC addresses
                if (_activeConnectionType.value == ConnectionType.WIFI &&
                    candidateWifiHosts.size > 1 &&
                    triedHostsInPass < candidateWifiHosts.size &&
                    !userRequestedDisconnect
                ) {
                    activeCandidateIndex = (activeCandidateIndex + 1) % candidateWifiHosts.size
                    triedHostsInPass++
                    currentHost = candidateWifiHosts[activeCandidateIndex]
                    _diagnostics.value = "Address unreachable. Trying alternate PC address $currentHost:$currentPort..."
                    webSocketManager.forceCancelForRetry()
                    executeConnectionAttempt()
                    return
                }

                if (isQrClaimConnectActive) {
                    isQrClaimConnectActive = false
                    _connectionState.value = ConnectionState.CONNECTION_FAILED
                    _diagnostics.value = "Unable to reach PC at ${candidateWifiHosts.joinToString()}: $errorMsg"
                    onTerminalTlsOrSweepFailure?.invoke(_diagnostics.value ?: errorMsg)
                    return
                }

                if (_activeConnectionType.value == ConnectionType.USB) {
                    _connectionState.value = ConnectionState.ADB_UNAVAILABLE
                    _diagnostics.value = "Unable to connect to wss://127.0.0.1:$currentPort/. Error: $errorMsg"
                } else {
                    _connectionState.value = ConnectionState.CONNECTION_FAILED
                    _diagnostics.value = "Wi-Fi WSS connection failed to $currentHost:$currentPort. Error: $errorMsg"
                }
                scheduleReconnectIfEligible()
            }
            ConnectionState.DISCONNECTED -> {
                if (_connectionState.value.isOnline) {
                    _connectionState.value = ConnectionState.DISCONNECTED
                    if (!userRequestedDisconnect) {
                        _diagnostics.value = "Connection closed by host. Reconnecting..."
                        scheduleReconnectIfEligible()
                    }
                }
            }
            else -> { }
        }
    }

    private fun scheduleReconnectIfEligible() {
        if (userRequestedDisconnect || isQrClaimConnectActive) return

        // Respect the user's active transport choice (do not silently force Wi-Fi back into USB).
        if (_activeConnectionType.value == ConnectionType.USB) {
            val usbStatus = usbConnectionManager.refreshStatus()
            if (!usbStatus.isCableConnected || !usbStatus.isAdbDebuggingEnabled) {
                return
            }
        }

        cancelReconnect()
        reconnectAttempt++
        val delayMs = min(INITIAL_BACKOFF_MS * (1L shl (reconnectAttempt - 1)), MAX_BACKOFF_MS)

        if (_activeConnectionType.value == ConnectionType.WIFI && candidateWifiHosts.size > 1) {
            activeCandidateIndex = (activeCandidateIndex + 1) % candidateWifiHosts.size
            currentHost = candidateWifiHosts[activeCandidateIndex]
            triedHostsInPass = 1
        }

        _diagnostics.value = "Reconnecting to $currentHost:$currentPort in ${delayMs / 1000}s (Attempt $reconnectAttempt)..."

        reconnectJob = scope.launch {
            delay(delayMs)
            if (!userRequestedDisconnect && !_connectionState.value.isOnline) {
                _diagnostics.value = "Attempting WSS reconnection to $currentHost:$currentPort..."
                executeConnectionAttempt()
            }
        }
    }

    private fun cancelReconnect() {
        reconnectJob?.cancel()
        reconnectJob = null
    }

    private suspend fun logEvent(level: String, source: String, eventType: String, message: String) {
        try {
            database.eventLogDao().insert(
                EventLogEntity(
                    level = level,
                    source = source,
                    eventType = eventType,
                    message = message
                )
            )
        } catch (_: Exception) { }
    }
}
