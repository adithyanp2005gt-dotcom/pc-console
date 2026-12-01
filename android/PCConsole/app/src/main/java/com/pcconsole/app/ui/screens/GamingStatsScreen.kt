package com.pcconsole.app.ui.screens

import androidx.compose.foundation.BorderStroke
import androidx.compose.foundation.background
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
import androidx.compose.foundation.shape.CircleShape
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.foundation.verticalScroll
import androidx.compose.material.icons.Icons
import androidx.compose.material.icons.filled.Info
import androidx.compose.material.icons.filled.Memory
import androidx.compose.material.icons.filled.Schedule
import androidx.compose.material.icons.filled.Speed
import androidx.compose.material.icons.filled.SportsEsports
import androidx.compose.material.icons.filled.Thermostat
import androidx.compose.material3.Card
import androidx.compose.material3.CardDefaults
import androidx.compose.material3.Icon
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.clip
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.unit.dp
import com.pcconsole.app.data.model.ConnectionState
import com.pcconsole.app.data.model.GamingStats
import com.pcconsole.app.ui.components.ConsoleLineChart
import com.pcconsole.app.ui.components.DisconnectedView
import com.pcconsole.app.ui.components.LoadingView
import com.pcconsole.app.ui.components.MetricCard
import com.pcconsole.app.ui.components.SectionHeader
import com.pcconsole.app.ui.theme.CardBorder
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
fun GamingStatsScreen(
    uiState: ConsoleUiState,
    onConnectClick: () -> Unit,
    onEnableDemoClick: () -> Unit,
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
                    message = "SEARCHING FOR ACTIVE GAME HOOK...",
                    subMessage = "Scanning graphics presentation API & process telemetry"
                )
            }

            uiState.isDisconnectedAndNotDemo -> {
                DisconnectedView(
                    onConnectClick = onConnectClick,
                    onEnableDemoClick = onEnableDemoClick
                )
            }

            else -> {
                GamingStatsContent(gaming = uiState.gamingStats)
            }
        }
    }
}

@Composable
private fun GamingStatsContent(
    gaming: GamingStats,
    modifier: Modifier = Modifier
) {
    Column(
        modifier = modifier.fillMaxWidth(),
        verticalArrangement = Arrangement.spacedBy(16.dp)
    ) {
        // Active Game Header Card
        Card(
            modifier = Modifier.fillMaxWidth(),
            shape = RoundedCornerShape(16.dp),
            colors = CardDefaults.cardColors(containerColor = DarkSurface),
            border = BorderStroke(1.dp, CardBorder)
        ) {
            Column(
                modifier = Modifier
                    .fillMaxWidth()
                    .padding(16.dp),
                verticalArrangement = Arrangement.spacedBy(8.dp)
            ) {
                Row(
                    modifier = Modifier.fillMaxWidth(),
                    horizontalArrangement = Arrangement.SpaceBetween,
                    verticalAlignment = Alignment.CenterVertically
                ) {
                    Row(
                        verticalAlignment = Alignment.CenterVertically,
                        horizontalArrangement = Arrangement.spacedBy(8.dp)
                    ) {
                        Box(
                            modifier = Modifier
                                .size(10.dp)
                                .clip(CircleShape)
                                .background(if (gaming.isGameActive) SuccessGreen else SecondaryText)
                        )
                        Text(
                            text = if (gaming.isGameActive) "GAME SESSION ACTIVE" else "NO GAME CURRENTLY ACTIVE",
                            style = MaterialTheme.typography.labelSmall,
                            fontWeight = FontWeight.Bold,
                            color = if (gaming.isGameActive) SuccessGreen else SecondaryText
                        )
                    }

                    // Session Duration
                    Row(
                        verticalAlignment = Alignment.CenterVertically,
                        horizontalArrangement = Arrangement.spacedBy(4.dp)
                    ) {
                        Icon(
                            imageVector = Icons.Default.Schedule,
                            contentDescription = "Duration",
                            tint = SecondaryText,
                            modifier = Modifier.size(14.dp)
                        )
                        Text(
                            text = formatDuration(gaming.sessionDurationSeconds),
                            style = MaterialTheme.typography.labelSmall,
                            color = PrimaryText,
                            fontWeight = FontWeight.Bold
                        )
                    }
                }

                Text(
                    text = if (gaming.isGameActive) gaming.gameTitle else "Standby Mode",
                    style = MaterialTheme.typography.headlineMedium,
                    fontWeight = FontWeight.Black,
                    color = PrimaryText
                )

                if (gaming.isGameActive) {
                    Text(
                        text = "Executable: ${gaming.processName}",
                        style = MaterialTheme.typography.bodySmall,
                        color = SecondaryText
                    )
                }
            }
        }

        // Giant FPS Readout & Metrics Card
        Card(
            modifier = Modifier.fillMaxWidth(),
            shape = RoundedCornerShape(16.dp),
            colors = CardDefaults.cardColors(containerColor = DarkSurface),
            border = BorderStroke(1.dp, CardBorder)
        ) {
            Column(
                modifier = Modifier
                    .fillMaxWidth()
                    .padding(20.dp),
                verticalArrangement = Arrangement.spacedBy(14.dp)
            ) {
                Row(
                    modifier = Modifier.fillMaxWidth(),
                    horizontalArrangement = Arrangement.SpaceBetween,
                    verticalAlignment = Alignment.Bottom
                ) {
                    Column {
                        Text(
                            text = "CURRENT FRAME RATE",
                            style = MaterialTheme.typography.labelMedium,
                            color = SecondaryText,
                            fontWeight = FontWeight.Bold
                        )
                        Row(verticalAlignment = Alignment.Bottom) {
                            Text(
                                text = if (gaming.isGameActive) "${gaming.currentFps}" else "--",
                                style = MaterialTheme.typography.headlineLarge.copy(fontWeight = FontWeight.Black),
                                color = SuccessGreen
                            )
                            Spacer(modifier = Modifier.size(6.dp))
                            Text(
                                text = "FPS",
                                style = MaterialTheme.typography.titleMedium,
                                color = SecondaryText,
                                modifier = Modifier.padding(bottom = 6.dp)
                            )
                        }
                    }

                    // Min, Avg, 99th Percentile Pills
                    Row(horizontalArrangement = Arrangement.spacedBy(8.dp)) {
                        FpsStatPill(label = "MIN", value = "${gaming.minFps}")
                        FpsStatPill(label = "AVG", value = "${gaming.avgFps}", highlight = true)
                        FpsStatPill(label = "99%", value = "${gaming.percentile99Fps}")
                    }
                }

                // Real-time FPS history graph
                if (gaming.fpsHistory.isNotEmpty()) {
                    ConsoleLineChart(
                        title = "FPS Stability Trend",
                        dataPoints = gaming.fpsHistory,
                        unit = "FPS",
                        accentColor = SuccessGreen,
                        forcedMin = 60f,
                        forcedMax = 180f,
                        height = 130.dp
                    )
                }
            }
        }

        // Hardware Utilization During Game
        SectionHeader(
            title = "Hardware Load During Game",
            icon = Icons.Default.Speed,
            badgeText = "TELEMETRY"
        )

        Row(modifier = Modifier.fillMaxWidth(), horizontalArrangement = Arrangement.spacedBy(12.dp)) {
            MetricCard(
                title = "CPU Game Load",
                value = "${gaming.cpuUsagePercent.toInt()}%",
                icon = Icons.Default.Speed,
                subtitle = "${gaming.cpuTempCelsius.toInt()}°C Package",
                accentColor = PrimaryAccent,
                progress = gaming.cpuUsagePercent / 100f,
                modifier = Modifier.weight(1f)
            )

            MetricCard(
                title = "GPU Game Load",
                value = "${gaming.gpuUsagePercent.toInt()}%",
                icon = Icons.Default.Speed,
                subtitle = "${gaming.gpuTempCelsius.toInt()}°C Core",
                accentColor = SecondaryAccent,
                progress = gaming.gpuUsagePercent / 100f,
                modifier = Modifier.weight(1f)
            )
        }

        Row(modifier = Modifier.fillMaxWidth(), horizontalArrangement = Arrangement.spacedBy(12.dp)) {
            val vramGb = String.format("%.1f GB", gaming.vramUsedMb / 1024f)
            val ramGb = String.format("%.1f GB", gaming.ramUsedMb / 1024f)

            MetricCard(
                title = "VRAM Allocated",
                value = vramGb,
                icon = Icons.Default.Memory,
                subtitle = "of ${gaming.vramTotalMb / 1024} GB Total",
                accentColor = SecondaryAccent,
                modifier = Modifier.weight(1f)
            )

            MetricCard(
                title = "RAM Allocated",
                value = ramGb,
                icon = Icons.Default.Memory,
                subtitle = "Process Memory Set",
                accentColor = WarningAmber,
                modifier = Modifier.weight(1f)
            )
        }

        // Policy & Safety Note
        Card(
            modifier = Modifier.fillMaxWidth(),
            shape = RoundedCornerShape(12.dp),
            colors = CardDefaults.cardColors(containerColor = SecondarySurface),
            border = BorderStroke(1.dp, CardBorder)
        ) {
            Row(
                modifier = Modifier.padding(14.dp),
                verticalAlignment = Alignment.CenterVertically,
                horizontalArrangement = Arrangement.spacedBy(10.dp)
            ) {
                Icon(
                    imageVector = Icons.Default.Info,
                    contentDescription = "Architecture Notice",
                    tint = SecondaryText,
                    modifier = Modifier.size(20.dp)
                )
                Text(
                    text = "PC Console strictly provides real-time telemetry and hardware analytics. Touch controllers, virtual gamepads, and game input automation are prohibited by architecture.",
                    style = MaterialTheme.typography.bodySmall,
                    color = SecondaryText
                )
            }
        }
    }
}

@Composable
private fun FpsStatPill(
    label: String,
    value: String,
    highlight: Boolean = false
) {
    Box(
        modifier = Modifier
            .background(SecondarySurface, RoundedCornerShape(8.dp))
            .padding(horizontal = 8.dp, vertical = 6.dp)
    ) {
        Column(horizontalAlignment = Alignment.CenterHorizontally) {
            Text(
                text = label,
                style = MaterialTheme.typography.labelSmall,
                color = SecondaryText,
                fontWeight = FontWeight.Bold
            )
            Text(
                text = value,
                style = MaterialTheme.typography.titleMedium,
                fontWeight = FontWeight.Black,
                color = if (highlight) SuccessGreen else PrimaryText
            )
        }
    }
}

private fun formatDuration(seconds: Long): String {
    val hrs = seconds / 3600
    val mins = (seconds % 3600) / 60
    val secs = seconds % 60
    return if (hrs > 0) {
        String.format("%02d:%02d:%02d", hrs, mins, secs)
    } else {
        String.format("%02d:%02d", mins, secs)
    }
}

