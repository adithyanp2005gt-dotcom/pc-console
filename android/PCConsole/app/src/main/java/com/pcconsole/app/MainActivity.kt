package com.pcconsole.app

import android.content.Intent
import android.os.Bundle
import androidx.activity.ComponentActivity
import androidx.activity.compose.setContent
import androidx.activity.enableEdgeToEdge
import androidx.activity.viewModels
import com.pcconsole.app.data.repository.ConsoleRepositoryImpl
import com.pcconsole.app.ui.screens.MainContainerScreen
import com.pcconsole.app.ui.theme.PCConsoleTheme
import com.pcconsole.app.ui.viewmodel.ConsoleViewModel

class MainActivity : ComponentActivity() {

    private val viewModel: ConsoleViewModel by viewModels {
        val app = application as PCConsoleApplication
        val repository = ConsoleRepositoryImpl(app.database)
        ConsoleViewModel.Factory(repository)
    }

    override fun onCreate(savedInstanceState: Bundle?) {
        enableEdgeToEdge()
        super.onCreate(savedInstanceState)
        handlePairingIntent(intent)
        setContent {
            PCConsoleTheme {
                MainContainerScreen(viewModel = viewModel)
            }
        }
    }

    override fun onNewIntent(intent: Intent) {
        super.onNewIntent(intent)
        setIntent(intent)
        handlePairingIntent(intent)
    }

    private fun handlePairingIntent(intent: Intent?) {
        val dataString = intent?.dataString ?: return
        if (dataString.startsWith("pcconsole://pair", ignoreCase = true)) {
            viewModel.handleScannedQrUri(dataString)
        }
    }
}
