package com.pcconsole.app.ui.viewmodel

import androidx.lifecycle.ViewModel
import androidx.lifecycle.ViewModelProvider
import androidx.lifecycle.viewModelScope
import com.pcconsole.app.data.demo.DemoDataProvider
import com.pcconsole.app.data.model.ConnectionState
import com.pcconsole.app.data.model.ConnectionType
import com.pcconsole.app.data.model.ProcessInfo
import com.pcconsole.app.data.model.SystemOverviewMetrics
import com.pcconsole.app.data.repository.ConsoleRepository
import com.pcconsole.app.data.security.TrustedPc
import kotlinx.coroutines.Job
import kotlinx.coroutines.delay
import kotlinx.coroutines.flow.MutableStateFlow
import kotlinx.coroutines.flow.StateFlow
import kotlinx.coroutines.flow.asStateFlow
import kotlinx.coroutines.flow.update
import kotlinx.coroutines.isActive
import kotlinx.coroutines.launch
import kotlin.random.Random

class ConsoleViewModel(
    private val repository: ConsoleRepository
) : ViewModel() {

    private val _uiState = MutableStateFlow(ConsoleUiState())
    val uiState: StateFlow<ConsoleUiState> = _uiState.asStateFlow()

    private var demoJob: Job? = null

    init {
        _uiState.update {
            it.copy(
                deviceId = repository.getDeviceId(),
                isPaired = repository.isPaired.value,
                pairedHost = repository.getPairedHost()
            )
        }

        // Collect repository state flows
        viewModelScope.launch {
            repository.connectionState.collect { state ->
                _uiState.update { current ->
                    current.copy(connectionState = state)
                }
            }
        }

        viewModelScope.launch {
            repository.isPaired.collect { paired ->
                _uiState.update { it.copy(isPaired = paired, pairedHost = repository.getPairedHost()) }
            }
        }

        viewModelScope.launch {
            repository.pairingStatus.collect { status ->
                _uiState.update { it.copy(pairingStatus = status) }
                if (status is com.pcconsole.app.data.repository.PairingStatus.Success) {
                    _uiState.update {
                        it.copy(
                            isPairingDialogVisible = false,
                            pairingInputPin = "",
                            userNotice = "Device successfully paired and trusted!"
                        )
                    }
                }
            }
        }

        viewModelScope.launch {
            repository.metricsFlow.collect { metrics ->
                if (!_uiState.value.isDemoMode) {
                    _uiState.update { state ->
                        val history = state.history
                        val cpuLoad = metrics.cpu.totalLoadPercent
                        val gpuLoad = metrics.gpu.coreLoadPercent
                        val ramUsedPercent = metrics.memory.usedPercent
                        val cpuTemp = metrics.cpu.averageTemperatureCelsius ?: 50f
                        val gpuTemp = metrics.gpu.temperatureCelsius ?: 0f
                        val netDown = (metrics.networkList.firstOrNull()?.bytesReceivedPerSec ?: 0L) / 1_000_000f
                        val netUp = (metrics.networkList.firstOrNull()?.bytesSentPerSec ?: 0L) / 1_000_000f

                        val newCpuHistory = (history.cpuUsageHistory + cpuLoad).takeLast(60)
                        val newGpuHistory = (history.gpuUsageHistory + gpuLoad).takeLast(60)
                        val newRamHistory = (history.ramUsageHistory + ramUsedPercent).takeLast(60)
                        val newCpuTempHistory = (history.cpuTempHistory + cpuTemp).takeLast(60)
                        val newGpuTempHistory = (history.gpuTempHistory + gpuTemp).takeLast(60)
                        val newNetDown = (history.networkDownloadHistory + netDown).takeLast(60)
                        val newNetUp = (history.networkUploadHistory + netUp).takeLast(60)

                        val gaming = state.gamingStats.copy(
                            cpuUsagePercent = cpuLoad,
                            cpuTempCelsius = if (cpuTemp > 0) cpuTemp else state.gamingStats.cpuTempCelsius,
                            gpuUsagePercent = gpuLoad,
                            gpuTempCelsius = if (gpuTemp > 0) gpuTemp else state.gamingStats.gpuTempCelsius,
                            vramUsedMb = metrics.gpu.memoryUsedMb,
                            vramTotalMb = metrics.gpu.memoryTotalMb,
                            ramUsedMb = metrics.memory.usedBytes / (1024L * 1024L)
                        )

                        state.copy(
                            metrics = metrics,
                            gamingStats = gaming,
                            history = history.copy(
                                cpuUsageHistory = newCpuHistory,
                                gpuUsageHistory = newGpuHistory,
                                ramUsageHistory = newRamHistory,
                                cpuTempHistory = newCpuTempHistory,
                                gpuTempHistory = newGpuTempHistory,
                                networkDownloadHistory = newNetDown,
                                networkUploadHistory = newNetUp
                            )
                        )
                    }
                }
            }
        }

        viewModelScope.launch {
            repository.processListFlow.collect { processes ->
                if (!_uiState.value.isDemoMode) {
                    _uiState.update { it.copy(processes = processes) }
                }
            }
        }

        viewModelScope.launch {
            repository.masterVolume.collect { vol ->
                if (!_uiState.value.isDemoMode) {
                    _uiState.update { it.copy(masterVolume = vol) }
                }
            }
        }

        viewModelScope.launch {
            repository.isMuted.collect { muted ->
                if (!_uiState.value.isDemoMode) {
                    _uiState.update { it.copy(isMuted = muted) }
                }
            }
        }

        viewModelScope.launch {
            repository.displayBrightness.collect { brightness ->
                if (!_uiState.value.isDemoMode) {
                    _uiState.update { it.copy(displayBrightness = brightness) }
                }
            }
        }

        viewModelScope.launch {
            repository.commandResultFlow.collect { result ->
                val notice = if (result.success) {
                    result.message
                } else {
                    "Command failed: ${result.message}"
                }
                _uiState.update { it.copy(userNotice = notice) }
            }
        }

        viewModelScope.launch {
            repository.isUsbCableConnected.collect { connected ->
                _uiState.update { it.copy(isUsbCableConnected = connected) }
            }
        }

        viewModelScope.launch {
            repository.isUsbDebuggingEnabled.collect { enabled ->
                _uiState.update { it.copy(isUsbDebuggingEnabled = enabled) }
            }
        }

        viewModelScope.launch {
            repository.connectionDiagnostics.collect { diag ->
                _uiState.update { it.copy(connectionDiagnostics = diag) }
            }
        }

        viewModelScope.launch {
            repository.discoveredPcs.collect { pcs ->
                _uiState.update { it.copy(discoveredPcs = pcs) }
            }
        }

        viewModelScope.launch {
            repository.isDiscovering.collect { discovering ->
                _uiState.update { it.copy(isDiscoveringPcs = discovering) }
            }
        }

        viewModelScope.launch {
            repository.activeConnectionType.collect { activeType ->
                _uiState.update { current ->
                    val nextHost = if (activeType == ConnectionType.USB) {
                        "127.0.0.1"
                    } else if (current.host == "127.0.0.1" || current.host.isBlank() || current.host == "192.168.1.100") {
                        resolvePreferredWifiHost(current.trustedPcs, current.pairedHost, current.host)
                    } else {
                        current.host
                    }
                    val nextPort = if (activeType == ConnectionType.WIFI && current.trustedPcs.isNotEmpty()) {
                        current.trustedPcs.first().port.toString()
                    } else {
                        current.port
                    }
                    current.copy(connectionType = activeType, host = nextHost, port = nextPort)
                }
            }
        }

        viewModelScope.launch {
            repository.trustedPcs.collect { trusted ->
                _uiState.update { current ->
                    val shouldUpdateHost = current.connectionType == ConnectionType.WIFI &&
                        (current.host.isBlank() || current.host == "127.0.0.1" || current.host == "192.168.1.100")
                    val resolvedHost = if (shouldUpdateHost) {
                        resolvePreferredWifiHost(trusted, current.pairedHost, current.host)
                    } else {
                        current.host
                    }
                    val resolvedPort = if (shouldUpdateHost && trusted.isNotEmpty()) {
                        trusted.first().port.toString()
                    } else {
                        current.port
                    }
                    current.copy(trustedPcs = trusted, host = resolvedHost, port = resolvedPort)
                }
            }
        }

        viewModelScope.launch {
            repository.isTlsActive.collect { tls ->
                _uiState.update { it.copy(isTlsActive = tls) }
            }
        }

        viewModelScope.launch {
            repository.verifiedFingerprint.collect { fp ->
                _uiState.update { it.copy(verifiedFingerprint = fp) }
            }
        }

        viewModelScope.launch {
            repository.pendingCertificateVerification.collect { pending ->
                _uiState.update { it.copy(pendingCertificateVerification = pending) }
            }
        }

        viewModelScope.launch {
            repository.qrPairingState.collect { qrState ->
                _uiState.update { current ->
                    val notice = if (qrState is com.pcconsole.app.data.repository.QrPairingUiState.Success) {
                        "Paired securely with ${qrState.pcName} (${qrState.checkCode})!"
                    } else {
                        current.userNotice
                    }
                    current.copy(
                        qrPairingState = qrState,
                        userNotice = notice
                    )
                }
            }
        }
    }

    // --- Connection Handling ---
    fun setConnectionType(type: ConnectionType) {
        repository.setConnectionType(type)
        _uiState.update { current ->
            if (type == ConnectionType.USB) {
                current.copy(
                    connectionType = type,
                    host = "127.0.0.1"
                )
            } else {
                val trusted = current.trustedPcs
                val resolvedHost = resolvePreferredWifiHost(trusted, current.pairedHost, current.host)
                val resolvedPort = trusted.firstOrNull()?.port?.toString() ?: current.port
                current.copy(
                    connectionType = type,
                    host = resolvedHost,
                    port = resolvedPort
                )
            }
        }
    }

    fun connectToTrustedPc(pc: TrustedPc) {
        viewModelScope.launch {
            if (_uiState.value.isDemoMode) {
                setDemoMode(false)
            }
            val primary = pc.allAddresses().firstOrNull { it != "127.0.0.1" } ?: pc.ipAddress
            _uiState.update {
                it.copy(
                    host = primary,
                    port = pc.port.toString(),
                    connectionType = ConnectionType.WIFI
                )
            }
            try {
                repository.connectToTrustedPc(pc)
            } catch (e: Exception) {
                _uiState.update { it.copy(userNotice = "Failed to connect to ${pc.hostName}: ${e.localizedMessage}") }
            }
        }
    }

    fun refreshUsbStatus() {
        repository.refreshUsbStatus()
    }

    fun setHost(host: String) {
        _uiState.update { it.copy(host = host) }
    }

    fun startPcDiscovery() {
        repository.startPcDiscovery()
    }

    fun stopPcDiscovery() {
        repository.stopPcDiscovery()
    }

    fun refreshPcDiscovery() {
        repository.refreshPcDiscovery()
    }

    fun connectToDiscoveredPc(pc: com.pcconsole.app.data.model.DiscoveredPc) {
        viewModelScope.launch {
            if (_uiState.value.isDemoMode) {
                setDemoMode(false)
            }
            _uiState.update {
                it.copy(
                    host = pc.ipAddress,
                    port = pc.port.toString(),
                    connectionType = ConnectionType.WIFI
                )
            }
            try {
                repository.connectToDiscoveredPc(pc)
            } catch (e: Exception) {
                _uiState.update { it.copy(userNotice = "Failed to connect to ${pc.hostName}: ${e.localizedMessage}") }
            }
        }
    }

    fun removeTrustedPc(fingerprint: String) {
        viewModelScope.launch {
            repository.removeTrustedPc(fingerprint)
        }
    }

    fun setPort(port: String) {
        _uiState.update { it.copy(port = port) }
    }

    fun connect() {
        val portInt = _uiState.value.port.toIntOrNull() ?: 48920
        viewModelScope.launch {
            // Disable demo mode when attempting a real connection
            if (_uiState.value.isDemoMode) {
                setDemoMode(false)
            }
            try {
                repository.connect(_uiState.value.connectionType, _uiState.value.host, portInt)
            } catch (e: Exception) {
                _uiState.update { it.copy(userNotice = "Connection failed: ${e.localizedMessage}") }
            }
        }
    }

    fun disconnect() {
        viewModelScope.launch {
            repository.disconnect()
        }
    }

    // --- Pairing & Security ---
    fun showPairingDialog(show: Boolean) {
        _uiState.update { it.copy(isPairingDialogVisible = show, pairingInputPin = "") }
        if (show) {
            viewModelScope.launch {
                repository.startPairing()
            }
        }
    }

    fun setPairingInputPin(pin: String) {
        if (pin.length <= 6 && pin.all { it.isDigit() }) {
            _uiState.update { it.copy(pairingInputPin = pin) }
        }
    }

    fun submitPairingPin() {
        val pin = _uiState.value.pairingInputPin
        if (pin.length == 6) {
            viewModelScope.launch {
                repository.submitPairingPin(pin)
            }
        } else {
            _uiState.update { it.copy(userNotice = "PIN must be exactly 6 digits.") }
        }
    }

    fun revokeDeviceTrust() {
        viewModelScope.launch {
            repository.revokeDeviceTrust()
            _uiState.update {
                it.copy(
                    isPaired = false,
                    pairedHost = null,
                    userNotice = "Device trust revoked. Credentials cleared."
                )
            }
        }
    }

    // --- QR Pairing & Explicit Certificate Verification ---
    fun openQrScanner() {
        if (_uiState.value.isDemoMode) {
            setDemoMode(false)
        }
        _uiState.update { it.copy(isQrScannerVisible = true) }
    }

    fun closeQrScanner() {
        _uiState.update { it.copy(isQrScannerVisible = false) }
    }

    fun handleScannedQrUri(rawUri: String) {
        if (_uiState.value.isDemoMode) {
            setDemoMode(false)
        }
        _uiState.update { it.copy(isQrScannerVisible = false) }
        repository.handleScannedQrUri(rawUri)
    }

    fun confirmQrPairing() {
        viewModelScope.launch {
            repository.confirmAndClaimQrPairing()
        }
    }

    fun cancelQrPairing() {
        repository.cancelQrPairing()
    }

    fun confirmCertificateVerification() {
        viewModelScope.launch {
            repository.confirmCertificateVerification()
        }
    }

    fun rejectCertificateVerification() {
        viewModelScope.launch {
            repository.rejectCertificateVerification()
        }
    }

    // --- Isolated Preview / Demo Mode ---
    fun toggleDemoMode() {
        setDemoMode(!_uiState.value.isDemoMode)
    }

    fun setDemoMode(enable: Boolean) {
        demoJob?.cancel()
        if (enable) {
            val initialMetrics = DemoDataProvider.getInitialMetrics()
            val initialGaming = DemoDataProvider.getInitialGamingStats()
            val initialHistory = DemoDataProvider.getInitialHistory()
            val initialProcesses = DemoDataProvider.getInitialProcesses()

            _uiState.update {
                it.copy(
                    isDemoMode = true,
                    metrics = initialMetrics,
                    gamingStats = initialGaming,
                    history = initialHistory,
                    processes = initialProcesses,
                    userNotice = "Preview / Demo mode active. Showing simulated telemetry."
                )
            }

            // Start simulated telemetry ticker loop
            demoJob = viewModelScope.launch {
                var tick = 0L
                while (isActive) {
                    delay(_uiState.value.refreshIntervalMs)
                    tick++
                    val currentMetrics = _uiState.value.metrics
                    val nextMetrics = DemoDataProvider.generateNextTick(currentMetrics, tick)

                    // Update rolling history buffer (keep last 30 points)
                    val history = _uiState.value.history
                    val newCpuHistory = (history.cpuUsageHistory + nextMetrics.cpu.totalLoadPercent).takeLast(30)
                    val newGpuHistory = (history.gpuUsageHistory + nextMetrics.gpu.coreLoadPercent).takeLast(30)
                    val newRamHistory = (history.ramUsageHistory + nextMetrics.memory.usedPercent).takeLast(30)
                    val newCpuTempHistory = (history.cpuTempHistory + (nextMetrics.cpu.averageTemperatureCelsius ?: 50f)).takeLast(30)
                    val newGpuTempHistory = (history.gpuTempHistory + (nextMetrics.gpu.temperatureCelsius ?: 55f)).takeLast(30)
                    val netDown = (nextMetrics.networkList.firstOrNull()?.bytesReceivedPerSec ?: 0L) / 1_000_000f
                    val netUp = (nextMetrics.networkList.firstOrNull()?.bytesSentPerSec ?: 0L) / 1_000_000f
                    val newNetDown = (history.networkDownloadHistory + netDown).takeLast(30)
                    val newNetUp = (history.networkUploadHistory + netUp).takeLast(30)

                    // Update gaming stats
                    val gaming = _uiState.value.gamingStats
                    val jitterFps = (gaming.currentFps + Random.nextInt(-3, 4)).coerceIn(110, 165)
                    val nextGaming = gaming.copy(
                        currentFps = jitterFps,
                        cpuUsagePercent = nextMetrics.cpu.totalLoadPercent,
                        gpuUsagePercent = nextMetrics.gpu.coreLoadPercent,
                        sessionDurationSeconds = gaming.sessionDurationSeconds + 1,
                        fpsHistory = (gaming.fpsHistory + jitterFps.toFloat()).takeLast(30)
                    )

                    _uiState.update {
                        it.copy(
                            metrics = nextMetrics,
                            gamingStats = nextGaming,
                            history = history.copy(
                                cpuUsageHistory = newCpuHistory,
                                gpuUsageHistory = newGpuHistory,
                                ramUsageHistory = newRamHistory,
                                cpuTempHistory = newCpuTempHistory,
                                gpuTempHistory = newGpuTempHistory,
                                networkDownloadHistory = newNetDown,
                                networkUploadHistory = newNetUp
                            )
                        )
                    }
                }
            }
        } else {
            _uiState.update {
                it.copy(
                    isDemoMode = false,
                    metrics = SystemOverviewMetrics(),
                    userNotice = "Preview mode disabled."
                )
            }
        }
    }

    // --- Management Interactions ---
    fun setVolume(volume: Float) {
        _uiState.update { it.copy(masterVolume = volume) }
        if (!_uiState.value.isDemoMode) {
            viewModelScope.launch {
                repository.setVolume(volume)
            }
        }
    }

    fun toggleMute() {
        val nextMute = !_uiState.value.isMuted
        _uiState.update { it.copy(isMuted = nextMute) }
        if (!_uiState.value.isDemoMode) {
            viewModelScope.launch {
                repository.setVolume(_uiState.value.masterVolume, isMuted = nextMute)
            }
        }
    }

    fun setBrightness(brightness: Float) {
        _uiState.update { it.copy(displayBrightness = brightness) }
        if (!_uiState.value.isDemoMode) {
            viewModelScope.launch {
                repository.setBrightness(brightness.toInt())
            }
        }
    }

    fun requestPowerAction(action: String) {
        _uiState.update { it.copy(pendingPowerAction = action) }
    }

    fun dismissPowerAction() {
        _uiState.update { it.copy(pendingPowerAction = null) }
    }

    fun confirmPowerAction() {
        val action = _uiState.value.pendingPowerAction
        _uiState.update { it.copy(pendingPowerAction = null) }

        if (action != null) {
            if (_uiState.value.isDemoMode) {
                _uiState.update { it.copy(userNotice = "Simulated Power Action: $action executed.") }
            } else {
                viewModelScope.launch {
                    val normalized = action.lowercase()
                    if (normalized == "lock") {
                        repository.lockPc()
                    } else {
                        repository.executePowerAction(normalized, confirmed = true)
                    }
                }
            }
        }
    }

    fun requestProcessKill(process: ProcessInfo) {
        _uiState.update { it.copy(processToKill = process) }
    }

    fun dismissProcessKill() {
        _uiState.update { it.copy(processToKill = null) }
    }

    fun confirmProcessKill() {
        val proc = _uiState.value.processToKill
        _uiState.update { it.copy(processToKill = null) }

        if (proc != null) {
            if (_uiState.value.isDemoMode) {
                _uiState.update { current ->
                    current.copy(
                        processes = current.processes.filter { it.pid != proc.pid },
                        userNotice = "Terminated process '${proc.name}' (PID: ${proc.pid})"
                    )
                }
            } else {
                viewModelScope.launch {
                    repository.killProcess(proc.pid, force = true)
                    delay(800)
                    repository.requestProcessList()
                }
            }
        }
    }

    fun launchApplication(appKey: String) {
        if (_uiState.value.isDemoMode) {
            _uiState.update { it.copy(userNotice = "Simulated Launch: Application '$appKey' launched.") }
        } else {
            viewModelScope.launch {
                repository.launchApplication(appKey)
                delay(1200)
                repository.requestProcessList()
            }
        }
    }

    fun refreshProcesses() {
        if (!_uiState.value.isDemoMode) {
            viewModelScope.launch {
                repository.requestProcessList()
            }
        }
    }

    fun setProcessSearchQuery(query: String) {
        _uiState.update { it.copy(processSearchQuery = query) }
    }

    // --- Settings Interactions ---
    fun setRefreshInterval(intervalMs: Long) {
        _uiState.update { it.copy(refreshIntervalMs = intervalMs) }
        if (_uiState.value.isDemoMode) {
            setDemoMode(true) // restart loop with new interval
        }
    }

    fun clearNotice() {
        _uiState.update { it.copy(userNotice = null) }
    }

    companion object {
        internal fun resolvePreferredWifiHost(
            trustedPcs: List<TrustedPc>,
            pairedHost: String?,
            currentHost: String
        ): String {
            val savedIp = trustedPcs.asSequence()
                .flatMap { it.allAddresses().asSequence() }
                .firstOrNull { it.isNotBlank() && it != "127.0.0.1" && it != "localhost" }
            if (savedIp != null) return savedIp

            val lastPaired = pairedHost?.trim()
            if (!lastPaired.isNullOrEmpty() && lastPaired != "127.0.0.1" && lastPaired != "localhost") {
                return lastPaired
            }

            val current = currentHost.trim()
            if (current.isNotEmpty() && current != "127.0.0.1" && current != "localhost") {
                return current
            }

            return "192.168.1.100"
        }
    }

    class Factory(private val repository: ConsoleRepository) : ViewModelProvider.Factory {
        @Suppress("UNCHECKED_CAST")
        override fun <T : ViewModel> create(modelClass: Class<T>): T {
            return ConsoleViewModel(repository) as T
        }
    }
}

