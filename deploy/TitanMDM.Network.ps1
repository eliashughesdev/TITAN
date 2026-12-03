#Requires -Version 5.1
<#
.SYNOPSIS
    Detección de las direcciones por las que se publica TitanMDM.
    Se carga con: . (Join-Path $PSScriptRoot "TitanMDM.Network.ps1")
#>

function Get-TitanTailscale {
    <#
      Devuelve @{ Ip; DnsName; CertDomains } o $null si Tailscale no
      está instalado o no está conectado.
    #>
    $exe = (Get-Command tailscale.exe -ErrorAction SilentlyContinue).Source
    if (-not $exe -and (Test-Path "$env:ProgramFiles\Tailscale\tailscale.exe")) {
        $exe = "$env:ProgramFiles\Tailscale\tailscale.exe"
    }
    if (-not $exe) { return $null }

    try {
        $status = (& $exe status --json 2>$null) -join "`n" | ConvertFrom-Json
    }
    catch {
        return $null
    }
    if (-not $status -or $status.BackendState -ne "Running") { return $null }

    $ip = @($status.Self.TailscaleIPs | Where-Object { $_ -match "^\d{1,3}(\.\d{1,3}){3}$" }) | Select-Object -First 1
    $dns = "$($status.Self.DNSName)".TrimEnd(".")

    return @{
        Exe         = $exe
        Ip          = $ip
        DnsName     = $(if ($dns) { $dns.ToLowerInvariant() } else { "" })
        CertDomains = @($status.CertDomains | Where-Object { $_ })
    }
}

function Get-TitanLanIp {
    <# IPv4 de la interfaz con puerta de enlace predeterminada (sin Tailscale ni APIPA). #>
    $candidates = Get-NetIPConfiguration -ErrorAction SilentlyContinue |
        Where-Object { $_.IPv4DefaultGateway -and $_.NetAdapter.Status -eq "Up" } |
        ForEach-Object { $_.IPv4Address.IPAddress } |
        Where-Object { $_ -and $_ -notlike "100.*" -and $_ -notlike "169.254.*" }

    return @($candidates) | Select-Object -First 1
}
