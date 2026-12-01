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
import androidx.compose.foundation.rememberScrollState
import androidx.compose.foundation.shape.CircleShape
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.foundation.verticalScroll
import androidx.compose.material.icons.Icons
import androidx.compose.material.icons.filled.Cable
import androidx.compose.material.icons.filled.Check
import androidx.compose.material.icons.filled.Info
import androidx.compose.material.icons.filled.Key
import androidx.compose.material.icons.filled.Palette
import androidx.compose.material.icons.filled.QrCodeScanner
import androidx.compose.material.icons.filled.Speed
import androidx.compose.material.icons.filled.Visibility
import androidx.compose.material.icons.filled.Wifi
import androidx.compose.material3.Button
import androidx.compose.material3.ButtonDefaults
import androidx.compose.material3.Card
import androidx.compose.material3.CardDefaults
import androidx.compose.material3.FilterChip
import androidx.compose.material3.FilterChipDefaults
import androidx.compose.material3.Icon
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.OutlinedTextField
import androidx.compose.material3.OutlinedTextFieldDefaults
import androidx.compose.material3.Switch
import androidx.compose.material3.SwitchDefaults
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.clip
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.unit.dp
import com.pcconsole.app.data.model.ConnectionState
import com.pcconsole.app.data.model.ConnectionType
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
import com.pcconsole.app.ui.theme.SuccessGreen
import com.pcconsole.app.ui.theme.WarningAmber
import com.pcconsole.app.ui.viewmodel.ConsoleUiState

import androidx.compose.foundation.lazy.LazyRow
import androidx.compose.foundation.lazy.items
import androidx.compose.material.icons.filled.Delete
import androidx.compose.material.icons.filled.Lock
import androidx.compose.material.icons.filled.Refresh
import androidx.compose.material.icons.filled.Search
import androidx.compose.material3.CircularProgressIndicator
import androidx.compose.material3.IconButton
import com.pcconsole.app.data.model.DiscoveredPc
import com.pcconsole.app.data.security.TrustedPc

@Composable
fun SettingsScreen(
    uiState: ConsoleUiState,
    onConnectionTypeChanged: (ConnectionType) -> Unit,
    onHostChanged: (String) -> Unit,
    onPortChanged: (String) -> Unit,
    onConnectClick: () -> Unit,
    onDisconnectClick: () -> Unit,
    onToggleDemoMode: () -> Unit,
    onSetRefreshInterval: (Long) -> Unit,
    onStartPairingClick: () -> Unit = {},
    onScanQrCodeClick: () -> Unit = {},
    onPairingPinChanged: (String) -> Unit = {},
    onSubmitPairingPin: () -> Unit = {},
    onDismissPairingDialog: () -> Unit = {},
    onRevokeTrustClick: () -> Unit = {},
    onStartPcDiscovery: () -> Unit = {},
    onRefreshPcDiscovery: () -> Unit = {},
    onConnectToDiscoveredPc: (DiscoveredPc) -> Unit = {},
    onConnectToTrustedPc: (TrustedPc) -> Unit = {},
    onRemoveTrustedPc: (String) -> Unit = {},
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
        // 1. CONNECTION MANAGEMENT CARD
        SectionHeader(
            title = "PC Connection Interface",
            icon = Icons.Default.Cable,
            badgeText = uiState.connectionState.name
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
                verticalArrangement = Arrangement.spacedBy(12.dp)
            ) {
                // USB vs Wi-Fi Selector
                Row(horizontalArrangement = Arrangement.spacedBy(8.dp)) {
                    FilterChip(
                        selected = uiState.connectionType == ConnectionType.USB,
                        onClick = { onConnectionTypeChanged(ConnectionType.USB) },
                        label = { Text("USB Link (Low Latency)") },
                        leadingIcon = {
                            Icon(Icons.Default.Cable, contentDescription = "USB", modifier = Modifier.size(16.dp))
                        },
                        colors = FilterChipDefaults.filterChipColors(
                            selectedContainerColor = PrimaryAccent,
                            selectedLabelColor = DarkBackground,
                            containerColor = SecondarySurface,
                            labelColor = SecondaryText
                        )
                    )

                    FilterChip(
                        selected = uiState.connectionType == ConnectionType.WIFI,
                        onClick = { onConnectionTypeChanged(ConnectionType.WIFI) },
                        label = { Text("Wi-Fi / LAN") },
                        leadingIcon = {
                            Icon(Icons.Default.Wifi, contentDescription = "Wi-Fi", modifier = Modifier.size(16.dp))
                        },
                        colors = FilterChipDefaults.filterChipColors(
                            selectedContainerColor = PrimaryAccent,
                            selectedLabelColor = DarkBackground,
                            containerColor = SecondarySurface,
                            labelColor = SecondaryText
                        )
                    )
                }

                // Inputs or USB Status Panel
                if (uiState.connectionType == ConnectionType.USB) {
                    Column(
                        modifier = Modifier
                            .fillMaxWidth()
                            .clip(RoundedCornerShape(12.dp))
                            .background(SecondarySurface)
                            .padding(12.dp),
                        verticalArrangement = Arrangement.spacedBy(8.dp)
                    ) {
                        Row(
                            modifier = Modifier.fillMaxWidth(),
                            horizontalArrangement = Arrangement.SpaceBetween,
                            verticalAlignment = Alignment.CenterVertically
                        ) {
                            Text("USB Cable Status", style = MaterialTheme.typography.bodyMedium, color = SecondaryText)
                            Text(
                                text = if (uiState.isUsbCableConnected) "PLUGGED IN" else "UNPLUGGED",
                                style = MaterialTheme.typography.bodyMedium,
                                fontWeight = FontWeight.Bold,
                                color = if (uiState.isUsbCableConnected) SuccessGreen else DangerRed
                            )
                        }

                        Row(
                            modifier = Modifier.fillMaxWidth(),
                            horizontalArrangement = Arrangement.SpaceBetween,
                            verticalAlignment = Alignment.CenterVertically
                        ) {
                            Text("USB Debugging (ADB)", style = MaterialTheme.typography.bodyMedium, color = SecondaryText)
                            Text(
                                text = if (uiState.isUsbDebuggingEnabled) "ENABLED" else "DISABLED",
                                style = MaterialTheme.typography.bodyMedium,
                                fontWeight = FontWeight.Bold,
                                color = if (uiState.isUsbDebuggingEnabled) SuccessGreen else WarningAmber
                            )
                        }

                        Row(
                            modifier = Modifier.fillMaxWidth(),
                            horizontalArrangement = Arrangement.SpaceBetween,
                            verticalAlignment = Alignment.CenterVertically
                        ) {
                            Text("Tunnel Endpoint", style = MaterialTheme.typography.bodyMedium, color = SecondaryText)
                            Text(
                                text = "wss://127.0.0.1:${uiState.port} (TLS)",
                                style = MaterialTheme.typography.bodyMedium,
                                fontWeight = FontWeight.Bold,
                                color = PrimaryAccent
                            )
                        }

                        if (!uiState.isUsbDebuggingEnabled) {
                            Spacer(modifier = Modifier.height(4.dp))
                            Column(
                                modifier = Modifier
                                    .fillMaxWidth()
                                    .clip(RoundedCornerShape(8.dp))
                                    .background(WarningAmber.copy(alpha = 0.12f))
                                    .padding(10.dp),
                                verticalArrangement = Arrangement.spacedBy(4.dp)
                            ) {
                                Text(
                                    text = "USB Debugging Required:",
                                    style = MaterialTheme.typography.titleSmall,
                                    fontWeight = FontWeight.Bold,
                                    color = WarningAmber
                                )
                                Text(
                                    text = "1. Open Android Settings > About phone.\n2. Tap 'Build number' 7 times.\n3. In Developer options, enable 'USB debugging'.\n4. Plug in cable and tap 'Allow USB debugging'.",
                                    style = MaterialTheme.typography.bodySmall,
                                    color = PrimaryText
                                )
                            }
                        }

                        if (!uiState.connectionDiagnostics.isNullOrBlank()) {
                            Text(
                                text = uiState.connectionDiagnostics,
                                style = MaterialTheme.typography.bodySmall,
                                color = if (uiState.connectionState == ConnectionState.CONNECTED) SuccessGreen else WarningAmber
                            )
                        }
                    }
                } else {
                    // ── Wi-Fi Mode: QR Pairing, Optional Discovery & Manual Fallback ──
                    Column(
                        modifier = Modifier
                            .fillMaxWidth()
                            .clip(RoundedCornerShape(12.dp))
                            .background(SecondarySurface)
                            .padding(12.dp),
                        verticalArrangement = Arrangement.spacedBy(10.dp)
                    ) {
                        Button(
                            onClick = onScanQrCodeClick,
                            modifier = Modifier.fillMaxWidth(),
                            shape = RoundedCornerShape(10.dp),
                            colors = ButtonDefaults.buttonColors(
                                containerColor = PrimaryAccent,
                                contentColor = DarkBackground
                            )
                        ) {
                            Icon(
                                imageVector = Icons.Default.QrCodeScanner,
                                contentDescription = "Scan QR Code",
                                modifier = Modifier.size(18.dp)
                            )
                            Spacer(modifier = Modifier.size(8.dp))
                            Text("SCAN QR CODE (RECOMMENDED)", fontWeight = FontWeight.Bold)
                        }

                        // Discovery Header & Action Row
                        Row(
                            modifier = Modifier.fillMaxWidth(),
                            horizontalArrangement = Arrangement.SpaceBetween,
                            verticalAlignment = Alignment.CenterVertically
                        ) {
                            Column {
                                Text(
                                    text = "Optional LAN Discovery (mDNS)",
                                    style = MaterialTheme.typography.titleSmall,
                                    fontWeight = FontWeight.Bold,
                                    color = PrimaryText
                                )
                                Text(
                                    text = "_pcconsole._tcp (Requires manual check)",
                                    style = MaterialTheme.typography.bodySmall,
                                    color = SecondaryText
                                )
                            }

                            Row(
                                horizontalArrangement = Arrangement.spacedBy(4.dp),
                                verticalAlignment = Alignment.CenterVertically
                            ) {
                                if (uiState.isDiscoveringPcs) {
                                    CircularProgressIndicator(
                                        modifier = Modifier.size(20.dp),
                                        color = PrimaryAccent,
                                        strokeWidth = 2.dp
                                    )
                                }

                                Button(
                                    onClick = {
                                        if (uiState.isDiscoveringPcs) onRefreshPcDiscovery() else onStartPcDiscovery()
                                    },
                                    shape = RoundedCornerShape(8.dp),
                                    colors = ButtonDefaults.buttonColors(
                                        containerColor = PrimaryAccent.copy(alpha = 0.2f),
                                        contentColor = PrimaryAccent
                                    ),
                                    contentPadding = androidx.compose.foundation.layout.PaddingValues(horizontal = 10.dp, vertical = 6.dp)
                                ) {
                                    Icon(
                                        imageVector = if (uiState.isDiscoveringPcs) Icons.Default.Refresh else Icons.Default.Search,
                                        contentDescription = "Scan",
                                        modifier = Modifier.size(16.dp)
                                    )
                                    Spacer(modifier = Modifier.size(6.dp))
                                    Text(
                                        text = if (uiState.isDiscoveringPcs) "SCANNING..." else "DISCOVER PCS",
                                        style = MaterialTheme.typography.labelMedium,
                                        fontWeight = FontWeight.Bold
                                    )
                                }
                            }
                        }

                        // Discovered PCs List
                        if (uiState.discoveredPcs.isNotEmpty()) {
                            Text(
                                text = "Discovered PC Console Hosts:",
                                style = MaterialTheme.typography.bodySmall,
                                fontWeight = FontWeight.SemiBold,
                                color = SecondaryAccent
                            )

                            Column(verticalArrangement = Arrangement.spacedBy(8.dp)) {
                                uiState.discoveredPcs.forEach { pc ->
                                    Card(
                                        modifier = Modifier.fillMaxWidth(),
                                        shape = RoundedCornerShape(10.dp),
                                        colors = CardDefaults.cardColors(containerColor = DarkSurface),
                                        border = BorderStroke(1.dp, if (pc.isPaired) SuccessGreen.copy(alpha = 0.5f) else CardBorder)
                                    ) {
                                        Column(
                                            modifier = Modifier
                                                .fillMaxWidth()
                                                .padding(10.dp),
                                            verticalArrangement = Arrangement.spacedBy(6.dp)
                                        ) {
                                            Row(
                                                modifier = Modifier.fillMaxWidth(),
                                                horizontalArrangement = Arrangement.SpaceBetween,
                                                verticalAlignment = Alignment.CenterVertically
                                            ) {
                                                Column(modifier = Modifier.weight(1f)) {
                                                    Row(verticalAlignment = Alignment.CenterVertically) {
                                                        Box(
                                                            modifier = Modifier
                                                                .size(8.dp)
                                                                .clip(CircleShape)
                                                                .background(SuccessGreen)
                                                        )
                                                        Spacer(modifier = Modifier.size(6.dp))
                                                        Text(
                                                            text = pc.hostName,
                                                            style = MaterialTheme.typography.titleSmall,
                                                            fontWeight = FontWeight.Bold,
                                                            color = PrimaryText
                                                        )
                                                    }
                                                    Text(
                                                        text = "${pc.ipAddress}:${pc.port}",
                                                        style = MaterialTheme.typography.bodySmall,
                                                        color = SecondaryText
                                                    )
                                                }

                                                Button(
                                                    onClick = { onConnectToDiscoveredPc(pc) },
                                                    shape = RoundedCornerShape(8.dp),
                                                    colors = ButtonDefaults.buttonColors(
                                                        containerColor = PrimaryAccent,
                                                        contentColor = DarkBackground
                                                    ),
                                                    contentPadding = androidx.compose.foundation.layout.PaddingValues(horizontal = 12.dp, vertical = 4.dp),
                                                    enabled = uiState.connectionState != ConnectionState.CONNECTING
                                                ) {
                                                    Text("CONNECT", style = MaterialTheme.typography.labelSmall, fontWeight = FontWeight.Bold)
                                                }
                                            }

                                            // Security and TLS Fingerprint Badge
                                            Row(
                                                modifier = Modifier.fillMaxWidth(),
                                                horizontalArrangement = Arrangement.SpaceBetween,
                                                verticalAlignment = Alignment.CenterVertically
                                            ) {
                                                Row(verticalAlignment = Alignment.CenterVertically) {
                                                    Icon(
                                                        Icons.Default.Lock,
                                                        contentDescription = "TLS",
                                                        tint = SuccessGreen,
                                                        modifier = Modifier.size(12.dp)
                                                    )
                                                    Spacer(modifier = Modifier.size(4.dp))
                                                    Text(
                                                        text = if (pc.tlsEnabled) "TLS 1.2/1.3 WSS" else "Plain WS",
                                                        style = MaterialTheme.typography.labelSmall,
                                                        color = if (pc.tlsEnabled) SuccessGreen else WarningAmber
                                                    )
                                                }

                                                if (!pc.certificateFingerprint.isNullOrBlank()) {
                                                    val check = com.pcconsole.app.data.security.FingerprintTrustManager.formatCheckCode(pc.certificateFingerprint)
                                                    Text(
                                                        text = if (pc.isPaired) "Trusted ($check)" else "Unverified ($check)",
                                                        style = MaterialTheme.typography.labelSmall,
                                                        color = if (pc.isPaired) SuccessGreen else WarningAmber
                                                    )
                                                }
                                            }
                                        }
                                    }
                                }
                            }
                        } else {
                            Text(
                                text = if (uiState.isDiscoveringPcs)
                                    "Scanning local Wi-Fi for PC Console agents..."
                                else
                                    "No PC Console agents discovered yet. Ensure the PC Agent is running on the same network or enter IP manually below.",
                                style = MaterialTheme.typography.bodySmall,
                                color = SecondaryText
                            )
                        }

                        // Saved Trusted PCs List
                        if (uiState.trustedPcs.isNotEmpty()) {
                            Spacer(modifier = Modifier.height(4.dp))
                            Text(
                                text = "Saved Trusted PCs (Pinned Certificates):",
                                style = MaterialTheme.typography.bodySmall,
                                fontWeight = FontWeight.SemiBold,
                                color = PrimaryText
                            )

                            Column(verticalArrangement = Arrangement.spacedBy(6.dp)) {
                                uiState.trustedPcs.forEach { trusted ->
                                    Row(
                                        modifier = Modifier
                                            .fillMaxWidth()
                                            .clip(RoundedCornerShape(8.dp))
                                            .background(DarkSurface)
                                            .padding(horizontal = 10.dp, vertical = 6.dp),
                                        horizontalArrangement = Arrangement.SpaceBetween,
                                        verticalAlignment = Alignment.CenterVertically
                                    ) {
                                        Column(modifier = Modifier.weight(1f)) {
                                            val check = com.pcconsole.app.data.security.FingerprintTrustManager.formatCheckCode(trusted.certificateFingerprint)
                                            Text(
                                                text = "${trusted.hostName} ($check)",
                                                style = MaterialTheme.typography.bodySmall,
                                                fontWeight = FontWeight.Bold,
                                                color = PrimaryText
                                            )
                                            Text(
                                                text = "${trusted.allAddresses().joinToString(", ")}:${trusted.port}",
                                                style = MaterialTheme.typography.labelSmall,
                                                color = SecondaryText
                                            )
                                        }

                                        Row(
                                            horizontalArrangement = Arrangement.spacedBy(4.dp),
                                            verticalAlignment = Alignment.CenterVertically
                                        ) {
                                            Button(
                                                onClick = { onConnectToTrustedPc(trusted) },
                                                shape = RoundedCornerShape(8.dp),
                                                colors = ButtonDefaults.buttonColors(
                                                    containerColor = PrimaryAccent,
                                                    contentColor = DarkBackground
                                                ),
                                                contentPadding = androidx.compose.foundation.layout.PaddingValues(horizontal = 10.dp, vertical = 2.dp),
                                                enabled = uiState.connectionState != ConnectionState.CONNECTING
                                            ) {
                                                Text("CONNECT", style = MaterialTheme.typography.labelSmall, fontWeight = FontWeight.Bold)
                                            }

                                            IconButton(
                                                onClick = { onRemoveTrustedPc(trusted.certificateFingerprint) },
                                                modifier = Modifier.size(28.dp)
                                            ) {
                                                Icon(
                                                    Icons.Default.Delete,
                                                    contentDescription = "Remove Trusted PC",
                                                    tint = DangerRed,
                                                    modifier = Modifier.size(16.dp)
                                                )
                                            }
                                        }
                                    }
                                }
                            }
                        }

                        // Manual IP Fallback Fields
                        Spacer(modifier = Modifier.height(4.dp))
                        Text(
                            text = "Manual Connection (Fallback):",
                            style = MaterialTheme.typography.bodySmall,
                            fontWeight = FontWeight.SemiBold,
                            color = SecondaryText
                        )

                        Row(
                            modifier = Modifier.fillMaxWidth(),
                            horizontalArrangement = Arrangement.spacedBy(8.dp)
                        ) {
                            OutlinedTextField(
                                value = uiState.host,
                                onValueChange = onHostChanged,
                                label = { Text("PC IP Address", color = SecondaryText) },
                                modifier = Modifier.weight(2f),
                                singleLine = true,
                                shape = RoundedCornerShape(10.dp),
                                colors = OutlinedTextFieldDefaults.colors(
                                    focusedTextColor = PrimaryText,
                                    unfocusedTextColor = PrimaryText,
                                    focusedBorderColor = PrimaryAccent,
                                    unfocusedBorderColor = CardBorder
                                )
                            )

                            OutlinedTextField(
                                value = uiState.port,
                                onValueChange = onPortChanged,
                                label = { Text("Port", color = SecondaryText) },
                                modifier = Modifier.weight(1f),
                                singleLine = true,
                                shape = RoundedCornerShape(10.dp),
                                colors = OutlinedTextFieldDefaults.colors(
                                    focusedTextColor = PrimaryText,
                                    unfocusedTextColor = PrimaryText,
                                    focusedBorderColor = PrimaryAccent,
                                    unfocusedBorderColor = CardBorder
                                )
                            )
                        }

                        // TLS Active Badge when connected over Wi-Fi
                        if (uiState.connectionState == ConnectionState.CONNECTED && uiState.isTlsActive) {
                            Row(
                                modifier = Modifier
                                    .fillMaxWidth()
                                    .clip(RoundedCornerShape(8.dp))
                                    .background(SuccessGreen.copy(alpha = 0.12f))
                                    .padding(8.dp),
                                verticalAlignment = Alignment.CenterVertically
                            ) {
                                Icon(
                                    Icons.Default.Lock,
                                    contentDescription = "TLS Verified",
                                    tint = SuccessGreen,
                                    modifier = Modifier.size(16.dp)
                                )
                                Spacer(modifier = Modifier.size(6.dp))
                                Column {
                                    Text(
                                        text = "WSS Connection Secured via TLS 1.3 / 1.2",
                                        style = MaterialTheme.typography.labelMedium,
                                        fontWeight = FontWeight.Bold,
                                        color = SuccessGreen
                                    )
                                    if (!uiState.verifiedFingerprint.isNullOrBlank()) {
                                        Text(
                                            text = "Pinned: ${uiState.verifiedFingerprint}",
                                            style = MaterialTheme.typography.labelSmall,
                                            color = PrimaryText
                                        )
                                    }
                                }
                            }
                        }

                        if (!uiState.connectionDiagnostics.isNullOrBlank()) {
                            Text(
                                text = uiState.connectionDiagnostics,
                                style = MaterialTheme.typography.bodySmall,
                                color = if (uiState.connectionState == ConnectionState.CONNECTED) SuccessGreen else WarningAmber
                            )
                        }
                    }
                }

                // Connect / Disconnect Buttons
                if (uiState.connectionState == ConnectionState.CONNECTED) {
                    Button(
                        onClick = onDisconnectClick,
                        modifier = Modifier.fillMaxWidth(),
                        shape = RoundedCornerShape(12.dp),
                        colors = ButtonDefaults.buttonColors(containerColor = DangerRed, contentColor = Color.White)
                    ) {
                        Text("DISCONNECT FROM PC", fontWeight = FontWeight.Bold)
                    }
                } else {
                    Button(
                        onClick = onConnectClick,
                        modifier = Modifier.fillMaxWidth(),
                        shape = RoundedCornerShape(12.dp),
                        colors = ButtonDefaults.buttonColors(containerColor = PrimaryAccent, contentColor = DarkBackground),
                        enabled = uiState.connectionState != ConnectionState.CONNECTING && uiState.connectionState != ConnectionState.FORWARDING
                    ) {
                        Text(
                            text = when (uiState.connectionState) {
                                ConnectionState.CONNECTING, ConnectionState.FORWARDING, ConnectionState.AUTHENTICATING -> "CONNECTING..."
                                else -> if (uiState.connectionType == ConnectionType.USB) "CONNECT OVER USB" else "CONNECT TO PC"
                            },
                            fontWeight = FontWeight.Bold
                        )
                    }
                }
            }
        }

        // 2. DEVICE PAIRING CARD
        SectionHeader(
            title = "Security & Device Pairing",
            icon = Icons.Default.Key,
            badgeText = if (uiState.isPaired) "TRUSTED" else "UNPAIRED"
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
                verticalArrangement = Arrangement.spacedBy(12.dp)
            ) {
                Row(
                    modifier = Modifier.fillMaxWidth(),
                    horizontalArrangement = Arrangement.SpaceBetween,
                    verticalAlignment = Alignment.CenterVertically
                ) {
                    Column(modifier = Modifier.weight(1f)) {
                        Text(
                            text = if (uiState.isPaired) "Trusted Device Status" else "Console Pairing Status",
                            style = MaterialTheme.typography.titleMedium,
                            fontWeight = FontWeight.Bold,
                            color = PrimaryText
                        )
                        Text(
                            text = if (uiState.isPaired)
                                "Encrypted credentials stored in hardware Keystore."
                            else
                                "Pair with PC Agent using a 6-digit one-time PIN.",
                            style = MaterialTheme.typography.bodySmall,
                            color = SecondaryText
                        )
                    }

                    Box(
                        modifier = Modifier
                            .background(
                                if (uiState.isPaired) SuccessGreen.copy(alpha = 0.15f) else WarningAmber.copy(alpha = 0.15f),
                                RoundedCornerShape(8.dp)
                            )
                            .padding(horizontal = 10.dp, vertical = 4.dp)
                    ) {
                        Text(
                            text = if (uiState.isPaired) "PAIRED" else "NOT PAIRED",
                            style = MaterialTheme.typography.labelSmall,
                            fontWeight = FontWeight.Black,
                            color = if (uiState.isPaired) SuccessGreen else WarningAmber
                        )
                    }
                }

                // Device Identification Info
                Column(
                    modifier = Modifier
                        .fillMaxWidth()
                        .background(SecondarySurface, RoundedCornerShape(10.dp))
                        .padding(10.dp),
                    verticalArrangement = Arrangement.spacedBy(4.dp)
                ) {
                    Text(
                        text = "Device ID: ${uiState.deviceId.take(16)}...",
                        style = MaterialTheme.typography.labelSmall,
                        color = SecondaryText
                    )
                    if (uiState.isPaired && uiState.pairedHost != null) {
                        Text(
                            text = "Paired Host: ${uiState.pairedHost}",
                            style = MaterialTheme.typography.labelSmall,
                            color = PrimaryAccent
                        )
                    }
                }

                // Action Buttons: Pair vs Revoke
                if (uiState.isPaired) {
                    Button(
                        onClick = onRevokeTrustClick,
                        modifier = Modifier.fillMaxWidth(),
                        shape = RoundedCornerShape(10.dp),
                        colors = ButtonDefaults.buttonColors(
                            containerColor = DangerRed.copy(alpha = 0.15f),
                            contentColor = DangerRed
                        ),
                        border = BorderStroke(1.dp, DangerRed.copy(alpha = 0.4f))
                    ) {
                        Text("REVOKE DEVICE TRUST & CLEAR TOKENS", fontWeight = FontWeight.Bold)
                    }
                } else {
                    Column(verticalArrangement = Arrangement.spacedBy(8.dp)) {
                        Button(
                            onClick = onScanQrCodeClick,
                            modifier = Modifier.fillMaxWidth(),
                            shape = RoundedCornerShape(10.dp),
                            colors = ButtonDefaults.buttonColors(
                                containerColor = PrimaryAccent,
                                contentColor = DarkBackground
                            )
                        ) {
                            Icon(Icons.Default.QrCodeScanner, contentDescription = "Scan QR Code", modifier = Modifier.size(18.dp))
                            Spacer(modifier = Modifier.size(8.dp))
                            Text("SCAN QR CODE TO PAIR", fontWeight = FontWeight.Bold)
                        }

                        Button(
                            onClick = onStartPairingClick,
                            modifier = Modifier.fillMaxWidth(),
                            shape = RoundedCornerShape(10.dp),
                            colors = ButtonDefaults.buttonColors(
                                containerColor = SecondarySurface,
                                contentColor = PrimaryAccent
                            )
                        ) {
                            Text("PAIR VIA 6-DIGIT PIN (CONNECTED SESSION)", fontWeight = FontWeight.Bold)
                        }
                    }
                }
            }
        }

        // 3. TELEMETRY REFRESH INTERVAL
        SectionHeader(
            title = "Telemetry Polling Rate",
            icon = Icons.Default.Speed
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
                verticalArrangement = Arrangement.spacedBy(10.dp)
            ) {
                Text(
                    text = "Configure how frequently the console streams hardware metrics:",
                    style = MaterialTheme.typography.bodySmall,
                    color = SecondaryText
                )

                Row(
                    modifier = Modifier.fillMaxWidth(),
                    horizontalArrangement = Arrangement.spacedBy(8.dp)
                ) {
                    listOf(
                        500L to "500ms (Turbo)",
                        1000L to "1s (Normal)",
                        2000L to "2s (Relaxed)"
                    ).forEach { (ms, title) ->
                        FilterChip(
                            selected = uiState.refreshIntervalMs == ms,
                            onClick = { onSetRefreshInterval(ms) },
                            label = { Text(title, style = MaterialTheme.typography.labelSmall) },
                            colors = FilterChipDefaults.filterChipColors(
                                selectedContainerColor = PrimaryAccent,
                                selectedLabelColor = DarkBackground,
                                containerColor = SecondarySurface,
                                labelColor = SecondaryText
                            ),
                            modifier = Modifier.weight(1f)
                        )
                    }
                }
            }
        }

        // 4. DEMO / PREVIEW MODE TOGGLE
        SectionHeader(
            title = "Offline Preview Mode",
            icon = Icons.Default.Visibility,
            badgeText = if (uiState.isDemoMode) "ON" else "OFF"
        )

        Card(
            modifier = Modifier.fillMaxWidth(),
            shape = RoundedCornerShape(16.dp),
            colors = CardDefaults.cardColors(containerColor = DarkSurface),
            border = BorderStroke(1.dp, CardBorder)
        ) {
            Row(
                modifier = Modifier
                    .fillMaxWidth()
                    .padding(16.dp),
                horizontalArrangement = Arrangement.SpaceBetween,
                verticalAlignment = Alignment.CenterVertically
            ) {
                Column(modifier = Modifier.weight(1f)) {
                    Text(
                        text = "Enable Simulated Preview Data",
                        style = MaterialTheme.typography.titleMedium,
                        fontWeight = FontWeight.Bold,
                        color = PrimaryText
                    )
                    Text(
                        text = "Test all dashboards, gauges, charts, and gaming telemetry offline without an active PC link.",
                        style = MaterialTheme.typography.bodySmall,
                        color = SecondaryText
                    )
                }

                Switch(
                    checked = uiState.isDemoMode,
                    onCheckedChange = { onToggleDemoMode() },
                    colors = SwitchDefaults.colors(
                        checkedThumbColor = SecondaryAccent,
                        checkedTrackColor = SecondaryAccent.copy(alpha = 0.35f),
                        uncheckedThumbColor = SecondaryText,
                        uncheckedTrackColor = SecondarySurface
                    )
                )
            }
        }

        // 5. THEME PALETTE PREVIEW
        SectionHeader(
            title = "Console Theme & Styling",
            icon = Icons.Default.Palette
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
                verticalArrangement = Arrangement.spacedBy(10.dp)
            ) {
                Text(
                    text = "High-contrast cyber console dark palette (Active)",
                    style = MaterialTheme.typography.bodySmall,
                    color = SecondaryText
                )

                Row(
                    modifier = Modifier.fillMaxWidth(),
                    horizontalArrangement = Arrangement.spacedBy(8.dp)
                ) {
                    ColorPill(name = "Cyan", color = PrimaryAccent, modifier = Modifier.weight(1f))
                    ColorPill(name = "Violet", color = SecondaryAccent, modifier = Modifier.weight(1f))
                    ColorPill(name = "Green", color = SuccessGreen, modifier = Modifier.weight(1f))
                    ColorPill(name = "Amber", color = WarningAmber, modifier = Modifier.weight(1f))
                }
            }
        }

        // 6. ABOUT PC CONSOLE
        SectionHeader(
            title = "About PC Console",
            icon = Icons.Default.Info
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
                verticalArrangement = Arrangement.spacedBy(8.dp)
            ) {
                Text(
                    text = "PC Console System Utility",
                    style = MaterialTheme.typography.titleMedium,
                    fontWeight = FontWeight.Bold,
                    color = PrimaryText
                )
                Text(
                    text = "Architecture Version: 1.0.0 (Protocol v1.0)\nEngineered for low-latency hardware telemetry, process diagnostics, and system management over USB & Wi-Fi.",
                    style = MaterialTheme.typography.bodySmall,
                    color = SecondaryText
                )
                Text(
                    text = "Notice: PC Console strictly excludes gamepad emulation, virtual joysticks, or touch gaming inputs.",
                    style = MaterialTheme.typography.labelSmall,
                    color = SecondaryAccent
                )
            }
        }
    }

    // Pairing PIN Dialog
    PairingDialog(
        isVisible = uiState.isPairingDialogVisible,
        pin = uiState.pairingInputPin,
        status = uiState.pairingStatus,
        onPinChange = onPairingPinChanged,
        onSubmit = onSubmitPairingPin,
        onDismiss = onDismissPairingDialog
    )
}

@Composable
private fun ColorPill(name: String, color: Color, modifier: Modifier = Modifier) {
    Box(
        modifier = modifier
            .clip(RoundedCornerShape(8.dp))
            .background(SecondarySurface)
            .padding(vertical = 8.dp),
        contentAlignment = Alignment.Center
    ) {
        Row(
            verticalAlignment = Alignment.CenterVertically,
            horizontalArrangement = Arrangement.spacedBy(6.dp)
        ) {
            Box(
                modifier = Modifier
                    .size(10.dp)
                    .clip(CircleShape)
                    .background(color)
            )
            Text(
                text = name,
                style = MaterialTheme.typography.labelSmall,
                color = PrimaryText,
                fontWeight = FontWeight.Bold
            )
        }
    }
}

