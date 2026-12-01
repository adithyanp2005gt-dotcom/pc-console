package com.pcconsole.app.ui.screens

import androidx.compose.foundation.BorderStroke
import androidx.compose.foundation.background
import androidx.compose.foundation.border
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.Spacer
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.height
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.foundation.text.KeyboardOptions
import androidx.compose.material.icons.Icons
import androidx.compose.material.icons.filled.CheckCircle
import androidx.compose.material.icons.filled.ErrorOutline
import androidx.compose.material.icons.filled.Lock
import androidx.compose.material.icons.filled.QrCode2
import androidx.compose.material.icons.filled.Security
import androidx.compose.material.icons.filled.VerifiedUser
import androidx.compose.material.icons.filled.Warning
import androidx.compose.material3.AlertDialog
import androidx.compose.material3.Button
import androidx.compose.material3.ButtonDefaults
import androidx.compose.material3.CircularProgressIndicator
import androidx.compose.material3.Icon
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.OutlinedButton
import androidx.compose.material3.OutlinedTextField
import androidx.compose.material3.OutlinedTextFieldDefaults
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.clip
import androidx.compose.ui.text.font.FontFamily
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.text.input.KeyboardType
import androidx.compose.ui.text.style.TextAlign
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import com.pcconsole.app.data.connectivity.PendingCertificateVerification
import com.pcconsole.app.data.repository.PairingStatus
import com.pcconsole.app.data.repository.QrPairingUiState
import com.pcconsole.app.ui.theme.CardBorder
import com.pcconsole.app.ui.theme.DangerRed
import com.pcconsole.app.ui.theme.DarkBackground
import com.pcconsole.app.ui.theme.DarkSurface
import com.pcconsole.app.ui.theme.PrimaryAccent
import com.pcconsole.app.ui.theme.PrimaryText
import com.pcconsole.app.ui.theme.SecondarySurface
import com.pcconsole.app.ui.theme.SecondaryText
import com.pcconsole.app.ui.theme.SuccessGreen
import com.pcconsole.app.ui.theme.WarningAmber

@Composable
fun PairingDialog(
    isVisible: Boolean,
    pin: String,
    status: PairingStatus,
    onPinChange: (String) -> Unit,
    onSubmit: () -> Unit,
    onDismiss: () -> Unit
) {
    if (!isVisible) return

    AlertDialog(
        onDismissRequest = onDismiss,
        title = {
            Row(
                verticalAlignment = Alignment.CenterVertically,
                horizontalArrangement = Arrangement.spacedBy(8.dp)
            ) {
                Icon(
                    imageVector = Icons.Default.Security,
                    contentDescription = "Pairing",
                    tint = PrimaryAccent,
                    modifier = Modifier.size(24.dp)
                )
                Text(
                    text = "Pair with PC Agent",
                    style = MaterialTheme.typography.titleLarge,
                    fontWeight = FontWeight.Bold,
                    color = PrimaryText
                )
            }
        },
        text = {
            Column(
                modifier = Modifier.fillMaxWidth(),
                verticalArrangement = Arrangement.spacedBy(14.dp)
            ) {
                Text(
                    text = "Enter the 6-digit one-time PIN displayed in the Windows PC Console agent window.",
                    style = MaterialTheme.typography.bodyMedium,
                    color = SecondaryText
                )

                // 6-digit PIN input display
                OutlinedTextField(
                    value = pin,
                    onValueChange = { if (it.length <= 6 && it.all { c -> c.isDigit() }) onPinChange(it) },
                    modifier = Modifier.fillMaxWidth(),
                    textStyle = MaterialTheme.typography.headlineMedium.copy(
                        textAlign = TextAlign.Center,
                        letterSpacing = 8.sp,
                        fontFamily = FontFamily.Monospace,
                        fontWeight = FontWeight.Bold
                    ),
                    placeholder = {
                        Text(
                            text = "••••••",
                            style = MaterialTheme.typography.headlineMedium.copy(
                                textAlign = TextAlign.Center,
                                letterSpacing = 8.sp,
                                color = SecondaryText.copy(alpha = 0.5f)
                            ),
                            modifier = Modifier.fillMaxWidth()
                        )
                    },
                    keyboardOptions = KeyboardOptions(keyboardType = KeyboardType.Number),
                    singleLine = true,
                    shape = RoundedCornerShape(12.dp),
                    colors = OutlinedTextFieldDefaults.colors(
                        focusedTextColor = PrimaryAccent,
                        unfocusedTextColor = PrimaryAccent,
                        focusedBorderColor = PrimaryAccent,
                        unfocusedBorderColor = CardBorder,
                        focusedContainerColor = SecondarySurface,
                        unfocusedContainerColor = SecondarySurface
                    )
                )

                // Status & Errors
                when (status) {
                    is PairingStatus.Verifying -> {
                        Row(
                            verticalAlignment = Alignment.CenterVertically,
                            horizontalArrangement = Arrangement.spacedBy(8.dp),
                            modifier = Modifier.align(Alignment.CenterHorizontally)
                        ) {
                            CircularProgressIndicator(
                                modifier = Modifier.size(16.dp),
                                color = PrimaryAccent,
                                strokeWidth = 2.dp
                            )
                            Text(
                                text = "Verifying cryptographic proof...",
                                style = MaterialTheme.typography.bodySmall,
                                color = PrimaryAccent
                            )
                        }
                    }

                    is PairingStatus.Error -> {
                        Column(
                            modifier = Modifier
                                .fillMaxWidth()
                                .background(DangerRed.copy(alpha = 0.1f), RoundedCornerShape(8.dp))
                                .padding(8.dp),
                            verticalArrangement = Arrangement.spacedBy(2.dp)
                        ) {
                            Text(
                                text = formatErrorReason(status.reason),
                                style = MaterialTheme.typography.bodySmall,
                                fontWeight = FontWeight.Bold,
                                color = DangerRed
                            )
                            if (status.lockoutSeconds > 0) {
                                Text(
                                    text = "Locked out. Try again in ${status.lockoutSeconds}s.",
                                    style = MaterialTheme.typography.labelSmall,
                                    color = WarningAmber
                                )
                            } else if (status.attemptsRemaining > 0) {
                                Text(
                                    text = "Attempts remaining: ${status.attemptsRemaining}",
                                    style = MaterialTheme.typography.labelSmall,
                                    color = SecondaryText
                                )
                            }
                        }
                    }

                    is PairingStatus.Success -> {
                        Text(
                            text = "✓ Device successfully paired!",
                            style = MaterialTheme.typography.bodySmall,
                            color = SuccessGreen,
                            fontWeight = FontWeight.Bold
                        )
                    }

                    else -> {
                        Text(
                            text = "PIN is valid for 60 seconds and single-use.",
                            style = MaterialTheme.typography.labelSmall,
                            color = SecondaryText
                        )
                    }
                }
            }
        },
        confirmButton = {
            Button(
                onClick = onSubmit,
                enabled = pin.length == 6 && status !is PairingStatus.Verifying,
                colors = ButtonDefaults.buttonColors(
                    containerColor = PrimaryAccent,
                    contentColor = DarkBackground,
                    disabledContainerColor = SecondarySurface,
                    disabledContentColor = SecondaryText
                ),
                shape = RoundedCornerShape(10.dp)
            ) {
                Text("VERIFY & PAIR", fontWeight = FontWeight.Bold)
            }
        },
        dismissButton = {
            OutlinedButton(
                onClick = onDismiss,
                shape = RoundedCornerShape(10.dp)
            ) {
                Text("Cancel", color = SecondaryText)
            }
        },
        containerColor = DarkSurface,
        shape = RoundedCornerShape(16.dp),
        tonalElevation = 8.dp
    )
}

private fun formatErrorReason(reason: String): String {
    return when (reason) {
        "INVALID_PIN" -> "Incorrect pairing PIN."
        "PIN_EXPIRED" -> "PIN has expired (60s limit). Please generate a new one on PC."
        "MAX_ATTEMPTS_EXCEEDED" -> "Maximum attempts exceeded. Temporary lockout applied."
        "LOCKOUT_ACTIVE" -> "Pairing temporarily locked out due to repeated failures."
        "CHALLENGE_EXPIRED" -> "Challenge expired. Please retry."
        else -> "Pairing failed: $reason"
    }
}

@Composable
fun VerifyCertificateDialog(
    pending: PendingCertificateVerification?,
    onConfirm: () -> Unit,
    onReject: () -> Unit
) {
    if (pending == null) return

    val mismatchWithMdns = !pending.mDnsClaimedFingerprint.isNullOrBlank() &&
        !pending.mDnsClaimedFingerprint.equals(pending.observedFingerprint, ignoreCase = true)

    AlertDialog(
        onDismissRequest = onReject,
        title = {
            Row(
                verticalAlignment = Alignment.CenterVertically,
                horizontalArrangement = Arrangement.spacedBy(8.dp)
            ) {
                Icon(
                    imageVector = Icons.Default.VerifiedUser,
                    contentDescription = "Verify Certificate",
                    tint = if (mismatchWithMdns) DangerRed else WarningAmber,
                    modifier = Modifier.size(24.dp)
                )
                Text(
                    text = "Verify PC Certificate",
                    style = MaterialTheme.typography.titleLarge,
                    fontWeight = FontWeight.Bold,
                    color = PrimaryText
                )
            }
        },
        text = {
            Column(
                modifier = Modifier.fillMaxWidth(),
                verticalArrangement = Arrangement.spacedBy(12.dp)
            ) {
                Text(
                    text = "Confirm that the check code below matches your Windows PC Console Agent before trusting ${pending.hostName} (${pending.host}:${pending.port}).",
                    style = MaterialTheme.typography.bodySmall,
                    color = SecondaryText
                )

                if (mismatchWithMdns) {
                    Row(
                        modifier = Modifier
                            .fillMaxWidth()
                            .clip(RoundedCornerShape(8.dp))
                            .background(DangerRed.copy(alpha = 0.14f))
                            .padding(10.dp),
                        verticalAlignment = Alignment.CenterVertically,
                        horizontalArrangement = Arrangement.spacedBy(8.dp)
                    ) {
                        Icon(Icons.Default.Warning, contentDescription = null, tint = DangerRed, modifier = Modifier.size(18.dp))
                        Text(
                            text = "Warning: Unauthenticated mDNS advertised a different fingerprint than the live TLS server.",
                            style = MaterialTheme.typography.labelSmall,
                            color = DangerRed
                        )
                    }
                }

                Box(
                    modifier = Modifier
                        .fillMaxWidth()
                        .clip(RoundedCornerShape(12.dp))
                        .background(PrimaryAccent.copy(alpha = 0.10f))
                        .border(BorderStroke(1.dp, PrimaryAccent.copy(alpha = 0.4f)), RoundedCornerShape(12.dp))
                        .padding(vertical = 12.dp, horizontal = 16.dp),
                    contentAlignment = Alignment.Center
                ) {
                    Column(horizontalAlignment = Alignment.CenterHorizontally) {
                        Text(
                            text = "FINGERPRINT CHECK CODE",
                            style = MaterialTheme.typography.labelSmall,
                            color = SecondaryText
                        )
                        Spacer(modifier = Modifier.height(4.dp))
                        Text(
                            text = pending.checkCode,
                            style = MaterialTheme.typography.headlineMedium,
                            fontFamily = FontFamily.Monospace,
                            fontWeight = FontWeight.Black,
                            letterSpacing = 3.sp,
                            color = PrimaryAccent
                        )
                    }
                }

                Text(
                    text = "SHA-256: ${pending.observedFingerprint}",
                    style = MaterialTheme.typography.labelSmall,
                    fontFamily = FontFamily.Monospace,
                    color = SecondaryText
                )
            }
        },
        confirmButton = {
            Button(
                onClick = onConfirm,
                colors = ButtonDefaults.buttonColors(
                    containerColor = PrimaryAccent,
                    contentColor = DarkBackground
                ),
                shape = RoundedCornerShape(10.dp)
            ) {
                Text("TRUST & CONNECT", fontWeight = FontWeight.Bold)
            }
        },
        dismissButton = {
            OutlinedButton(onClick = onReject, shape = RoundedCornerShape(10.dp)) {
                Text("Reject", color = DangerRed)
            }
        },
        containerColor = DarkSurface,
        shape = RoundedCornerShape(16.dp)
    )
}

@Composable
fun QrPairingModalDialog(
    state: QrPairingUiState,
    onConfirm: () -> Unit,
    onRescan: () -> Unit,
    onDismiss: () -> Unit
) {
    if (state is QrPairingUiState.Idle) return

    AlertDialog(
        onDismissRequest = { if (state !is QrPairingUiState.Claiming) onDismiss() },
        title = {
            Row(
                verticalAlignment = Alignment.CenterVertically,
                horizontalArrangement = Arrangement.spacedBy(8.dp)
            ) {
                Icon(
                    imageVector = when (state) {
                        is QrPairingUiState.Success -> Icons.Default.CheckCircle
                        is QrPairingUiState.Error -> Icons.Default.ErrorOutline
                        else -> Icons.Default.QrCode2
                    },
                    contentDescription = "QR Pairing",
                    tint = when (state) {
                        is QrPairingUiState.Success -> SuccessGreen
                        is QrPairingUiState.Error -> DangerRed
                        else -> PrimaryAccent
                    },
                    modifier = Modifier.size(24.dp)
                )
                Text(
                    text = when (state) {
                        is QrPairingUiState.Confirming -> "Confirm PC Identity"
                        is QrPairingUiState.Claiming -> "Pairing via Pinned WSS..."
                        is QrPairingUiState.Success -> "PC Paired Securely"
                        is QrPairingUiState.Error -> "QR Pairing Error"
                        else -> "QR Pairing"
                    },
                    style = MaterialTheme.typography.titleLarge,
                    fontWeight = FontWeight.Bold,
                    color = PrimaryText
                )
            }
        },
        text = {
            when (state) {
                is QrPairingUiState.Confirming -> {
                    val p = state.payload
                    Column(
                        modifier = Modifier.fillMaxWidth(),
                        verticalArrangement = Arrangement.spacedBy(10.dp)
                    ) {
                        Column(
                            modifier = Modifier
                                .fillMaxWidth()
                                .clip(RoundedCornerShape(10.dp))
                                .background(SecondarySurface)
                                .padding(12.dp),
                            verticalArrangement = Arrangement.spacedBy(4.dp)
                        ) {
                            Text(
                                text = p.pcName,
                                style = MaterialTheme.typography.titleMedium,
                                fontWeight = FontWeight.Bold,
                                color = PrimaryText
                            )
                            Text(
                                text = "PC ID: ${p.pcId}",
                                style = MaterialTheme.typography.labelSmall,
                                fontFamily = FontFamily.Monospace,
                                color = SecondaryText
                            )
                            Text(
                                text = "LAN Hosts: ${p.hosts.joinToString(", ")}:${p.port}",
                                style = MaterialTheme.typography.bodySmall,
                                color = PrimaryAccent
                            )
                        }

                        Box(
                            modifier = Modifier
                                .fillMaxWidth()
                                .clip(RoundedCornerShape(12.dp))
                                .background(PrimaryAccent.copy(alpha = 0.10f))
                                .border(BorderStroke(1.dp, PrimaryAccent.copy(alpha = 0.45f)), RoundedCornerShape(12.dp))
                                .padding(12.dp),
                            contentAlignment = Alignment.Center
                        ) {
                            Column(horizontalAlignment = Alignment.CenterHorizontally) {
                                Text(
                                    text = "CONFIRM CHECK CODE ON PC",
                                    style = MaterialTheme.typography.labelSmall,
                                    color = SecondaryText
                                )
                                Spacer(modifier = Modifier.height(4.dp))
                                Text(
                                    text = p.checkCode,
                                    style = MaterialTheme.typography.headlineMedium,
                                    fontFamily = FontFamily.Monospace,
                                    fontWeight = FontWeight.Black,
                                    letterSpacing = 3.sp,
                                    color = PrimaryAccent
                                )
                            }
                        }

                        Text(
                            text = "Fingerprint Pin: ${p.fingerprint}",
                            style = MaterialTheme.typography.labelSmall,
                            fontFamily = FontFamily.Monospace,
                            color = SecondaryText
                        )
                    }
                }

                is QrPairingUiState.Claiming -> {
                    Column(
                        modifier = Modifier
                            .fillMaxWidth()
                            .padding(vertical = 8.dp),
                        horizontalAlignment = Alignment.CenterHorizontally,
                        verticalArrangement = Arrangement.spacedBy(12.dp)
                    ) {
                        CircularProgressIndicator(color = PrimaryAccent, strokeWidth = 3.dp)
                        Text(
                            text = state.stage,
                            style = MaterialTheme.typography.bodyMedium,
                            color = PrimaryText,
                            textAlign = TextAlign.Center
                        )
                        Text(
                            text = "PC: ${state.payload.pcName} • Check: ${state.payload.checkCode}",
                            style = MaterialTheme.typography.labelSmall,
                            color = SecondaryText
                        )
                    }
                }

                is QrPairingUiState.Success -> {
                    Column(
                        modifier = Modifier.fillMaxWidth(),
                        verticalArrangement = Arrangement.spacedBy(8.dp)
                    ) {
                        Text(
                            text = "Connected and paired with ${state.pcName}.",
                            style = MaterialTheme.typography.bodyMedium,
                            color = SuccessGreen,
                            fontWeight = FontWeight.Bold
                        )
                        Text(
                            text = "Pinned fingerprint check code: ${state.checkCode}. Your unique device secret is protected in Android Keystore.",
                            style = MaterialTheme.typography.bodySmall,
                            color = SecondaryText
                        )
                    }
                }

                is QrPairingUiState.Error -> {
                    Column(
                        modifier = Modifier
                            .fillMaxWidth()
                            .clip(RoundedCornerShape(10.dp))
                            .background(DangerRed.copy(alpha = 0.12f))
                            .padding(12.dp),
                        verticalArrangement = Arrangement.spacedBy(6.dp)
                    ) {
                        Text(
                            text = state.message,
                            style = MaterialTheme.typography.bodyMedium,
                            color = DangerRed,
                            fontWeight = FontWeight.SemiBold
                        )
                    }
                }

                else -> Unit
            }
        },
        confirmButton = {
            when (state) {
                is QrPairingUiState.Confirming -> {
                    Button(
                        onClick = onConfirm,
                        colors = ButtonDefaults.buttonColors(containerColor = PrimaryAccent, contentColor = DarkBackground),
                        shape = RoundedCornerShape(10.dp)
                    ) {
                        Text("CONFIRM & PAIR", fontWeight = FontWeight.Bold)
                    }
                }
                is QrPairingUiState.Success -> {
                    Button(
                        onClick = onDismiss,
                        colors = ButtonDefaults.buttonColors(containerColor = SuccessGreen, contentColor = DarkBackground),
                        shape = RoundedCornerShape(10.dp)
                    ) {
                        Text("DONE", fontWeight = FontWeight.Bold)
                    }
                }
                is QrPairingUiState.Error -> {
                    Button(
                        onClick = onRescan,
                        colors = ButtonDefaults.buttonColors(containerColor = PrimaryAccent, contentColor = DarkBackground),
                        shape = RoundedCornerShape(10.dp)
                    ) {
                        Text("RESCAN QR", fontWeight = FontWeight.Bold)
                    }
                }
                else -> Unit
            }
        },
        dismissButton = {
            if (state !is QrPairingUiState.Success) {
                OutlinedButton(onClick = onDismiss, shape = RoundedCornerShape(10.dp)) {
                    Text("Cancel", color = SecondaryText)
                }
            }
        },
        containerColor = DarkSurface,
        shape = RoundedCornerShape(16.dp)
    )
}
