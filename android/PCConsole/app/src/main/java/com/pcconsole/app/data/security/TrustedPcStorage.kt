package com.pcconsole.app.data.security

import android.content.Context
import org.json.JSONArray
import org.json.JSONObject

data class TrustedPc(
    val hostName: String,
    val ipAddress: String,
    val ipAddresses: List<String> = emptyList(),
    val port: Int = 48920,
    val certificateFingerprint: String,
    val pairedAt: Long = System.currentTimeMillis(),
    val pcId: String? = null
) {
    fun allAddresses(): List<String> =
        (listOf(ipAddress) + ipAddresses)
            .map { it.trim() }
            .filter { it.isNotEmpty() }
            .distinct()
}

class TrustedPcStorage(context: Context) {

    private val prefs = context.getSharedPreferences(PREFS_NAME, Context.MODE_PRIVATE)

    companion object {
        private const val PREFS_NAME = "pc_console_trusted_pcs"
        private const val KEY_TRUSTED_LIST = "trusted_pc_list"
    }

    fun getAllTrustedPcs(): List<TrustedPc> {
        val jsonString = prefs.getString(KEY_TRUSTED_LIST, null) ?: return emptyList()
        val list = mutableListOf<TrustedPc>()
        try {
            val jsonArray = JSONArray(jsonString)
            for (i in 0 until jsonArray.length()) {
                val obj = jsonArray.getJSONObject(i)
                val primaryIp = obj.optString("ipAddress", "")
                val addrList = mutableListOf<String>()
                val arr = obj.optJSONArray("ipAddresses")
                if (arr != null) {
                    for (j in 0 until arr.length()) {
                        val addr = arr.optString(j, "").trim()
                        if (addr.isNotEmpty()) addrList.add(addr)
                    }
                }
                if (addrList.isEmpty() && primaryIp.isNotBlank()) {
                    addrList.add(primaryIp)
                }

                list.add(
                    TrustedPc(
                        hostName = obj.optString("hostName", "PC"),
                        ipAddress = primaryIp,
                        ipAddresses = addrList.distinct(),
                        port = obj.optInt("port", 48920),
                        certificateFingerprint = obj.optString("certificateFingerprint", ""),
                        pairedAt = obj.optLong("pairedAt", System.currentTimeMillis()),
                        pcId = obj.optString("pcId", "").ifBlank { null }
                    )
                )
            }
        } catch (_: Exception) {
            // Malformed JSON fallback
        }
        return list
    }

    fun saveTrustedPc(pc: TrustedPc) {
        val normalizedFp = FingerprintTrustManager.toColonHex(pc.certificateFingerprint) ?: pc.certificateFingerprint
        val mergedAddresses = pc.allAddresses()
        val sanitized = pc.copy(
            ipAddress = mergedAddresses.firstOrNull() ?: pc.ipAddress,
            ipAddresses = mergedAddresses,
            certificateFingerprint = normalizedFp
        )
        val existing = getAllTrustedPcs().toMutableList()
        existing.removeAll {
            it.certificateFingerprint.equals(normalizedFp, ignoreCase = true) ||
                (!sanitized.pcId.isNullOrBlank() && it.pcId == sanitized.pcId) ||
                it.hostName.equals(sanitized.hostName, ignoreCase = true)
        }
        existing.add(sanitized)
        saveList(existing)
    }

    fun updatePcAddress(fingerprint: String, newIp: String, newPort: Int) {
        updatePcAddresses(fingerprint, listOf(newIp), preferredIp = newIp, port = newPort)
    }

    fun updatePcAddresses(
        fingerprint: String,
        addresses: List<String>,
        preferredIp: String? = null,
        port: Int? = null,
        pcId: String? = null,
        hostName: String? = null
    ) {
        val normalizedFp = FingerprintTrustManager.toColonHex(fingerprint) ?: fingerprint
        val existing = getAllTrustedPcs().toMutableList()
        val index = existing.indexOfFirst { it.certificateFingerprint.equals(normalizedFp, ignoreCase = true) }
        if (index != -1) {
            val old = existing[index]
            val merged = (listOfNotNull(preferredIp) + addresses + old.allAddresses())
                .map { it.trim() }
                .filter { it.isNotEmpty() }
                .distinct()
            val primary = preferredIp?.takeIf { it.isNotBlank() }
                ?: old.ipAddress.takeIf { it.isNotBlank() }
                ?: merged.firstOrNull()
                ?: ""
            existing[index] = old.copy(
                hostName = hostName?.takeIf { it.isNotBlank() } ?: old.hostName,
                ipAddress = primary,
                ipAddresses = merged,
                port = port ?: old.port,
                pcId = pcId?.takeIf { it.isNotBlank() } ?: old.pcId
            )
            saveList(existing)
        }
    }

    fun getTrustedPcByFingerprint(fingerprint: String?): TrustedPc? {
        val normalized = FingerprintTrustManager.toColonHex(fingerprint) ?: return null
        return getAllTrustedPcs().firstOrNull {
            FingerprintTrustManager.toColonHex(it.certificateFingerprint)?.equals(normalized, ignoreCase = true) == true
        }
    }

    fun getTrustedPcForHost(host: String): TrustedPc? {
        val target = host.trim()
        if (target.isEmpty()) return null
        return getAllTrustedPcs().firstOrNull { pc ->
            pc.ipAddress.equals(target, ignoreCase = true) ||
                pc.ipAddresses.any { it.equals(target, ignoreCase = true) } ||
                pc.hostName.equals(target, ignoreCase = true)
        }
    }

    fun getFingerprintForHost(host: String): String? =
        getTrustedPcForHost(host)?.certificateFingerprint

    fun removeTrustedPc(fingerprint: String) {
        val normalized = FingerprintTrustManager.toColonHex(fingerprint) ?: fingerprint
        val existing = getAllTrustedPcs().toMutableList()
        existing.removeAll {
            it.certificateFingerprint.equals(fingerprint, ignoreCase = true) ||
                it.certificateFingerprint.equals(normalized, ignoreCase = true)
        }
        saveList(existing)
    }

    fun clearAll() {
        prefs.edit().remove(KEY_TRUSTED_LIST).apply()
    }

    private fun saveList(list: List<TrustedPc>) {
        val jsonArray = JSONArray()
        for (pc in list) {
            val addressesArray = JSONArray().apply {
                pc.allAddresses().forEach { put(it) }
            }
            val obj = JSONObject().apply {
                put("hostName", pc.hostName)
                put("ipAddress", pc.ipAddress)
                put("ipAddresses", addressesArray)
                put("port", pc.port)
                put("certificateFingerprint", pc.certificateFingerprint)
                put("pairedAt", pc.pairedAt)
                if (!pc.pcId.isNullOrBlank()) put("pcId", pc.pcId)
            }
            jsonArray.put(obj)
        }
        prefs.edit().putString(KEY_TRUSTED_LIST, jsonArray.toString()).apply()
    }
}
