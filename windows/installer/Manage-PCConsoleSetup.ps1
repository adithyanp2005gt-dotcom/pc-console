param(
    [ValidateSet("Install", "Uninstall")]
    [string]$Action = "Install",
    [string]$InstallDir = $PSScriptRoot,
    [switch]$InstallStartupTask,
    [switch]$ConfigureFirewall,
    [switch]$StartNow
)

$ErrorActionPreference = "SilentlyContinue"
$taskName = "PC Console Agent"
$serviceName = "PCConsoleAgent"
$firewallRuleName = "PC Console Agent (WSS LAN)"
$exePath = Join-Path $InstallDir "PCConsole.Agent.exe"

function Stop-PCConsoleAgentAll {
    schtasks.exe /End /TN $taskName 2>$null | Out-Null
    Stop-Service -Name $serviceName -Force -ErrorAction SilentlyContinue
    Get-Process -Name "PCConsole.Agent" -ErrorAction SilentlyContinue | Stop-Process -Force -ErrorAction SilentlyContinue
    Start-Sleep -Milliseconds 600
}

function Remove-LegacyStartupEntries {
    $runKey = "HKCU:\Software\Microsoft\Windows\CurrentVersion\Run"
    if (Test-Path $runKey) {
        Remove-ItemProperty -Path $runKey -Name "PCConsoleAgent" -ErrorAction SilentlyContinue
    }
}

function Remove-FirewallRule {
    if (Get-Command Remove-NetFirewallRule -ErrorAction SilentlyContinue) {
        Remove-NetFirewallRule -DisplayName $firewallRuleName -ErrorAction SilentlyContinue
    } else {
        netsh advfirewall firewall delete rule name="$firewallRuleName" 2>$null | Out-Null
    }
}

function Configure-FirewallRule {
    if (-not (Test-Path $exePath)) { return }
    Remove-FirewallRule
    if (Get-Command New-NetFirewallRule -ErrorAction SilentlyContinue) {
        New-NetFirewallRule `
            -DisplayName $firewallRuleName `
            -Direction Inbound `
            -Action Allow `
            -Protocol TCP `
            -LocalPort 48920 `
            -Profile Private `
            -Program $exePath `
            -Enabled True | Out-Null
    } else {
        netsh advfirewall firewall add rule name="$firewallRuleName" dir=in action=allow protocol=TCP localport=48920 profile=private program="$exePath" | Out-Null
    }
}

function Resolve-InteractiveDesktopUser {
    try {
        $csUser = (Get-CimInstance -ClassName Win32_ComputerSystem -ErrorAction Stop).UserName
        if (-not [string]::IsNullOrWhiteSpace($csUser)) {
            return $csUser.Trim()
        }
    } catch { }

    return [Security.Principal.WindowsIdentity]::GetCurrent().Name
}

function Register-ElevatedStartupTask {
    if (-not (Test-Path $exePath)) { return }

    Unregister-ScheduledTask -TaskName $taskName -Confirm:$false -ErrorAction SilentlyContinue
    Remove-LegacyStartupEntries

    $targetUser = Resolve-InteractiveDesktopUser
    $action = New-ScheduledTaskAction -Execute $exePath -Argument "--no-browser" -WorkingDirectory $InstallDir
    $settings = New-ScheduledTaskSettingsSet `
        -AllowStartIfOnBatteries `
        -DontStopIfGoingOnBatteries `
        -ExecutionTimeLimit ([TimeSpan]::Zero) `
        -MultipleInstances IgnoreNew `
        -StartWhenAvailable `
        -Hidden

    try {
        $trigger = New-ScheduledTaskTrigger -AtLogOn -User $targetUser
        $principal = New-ScheduledTaskPrincipal -UserId $targetUser -LogonType InteractiveToken -RunLevel Highest
        Register-ScheduledTask `
            -TaskName $taskName `
            -Action $action `
            -Trigger $trigger `
            -Principal $principal `
            -Settings $settings `
            -Description "Runs PC Console Agent silently with Administrator sensor access at Windows sign-in." `
            -Force | Out-Null
    } catch {
        # Fallback for locked-down standard accounts: install auto-start LocalSystem service
        sc.exe delete $serviceName 2>$null | Out-Null
        Start-Sleep -Milliseconds 300
        sc.exe create $serviceName binPath= "`"$exePath`" --service" start= auto DisplayName= "PC Console Agent" | Out-Null
    }
}

function Start-InstalledAgent {
    if (-not (Test-Path $exePath)) { return }

    $task = Get-ScheduledTask -TaskName $taskName -ErrorAction SilentlyContinue
    if ($task) {
        Start-ScheduledTask -TaskName $taskName -ErrorAction SilentlyContinue
        Start-Sleep -Milliseconds 900
        if (Get-Process -Name "PCConsole.Agent" -ErrorAction SilentlyContinue) {
            return
        }
    }

    $svc = Get-Service -Name $serviceName -ErrorAction SilentlyContinue
    if ($svc) {
        Start-Service -Name $serviceName -ErrorAction SilentlyContinue
        return
    }

    Start-Process -FilePath $exePath -ArgumentList "--no-browser" -WorkingDirectory $InstallDir
}

Stop-PCConsoleAgentAll

if ($Action -eq "Uninstall") {
    Unregister-ScheduledTask -TaskName $taskName -Confirm:$false -ErrorAction SilentlyContinue
    sc.exe delete $serviceName 2>$null | Out-Null
    Remove-LegacyStartupEntries
    Remove-FirewallRule
    exit 0
}

if ($ConfigureFirewall) {
    Configure-FirewallRule
}

if ($InstallStartupTask) {
    Register-ElevatedStartupTask
}

if ($StartNow) {
    Start-InstalledAgent
}
exit 0
