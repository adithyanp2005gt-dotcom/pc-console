package com.pcconsole.app.data.security

import java.security.MessageDigest
import java.security.SecureRandom
import java.security.cert.CertificateException
import java.security.cert.X509Certificate
import javax.net.ssl.SSLContext
import javax.net.ssl.SSLSocketFactory
import javax.net.ssl.TrustManager
import javax.net.ssl.X509TrustManager

class FingerprintTrustManager(
    private val expectedFingerprint: String?
) : X509TrustManager {

    @Volatile
    var lastObservedFingerprint: String? = null
        private set

    @Throws(CertificateException::class)
    override fun checkClientTrusted(chain: Array<out X509Certificate>?, authType: String?) {
        throw CertificateException("Client certificate authentication is not supported by this trust manager.")
    }

    @Throws(CertificateException::class)
    override fun checkServerTrusted(chain: Array<out X509Certificate>?, authType: String?) {
        if (chain == null || chain.isEmpty()) {
            throw CertificateException("Empty or null certificate chain received from server.")
        }

        val leafCert = chain[0]

        // 1. Verify certificate time validity
        leafCert.checkValidity()

        // 2. Compute and capture actual leaf SHA-256 fingerprint
        val computedColonHex = computeSha256Fingerprint(leafCert.encoded)
        lastObservedFingerprint = computedColonHex

        // 3. Never accept null, blank, or malformed expected fingerprints
        val expectedCompact = normalizeCompactHex(expectedFingerprint)
            ?: throw CertificateException(
                "TLS Certificate Verification Failed: Expected certificate fingerprint is required (Server check code: ${formatCheckCode(computedColonHex)})."
            )

        val computedCompact = normalizeCompactHex(computedColonHex)
            ?: throw CertificateException("TLS Certificate Verification Failed: Invalid computed server fingerprint.")

        if (!MessageDigest.isEqual(
                expectedCompact.toByteArray(Charsets.US_ASCII),
                computedCompact.toByteArray(Charsets.US_ASCII)
            )
        ) {
            throw CertificateException(
                "TLS Certificate Pinning Failure! Expected check code '${formatCheckCode(expectedColonOrCompact = expectedCompact)}', Server check code '${formatCheckCode(computedColonHex)}'."
            )
        }
    }

    override fun getAcceptedIssuers(): Array<X509Certificate> = arrayOf()

    companion object {
        private const val SHA256_HEX_LEN = 64

        fun computeSha256Fingerprint(certEncoded: ByteArray): String {
            val digest = MessageDigest.getInstance("SHA-256")
            val hash = digest.digest(certEncoded)
            return hash.joinToString(":") { "%02X".format(it) }
        }

        fun normalizeCompactHex(fingerprint: String?): String? {
            if (fingerprint.isNullOrBlank()) return null
            val sb = StringBuilder(SHA256_HEX_LEN)
            for (c in fingerprint) {
                if (c == ':' || c == '-' || c.isWhitespace()) continue
                if (!c.isHexDigit()) return null
                sb.append(c.uppercaseChar())
            }
            return if (sb.length == SHA256_HEX_LEN) sb.toString() else null
        }

        fun toColonHex(fingerprint: String?): String? {
            val compact = normalizeCompactHex(fingerprint) ?: return null
            return buildString(SHA256_HEX_LEN + 31) {
                for (i in 0 until SHA256_HEX_LEN step 2) {
                    if (i > 0) append(':')
                    append(compact[i])
                    append(compact[i + 1])
                }
            }
        }

        /**
         * Formats the first 8 hex characters as "AB12 CD34" for interactive confirmation.
         */
        fun formatCheckCode(expectedColonOrCompact: String?): String {
            val compact = normalizeCompactHex(expectedColonOrCompact) ?: return "INVALID"
            return "${compact.substring(0, 4)} ${compact.substring(4, 8)}"
        }

        private fun Char.isHexDigit(): Boolean =
            this in '0'..'9' || this in 'a'..'f' || this in 'A'..'F'

        fun createSslSocketFactory(expectedFingerprint: String?): Pair<SSLSocketFactory, FingerprintTrustManager> {
            if (normalizeCompactHex(expectedFingerprint) == null) {
                throw CertificateException("TLS Certificate Pinning Failure! A valid 64-hex-character SHA-256 fingerprint is required.")
            }
            val trustManager = FingerprintTrustManager(expectedFingerprint)
            val sslContext = SSLContext.getInstance("TLS")
            sslContext.init(null, arrayOf<TrustManager>(trustManager), SecureRandom())
            return Pair(sslContext.socketFactory, trustManager)
        }
    }
}
