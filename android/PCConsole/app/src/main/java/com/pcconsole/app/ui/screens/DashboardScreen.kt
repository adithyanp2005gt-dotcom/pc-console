package com.pcconsole.app.ui.screens

import androidx.compose.animation.AnimatedVisibility
import androidx.compose.animation.fadeIn
import androidx.compose.animation.slideInVertically
import androidx.compose.foundation.BorderStroke
import androidx.compose.foundation.clickable
import androidx.compose.foundation.layout.Arrangement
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
import androidx.compose.material.icons.filled.Computer
import androidx.compose.material.icons.filled.Memory
import androidx.compose.material.icons.filled.NetworkCheck
import androidx.compose.material.icons.filled.Speed
import androidx.compose.material.icons.filled.SportsEsports
import androidx.compose.material.icons.filled.Storage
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
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.unit.dp
import com.pcconsole.app.data.model.ConnectionState
import com.pcconsole.app.ui.components.CircularGauge
import com.pcconsole.app.ui.components.DisconnectedView
import com.pcconsole.app.ui.components.LoadingView
import com.pcconsole.app.ui.components.MetricCard
import com.pcconsole.app.ui.components.SectionHeader
import com.pcconsole.app.ui.theme.CardBorder
import com.pcconsole.app.ui.theme.DarkSurface
import com.pcconsole.app.ui.theme.PrimaryAccent
import com.pcconsole.app.ui.theme.PrimaryText
import com.pcconsole.app.ui.theme.SecondaryAccent
import com.pcconsole.app.ui.theme.SecondaryText
import com.pcconsole.app.ui.theme.SuccessGreen
import com.pcconsole.app.ui.theme.WarningAmber
import com.pcconsole.app.ui.viewmodel.ConsoleUiState

@Composable
fun DashboardScreen(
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
                    message = "CONNECTING TO PC AGENT...",
                    subMessage = "Target: ${uiState.host}:${uiState.port} (${uiState.connectionType.name})"
                )
            }

            uiState.isDisconnectedAndNotDemo -> {
                DisconnectedView(
                    onConnectClick = onConnectClick,
                    onEnableDemoClick = onEnableDemoClick
                )
            }

            else -> {
                // Connected or Demo Mode: Display Live / Preview Dashboard
                DashboardTelemetryContent(
                    uiState = uiState,
                    onNavigateToGaming = onNavigateToGaming
                )
            }
        }
    }
}

@Composable
private fun DashboardTelemetryContent(
    uiState: ConsoleUiState,
    onNavigateToGaming: () -> Unit,
    modifier: Modifier = Modifier
) {
    val metrics = uiState.metrics

    Column(
        modifier = modifier.fillMaxWidth(),
        verticalArrangement = Arrangement.spacedBy(16.dp)
    ) {
        // Active Game Banner if detected
        if (uiState.gamingStats.isGameActive) {
            GamingBanner(
                gameTitle = uiState.gamingStats.gameTitle,
                fps = uiState.gamingStats.currentFps,
                onClick = onNavigateToGaming
            )
        }

        // Circular Progress Indicators for CPU & GPU
        SectionHeader(
            title = "Processor Gauges",
            icon = Icons.Default.Speed,
            badgeText = "REAL-TIME"
        )

        Row(
            modifier = Modifier.fillMaxWidth(),
            horizontalArrangement = Arrangement.spacedBy(12.dp)
        ) {
            Card(
                modifier = Modifier
                    .weight(1f)
                    .clip(RoundedCornerShape(16.dp)),
                colors = CardDefaults.cardColors(containerColor = DarkSurface),
                border = BorderStroke(1.dp, CardBorder)
            ) {
                Column(
                    modifier = Modifier
                        .fillMaxWidth()
                        .padding(16.dp),
                    horizontalAlignment = Alignment.CenterHorizontally
                ) {
                    CircularGauge(
                        valuePercent = metrics.cpu.totalLoadPercent,
                        label = "CPU Load",
                        subLabel = "${metrics.cpu.averageTemperatureCelsius?.toInt() ?: 0}°C",
                        accentColor = PrimaryAccent,
                        size = 120.dp
                    )
                    Spacer(modifier = Modifier.height(8.dp))
                    Text(
                        text = metrics.cpu.name.ifEmpty { "Main CPU" },
                        style = MaterialTheme.typography.labelSmall,
                        color = SecondaryText,
                        maxLines = 1
                    )
                }
            }

            Card(
                modifier = Modifier
                    .weight(1f)
                    .clip(RoundedCornerShape(16.dp)),
                colors = CardDefaults.cardColors(containerColor = DarkSurface),
                border = BorderStroke(1.dp, CardBorder)
            ) {
                Column(
                    modifier = Modifier
                        .fillMaxWidth()
                        .padding(16.dp),
                    horizontalAlignment = Alignment.CenterHorizontally
                ) {
                    CircularGauge(
                        valuePercent = metrics.gpu.coreLoadPercent,
                        label = "GPU Load",
                        subLabel = "${metrics.gpu.temperatureCelsius?.toInt() ?: 0}°C",
                        accentColor = SecondaryAccent,
                        size = 120.dp
                    )
                    Spacer(modifier = Modifier.height(8.dp))
                    Text(
                        text = metrics.gpu.name.ifEmpty { "Main GPU" },
                        style = MaterialTheme.typography.labelSmall,
                        color = SecondaryText,
                        maxLines = 1
                    )
                }
            }
        }

        // Primary Metric Cards Grid
        SectionHeader(
            title = "System Telemetry",
            icon = Icons.Default.Computer
        )

        // CPU & GPU Temperature Row
        Row(
            modifier = Modifier.fillMaxWidth(),
            horizontalArrangement = Arrangement.spacedBy(12.dp)
        ) {
            val cpuTemp = metrics.cpu.averageTemperatureCelsius?.let { "${it.toInt()}°C" } ?: "--"
            val gpuTemp = metrics.gpu.temperatureCelsius?.let { "${it.toInt()}°C" } ?: "--"

            MetricCard(
                title = "CPU Temp",
                value = cpuTemp,
                icon = Icons.Default.Thermostat,
                subtitle = "Package Thermal",
                accentColor = if ((metrics.cpu.averageTemperatureCelsius ?: 0f) > 80f) WarningAmber else PrimaryAccent,
                modifier = Modifier.weight(1f)
            )

            MetricCard(
                title = "GPU Temp",
                value = gpuTemp,
                icon = Icons.Default.Thermostat,
                subtitle = "Core Thermal",
                accentColor = if ((metrics.gpu.temperatureCelsius ?: 0f) > 80f) WarningAmber else SecondaryAccent,
                modifier = Modifier.weight(1f)
            )
        }

        // RAM Usage Card
        val usedRamGb = String.format("%.1f", metrics.memory.usedBytes / 1_073_741_824f)
        val totalRamGb = String.format("%.0f", metrics.memory.totalBytes / 1_073_741_824f)
        MetricCard(
            title = "RAM Usage",
            value = "${metrics.memory.usedPercent.toInt()}%",
            icon = Icons.Default.Memory,
            subtitle = "$usedRamGb GB / $totalRamGb GB (${metrics.memory.memoryType} ${metrics.memory.speedMhz} MHz)",
            progress = metrics.memory.usedPercent / 100f,
            accentColor = WarningAmber
        )

        // Storage Usage Card
        val primaryDisk = metrics.storageList.firstOrNull()
        if (primaryDisk != null) {
            val usedStorageGb = primaryDisk.usedBytes / 1_000_000_000L
            val totalStorageGb = primaryDisk.totalBytes / 1_000_000_000L
            MetricCard(
                title = "Storage (${primaryDisk.driveLetter})",
                value = "${primaryDisk.usedPercent.toInt()}%",
                icon = Icons.Default.Storage,
                subtitle = "$usedStorageGb GB used of $totalStorageGb GB (${primaryDisk.label})",
                progress = primaryDisk.usedPercent / 100f,
                accentColor = SuccessGreen
            )
        }

        // Network Activity Cards
        val primaryNet = metrics.networkList.firstOrNull()
        val downSpeedMb = String.format("%.2f MB/s", (primaryNet?.bytesReceivedPerSec ?: 0L) / 1_000_000f)
        val upSpeedMb = String.format("%.2f MB/s", (primaryNet?.bytesSentPerSec ?: 0L) / 1_000_000f)

        Row(
            modifier = Modifier.fillMaxWidth(),
            horizontalArrangement = Arrangement.spacedBy(12.dp)
        ) {
            MetricCard(
                title = "Download",
                value = downSpeedMb,
                icon = Icons.Default.NetworkCheck,
                subtitle = "Bandwidth In",
                accentColor = PrimaryAccent,
                modifier = Modifier.weight(1f)
            )

            MetricCard(
                title = "Upload",
                value = upSpeedMb,
                icon = Icons.Default.NetworkCheck,
                subtitle = "Bandwidth Out",
                accentColor = SecondaryAccent,
                modifier = Modifier.weight(1f)
            )
        }
    }
}

@Composable
private fun GamingBanner(
    gameTitle: String,
    fps: Int,
    onClick: () -> Unit,
    modifier: Modifier = Modifier
) {
    Card(
        modifier = modifier
            .fillMaxWidth()
            .clip(RoundedCornerShape(16.dp))
            .clickable { onClick() },
        shape = RoundedCornerShape(16.dp),
        colors = CardDefaults.cardColors(containerColor = DarkSurface),
        border = BorderStroke(1.dp, SecondaryAccent.copy(alpha = 0.5f))
    ) {
        Row(
            modifier = Modifier
                .fillMaxWidth()
                .padding(16.dp),
            horizontalArrangement = Arrangement.SpaceBetween,
            verticalAlignment = Alignment.CenterVertically
        ) {
            Row(
                verticalAlignment = Alignment.CenterVertically,
                horizontalArrangement = Arrangement.spacedBy(12.dp)
            ) {
                Icon(
                    imageVector = Icons.Default.SportsEsports,
                    contentDescription = "Game Active",
                    tint = SecondaryAccent,
                    modifier = Modifier.size(28.dp)
                )
                Column {
                    Text(
                        text = "ACTIVE GAME DETECTED",
                        style = MaterialTheme.typography.labelSmall,
                        color = SecondaryAccent,
                        fontWeight = FontWeight.Bold
                    )
                    Text(
                        text = gameTitle,
                        style = MaterialTheme.typography.titleMedium,
                        fontWeight = FontWeight.Bold,
                        color = PrimaryText
                    )
                }
            }

            Row(
                verticalAlignment = Alignment.CenterVertically,
                horizontalArrangement = Arrangement.spacedBy(8.dp)
            ) {
                Column(horizontalAlignment = Alignment.End) {
                    Text(
                        text = "$fps FPS",
                        style = MaterialTheme.typography.titleMedium,
                        fontWeight = FontWeight.Black,
                        color = SuccessGreen
                    )
                    Text(
                        text = "Telemetry Live",
                        style = MaterialTheme.typography.labelSmall,
                        color = SecondaryText
                    )
                }
                Icon(
                    imageVector = Icons.AutoMirrored.Filled.ArrowForward,
                    contentDescription = "Open Gaming Stats",
                    tint = SecondaryText,
                    modifier = Modifier.size(16.dp)
                )
            }
        }
    }
}

