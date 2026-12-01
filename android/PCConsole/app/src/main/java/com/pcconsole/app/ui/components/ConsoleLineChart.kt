package com.pcconsole.app.ui.components

import androidx.compose.foundation.BorderStroke
import androidx.compose.foundation.Canvas
import androidx.compose.foundation.background
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.Spacer
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.height
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.material3.Card
import androidx.compose.material3.CardDefaults
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.geometry.Offset
import androidx.compose.ui.graphics.Brush
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.graphics.Path
import androidx.compose.ui.graphics.StrokeCap
import androidx.compose.ui.graphics.StrokeJoin
import androidx.compose.ui.graphics.drawscope.Stroke
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.unit.Dp
import androidx.compose.ui.unit.dp
import com.pcconsole.app.ui.theme.CardBorder
import com.pcconsole.app.ui.theme.DarkSurface
import com.pcconsole.app.ui.theme.GaugeTrackColor
import com.pcconsole.app.ui.theme.PrimaryAccent
import com.pcconsole.app.ui.theme.PrimaryText
import com.pcconsole.app.ui.theme.SecondarySurface
import com.pcconsole.app.ui.theme.SecondaryText

@Composable
fun ConsoleLineChart(
    title: String,
    dataPoints: List<Float>,
    modifier: Modifier = Modifier,
    height: Dp = 150.dp,
    unit: String = "%",
    accentColor: Color = PrimaryAccent,
    forcedMin: Float? = null,
    forcedMax: Float? = null
) {
    val points = if (dataPoints.isEmpty()) listOf(0f, 0f) else dataPoints
    val minVal = forcedMin ?: (points.minOrNull() ?: 0f)
    val maxVal = forcedMax ?: (points.maxOrNull()?.let { if (it <= minVal) minVal + 1f else it } ?: 100f)
    val currentVal = points.lastOrNull() ?: 0f
    val avgVal = points.average().toFloat()

    Card(
        modifier = modifier.fillMaxWidth(),
        shape = RoundedCornerShape(16.dp),
        colors = CardDefaults.cardColors(containerColor = DarkSurface),
        border = BorderStroke(1.dp, CardBorder)
    ) {
        Column(
            modifier = Modifier
                .fillMaxWidth()
                .padding(16.dp)
        ) {
            // Header: Title & Current Value
            Row(
                modifier = Modifier.fillMaxWidth(),
                horizontalArrangement = Arrangement.SpaceBetween,
                verticalAlignment = Alignment.CenterVertically
            ) {
                Column {
                    Text(
                        text = title.uppercase(),
                        style = MaterialTheme.typography.labelMedium,
                        color = SecondaryText,
                        fontWeight = FontWeight.Bold
                    )
                    Text(
                        text = "${String.format("%.1f", currentVal)} $unit",
                        style = MaterialTheme.typography.titleLarge,
                        color = PrimaryText,
                        fontWeight = FontWeight.Black
                    )
                }

                // Min / Avg / Max Pill Chips
                Row(horizontalArrangement = Arrangement.spacedBy(6.dp)) {
                    StatPill(label = "MIN", value = "${minVal.toInt()}$unit")
                    StatPill(label = "AVG", value = "${avgVal.toInt()}$unit", highlight = true, accent = accentColor)
                    StatPill(label = "MAX", value = "${maxVal.toInt()}$unit")
                }
            }

            Spacer(modifier = Modifier.height(14.dp))

            // Canvas Chart
            Box(
                modifier = Modifier
                    .fillMaxWidth()
                    .height(height)
            ) {
                Canvas(modifier = Modifier.matchParentSize()) {
                    val w = size.width
                    val h = size.height

                    // Draw 3 horizontal grid lines
                    val gridLines = 3
                    for (i in 0..gridLines) {
                        val y = (h / gridLines) * i
                        drawLine(
                            color = GaugeTrackColor.copy(alpha = 0.5f),
                            start = Offset(0f, y),
                            end = Offset(w, y),
                            strokeWidth = 1.dp.toPx()
                        )
                    }

                    if (points.size < 2) return@Canvas

                    val range = (maxVal - minVal).let { if (it == 0f) 1f else it }
                    val stepX = w / (points.size - 1)

                    val linePath = Path()
                    val fillPath = Path()

                    points.forEachIndexed { index, value ->
                        val normalized = ((value - minVal) / range).coerceIn(0f, 1f)
                        val x = index * stepX
                        val y = h - (normalized * h)

                        if (index == 0) {
                            linePath.moveTo(x, y)
                            fillPath.moveTo(x, h)
                            fillPath.lineTo(x, y)
                        } else {
                            linePath.lineTo(x, y)
                            fillPath.lineTo(x, y)
                        }

                        if (index == points.size - 1) {
                            fillPath.lineTo(x, h)
                            fillPath.close()
                        }
                    }

                    // Draw subtle gradient fill under line
                    drawPath(
                        path = fillPath,
                        brush = Brush.verticalGradient(
                            colors = listOf(
                                accentColor.copy(alpha = 0.22f),
                                Color.Transparent
                            ),
                            startY = 0f,
                            endY = h
                        )
                    )

                    // Draw line curve
                    drawPath(
                        path = linePath,
                        color = accentColor,
                        style = Stroke(
                            width = 2.5.dp.toPx(),
                            cap = StrokeCap.Round,
                            join = StrokeJoin.Round
                        )
                    )

                    // Draw pulse dot at current endpoint
                    val lastX = (points.size - 1) * stepX
                    val lastY = h - (((currentVal - minVal) / range).coerceIn(0f, 1f) * h)

                    drawCircle(
                        color = accentColor.copy(alpha = 0.3f),
                        radius = 6.dp.toPx(),
                        center = Offset(lastX, lastY)
                    )
                    drawCircle(
                        color = accentColor,
                        radius = 3.5.dp.toPx(),
                        center = Offset(lastX, lastY)
                    )
                }
            }
        }
    }
}

@Composable
private fun StatPill(
    label: String,
    value: String,
    highlight: Boolean = false,
    accent: Color = PrimaryAccent
) {
    Box(
        modifier = Modifier
            .background(SecondarySurface, RoundedCornerShape(6.dp))
            .padding(horizontal = 6.dp, vertical = 2.dp)
    ) {
        Row(
            verticalAlignment = Alignment.CenterVertically,
            horizontalArrangement = Arrangement.spacedBy(4.dp)
        ) {
            Text(
                text = label,
                style = MaterialTheme.typography.labelSmall,
                color = SecondaryText,
                fontWeight = FontWeight.Bold
            )
            Text(
                text = value,
                style = MaterialTheme.typography.labelSmall,
                color = if (highlight) accent else PrimaryText,
                fontWeight = FontWeight.Bold
            )
        }
    }
}

