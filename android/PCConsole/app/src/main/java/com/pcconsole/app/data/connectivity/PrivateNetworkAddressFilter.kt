package com.pcconsole.app.data.connectivity

import java.net.Inet4Address
import java.net.InetAddress

object PrivateNetworkAddressFilter {

    fun isUsablePrivateIPv4(address: String?): Boolean {
        if (address.isNullOrBlank()) return false
        val trimmed = address.trim()
        val octets = trimmed.split('.')
        if (octets.size != 4) return false

        val bytes = IntArray(4)
        for (i in 0 until 4) {
            val part = octets[i]
            if (part.isEmpty() || part.length > 3 || !part.all { it.isDigit() }) return false
            val v = part.toIntOrNull() ?: return false
            if (v !in 0..255) return false
            bytes[i] = v
        }

        // Reject loopback 127.0.0.0/8, unspecified 0.0.0.0, APIPA 169.254.0.0/16
        if (bytes[0] == 127 || bytes[0] == 0) return false
        if (bytes[0] == 169 && bytes[1] == 254) return false

        // RFC 1918: 10.0.0.0/8, 172.16.0.0/12, 192.168.0.0/16
        return bytes[0] == 10 ||
            (bytes[0] == 172 && bytes[1] in 16..31) ||
            (bytes[0] == 192 && bytes[1] == 168)
    }

    fun filterUsablePrivateIPv4(addresses: Iterable<String>): List<String> =
        addresses
            .map { it.trim() }
            .filter { isUsablePrivateIPv4(it) }
            .distinct()

    fun isPrivateInetAddress(addr: InetAddress?): Boolean {
        val v4 = addr as? Inet4Address ?: return false
        return isUsablePrivateIPv4(v4.hostAddress)
    }
}
