#Requires -Version 5.1

<#
.SYNOPSIS
    TitanMDM - Actualización sincronizada de backend (TitanMDMService :8020)
    y frontend (:3020) en el servidor actual.

.DESCRIPTION
    Ejecutar en PowerShell como Administrador, desde la raíz del repositorio.

      1. Respaldo COPY_ONLY verificado de la base (no altera la cadena de
         respaldos). Nada se borra: la sincronización RBAC desactiva permisos
         heredados y archiva sus asignaciones (ver db\rollback_permission_catalog.sql).
      2. Build de producción del frontend (React + PWA).
      3. Publica y actualiza TitanMDMService (deploy\Install-WindowsService.ps1)
         con el origen público del frontend para CORS. Al arrancar, el API
         aplica la migración AddArchivedRolePermissions (solo crea una tabla)
         y el seeder sincroniza el catálogo de permisos.
      4. Reinicia el frontend (servicio TitanMDMWeb si existe).
      5. Verifica salud directa (:8020) y a través del proxy del frontend (:3020).

    Para la migración final a otro servidor basta con cambiar -PublicHost.

.EXAMPLE
    .\deploy\Update-TitanMDM.ps1

.EXAMPLE
    # Actualización + URL limpia https://titanmdm.local con CA interna
    .\deploy\Update-TitanMDM.ps1 -SetupHttps

.EXAMPLE
    # Migración final
    .\deploy\Update-TitanMDM.ps1 -PublicHost 192.168.2.200 -SetupHttps
#>

[CmdletBinding()]
param(
    [string]$PublicHost = "172.21.20.14",
    [int]$ApiPort = 8020,
    [int]$WebPort = 3020,
    # Orígenes adicionales permitidos por CORS (p. ej. la URL limpia de IIS).
    # Orígenes adicionales permitidos por CORS (los de nombre, IP y Tailscale se detectan solos).
    [string[]]$ExtraOrigins = @(),
    # Puerto HTTPS para entrar por IP LAN (el 443 por IP lo usa Ponches).
    [int]$HttpsIpPort = 8443,
    # Configura además la URL limpia HTTPS con CA interna (Setup-TitanMDM-Https.ps1).
    [switch]$SetupHttps,
    [string]$HttpsHostName = "titanmdm.local",
    # Sitio IIS existente con el que se comparte el puerto 443 (en este
    # servidor: "Ponches"). Ver Setup-TitanMDM-Https.ps1 -ShareHttpsWithSite.
    [string]$HttpsShareWithSite = "Ponches",
    [string]$SqlInstance = "$env:COMPUTERNAME\SQLEXPRESS",
    [string]$Database = "TitanMDM",
    [string]$WebServiceName = "TitanMDMWeb",
    [switch]$SkipBackup,
    [switch]$SkipFrontendBuild
)

$ErrorActionPreference = "Stop"

function Write-Step([string]$Message) {
    Write-Host "`n[TitanMDM] $Message" -ForegroundColor Cyan
}

$principal = New-Object Security.Principal.WindowsPrincipal([Security.Principal.WindowsIdentity]::GetCurrent())
if (-not $principal.IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)) {
    throw "Ejecute este script en PowerShell como Administrador."
}

$root = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot ".."))
$frontendDir = Join-Path $root "src\frontend\titanmdm-web"
$frontendUrl = "http://${PublicHost}:$WebPort"

# Orígenes publicados: nombre interno, IP LAN (:3020 y HTTPS :8443) y
# Tailscale (IP y nombre MagicDNS), detectados en este servidor.
. (Join-Path $PSScriptRoot "TitanMDM.Network.ps1")
$detected = @("https://$HttpsHostName", "http://$HttpsHostName", "https://${PublicHost}:$HttpsIpPort")
$tailscale = Get-TitanTailscale
if ($tailscale) {
    if ($tailscale.Ip) { $detected += "https://$($tailscale.Ip)"; $detected += "http://$($tailscale.Ip):$WebPort" }
    if ($tailscale.DnsName) { $detected += "https://$($tailscale.DnsName)" }
}
$origins = @($frontendUrl) + $detected + @($ExtraOrigins | Where-Object { $_ }) | Select-Object -Unique

# ------------------------------------------------------------
# 1. Respaldo
# ------------------------------------------------------------
if (-not $SkipBackup) {
    Write-Step "Respaldo COPY_ONLY de $Database en $SqlInstance"

    $sqlcmd = (Get-Command sqlcmd.exe -ErrorAction SilentlyContinue).Source
    if (-not $sqlcmd) {
        $sqlcmd = Get-ChildItem "C:\Program Files\Microsoft SQL Server\Client SDK\ODBC\*\Tools\Binn\sqlcmd.exe" -ErrorAction SilentlyContinue |
            Select-Object -First 1 -ExpandProperty FullName
    }
    if (-not $sqlcmd) { throw "No se encontró sqlcmd.exe. Use -SkipBackup solo si ya tiene un respaldo." }

    $stamp = Get-Date -Format "yyyyMMdd-HHmm"
    $query = @"
SET NOCOUNT ON;
DECLARE @dir nvarchar(400) = CAST(SERVERPROPERTY('InstanceDefaultBackupPath') AS nvarchar(400));
DECLARE @file nvarchar(600) = @dir + N'\$Database-pre-update-$stamp.bak';
BACKUP DATABASE [$Database] TO DISK = @file WITH COPY_ONLY, INIT, CHECKSUM;
RESTORE VERIFYONLY FROM DISK = @file WITH CHECKSUM;
PRINT @file;
"@
    & $sqlcmd -S $SqlInstance -d master -E -C -b -Q $query
    if ($LASTEXITCODE -ne 0) { throw "El respaldo falló; no se continúa." }
}

# ------------------------------------------------------------
# 2. Frontend
# ------------------------------------------------------------
if (-not $SkipFrontendBuild) {
    Write-Step "Build de producción del frontend (PWA)"
    Push-Location $frontendDir
    try {
        & npm.cmd run build
        if ($LASTEXITCODE -ne 0) { throw "El build del frontend falló." }
    }
    finally {
        Pop-Location
    }
}

# ------------------------------------------------------------
# 3. Backend (servicio)
# ------------------------------------------------------------
Write-Step "Actualizando TitanMDMService (Release) con CORS: $($origins -join ', ')"
& (Join-Path $PSScriptRoot "Install-WindowsService.ps1") `
    -Urls "http://0.0.0.0:$ApiPort" `
    -FrontendUrl $frontendUrl `
    -AllowedOrigins $origins `
    -LauncherAssetBaseUrl "http://$($PublicHost):$ApiPort"

# ------------------------------------------------------------
# 4. Frontend (servicio o proceso)
# ------------------------------------------------------------
$web = Get-Service -Name $WebServiceName -ErrorAction SilentlyContinue
if ($web) {
    Write-Step "Reiniciando $WebServiceName"
    Restart-Service -Name $WebServiceName -Force
}
else {
    Write-Warning "No existe el servicio $WebServiceName. Si :$WebPort lo sirve un 'vite preview' manual, reinícielo para tomar el nuevo dist\ (o instale .\deploy\Install-FrontendService.ps1)."
}

# ------------------------------------------------------------
# 4b. URL limpia HTTPS (opcional)
# ------------------------------------------------------------
if ($SetupHttps) {
    Write-Step "Configurando https://$HttpsHostName"
    & (Join-Path $PSScriptRoot "Setup-TitanMDM-Https.ps1") `
        -HostName $HttpsHostName `
        -LanIp $PublicHost `
        -IpHttpsPort $HttpsIpPort `
        -FrontendUpstream "http://127.0.0.1:$WebPort" `
        -ApiUpstream "http://127.0.0.1:$ApiPort" `
        -ShareHttpsWithSite $HttpsShareWithSite
}

# ------------------------------------------------------------
# 5. Verificación
# ------------------------------------------------------------
Write-Step "Verificando"
foreach ($url in @("http://127.0.0.1:$ApiPort/api/health/ready", "http://${PublicHost}:$WebPort/api/health/ready", "http://${PublicHost}:$WebPort/manifest.webmanifest")) {
    $ok = $false
    for ($i = 0; $i -lt 30 -and -not $ok; $i++) {
        try {
            Invoke-WebRequest -Uri $url -UseBasicParsing -TimeoutSec 5 | Out-Null
            $ok = $true
        }
        catch {
            Start-Sleep -Seconds 2
        }
    }
    if ($ok) { Write-Host "  [OK] $url" -ForegroundColor Green } else { Write-Warning "  [FALLA] $url" }
}

Write-Host "`nListo. Cierre sesión y vuelva a entrar para recibir los permisos actualizados (los tokens anteriores se traducen automáticamente)." -ForegroundColor Green
