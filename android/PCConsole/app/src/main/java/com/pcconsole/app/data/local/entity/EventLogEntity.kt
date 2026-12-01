package com.pcconsole.app.data.local.entity

import androidx.room.Entity
import androidx.room.PrimaryKey

@Entity(tableName = "event_logs")
data class EventLogEntity(
    @PrimaryKey(autoGenerate = true)
    val id: Long = 0,
    val timestamp: Long = System.currentTimeMillis(),
    val level: String, // INFO, WARN, ERROR
    val source: String, // USB, WIFI, AGENT, APP
    val eventType: String,
    val message: String,
    val detailsJson: String? = null
)

