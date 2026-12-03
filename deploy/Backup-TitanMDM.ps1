<#
.SYNOPSIS
    Respaldo de las bases de datos de TitanMDM (SQL Server) con verificacion.

.DESCRIPTION
    Solo CREA y VERIFICA respaldos; nunca borra archivos, nunca restaura sobre
    la base de datos y no modifica ningun registro.

      Full  -> BACKUP DATABASE ... WITH COPY_ONLY (por defecto; no altera la
               cadena de respaldos que ya tenga el DBA).
      Diff  -> BACKUP DATABASE ... WITH DIFFERENTIAL.
      Log   -> BACKUP LOG (solo si la base esta en modelo FULL/BULK_LOGGED).

    Cada respaldo se valida con RESTORE VERIFYONLY ... WITH CHECKSUM, que lee
    el archivo sin restaurar nada.

    La retencion (borrado de respaldos antiguos) queda a cargo del
    administrador a proposito: este script no elimina nada.

.EXAMPLE
    .\deploy\Backup-TitanMDM.ps1 -Server "SRV01\SQLEXPRESS" -BackupDirectory "D:\Backups\TitanMDM"

.EXAMPLE
    # Solo mostrar las sentencias, sin ejecutarlas:
    .\deploy\Backup-TitanMDM.ps1 -PrintOnly

.EXAMPLE
    # Tarea programada diaria (ejecutar como administrador, una vez):
    $action = New-ScheduledTaskAction -Execute "powershell.exe" -Argument '-NoProfile -ExecutionPolicy Bypass -File "C:\TitanMDM\deploy\Backup-TitanMDM.ps1" -BackupDirectory "D:\Backups\TitanMDM"'
    Register-ScheduledTask -TaskName "TitanMDM Backup" -Action $action -Trigger (New-ScheduledTaskTrigger -Daily -At 2am) -User "SYSTEM" -RunLevel Highest
#>
[CmdletBinding()]
param(
    [string]$Server = "localhost\SQLEXPRESS",

    [string[]]$Databases = @("TitanMDM"),

    # Vacio = directorio de respaldos por defecto de la instancia SQL.
    # Debe ser escribible por la cuenta del servicio SQL Server.
    [string]$BackupDirectory = "",

    [ValidateSet("Full", "Diff", "Log")]
    [string]$Type = "Full",

    # Full sin COPY_ONLY (solo si este script es la estrategia principal).
    [switch]$NotCopyOnly,

    [switch]$SkipVerify,

    # Muestra las sentencias T-SQL sin ejecutarlas.
    [switch]$PrintOnly,

    [DateTime]$Timestamp = (Get-Date)
)

Set-StrictMode -Version Latest
$ErrorActionPreference = "Stop"

function ConvertTo-SqlIdentifier([string]$Name) {
    return "[" + $Name.Replace("]", "]]") + "]"
}

function ConvertTo-SqlLiteral([string]$Value) {
    return "N'" + $Value.Replace("'", "''") + "'"
}

function Get-BackupFileName([string]$Database, [string]$Kind, [DateTime]$At) {
    $safe = ($Database -replace '[^A-Za-z0-9_-]', '_')
    $extension = if ($Kind -eq "Log") { "trn" } else { "bak" }
    return "{0}_{1}_{2}.{3}" -f $safe, $Kind.ToLowerInvariant(), $At.ToString("yyyyMMdd_HHmmss"), $extension
}

function Get-BackupStatements {
    param(
        [string]$Database,
        [string]$Kind,
        [string]$Directory,
        [bool]$CopyOnly,
        [bool]$Verify,
        [DateTime]$At
    )

    $file = Get-BackupFileName $Database $Kind $At
    $target = if ([string]::IsNullOrWhiteSpace($Directory)) { $file } else { [System.IO.Path]::Combine($Directory, $file) }

    $id = ConvertTo-SqlIdentifier $Database
    $disk = ConvertTo-SqlLiteral $target

    $options = @("INIT", "CHECKSUM", "STATS = 25")

    switch ($Kind) {
        "Full" {
            if ($CopyOnly) { $options = @("COPY_ONLY") + $options }
            $backup = "BACKUP DATABASE $id TO DISK = $disk WITH $($options -join ', ');"
        }
        "Diff" {
            $backup = "BACKUP DATABASE $id TO DISK = $disk WITH DIFFERENTIAL, $($options -join ', ');"
        }
        "Log" {
            $backup = "BACKUP LOG $id TO DISK = $disk WITH $($options -join ', ');"
        }
    }

    $statements = @($backup)

    if ($Verify) {
        $statements += "RESTORE VERIFYONLY FROM DISK = $disk WITH CHECKSUM;"
    }

    return [pscustomobject]@{
        Database   = $Database
        File       = $target
        Statements = $statements
    }
}

function Find-SqlCmd {
    $sqlcmd = (Get-Command sqlcmd.exe -ErrorAction SilentlyContinue)
    if ($sqlcmd) { return $sqlcmd.Source }

    $found = Get-ChildItem "$env:ProgramFiles\Microsoft SQL Server" -Recurse -Filter SQLCMD.EXE -ErrorAction SilentlyContinue |
        Select-Object -First 1 -ExpandProperty FullName

    if (-not $found) {
        throw "No se encontro sqlcmd.exe. Instale las herramientas de linea de comandos de SQL Server."
    }

    return $found
}

$plans = foreach ($database in $Databases) {
    Get-BackupStatements -Database $database -Kind $Type -Directory $BackupDirectory `
        -CopyOnly (-not $NotCopyOnly) -Verify (-not $SkipVerify) -At $Timestamp
}

if ($PrintOnly) {
    foreach ($plan in $plans) {
        $plan.Statements | ForEach-Object { Write-Output $_ }
    }
    return
}

if ($BackupDirectory -and -not (Test-Path $BackupDirectory)) {
    New-Item -ItemType Directory -Path $BackupDirectory -Force | Out-Null
}

$sqlcmdPath = Find-SqlCmd
$failures = 0

foreach ($plan in $plans) {
    Write-Host "Respaldando $($plan.Database) ($Type) -> $($plan.File)" -ForegroundColor Cyan

    foreach ($statement in $plan.Statements) {
        & $sqlcmdPath -S $Server -E -C -b -Q $statement
        if ($LASTEXITCODE -ne 0) {
            Write-Warning "Fallo en $($plan.Database): $statement (codigo $LASTEXITCODE)"
            $failures++
            break
        }
    }
}

if ($failures -gt 0) {
    throw "$failures respaldo(s) fallaron. Revise permisos de la cuenta (BACKUP DATABASE) y el directorio destino."
}

Write-Host "Respaldo completado y verificado." -ForegroundColor Green
