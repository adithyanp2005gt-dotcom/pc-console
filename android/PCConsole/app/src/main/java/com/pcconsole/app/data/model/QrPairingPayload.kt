package com.pcconsole.app.data.model

import com.pcconsole.app.data.connectivity.PrivateNetworkAddressFilter
import com.pcconsole.app.data.security.FingerprintTrustManager
import java.net.URI
import java.net.URLDecoder

data class QrPairingPayload(
    val version: Int = 1,
    val pcId: String,
    val pcName: String,
    val fingerprint: String,
    val checkCode: String,
    val port: Int,
    val hosts: List<String>,
    val oneTimeCode: String,
    val expiresAtMillis: Long
)

sealed class QrParseResult {
    data class Valid(val payload: QrPairingPayload) : QrParseResult()
    data class Invalid(val errorCode: String, val message: String) : QrParseResult()
}

object QrPairingParser {
    const val SCHEME = "pcconsole"
    const val HOST = "pair"
    const val SUPPORTED_VERSION = 1

    fun parseAndValidate(rawUri: String?, nowMillis: Long = System.currentTimeMillis()): QrParseResult {
        if (rawUri.isNullOrBlank()) {
            return QrParseResult.Invalid("EMPTY_QR", "No QR payload provided.")
        }

        val uri = try {
            URI(rawUri.trim())
        } catch (_: Exception) {
            return QrParseResult.Invalid("MALFORMED_URI", "Scanned QR is not a valid URI.")
        }

        if (!SCHEME.equals(uri.scheme, ignoreCase = true) || !HOST.equals(uri.host, ignoreCase = true)) {
            return QrParseResult.Invalid("UNSUPPORTED_SCHEME", "QR code is not a PC Console pairing link.")
        }

        val fragment = uri.rawFragment
        if (fragment.isNullOrBlank()) {
            return QrParseResult.Invalid("MISSING_FRAGMENT", "QR pairing link is missing required payload fields.")
        }

        val params = mutableMapOf<String, String>()
        for (pair in fragment.split('&')) {
            if (pair.isEmpty()) continue
            val idx = pair.indexOf('=')
            if (idx <= 0) continue
            val key = decode(pair.substring(0, idx))
            val value = decode(pair.substring(idx + 1))
            params[key] = value
        }

        val version = params["v"]?.toIntOrNull()
        if (version != SUPPORTED_VERSION) {
            return QrParseResult.Invalid("UNSUPPORTED_VERSION", "Unsupported QR pairing version: ${params["v"] ?: "missing"}.")
        }

        val pcId = params["pcId"]?.trim()
        if (pcId.isNullOrBlank()) {
            return QrParseResult.Invalid("MISSING_PC_ID", "QR pairing payload is missing the PC identifier.")
        }

        val pcName = params["pc"]?.trim()?.takeIf { it.isNotEmpty() } ?: pcId

        val fpNormalized = FingerprintTrustManager.toColonHex(params["fp"])
            ?: return QrParseResult.Invalid("INVALID_FINGERPRINT", "QR payload contains an invalid certificate fingerprint.")

        val port = params["port"]?.toIntOrNull()
        if (port == null || port !in 1..65535) {
            return QrParseResult.Invalid("INVALID_PORT", "QR pairing payload contains an invalid port.")
        }

        val rawHosts = params["h"]?.split(',') ?: emptyList()
        val validHosts = PrivateNetworkAddressFilter.filterUsablePrivateIPv4(rawHosts)
        if (validHosts.isEmpty()) {
            return QrParseResult.Invalid("NO_VALID_HOSTS", "QR pairing payload contains no usable private LAN IPv4 addresses.")
        }

        val code = params["c"]?.trim()
        if (code.isNullOrBlank() || code.length < 12) {
            return QrParseResult.Invalid("INVALID_CODE", "QR pairing payload contains an invalid one-time pairing code.")
        }

        val expiresAtMillis = params["exp"]?.toLongOrNull()
            ?: return QrParseResult.Invalid("INVALID_EXPIRATION", "QR pairing payload is missing expiration time.")

        if (nowMillis >= expiresAtMillis) {
            return QrParseResult.Invalid("QR_EXPIRED", "This QR pairing code has expired (5-minute limit). Generate a new QR code on your PC.")
        }

        return QrParseResult.Valid(
            QrPairingPayload(
                version = version,
                pcId = pcId,
                pcName = pcName,
                fingerprint = fpNormalized,
                checkCode = FingerprintTrustManager.formatCheckCode(fpNormalized),
                port = port,
                hosts = validHosts,
                oneTimeCode = code,
                expiresAtMillis = expiresAtMillis
            )
        )
    }

    private fun decode(s: String): String = try {
        URLDecoder.decode(s, "UTF-8")
    } catch (_: Exception) {
        s
    }
}
