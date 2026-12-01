package com.pcconsole.app.data.repository

import com.google.gson.Gson
import com.google.gson.JsonObject
import com.google.gson.JsonSyntaxException
import com.google.gson.reflect.TypeToken
import com.pcconsole.app.PCConsoleApplication
import com.pcconsole.app.data.connectivity.ConnectionManager
import com.pcconsole.app.data.connectivity.MdnsDiscoveryManager
import com.pcconsole.app.data.connectivity.PendingCertificateVerification
import com.pcconsole.app.data.connectivity.UsbConnectionManager
import com.pcconsole.app.data.local.AppDatabase
import com.pcconsole.app.data.model.ApplicationLaunchPayload
import com.pcconsole.app.data.model.AuthenticationRequestPayload
import com.pcconsole.app.data.model.AuthenticationSuccessPayload
import com.pcconsole.app.data.model.BrightnessPayload
import com.pcconsole.app.data.model.CommandResultPayload
import com.pcconsole.app.data.model.ConnectionState
import com.pcconsole.app.data.model.ConnectionType
import com.pcconsole.app.data.model.DiscoveredPc
import com.pcconsole.app.data.model.MessageTypes
import com.pcconsole.app.data.model.PairingChallengePayload
import com.pcconsole.app.data.model.PairingFailedPayload
import com.pcconsole.app.data.model.PairingQrClaimPayload
import com.pcconsole.app.data.model.PairingQrSuccessPayload
import com.pcconsole.app.data.model.PairingRequestPayload
import com.pcconsole.app.data.model.PairingSuccessPayload
import com.pcconsole.app.data.model.PairingVerifyPayload
import com.pcconsole.app.data.model.PowerActionPayload
import com.pcconsole.app.data.model.ProcessInfo
import com.pcconsole.app.data.model.ProcessKillPayload
import com.pcconsole.app.data.model.ProtocolMessage
import com.pcconsole.app.data.model.QrPairingParser
import com.pcconsole.app.data.model.QrPairingPayload
import com.pcconsole.app.data.model.QrParseResult
import com.pcconsole.app.data.model.RevokeDevicePayload
import com.pcconsole.app.data.model.SystemOverviewMetrics
import com.pcconsole.app.data.model.VolumePayload
import com.pcconsole.app.data.remote.WebSocketManager
import com.pcconsole.app.data.security.AuthenticationManager
import com.pcconsole.app.data.security.FingerprintTrustManager
import com.pcconsole.app.data.security.SecureTokenStorage
import com.pcconsole.app.data.security.TrustedPc
import com.pcconsole.app.data.security.TrustedPcStorage
import com.pcconsole.app.data.security.UsbPinStorage
import kotlinx.coroutines.CoroutineScope
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.SupervisorJob
import kotlinx.coroutines.flow.Flow
import kotlinx.coroutines.flow.MutableSharedFlow
import kotlinx.coroutines.flow.MutableStateFlow
import kotlinx.coroutines.flow.StateFlow
import kotlinx.coroutines.flow.asSharedFlow
import kotlinx.coroutines.flow.asStateFlow
import kotlinx.coroutines.launch
import java.util.UUID

class ConsoleRepositoryImpl(
    private val database: AppDatabase,
    private val secureTokenStorage: SecureTokenStorage = SecureTokenStorage(PCConsoleApplication.instance),
    private val trustedPcStorage: TrustedPcStorage = TrustedPcStorage(PCConsoleApplication.instance),
    private val usbPinStorage: UsbPinStorage = UsbPinStorage(PCConsoleApplication.instance),
    private val webSocketManager: WebSocketManager = WebSocketManager(),
    private val usbConnectionManager: UsbConnectionManager = UsbConnectionManager(PCConsoleApplication.instance),
    private val mdnsDiscoveryManager: MdnsDiscoveryManager = MdnsDiscoveryManager(PCConsoleApplication.instance, trustedPcStorage),
    private val connectionManager: ConnectionManager = ConnectionManager(
        usbConnectionManager,
        webSocketManager,
        secureTokenStorage,
        trustedPcStorage,
        mdnsDiscoveryManager,
        database,
        usbPinStorage
    )
) : ConsoleRepository {

    private val scope = CoroutineScope(SupervisorJob() + Dispatchers.IO)
    private val gson = Gson()

    override val connectionState: StateFlow<ConnectionState> = connectionManager.connectionState
    override val activeConnectionType: StateFlow<ConnectionType> = connectionManager.activeConnectionType
    override val connectionDiagnostics: StateFlow<String?> = connectionManager.diagnostics
    override val isUsbCableConnected: StateFlow<Boolean> = usbConnectionManager.isUsbCableConnected
    override val isUsbDebuggingEnabled: StateFlow<Boolean> = usbConnectionManager.isAdbDebuggingEnabled

    override val discoveredPcs: StateFlow<List<DiscoveredPc>> = connectionManager.discoveredPcs
    override val isDiscovering: StateFlow<Boolean> = connectionManager.isDiscovering
    override val trustedPcs: StateFlow<List<TrustedPc>> = connectionManager.trustedPcs
    override val isTlsActive: StateFlow<Boolean> = connectionManager.isTlsActive
    override val verifiedFingerprint: StateFlow<String?> = connectionManager.verifiedFingerprint
    override val pendingCertificateVerification: StateFlow<PendingCertificateVerification?> =
        connectionManager.pendingCertificateVerification

    override fun startPcDiscovery() = connectionManager.startDiscovery()
    override fun stopPcDiscovery() = connectionManager.stopDiscovery()
    override fun refreshPcDiscovery() = connectionManager.refreshDiscovery()
    override suspend fun connectToDiscoveredPc(pc: DiscoveredPc) = connectionManager.connectToDiscoveredPc(pc)
    override suspend fun connectToTrustedPc(pc: TrustedPc) = connectionManager.connectToTrustedPc(pc)
    override suspend fun removeTrustedPc(fingerprint: String) = connectionManager.removeTrustedPc(fingerprint)
    override suspend fun confirmCertificateVerification() = connectionManager.confirmPendingCertificateVerification()
    override suspend fun rejectCertificateVerification() = connectionManager.rejectPendingCertificateVerification()

    private val _metricsFlow = MutableStateFlow(SystemOverviewMetrics())
    override val metricsFlow: Flow<SystemOverviewMetrics> = _metricsFlow.asStateFlow()

    private val _processListFlow = MutableStateFlow<List<ProcessInfo>>(emptyList())
    override val processListFlow: Flow<List<ProcessInfo>> = _processListFlow.asStateFlow()

    private val _isPaired = MutableStateFlow(secureTokenStorage.isPaired())
    override val isPaired: StateFlow<Boolean> = _isPaired.asStateFlow()

    private val _pairingStatus = MutableStateFlow<PairingStatus>(PairingStatus.Idle)
    override val pairingStatus: StateFlow<PairingStatus> = _pairingStatus.asStateFlow()

    private val _qrPairingState = MutableStateFlow<QrPairingUiState>(QrPairingUiState.Idle)
    override val qrPairingState: StateFlow<QrPairingUiState> = _qrPairingState.asStateFlow()

    private val _commandResultFlow = MutableSharedFlow<CommandResultPayload>(extraBufferCapacity = 20)
    override val commandResultFlow: Flow<CommandResultPayload> = _commandResultFlow.asSharedFlow()

    private val _masterVolume = MutableStateFlow(68f)
    override val masterVolume: StateFlow<Float> = _masterVolume.asStateFlow()

    private val _isMuted = MutableStateFlow(false)
    override val isMuted: StateFlow<Boolean> = _isMuted.asStateFlow()

    private val _displayBrightness = MutableStateFlow(85f)
    override val displayBrightness: StateFlow<Float> = _displayBrightness.asStateFlow()

    private var activeChallengeHex: String? = null
    private var activeSaltHex: String? = null
    private var pendingPin: String? = null
    private var pendingQrPayload: QrPairingPayload? = null

    init {
        connectionManager.onTerminalTlsOrSweepFailure = { reason ->
            if (pendingQrPayload != null) {
                pendingQrPayload = null
                _qrPairingState.value = QrPairingUiState.Error(reason, canRetry = true)
            }
        }

        scope.launch {
            webSocketManager.connectionState.collect { wsState ->
                if (wsState == ConnectionState.CONNECTED) {
                    onWebSocketConnected()
                }
            }
        }

        scope.launch {
            webSocketManager.incomingMessages.collect { raw ->
                parseAndDispatchMessage(raw)
            }
        }
    }

    override fun setConnectionType(type: ConnectionType) {
        connectionManager.setConnectionType(type)
    }

    override fun refreshUsbStatus() {
        usbConnectionManager.refreshStatus()
    }

    override fun getDeviceId(): String = secureTokenStorage.getDeviceId()

    override fun getPairedHost(): String? = secureTokenStorage.getPairedHost()

    override suspend fun connect(type: ConnectionType, host: String, port: Int) {
        val targetHost = if (type == ConnectionType.USB) "127.0.0.1" else host
        connectionManager.connect(type, targetHost, port)
    }

    override suspend fun disconnect() {
        pendingQrPayload = null
        _pairingStatus.value = PairingStatus.Idle
        connectionManager.disconnect()
    }

    override fun handleScannedQrUri(rawUri: String) {
        when (val result = QrPairingParser.parseAndValidate(rawUri)) {
            is QrParseResult.Valid -> {
                pendingQrPayload = null
                _qrPairingState.value = QrPairingUiState.Confirming(result.payload)
            }
            is QrParseResult.Invalid -> {
                pendingQrPayload = null
                _qrPairingState.value = QrPairingUiState.Error(result.message, canRetry = false)
            }
        }
    }

    override suspend fun confirmAndClaimQrPairing() {
        val payload = when (val st = _qrPairingState.value) {
            is QrPairingUiState.Confirming -> st.payload
            else -> return
        }

        if (System.currentTimeMillis() >= payload.expiresAtMillis) {
            pendingQrPayload = null
            _qrPairingState.value = QrPairingUiState.Error(
                "This QR pairing code has expired (5-minute limit). Generate a new QR code on your PC.",
                canRetry = false
            )
            return
        }

        pendingQrPayload = payload
        _qrPairingState.value = QrPairingUiState.Claiming(
            payload = payload,
            stage = "Verifying certificate (${payload.checkCode}) via pinned WSS..."
        )
        connectionManager.connectForQrPairing(payload)
    }

    override fun cancelQrPairing() {
        if (pendingQrPayload != null) {
            pendingQrPayload = null
            connectionManager.disconnect()
        }
        _qrPairingState.value = QrPairingUiState.Idle
    }

    override suspend fun startPairing() {
        _pairingStatus.value = PairingStatus.Idle
        val request = ProtocolMessage(
            type = MessageTypes.PAIRING_REQUEST,
            id = UUID.randomUUID().toString(),
            payload = PairingRequestPayload(
                deviceId = secureTokenStorage.getDeviceId(),
                deviceName = secureTokenStorage.getDeviceName()
            )
        )
        webSocketManager.send(gson.toJson(request))
    }

    override suspend fun submitPairingPin(pin: String) {
        val challenge = activeChallengeHex
        val salt = activeSaltHex
        if (challenge == null || salt == null) {
            _pairingStatus.value = PairingStatus.Error("No active pairing challenge from PC", 5, 0)
            return
        }

        pendingPin = pin
        _pairingStatus.value = PairingStatus.Verifying

        val proof = AuthenticationManager.computePairingProof(
            pin = pin,
            saltHex = salt,
            challengeHex = challenge,
            deviceId = secureTokenStorage.getDeviceId()
        )

        val verifyMsg = ProtocolMessage(
            type = MessageTypes.PAIRING_VERIFY,
            id = UUID.randomUUID().toString(),
            payload = PairingVerifyPayload(
                deviceId = secureTokenStorage.getDeviceId(),
                proof = proof
            )
        )
        webSocketManager.send(gson.toJson(verifyMsg))
    }

    override suspend fun revokeDeviceTrust() {
        val deviceId = secureTokenStorage.getDeviceId()
        val revokeMsg = ProtocolMessage(
            type = MessageTypes.REVOKE_DEVICE_REQUEST,
            id = UUID.randomUUID().toString(),
            payload = RevokeDevicePayload(deviceId = deviceId)
        )
        webSocketManager.send(gson.toJson(revokeMsg))

        secureTokenStorage.clearCredentials()
        _isPaired.value = false
        _pairingStatus.value = PairingStatus.Idle
        disconnect()
    }

    override suspend fun executePowerAction(action: String, confirmed: Boolean): Boolean {
        val msg = ProtocolMessage(
            type = MessageTypes.POWER_ACTION,
            id = UUID.randomUUID().toString(),
            payload = PowerActionPayload(action = action, confirmed = confirmed)
        )
        return webSocketManager.send(gson.toJson(msg))
    }

    override suspend fun lockPc(): Boolean {
        val msg = ProtocolMessage(
            type = MessageTypes.LOCK_PC,
            id = UUID.randomUUID().toString(),
            payload = PowerActionPayload(action = "lock", confirmed = true)
        )
        return webSocketManager.send(gson.toJson(msg))
    }

    override suspend fun setVolume(volumePercent: Float, isMuted: Boolean?): Boolean {
        val msg = ProtocolMessage(
            type = MessageTypes.SET_VOLUME,
            id = UUID.randomUUID().toString(),
            payload = VolumePayload(volumePercent = volumePercent, isMuted = isMuted)
        )
        _masterVolume.value = volumePercent
        if (isMuted != null) _isMuted.value = isMuted
        return webSocketManager.send(gson.toJson(msg))
    }

    override suspend fun getVolume(): Boolean {
        val msg = ProtocolMessage(
            type = MessageTypes.GET_VOLUME,
            id = UUID.randomUUID().toString(),
            payload = Unit
        )
        return webSocketManager.send(gson.toJson(msg))
    }

    override suspend fun setBrightness(brightnessPercent: Int): Boolean {
        val msg = ProtocolMessage(
            type = MessageTypes.SET_BRIGHTNESS,
            id = UUID.randomUUID().toString(),
            payload = BrightnessPayload(brightnessPercent = brightnessPercent)
        )
        _displayBrightness.value = brightnessPercent.toFloat()
        return webSocketManager.send(gson.toJson(msg))
    }

    override suspend fun getBrightness(): Boolean {
        val msg = ProtocolMessage(
            type = MessageTypes.GET_BRIGHTNESS,
            id = UUID.randomUUID().toString(),
            payload = Unit
        )
        return webSocketManager.send(gson.toJson(msg))
    }

    override suspend fun killProcess(pid: Int, force: Boolean): Boolean {
        val msg = ProtocolMessage(
            type = MessageTypes.PROCESS_KILL_COMMAND,
            id = UUID.randomUUID().toString(),
            payload = ProcessKillPayload(pid = pid, force = force)
        )
        return webSocketManager.send(gson.toJson(msg))
    }

    override suspend fun launchApplication(appKey: String): Boolean {
        val msg = ProtocolMessage(
            type = MessageTypes.APPLICATION_LAUNCH,
            id = UUID.randomUUID().toString(),
            payload = ApplicationLaunchPayload(appKey = appKey)
        )
        return webSocketManager.send(gson.toJson(msg))
    }

    override suspend fun requestProcessList(): Boolean {
        val msg = ProtocolMessage(
            type = MessageTypes.PROCESS_LIST_REQUEST,
            id = UUID.randomUUID().toString(),
            payload = Unit
        )
        return webSocketManager.send(gson.toJson(msg))
    }

    override suspend fun sendPing() {
        webSocketManager.send("{\"type\":\"PING\",\"timestamp\":${System.currentTimeMillis()}}")
    }

    // ─── WebSocket Connection & Authentication ──────────────────────────────

    private fun onWebSocketConnected() {
        val qrPayload = pendingQrPayload
        if (qrPayload != null) {
            val verifiedFp = FingerprintTrustManager.toColonHex(webSocketManager.verifiedFingerprint.value)
            val expectedFp = FingerprintTrustManager.toColonHex(qrPayload.fingerprint)
            if (verifiedFp == null || expectedFp == null || !verifiedFp.equals(expectedFp, ignoreCase = true)) {
                pendingQrPayload = null
                _qrPairingState.value = QrPairingUiState.Error(
                    "Certificate verification failed before submitting pairing code.",
                    canRetry = false
                )
                connectionManager.disconnect()
                return
            }

            _qrPairingState.value = QrPairingUiState.Claiming(
                payload = qrPayload,
                stage = "Certificate verified (${qrPayload.checkCode}). Completing device key exchange..."
            )
            val claimMsg = ProtocolMessage(
                type = MessageTypes.PAIRING_QR_CLAIM,
                id = UUID.randomUUID().toString(),
                payload = PairingQrClaimPayload(
                    deviceId = secureTokenStorage.getDeviceId(),
                    deviceName = secureTokenStorage.getDeviceName(),
                    code = qrPayload.oneTimeCode
                )
            )
            webSocketManager.send(gson.toJson(claimMsg))
            return
        }

        if (secureTokenStorage.isPaired()) {
            val secret = secureTokenStorage.getDeviceSecret()
            if (secret != null) {
                connectionManager.notifyAuthenticationStarted()
                val deviceId = secureTokenStorage.getDeviceId()
                val timestamp = System.currentTimeMillis()
                val nonce = UUID.randomUUID().toString()
                val signature = AuthenticationManager.computeAuthSignature(secret, deviceId, timestamp, nonce)

                val authMsg = ProtocolMessage(
                    type = MessageTypes.AUTHENTICATION_REQUEST,
                    id = UUID.randomUUID().toString(),
                    payload = AuthenticationRequestPayload(
                        deviceId = deviceId,
                        timestamp = timestamp,
                        nonce = nonce,
                        signature = signature
                    )
                )
                webSocketManager.send(gson.toJson(authMsg))
                return
            }
        }

        // Unpaired device over verified WSS tunnel: ready for PIN pairing
        connectionManager.notifyAuthenticationSucceeded()
        _isPaired.value = false
    }

    // ─── Message Parsing ────────────────────────────────────────────────────

    private fun parseAndDispatchMessage(raw: String) {
        try {
            val envelope = gson.fromJson(raw, JsonObject::class.java) ?: return
            val type = envelope.get("type")?.asString ?: return
            val payload = envelope.get("payload") ?: return

            when (type) {
                MessageTypes.METRICS_UPDATE -> {
                    val metrics = gson.fromJson(payload, SystemOverviewMetrics::class.java)
                    if (metrics != null) {
                        _metricsFlow.value = metrics
                    }
                }

                MessageTypes.PROCESS_LIST_RESPONSE -> {
                    val obj = payload.asJsonObject
                    val processesJson = obj?.get("processes")
                    if (processesJson != null) {
                        val type2 = object : TypeToken<List<ProcessInfo>>() {}.type
                        val processes: List<ProcessInfo>? = gson.fromJson(processesJson, type2)
                        if (processes != null) {
                            _processListFlow.value = processes
                        }
                    }
                }

                MessageTypes.AUTHENTICATION_SUCCESS -> {
                    val authSuccess = gson.fromJson(payload, AuthenticationSuccessPayload::class.java)
                    if (authSuccess != null) {
                        secureTokenStorage.saveSessionToken(authSuccess.sessionToken)
                        connectionManager.notifyAuthenticationSucceeded(
                            hostName = authSuccess.serverName,
                            pcId = authSuccess.pcId,
                            addresses = authSuccess.addresses
                        )
                        _isPaired.value = true
                        scope.launch {
                            getVolume()
                            getBrightness()
                            requestProcessList()
                        }
                    }
                }

                MessageTypes.AUTHENTICATION_FAILED -> {
                    val reason = payload.asJsonObject?.get("reason")?.asString ?: "AUTH_FAILED"
                    if (reason == "DEVICE_NOT_PAIRED" || reason == "DEVICE_REVOKED") {
                        secureTokenStorage.clearCredentials()
                        _isPaired.value = false
                    }
                    connectionManager.notifyAuthenticationFailed(reason)
                }

                MessageTypes.PAIRING_CHALLENGE -> {
                    val challengePayload = gson.fromJson(payload, PairingChallengePayload::class.java)
                    if (challengePayload != null) {
                        activeChallengeHex = challengePayload.challenge
                        activeSaltHex = challengePayload.salt
                        _pairingStatus.value = PairingStatus.WaitingForPin
                    }
                }

                MessageTypes.PAIRING_QR_SUCCESS -> {
                    val qrSuccess = gson.fromJson(payload, PairingQrSuccessPayload::class.java)
                    val qr = pendingQrPayload
                    pendingQrPayload = null

                    if (qrSuccess != null && qr != null) {
                        try {
                            val secret = AuthenticationManager.decryptDeviceSecret(
                                encryptedPayloadBase64 = qrSuccess.encryptedDeviceSecret,
                                pin = qr.oneTimeCode,
                                saltHex = qrSuccess.salt
                            )
                            val connectedHost = connectionManager.getCurrentHost()
                            secureTokenStorage.saveDeviceCredentials(secret, connectedHost)
                            secureTokenStorage.saveSessionToken(qrSuccess.sessionToken)

                            val allHosts = (listOf(connectedHost) + (qrSuccess.addresses ?: emptyList()) + qr.hosts)
                                .map { it.trim() }
                                .filter { it.isNotEmpty() }
                                .distinct()

                            val resolvedName = qrSuccess.serverName ?: qr.pcName
                            val resolvedPcId = qrSuccess.pcId ?: qr.pcId

                            trustedPcStorage.saveTrustedPc(
                                TrustedPc(
                                    hostName = resolvedName,
                                    ipAddress = connectedHost,
                                    ipAddresses = allHosts,
                                    port = qr.port,
                                    certificateFingerprint = qr.fingerprint,
                                    pcId = resolvedPcId
                                )
                            )

                            _isPaired.value = true
                            connectionManager.notifyAuthenticationSucceeded(
                                hostName = resolvedName,
                                pcId = resolvedPcId,
                                addresses = allHosts
                            )
                            _qrPairingState.value = QrPairingUiState.Success(resolvedName, qr.checkCode)
                            scope.launch {
                                getVolume()
                                getBrightness()
                                requestProcessList()
                            }
                        } catch (e: Exception) {
                            _qrPairingState.value = QrPairingUiState.Error(
                                "Failed to decrypt PC device secret: ${e.message}",
                                canRetry = false
                            )
                            connectionManager.disconnect()
                        }
                    }
                }

                MessageTypes.PAIRING_SUCCESS -> {
                    val successPayload = gson.fromJson(payload, PairingSuccessPayload::class.java)
                    val pin = pendingPin
                    val salt = activeSaltHex

                    if (successPayload != null && pin != null && salt != null) {
                        try {
                            val secret = AuthenticationManager.decryptDeviceSecret(
                                encryptedPayloadBase64 = successPayload.encryptedDeviceSecret,
                                pin = pin,
                                saltHex = salt
                            )
                            secureTokenStorage.saveDeviceCredentials(secret, connectionManager.getCurrentHost())
                            secureTokenStorage.saveSessionToken(successPayload.sessionToken)

                            _isPaired.value = true
                            connectionManager.notifyAuthenticationSucceeded(
                                hostName = successPayload.serverName,
                                pcId = successPayload.pcId,
                                addresses = successPayload.addresses
                            )
                            _pairingStatus.value = PairingStatus.Success
                            scope.launch {
                                getVolume()
                                getBrightness()
                                requestProcessList()
                            }
                        } catch (e: Exception) {
                            _pairingStatus.value = PairingStatus.Error("Failed to decrypt device secret: ${e.message}", 0, 0)
                        } finally {
                            pendingPin = null
                            activeChallengeHex = null
                            activeSaltHex = null
                        }
                    }
                }

                MessageTypes.PAIRING_FAILED -> {
                    val failPayload = gson.fromJson(payload, PairingFailedPayload::class.java)
                    val reason = failPayload?.reason ?: "PAIRING_FAILED"
                    val attempts = failPayload?.attemptsRemaining ?: 0
                    val lockout = failPayload?.lockoutSeconds ?: 0

                    if (pendingQrPayload != null) {
                        pendingQrPayload = null
                        _qrPairingState.value = QrPairingUiState.Error(
                            formatQrPairingError(reason, attempts, lockout),
                            canRetry = false
                        )
                        connectionManager.disconnect()
                    } else {
                        _pairingStatus.value = PairingStatus.Error(reason, attempts, lockout)
                        pendingPin = null
                    }
                }

                MessageTypes.SESSION_REVOKED -> {
                    secureTokenStorage.clearCredentials()
                    _isPaired.value = false
                    connectionManager.disconnect()
                }

                MessageTypes.COMMAND_SUCCESS,
                MessageTypes.COMMAND_FAILED,
                MessageTypes.COMMAND_REJECTED -> {
                    val result = gson.fromJson(payload, CommandResultPayload::class.java)
                    if (result != null) {
                        _commandResultFlow.tryEmit(result)

                        if ((result.commandType == MessageTypes.SET_VOLUME || result.commandType == MessageTypes.GET_VOLUME) && result.success) {
                            val dataObj = if (payload.isJsonObject) payload.asJsonObject.get("data") else null
                            if (dataObj != null && dataObj.isJsonObject) {
                                val vol = dataObj.asJsonObject.get("volumePercent")?.asFloat
                                val muted = dataObj.asJsonObject.get("isMuted")?.asBoolean
                                if (vol != null) _masterVolume.value = vol
                                if (muted != null) _isMuted.value = muted
                            }
                        }

                        if ((result.commandType == MessageTypes.SET_BRIGHTNESS || result.commandType == MessageTypes.GET_BRIGHTNESS) && result.success) {
                            val dataObj = if (payload.isJsonObject) payload.asJsonObject.get("data") else null
                            if (dataObj != null && dataObj.isJsonObject) {
                                val b = dataObj.asJsonObject.get("brightnessPercent")?.asFloat
                                if (b != null) _displayBrightness.value = b
                            }
                        }

                        if (result.commandType == MessageTypes.PROCESS_LIST_REQUEST && result.success) {
                            val dataObj = if (payload.isJsonObject) payload.asJsonObject.get("data") else null
                            if (dataObj != null && dataObj.isJsonArray) {
                                val type2 = object : TypeToken<List<ProcessInfo>>() {}.type
                                val processes: List<ProcessInfo>? = gson.fromJson(dataObj, type2)
                                if (processes != null) {
                                    _processListFlow.value = processes
                                }
                            }
                        }
                    }
                }

                MessageTypes.PING -> {
                    webSocketManager.send("{\"type\":\"PONG\",\"timestamp\":${System.currentTimeMillis()}}")
                }

                else -> { }
            }
        } catch (_: JsonSyntaxException) {
            // Malformed JSON - ignore
        } catch (_: Exception) {
            // Other parse errors - ignore
        }
    }

    private fun formatQrPairingError(reason: String, attemptsRemaining: Int, lockoutSeconds: Int): String =
        when (reason) {
            "QR_CODE_EXPIRED" -> "One-time QR pairing code has expired or was already claimed. Generate a new QR code on PC."
            "INVALID_QR_CODE" -> "Invalid QR pairing code. Attempts remaining before lockout: $attemptsRemaining."
            "MAX_ATTEMPTS_EXCEEDED", "LOCKOUT_ACTIVE" -> "Pairing locked out for ${lockoutSeconds}s due to repeated invalid attempts."
            else -> "QR pairing failed ($reason)."
        }
}
