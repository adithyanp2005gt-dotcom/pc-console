package com.pcconsole.app.ui.screens

import androidx.compose.foundation.BorderStroke
import androidx.compose.foundation.background
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.height
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.material3.Icon
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.NavigationBar
import androidx.compose.material3.NavigationBarDefaults
import androidx.compose.material3.NavigationBarItem
import androidx.compose.material3.NavigationBarItemDefaults
import androidx.compose.material3.Scaffold
import androidx.compose.material3.Snackbar
import androidx.compose.material3.SnackbarHost
import androidx.compose.material3.SnackbarHostState
import androidx.compose.material3.Surface
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.runtime.LaunchedEffect
import androidx.compose.runtime.collectAsState
import androidx.compose.runtime.getValue
import androidx.compose.runtime.remember
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.clip
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.unit.dp
import androidx.navigation.NavGraph.Companion.findStartDestination
import androidx.navigation.compose.NavHost
import androidx.navigation.compose.composable
import androidx.navigation.compose.currentBackStackEntryAsState
import androidx.navigation.compose.rememberNavController
import com.pcconsole.app.ui.components.ConsoleHeader
import com.pcconsole.app.ui.navigation.NavScreen
import com.pcconsole.app.ui.theme.CardBorder
import com.pcconsole.app.ui.theme.DarkBackground
import com.pcconsole.app.ui.theme.DarkSurface
import com.pcconsole.app.ui.theme.PrimaryAccent
import com.pcconsole.app.ui.theme.PrimaryText
import com.pcconsole.app.ui.theme.SecondaryAccent
import com.pcconsole.app.ui.theme.SecondarySurface
import com.pcconsole.app.ui.theme.SecondaryText
import com.pcconsole.app.ui.viewmodel.ConsoleViewModel

@Composable
fun MainContainerScreen(
    viewModel: ConsoleViewModel,
    modifier: Modifier = Modifier
) {
    val uiState by viewModel.uiState.collectAsState()
    val navController = rememberNavController()
    val navBackStackEntry by navController.currentBackStackEntryAsState()
    val currentRoute = navBackStackEntry?.destination?.route ?: NavScreen.Dashboard.route
    val snackbarHostState = remember { SnackbarHostState() }

    // Show snackbar notice whenever userNotice is posted
    LaunchedEffect(uiState.userNotice) {
        uiState.userNotice?.let { notice ->
            snackbarHostState.showSnackbar(notice)
            viewModel.clearNotice()
        }
    }

    Scaffold(
        modifier = modifier.fillMaxSize(),
        containerColor = DarkBackground,
        snackbarHost = {
            SnackbarHost(snackbarHostState) { data ->
                Snackbar(
                    snackbarData = data,
                    containerColor = DarkSurface,
                    contentColor = PrimaryText,
                    actionColor = PrimaryAccent,
                    shape = RoundedCornerShape(12.dp)
                )
            }
        },
        topBar = {
            ConsoleHeader(
                machineName = uiState.metrics.machineName.ifEmpty { "PC Host" },
                connectionState = uiState.connectionState,
                connectionType = uiState.connectionType,
                isDemoMode = uiState.isDemoMode,
                onExitDemoClick = { viewModel.setDemoMode(false) }
            )
        },
        bottomBar = {
            NavigationBar(
                containerColor = DarkSurface,
                tonalElevation = 8.dp,
                windowInsets = NavigationBarDefaults.windowInsets,
                modifier = Modifier.clip(RoundedCornerShape(topStart = 16.dp, topEnd = 16.dp))
            ) {
                NavScreen.bottomNavItems.forEach { screen ->
                    val isSelected = currentRoute == screen.route
                    NavigationBarItem(
                        selected = isSelected,
                        onClick = {
                            if (currentRoute != screen.route) {
                                navController.navigate(screen.route) {
                                    popUpTo(navController.graph.findStartDestination().id) {
                                        saveState = true
                                    }
                                    launchSingleTop = true
                                    restoreState = true
                                }
                            }
                        },
                        icon = {
                            Icon(
                                imageVector = screen.icon,
                                contentDescription = screen.title,
                                modifier = Modifier.size(20.dp),
                                tint = if (isSelected) PrimaryAccent else SecondaryText
                            )
                        },
                        label = {
                            Text(
                                text = screen.title,
                                style = MaterialTheme.typography.labelSmall,
                                fontWeight = if (isSelected) FontWeight.Bold else FontWeight.Normal,
                                color = if (isSelected) PrimaryAccent else SecondaryText
                            )
                        },
                        colors = NavigationBarItemDefaults.colors(
                            indicatorColor = PrimaryAccent.copy(alpha = 0.15f),
                            selectedIconColor = PrimaryAccent,
                            selectedTextColor = PrimaryAccent,
                            unselectedIconColor = SecondaryText,
                            unselectedTextColor = SecondaryText
                        )
                    )
                }
            }
        }
    ) { innerPadding ->
        NavHost(
            navController = navController,
            startDestination = NavScreen.Dashboard.route,
            modifier = Modifier.padding(innerPadding)
        ) {
            composable(NavScreen.Dashboard.route) {
                DashboardScreen(
                    uiState = uiState,
                    onConnectClick = {
                        navController.navigate(NavScreen.Settings.route)
                    },
                    onEnableDemoClick = {
                        viewModel.setDemoMode(true)
                    },
                    onNavigateToGaming = {
                        navController.navigate(NavScreen.GamingStats.route)
                    }
                )
            }

            composable(NavScreen.Hardware.route) {
                HardwareScreen(
                    uiState = uiState,
                    onConnectClick = {
                        navController.navigate(NavScreen.Settings.route)
                    },
                    onEnableDemoClick = {
                        viewModel.setDemoMode(true)
                    }
                )
            }

            composable(NavScreen.Performance.route) {
                PerformanceScreen(
                    uiState = uiState,
                    onConnectClick = {
                        navController.navigate(NavScreen.Settings.route)
                    },
                    onEnableDemoClick = {
                        viewModel.setDemoMode(true)
                    },
                    onNavigateToGaming = {
                        navController.navigate(NavScreen.GamingStats.route)
                    }
                )
            }

            composable(NavScreen.GamingStats.route) {
                GamingStatsScreen(
                    uiState = uiState,
                    onConnectClick = {
                        navController.navigate(NavScreen.Settings.route)
                    },
                    onEnableDemoClick = {
                        viewModel.setDemoMode(true)
                    }
                )
            }

            composable(NavScreen.Management.route) {
                LaunchedEffect(Unit) {
                    viewModel.refreshProcesses()
                }
                ManagementScreen(
                    uiState = uiState,
                    onConnectClick = {
                        navController.navigate(NavScreen.Settings.route)
                    },
                    onEnableDemoClick = {
                        viewModel.setDemoMode(true)
                    },
                    onSetVolume = viewModel::setVolume,
                    onToggleMute = viewModel::toggleMute,
                    onSetBrightness = viewModel::setBrightness,
                    onRequestPowerAction = viewModel::requestPowerAction,
                    onDismissPowerAction = viewModel::dismissPowerAction,
                    onConfirmPowerAction = viewModel::confirmPowerAction,
                    onRequestProcessKill = viewModel::requestProcessKill,
                    onDismissProcessKill = viewModel::dismissProcessKill,
                    onConfirmProcessKill = viewModel::confirmProcessKill,
                    onSearchProcesses = viewModel::setProcessSearchQuery,
                    onLaunchApplication = viewModel::launchApplication
                )
            }

            composable(NavScreen.Settings.route) {
                SettingsScreen(
                    uiState = uiState,
                    onConnectionTypeChanged = viewModel::setConnectionType,
                    onHostChanged = viewModel::setHost,
                    onPortChanged = viewModel::setPort,
                    onConnectClick = viewModel::connect,
                    onDisconnectClick = viewModel::disconnect,
                    onToggleDemoMode = viewModel::toggleDemoMode,
                    onSetRefreshInterval = viewModel::setRefreshInterval,
                    onStartPairingClick = { viewModel.showPairingDialog(true) },
                    onScanQrCodeClick = viewModel::openQrScanner,
                    onPairingPinChanged = viewModel::setPairingInputPin,
                    onSubmitPairingPin = viewModel::submitPairingPin,
                    onDismissPairingDialog = { viewModel.showPairingDialog(false) },
                    onRevokeTrustClick = viewModel::revokeDeviceTrust,
                    onStartPcDiscovery = viewModel::startPcDiscovery,
                    onRefreshPcDiscovery = viewModel::refreshPcDiscovery,
                    onConnectToDiscoveredPc = viewModel::connectToDiscoveredPc,
                    onConnectToTrustedPc = viewModel::connectToTrustedPc,
                    onRemoveTrustedPc = viewModel::removeTrustedPc
                )
            }
        }

        QrScannerDialog(
            isVisible = uiState.isQrScannerVisible,
            onQrScanned = viewModel::handleScannedQrUri,
            onDismiss = viewModel::closeQrScanner
        )

        QrPairingModalDialog(
            state = uiState.qrPairingState,
            onConfirm = viewModel::confirmQrPairing,
            onRescan = {
                viewModel.cancelQrPairing()
                viewModel.openQrScanner()
            },
            onDismiss = viewModel::cancelQrPairing
        )

        VerifyCertificateDialog(
            pending = uiState.pendingCertificateVerification,
            onConfirm = viewModel::confirmCertificateVerification,
            onReject = viewModel::rejectCertificateVerification
        )
    }
}

