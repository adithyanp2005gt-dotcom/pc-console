package com.pcconsole.app

import com.pcconsole.app.data.model.ConnectionState
import com.pcconsole.app.data.model.ConnectionType
import org.junit.Assert.assertEquals
import org.junit.Assert.assertFalse
import org.junit.Assert.assertTrue
import org.junit.Test

class ConnectivityTest {

    @Test
    fun testConnectionStateHelperProperties() {
        // Online checks
        assertTrue(ConnectionState.CONNECTED.isOnline)
        assertFalse(ConnectionState.CONNECTING.isOnline)
        assertFalse(ConnectionState.DISCONNECTED.isOnline)
        assertFalse(ConnectionState.USB_DETECTED.isOnline)
        assertFalse(ConnectionState.ADB_UNAVAILABLE.isOnline)
        assertFalse(ConnectionState.DEVICE_UNAUTHORIZED.isOnline)
        assertFalse(ConnectionState.FORWARDING.isOnline)
        assertFalse(ConnectionState.CONNECTION_FAILED.isOnline)

        // Pending checks
        assertTrue(ConnectionState.CONNECTING.isPending)
        assertTrue(ConnectionState.AUTHENTICATING.isPending)
        assertTrue(ConnectionState.FORWARDING.isPending)
        assertTrue(ConnectionState.USB_DETECTED.isPending)
        assertFalse(ConnectionState.CONNECTED.isPending)
        assertFalse(ConnectionState.DISCONNECTED.isPending)
    }

    @Test
    fun testConnectionTypeValues() {
        assertEquals(2, ConnectionType.values().size)
        assertTrue(ConnectionType.values().contains(ConnectionType.USB))
        assertTrue(ConnectionType.values().contains(ConnectionType.WIFI))
    }
}
