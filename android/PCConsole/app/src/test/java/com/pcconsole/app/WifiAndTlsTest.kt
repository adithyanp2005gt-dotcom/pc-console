package com.pcconsole.app

import com.pcconsole.app.data.model.ConnectionState
import com.pcconsole.app.data.model.DiscoveredPc
import com.pcconsole.app.data.remote.WebSocketManager
import com.pcconsole.app.data.security.FingerprintTrustManager
import org.junit.Assert.assertEquals
import org.junit.Assert.assertFalse
import org.junit.Assert.assertNotNull
import org.junit.Assert.assertNull
import org.junit.Assert.assertTrue
import org.junit.Assert.fail
import org.junit.Test
import java.math.BigInteger
import java.security.MessageDigest
import java.security.Principal
import java.security.PublicKey
import java.security.cert.CertificateException
import java.security.cert.CertificateExpiredException
import java.security.cert.X509Certificate
import java.util.Date

class WifiAndTlsTest {

    private class TestX509Certificate(
        private val rawBytes: ByteArray,
        private val isExpired: Boolean = false
    ) : X509Certificate() {
        override fun getEncoded(): ByteArray = rawBytes
        override fun checkValidity() {
            if (isExpired) throw CertificateExpiredException("Test cert is expired")
        }
        override fun checkValidity(date: Date?) { checkValidity() }
        override fun getVersion(): Int = 3
        override fun getSerialNumber(): BigInteger = BigInteger.ONE
        override fun getIssuerDN(): Principal? = null
        override fun getSubjectDN(): Principal? = null
        override fun getNotBefore(): Date = Date(System.currentTimeMillis() - 10000)
        override fun getNotAfter(): Date = Date(System.currentTimeMillis() + 10000)
        override fun getSigAlgName(): String = "SHA256withRSA"
        override fun getSigAlgOID(): String = "1.2.840.113549.1.1.11"
        override fun getSigAlgParams(): ByteArray? = null
        override fun getIssuerUniqueID(): BooleanArray? = null
        override fun getSubjectUniqueID(): BooleanArray? = null
        override fun getKeyUsage(): BooleanArray? = null
        override fun getBasicConstraints(): Int = -1
        override fun getPublicKey(): PublicKey? = null
        override fun toString(): String = "TestX509Certificate"
        override fun verify(key: PublicKey?) {}
        override fun verify(key: PublicKey?, sigProvider: String?) {}
        override fun getTBSCertificate(): ByteArray = rawBytes
        override fun getSignature(): ByteArray = byteArrayOf()
        override fun hasUnsupportedCriticalExtension(): Boolean = false
        override fun getCriticalExtensionOIDs(): Set<String>? = null
        override fun getNonCriticalExtensionOIDs(): Set<String>? = null
        override fun getExtensionValue(oid: String?): ByteArray? = null
    }

    private fun computeFingerprint(bytes: ByteArray): String {
        val digest = MessageDigest.getInstance("SHA-256")
        return digest.digest(bytes).joinToString(":") { "%02X".format(it) }
    }

    @Test
    fun fingerprintTrustManager_matchingFingerprint_succeeds() {
        val testData = "PC_CONSOLE_CERTIFICATE_TEST_PAYLOAD_123".toByteArray(Charsets.UTF_8)
        val expectedFingerprint = computeFingerprint(testData)
        val cert = TestX509Certificate(testData)

        val trustManager = FingerprintTrustManager(expectedFingerprint)
        trustManager.checkServerTrusted(arrayOf(cert), "RSA")

        assertEquals(expectedFingerprint, trustManager.lastObservedFingerprint)
    }

    @Test
    fun fingerprintTrustManager_mismatchedFingerprint_throwsCertificateException() {
        val testData = "CERT_GENUINE".toByteArray(Charsets.UTF_8)
        val cert = TestX509Certificate(testData)

        val trustManager = FingerprintTrustManager("AA:BB:CC:DD:EE:FF:00:11:22:33:44:55:66:77:88:99:AA:BB:CC:DD:EE:FF:00:11:22:33:44:55:66:77:88:99")

        try {
            trustManager.checkServerTrusted(arrayOf(cert), "RSA")
            fail("Expected CertificateException for mismatched certificate fingerprint")
        } catch (e: CertificateException) {
            assertTrue(e.message?.contains("Pinning Failure") == true)
        }
    }

    @Test
    fun fingerprintTrustManager_expiredCertificate_throwsCertificateExpiredException() {
        val testData = "CERT_EXPIRED".toByteArray(Charsets.UTF_8)
        val fingerprint = computeFingerprint(testData)
        val cert = TestX509Certificate(testData, isExpired = true)

        val trustManager = FingerprintTrustManager(fingerprint)

        try {
            trustManager.checkServerTrusted(arrayOf(cert), "RSA")
            fail("Expected CertificateExpiredException for expired certificate")
        } catch (e: CertificateExpiredException) {
            assertNotNull(e.message)
        }
    }

    @Test
    fun fingerprintTrustManager_nullOrBlankExpectedFingerprint_throwsCertificateException() {
        val testData = "CERT_UNKNOWN_SERVER".toByteArray(Charsets.UTF_8)
        val computed = computeFingerprint(testData)
        val cert = TestX509Certificate(testData)

        val nullManager = FingerprintTrustManager(null)
        try {
            nullManager.checkServerTrusted(arrayOf(cert), "RSA")
            fail("Expected CertificateException when expectedFingerprint is null")
        } catch (e: CertificateException) {
            assertTrue(e.message?.contains("required") == true)
            assertEquals(computed, nullManager.lastObservedFingerprint)
        }

        val blankManager = FingerprintTrustManager("   ")
        try {
            blankManager.checkServerTrusted(arrayOf(cert), "RSA")
            fail("Expected CertificateException when expectedFingerprint is blank")
        } catch (e: CertificateException) {
            assertEquals(computed, blankManager.lastObservedFingerprint)
        }

        try {
            FingerprintTrustManager.createSslSocketFactory(null)
            fail("createSslSocketFactory must reject null expectedFingerprint")
        } catch (e: CertificateException) {
            assertNotNull(e.message)
        }
    }

    @Test
    fun fingerprintTrustManager_formatsAb12Cd34CheckCode() {
        val raw = "ab:12:cd:34:ef:56:78:90:11:22:33:44:55:66:77:88:99:00:aa:bb:cc:dd:ee:ff:11:22:33:44:55:66:77:88"
        assertEquals("AB12 CD34", FingerprintTrustManager.formatCheckCode(raw))
        val compact = "ab12cd34ef56789011223344556677889900aabbccddeeff1122334455667788"
        assertEquals("AB12 CD34", FingerprintTrustManager.formatCheckCode(compact))
        assertEquals("INVALID", FingerprintTrustManager.formatCheckCode("short"))
    }

    @Test
    fun webSocketManager_rejectsCleartextWsAndNullFingerprint() {
        val validFp = "AA:BB:CC:DD:EE:FF:00:11:22:33:44:55:66:77:88:99:AA:BB:CC:DD:EE:FF:00:11:22:33:44:55:66:77:88:99"
        val manager = WebSocketManager()

        // 1. Plaintext ws:// must be unconditionally rejected (including loopback USB)
        manager.connect("ws://127.0.0.1:48920/", validFp)
        assertEquals(ConnectionState.ERROR, manager.connectionState.value)
        assertFalse(manager.isTlsActive.value)
        assertNull(manager.verifiedFingerprint.value)
        assertTrue(manager.lastError.value?.contains("WSS is required") == true)

        // Reset via disconnect, then verify wss:// without fingerprint is rejected
        manager.disconnect()
        manager.connect("wss://192.168.1.50:48920/", null)
        assertEquals(ConnectionState.ERROR, manager.connectionState.value)
        assertNull(manager.verifiedFingerprint.value)
        assertTrue(manager.lastError.value?.contains("fingerprint verification is required") == true)
    }

    @Test
    fun discoveredPcModel_attributesProperlyMapped() {
        val pc = DiscoveredPc(
            instanceName = "PCConsole-GAMING-RIG",
            hostName = "GAMING-RIG",
            ipAddress = "192.168.1.55",
            port = 48920,
            protocolVersion = "1.0",
            tlsEnabled = true,
            certificateFingerprint = "11:22:33:44:55:66:77:88:99:00:AA:BB:CC:DD:EE:FF:11:22:33:44:55:66:77:88:99:00:AA:BB:CC:DD:EE:FF",
            isPaired = true
        )

        assertEquals("GAMING-RIG", pc.hostName)
        assertEquals("192.168.1.55", pc.ipAddress)
        assertEquals(48920, pc.port)
        assertTrue(pc.tlsEnabled)
        assertTrue(pc.isPaired)
    }
}
