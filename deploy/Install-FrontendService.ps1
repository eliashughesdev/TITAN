#Requires -Version 5.1

<#
.SYNOPSIS
    TitanMDM - Registra el frontend (React/Vite) como Servicio de Windows (TitanMDMWeb).

.DESCRIPTION
    Sirve el build de produccion (dist\) con "vite preview" en 0.0.0.0:3020.
    vite preview reutiliza el proxy de vite.config.ts: /api y /hubs
    (WebSockets de SignalR) se reenvian al API en http://localhost:8020
    (TitanMDMService). El servicio lo gestiona nssm: inicio automatico,
    reinicio si el proceso cae y logs rotados en InstallRoot\logs.

    Idempotente: volver a ejecutarlo actualiza la configuracion.

.EXAMPLE
    .\deploy\Install-FrontendService.ps1            # instala/actualiza y arranca
    .\deploy\Install-FrontendService.ps1 -Build     # recompila dist\ antes
    .\deploy\Install-FrontendService.ps1 -Uninstall
#>

[CmdletBinding()]
param(
    [string]$ServiceName = "TitanMDMWeb",
    [string]$DisplayName = "TitanMDM Web (Frontend)",
    [int]$Port = 3020,
    [string]$BindAddress = "0.0.0.0",
    [string]$FrontendDir = "",
    [string]$NodeExe = "",
    [string]$Nssm = "C:\nssm-2.24\nssm-2.24\win64\nssm.exe",
    [string]$ServiceAccount = "NT AUTHORITY\LocalService",
    [string]$LogDir = (Join-Path $env:ProgramFiles "TitanMDM\logs"),
    [switch]$Build,
    [switch]$Uninstall
)

$ErrorActionPreference = "Stop"

$principal = New-Object Security.Principal.WindowsPrincipal([Security.Principal.WindowsIdentity]::GetCurrent())
if (-not $principal.IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)) {
    throw "Ejecute este script en PowerShell como Administrador."
}

if (-not (Test-Path $Nssm)) { throw "No se encontro nssm en $Nssm (use -Nssm)." }

function Invoke-Nssm([string[]]$Arguments) {
    $output = & $Nssm @Arguments 2>&1 | ForEach-Object { "$_" -replace "`0", "" }
    if ($LASTEXITCODE -ne 0) { throw "nssm $($Arguments -join ' ') fallo: $($output -join ' ')" }
    return $output
}

if ($Uninstall) {
    if (Get-Service $ServiceName -ErrorAction SilentlyContinue) {
        & $Nssm stop $ServiceName | Out-Null
        Invoke-Nssm @("remove", $ServiceName, "confirm") | Out-Null
        Write-Host "[OK] $ServiceName eliminado." -ForegroundColor Green
    }
    return
}

if (-not $FrontendDir) {
    $FrontendDir = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot "..\src\frontend\titanmdm-web"))
}
if (-not $NodeExe) { $NodeExe = (Get-Command node.exe -ErrorAction Stop).Source }

$viteJs = Join-Path $FrontendDir "node_modules\vite\bin\vite.js"
if (-not (Test-Path $viteJs)) { throw "Falta $viteJs. Ejecute 'npm ci' en $FrontendDir." }

if ($Build -or -not (Test-Path (Join-Path $FrontendDir "dist\index.html"))) {
    Write-Host "Compilando el frontend (npm run build)..." -ForegroundColor Cyan
    Push-Location $FrontendDir
    try {
        & npm.cmd run build
        if ($LASTEXITCODE -ne 0) { throw "npm run build fallo ($LASTEXITCODE)." }
    }
    finally { Pop-Location }
}

$existing = Get-Service $ServiceName -ErrorAction SilentlyContinue
if ($existing -and $existing.Status -ne "Stopped") { & $Nssm stop $ServiceName | Out-Null }

$owner = Get-NetTCPConnection -State Listen -LocalPort $Port -ErrorAction SilentlyContinue | Select-Object -First 1
if ($owner) {
    $process = Get-Process -Id $owner.OwningProcess -ErrorAction SilentlyContinue
    throw "El puerto $Port esta en uso por $($process.ProcessName) (PID $($owner.OwningProcess)). Detengalo primero."
}

New-Item -ItemType Directory -Path $LogDir -Force | Out-Null
& icacls.exe $LogDir /grant "${ServiceAccount}:(OI)(CI)M" /Q | Out-Null

$appArgs = "`"$viteJs`" preview --host $BindAddress --port $Port --strictPort"

if (-not $existing) {
    Invoke-Nssm @("install", $ServiceName, $NodeExe) | Out-Null
}

$settings = @(
    @("Application", $NodeExe),
    @("AppParameters", $appArgs),
    @("AppDirectory", $FrontendDir),
    @("DisplayName", $DisplayName),
    @("Description", "TitanMDM - Frontend web (vite preview de dist\) en ${BindAddress}:$Port. Proxy /api y /hubs a TitanMDMService (8020)."),
    @("Start", "SERVICE_AUTO_START"),
    @("AppExit", "Default", "Restart"),
    @("AppRestartDelay", "5000"),
    @("AppThrottle", "10000"),
    @("AppStopMethodSkip", "0"),
    @("AppStdout", (Join-Path $LogDir "web.out.log")),
    @("AppStderr", (Join-Path $LogDir "web.err.log")),
    @("AppRotateFiles", "1"),
    @("AppRotateOnline", "1"),
    @("AppRotateBytes", "10485760"),
    @("AppEnvironmentExtra", "NODE_ENV=production")
)
foreach ($setting in $settings) {
    Invoke-Nssm (@("set", $ServiceName) + $setting) | Out-Null
}

# Cuenta del servicio (PowerShell 5.1 descarta argumentos vacios: se usa cmd).
& $env:ComSpec /d /c "sc.exe config $ServiceName obj= `"$ServiceAccount`" password= `"`"" | Out-Null
if ($LASTEXITCODE -ne 0) { throw "No se pudo asignar la cuenta $ServiceAccount a $ServiceName." }

# Recuperacion del SCM ademas del reinicio interno de nssm.
& sc.exe failure $ServiceName reset= 86400 actions= restart/5000/restart/15000/restart/60000 | Out-Null

$ruleName = "TitanMDM Web $Port"
if (-not (Get-NetFirewallRule -DisplayName $ruleName -ErrorAction SilentlyContinue)) {
    New-NetFirewallRule -DisplayName $ruleName -Direction Inbound -Protocol TCP -LocalPort $Port -Action Allow -Profile Any | Out-Null
}

Start-Service $ServiceName
(Get-Service $ServiceName).WaitForStatus("Running", [TimeSpan]::FromSeconds(30))

$ok = $false
for ($i = 0; $i -lt 30 -and -not $ok; $i++) {
    try {
        $ok = (Invoke-WebRequest "http://127.0.0.1:$Port/" -UseBasicParsing -TimeoutSec 5).StatusCode -eq 200
    }
    catch { Start-Sleep -Seconds 2 }
}

if ($ok) { Write-Host "[OK] $ServiceName responde en http://${BindAddress}:$Port" -ForegroundColor Green }
else { Write-Warning "$ServiceName no respondio en 60 s. Revise $LogDir\web.err.log" }
