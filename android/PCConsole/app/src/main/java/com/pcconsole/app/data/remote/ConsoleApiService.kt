package com.pcconsole.app.data.remote

import com.pcconsole.app.data.model.ProcessInfo
import com.pcconsole.app.data.model.SystemOverviewMetrics
import retrofit2.Response
import retrofit2.http.GET
import retrofit2.http.POST
import retrofit2.http.Path

/**
 * REST API client interface for PC Console.
 * Used for initial discovery, paired authentication negotiation, and HTTP fallbacks.
 */
interface ConsoleApiService {

    @GET("/api/v1/status")
    suspend fun getSystemStatus(): Response<SystemOverviewMetrics>

    @GET("/api/v1/processes")
    suspend fun getProcesses(): Response<List<ProcessInfo>>

    @POST("/api/v1/processes/{pid}/kill")
    suspend fun killProcess(@Path("pid") pid: Int): Response<Unit>
}

