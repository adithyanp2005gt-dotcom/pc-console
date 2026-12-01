package com.pcconsole.app.data.remote

import android.util.Log
import com.pcconsole.app.data.model.ConnectionState
import com.pcconsole.app.data.security.FingerprintTrustManager
import kotlinx.coroutines.CoroutineScope
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.SupervisorJob
import kotlinx.coroutines.flow.MutableSharedFlow
import kotlinx.coroutines.flow.MutableStateFlow
import kotlinx.coroutines.flow.SharedFlow
import kotlinx.coroutines.flow.StateFlow
import kotlinx.coroutines.flow.asSharedFlow
import kotlinx.coroutines.flow.asStateFlow
import kotlinx.coroutines.launch
import okhttp3.OkHttpClient
import okhttp3.Request
import okhttp3.Response
import okhttp3.WebSocket
import okhttp3.WebSocketListener
import java.util.concurrent.TimeUnit

class WebSocketManager(
    private val defaultClient: OkHttpClient = OkHttpClient.Builder()
        .connectTimeout(3500, TimeUnit.MILLISECONDS)
        .readTimeout(0, TimeUnit.MILLISECONDS)
        .pingInterval(10, TimeUnit.SECONDS)
        .build()
) {
    private val scope = CoroutineScope(SupervisorJob() + Dispatchers.IO)
    private var webSocket: WebSocket? = null
    @Volatile
    private var connectionGeneration: Long = 0L

    private val _connectionState = MutableStateFlow(ConnectionState.DISCONNECTED)
    val connectionState: StateFlow<ConnectionState> = _connectionState.asStateFlow()

    private val _lastError = MutableStateFlow<String?>(null)
    val lastError: StateFlow<String?> = _lastError.asStateFlow()

    @Volatile
    var lastErrorWasCertificateFailure: Boolean = false
        private set

    private val _isTlsActive = MutableStateFlow(false)
    val isTlsActive: StateFlow<Boolean> = _isTlsActive.asStateFlow()

    private val _verifiedFingerprint = MutableStateFlow<String?>(null)
    val verifiedFingerprint: StateFlow<String?> = _verifiedFingerprint.asStateFlow()

    private val _incomingMessages = MutableSharedFlow<String>(extraBufferCapacity = 64)
    val incomingMessages: SharedFlow<String> = _incomingMessages.asSharedFlow()

    /**
     * Opens a strictly pinned TLS WebSocket session (`wss://`).
     * Cleartext `ws://` and missing/blank fingerprints are unconditionally rejected.
     */
    fun connect(url: String, expectedFingerprint: String?) {
        if (_connectionState.value == ConnectionState.CONNECTING ||
            _connectionState.value == ConnectionState.CONNECTED
        ) {
            return
        }

        if (!url.startsWith("wss://", ignoreCase = true)) {
            _isTlsActive.value = false
            _verifiedFingerprint.value = null
            _lastError.value = "Cleartext WebSocket connections are prohibited. WSS is required."
            _connectionState.value = ConnectionState.ERROR
            return
        }

        val normalizedExpected = FingerprintTrustManager.toColonHex(expectedFingerprint)
        if (normalizedExpected == null) {
            _isTlsActive.value = false
            _verifiedFingerprint.value = null
            _lastError.value = "TLS certificate fingerprint verification is required before connecting."
            _connectionState.value = ConnectionState.ERROR
            return
        }

        _connectionState.value = ConnectionState.CONNECTING
        _isTlsActive.value = true
        _verifiedFingerprint.value = null
        _lastError.value = null
        lastErrorWasCertificateFailure = false

        val (clientToUse, trustManager) = try {
            val (sslSocketFactory, tm) = FingerprintTrustManager.createSslSocketFactory(normalizedExpected)
            val client = defaultClient.newBuilder()
                .sslSocketFactory(sslSocketFactory, tm)
                // Security: FingerprintTrustManager cryptographically pins the exact leaf cert SHA-256.
                .hostnameVerifier { _, _ -> true }
                .build()
            client to tm
        } catch (e: Exception) {
            _isTlsActive.value = false
            _verifiedFingerprint.value = null
            lastErrorWasCertificateFailure = true
            _lastError.value = "Failed to configure TLS pinning: ${e.message}"
            _connectionState.value = ConnectionState.ERROR
            return
        }

        val myGeneration = ++connectionGeneration
        val request = Request.Builder().url(url).build()

        val socket = clientToUse.newWebSocket(request, object : WebSocketListener() {
            override fun onOpen(ws: WebSocket, response: Response) {
                if (connectionGeneration != myGeneration) {
                    ws.cancel()
                    return
                }
                val observed = FingerprintTrustManager.toColonHex(trustManager.lastObservedFingerprint)
                if (observed == null || !observed.equals(normalizedExpected, ignoreCase = true)) {
                    lastErrorWasCertificateFailure = true
                    _lastError.value = "Server certificate fingerprint verification did not match pinned target."
                    _verifiedFingerprint.value = null
                    _connectionState.value = ConnectionState.ERROR
                    ws.cancel()
                    return
                }
                lastErrorWasCertificateFailure = false
                _lastError.value = null
                _verifiedFingerprint.value = observed
                _connectionState.value = ConnectionState.CONNECTED
            }

            override fun onMessage(ws: WebSocket, text: String) {
                if (connectionGeneration != myGeneration) return
                scope.launch {
                    _incomingMessages.emit(text)
                }
            }

            override fun onClosing(ws: WebSocket, code: Int, reason: String) {
                if (connectionGeneration != myGeneration) return
                _verifiedFingerprint.value = null
                _connectionState.value = ConnectionState.DISCONNECTED
            }

            override fun onClosed(ws: WebSocket, code: Int, reason: String) {
                if (connectionGeneration != myGeneration) return
                _verifiedFingerprint.value = null
                _connectionState.value = ConnectionState.DISCONNECTED
            }

            override fun onFailure(ws: WebSocket, t: Throwable, response: Response?) {
                if (connectionGeneration != myGeneration) return
                Log.e("WebSocketManager", "TLS WebSocket connection failure to $url: ${t.message}")
                val certFail = hasCertificateCause(t)
                lastErrorWasCertificateFailure = certFail
                _verifiedFingerprint.value = null
                _lastError.value = t.message ?: "TLS connection failure"
                _connectionState.value = ConnectionState.ERROR
            }
        })
        if (connectionGeneration == myGeneration) {
            webSocket = socket
        } else {
            socket.cancel()
        }
    }

    private fun hasCertificateCause(t: Throwable?): Boolean {
        var cur: Throwable? = t
        while (cur != null) {
            if (cur is java.security.cert.CertificateException || cur is javax.net.ssl.SSLHandshakeException) {
                return true
            }
            cur = cur.cause
        }
        return false
    }

    fun send(message: String): Boolean {
        return webSocket?.send(message) ?: false
    }

    fun disconnect() {
        connectionGeneration++
        val active = webSocket
        webSocket = null
        active?.close(1000, "User initiated disconnect")
        _verifiedFingerprint.value = null
        _isTlsActive.value = false
        lastErrorWasCertificateFailure = false
        _connectionState.value = ConnectionState.DISCONNECTED
    }

    fun forceCancelForRetry() {
        connectionGeneration++
        val active = webSocket
        webSocket = null
        active?.cancel()
        _verifiedFingerprint.value = null
        _connectionState.value = ConnectionState.DISCONNECTED
    }
}
