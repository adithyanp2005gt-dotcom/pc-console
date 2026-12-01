package com.pcconsole.app

import com.pcconsole.app.data.connectivity.MdnsDiscoveryManager
import com.pcconsole.app.data.connectivity.PrivateNetworkAddressFilter
import com.pcconsole.app.data.model.QrPairingParser
import com.pcconsole.app.data.model.QrParseResult
import com.pcconsole.app.data.security.AuthenticationManager
import com.pcconsole.app.data.security.FingerprintTrustManager
import com.pcconsole.app.data.security.TrustedPc
import com.pcconsole.app.ui.viewmodel.ConsoleViewModel
import org.junit.Assert.assertEquals
import org.junit.Assert.assertFalse
import org.junit.Assert.assertTrue
import org.junit.Test
import java.net.InetAddress
import java.security.MessageDigest
import java.security.SecureRandom
import java.util.Base64
import javax.crypto.Cipher
import javax.crypto.Mac
import javax.crypto.spec.GCMParameterSpec
import javax.crypto.spec.SecretKeySpec

class QrPairingAndMultiIpTest {

    private val sampleCompactFp = "AB12CD34EF56789011223344556677889900AABBCCDDEEFF1122334455667788"

    @Test
    fun qrPairingParser_validPayload_parsesAllFieldsAndCheckCode() {
        val now = 1_765_000_000_000L
        val exp = now + 300_000L
        val uri = "pcconsole://pair#v=1&pcId=pc-uuid-01&pc=DEV-WORKSTATION&fp=$sampleCompactFp&port=48920&h=192.168.1.40,10.0.0.15&c=oneTimeCodeToken12345&exp=$exp"

        val result = QrPairingParser.parseAndValidate(uri, nowMillis = now)
        assertTrue(result is QrParseResult.Valid)
        val payload = (result as QrParseResult.Valid).payload

        assertEquals(1, payload.version)
        assertEquals("pc-uuid-01", payload.pcId)
        assertEquals("DEV-WORKSTATION", payload.pcName)
        assertEquals("AB12 CD34", payload.checkCode)
        assertEquals(FingerprintTrustManager.toColonHex(sampleCompactFp), payload.fingerprint)
        assertEquals(48920, payload.port)
        assertEquals(listOf("192.168.1.40", "10.0.0.15"), payload.hosts)
        assertEquals("oneTimeCodeToken12345", payload.oneTimeCode)
        assertEquals(exp, payload.expiresAtMillis)
    }

    @Test
    fun qrPairingParser_rejectsExpiredInvalidSchemeAndBadHosts() {
        val now = 1_765_000_000_000L

        // Expired
        val expiredUri = "pcconsole://pair#v=1&pcId=pc1&pc=PC&fp=$sampleCompactFp&port=48920&h=192.168.1.40&c=oneTimeCodeToken12345&exp=${now - 1}"
        val expiredRes = QrPairingParser.parseAndValidate(expiredUri, nowMillis = now)
        assertTrue(expiredRes is QrParseResult.Invalid)
        assertEquals("QR_EXPIRED", (expiredRes as QrParseResult.Invalid).errorCode)

        // Wrong scheme
        val wrongScheme = "https://evil.example/#v=1&pcId=pc1&pc=PC&fp=$sampleCompactFp&port=48920&h=192.168.1.40&c=oneTimeCodeToken12345&exp=${now + 1000}"
        val wrongSchemeRes = QrPairingParser.parseAndValidate(wrongScheme, nowMillis = now)
        assertTrue(wrongSchemeRes is QrParseResult.Invalid)
        assertEquals("UNSUPPORTED_SCHEME", (wrongSchemeRes as QrParseResult.Invalid).errorCode)

        // Rejects non-private IP addresses (public / loopback / APIPA)
        val badHostsUri = "pcconsole://pair#v=1&pcId=pc1&pc=PC&fp=$sampleCompactFp&port=48920&h=8.8.8.8,127.0.0.1,169.254.1.2&c=oneTimeCodeToken12345&exp=${now + 1000}"
        val badHostsRes = QrPairingParser.parseAndValidate(badHostsUri, nowMillis = now)
        assertTrue(badHostsRes is QrParseResult.Invalid)
        assertEquals("NO_VALID_HOSTS", (badHostsRes as QrParseResult.Invalid).errorCode)

        // Invalid fingerprint length
        val badFpUri = "pcconsole://pair#v=1&pcId=pc1&pc=PC&fp=ABCD&port=48920&h=192.168.1.40&c=oneTimeCodeToken12345&exp=${now + 1000}"
        val badFpRes = QrPairingParser.parseAndValidate(badFpUri, nowMillis = now)
        assertTrue(badFpRes is QrParseResult.Invalid)
        assertEquals("INVALID_FINGERPRINT", (badFpRes as QrParseResult.Invalid).errorCode)
    }

    @Test
    fun deviceSecretDelivery_decryptsQrOneTimeEncryptedSecretAndComputesValidHmac() {
        val oneTimeCode = "QrRandomCode_192BitsEntropy"
        val salt = ByteArray(16) { (it + 3).toByte() }
        val saltHex = AuthenticationManager.bytesToHex(salt)
        val deviceSecret = ByteArray(32) { (it * 7 + 1).toByte() }

        // Mirror Windows PairingManager AES-256-GCM encryption
        val hmac = Mac.getInstance("HmacSHA256").apply {
            init(SecretKeySpec(salt, "HmacSHA256"))
        }.doFinal(oneTimeCode.toByteArray(Charsets.UTF_8))
        val keyMaterial = MessageDigest.getInstance("SHA-256").digest(hmac)
        val encKey = Mac.getInstance("HmacSHA256").apply {
            init(SecretKeySpec(keyMaterial, "HmacSHA256"))
        }.doFinal("encryption".toByteArray(Charsets.UTF_8))

        val iv = ByteArray(12).also { SecureRandom().nextBytes(it) }
        val cipher = Cipher.getInstance("AES/GCM/NoPadding")
        cipher.init(Cipher.ENCRYPT_MODE, SecretKeySpec(encKey, "AES"), GCMParameterSpec(128, iv))
        val cipherWithTag = cipher.doFinal(deviceSecret)
        val envelope = iv + cipherWithTag
        val encryptedBase64 = Base64.getEncoder().encodeToString(envelope)

        val decrypted = AuthenticationManager.decryptDeviceSecret(encryptedBase64, oneTimeCode, saltHex)
        assertTrue(deviceSecret.contentEquals(decrypted))

        val sig = AuthenticationManager.computeAuthSignature(decrypted, "device-qr-1", 1765000000000L, "nonce-1")
        assertEquals(64, sig.length)
    }

    @Test
    fun privateNetworkFilterAndTrustedPc_preserveFingerprintAcrossMultipleAddresses() {
        assertTrue(PrivateNetworkAddressFilter.isUsablePrivateIPv4("192.168.1.10"))
        assertTrue(PrivateNetworkAddressFilter.isUsablePrivateIPv4("10.0.0.5"))
        assertTrue(PrivateNetworkAddressFilter.isUsablePrivateIPv4("172.16.254.1"))
        assertTrue(PrivateNetworkAddressFilter.isUsablePrivateIPv4("172.31.0.99"))

        assertFalse(PrivateNetworkAddressFilter.isUsablePrivateIPv4("127.0.0.1"))
        assertFalse(PrivateNetworkAddressFilter.isUsablePrivateIPv4("169.254.10.20"))
        assertFalse(PrivateNetworkAddressFilter.isUsablePrivateIPv4("172.32.0.1"))
        assertFalse(PrivateNetworkAddressFilter.isUsablePrivateIPv4("8.8.8.8"))

        val fp = FingerprintTrustManager.toColonHex(sampleCompactFp)!!
        val trusted = TrustedPc(
            hostName = "WORKSTATION",
            ipAddress = "192.168.1.40",
            ipAddresses = listOf("192.168.1.40", "10.0.0.15"),
            port = 48920,
            certificateFingerprint = fp,
            pcId = "pc-uuid-01"
        )
        assertEquals(listOf("192.168.1.40", "10.0.0.15"), trusted.allAddresses())
    }

    @Test
    fun resolvePreferredWifiHost_prefersSavedTrustedLanIpOverLoopbackAndPlaceholder() {
        val fp = FingerprintTrustManager.toColonHex(sampleCompactFp)!!
        val trusted = TrustedPc(
            hostName = "ADITHYANP",
            ipAddress = "192.168.1.2",
            ipAddresses = listOf("127.0.0.1", "192.168.1.2"),
            port = 48920,
            certificateFingerprint = fp
        )

        assertEquals(
            "192.168.1.2",
            ConsoleViewModel.resolvePreferredWifiHost(listOf(trusted), pairedHost = "127.0.0.1", currentHost = "127.0.0.1")
        )
        assertEquals(
            "192.168.1.50",
            ConsoleViewModel.resolvePreferredWifiHost(emptyList(), pairedHost = "192.168.1.50", currentHost = "127.0.0.1")
        )
        assertEquals(
            "192.168.1.100",
            ConsoleViewModel.resolvePreferredWifiHost(emptyList(), pairedHost = "127.0.0.1", currentHost = "127.0.0.1")
        )
    }

    @Test
    fun mdnsAddressSelector_prefersPrivateIpv4OverLinkLocalAndIpv6() {
        val ipv6 = InetAddress.getByName("fe80::1")
        val linkLocalV4 = InetAddress.getByName("169.254.10.20")
        val lanV4 = InetAddress.getByName("192.168.1.2")

        assertEquals(
            "192.168.1.2",
            MdnsDiscoveryManager.selectPreferredAddress(listOf(ipv6, linkLocalV4, lanV4))
        )
    }
}
