<#
    Pruebas de deploy\Backup-TitanMDM.ps1 sin SQL Server (usa -PrintOnly).
    Ejecutar:  powershell -NoProfile -ExecutionPolicy Bypass -File tests\scripts\Backup-TitanMDM.Tests.ps1
#>
$ErrorActionPreference = "Stop"

$script = Join-Path $PSScriptRoot "..\..\deploy\Backup-TitanMDM.ps1"
$at = [DateTime]::new(2026, 12, 3, 2, 0, 0)
$failures = New-Object System.Collections.Generic.List[string]
$passed = 0

function Assert-True([bool]$Condition, [string]$Name) {
    if ($Condition) { $script:passed++; Write-Host "  [ok] $Name" -ForegroundColor Green }
    else { $script:failures.Add($Name); Write-Host "  [FAIL] $Name" -ForegroundColor Red }
}

# 1. Sin errores de sintaxis
$tokens = $null; $errors = $null
[System.Management.Automation.Language.Parser]::ParseFile((Resolve-Path $script), [ref]$tokens, [ref]$errors) | Out-Null
Assert-True ($errors.Count -eq 0) "el script no tiene errores de sintaxis"

# 2. Full por defecto: COPY_ONLY + verificacion
$full = @(& $script -PrintOnly -Timestamp $at)
Assert-True ($full.Count -eq 2) "full genera backup + verificacion"
Assert-True ($full[0] -eq "BACKUP DATABASE [TitanMDM] TO DISK = N'TitanMDM_full_20261203_020000.bak' WITH COPY_ONLY, INIT, CHECKSUM, STATS = 25;") "full usa COPY_ONLY y CHECKSUM"
Assert-True ($full[1] -eq "RESTORE VERIFYONLY FROM DISK = N'TitanMDM_full_20261203_020000.bak' WITH CHECKSUM;") "verifica con RESTORE VERIFYONLY (no restaura)"

# 3. Diferencial y log
$diff = @(& $script -PrintOnly -Type Diff -Timestamp $at -SkipVerify)
Assert-True ($diff.Count -eq 1 -and $diff[0] -like "*WITH DIFFERENTIAL, INIT, CHECKSUM*") "diferencial"
$log = @(& $script -PrintOnly -Type Log -Timestamp $at -SkipVerify)
Assert-True ($log[0].StartsWith("BACKUP LOG [TitanMDM] TO DISK = N'TitanMDM_log_20261203_020000.trn'")) "log de transacciones (.trn)"

# 4. Directorio y varias bases
$multi = @(& $script -PrintOnly -Databases "TitanMDM", "Ponches" -BackupDirectory "D:\Backups" -Timestamp $at -SkipVerify)
Assert-True ($multi.Count -eq 2) "una sentencia por base"
Assert-True ($multi[1] -like "*N'D:\Backups\Ponches_full_20261203_020000.bak'*") "respeta el directorio destino"

# 5. Nunca sentencias destructivas
$all = (@(& $script -PrintOnly -Timestamp $at) + $diff + $log + $multi) -join "`n"
foreach ($keyword in @("DROP", "DELETE", "TRUNCATE", "UPDATE ", "ALTER", "RESTORE DATABASE", "RESTORE LOG")) {
    Assert-True (-not ($all -match [regex]::Escape($keyword))) "no contiene $keyword"
}
$source = Get-Content $script -Raw
Assert-True (-not ($source -match 'Remove-Item')) "el script no borra archivos"

# 6. Escapes contra inyeccion
$evil = @(& $script -PrintOnly -Databases "Ti]tan'; DROP TABLE x;--" -BackupDirectory "C:\a'b" -Timestamp $at -SkipVerify)
Assert-True ($evil[0].StartsWith("BACKUP DATABASE [Ti]]tan'; DROP TABLE x;--] TO DISK = N'C:\a''b\")) "escapa identificador y ruta"
Assert-True ($evil[0] -like "*Ti_tan___DROP_TABLE_x_--_full_*") "sanea el nombre de archivo"

Write-Host ""
Write-Host "$passed pruebas OK, $($failures.Count) fallidas."
if ($failures.Count -gt 0) { exit 1 }
