package com.pcconsole.app.data.security

import android.util.Base64
import java.security.MessageDigest
import javax.crypto.Cipher
import javax.crypto.Mac
import javax.crypto.spec.GCMParameterSpec
import javax.crypto.spec.SecretKeySpec

object AuthenticationManager {

    private const val HMAC_SHA256 = "HmacSHA256"
    private const val SHA_256 = "SHA-256"
    private const val AES_GCM_NO_PADDING = "AES/GCM/NoPadding"

    fun computePairingProof(
        pin: String,
        saltHex: String,
        challengeHex: String,
        deviceId: String
    ): String {
        val saltBytes = hexToBytes(saltHex)
        val pinBytes = pin.toByteArray(Charsets.UTF_8)

        // pinKey = SHA256(HMAC-SHA256(salt, UTF8(PIN)))
        val hmacSalt = hmacSha256(saltBytes, pinBytes)
        val pinKey = sha256(hmacSalt)

        // proof = HMAC-SHA256(pinKey, UTF8(challengeHex + ":" + deviceId))
        val proofPayload = "$challengeHex:$deviceId".toByteArray(Charsets.UTF_8)
        val proofBytes = hmacSha256(pinKey, proofPayload)

        return bytesToHex(proofBytes)
    }

    fun decryptDeviceSecret(
        encryptedPayloadBase64: String,
        pin: String,
        saltHex: String
    ): ByteArray {
        val saltBytes = hexToBytes(saltHex)
        val pinBytes = pin.toByteArray(Charsets.UTF_8)

        // Derive encryption key: pinKey = SHA256(HMAC-SHA256(salt, UTF8(PIN)))
        val hmacSalt = hmacSha256(saltBytes, pinBytes)
        val pinKey = sha256(hmacSalt)

        // encKey = HMAC-SHA256(pinKey, UTF8("encryption"))
        val encKey = hmacSha256(pinKey, "encryption".toByteArray(Charsets.UTF_8))

        // Decode payload: iv[12] + ciphertext + tag[16]
        val payload = try {
            java.util.Base64.getDecoder().decode(encryptedPayloadBase64)
        } catch (_: Throwable) {
            android.util.Base64.decode(encryptedPayloadBase64, android.util.Base64.NO_WRAP)
        }
        if (payload.size < 28) {
            throw IllegalArgumentException("Invalid encrypted payload size")
        }

        val iv = payload.copyOfRange(0, 12)
        val cipherWithTag = payload.copyOfRange(12, payload.size)

        val secretKeySpec = SecretKeySpec(encKey, "AES")
        val gcmSpec = GCMParameterSpec(128, iv)
        val cipher = Cipher.getInstance(AES_GCM_NO_PADDING)
        cipher.init(Cipher.DECRYPT_MODE, secretKeySpec, gcmSpec)

        return cipher.doFinal(cipherWithTag)
    }

    fun computeAuthSignature(
        deviceSecret: ByteArray,
        deviceId: String,
        timestamp: Long,
        nonce: String
    ): String {
        val payload = "$deviceId:$timestamp:$nonce".toByteArray(Charsets.UTF_8)
        val signatureBytes = hmacSha256(deviceSecret, payload)
        return bytesToHex(signatureBytes)
    }

    private fun hmacSha256(key: ByteArray, data: ByteArray): ByteArray {
        val mac = Mac.getInstance(HMAC_SHA256)
        mac.init(SecretKeySpec(key, HMAC_SHA256))
        return mac.doFinal(data)
    }

    private fun sha256(data: ByteArray): ByteArray {
        val md = MessageDigest.getInstance(SHA_256)
        return md.digest(data)
    }

    fun hexToBytes(hex: String): ByteArray {
        val cleanHex = hex.trim()
        val len = cleanHex.length
        val result = ByteArray(len / 2)
        for (i in 0 until len step 2) {
            result[i / 2] = ((Character.digit(cleanHex[i], 16) shl 4) +
                Character.digit(cleanHex[i + 1], 16)).toByte()
        }
        return result
    }

    fun bytesToHex(bytes: ByteArray): String {
        val sb = StringBuilder(bytes.size * 2)
        for (b in bytes) {
            sb.append(String.format("%02X", b))
        }
        return sb.toString()
    }
}
