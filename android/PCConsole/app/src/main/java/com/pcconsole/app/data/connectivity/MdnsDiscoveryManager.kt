package com.pcconsole.app.data.connectivity

import android.content.Context
import android.net.nsd.NsdManager
import android.net.nsd.NsdServiceInfo
import android.net.wifi.WifiManager
import android.os.Build
import android.util.Log
import com.pcconsole.app.data.model.DiscoveredPc
import com.pcconsole.app.data.security.TrustedPcStorage
import kotlinx.coroutines.CoroutineScope
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.Job
import kotlinx.coroutines.SupervisorJob
import kotlinx.coroutines.delay
import kotlinx.coroutines.flow.MutableStateFlow
import kotlinx.coroutines.flow.StateFlow
import kotlinx.coroutines.flow.asStateFlow
import kotlinx.coroutines.launch
import java.net.Inet4Address
import java.net.InetAddress
import java.util.concurrent.ConcurrentHashMap
import java.util.concurrent.ConcurrentLinkedQueue
import java.util.concurrent.atomic.AtomicBoolean

class MdnsDiscoveryManager(
    private val context: Context,
    private val trustedPcStorage: TrustedPcStorage
) {
    private val nsdManager = context.getSystemService(Context.NSD_SERVICE) as? NsdManager
    private val scope = CoroutineScope(SupervisorJob() + Dispatchers.IO)

    private val _discoveredPcs = MutableStateFlow<List<DiscoveredPc>>(emptyList())
    val discoveredPcs: StateFlow<List<DiscoveredPc>> = _discoveredPcs.asStateFlow()

    private val _isDiscovering = MutableStateFlow(false)
    val isDiscovering: StateFlow<Boolean> = _isDiscovering.asStateFlow()

    private val pcMap = ConcurrentHashMap<String, DiscoveredPc>()
    private val resolveQueue = ConcurrentLinkedQueue<NsdServiceInfo>()
    private val isResolving = AtomicBoolean(false)
    private var discoveryListener: NsdManager.DiscoveryListener? = null
    private var timeoutJob: Job? = null
    private var multicastLock: WifiManager.MulticastLock? = null

    companion object {
        private const val TAG = "MdnsDiscoveryManager"
        const val SERVICE_TYPE = "_pcconsole._tcp"
        private const val DISCOVERY_TIMEOUT_MS = 15000L

        internal fun selectPreferredAddress(addresses: List<InetAddress>): String? {
            val preferredIpv4 = addresses.firstOrNull { addr ->
                addr is Inet4Address && !addr.isLoopbackAddress && !addr.isLinkLocalAddress
            }
            if (preferredIpv4 != null) return preferredIpv4.hostAddress

            val anyIpv4 = addresses.firstOrNull { addr -> addr is Inet4Address && !addr.isLoopbackAddress }
            if (anyIpv4 != null) return anyIpv4.hostAddress

            val fallback = addresses.firstOrNull { addr -> !addr.isLoopbackAddress && !addr.isLinkLocalAddress }
                ?: addresses.firstOrNull { !it.isLoopbackAddress }
            return fallback?.hostAddress?.substringBefore('%')
        }
    }

    fun startDiscovery() {
        if (_isDiscovering.value || nsdManager == null) return

        try {
            val wifiManager = context.applicationContext.getSystemService(Context.WIFI_SERVICE) as? WifiManager
            multicastLock = wifiManager?.createMulticastLock("pcconsole_mdns")?.apply {
                setReferenceCounted(true)
                acquire()
            }
        } catch (e: Exception) {
            Log.w(TAG, "Could not acquire MulticastLock", e)
        }

        try {
            discoveryListener = object : NsdManager.DiscoveryListener {
                override fun onDiscoveryStarted(regType: String) {
                    _isDiscovering.value = true
                    Log.d(TAG, "mDNS discovery started for type: $regType")
                }

                override fun onServiceFound(service: NsdServiceInfo) {
                    Log.d(TAG, "mDNS Service found: ${service.serviceName}")
                    resolveService(service)
                }

                override fun onServiceLost(service: NsdServiceInfo) {
                    Log.d(TAG, "mDNS Service lost: ${service.serviceName}")
                    pcMap.remove(service.serviceName)
                    _discoveredPcs.value = pcMap.values.toList()
                }

                override fun onDiscoveryStopped(serviceType: String) {
                    _isDiscovering.value = false
                    Log.d(TAG, "mDNS Discovery stopped: $serviceType")
                }

                override fun onStartDiscoveryFailed(serviceType: String, errorCode: Int) {
                    Log.e(TAG, "Discovery start failed: Error $errorCode")
                    _isDiscovering.value = false
                    try {
                        nsdManager.stopServiceDiscovery(this)
                    } catch (e: Exception) {
                        // ignore
                    }
                }

                override fun onStopDiscoveryFailed(serviceType: String, errorCode: Int) {
                    Log.e(TAG, "Discovery stop failed: Error $errorCode")
                    _isDiscovering.value = false
                }
            }

            nsdManager.discoverServices(SERVICE_TYPE, NsdManager.PROTOCOL_DNS_SD, discoveryListener)

            // Auto-stop discovery after timeout to conserve battery
            timeoutJob?.cancel()
            timeoutJob = scope.launch {
                delay(DISCOVERY_TIMEOUT_MS)
                stopDiscovery()
            }
        } catch (e: Exception) {
            Log.e(TAG, "Failed to start service discovery", e)
            _isDiscovering.value = false
        }
    }

    private fun resolveService(serviceInfo: NsdServiceInfo) {
        if (nsdManager == null) return
        resolveQueue.offer(serviceInfo)
        drainResolveQueue()
    }

    private fun drainResolveQueue() {
        val mgr = nsdManager ?: return
        if (!isResolving.compareAndSet(false, true)) return

        val next = resolveQueue.poll()
        if (next == null) {
            isResolving.set(false)
            return
        }

        try {
            @Suppress("DEPRECATION")
            mgr.resolveService(next, object : NsdManager.ResolveListener {
                override fun onResolveFailed(service: NsdServiceInfo, errorCode: Int) {
                    Log.w(TAG, "Resolve failed for ${service.serviceName}: $errorCode")
                    isResolving.set(false)
                    drainResolveQueue()
                }

                override fun onServiceResolved(resolved: NsdServiceInfo) {
                    try {
                        val candidateAddresses = if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.UPSIDE_DOWN_CAKE) {
                            resolved.hostAddresses
                        } else {
                            @Suppress("DEPRECATION")
                            listOfNotNull(resolved.host)
                        }
                        val hostAddress = selectPreferredAddress(candidateAddresses) ?: return
                        val port = resolved.port
                        val instanceName = resolved.serviceName

                        // Read TXT attributes
                        val attributes = resolved.attributes ?: emptyMap()
                        val version = attributes["version"]?.let { String(it, Charsets.UTF_8) } ?: "1.0"
                        val tlsEnabled = attributes["tls"]?.let { String(it, Charsets.UTF_8).toBoolean() } ?: true
                        val fingerprintRaw = attributes["fingerprint"]?.let { String(it, Charsets.UTF_8) }
                        val fingerprint = com.pcconsole.app.data.security.FingerprintTrustManager.toColonHex(fingerprintRaw) ?: fingerprintRaw
                        val hostName = attributes["host"]?.let { String(it, Charsets.UTF_8) } ?: instanceName

                        // mDNS cannot establish trust on its own: match only against explicitly verified stored fingerprints
                        val trustedList = trustedPcStorage.getAllTrustedPcs()
                        val isPaired = !fingerprint.isNullOrBlank() && trustedList.any {
                            com.pcconsole.app.data.security.FingerprintTrustManager.toColonHex(it.certificateFingerprint)
                                ?.equals(fingerprint, ignoreCase = true) == true
                        }

                        val pc = DiscoveredPc(
                            instanceName = instanceName,
                            hostName = hostName,
                            ipAddress = hostAddress,
                            port = port,
                            protocolVersion = version,
                            tlsEnabled = tlsEnabled,
                            certificateFingerprint = fingerprint,
                            isPaired = isPaired,
                            lastSeenTimestamp = System.currentTimeMillis()
                        )

                        pcMap[instanceName] = pc
                        _discoveredPcs.value = pcMap.values.toList()
                        Log.d(TAG, "Resolved PC Console: $hostName at $hostAddress:$port (TLS: $tlsEnabled)")
                    } finally {
                        isResolving.set(false)
                        drainResolveQueue()
                    }
                }
            })
        } catch (e: Exception) {
            Log.w(TAG, "Concurrent resolve attempt or error", e)
            isResolving.set(false)
            drainResolveQueue()
        }
    }

    fun stopDiscovery() {
        timeoutJob?.cancel()
        timeoutJob = null
        resolveQueue.clear()
        isResolving.set(false)
        try {
            if (multicastLock?.isHeld == true) {
                multicastLock?.release()
            }
        } catch (_: Exception) { }
        multicastLock = null

        if (!_isDiscovering.value || nsdManager == null || discoveryListener == null) return

        try {
            nsdManager.stopServiceDiscovery(discoveryListener)
        } catch (e: Exception) {
            Log.w(TAG, "Error stopping service discovery", e)
        } finally {
            _isDiscovering.value = false
            discoveryListener = null
        }
    }

    fun refreshDiscovery() {
        stopDiscovery()
        pcMap.clear()
        _discoveredPcs.value = emptyList()
        startDiscovery()
    }
}
