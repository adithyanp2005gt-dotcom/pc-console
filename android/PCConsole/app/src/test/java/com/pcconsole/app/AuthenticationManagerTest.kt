package com.pcconsole.app

import com.pcconsole.app.data.security.AuthenticationManager
import org.junit.Assert.assertEquals
import org.junit.Assert.assertNotNull
import org.junit.Assert.assertTrue
import org.junit.Test
import java.security.MessageDigest
import javax.crypto.Mac
import javax.crypto.spec.SecretKeySpec

class AuthenticationManagerTest {

    @Test
    fun computePairingProof_producesDeterministicHmac() {
        val pin = "849201"
        val saltHex = "0102030405060708090A0B0C0D0E0F10"
        val challengeHex = "AABBCCDDEEFF00112233445566778899AABBCCDDEEFF00112233445566778899"
        val deviceId = "test-device-uuid-1234"

        val proof1 = AuthenticationManager.computePairingProof(pin, saltHex, challengeHex, deviceId)
        val proof2 = AuthenticationManager.computePairingProof(pin, saltHex, challengeHex, deviceId)

        assertNotNull(proof1)
        assertEquals(64, proof1.length) // SHA-256 hex is 64 characters
        assertEquals(proof1, proof2)
    }

    @Test
    fun computePairingProof_differentPins_produceDifferentProofs() {
        val saltHex = "0102030405060708090A0B0C0D0E0F10"
        val challengeHex = "AABBCCDDEEFF00112233445566778899AABBCCDDEEFF00112233445566778899"
        val deviceId = "test-device-uuid-1234"

        val proofA = AuthenticationManager.computePairingProof("123456", saltHex, challengeHex, deviceId)
        val proofB = AuthenticationManager.computePairingProof("654321", saltHex, challengeHex, deviceId)

        assertTrue(proofA != proofB)
    }

    @Test
    fun computeAuthSignature_matchesExpectedHmacSha256() {
        val secretKey = ByteArray(32) { it.toByte() }
        val deviceId = "device-42"
        val timestamp = 1700000000000L
        val nonce = "random-nonce-xyz"

        val signature = AuthenticationManager.computeAuthSignature(secretKey, deviceId, timestamp, nonce)

        // Independently compute HMAC
        val expectedPayload = "$deviceId:$timestamp:$nonce".toByteArray(Charsets.UTF_8)
        val mac = Mac.getInstance("HmacSHA256")
        mac.init(SecretKeySpec(secretKey, "HmacSHA256"))
        val expectedBytes = mac.doFinal(expectedPayload)
        val expectedHex = AuthenticationManager.bytesToHex(expectedBytes)

        assertEquals(expectedHex, signature)
    }

    @Test
    fun hexConversion_isReversible() {
        val original = byteArrayOf(0x00, 0x01, 0x0F, 0x10, 0x7F, -0x80, -0x01)
        val hex = AuthenticationManager.bytesToHex(original)
        val recovered = AuthenticationManager.hexToBytes(hex)

        assertEquals(original.size, recovered.size)
        for (i in original.indices) {
            assertEquals(original[i], recovered[i])
        }
    }
}
