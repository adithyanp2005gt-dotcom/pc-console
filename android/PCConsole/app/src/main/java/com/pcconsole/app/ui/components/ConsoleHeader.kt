package com.pcconsole.app.ui.components

import androidx.compose.animation.AnimatedVisibility
import androidx.compose.animation.expandVertically
import androidx.compose.animation.shrinkVertically
import androidx.compose.foundation.background
import androidx.compose.foundation.clickable
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.Spacer
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.layout.statusBarsPadding
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.material.icons.Icons
import androidx.compose.material.icons.filled.Cable
import androidx.compose.material.icons.filled.Close
import androidx.compose.material.icons.filled.Computer
import androidx.compose.material.icons.filled.Visibility
import androidx.compose.material.icons.filled.Wifi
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
import com.pcconsole.app.data.model.ConnectionType
import com.pcconsole.app.ui.theme.DarkBackground
import com.pcconsole.app.ui.theme.PrimaryAccent
import com.pcconsole.app.ui.theme.PrimaryText
import com.pcconsole.app.ui.theme.SecondaryAccent
import com.pcconsole.app.ui.theme.SecondarySurface
import com.pcconsole.app.ui.theme.SecondaryText

@Composable
fun ConsoleHeader(
    machineName: String,
    connectionState: ConnectionState,
    connectionType: ConnectionType,
    isDemoMode: Boolean,
    onExitDemoClick: () -> Unit,
    modifier: Modifier = Modifier
) {
    Column(
        modifier = modifier
            .fillMaxWidth()
            .background(DarkBackground)
            .statusBarsPadding()
    ) {
        // Top status row
        Row(
            modifier = Modifier
                .fillMaxWidth()
                .padding(horizontal = 16.dp, vertical = 12.dp),
            horizontalArrangement = Arrangement.SpaceBetween,
            verticalAlignment = Alignment.CenterVertically
        ) {
            Column {
                Row(
                    verticalAlignment = Alignment.CenterVertically,
                    horizontalArrangement = Arrangement.spacedBy(6.dp)
                ) {
                    Text(
                        text = "PC CONSOLE",
                        style = MaterialTheme.typography.titleMedium,
                        fontWeight = FontWeight.Black,
                        color = PrimaryAccent
                    )
                    Text(
                        text = "v1.0",
                        style = MaterialTheme.typography.labelSmall,
                        color = SecondaryText
                    )
                }

                Row(
                    verticalAlignment = Alignment.CenterVertically,
                    horizontalArrangement = Arrangement.spacedBy(4.dp)
                ) {
                    Icon(
                        imageVector = if (connectionType == ConnectionType.USB) Icons.Default.Cable else Icons.Default.Wifi,
                        contentDescription = connectionType.name,
                        tint = SecondaryText,
                        modifier = Modifier.size(12.dp)
                    )
                    Text(
                        text = if (isDemoMode) "PREVIEW RIG (Demo)" else if (connectionState == ConnectionState.CONNECTED) machineName else "DISCONNECTED",
                        style = MaterialTheme.typography.bodySmall,
                        color = if (connectionState == ConnectionState.CONNECTED || isDemoMode) PrimaryText else SecondaryText,
                        fontWeight = FontWeight.Medium
                    )
                }
            }

            StatusBadge(
                connectionState = connectionState,
                isDemoMode = isDemoMode
            )
        }

        // Demo banner when preview mode is on
        AnimatedVisibility(
            visible = isDemoMode,
            enter = expandVertically(),
            exit = shrinkVertically()
        ) {
            Row(
                modifier = Modifier
                    .fillMaxWidth()
                    .padding(horizontal = 16.dp, vertical = 4.dp)
                    .clip(RoundedCornerShape(8.dp))
                    .background(SecondaryAccent.copy(alpha = 0.15f))
                    .padding(horizontal = 12.dp, vertical = 6.dp),
                horizontalArrangement = Arrangement.SpaceBetween,
                verticalAlignment = Alignment.CenterVertically
            ) {
                Row(
                    verticalAlignment = Alignment.CenterVertically,
                    horizontalArrangement = Arrangement.spacedBy(6.dp)
                ) {
                    Icon(
                        imageVector = Icons.Default.Visibility,
                        contentDescription = "Demo Mode",
                        tint = SecondaryAccent,
                        modifier = Modifier.size(14.dp)
                    )
                    Text(
                        text = "DEMO PREVIEW ACTIVE — Simulated Telemetry",
                        style = MaterialTheme.typography.labelSmall,
                        color = SecondaryAccent,
                        fontWeight = FontWeight.Bold
                    )
                }

                Row(
                    modifier = Modifier
                        .clip(RoundedCornerShape(4.dp))
                        .clickable { onExitDemoClick() }
                        .padding(horizontal = 6.dp, vertical = 2.dp),
                    verticalAlignment = Alignment.CenterVertically,
                    horizontalArrangement = Arrangement.spacedBy(2.dp)
                ) {
                    Text(
                        text = "EXIT DEMO",
                        style = MaterialTheme.typography.labelSmall,
                        color = PrimaryText,
                        fontWeight = FontWeight.Bold
                    )
                    Icon(
                        imageVector = Icons.Default.Close,
                        contentDescription = "Exit",
                        tint = PrimaryText,
                        modifier = Modifier.size(12.dp)
                    )
                }
            }
        }
    }
}

