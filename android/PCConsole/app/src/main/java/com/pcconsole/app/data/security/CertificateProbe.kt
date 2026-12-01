package com.pcconsole.app.data.security

import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.withContext
import java.net.InetSocketAddress
import java.security.SecureRandom
import java.security.cert.CertificateException
import java.security.cert.X509Certificate
import javax.net.ssl.SSLContext
import javax.net.ssl.SSLSocket
import javax.net.ssl.TrustManager
import javax.net.ssl.X509TrustManager

data class CertificateInspectionResult(
    val fingerprint: String,
    val checkCode: String,
    val subject: String
)

/**
 * Inspects a peer's TLS leaf certificate over a short-lived handshake and closes immediately
 * without transmitting any HTTP or WebSocket payload.
 * Used exclusively to display an explicit "AB12 CD34" confirmation prompt to the user on manual connects.
 */
object CertificateProbe {

    private const val CONNECT_TIMEOUT_MS = 3500
    private const val HANDSHAKE_TIMEOUT_MS = 3500

    suspend fun inspect(host: String, port: Int): Result<CertificateInspectionResult> = withContext(Dispatchers.IO) {
        try {
            var observedFingerprint: String? = null
            var observedSubject = ""

            val inspectorTrust = object : X509TrustManager {
                override fun checkClientTrusted(chain: Array<out X509Certificate>?, authType: String?) {
                    throw CertificateException("Client cert inspection unsupported.")
                }

                override fun checkServerTrusted(chain: Array<out X509Certificate>?, authType: String?) {
                    if (chain == null || chain.isEmpty()) {
                        throw CertificateException("Server returned an empty certificate chain.")
                    }
                    val leaf = chain[0]
                    leaf.checkValidity()
                    observedFingerprint = FingerprintTrustManager.computeSha256Fingerprint(leaf.encoded)
                    observedSubject = leaf.subjectX500Principal?.name ?: ""
                }

                override fun getAcceptedIssuers(): Array<X509Certificate> = arrayOf()
            }

            val ctx = SSLContext.getInstance("TLS")
            ctx.init(null, arrayOf<TrustManager>(inspectorTrust), SecureRandom())

            val socket = ctx.socketFactory.createSocket() as SSLSocket
            socket.use { tlsSocket ->
                tlsSocket.connect(InetSocketAddress(host, port), CONNECT_TIMEOUT_MS)
                tlsSocket.soTimeout = HANDSHAKE_TIMEOUT_MS
                tlsSocket.startHandshake()
            }

            val fp = observedFingerprint
                ?: return@withContext Result.failure(CertificateException("Unable to capture peer leaf certificate fingerprint."))

            Result.success(
                CertificateInspectionResult(
                    fingerprint = fp,
                    checkCode = FingerprintTrustManager.formatCheckCode(fp),
                    subject = observedSubject
                )
            )
        } catch (e: Exception) {
            Result.failure(e)
        }
    }
}
