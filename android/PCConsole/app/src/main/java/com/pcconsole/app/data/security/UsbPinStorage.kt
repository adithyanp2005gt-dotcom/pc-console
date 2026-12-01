package com.pcconsole.app.data.security

import android.content.Context

/**
 * Persists the PC TLS certificate fingerprint synchronized over authorized ADB (`DUMP` permission)
 * so USB `wss://127.0.0.1:48920/` sessions always pin and verify the host certificate.
 */
class UsbPinStorage(context: Context) {
    private val prefs = context.getSharedPreferences(PREFS_NAME, Context.MODE_PRIVATE)

    companion object {
        private const val PREFS_NAME = "pc_console_usb_pin"
        private const val KEY_FINGERPRINT = "usb_pinned_fingerprint"
        private const val KEY_UPDATED_AT = "usb_pin_updated_at"
    }

    fun getPinnedFingerprint(): String? {
        val raw = prefs.getString(KEY_FINGERPRINT, null)
        return FingerprintTrustManager.toColonHex(raw)
    }

    fun savePinnedFingerprint(fingerprint: String): Boolean {
        val normalized = FingerprintTrustManager.toColonHex(fingerprint) ?: return false
        prefs.edit()
            .putString(KEY_FINGERPRINT, normalized)
            .putLong(KEY_UPDATED_AT, System.currentTimeMillis())
            .apply()
        return true
    }

    fun clear() {
        prefs.edit().clear().apply()
    }
}
