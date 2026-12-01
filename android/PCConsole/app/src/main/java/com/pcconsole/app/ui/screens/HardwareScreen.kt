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
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.foundation.verticalScroll
import androidx.compose.material.icons.Icons
import androidx.compose.material.icons.filled.DeveloperBoard
import androidx.compose.material.icons.filled.Memory
import androidx.compose.material.icons.filled.Speed
import androidx.compose.material.icons.filled.Storage
import androidx.compose.material.icons.filled.Thermostat
import androidx.compose.material3.Card
import androidx.compose.material3.CardDefaults
import androidx.compose.material3.Icon
import androidx.compose.material3.LinearProgressIndicator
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
import com.pcconsole.app.data.model.CpuMetrics
import com.pcconsole.app.data.model.GpuMetrics
import com.pcconsole.app.data.model.MemoryMetrics
import com.pcconsole.app.data.model.StorageMetrics
import com.pcconsole.app.ui.components.DisconnectedView
import com.pcconsole.app.ui.components.LoadingView
import com.pcconsole.app.ui.components.SectionHeader
import com.pcconsole.app.ui.components.formatClockGhz
import com.pcconsole.app.ui.components.formatClockMhz
import com.pcconsole.app.ui.components.formatFanSpeed
import com.pcconsole.app.ui.components.formatTempCelsius
import com.pcconsole.app.ui.components.formatWatts
import com.pcconsole.app.ui.theme.CardBorder
import com.pcconsole.app.ui.theme.DarkSurface
import com.pcconsole.app.ui.theme.GaugeTrackColor
import com.pcconsole.app.ui.theme.PrimaryAccent
import com.pcconsole.app.ui.theme.PrimaryText
import com.pcconsole.app.ui.theme.SecondaryAccent
import com.pcconsole.app.ui.theme.SecondarySurface
import com.pcconsole.app.ui.theme.SecondaryText
import com.pcconsole.app.ui.theme.SuccessGreen
import com.pcconsole.app.ui.theme.WarningAmber
import com.pcconsole.app.ui.viewmodel.ConsoleUiState

@Composable
fun HardwareScreen(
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
                    message = "READING HARDWARE SENSORS...",
                    subMessage = "Querying LibreHardwareMonitor registers"
                )
            }

            uiState.isDisconnectedAndNotDemo -> {
                DisconnectedView(
                    onConnectClick = onConnectClick,
                    onEnableDemoClick = onEnableDemoClick
                )
            }

            else -> {
                HardwareDetailsContent(uiState = uiState)
            }
        }
    }
}

@Composable
private fun HardwareDetailsContent(
    uiState: ConsoleUiState,
    modifier: Modifier = Modifier
) {
    val metrics = uiState.metrics

    Column(
        modifier = modifier.fillMaxWidth(),
        verticalArrangement = Arrangement.spacedBy(16.dp)
    ) {
        // 1. CPU SECTION
        val resolvedThreads = if (metrics.cpu.threadCount > 0) metrics.cpu.threadCount else metrics.cpu.coreCount
        SectionHeader(
            title = "Processor (CPU)",
            icon = Icons.Default.DeveloperBoard,
            badgeText = "${metrics.cpu.coreCount}C / ${resolvedThreads}T",
            accentColor = PrimaryAccent
        )
        CpuDetailsCard(cpu = metrics.cpu)

        // 2. GPU SECTION
        SectionHeader(
            title = "Graphics (GPU)",
            icon = Icons.Default.Speed,
            badgeText = "${metrics.gpu.memoryTotalMb / 1024} GB VRAM",
            accentColor = SecondaryAccent
        )
        GpuDetailsCard(gpu = metrics.gpu)

        // 3. MEMORY SECTION
        SectionHeader(
            title = "System Memory (RAM)",
            icon = Icons.Default.Memory,
            badgeText = "${metrics.memory.totalBytes / 1_073_741_824L} GB ${metrics.memory.memoryType}",
            accentColor = WarningAmber
        )
        MemoryDetailsCard(memory = metrics.memory)

        // 4. STORAGE SECTION
        SectionHeader(
            title = "Storage Drives",
            icon = Icons.Default.Storage,
            badgeText = "${metrics.storageList.size} DISKS",
            accentColor = SuccessGreen
        )
        StorageDrivesSection(drives = metrics.storageList)
    }
}

@Composable
private fun CpuDetailsCard(cpu: CpuMetrics, modifier: Modifier = Modifier) {
    Card(
        modifier = modifier.fillMaxWidth(),
        shape = RoundedCornerShape(16.dp),
        colors = CardDefaults.cardColors(containerColor = DarkSurface),
        border = BorderStroke(1.dp, CardBorder)
    ) {
        Column(
            modifier = Modifier
                .fillMaxWidth()
                .padding(16.dp),
            verticalArrangement = Arrangement.spacedBy(12.dp)
        ) {
            Text(
                text = cpu.name.ifEmpty { "Main Host Processor" },
                style = MaterialTheme.typography.titleMedium,
                fontWeight = FontWeight.Bold,
                color = PrimaryText
            )

            // Progress bar
            Column(verticalArrangement = Arrangement.spacedBy(4.dp)) {
                Row(
                    modifier = Modifier.fillMaxWidth(),
                    horizontalArrangement = Arrangement.SpaceBetween
                ) {
                    Text(
                        text = "Total Core Load",
                        style = MaterialTheme.typography.labelSmall,
                        color = SecondaryText
                    )
                    Text(
                        text = "${cpu.totalLoadPercent.toInt()}%",
                        style = MaterialTheme.typography.labelSmall,
                        color = PrimaryAccent,
                        fontWeight = FontWeight.Bold
                    )
                }
                LinearProgressIndicator(
                    progress = { cpu.totalLoadPercent / 100f },
                    modifier = Modifier
                        .fillMaxWidth()
                        .height(6.dp)
                        .clip(RoundedCornerShape(3.dp)),
                    color = PrimaryAccent,
                    trackColor = GaugeTrackColor
                )
            }

            // Specs 6-item grid
            val cpuThreads = if (cpu.threadCount > 0) cpu.threadCount else cpu.coreCount
            Row(modifier = Modifier.fillMaxWidth(), horizontalArrangement = Arrangement.spacedBy(8.dp)) {
                HardwareItemChip(
                    label = "TEMP",
                    value = formatTempCelsius(cpu.averageTemperatureCelsius),
                    accent = if ((cpu.averageTemperatureCelsius ?: 0f) > 80f) WarningAmber else PrimaryAccent,
                    modifier = Modifier.weight(1f)
                )
                HardwareItemChip(
                    label = "CLOCK",
                    value = formatClockGhz(cpu.clockMhz),
                    accent = PrimaryAccent,
                    modifier = Modifier.weight(1f)
                )
            }
            Row(modifier = Modifier.fillMaxWidth(), horizontalArrangement = Arrangement.spacedBy(8.dp)) {
                HardwareItemChip(
                    label = "POWER",
                    value = formatWatts(cpu.powerWatts),
                    accent = PrimaryAccent,
                    modifier = Modifier.weight(1f)
                )
                HardwareItemChip(
                    label = "BASE CLOCK",
                    value = formatClockGhz(cpu.baseClockMhz),
                    accent = SecondaryText,
                    modifier = Modifier.weight(1f)
                )
            }
            Row(modifier = Modifier.fillMaxWidth(), horizontalArrangement = Arrangement.spacedBy(8.dp)) {
                HardwareItemChip(
                    label = "CPU FAN",
                    value = formatFanSpeed(cpu.fanRpm, cpu.fanSpeedPercent),
                    accent = PrimaryAccent,
                    modifier = Modifier.weight(1f)
                )
                HardwareItemChip(
                    label = "TOPOLOGY",
                    value = "${cpu.coreCount}C / ${cpuThreads}T",
                    accent = SecondaryText,
                    modifier = Modifier.weight(1f)
                )
            }
        }
    }
}

@Composable
private fun GpuDetailsCard(gpu: GpuMetrics, modifier: Modifier = Modifier) {
    Card(
        modifier = modifier.fillMaxWidth(),
        shape = RoundedCornerShape(16.dp),
        colors = CardDefaults.cardColors(containerColor = DarkSurface),
        border = BorderStroke(1.dp, CardBorder)
    ) {
        Column(
            modifier = Modifier
                .fillMaxWidth()
                .padding(16.dp),
            verticalArrangement = Arrangement.spacedBy(12.dp)
        ) {
            Text(
                text = gpu.name.ifEmpty { "Discrete GPU" },
                style = MaterialTheme.typography.titleMedium,
                fontWeight = FontWeight.Bold,
                color = PrimaryText
            )

            // Core load bar
            Column(verticalArrangement = Arrangement.spacedBy(4.dp)) {
                Row(
                    modifier = Modifier.fillMaxWidth(),
                    horizontalArrangement = Arrangement.SpaceBetween
                ) {
                    Text(
                        text = "GPU Core Utilization",
                        style = MaterialTheme.typography.labelSmall,
                        color = SecondaryText
                    )
                    Text(
                        text = "${gpu.coreLoadPercent.toInt()}%",
                        style = MaterialTheme.typography.labelSmall,
                        color = SecondaryAccent,
                        fontWeight = FontWeight.Bold
                    )
                }
                LinearProgressIndicator(
                    progress = { gpu.coreLoadPercent / 100f },
                    modifier = Modifier
                        .fillMaxWidth()
                        .height(6.dp)
                        .clip(RoundedCornerShape(3.dp)),
                    color = SecondaryAccent,
                    trackColor = GaugeTrackColor
                )
            }

            // VRAM load bar
            val vramPercent = if (gpu.memoryTotalMb > 0) (gpu.memoryUsedMb.toFloat() / gpu.memoryTotalMb) * 100f else 0f
            Column(verticalArrangement = Arrangement.spacedBy(4.dp)) {
                Row(
                    modifier = Modifier.fillMaxWidth(),
                    horizontalArrangement = Arrangement.SpaceBetween
                ) {
                    Text(
                        text = "VRAM Usage",
                        style = MaterialTheme.typography.labelSmall,
                        color = SecondaryText
                    )
                    Text(
                        text = "${gpu.memoryUsedMb} MB / ${gpu.memoryTotalMb} MB (${vramPercent.toInt()}%)",
                        style = MaterialTheme.typography.labelSmall,
                        color = PrimaryText,
                        fontWeight = FontWeight.Bold
                    )
                }
                LinearProgressIndicator(
                    progress = { vramPercent / 100f },
                    modifier = Modifier
                        .fillMaxWidth()
                        .height(6.dp)
                        .clip(RoundedCornerShape(3.dp)),
                    color = SecondaryAccent,
                    trackColor = GaugeTrackColor
                )
            }

            // Specs grid
            Row(modifier = Modifier.fillMaxWidth(), horizontalArrangement = Arrangement.spacedBy(8.dp)) {
                HardwareItemChip(
                    label = "TEMP",
                    value = formatTempCelsius(gpu.temperatureCelsius),
                    accent = if ((gpu.temperatureCelsius ?: 0f) > 80f) WarningAmber else SecondaryAccent,
                    modifier = Modifier.weight(1f)
                )
                HardwareItemChip(
                    label = "CORE CLOCK",
                    value = formatClockMhz(gpu.coreClockMhz),
                    accent = SecondaryAccent,
                    modifier = Modifier.weight(1f)
                )
            }
            Row(modifier = Modifier.fillMaxWidth(), horizontalArrangement = Arrangement.spacedBy(8.dp)) {
                HardwareItemChip(
                    label = "POWER",
                    value = formatWatts(gpu.powerWatts),
                    accent = SecondaryAccent,
                    modifier = Modifier.weight(1f)
                )
                HardwareItemChip(
                    label = "GPU FAN",
                    value = formatFanSpeed(gpu.fanRpm, gpu.fanSpeedPercent),
                    accent = SecondaryAccent,
                    modifier = Modifier.weight(1f)
                )
            }
            Row(modifier = Modifier.fillMaxWidth(), horizontalArrangement = Arrangement.spacedBy(8.dp)) {
                HardwareItemChip(
                    label = "MEM CLOCK",
                    value = formatClockMhz(gpu.memoryClockMhz),
                    accent = SecondaryText,
                    modifier = Modifier.weight(1f)
                )
                HardwareItemChip(
                    label = "VRAM",
                    value = if (gpu.memoryTotalMb > 0) "${gpu.memoryUsedMb} / ${gpu.memoryTotalMb} MB" else "--",
                    accent = SecondaryText,
                    modifier = Modifier.weight(1f)
                )
            }
        }
    }
}

@Composable
private fun MemoryDetailsCard(memory: MemoryMetrics, modifier: Modifier = Modifier) {
    Card(
        modifier = modifier.fillMaxWidth(),
        shape = RoundedCornerShape(16.dp),
        colors = CardDefaults.cardColors(containerColor = DarkSurface),
        border = BorderStroke(1.dp, CardBorder)
    ) {
        Column(
            modifier = Modifier
                .fillMaxWidth()
                .padding(16.dp),
            verticalArrangement = Arrangement.spacedBy(12.dp)
        ) {
            val usedGb = String.format("%.1f", memory.usedBytes / 1_073_741_824f)
            val totalGb = String.format("%.0f", memory.totalBytes / 1_073_741_824f)
            val availableGb = String.format("%.1f", memory.availableBytes / 1_073_741_824f)

            Row(
                modifier = Modifier.fillMaxWidth(),
                horizontalArrangement = Arrangement.SpaceBetween,
                verticalAlignment = Alignment.CenterVertically
            ) {
                Column {
                    Text(
                        text = "$usedGb GB / $totalGb GB",
                        style = MaterialTheme.typography.titleLarge,
                        fontWeight = FontWeight.Black,
                        color = PrimaryText
                    )
                    Text(
                        text = "$availableGb GB Free Available",
                        style = MaterialTheme.typography.bodySmall,
                        color = SecondaryText
                    )
                }

                Text(
                    text = "${memory.usedPercent.toInt()}%",
                    style = MaterialTheme.typography.headlineMedium,
                    fontWeight = FontWeight.Black,
                    color = WarningAmber
                )
            }

            LinearProgressIndicator(
                progress = { memory.usedPercent / 100f },
                modifier = Modifier
                    .fillMaxWidth()
                    .height(8.dp)
                    .clip(RoundedCornerShape(4.dp)),
                color = WarningAmber,
                trackColor = GaugeTrackColor
            )

            Row(modifier = Modifier.fillMaxWidth(), horizontalArrangement = Arrangement.spacedBy(8.dp)) {
                HardwareItemChip(
                    label = "MEMORY TYPE",
                    value = memory.memoryType,
                    accent = WarningAmber,
                    modifier = Modifier.weight(1f)
                )
                HardwareItemChip(
                    label = "SPEED",
                    value = if (memory.speedMhz > 0) "${memory.speedMhz} MHz" else "Default",
                    accent = WarningAmber,
                    modifier = Modifier.weight(1f)
                )
            }
        }
    }
}

@Composable
private fun StorageDrivesSection(drives: List<StorageMetrics>, modifier: Modifier = Modifier) {
    Column(
        modifier = modifier.fillMaxWidth(),
        verticalArrangement = Arrangement.spacedBy(10.dp)
    ) {
        drives.forEach { drive ->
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
                    verticalArrangement = Arrangement.spacedBy(10.dp)
                ) {
                    val usedGb = drive.usedBytes / 1_000_000_000L
                    val totalGb = drive.totalBytes / 1_000_000_000L
                    val freeGb = drive.effectiveFreeBytes / 1_000_000_000L

                    Row(
                        modifier = Modifier.fillMaxWidth(),
                        horizontalArrangement = Arrangement.SpaceBetween,
                        verticalAlignment = Alignment.CenterVertically
                    ) {
                        Column {
                            Text(
                                text = "${drive.driveLetter} (${drive.label})",
                                style = MaterialTheme.typography.titleMedium,
                                fontWeight = FontWeight.Bold,
                                color = PrimaryText
                            )
                            Text(
                                text = "$usedGb GB used • $freeGb GB free of $totalGb GB",
                                style = MaterialTheme.typography.bodySmall,
                                color = SecondaryText
                            )
                        }

                        Text(
                            text = "${drive.usedPercent.toInt()}%",
                            style = MaterialTheme.typography.titleLarge,
                            fontWeight = FontWeight.Black,
                            color = SuccessGreen
                        )
                    }

                    LinearProgressIndicator(
                        progress = { drive.usedPercent / 100f },
                        modifier = Modifier
                            .fillMaxWidth()
                            .height(6.dp)
                            .clip(RoundedCornerShape(3.dp)),
                        color = SuccessGreen,
                        trackColor = GaugeTrackColor
                    )
                }
            }
        }
    }
}

@Composable
private fun HardwareItemChip(
    label: String,
    value: String,
    accent: Color,
    modifier: Modifier = Modifier
) {
    Box(
        modifier = modifier
            .background(SecondarySurface, RoundedCornerShape(8.dp))
            .padding(horizontal = 10.dp, vertical = 8.dp)
    ) {
        Column {
            Text(
                text = label,
                style = MaterialTheme.typography.labelSmall,
                color = SecondaryText,
                fontWeight = FontWeight.Bold
            )
            Text(
                text = value,
                style = MaterialTheme.typography.titleMedium,
                fontWeight = FontWeight.Bold,
                color = accent
            )
        }
    }
}

