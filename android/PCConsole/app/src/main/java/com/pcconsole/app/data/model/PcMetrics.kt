package com.pcconsole.app.data.model

data class CpuMetrics(
    val name: String = "",
    val totalLoadPercent: Float = 0f,
    val coreCount: Int = 0,
    val threadCount: Int = 0,
    val averageTemperatureCelsius: Float? = null,
    val powerWatts: Float? = null,
    val clockMhz: Float? = null,
    val baseClockMhz: Float? = null,
    val fanRpm: Int? = null,
    val fanSpeedPercent: Float? = null
)

data class GpuMetrics(
    val name: String = "",
    val coreLoadPercent: Float = 0f,
    val memoryUsedMb: Long = 0,
    val memoryTotalMb: Long = 0,
    val temperatureCelsius: Float? = null,
    val powerWatts: Float? = null,
    val fanSpeedPercent: Float? = null,
    val coreClockMhz: Float? = null,
    val memoryClockMhz: Float? = null,
    val fanRpm: Int? = null
)

data class MemoryMetrics(
    val usedBytes: Long = 0,
    val totalBytes: Long = 0,
    val usedPercent: Float = 0f,
    val availableBytes: Long = 0,
    val speedMhz: Int = 0,
    val memoryType: String = "DDR5"
)

data class StorageMetrics(
    val driveLetter: String = "",
    val label: String = "",
    val usedBytes: Long = 0,
    val totalBytes: Long = 0,
    val usedPercent: Float = 0f,
    val freeBytes: Long = 0,
    val readSpeedBps: Long = 0,
    val writeSpeedBps: Long = 0
) {
    val effectiveFreeBytes: Long
        get() = if (freeBytes > 0) freeBytes else (totalBytes - usedBytes).coerceAtLeast(0L)
}

data class NetworkMetrics(
    val adapterName: String = "",
    val bytesReceivedPerSec: Long = 0,
    val bytesSentPerSec: Long = 0,
    val totalReceivedBytes: Long = 0,
    val totalSentBytes: Long = 0
)

data class SystemOverviewMetrics(
    val timestamp: Long = System.currentTimeMillis(),
    val machineName: String = "",
    val osVersion: String = "",
    val uptimeSeconds: Long = 0,
    val cpu: CpuMetrics = CpuMetrics(),
    val gpu: GpuMetrics = GpuMetrics(),
    val memory: MemoryMetrics = MemoryMetrics(),
    val storageList: List<StorageMetrics> = emptyList(),
    val networkList: List<NetworkMetrics> = emptyList()
)
