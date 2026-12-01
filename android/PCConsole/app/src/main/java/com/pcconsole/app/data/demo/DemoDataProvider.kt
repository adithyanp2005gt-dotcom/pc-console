package com.pcconsole.app.data.demo

import com.pcconsole.app.data.model.CpuMetrics
import com.pcconsole.app.data.model.GamingStats
import com.pcconsole.app.data.model.GpuMetrics
import com.pcconsole.app.data.model.MemoryMetrics
import com.pcconsole.app.data.model.NetworkMetrics
import com.pcconsole.app.data.model.ProcessInfo
import com.pcconsole.app.data.model.StorageMetrics
import com.pcconsole.app.data.model.SystemOverviewMetrics
import com.pcconsole.app.data.model.TelemetryHistory
import kotlin.math.sin
import kotlin.random.Random

/**
 * Isolated Preview/Demo Data Provider.
 *
 * NOTE: This is strictly used for UI preview, layout validation, and offline testing.
 * It is clearly separated from live telemetry sources. When disconnected, the UI displays
 * "PC NOT CONNECTED" unless the user explicitly toggles Preview Mode.
 */
object DemoDataProvider {

    fun getInitialMetrics(): SystemOverviewMetrics {
        return SystemOverviewMetrics(
            timestamp = System.currentTimeMillis(),
            machineName = "VALHALLA-RIG-X",
            osVersion = "Windows 11 Pro 64-bit (Build 26100)",
            uptimeSeconds = 18450L, // ~5.1 hours
            cpu = CpuMetrics(
                name = "AMD Ryzen 9 7950X 16-Core Processor",
                totalLoadPercent = 38.4f,
                coreCount = 16,
                threadCount = 32,
                averageTemperatureCelsius = 58.2f,
                powerWatts = 105.4f,
                clockMhz = 4920.0f,
                baseClockMhz = 4500.0f,
                fanRpm = 1480,
                fanSpeedPercent = 48.0f
            ),
            gpu = GpuMetrics(
                name = "NVIDIA GeForce RTX 4090 (24 GB)",
                coreLoadPercent = 64.8f,
                memoryUsedMb = 9420L,
                memoryTotalMb = 24576L,
                temperatureCelsius = 62.5f,
                powerWatts = 265.0f,
                fanSpeedPercent = 54.0f,
                coreClockMhz = 2520.0f,
                memoryClockMhz = 10500.0f,
                fanRpm = 1850
            ),
            memory = MemoryMetrics(
                usedBytes = 22548578304L, // ~21 GB
                totalBytes = 68719476736L, // 64 GB
                usedPercent = 32.8f,
                availableBytes = 46170898432L,
                speedMhz = 6000,
                memoryType = "DDR5"
            ),
            storageList = listOf(
                StorageMetrics(
                    driveLetter = "C:",
                    label = "System NVMe",
                    usedBytes = 512000000000L, // 512 GB
                    totalBytes = 1000204886016L, // 1 TB
                    usedPercent = 51.2f,
                    freeBytes = 488204886016L,
                    readSpeedBps = 142000000L,
                    writeSpeedBps = 48000000L
                ),
                StorageMetrics(
                    driveLetter = "D:",
                    label = "Games SSD",
                    usedBytes = 1450000000000L, // 1.45 TB
                    totalBytes = 2000398934016L, // 2 TB
                    usedPercent = 72.5f,
                    freeBytes = 550398934016L,
                    readSpeedBps = 890000000L,
                    writeSpeedBps = 12000000L
                )
            ),
            networkList = listOf(
                NetworkMetrics(
                    adapterName = "Intel Ethernet Controller I226-V (2.5 GbE)",
                    bytesReceivedPerSec = 4520000L, // ~4.5 MB/s
                    bytesSentPerSec = 1120000L,     // ~1.1 MB/s
                    totalReceivedBytes = 14890000000L,
                    totalSentBytes = 4210000000L
                )
            )
        )
    }

    fun getInitialGamingStats(): GamingStats {
        val baseFps = 144f
        val history = (0 until 30).map { i ->
            (baseFps + sin(i * 0.4) * 12 + Random.nextInt(-4, 5)).toFloat().coerceIn(60f, 180f)
        }

        return GamingStats(
            isGameActive = true,
            gameTitle = "Cyberpunk 2077: Phantom Liberty",
            processName = "Cyberpunk2077.exe",
            currentFps = 142,
            avgFps = 138,
            minFps = 118,
            percentile99Fps = 124,
            cpuUsagePercent = 48.2f,
            cpuTempCelsius = 64.8f,
            gpuUsagePercent = 89.5f,
            gpuTempCelsius = 68.2f,
            vramUsedMb = 14820L,
            vramTotalMb = 24576L,
            ramUsedMb = 16400L,
            sessionDurationSeconds = 3490L, // ~58 mins
            fpsHistory = history
        )
    }

    fun getInitialHistory(): TelemetryHistory {
        val count = 25
        val cpuPoints = (0 until count).map { i ->
            (35f + sin(i * 0.3f) * 15f + Random.nextFloat() * 6f).coerceIn(10f, 95f)
        }
        val gpuPoints = (0 until count).map { i ->
            (60f + sin(i * 0.45f) * 22f + Random.nextFloat() * 8f).coerceIn(15f, 99f)
        }
        val ramPoints = (0 until count).map { i ->
            (32f + (i * 0.1f) + Random.nextFloat() * 2f).coerceIn(20f, 85f)
        }
        val cpuTempPoints = (0 until count).map { i ->
            (56f + sin(i * 0.25f) * 8f + Random.nextFloat() * 3f).coerceIn(40f, 85f)
        }
        val gpuTempPoints = (0 until count).map { i ->
            (61f + sin(i * 0.35f) * 7f + Random.nextFloat() * 3f).coerceIn(45f, 88f)
        }
        val netDownPoints = (0 until count).map { i ->
            (12f + sin(i * 0.5f) * 9f + Random.nextFloat() * 4f).coerceAtLeast(0.5f)
        }
        val netUpPoints = (0 until count).map { i ->
            (3.5f + sin(i * 0.4f) * 2f + Random.nextFloat() * 1.5f).coerceAtLeast(0.1f)
        }

        return TelemetryHistory(
            cpuUsageHistory = cpuPoints,
            gpuUsageHistory = gpuPoints,
            ramUsageHistory = ramPoints,
            cpuTempHistory = cpuTempPoints,
            gpuTempHistory = gpuTempPoints,
            networkDownloadHistory = netDownPoints,
            networkUploadHistory = netUpPoints
        )
    }

    fun getInitialProcesses(): List<ProcessInfo> {
        return listOf(
            ProcessInfo(pid = 18492, name = "Cyberpunk2077.exe", cpuPercent = 38.2f, memoryWorkingSetBytes = 17179869184L, threadCount = 142, priorityClass = "High"),
            ProcessInfo(pid = 4120, name = "devenv.exe (Visual Studio)", cpuPercent = 4.8f, memoryWorkingSetBytes = 1887436800L, threadCount = 98, priorityClass = "Normal"),
            ProcessInfo(pid = 8920, name = "chrome.exe", cpuPercent = 6.2f, memoryWorkingSetBytes = 2415919104L, threadCount = 64, priorityClass = "Normal"),
            ProcessInfo(pid = 6214, name = "Discord.exe", cpuPercent = 1.8f, memoryWorkingSetBytes = 524288000L, threadCount = 42, priorityClass = "Normal"),
            ProcessInfo(pid = 1248, name = "Steam.exe", cpuPercent = 0.5f, memoryWorkingSetBytes = 398458880L, threadCount = 38, priorityClass = "Normal"),
            ProcessInfo(pid = 9932, name = "Spotify.exe", cpuPercent = 0.9f, memoryWorkingSetBytes = 314572800L, threadCount = 28, priorityClass = "Normal"),
            ProcessInfo(pid = 11200, name = "obs64.exe", cpuPercent = 7.1f, memoryWorkingSetBytes = 1048576000L, threadCount = 76, priorityClass = "AboveNormal"),
            ProcessInfo(pid = 512, name = "dwm.exe (Desktop Window Manager)", cpuPercent = 2.4f, memoryWorkingSetBytes = 268435456L, threadCount = 24, priorityClass = "High"),
            ProcessInfo(pid = 8840, name = "PCConsole.Agent.exe", cpuPercent = 0.3f, memoryWorkingSetBytes = 48234496L, threadCount = 12, priorityClass = "Normal")
        )
    }

    fun generateNextTick(
        current: SystemOverviewMetrics,
        tick: Long
    ): SystemOverviewMetrics {
        val cpuJitter = (sin(tick * 0.25) * 8.0 + (Random.nextDouble() * 4.0 - 2.0)).toFloat()
        val newCpuLoad = (current.cpu.totalLoadPercent + cpuJitter).coerceIn(5f, 98f)
        val newCpuTemp = (55f + (newCpuLoad * 0.25f) + (Random.nextFloat() * 1.5f)).coerceIn(40f, 90f)

        val gpuJitter = (sin(tick * 0.35) * 10.0 + (Random.nextDouble() * 5.0 - 2.5)).toFloat()
        val newGpuLoad = (current.gpu.coreLoadPercent + gpuJitter).coerceIn(10f, 99f)
        val newGpuTemp = (58f + (newGpuLoad * 0.20f) + (Random.nextFloat() * 1.5f)).coerceIn(45f, 88f)

        return current.copy(
            timestamp = System.currentTimeMillis(),
            uptimeSeconds = current.uptimeSeconds + 1,
            cpu = current.cpu.copy(
                totalLoadPercent = newCpuLoad,
                averageTemperatureCelsius = newCpuTemp,
                powerWatts = (65f + (newCpuLoad * 0.8f)).coerceIn(45f, 170f),
                fanSpeedPercent = (35f + (newCpuTemp - 45f) * 1.4f).coerceIn(25f, 100f),
                fanRpm = (1100 + ((newCpuTemp - 45f) * 35f).toInt()).coerceIn(900, 3200)
            ),
            gpu = current.gpu.copy(
                coreLoadPercent = newGpuLoad,
                temperatureCelsius = newGpuTemp,
                powerWatts = (120f + (newGpuLoad * 2.1f)).coerceIn(80f, 450f),
                fanSpeedPercent = (40f + (newGpuTemp - 50f) * 1.5f).coerceIn(30f, 100f),
                fanRpm = (1300 + ((newGpuTemp - 50f) * 40f).toInt()).coerceIn(1000, 3500)
            ),
            networkList = current.networkList.map { net ->
                net.copy(
                    bytesReceivedPerSec = (4000000L + (Random.nextLong(-800000L, 1200000L))).coerceAtLeast(100000L),
                    bytesSentPerSec = (1000000L + (Random.nextLong(-300000L, 600000L))).coerceAtLeast(50000L)
                )
            }
        )
    }
}

