package com.pcconsole.app.ui.screens

import androidx.compose.foundation.BorderStroke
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
import androidx.compose.foundation.layout.width
import androidx.compose.foundation.rememberScrollState
import androidx.compose.foundation.shape.CircleShape
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.foundation.verticalScroll
import androidx.compose.material.icons.Icons
import androidx.compose.material.icons.automirrored.filled.VolumeOff
import androidx.compose.material.icons.automirrored.filled.VolumeUp
import androidx.compose.material.icons.filled.Bedtime
import androidx.compose.material.icons.filled.BrightnessMedium
import androidx.compose.material.icons.filled.Apps
import androidx.compose.material.icons.filled.Assessment
import androidx.compose.material.icons.filled.Calculate
import androidx.compose.material.icons.filled.Clear
import androidx.compose.material.icons.filled.Description
import androidx.compose.material.icons.filled.Folder
import androidx.compose.material.icons.filled.Language
import androidx.compose.material.icons.filled.Terminal
import androidx.compose.material.icons.filled.Close
import androidx.compose.material.icons.filled.Lock
import androidx.compose.material.icons.filled.PowerSettingsNew
import androidx.compose.material.icons.filled.RestartAlt
import androidx.compose.material.icons.filled.Search
import androidx.compose.material.icons.filled.Tune
import androidx.compose.material.icons.filled.WbSunny
import androidx.compose.material3.AlertDialog
import androidx.compose.material3.Button
import androidx.compose.material3.ButtonDefaults
import androidx.compose.material3.Card
import androidx.compose.material3.CardDefaults
import androidx.compose.material3.Icon
import androidx.compose.material3.IconButton
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.OutlinedButton
import androidx.compose.material3.OutlinedTextField
import androidx.compose.material3.OutlinedTextFieldDefaults
import androidx.compose.material3.Slider
import androidx.compose.material3.SliderDefaults
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.clip
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.graphics.vector.ImageVector
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.unit.dp
import com.pcconsole.app.data.model.ConnectionState
import com.pcconsole.app.data.model.ProcessInfo
import com.pcconsole.app.ui.components.DisconnectedView
import com.pcconsole.app.ui.components.LoadingView
import com.pcconsole.app.ui.components.SectionHeader
import com.pcconsole.app.ui.theme.CardBorder
import com.pcconsole.app.ui.theme.DangerRed
import com.pcconsole.app.ui.theme.DarkBackground
import com.pcconsole.app.ui.theme.DarkSurface
import com.pcconsole.app.ui.theme.PrimaryAccent
import com.pcconsole.app.ui.theme.PrimaryText
import com.pcconsole.app.ui.theme.SecondaryAccent
import com.pcconsole.app.ui.theme.SecondarySurface
import com.pcconsole.app.ui.theme.SecondaryText
import com.pcconsole.app.ui.theme.WarningAmber
import com.pcconsole.app.ui.viewmodel.ConsoleUiState

@Composable
fun ManagementScreen(
    uiState: ConsoleUiState,
    onConnectClick: () -> Unit,
    onEnableDemoClick: () -> Unit,
    onSetVolume: (Float) -> Unit,
    onToggleMute: () -> Unit,
    onSetBrightness: (Float) -> Unit,
    onRequestPowerAction: (String) -> Unit,
    onDismissPowerAction: () -> Unit,
    onConfirmPowerAction: () -> Unit,
    onRequestProcessKill: (ProcessInfo) -> Unit,
    onDismissProcessKill: () -> Unit,
    onConfirmProcessKill: () -> Unit,
    onSearchProcesses: (String) -> Unit,
    onLaunchApplication: (String) -> Unit = {},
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
                    message = "SYNCING HOST MANAGEMENT HANDLERS...",
                    subMessage = "Authenticating administrative privilege token"
                )
            }

            uiState.isDisconnectedAndNotDemo -> {
                DisconnectedView(
                    onConnectClick = onConnectClick,
                    onEnableDemoClick = onEnableDemoClick
                )
            }

            else -> {
                ManagementContent(
                    uiState = uiState,
                    onSetVolume = onSetVolume,
                    onToggleMute = onToggleMute,
                    onSetBrightness = onSetBrightness,
                    onRequestPowerAction = onRequestPowerAction,
                    onRequestProcessKill = onRequestProcessKill,
                    onSearchProcesses = onSearchProcesses,
                    onLaunchApplication = onLaunchApplication
                )
            }
        }
    }

    // Power Confirmation Dialog
    if (uiState.pendingPowerAction != null) {
        AlertDialog(
            onDismissRequest = onDismissPowerAction,
            title = {
                Text(
                    text = "Confirm ${uiState.pendingPowerAction}",
                    style = MaterialTheme.typography.titleLarge,
                    fontWeight = FontWeight.Bold,
                    color = PrimaryText
                )
            },
            text = {
                Text(
                    text = "Are you sure you want to execute '${uiState.pendingPowerAction}' on the target PC? The action will be transmitted to the authenticated Windows agent.",
                    style = MaterialTheme.typography.bodyMedium,
                    color = SecondaryText
                )
            },
            confirmButton = {
                Button(
                    onClick = onConfirmPowerAction,
                    colors = ButtonDefaults.buttonColors(
                        containerColor = if (uiState.pendingPowerAction == "Shutdown") DangerRed else PrimaryAccent,
                        contentColor = DarkBackground
                    )
                ) {
                    Text("Execute", fontWeight = FontWeight.Bold)
                }
            },
            dismissButton = {
                OutlinedButton(onClick = onDismissPowerAction) {
                    Text("Cancel", color = SecondaryText)
                }
            },
            containerColor = DarkSurface,
            shape = RoundedCornerShape(16.dp)
        )
    }

    // Process Kill Confirmation Dialog
    if (uiState.processToKill != null) {
        val proc = uiState.processToKill
        AlertDialog(
            onDismissRequest = onDismissProcessKill,
            title = {
                Text(
                    text = "Terminate Process?",
                    style = MaterialTheme.typography.titleLarge,
                    fontWeight = FontWeight.Bold,
                    color = DangerRed
                )
            },
            text = {
                Text(
                    text = "Are you sure you want to kill '${proc?.name}' (PID: ${proc?.pid})? Any unsaved data in this application may be lost.",
                    style = MaterialTheme.typography.bodyMedium,
                    color = SecondaryText
                )
            },
            confirmButton = {
                Button(
                    onClick = onConfirmProcessKill,
                    colors = ButtonDefaults.buttonColors(
                        containerColor = DangerRed,
                        contentColor = Color.White
                    )
                ) {
                    Text("Terminate", fontWeight = FontWeight.Bold)
                }
            },
            dismissButton = {
                OutlinedButton(onClick = onDismissProcessKill) {
                    Text("Cancel", color = SecondaryText)
                }
            },
            containerColor = DarkSurface,
            shape = RoundedCornerShape(16.dp)
        )
    }
}

@Composable
private fun ManagementContent(
    uiState: ConsoleUiState,
    onSetVolume: (Float) -> Unit,
    onToggleMute: () -> Unit,
    onSetBrightness: (Float) -> Unit,
    onRequestPowerAction: (String) -> Unit,
    onRequestProcessKill: (ProcessInfo) -> Unit,
    onSearchProcesses: (String) -> Unit,
    onLaunchApplication: (String) -> Unit,
    modifier: Modifier = Modifier
) {
    Column(
        modifier = modifier.fillMaxWidth(),
        verticalArrangement = Arrangement.spacedBy(16.dp)
    ) {
        // 1. POWER CONTROL CARDS
        SectionHeader(
            title = "Power & Session Actions",
            icon = Icons.Default.PowerSettingsNew,
            badgeText = "ADMIN"
        )

        Row(modifier = Modifier.fillMaxWidth(), horizontalArrangement = Arrangement.spacedBy(10.dp)) {
            PowerActionButton(
                title = "Shutdown",
                icon = Icons.Default.PowerSettingsNew,
                accentColor = DangerRed,
                onClick = { onRequestPowerAction("Shutdown") },
                modifier = Modifier.weight(1f)
            )
            PowerActionButton(
                title = "Restart",
                icon = Icons.Default.RestartAlt,
                accentColor = WarningAmber,
                onClick = { onRequestPowerAction("Restart") },
                modifier = Modifier.weight(1f)
            )
        }

        Row(modifier = Modifier.fillMaxWidth(), horizontalArrangement = Arrangement.spacedBy(10.dp)) {
            PowerActionButton(
                title = "Sleep",
                icon = Icons.Default.Bedtime,
                accentColor = PrimaryAccent,
                onClick = { onRequestPowerAction("Sleep") },
                modifier = Modifier.weight(1f)
            )
            PowerActionButton(
                title = "Lock PC",
                icon = Icons.Default.Lock,
                accentColor = SecondaryAccent,
                onClick = { onRequestPowerAction("Lock") },
                modifier = Modifier.weight(1f)
            )
        }

        // 2. SYSTEM SLIDERS (VOLUME & BRIGHTNESS)
        SectionHeader(
            title = "Hardware Output Controls",
            icon = Icons.Default.Tune
        )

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
                verticalArrangement = Arrangement.spacedBy(16.dp)
            ) {
                // Master Volume Slider
                Column(verticalArrangement = Arrangement.spacedBy(4.dp)) {
                    Row(
                        modifier = Modifier.fillMaxWidth(),
                        horizontalArrangement = Arrangement.SpaceBetween,
                        verticalAlignment = Alignment.CenterVertically
                    ) {
                        Row(
                            verticalAlignment = Alignment.CenterVertically,
                            horizontalArrangement = Arrangement.spacedBy(8.dp)
                        ) {
                            IconButton(
                                onClick = onToggleMute,
                                modifier = Modifier.size(32.dp)
                            ) {
                                Icon(
                                    imageVector = if (uiState.isMuted) Icons.AutoMirrored.Filled.VolumeOff else Icons.AutoMirrored.Filled.VolumeUp,
                                    contentDescription = "Mute",
                                    tint = if (uiState.isMuted) DangerRed else PrimaryAccent,
                                    modifier = Modifier.size(20.dp)
                                )
                            }
                            Text(
                                text = "Master Audio Volume",
                                style = MaterialTheme.typography.titleMedium,
                                color = PrimaryText
                            )
                        }

                        Text(
                            text = if (uiState.isMuted) "MUTED" else "${uiState.masterVolume.toInt()}%",
                            style = MaterialTheme.typography.titleMedium,
                            fontWeight = FontWeight.Bold,
                            color = if (uiState.isMuted) DangerRed else PrimaryAccent
                        )
                    }

                    Slider(
                        value = if (uiState.isMuted) 0f else uiState.masterVolume,
                        onValueChange = onSetVolume,
                        valueRange = 0f..100f,
                        colors = SliderDefaults.colors(
                            thumbColor = PrimaryAccent,
                            activeTrackColor = PrimaryAccent,
                            inactiveTrackColor = SecondarySurface
                        )
                    )
                }

                // Display Brightness Slider
                Column(verticalArrangement = Arrangement.spacedBy(4.dp)) {
                    Row(
                        modifier = Modifier.fillMaxWidth(),
                        horizontalArrangement = Arrangement.SpaceBetween,
                        verticalAlignment = Alignment.CenterVertically
                    ) {
                        Row(
                            verticalAlignment = Alignment.CenterVertically,
                            horizontalArrangement = Arrangement.spacedBy(8.dp)
                        ) {
                            Icon(
                                imageVector = Icons.Default.WbSunny,
                                contentDescription = "Brightness",
                                tint = WarningAmber,
                                modifier = Modifier
                                    .padding(start = 6.dp)
                                    .size(20.dp)
                            )
                            Text(
                                text = "Display Brightness",
                                style = MaterialTheme.typography.titleMedium,
                                color = PrimaryText
                            )
                        }

                        Text(
                            text = "${uiState.displayBrightness.toInt()}%",
                            style = MaterialTheme.typography.titleMedium,
                            fontWeight = FontWeight.Bold,
                            color = WarningAmber
                        )
                    }

                    Slider(
                        value = uiState.displayBrightness,
                        onValueChange = onSetBrightness,
                        valueRange = 0f..100f,
                        colors = SliderDefaults.colors(
                            thumbColor = WarningAmber,
                            activeTrackColor = WarningAmber,
                            inactiveTrackColor = SecondarySurface
                        )
                    )
                }
            }
        }

        // 3. ALLOWLISTED APPLICATION LAUNCHER
        SectionHeader(
            title = "Quick Application Launcher",
            icon = Icons.Default.Apps,
            badgeText = "ALLOWLISTED"
        )

        Row(modifier = Modifier.fillMaxWidth(), horizontalArrangement = Arrangement.spacedBy(8.dp)) {
            AppLaunchButton(
                title = "TaskMgr",
                appKey = "taskmgr",
                icon = Icons.Default.Assessment,
                onClick = { onLaunchApplication("taskmgr") },
                modifier = Modifier.weight(1f)
            )
            AppLaunchButton(
                title = "Calculator",
                appKey = "calc",
                icon = Icons.Default.Calculate,
                onClick = { onLaunchApplication("calc") },
                modifier = Modifier.weight(1f)
            )
            AppLaunchButton(
                title = "Notepad",
                appKey = "notepad",
                icon = Icons.Default.Description,
                onClick = { onLaunchApplication("notepad") },
                modifier = Modifier.weight(1f)
            )
        }

        Row(modifier = Modifier.fillMaxWidth(), horizontalArrangement = Arrangement.spacedBy(8.dp)) {
            AppLaunchButton(
                title = "Terminal",
                appKey = "cmd",
                icon = Icons.Default.Terminal,
                onClick = { onLaunchApplication("cmd") },
                modifier = Modifier.weight(1f)
            )
            AppLaunchButton(
                title = "Explorer",
                appKey = "explorer",
                icon = Icons.Default.Folder,
                onClick = { onLaunchApplication("explorer") },
                modifier = Modifier.weight(1f)
            )
            AppLaunchButton(
                title = "Browser",
                appKey = "browser",
                icon = Icons.Default.Language,
                onClick = { onLaunchApplication("browser") },
                modifier = Modifier.weight(1f)
            )
        }

        // 4. RUNNING PROCESSES MANAGER
        SectionHeader(
            title = "Process Telemetry & Management",
            icon = Icons.Default.Tune,
            badgeText = "${uiState.processes.size} RUNNING"
        )

        // Search Input
        OutlinedTextField(
            value = uiState.processSearchQuery,
            onValueChange = onSearchProcesses,
            modifier = Modifier.fillMaxWidth(),
            placeholder = { Text("Filter processes by name or PID...", color = SecondaryText) },
            leadingIcon = {
                Icon(Icons.Default.Search, contentDescription = "Search", tint = SecondaryText)
            },
            trailingIcon = {
                if (uiState.processSearchQuery.isNotEmpty()) {
                    IconButton(onClick = { onSearchProcesses("") }) {
                        Icon(Icons.Default.Clear, contentDescription = "Clear", tint = SecondaryText)
                    }
                }
            },
            singleLine = true,
            shape = RoundedCornerShape(12.dp),
            colors = OutlinedTextFieldDefaults.colors(
                focusedContainerColor = DarkSurface,
                unfocusedContainerColor = DarkSurface,
                focusedBorderColor = PrimaryAccent,
                unfocusedBorderColor = CardBorder,
                focusedTextColor = PrimaryText,
                unfocusedTextColor = PrimaryText
            )
        )

        val filteredProcesses = if (uiState.processSearchQuery.isBlank()) {
            uiState.processes
        } else {
            uiState.processes.filter {
                it.name.contains(uiState.processSearchQuery, ignoreCase = true) ||
                    it.pid.toString().contains(uiState.processSearchQuery)
            }
        }

        Column(verticalArrangement = Arrangement.spacedBy(8.dp)) {
            filteredProcesses.forEach { process ->
                ProcessItemRow(
                    process = process,
                    onKillClick = { onRequestProcessKill(process) }
                )
            }
        }
    }
}

@Composable
private fun PowerActionButton(
    title: String,
    icon: ImageVector,
    accentColor: Color,
    onClick: () -> Unit,
    modifier: Modifier = Modifier
) {
    Card(
        modifier = modifier
            .clip(RoundedCornerShape(14.dp))
            .clickable { onClick() },
        shape = RoundedCornerShape(14.dp),
        colors = CardDefaults.cardColors(containerColor = DarkSurface),
        border = BorderStroke(1.dp, CardBorder)
    ) {
        Row(
            modifier = Modifier
                .fillMaxWidth()
                .padding(14.dp),
            verticalAlignment = Alignment.CenterVertically,
            horizontalArrangement = Arrangement.spacedBy(10.dp)
        ) {
            Box(
                modifier = Modifier
                    .size(36.dp)
                    .clip(CircleShape)
                    .background(accentColor.copy(alpha = 0.15f)),
                contentAlignment = Alignment.Center
            ) {
                Icon(
                    imageVector = icon,
                    contentDescription = title,
                    tint = accentColor,
                    modifier = Modifier.size(18.dp)
                )
            }

            Text(
                text = title,
                style = MaterialTheme.typography.titleMedium,
                fontWeight = FontWeight.Bold,
                color = PrimaryText
            )
        }
    }
}

@Composable
private fun ProcessItemRow(
    process: ProcessInfo,
    onKillClick: () -> Unit,
    modifier: Modifier = Modifier
) {
    Card(
        modifier = modifier.fillMaxWidth(),
        shape = RoundedCornerShape(12.dp),
        colors = CardDefaults.cardColors(containerColor = DarkSurface),
        border = BorderStroke(1.dp, CardBorder)
    ) {
        Row(
            modifier = Modifier
                .fillMaxWidth()
                .padding(12.dp),
            horizontalArrangement = Arrangement.SpaceBetween,
            verticalAlignment = Alignment.CenterVertically
        ) {
            Column(modifier = Modifier.weight(1f)) {
                Row(
                    verticalAlignment = Alignment.CenterVertically,
                    horizontalArrangement = Arrangement.spacedBy(6.dp)
                ) {
                    Text(
                        text = process.name,
                        style = MaterialTheme.typography.titleSmall,
                        fontWeight = FontWeight.Bold,
                        color = PrimaryText,
                        maxLines = 1
                    )
                    Box(
                        modifier = Modifier
                            .background(SecondarySurface, RoundedCornerShape(4.dp))
                            .padding(horizontal = 4.dp, vertical = 1.dp)
                    ) {
                        Text(
                            text = "PID: ${process.pid}",
                            style = MaterialTheme.typography.labelSmall,
                            color = SecondaryText
                        )
                    }
                }

                Spacer(modifier = Modifier.height(2.dp))

                val ramMb = process.memoryWorkingSetBytes / 1_048_576L
                Text(
                    text = "CPU: ${process.cpuPercent}%  •  RAM: $ramMb MB  •  Threads: ${process.threadCount}",
                    style = MaterialTheme.typography.bodySmall,
                    color = SecondaryText
                )
            }

            // Kill Button
            Box(
                modifier = Modifier
                    .clip(RoundedCornerShape(8.dp))
                    .background(DangerRed.copy(alpha = 0.12f))
                    .clickable { onKillClick() }
                    .padding(horizontal = 10.dp, vertical = 6.dp)
            ) {
                Text(
                    text = "KILL",
                    style = MaterialTheme.typography.labelSmall,
                    fontWeight = FontWeight.Black,
                    color = DangerRed
                )
            }
        }
    }
}

@Composable
private fun AppLaunchButton(
    title: String,
    appKey: String,
    icon: ImageVector,
    onClick: () -> Unit,
    modifier: Modifier = Modifier
) {
    Card(
        modifier = modifier
            .clip(RoundedCornerShape(12.dp))
            .clickable { onClick() },
        shape = RoundedCornerShape(12.dp),
        colors = CardDefaults.cardColors(containerColor = DarkSurface),
        border = BorderStroke(1.dp, CardBorder)
    ) {
        Column(
            modifier = Modifier
                .fillMaxWidth()
                .padding(vertical = 12.dp, horizontal = 8.dp),
            horizontalAlignment = Alignment.CenterHorizontally,
            verticalArrangement = Arrangement.spacedBy(6.dp)
        ) {
            Box(
                modifier = Modifier
                    .size(32.dp)
                    .clip(CircleShape)
                    .background(PrimaryAccent.copy(alpha = 0.12f)),
                contentAlignment = Alignment.Center
            ) {
                Icon(
                    imageVector = icon,
                    contentDescription = title,
                    tint = PrimaryAccent,
                    modifier = Modifier.size(16.dp)
                )
            }

            Text(
                text = title,
                style = MaterialTheme.typography.labelMedium,
                fontWeight = FontWeight.Bold,
                color = PrimaryText,
                maxLines = 1
            )
        }
    }
}


