package com.pcconsole.app.data.model

data class GamingStats(
    val isGameActive: Boolean = false,
    val gameTitle: String = "",
    val processName: String = "",
    val currentFps: Int = 0,
    val avgFps: Int = 0,
    val minFps: Int = 0,
    val percentile99Fps: Int = 0,
    val cpuUsagePercent: Float = 0f,
    val cpuTempCelsius: Float = 0f,
    val gpuUsagePercent: Float = 0f,
    val gpuTempCelsius: Float = 0f,
    val vramUsedMb: Long = 0,
    val vramTotalMb: Long = 0,
    val ramUsedMb: Long = 0,
    val sessionDurationSeconds: Long = 0,
    val fpsHistory: List<Float> = emptyList()
)

