package com.pcconsole.app.data.model

import com.google.gson.annotations.SerializedName

data class ProtocolMessage<T>(
    @SerializedName("version")
    val version: String = "1.0",
    @SerializedName("type")
    val type: String,
    @SerializedName("id")
    val id: String,
    @SerializedName("timestamp")
    val timestamp: Long = System.currentTimeMillis(),
    @SerializedName("payload")
    val payload: T
)

object MessageTypes {
    const val HANDSHAKE_REQUEST = "HANDSHAKE_REQUEST"
    const val HANDSHAKE_RESPONSE = "HANDSHAKE_RESPONSE"
    const val PAIRING_REQUEST = "PAIRING_REQUEST"
    const val PAIRING_CHALLENGE = "PAIRING_CHALLENGE"
    const val PAIRING_VERIFY = "PAIRING_VERIFY"
    const val PAIRING_QR_CLAIM = "PAIRING_QR_CLAIM"
    const val PAIRING_QR_SUCCESS = "PAIRING_QR_SUCCESS"
    const val PAIRING_SUCCESS = "PAIRING_SUCCESS"
    const val PAIRING_FAILED = "PAIRING_FAILED"
    const val AUTHENTICATION_REQUEST = "AUTHENTICATION_REQUEST"
    const val AUTHENTICATION_SUCCESS = "AUTHENTICATION_SUCCESS"
    const val AUTHENTICATION_FAILED = "AUTHENTICATION_FAILED"
    const val SESSION_REVOKED = "SESSION_REVOKED"
    const val REVOKE_DEVICE_REQUEST = "REVOKE_DEVICE_REQUEST"
    const val METRICS_SUBSCRIPTION = "METRICS_SUBSCRIPTION"
    const val METRICS_UPDATE = "METRICS_UPDATE"
    const val PROCESS_LIST_REQUEST = "PROCESS_LIST_REQUEST"
    const val PROCESS_LIST_RESPONSE = "PROCESS_LIST_RESPONSE"
    const val PROCESS_KILL_COMMAND = "PROCESS_KILL_COMMAND"
    const val PROCESS_KILL_RESPONSE = "PROCESS_KILL_RESPONSE"
    const val POWER_ACTION = "POWER_ACTION"
    const val LOCK_PC = "LOCK_PC"
    const val SET_VOLUME = "SET_VOLUME"
    const val GET_VOLUME = "GET_VOLUME"
    const val SET_BRIGHTNESS = "SET_BRIGHTNESS"
    const val GET_BRIGHTNESS = "GET_BRIGHTNESS"
    const val APPLICATION_LAUNCH = "APPLICATION_LAUNCH"
    const val COMMAND_SUCCESS = "COMMAND_SUCCESS"
    const val COMMAND_FAILED = "COMMAND_FAILED"
    const val COMMAND_REJECTED = "COMMAND_REJECTED"
    const val SYSTEM_COMMAND = "SYSTEM_COMMAND"
    const val SYSTEM_COMMAND_RESPONSE = "SYSTEM_COMMAND_RESPONSE"
    const val PING = "PING"
    const val PONG = "PONG"
    const val ERROR = "ERROR"
}

data class PairingRequestPayload(
    @SerializedName("deviceId") val deviceId: String,
    @SerializedName("deviceName") val deviceName: String,
    @SerializedName("clientVersion") val clientVersion: String = "1.0.0"
)

data class PairingChallengePayload(
    @SerializedName("challenge") val challenge: String,
    @SerializedName("salt") val salt: String,
    @SerializedName("expiresInSeconds") val expiresInSeconds: Int
)

data class PairingVerifyPayload(
    @SerializedName("deviceId") val deviceId: String,
    @SerializedName("proof") val proof: String
)

data class PairingQrClaimPayload(
    @SerializedName("deviceId") val deviceId: String,
    @SerializedName("deviceName") val deviceName: String,
    @SerializedName("code") val code: String,
    @SerializedName("clientVersion") val clientVersion: String = "1.0.0"
)

data class PairingQrSuccessPayload(
    @SerializedName("sessionToken") val sessionToken: String,
    @SerializedName("encryptedDeviceSecret") val encryptedDeviceSecret: String,
    @SerializedName("salt") val salt: String,
    @SerializedName("sessionExpiresInSeconds") val sessionExpiresInSeconds: Long,
    @SerializedName("serverName") val serverName: String? = null,
    @SerializedName("pcId") val pcId: String? = null,
    @SerializedName("addresses") val addresses: List<String>? = null
)

data class PairingSuccessPayload(
    @SerializedName("sessionToken") val sessionToken: String,
    @SerializedName("encryptedDeviceSecret") val encryptedDeviceSecret: String,
    @SerializedName("sessionExpiresInSeconds") val sessionExpiresInSeconds: Long,
    @SerializedName("serverName") val serverName: String? = null,
    @SerializedName("pcId") val pcId: String? = null,
    @SerializedName("addresses") val addresses: List<String>? = null
)

data class PairingFailedPayload(
    @SerializedName("reason") val reason: String,
    @SerializedName("attemptsRemaining") val attemptsRemaining: Int,
    @SerializedName("lockoutSeconds") val lockoutSeconds: Int
)

data class AuthenticationRequestPayload(
    @SerializedName("deviceId") val deviceId: String,
    @SerializedName("timestamp") val timestamp: Long,
    @SerializedName("nonce") val nonce: String,
    @SerializedName("signature") val signature: String
)

data class AuthenticationSuccessPayload(
    @SerializedName("sessionToken") val sessionToken: String,
    @SerializedName("sessionExpiresInSeconds") val sessionExpiresInSeconds: Long,
    @SerializedName("serverName") val serverName: String? = null,
    @SerializedName("pcId") val pcId: String? = null,
    @SerializedName("addresses") val addresses: List<String>? = null
)

data class AuthenticationFailedPayload(
    @SerializedName("reason") val reason: String
)

data class SessionRevokedPayload(
    @SerializedName("deviceId") val deviceId: String,
    @SerializedName("reason") val reason: String
)

data class RevokeDevicePayload(
    @SerializedName("deviceId") val deviceId: String
)

data class PowerActionPayload(
    @SerializedName("action") val action: String,
    @SerializedName("confirmed") val confirmed: Boolean
)

data class VolumePayload(
    @SerializedName("volumePercent") val volumePercent: Float,
    @SerializedName("isMuted") val isMuted: Boolean? = null
)

data class BrightnessPayload(
    @SerializedName("brightnessPercent") val brightnessPercent: Int
)

data class ApplicationLaunchPayload(
    @SerializedName("appKey") val appKey: String
)

data class ProcessKillPayload(
    @SerializedName("pid") val pid: Int,
    @SerializedName("force") val force: Boolean
)

data class CommandResultPayload(
    @SerializedName("commandType") val commandType: String,
    @SerializedName("success") val success: Boolean,
    @SerializedName("message") val message: String,
    @SerializedName("data") val data: Any? = null
)


