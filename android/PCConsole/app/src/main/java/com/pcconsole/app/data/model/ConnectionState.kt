package com.pcconsole.app.data.model

enum class ConnectionState {
    DISCONNECTED,
    USB_DETECTED,
    ADB_UNAVAILABLE,
    DEVICE_UNAUTHORIZED,
    FORWARDING,
    CONNECTING,
    AUTHENTICATING,
    CONNECTED,
    CONNECTION_FAILED,
    RECONNECTING,
    ERROR;

    val isOnline: Boolean
        get() = this == CONNECTED

    val isPending: Boolean
        get() = this == CONNECTING || this == AUTHENTICATING || this == FORWARDING || this == USB_DETECTED
}
