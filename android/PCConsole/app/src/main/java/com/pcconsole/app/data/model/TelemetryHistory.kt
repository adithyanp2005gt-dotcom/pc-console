package com.pcconsole.app.data.model

data class TelemetryHistory(
    val cpuUsageHistory: List<Float> = emptyList(),
    val gpuUsageHistory: List<Float> = emptyList(),
    val ramUsageHistory: List<Float> = emptyList(),
    val cpuTempHistory: List<Float> = emptyList(),
    val gpuTempHistory: List<Float> = emptyList(),
    val networkDownloadHistory: List<Float> = emptyList(), // in MB/s
    val networkUploadHistory: List<Float> = emptyList()     // in MB/s
)

