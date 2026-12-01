package com.pcconsole.app.data.local.dao

import androidx.room.Dao
import androidx.room.Insert
import androidx.room.OnConflictStrategy
import androidx.room.Query
import com.pcconsole.app.data.local.entity.EventLogEntity
import kotlinx.coroutines.flow.Flow

@Dao
interface EventLogDao {
    @Insert(onConflict = OnConflictStrategy.REPLACE)
    suspend fun insert(log: EventLogEntity): Long

    @Query("SELECT * FROM event_logs ORDER BY timestamp DESC LIMIT :limit")
    fun getRecentLogs(limit: Int = 100): Flow<List<EventLogEntity>>

    @Query("DELETE FROM event_logs WHERE timestamp < :olderThanTimestamp")
    suspend fun pruneLogs(olderThanTimestamp: Long): Int

    @Query("DELETE FROM event_logs")
    suspend fun clearAll()
}

