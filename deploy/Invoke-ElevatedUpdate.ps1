#Requires -Version 5.1
<#
.SYNOPSIS
    Ejecuta un script de deploy\ (por defecto Update-TitanMDM.ps1) dejando
    toda la salida en deploy\last-deploy.log y el resultado en
    deploy\last-deploy.exitcode. Pensado para lanzarse elevado:

      Start-Process powershell -Verb RunAs -Wait -ArgumentList `
        '-NoProfile -ExecutionPolicy Bypass -File C:\TitanMDM\deploy\Invoke-ElevatedUpdate.ps1 -Script Setup-TitanMDM-Https.ps1 -ShareHttpsWithSite Ponches'

    Los argumentos adicionales se pasan con nombre al script elegido
    ("-Nombre valor" o "-Switch").
#>
param(
    [string]$Script = "Update-TitanMDM.ps1",
    [Parameter(ValueFromRemainingArguments = $true)]
    [string[]]$ScriptArguments = @()
)

$log = Join-Path $PSScriptRoot "last-deploy.log"
$exitFile = Join-Path $PSScriptRoot "last-deploy.exitcode"
Remove-Item $exitFile -ErrorAction SilentlyContinue

$named = @{}
for ($i = 0; $i -lt $ScriptArguments.Count; $i++) {
    $token = $ScriptArguments[$i]
    if ($token -notmatch "^-") { throw "Argumento inesperado: $token" }
    $name = $token.TrimStart("-")
    if ($i + 1 -lt $ScriptArguments.Count -and $ScriptArguments[$i + 1] -notmatch "^-") {
        $named[$name] = $ScriptArguments[$i + 1]
        $i++
    }
    else {
        $named[$name] = $true
    }
}

Start-Transcript -Path $log -Force | Out-Null
$code = 0
try {
    Set-Location (Split-Path $PSScriptRoot -Parent)
    Write-Host "Inicio: $(Get-Date -Format s)  Usuario: $(whoami)  Script: $Script $($ScriptArguments -join ' ')"
    & (Join-Path $PSScriptRoot $Script) @named
}
catch {
    $code = 1
    Write-Host "ERROR: $($_.Exception.Message)" -ForegroundColor Red
    Write-Host $_.ScriptStackTrace
}
finally {
    Write-Host "Fin: $(Get-Date -Format s)  Código: $code"
    Stop-Transcript | Out-Null
    Set-Content -Path $exitFile -Value $code
}
exit $code
