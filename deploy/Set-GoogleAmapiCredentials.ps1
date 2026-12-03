#Requires -Version 5.1
<#
.SYNOPSIS
    Configura las credenciales de Google (Android Management API) para que
    TitanMDMService las use sin depender de una sesión de usuario.

.DESCRIPTION
    El API carga las credenciales con Application Default Credentials (ADC).
    Corriendo como servicio de Windows (NT SERVICE\TitanMDMService) no ve el
    archivo de gcloud del perfil del usuario, y la publicación de políticas
    falla con GOOGLE_AMAPI_POLICY_PUBLISH_FAILED ("Your default credentials
    were not found").

    Este script:
      1. Crea C:\ProgramData\TitanMDM\secrets con permisos cerrados
         (SYSTEM y Administradores; solo lectura para el servicio).
      2. Copia allí el JSON de credenciales indicado.
      3. Fija GOOGLE_APPLICATION_CREDENTIALS en el entorno del servicio
         (se conserva en las actualizaciones de Install-WindowsService.ps1).
      4. Reinicia TitanMDMService.

    Ejecutar en PowerShell como Administrador.

.PARAMETER CredentialFile
    JSON de credenciales. Recomendado en producción: la clave de la cuenta
    de servicio de Google Cloud con rol "Android Management User".
    Si se omite, se usa el ADC de gcloud del usuario actual
    (%APPDATA%\gcloud\application_default_credentials.json).

.EXAMPLE
    .\deploy\Set-GoogleAmapiCredentials.ps1 -CredentialFile C:\Descargas\titanmdm-amapi.json

.EXAMPLE
    # Usa el ADC de gcloud del usuario que ejecuta el script
    .\deploy\Set-GoogleAmapiCredentials.ps1
#>
[CmdletBinding()]
param(
    [string]$CredentialFile = (Join-Path $env:APPDATA "gcloud\application_default_credentials.json"),
    [string]$ServiceName = "TitanMDMService",
    [string]$SecretsDirectory = (Join-Path $env:ProgramData "TitanMDM\secrets"),
    [switch]$NoRestart
)

$ErrorActionPreference = "Stop"

$principal = New-Object Security.Principal.WindowsPrincipal([Security.Principal.WindowsIdentity]::GetCurrent())
if (-not $principal.IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)) {
    throw "Ejecute este script en PowerShell como Administrador."
}

if (-not (Test-Path $CredentialFile)) {
    throw "No existe $CredentialFile. Descargue la clave JSON de la cuenta de servicio o ejecute 'gcloud auth application-default login'."
}

$type = (Get-Content $CredentialFile -Raw | ConvertFrom-Json).type
$allowed = @("service_account", "impersonated_service_account", "authorized_user", "external_account")
if ($type -notin $allowed) {
    throw "El archivo no parece una credencial de Google (type='$type')."
}

if (-not (Get-Service $ServiceName -ErrorAction SilentlyContinue)) {
    throw "No existe el servicio $ServiceName."
}

# 1. Carpeta con permisos cerrados (SIDs: funciona en Windows en español).
New-Item -ItemType Directory -Path $SecretsDirectory -Force | Out-Null
$acl = New-Object System.Security.AccessControl.DirectorySecurity
$acl.SetAccessRuleProtection($true, $false)
foreach ($sid in @("S-1-5-18", "S-1-5-32-544")) {
    $identity = New-Object System.Security.Principal.SecurityIdentifier($sid)
    $acl.AddAccessRule((New-Object System.Security.AccessControl.FileSystemAccessRule(
        $identity, "FullControl", "ContainerInherit,ObjectInherit", "None", "Allow")))
}
$serviceAccount = New-Object System.Security.Principal.NTAccount("NT SERVICE\$ServiceName")
$acl.AddAccessRule((New-Object System.Security.AccessControl.FileSystemAccessRule(
    $serviceAccount, "ReadAndExecute", "ContainerInherit,ObjectInherit", "None", "Allow")))
Set-Acl -Path $SecretsDirectory -AclObject $acl

# 2. Credencial.
$target = Join-Path $SecretsDirectory "google-amapi-credentials.json"
Copy-Item $CredentialFile $target -Force
Write-Host "Credencial ($type) copiada en $target"

# 3. Variable de entorno del servicio.
$key = "HKLM:\SYSTEM\CurrentControlSet\Services\$ServiceName"
$current = @((Get-ItemProperty $key -Name Environment -ErrorAction SilentlyContinue).Environment) |
    Where-Object { $_ -and $_ -notmatch "^GOOGLE_APPLICATION_CREDENTIALS=" }
$current += "GOOGLE_APPLICATION_CREDENTIALS=$target"
Set-ItemProperty -Path $key -Name Environment -Type MultiString -Value $current
Write-Host "GOOGLE_APPLICATION_CREDENTIALS configurada en $ServiceName."

# 4. Reinicio.
if (-not $NoRestart) {
    Restart-Service $ServiceName -Force
    Write-Host "$ServiceName reiniciado. Pruebe 'Republicar versión' en Políticas Android."
}
