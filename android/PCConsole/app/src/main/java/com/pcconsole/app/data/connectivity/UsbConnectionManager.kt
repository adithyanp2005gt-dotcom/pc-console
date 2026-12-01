package com.pcconsole.app.data.connectivity

import android.content.BroadcastReceiver
import android.content.Context
import android.content.Intent
import android.content.IntentFilter
import android.provider.Settings
import kotlinx.coroutines.flow.MutableStateFlow
import kotlinx.coroutines.flow.StateFlow
import kotlinx.coroutines.flow.asStateFlow

data class UsbHardwareStatus(
    val isCableConnected: Boolean,
    val isAdbDebuggingEnabled: Boolean
)

class UsbConnectionManager(private val context: Context) {

    private val _isUsbCableConnected = MutableStateFlow(false)
    val isUsbCableConnected: StateFlow<Boolean> = _isUsbCableConnected.asStateFlow()

    private val _isAdbDebuggingEnabled = MutableStateFlow(false)
    val isAdbDebuggingEnabled: StateFlow<Boolean> = _isAdbDebuggingEnabled.asStateFlow()

    private var usbReceiver: BroadcastReceiver? = null

    init {
        refreshStatus()
        registerUsbReceiver()
    }

    fun refreshStatus(): UsbHardwareStatus {
        val adbEnabled = checkAdbDebuggingEnabled()
        _isAdbDebuggingEnabled.value = adbEnabled

        val cableConnected = checkUsbCableConnected()
        _isUsbCableConnected.value = cableConnected

        return UsbHardwareStatus(cableConnected, adbEnabled)
    }

    private fun checkAdbDebuggingEnabled(): Boolean {
        return try {
            Settings.Global.getInt(context.contentResolver, Settings.Global.ADB_ENABLED, 0) == 1
        } catch (_: Exception) {
            false
        }
    }

    private fun checkUsbCableConnected(): Boolean {
        return try {
            val filter = IntentFilter("android.hardware.usb.action.USB_STATE")
            val stickyIntent = context.registerReceiver(null, filter)
            stickyIntent?.extras?.getBoolean("connected", false) ?: false
        } catch (_: Exception) {
            false
        }
    }

    private fun registerUsbReceiver() {
        if (usbReceiver != null) return

        usbReceiver = object : BroadcastReceiver() {
            override fun onReceive(ctx: Context?, intent: Intent?) {
                if (intent?.action == "android.hardware.usb.action.USB_STATE") {
                    val connected = intent.extras?.getBoolean("connected", false) ?: false
                    _isUsbCableConnected.value = connected
                    _isAdbDebuggingEnabled.value = checkAdbDebuggingEnabled()
                }
            }
        }

        try {
            val filter = IntentFilter("android.hardware.usb.action.USB_STATE")
            context.registerReceiver(usbReceiver, filter)
        } catch (_: Exception) {
            // Context might not allow registering receiver in certain sandboxes
        }
    }

    fun cleanup() {
        usbReceiver?.let {
            try {
                context.unregisterReceiver(it)
            } catch (_: Exception) { }
            usbReceiver = null
        }
    }
}
