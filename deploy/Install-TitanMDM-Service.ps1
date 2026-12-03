#Requires -Version 5.1

<#
.SYNOPSIS
    Instala o actualiza TitanMDM como Servicio de Windows con auto-recuperacion.

.DESCRIPTION
    Registra TitanMDM.Api.exe como el servicio TitanMDMService con arranque
    automatico, configura las politicas nativas de recuperacion del SCM y
    valida los permisos de datos operativos en %ProgramData%\TitanMDM.

      1. Toma el API publicado:
           - de -SourceDir, o
           - del paquete ..\api (generado por Publish-TitanMDM.ps1), o
           - lo publica desde el repositorio (dotnet publish -c Release).
      2. Respaldada la version actual, copia el API a -InstallRoot\api.
      3. Registra el servicio (Automatic o DelayedAutoStart) con sc.exe.
      4. Configura sc.exe failure 5 s / 15 s / 30 s y failureflag 1, de modo
         que el SCM reinicie el servicio si termina por una excepcion no
         controlada o por un codigo de error.
      5. Crea y valida permisos de lectura/escritura de %ProgramData%\TitanMDM
         para logs, certificados y datos operativos.
      6. Arranca el servicio y verifica /api/health/ready.

    Idempotente: volver a ejecutarlo actualiza la instalacion.

.PARAMETER ValidateOnly
    Comprueba requisitos, origen del binario y permisos sin cambiar nada.

.PARAMETER Uninstall
    Detiene y elimina el servicio. Conserva archivos y datos.

.EXAMPLE
    .\deploy\Install-TitanMDM-Service.ps1 `
        -SecretsFile C:\TitanMDM-Secrets\titanmdm.secrets.json -OpenFirewall

.EXAMPLE
    .\deploy\Install-TitanMDM-Service.ps1 -ValidateOnly

.EXAMPLE
    .\deploy\Install-TitanMDM-Service.ps1 -Uninstall
#>

[CmdletBinding()]
param(
    [string]$ServiceName = "TitanMDMService",
    [string]$DisplayName = "TitanMDM Service",
    [string]$Description = "TitanMDM - API .NET (MDM, Helpdesk, ITAM, asistentes Titan y Fiorella). Supervisa el servicio Python de Ponches.",
    [string]$SourceDir = "",
    [string]$InstallRoot = (Join-Path $env:ProgramFiles "TitanMDM"),
    [string]$DataRoot = (Join-Path $env:ProgramData "TitanMDM"),
    [string]$Urls = "http://0.0.0.0:8020",
    [ValidateSet("Automatic", "DelayedAutoStart")]
    [string]$StartupType = "Automatic",
    [string]$ServiceAccount = "",
    [string]$SecretsFile = "",
    [string]$Environment = "Production",
    [string]$PonchesUrl = "http://127.0.0.1:8127",
    [ValidateSet("Auto", "Enabled", "Disabled")]
    [string]$PythonSupervisor = "Auto",
    [switch]$OpenFirewall,
    [switch]$SkipHealthCheck,
    [switch]$ValidateOnly,
    [switch]$Uninstall
)

$ErrorActionPreference = "Stop"

$apiTarget = Join-Path $InstallRoot "api"
$apiExe = Join-Path $apiTarget "TitanMDM.Api.exe"
$ponchesTarget = Join-Path $InstallRoot "ponches"
$serviceKey = "HKLM:\SYSTEM\CurrentControlSet\Services\$ServiceName"

$managedFolders = [ordered]@{
    "logs"                 = "logs del servicio y de integraciones"
    "certificates"         = "certificados y material criptografico"
    "DataProtectionKeys"   = "llaves de Data Protection (cookies/antiforgery)"
    "MailCursors"          = "cursores de correo de Helpdesk"
    "ponches-data"         = "datos operativos de Ponches/Fiorella"
    "helpdesk-attachments" = "adjuntos de Helpdesk"
    "software"             = "paquetes de software"
    "launcher-assets"      = "assets del launcher Android"
}

$storageEnvironment = [ordered]@{
    "HelpdeskAttachments__StoragePath"           = (Join-Path $DataRoot "helpdesk-attachments")
    "SoftwarePackages__StoragePath"              = (Join-Path $DataRoot "software")
    "AndroidManagement__LauncherAssetRoot"       = (Join-Path $DataRoot "launcher-assets")
}

if ([string]::IsNullOrWhiteSpace($ServiceAccount)) {
    $ServiceAccount = "NT SERVICE\$ServiceName"
}

# ============================================================
# HELPERS
# ============================================================

function Write-Step([string]$Message) {
    Write-Host "`n[TitanMDMService] $Message" -ForegroundColor Cyan
}

function Test-Administrator {
    $principal = New-Object Security.Principal.WindowsPrincipal([Security.Principal.WindowsIdentity]::GetCurrent())
    return $principal.IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)
}

function Format-ScCommandLine([string[]]$Arguments) {
    # sc.exe lee la linea cruda y exige un espacio despues de "=".
    $parts = New-Object System.Collections.Generic.List[string]
    for ($i = 0; $i -lt $Arguments.Count; $i++) {
        $token = [string]$Arguments[$i]
        if ($token -match "=$" -and ($i + 1) -lt $Arguments.Count) {
            $i++
            $value = [string]$Arguments[$i]
            if ($value -match '[\s"]') {
                $value = '"' + ($value -replace '"', '\"') + '"'
            }
            $parts.Add("$token $value")
        }
        elseif ($token -match '[\s"]') {
            $parts.Add('"' + ($token -replace '"', '\"') + '"')
        }
        else {
            $parts.Add($token)
        }
    }
    return ($parts -join " ")
}

function Invoke-Native {
    param([string]$File, [string[]]$Arguments, [switch]$AllowFailure)

    $previous = $ErrorActionPreference
    $ErrorActionPreference = "Continue"
    try {
        if ([IO.Path]::GetFileName($File) -eq "sc.exe") {
            $startInfo = New-Object System.Diagnostics.ProcessStartInfo
            $startInfo.FileName = "sc.exe"
            $startInfo.Arguments = Format-ScCommandLine $Arguments
            $startInfo.UseShellExecute = $false
            $startInfo.RedirectStandardOutput = $true
            $startInfo.RedirectStandardError = $true
            $startInfo.CreateNoWindow = $true
            $process = [System.Diagnostics.Process]::Start($startInfo)
            $stdout = $process.StandardOutput.ReadToEnd()
            $stderr = $process.StandardError.ReadToEnd()
            $process.WaitForExit()
            $global:LASTEXITCODE = $process.ExitCode
            $output = @($stdout, $stderr) | Where-Object { $_ } | ForEach-Object { $_.TrimEnd() }
        }
        else {
            $output = & $File @Arguments 2>&1 | ForEach-Object { "$_" }
        }
    }
    finally {
        $ErrorActionPreference = $previous
    }

    if ($LASTEXITCODE -ne 0 -and -not $AllowFailure) {
        throw "$File $($Arguments -join ' ') fallo ($LASTEXITCODE): $($output -join ' ')"
    }

    return $output
}

function Get-ServiceEnvironment([string]$Name) {
    $key = "HKLM:\SYSTEM\CurrentControlSet\Services\$Name"
    $values = [ordered]@{}
    $lines = @((Get-ItemProperty $key -Name Environment -ErrorAction SilentlyContinue).Environment)
    foreach ($line in $lines) {
        if ($line -match "^([^=]+)=(.*)$") { $values[$Matches[1]] = $Matches[2] }
    }
    return $values
}

function Resolve-AccountSid([string]$Account) {
    try {
        return (New-Object System.Security.Principal.NTAccount($Account)).Translate(
            [System.Security.Principal.SecurityIdentifier]).Value
    }
    catch {
        return $null
    }
}

function Get-RuleSid($Rule) {
    try {
        return $Rule.IdentityReference.Translate([System.Security.Principal.SecurityIdentifier]).Value
    }
    catch {
        return [string]$Rule.IdentityReference.Value
    }
}

function Test-PathAclGrant([string]$Path, [string]$Sid) {
    <#
        Comprueba que el SID recibe al menos Modify (incluye Write/Read)
        mediante una regla explicita o heredada.
    #>
    if ([string]::IsNullOrWhiteSpace($Sid)) { return $false }

    $acl = Get-Acl -LiteralPath $Path
    $modify = [int][System.Security.AccessControl.FileSystemRights]::Modify

    foreach ($rule in $acl.Access) {
        if ($rule.AccessControlType -ne [System.Security.AccessControl.AccessControlType]::Allow) { continue }
        if ((Get-RuleSid $rule) -ne $Sid) { continue }
        if (([int]$rule.FileSystemRights -band $modify) -ne 0) { return $true }
    }

    return $false
}

function Test-PathWritable([string]$Path) {
    try {
        $probe = Join-Path $Path (".titanmdm-write-" + [Guid]::NewGuid().ToString("N") + ".tmp")
        Set-Content -LiteralPath $probe -Value "ok" -Encoding ASCII -ErrorAction Stop
        Remove-Item -LiteralPath $probe -Force -ErrorAction Stop
        return $true
    }
    catch {
        return $false
    }
}

function Test-ServicePythonEnabled {
    if ($PythonSupervisor -eq "Enabled") { return $true }
    if ($PythonSupervisor -eq "Disabled") { return $false }
    return (Test-Path (Join-Path $ponchesTarget "app\main.py"))
}

# ============================================================
# DESINSTALAR
# ============================================================

if (-not $ValidateOnly -and -not (Test-Administrator)) {
    throw "Ejecute este script en PowerShell como Administrador."
}

if ($Uninstall) {
    $existing = Get-Service $ServiceName -ErrorAction SilentlyContinue
    if (-not $existing) {
        Write-Host "El servicio $ServiceName no existe."
        return
    }

    Write-Step "Deteniendo y eliminando $ServiceName (los archivos y datos se conservan)"
    if ($existing.Status -ne "Stopped") {
        Stop-Service $ServiceName -Force
        (Get-Service $ServiceName).WaitForStatus("Stopped", [TimeSpan]::FromSeconds(60))
    }
    Invoke-Native sc.exe @("delete", $ServiceName) | Out-Null
    Write-Host "[OK] Servicio eliminado." -ForegroundColor Green
    return
}

# ============================================================
# 1. ORIGEN DEL BINARIO
# ============================================================

Write-Step "Localizando el API publicado en Release"

$repoRoot = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot ".."))
$packageApi = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot "..\api"))

if ($SourceDir) {
    $apiSource = [IO.Path]::GetFullPath($SourceDir)
}
elseif (Test-Path (Join-Path $packageApi "TitanMDM.Api.exe")) {
    $apiSource = $packageApi
}
else {
    $apiProject = Join-Path $repoRoot "src\backend\TitanMDM.Api\TitanMDM.Api.csproj"
    if (-not (Test-Path $apiProject)) {
        throw "No hay API publicado (..\api) ni repositorio. Use -SourceDir con la carpeta de dotnet publish."
    }

    $apiSource = Join-Path $repoRoot ("artifacts\service-" + (Get-Date -Format "yyyyMMdd-HHmmss") + "\api")
    if ($ValidateOnly) {
        Write-Host "Se publicaria $apiProject (Release, win-x64) en $apiSource."
    }
    else {
        Write-Host "dotnet publish Release -> $apiSource"
        Invoke-Native dotnet @(
            "publish", $apiProject, "-c", "Release", "-r", "win-x64", "--self-contained", "false",
            "-o", $apiSource, "--nologo", "-p:DebugType=None", "-p:EnvironmentName=$Environment"
        ) | Out-Null
        Remove-Item (Join-Path $apiSource "appsettings.Development.json") -ErrorAction SilentlyContinue
        $productionSettings = Join-Path $PSScriptRoot "iis\appsettings.Production.json"
        if (Test-Path $productionSettings) {
            Copy-Item $productionSettings (Join-Path $apiSource "appsettings.Production.json") -Force
        }
    }
}

if (-not $ValidateOnly -and -not (Test-Path (Join-Path $apiSource "TitanMDM.Api.exe"))) {
    throw "No existe TitanMDM.Api.exe en $apiSource."
}

# ============================================================
# 2. PRERREQUISITOS Y SECRETOS
# ============================================================

Write-Step "Validando prerrequisitos"

$problems = New-Object System.Collections.Generic.List[string]

$selfContained = Test-Path (Join-Path $apiSource "hostfxr.dll")
$runtimes = (& dotnet --list-runtimes 2>$null) -join "`n"
if (-not $selfContained -and $runtimes -notmatch "Microsoft.AspNetCore.App 10\.") {
    $problems.Add("Falta ASP.NET Core Runtime 10 (Hosting Bundle) o publique con -SelfContained.")
}

$existingEnvironment = Get-ServiceEnvironment $ServiceName
$secrets = [ordered]@{}

if ($SecretsFile) {
    if (-not (Test-Path $SecretsFile)) {
        $problems.Add("No existe el archivo de secretos: $SecretsFile")
    }
    else {
        $json = Get-Content $SecretsFile -Raw | ConvertFrom-Json
        foreach ($property in $json.PSObject.Properties) {
            if ($property.Name.StartsWith("_")) { continue }
            if ([string]::IsNullOrWhiteSpace([string]$property.Value)) { continue }
            if ([string]$property.Value -match "^<.*>$") {
                $problems.Add("El secreto $($property.Name) conserva el valor de ejemplo.")
                continue
            }
            $secrets[$property.Name] = [string]$property.Value
        }
    }
}

foreach ($required in @("ConnectionStrings__TitanMdmDatabase", "Jwt__SigningKey", "Jwt__Issuer", "Jwt__Audience")) {
    if (-not ($secrets.Contains($required) -or $existingEnvironment.Contains($required))) {
        $problems.Add("Falta ${required}: use -SecretsFile (ver deploy\iis\titanmdm.secrets.example.json).")
    }
}

$port = ([Uri]($Urls -replace "0\.0\.0\.0|\*|\+", "localhost")).Port
$owner = Get-NetTCPConnection -State Listen -LocalPort $port -ErrorAction SilentlyContinue | Select-Object -First 1
if ($owner) {
    $process = Get-Process -Id $owner.OwningProcess -ErrorAction SilentlyContinue
    $ours = $process -and $process.Path -and ($process.Path -ieq $apiExe)
    if (-not $ours) {
        $problems.Add("El puerto $port esta en uso por $($process.ProcessName) (PID $($owner.OwningProcess)). Detengalo o use -Urls con otro puerto.")
    }
}

foreach ($problem in $problems) { Write-Host "  [!] $problem" -ForegroundColor Yellow }

if ($ValidateOnly) {
    Write-Host ""
    Write-Host "Origen del API : $apiSource"
    Write-Host "Destino        : $InstallRoot (servicio $ServiceName, $StartupType, $Urls)"
    Write-Host "Datos          : $DataRoot"

    $service = Get-Service $ServiceName -ErrorAction SilentlyContinue
    if ($service) {
        $sid = Resolve-AccountSid $ServiceAccount
        foreach ($name in $managedFolders.Keys) {
            $folder = Join-Path $DataRoot $name
            $state = if (Test-Path -LiteralPath $folder) { "existe" } else { "falta" }
            $writable = if (Test-Path -LiteralPath $folder) { Test-PathWritable $folder } else { $false }
            $granted = if ((Test-Path -LiteralPath $folder) -and $sid) { Test-PathAclGrant $folder $sid } else { $false }
            Write-Host ("  {0,-22} {1,-8} escritura-admin={2,-5} acl-servicio={3}" -f $name, $state, $writable, $granted)
        }
    }
    else {
        Write-Host "El servicio aun no existe: la validacion de ACL se hara tras registrarlo."
    }

    if ($problems.Count -eq 0) { Write-Host "[OK] Listo para instalar." -ForegroundColor Green }
    else { Write-Host "Corrija los puntos anteriores antes de instalar." -ForegroundColor Yellow }
    return
}

if ($problems.Count -gt 0) {
    throw "Prerrequisitos pendientes (ver arriba)."
}

# ============================================================
# 3. DETENER, RESPALDAR Y COPIAR
# ============================================================

$service = Get-Service $ServiceName -ErrorAction SilentlyContinue
if ($service -and $service.Status -ne "Stopped") {
    Write-Step "Deteniendo $ServiceName (Python se detiene con el)"
    Stop-Service $ServiceName -Force
    (Get-Service $ServiceName).WaitForStatus("Stopped", [TimeSpan]::FromSeconds(60))
}

New-Item -ItemType Directory -Path $apiTarget, $DataRoot -Force | Out-Null

if (Get-ChildItem $apiTarget -Force -ErrorAction SilentlyContinue) {
    $backup = Join-Path $InstallRoot ("backup\" + (Get-Date -Format "yyyyMMdd-HHmmss"))
    Write-Step "Respaldando la version actual en $backup"
    New-Item -ItemType Directory -Path $backup -Force | Out-Null
    Copy-Item $apiTarget (Join-Path $backup "api") -Recurse -Force

    Get-ChildItem (Join-Path $InstallRoot "backup") -Directory -ErrorAction SilentlyContinue |
        Sort-Object Name -Descending |
        Select-Object -Skip 5 |
        Remove-Item -Recurse -Force
}

Write-Step "Copiando el API a $apiTarget"
& robocopy.exe $apiSource $apiTarget /MIR /NFL /NDL /NJH /NJS /NP /R:2 /W:2 | Out-Null
if ($LASTEXITCODE -ge 8) { throw "robocopy fallo copiando el API (codigo $LASTEXITCODE)." }

# ============================================================
# 4. REGISTRO DEL SERVICIO
# ============================================================

Write-Step "Registrando $ServiceName ($ServiceAccount, inicio $StartupType)"

$binPath = "`"$apiExe`" --urls $Urls"
$start = if ($StartupType -eq "DelayedAutoStart") { "delayed-auto" } else { "auto" }

if (-not (Get-Service $ServiceName -ErrorAction SilentlyContinue)) {
    Invoke-Native sc.exe @("create", $ServiceName, "binPath=", $binPath, "start=", $start, "DisplayName=", $DisplayName) | Out-Null
}
else {
    Invoke-Native sc.exe @("config", $ServiceName, "binPath=", $binPath, "start=", $start, "DisplayName=", $DisplayName) | Out-Null
}

Invoke-Native sc.exe @("description", $ServiceName, $Description) | Out-Null

# Recuperacion nativa del SCM:
#   1er fallo  -> reiniciar a los 5 s
#   2do fallo  -> reiniciar a los 15 s
#   siguientes -> reiniciar a los 30 s
# reset=86400 reinicia el contador cada 24 h.
# failureflag 1 aplica tambien a salidas con codigo de error.
Invoke-Native sc.exe @("failure", $ServiceName, "reset=", "86400", "actions=", "restart/5000/restart/15000/restart/30000") | Out-Null
Invoke-Native sc.exe @("failureflag", $ServiceName, "1") | Out-Null

if ($ServiceAccount -notmatch "^NT SERVICE\\" -and $ServiceAccount -notmatch "^(LocalSystem|NT AUTHORITY\\)") {
    throw "Use una cuenta virtual (NT SERVICE\...) o configure la gMSA con sc.exe config obj=."
}
Invoke-Native sc.exe @("config", $ServiceName, "obj=", $ServiceAccount) | Out-Null

# ============================================================
# 5. PERMISOS DE DATOS (%ProgramData%\TitanMDM)
# ============================================================

Write-Step "Creando y validando %ProgramData%\\TitanMDM en $DataRoot"

$serviceSid = Resolve-AccountSid $ServiceAccount
if (-not $serviceSid) {
    throw "No se pudo resolver el SID de la cuenta del servicio $ServiceAccount."
}

$permissionFailures = New-Object System.Collections.Generic.List[string]

foreach ($name in $managedFolders.Keys) {
    $folder = Join-Path $DataRoot $name
    New-Item -ItemType Directory -Path $folder -Force | Out-Null

    Invoke-Native icacls.exe @($folder, "/grant", "${ServiceAccount}:(OI)(CI)M", "/T", "/Q") | Out-Null

    if (-not (Test-PathAclGrant $folder $serviceSid)) {
        $permissionFailures.Add("$folder no concede Modify a $ServiceAccount.")
    }
    if (-not (Test-PathWritable $folder)) {
        $permissionFailures.Add("$folder no es escribible por el administrador que instala.")
    }
}

# La raiz tambien debe ser recorrible/escribible para archivos sueltos.
Invoke-Native icacls.exe @($DataRoot, "/grant", "${ServiceAccount}:(OI)(CI)M", "/T", "/Q") | Out-Null
if (-not (Test-PathAclGrant $DataRoot $serviceSid)) {
    $permissionFailures.Add("$DataRoot no concede Modify a $ServiceAccount.")
}

foreach ($failure in $permissionFailures) {
    Write-Host "  [!] $failure" -ForegroundColor Yellow
}

if ($permissionFailures.Count -gt 0) {
    throw "Permisos incompletos en $DataRoot (ver arriba)."
}

Write-Host "[OK] Permisos de lectura/escritura validados para $ServiceAccount." -ForegroundColor Green

# ============================================================
# 6. VARIABLES DE ENTORNO
# ============================================================

$merged = [ordered]@{}
foreach ($name in $existingEnvironment.Keys) { $merged[$name] = $existingEnvironment[$name] }

$merged["ASPNETCORE_ENVIRONMENT"] = $Environment
$merged["DOTNET_ENVIRONMENT"] = $Environment
$merged["TITAN_WINDOWS_SERVICE_NAME"] = $ServiceName
$merged["DataProtection__KeyRingPath"] = (Join-Path $DataRoot "DataProtectionKeys")
$merged["Ponches__BaseUrl"] = $PonchesUrl
$merged["PythonService__Enabled"] = if (Test-ServicePythonEnabled) { "true" } else { "false" }
$merged["PythonService__WorkingDirectory"] = $ponchesTarget
$merged["PythonService__DataDirectory"] = (Join-Path $DataRoot "ponches-data")
$merged["Security__RequireHttps"] = if ($Urls -match "^https://") { "true" } else { "false" }

foreach ($name in $storageEnvironment.Keys) { $merged[$name] = $storageEnvironment[$name] }
foreach ($name in $secrets.Keys) { $merged[$name] = $secrets[$name] }

if ($merged["Jwt__SigningKey"].Length -lt 32) {
    throw "Jwt__SigningKey debe tener al menos 32 caracteres."
}

Set-ItemProperty -Path $serviceKey -Name Environment -Type MultiString `
    -Value @($merged.Keys | ForEach-Object { "$_=$($merged[$_])" })

# SIDs en lugar de nombres: "BUILTIN\Administrators" no existe en Windows en espanol.
$acl = Get-Acl $serviceKey
$acl.SetAccessRuleProtection($true, $false)
foreach ($sid in @("S-1-5-18", "S-1-5-32-544")) {
    $identity = New-Object System.Security.Principal.SecurityIdentifier($sid)
    $acl.AddAccessRule((New-Object System.Security.AccessControl.RegistryAccessRule(
        $identity, "FullControl", "ContainerInherit,ObjectInherit", "None", "Allow")))
}
Set-Acl -Path $serviceKey -AclObject $acl

if ($OpenFirewall -and $Urls -notmatch "127\.0\.0\.1|localhost") {
    $ruleName = "TitanMDM $port"
    if (-not (Get-NetFirewallRule -DisplayName $ruleName -ErrorAction SilentlyContinue)) {
        New-NetFirewallRule -DisplayName $ruleName -Direction Inbound -Protocol TCP -LocalPort $port -Action Allow | Out-Null
    }
}

# ============================================================
# 7. ARRANQUE Y VERIFICACION
# ============================================================

Write-Step "Iniciando $ServiceName"
Start-Service $ServiceName
(Get-Service $ServiceName).WaitForStatus("Running", [TimeSpan]::FromSeconds(60))

if (-not $SkipHealthCheck) {
    $healthUrl = "http://127.0.0.1:$port/api/health/ready"
    $healthy = $false
    for ($i = 0; $i -lt 45 -and -not $healthy; $i++) {
        try {
            $response = Invoke-WebRequest $healthUrl -UseBasicParsing -TimeoutSec 5
            $healthy = $response.StatusCode -eq 200
        }
        catch {
            Start-Sleep -Seconds 2
        }
    }

    if ($healthy) { Write-Host "[OK] API responde en $healthUrl" -ForegroundColor Green }
    else { Write-Warning "El API no respondio en 90 s. El SCM lo reiniciara segun la politica de recuperacion; revise el Visor de eventos (Aplicacion, origen TitanMDM.Api)." }

    if (Test-ServicePythonEnabled) {
        $pythonPort = ([Uri]$PonchesUrl).Port
        $pythonUp = $false
        for ($i = 0; $i -lt 30 -and -not $pythonUp; $i++) {
            $pythonUp = [bool](Get-NetTCPConnection -State Listen -LocalPort $pythonPort -ErrorAction SilentlyContinue)
            if (-not $pythonUp) { Start-Sleep -Seconds 2 }
        }
        if ($pythonUp) { Write-Host "[OK] Python (Ponches/Fiorella) escucha en $PonchesUrl, supervisado por $ServiceName" -ForegroundColor Green }
        else { Write-Warning "Python no escucha en $PonchesUrl. El watchdog del servicio lo reintentara; revise los eventos [python] en el Visor de eventos." }
    }
}

$config = (Invoke-Native sc.exe @("qc", $ServiceName)) -join "`n"
$recovery = (Invoke-Native sc.exe @("qfailure", $ServiceName)) -join "`n"
Write-Host "`n[OK] $ServiceName instalado." -ForegroundColor Green
Write-Host ($config -split "`n" | Where-Object { $_ -match "START_TYPE|SERVICE_START_NAME|BINARY_PATH_NAME" }) -Separator "`n"
Write-Host ($recovery -split "`n" | Where-Object { $_ -match "RESET_PERIOD|RESTART|FAILURE_ACTIONS" }) -Separator "`n"
