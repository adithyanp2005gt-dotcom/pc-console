package com.pcconsole.app.ui.screens

import androidx.compose.foundation.background
import androidx.compose.foundation.clickable
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.Spacer
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.height
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.rememberScrollState
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.foundation.verticalScroll
import androidx.compose.material.icons.Icons
import androidx.compose.material.icons.automirrored.filled.ArrowForward
import androidx.compose.material.icons.automirrored.filled.ShowChart
import androidx.compose.material.icons.filled.Memory
import androidx.compose.material.icons.filled.NetworkCheck
import androidx.compose.material.icons.filled.Speed
import androidx.compose.material.icons.filled.SportsEsports
import androidx.compose.material.icons.filled.Thermostat
import androidx.compose.material3.FilterChip
import androidx.compose.material3.FilterChipDefaults
import androidx.compose.material3.Icon
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.clip
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.unit.dp
import com.pcconsole.app.data.model.ConnectionState
import com.pcconsole.app.ui.components.ConsoleLineChart
import com.pcconsole.app.ui.components.DisconnectedView
import com.pcconsole.app.ui.components.LoadingView
import com.pcconsole.app.ui.components.SectionHeader
import com.pcconsole.app.ui.theme.DarkBackground
import com.pcconsole.app.ui.theme.DarkSurface
import com.pcconsole.app.ui.theme.PrimaryAccent
import com.pcconsole.app.ui.theme.PrimaryText
import com.pcconsole.app.ui.theme.SecondaryAccent
import com.pcconsole.app.ui.theme.SecondarySurface
import com.pcconsole.app.ui.theme.SecondaryText
import com.pcconsole.app.ui.theme.SuccessGreen
import com.pcconsole.app.ui.theme.WarningAmber
import com.pcconsole.app.ui.viewmodel.ConsoleUiState

@Composable
fun PerformanceScreen(
    uiState: ConsoleUiState,
    onConnectClick: () -> Unit,
    onEnableDemoClick: () -> Unit,
    onNavigateToGaming: () -> Unit,
    modifier: Modifier = Modifier
) {
    val scrollState = rememberScrollState()

    Column(
        modifier = modifier
            .fillMaxSize()
            .verticalScroll(scrollState)
            .padding(16.dp),
        verticalArrangement = Arrangement.spacedBy(16.dp)
    ) {
        when {
            uiState.connectionState == ConnectionState.CONNECTING -> {
                LoadingView(
                    message = "CALIBRATING TELEMETRY BUFFER...",
                    subMessage = "Synchronizing historical sensor timestamps"
                )
            }

            uiState.isDisconnectedAndNotDemo -> {
                DisconnectedView(
                    onConnectClick = onConnectClick,
                    onEnableDemoClick = onEnableDemoClick
                )
            }

            else -> {
                PerformanceChartsContent(
                    uiState = uiState,
                    onNavigateToGaming = onNavigateToGaming
                )
            }
        }
    }
}

@Composable
private fun PerformanceChartsContent(
    uiState: ConsoleUiState,
    onNavigateToGaming: () -> Unit,
    modifier: Modifier = Modifier
) {
    var selectedWindow by remember { mutableStateOf("30s") }
    val windowPoints = when (selectedWindow) {
        "15s" -> 15
        "30s" -> 30
        "60s" -> 60
        else -> 30
    }
    val history = uiState.history

    Column(
        modifier = modifier.fillMaxWidth(),
        verticalArrangement = Arrangement.spacedBy(16.dp)
    ) {
        // Controls Row: Window Selector & Gaming shortcut
        Row(
            modifier = Modifier.fillMaxWidth(),
            horizontalArrangement = Arrangement.SpaceBetween,
            verticalAlignment = Alignment.CenterVertically
        ) {
            Row(horizontalArrangement = Arrangement.spacedBy(6.dp)) {
                listOf("15s", "30s", "60s").forEach { window ->
                    FilterChip(
                        selected = selectedWindow == window,
                        onClick = { selectedWindow = window },
                        label = { Text(window, style = MaterialTheme.typography.labelSmall) },
                        colors = FilterChipDefaults.filterChipColors(
                            selectedContainerColor = PrimaryAccent,
                            selectedLabelColor = DarkBackground,
                            containerColor = SecondarySurface,
                            labelColor = SecondaryText
                        )
                    )
                }
            }

            // Gaming telemetry link button
            Row(
                modifier = Modifier
                    .clip(RoundedCornerShape(8.dp))
                    .background(SecondarySurface)
                    .clickable { onNavigateToGaming() }
                    .padding(horizontal = 10.dp, vertical = 6.dp),
                verticalAlignment = Alignment.CenterVertically,
                horizontalArrangement = Arrangement.spacedBy(6.dp)
            ) {
                Icon(
                    imageVector = Icons.Default.SportsEsports,
                    contentDescription = "Gaming Telemetry",
                    tint = SecondaryAccent,
                    modifier = Modifier.size(16.dp)
                )
                Text(
                    text = "GAMING STATS",
                    style = MaterialTheme.typography.labelSmall,
                    color = SecondaryAccent,
                    fontWeight = FontWeight.Bold
                )
                Icon(
                    imageVector = Icons.AutoMirrored.Filled.ArrowForward,
                    contentDescription = null,
                    tint = SecondaryAccent,
                    modifier = Modifier.size(12.dp)
                )
            }
        }

        // 1. CPU Usage History
        SectionHeader(
            title = "CPU Utilization Trend",
            icon = Icons.AutoMirrored.Filled.ShowChart,
            accentColor = PrimaryAccent,
            badgeText = "LOAD %"
        )
        ConsoleLineChart(
            title = "Processor Load History",
            dataPoints = history.cpuUsageHistory.takeLast(windowPoints),
            unit = "%",
            accentColor = PrimaryAccent,
            forcedMin = 0f,
            forcedMax = 100f
        )

        // 2. GPU Usage History
        SectionHeader(
            title = "GPU Core Utilization Trend",
            icon = Icons.Default.Speed,
            accentColor = SecondaryAccent,
            badgeText = "CORE %"
        )
        ConsoleLineChart(
            title = "Graphics Core Load History",
            dataPoints = history.gpuUsageHistory.takeLast(windowPoints),
            unit = "%",
            accentColor = SecondaryAccent,
            forcedMin = 0f,
            forcedMax = 100f
        )

        // 3. RAM Usage History
        SectionHeader(
            title = "System Memory Trend",
            icon = Icons.Default.Memory,
            accentColor = WarningAmber,
            badgeText = "RAM %"
        )
        ConsoleLineChart(
            title = "Allocated Memory History",
            dataPoints = history.ramUsageHistory.takeLast(windowPoints),
            unit = "%",
            accentColor = WarningAmber,
            forcedMin = 0f,
            forcedMax = 100f
        )

        // 4. CPU & GPU Thermals History
        SectionHeader(
            title = "Thermal Telemetry Trend",
            icon = Icons.Default.Thermostat,
            accentColor = WarningAmber,
            badgeText = "°CELSIUS"
        )
        ConsoleLineChart(
            title = "CPU Package Temperature",
            dataPoints = history.cpuTempHistory.takeLast(windowPoints),
            unit = "°C",
            accentColor = PrimaryAccent,
            forcedMin = 30f,
            forcedMax = 100f
        )
        ConsoleLineChart(
            title = "GPU Core Temperature",
            dataPoints = history.gpuTempHistory.takeLast(windowPoints),
            unit = "°C",
            accentColor = SecondaryAccent,
            forcedMin = 30f,
            forcedMax = 100f
        )

        // 5. Network Throughput History
        SectionHeader(
            title = "Network Bandwidth Trend",
            icon = Icons.Default.NetworkCheck,
            accentColor = SuccessGreen,
            badgeText = "MB/S"
        )
        ConsoleLineChart(
            title = "Download Speed Stream",
            dataPoints = history.networkDownloadHistory.takeLast(windowPoints),
            unit = "MB/s",
            accentColor = PrimaryAccent,
            forcedMin = 0f
        )
        ConsoleLineChart(
            title = "Upload Speed Stream",
            dataPoints = history.networkUploadHistory.takeLast(windowPoints),
            unit = "MB/s",
            accentColor = SecondaryAccent,
            forcedMin = 0f
        )
    }
}

