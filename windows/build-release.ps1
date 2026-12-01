param(
    [switch]$SkipTests
)

$ErrorActionPreference = "Stop"
$root = Split-Path -Parent $MyInvocation.MyCommand.Path
$sln = Join-Path $root "PCConsole.sln"
$agentProj = Join-Path $root "PCConsole.Agent\PCConsole.Agent.csproj"
$portableOut = Join-Path $root "dist\portable"
$issPath = Join-Path $root "installer\PCConsole.iss"

if (-not $SkipTests) {
    Write-Host "Running Windows unit tests..." -ForegroundColor Cyan
    dotnet test $sln --verbosity normal
    if ($LASTEXITCODE -ne 0) { throw "Windows unit tests failed." }
}

if (Test-Path $portableOut) {
    Remove-Item $portableOut -Recurse -Force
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
