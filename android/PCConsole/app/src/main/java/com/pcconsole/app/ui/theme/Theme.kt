package com.pcconsole.app.ui.theme

import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.darkColorScheme
import androidx.compose.runtime.Composable
import androidx.compose.ui.graphics.Color

private val DarkColorScheme = darkColorScheme(
    primary = PrimaryAccent,
    onPrimary = DarkBackground,
    primaryContainer = SecondarySurface,
    onPrimaryContainer = PrimaryText,
    secondary = SecondaryAccent,
    onSecondary = DarkBackground,
    secondaryContainer = SecondarySurface,
    onSecondaryContainer = PrimaryText,
    tertiary = SuccessGreen,
    background = DarkBackground,
    onBackground = PrimaryText,
    surface = DarkSurface,
    onSurface = PrimaryText,
    surfaceVariant = SecondarySurface,
    onSurfaceVariant = SecondaryText,
    outline = CardBorder,
    error = DangerRed,
    onError = Color.White
)

@Composable
fun PCConsoleTheme(
    content: @Composable () -> Unit
) {
    MaterialTheme(
        colorScheme = DarkColorScheme,
        typography = Typography,
        content = content
    )
}
