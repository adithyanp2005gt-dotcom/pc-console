package com.pcconsole.app

import com.pcconsole.app.data.demo.DemoDataProvider
import com.pcconsole.app.data.model.ConnectionState
import com.pcconsole.app.ui.viewmodel.ConsoleUiState
import org.junit.Assert.assertEquals
import org.junit.Assert.assertFalse
import org.junit.Assert.assertNotNull
import org.junit.Assert.assertTrue
import org.junit.Test

class DemoDataProviderTest {

    @Test
    fun testInitialMetricsGeneration() {
        val metrics = DemoDataProvider.getInitialMetrics()
        assertNotNull(metrics)
        assertEquals("VALHALLA-RIG-X", metrics.machineName)
        assertTrue(metrics.cpu.totalLoadPercent > 0f)
        assertTrue(metrics.gpu.coreLoadPercent > 0f)
        assertEquals(2, metrics.storageList.size)
        assertEquals(1, metrics.networkList.size)
    }

    @Test
    fun testGamingStatsGeneration() {
        val gaming = DemoDataProvider.getInitialGamingStats()
        assertTrue(gaming.isGameActive)
        assertEquals("Cyberpunk 2077: Phantom Liberty", gaming.gameTitle)
        assertTrue(gaming.currentFps > 0)
        assertTrue(gaming.fpsHistory.isNotEmpty())
    }

    @Test
    fun testConsoleUiStateFlags() {
        val disconnectedState = ConsoleUiState(connectionState = ConnectionState.DISCONNECTED, isDemoMode = false)
        assertTrue(disconnectedState.isDisconnectedAndNotDemo)
        assertFalse(disconnectedState.isConnectedOrDemo)

        val demoState = ConsoleUiState(connectionState = ConnectionState.DISCONNECTED, isDemoMode = true)
        assertFalse(demoState.isDisconnectedAndNotDemo)
        assertTrue(demoState.isConnectedOrDemo)

        val connectedState = ConsoleUiState(connectionState = ConnectionState.CONNECTED, isDemoMode = false)
        assertFalse(connectedState.isDisconnectedAndNotDemo)
        assertTrue(connectedState.isConnectedOrDemo)
    }
}

