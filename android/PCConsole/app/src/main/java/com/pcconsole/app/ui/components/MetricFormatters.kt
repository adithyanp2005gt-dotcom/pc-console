package com.pcconsole.app.ui.components

import java.util.Locale

internal fun formatTempCelsius(celsius: Float?): String =
    celsius?.let { "${it.toInt()}°C" } ?: "--"

internal fun formatClockGhz(clockMhz: Float?): String =
    clockMhz?.let { String.format(Locale.US, "%.2f GHz", it / 1000f) } ?: "--"

internal fun formatClockMhz(clockMhz: Float?): String =
    clockMhz?.let { "${it.toInt()} MHz" } ?: "--"

internal fun formatWatts(watts: Float?): String =
    watts?.let {
        if (it < 10f) String.format(Locale.US, "%.1f W", it) else "${it.toInt()} W"
    } ?: "--"

internal fun formatFanSpeed(fanRpm: Int?, fanPercent: Float?): String = when {
    fanRpm != null && fanPercent != null -> "$fanRpm RPM · ${fanPercent.toInt()}%"
    fanRpm != null -> "$fanRpm RPM"
    fanPercent != null -> "${fanPercent.toInt()}%"
    else -> "--"
}

internal fun formatFanSubtitle(fanRpm: Int?, fanPercent: Float?, fallbackLabel: String): String = when {
    fanRpm != null && fanPercent != null -> "$fanRpm RPM (${fanPercent.toInt()}%)"
    fanRpm == 0 -> "Idle / 0 dB"
    fanRpm != null -> "Active RPM"
    fanPercent != null -> "Fan Duty"
    else -> fallbackLabel
}
