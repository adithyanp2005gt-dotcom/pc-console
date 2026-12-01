package com.pcconsole.app.ui.components

import androidx.compose.animation.core.FastOutSlowInEasing
import androidx.compose.animation.core.animateFloatAsState
import androidx.compose.animation.core.tween
import androidx.compose.foundation.Canvas
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.size
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.runtime.getValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.graphics.Brush
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.graphics.StrokeCap
import androidx.compose.ui.graphics.drawscope.Stroke
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.unit.Dp
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import com.pcconsole.app.ui.theme.DangerRed
import com.pcconsole.app.ui.theme.GaugeTrackColor
import com.pcconsole.app.ui.theme.PrimaryAccent
import com.pcconsole.app.ui.theme.PrimaryText
import com.pcconsole.app.ui.theme.SecondaryAccent
import com.pcconsole.app.ui.theme.SecondaryText
import com.pcconsole.app.ui.theme.WarningAmber

@Composable
fun CircularGauge(
    valuePercent: Float,
    label: String,
    modifier: Modifier = Modifier,
    size: Dp = 130.dp,
    strokeWidth: Dp = 10.dp,
    subLabel: String? = null,
    accentColor: Color? = null
) {
    val clamped = valuePercent.coerceIn(0f, 100f)
    val animatedPercent by animateFloatAsState(
        targetValue = clamped,
        animationSpec = tween(durationMillis = 600, easing = FastOutSlowInEasing),
        label = "gaugeSweep"
    )

    // Dynamic color depending on load if accentColor not overridden
    val activeColor = accentColor ?: when {
        clamped >= 85f -> DangerRed
        clamped >= 70f -> WarningAmber
        else -> PrimaryAccent
    }

    Box(
        modifier = modifier.size(size),
        contentAlignment = Alignment.Center
    ) {
        Canvas(modifier = Modifier.size(size)) {
            val stroke = Stroke(width = strokeWidth.toPx(), cap = StrokeCap.Round)
            // Background track (260 degree arc)
            drawArc(
                color = GaugeTrackColor,
                startAngle = 140f,
                sweepAngle = 260f,
                useCenter = false,
                style = stroke
            )
            // Progress arc
            val sweep = (animatedPercent / 100f) * 260f
            if (sweep > 0f) {
                drawArc(
                    brush = Brush.sweepGradient(
                        0.0f to activeColor.copy(alpha = 0.85f),
                        0.5f to activeColor,
                        1.0f to (accentColor ?: SecondaryAccent)
                    ),
                    startAngle = 140f,
                    sweepAngle = sweep,
                    useCenter = false,
                    style = stroke
                )
            }
        }

        Column(horizontalAlignment = Alignment.CenterHorizontally) {
            Text(
                text = "${animatedPercent.toInt()}%",
                style = MaterialTheme.typography.titleLarge.copy(
                    fontSize = (size.value * 0.22f).sp,
                    fontWeight = FontWeight.Black
                ),
                color = PrimaryText
            )
            Text(
                text = label.uppercase(),
                style = MaterialTheme.typography.labelSmall.copy(
                    fontSize = (size.value * 0.085f).sp,
                    fontWeight = FontWeight.Bold
                ),
                color = activeColor
            )
            if (subLabel != null) {
                Text(
                    text = subLabel,
                    style = MaterialTheme.typography.labelSmall.copy(
                        fontSize = (size.value * 0.075f).sp
                    ),
                    color = SecondaryText
                )
            }
        }
    }
}

