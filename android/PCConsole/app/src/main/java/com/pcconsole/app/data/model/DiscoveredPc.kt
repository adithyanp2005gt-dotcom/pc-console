package com.pcconsole.app.data.model

data class DiscoveredPc(
    val instanceName: String,
    val hostName: String,
    val ipAddress: String,
    val port: Int = 48920,
    val protocolVersion: String = "1.0",
    val tlsEnabled: Boolean = true,
    val certificateFingerprint: String? = null,
    val isPaired: Boolean = false,
    val lastSeenTimestamp: Long = System.currentTimeMillis()
)
