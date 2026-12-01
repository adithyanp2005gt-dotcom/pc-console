param(
    [switch]$SkipTests
)

$ErrorActionPreference = "Stop"
$root = Split-Path -Parent $MyInvocation.MyCommand.Path
$sln = Join-Path $root "PCConsole.sln"
$agentProj = Join-Path $root "PCConsole.Agent\PCConsole.Agent.csproj"
$portableOut = Join-Path $root "dist\portable"
$prereqsOut = Join-Path $root "dist\prereqs"
$installerOut = Join-Path $root "dist\installer"
$issPath = Join-Path $root "installer\PCConsole.iss"
$pawnIoExe = Join-Path $prereqsOut "PawnIO_setup.exe"
$pawnIoUrl = "https://github.com/namazso/PawnIO.Setup/releases/download/2.2.0/PawnIO_setup.exe"
$pawnIoSha256 = "1f519a22e47187f70a1379a48ca604981c4fcf694f4e65b734aaa74a9fba3032"

if (-not $SkipTests) {
    Write-Host "Running Windows unit tests..." -ForegroundColor Cyan
    dotnet test $sln --verbosity normal
    if ($LASTEXITCODE -ne 0) { throw "Windows unit tests failed." }
}

if (Test-Path $portableOut) {
    Remove-Item $portableOut -Recurse -Force
}
if (Test-Path $installerOut) {
    Remove-Item $installerOut -Recurse -Force
}
if (-not (Test-Path $prereqsOut)) {
    New-Item -ItemType Directory -Path $prereqsOut -Force | Out-Null
}

$needPawnIo = $true
if (Test-Path $pawnIoExe) {
    $hash = (Get-FileHash -Path $pawnIoExe -Algorithm SHA256).Hash.ToLowerInvariant()
    if ($hash -eq $pawnIoSha256) {
        $needPawnIo = $false
    }
}
if ($needPawnIo) {
    Write-Host "Downloading verified PawnIO 2.2.0 setup for installer bundle..." -ForegroundColor Cyan
    Invoke-WebRequest -Uri $pawnIoUrl -OutFile $pawnIoExe -UseBasicParsing
    $hash = (Get-FileHash -Path $pawnIoExe -Algorithm SHA256).Hash.ToLowerInvariant()
    if ($hash -ne $pawnIoSha256) {
        Remove-Item $pawnIoExe -Force -ErrorAction SilentlyContinue
        throw "PawnIO_setup.exe SHA-256 verification failed! Expected $pawnIoSha256, got $hash."
    }
}

Write-Host "Publishing self-contained single-file PCConsole.Agent.exe (win-x64)..." -ForegroundColor Cyan
dotnet publish $agentProj `
    -c Release `
    -p:PublishProfile=win-x64 `
    -p:AllowedReferenceRelatedFileExtensions=.none `
    -o $portableOut
if ($LASTEXITCODE -ne 0) { throw "dotnet publish failed." }

# Remove loose appsettings copies if standalone single-file already operates without them
Get-ChildItem $portableOut -Filter "*.pdb" | Remove-Item -Force -ErrorAction SilentlyContinue

$exe = Get-Item (Join-Path $portableOut "PCConsole.Agent.exe")
Write-Host ("Published portable EXE: {0} ({1:N2} MB)" -f $exe.FullName, ($exe.Length / 1MB)) -ForegroundColor Green

$isccCandidates = @(
    "${env:ProgramFiles(x86)}\Inno Setup 6\ISCC.exe",
    "${env:ProgramFiles}\Inno Setup 6\ISCC.exe",
    "${env:LocalAppData}\Programs\Inno Setup 6\ISCC.exe"
)
$iscc = $isccCandidates | Where-Object { Test-Path $_ } | Select-Object -First 1
if (-not $iscc) {
    $cmd = Get-Command iscc.exe -ErrorAction SilentlyContinue
    if ($cmd) { $iscc = $cmd.Source }
}

if ($iscc) {
    Write-Host "Building Inno Setup installer via $iscc..." -ForegroundColor Cyan
    & $iscc $issPath
    if ($LASTEXITCODE -ne 0) { throw "ISCC installer build failed." }
} else {
    Write-Host "Inno Setup (ISCC.exe) not installed; skipped PCConsoleSetup.exe generation (portable EXE built cleanly)." -ForegroundColor Yellow
}
