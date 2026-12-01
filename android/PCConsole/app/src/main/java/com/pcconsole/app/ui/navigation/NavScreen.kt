package com.pcconsole.app.ui.navigation

import androidx.compose.material.icons.Icons
import androidx.compose.material.icons.automirrored.filled.ShowChart
import androidx.compose.material.icons.filled.Dashboard
import androidx.compose.material.icons.filled.Memory
import androidx.compose.material.icons.filled.Settings
import androidx.compose.material.icons.filled.SportsEsports
import androidx.compose.material.icons.filled.Tune
import androidx.compose.ui.graphics.vector.ImageVector

sealed class NavScreen(
    val route: String,
    val title: String,
    val icon: ImageVector
) {
    data object Dashboard : NavScreen("dashboard", "Dashboard", Icons.Default.Dashboard)
    data object Hardware : NavScreen("hardware", "Hardware", Icons.Default.Memory)
    data object Performance : NavScreen("performance", "Performance", Icons.AutoMirrored.Filled.ShowChart)
    data object Management : NavScreen("management", "Management", Icons.Default.Tune)
    data object Settings : NavScreen("settings", "Settings", Icons.Default.Settings)
    data object GamingStats : NavScreen("gaming_stats", "Gaming Stats", Icons.Default.SportsEsports)

    companion object {
        val bottomNavItems: List<NavScreen>
            get() = listOf(
                Dashboard,
                Hardware,
                Performance,
                Management,
                Settings
            )
    }
}
