package com.pcconsole.app.ui.components

import androidx.compose.animation.core.RepeatMode
import androidx.compose.animation.core.animateFloat
import androidx.compose.animation.core.infiniteRepeatable
import androidx.compose.animation.core.rememberInfiniteTransition
import androidx.compose.animation.core.tween
import androidx.compose.foundation.background
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.shape.CircleShape
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.runtime.getValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.clip
import androidx.compose.ui.draw.scale
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.unit.dp
import com.pcconsole.app.data.model.ConnectionState
import com.pcconsole.app.ui.theme.DangerRed
import com.pcconsole.app.ui.theme.PrimaryAccent
import com.pcconsole.app.ui.theme.SecondaryAccent
import com.pcconsole.app.ui.theme.SecondarySurface
import com.pcconsole.app.ui.theme.SuccessGreen
import com.pcconsole.app.ui.theme.WarningAmber

@Composable
fun StatusBadge(
    connectionState: ConnectionState,
    isDemoMode: Boolean = false,
    modifier: Modifier = Modifier
) {
    val (statusColor, statusText) = when {
        isDemoMode -> SecondaryAccent to "DEMO PREVIEW"
        connectionState == ConnectionState.CONNECTED -> SuccessGreen to "ONLINE"
        connectionState == ConnectionState.AUTHENTICATING -> WarningAmber to "AUTHENTICATING"
        connectionState == ConnectionState.FORWARDING -> WarningAmber to "FORWARDING"
        connectionState == ConnectionState.CONNECTING -> WarningAmber to "CONNECTING"
        connectionState == ConnectionState.USB_DETECTED -> PrimaryAccent to "USB DETECTED"
        connectionState == ConnectionState.ADB_UNAVAILABLE -> WarningAmber to "ADB OFFLINE"
        connectionState == ConnectionState.DEVICE_UNAUTHORIZED -> WarningAmber to "UNAUTHORIZED"
        connectionState == ConnectionState.CONNECTION_FAILED -> DangerRed to "FAILED"
        connectionState == ConnectionState.RECONNECTING -> WarningAmber to "RECONNECTING"
        connectionState == ConnectionState.ERROR -> DangerRed to "ERROR"
        else -> DangerRed to "OFFLINE"
    }

    val infiniteTransition = rememberInfiniteTransition(label = "pulse")
    val pulseScale by infiniteTransition.animateFloat(
        initialValue = 0.85f,
        targetValue = 1.25f,
        animationSpec = infiniteRepeatable(
            animation = tween(durationMillis = 900),
            repeatMode = RepeatMode.Reverse
        ),
        label = "pulseScale"
    )

    Row(
        modifier = modifier
            .clip(RoundedCornerShape(20.dp))
            .background(SecondarySurface)
            .padding(horizontal = 10.dp, vertical = 5.dp),
        verticalAlignment = Alignment.CenterVertically,
        horizontalArrangement = Arrangement.spacedBy(6.dp)
    ) {
        Box(
            modifier = Modifier
                .size(8.dp)
                .scale(if (connectionState == ConnectionState.CONNECTED || isDemoMode || connectionState == ConnectionState.CONNECTING) pulseScale else 1f)
                .clip(CircleShape)
                .background(statusColor)
        )
        Text(
            text = statusText,
            style = MaterialTheme.typography.labelSmall,
            fontWeight = FontWeight.Black,
            color = statusColor
        )
    }
}

