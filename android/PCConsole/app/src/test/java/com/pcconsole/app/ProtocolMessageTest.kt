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
}


