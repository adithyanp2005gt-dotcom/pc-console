package com.pcconsole.app.data.model

data class ProcessInfo(
    val pid: Int,
    val name: String,
    val cpuPercent: Float = 0f,
    val memoryWorkingSetBytes: Long = 0,
    val threadCount: Int = 0,
    val priorityClass: String = "Normal"
)

