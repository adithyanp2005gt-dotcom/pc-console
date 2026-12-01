package com.pcconsole.app

import com.google.gson.Gson
import com.pcconsole.app.data.model.ApplicationLaunchPayload
import com.pcconsole.app.data.model.BrightnessPayload
import com.pcconsole.app.data.model.CommandResultPayload
import com.pcconsole.app.data.model.MessageTypes
import com.pcconsole.app.data.model.PowerActionPayload
import com.pcconsole.app.data.model.ProcessKillPayload
import com.pcconsole.app.data.model.ProtocolMessage
import com.pcconsole.app.data.model.VolumePayload
import org.junit.Assert.assertEquals
import org.junit.Assert.assertNotNull
import org.junit.Assert.assertTrue
import org.junit.Test

class ProtocolMessageTest {

    @Test
    fun testSerializationAndDeserialization() {
        val gson = Gson()
        val original = ProtocolMessage(
            version = "1.0",
            type = MessageTypes.PING,
            id = "test-123",
            timestamp = 1700000000000L,
            payload = mapOf("status" to "ok")
        )

        val json = gson.toJson(original)
        assertNotNull(json)

        val deserialized = gson.fromJson(json, Map::class.java)
        assertEquals("1.0", deserialized["version"])
        assertEquals(MessageTypes.PING, deserialized["type"])
        assertEquals("test-123", deserialized["id"])
    }

    @Test
    fun testManagementCommandSerialization() {
        val gson = Gson()

        // Power Action
        val powerMsg = ProtocolMessage(
            type = MessageTypes.POWER_ACTION,
            id = "p-1",
            payload = PowerActionPayload("shutdown", true)
        )
        val powerJson = gson.toJson(powerMsg)
        assertTrue(powerJson.contains("\"action\":\"shutdown\""))
        assertTrue(powerJson.contains("\"confirmed\":true"))

        // Volume
        val volMsg = ProtocolMessage(
            type = MessageTypes.SET_VOLUME,
            id = "v-1",
            payload = VolumePayload(75f, false)
        )
        val volJson = gson.toJson(volMsg)
        assertTrue(volJson.contains("\"volumePercent\":75.0"))
        assertTrue(volJson.contains("\"isMuted\":false"))

        // Brightness
        val brightMsg = ProtocolMessage(
            type = MessageTypes.SET_BRIGHTNESS,
            id = "b-1",
            payload = BrightnessPayload(80)
        )
        val brightJson = gson.toJson(brightMsg)
        assertTrue(brightJson.contains("\"brightnessPercent\":80"))

        // App Launch
        val appMsg = ProtocolMessage(
            type = MessageTypes.APPLICATION_LAUNCH,
            id = "a-1",
            payload = ApplicationLaunchPayload("calc")
        )
        val appJson = gson.toJson(appMsg)
        assertTrue(appJson.contains("\"appKey\":\"calc\""))

        // Command Result
        val resMsg = ProtocolMessage(
            type = MessageTypes.COMMAND_SUCCESS,
            id = "r-1",
            payload = CommandResultPayload(MessageTypes.SET_VOLUME, true, "Volume set to 75%")
        )
        val resJson = gson.toJson(resMsg)
        assertTrue(resJson.contains("\"commandType\":\"SET_VOLUME\""))
        assertTrue(resJson.contains("\"success\":true"))
    }

    @Test
    fun testSystemMetricsDeserializationIncludesClocksPowerAndFans() {
        val gson = Gson()
        val json = """
            {
              "timestamp": 1700000000000,
              "machineName": "ASUS-TUF",
              "osVersion": "Windows 11",
              "uptimeSeconds": 1200,
              "cpu": {
                "name": "AMD Ryzen 7 7435HS",
                "totalLoadPercent": 24.5,
                "coreCount": 8,
                "threadCount": 16,
                "averageTemperatureCelsius": 48.5,
                "powerWatts": 32.0,
                "clockMhz": 3850.0,
                "baseClockMhz": 3100.0,
                "fanRpm": 2400,
                "fanSpeedPercent": 52.0
              },
              "gpu": {
                "name": "NVIDIA GeForce RTX 4050",
                "coreLoadPercent": 15.0,
                "memoryUsedMb": 1024,
                "memoryTotalMb": 6141,
                "temperatureCelsius": 41.0,
                "powerWatts": 12.5,
                "fanSpeedPercent": 45.0,
                "fanRpm": 2200,
                "coreClockMhz": 1620.0,
                "memoryClockMhz": 6000.0
              },
              "memory": {
                "usedBytes": 8589934592,
                "totalBytes": 17179869184,
                "usedPercent": 50.0,
                "availableBytes": 8589934592
              },
              "storageList": [],
              "networkList": []
            }
        """.trimIndent()

        val parsed = gson.fromJson(json, com.pcconsole.app.data.model.SystemOverviewMetrics::class.java)
        assertEquals(8, parsed.cpu.coreCount)
        assertEquals(16, parsed.cpu.threadCount)
        assertEquals(48.5f, parsed.cpu.averageTemperatureCelsius)
        assertEquals(32.0f, parsed.cpu.powerWatts)
        assertEquals(3850.0f, parsed.cpu.clockMhz)
        assertEquals(3100.0f, parsed.cpu.baseClockMhz)
        assertEquals(2400, parsed.cpu.fanRpm)
        assertEquals(52.0f, parsed.cpu.fanSpeedPercent)
        assertEquals(2200, parsed.gpu.fanRpm)
        assertEquals(45.0f, parsed.gpu.fanSpeedPercent)
    }
}


