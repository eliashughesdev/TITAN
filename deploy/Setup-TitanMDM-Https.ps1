#Requires -Version 5.1

<#
.SYNOPSIS
    TitanMDM - HTTPS con CA interna en IIS para nombre, IP local y Tailscale.

.DESCRIPTION
    Ejecutar en PowerShell como Administrador. Idempotente: reutiliza la CA,
    renueva el certificado del sitio solo si cambian nombres/IPs o está por
    vencer, y actualiza IIS. No toca la base de datos ni los servicios.

    Detecta automáticamente (o recibe por parámetro):
      - IP LAN (interfaz con puerta de enlace)         ej. 172.21.20.14
      - IPv4 y nombre MagicDNS de Tailscale             ej. 100.83.71.56,
                                                            equipo.tailnet.ts.net
      - Nombre interno                                  titanmdm.local

    Publica el sitio IIS "TitanMDM-Https" (/api y /hubs -> :8020 con
    WebSockets; resto -> :3020):

      https://titanmdm.local/                 443, por nombre (SNI)
      https://<equipo>.ts.net/                443, por nombre (SNI)
      https://<IP Tailscale>/                 443, por IP (-ExclusiveIps)
      https://<IP LAN>:8443/                  8443, por IP (-IpHttpsPort)
      http  -> https en los nombres y en las IPs exclusivas

    Si otro sitio ocupa <IP LAN>:443 (p. ej. "Ponches"), -ShareHttpsWithSite
    lo pasa a *:443 con su mismo certificado: sigue respondiendo igual en
    https://<IP LAN>/ y no se interfiere con él.

    El certificado (firmado por "TitanMDM Root CA") incluye en el SAN todos
    los nombres e IPs. La parte pública de la CA se publica en
    /TitanMDM-RootCA.cer (también por HTTP, como adjunto) y la usa el API en
    /api/pwa/root-ca.

    "tailscale cert" (certificado público de Let's Encrypt para *.ts.net)
    solo está disponible si la opción HTTPS está habilitada en la consola de
    Tailscale; el script lo informa. Sin ella, la CA interna cubre ese nombre.

.EXAMPLE
    .\deploy\Setup-TitanMDM-Https.ps1 -ShareHttpsWithSite Ponches

.EXAMPLE
    # Migración final
    .\deploy\Setup-TitanMDM-Https.ps1 -LanIp 192.168.2.200
#>

[CmdletBinding()]
param(
    [string]$HostName = "titanmdm.local",
    # Nombres adicionales para el SAN del certificado y bindings por nombre.
    [string[]]$AdditionalDnsNames = @(),
    # IP LAN ("" = autodetectar).
    [string]$LanIp = "",
    # IPs adicionales para el SAN (p. ej. 192.168.2.200 antes de la migración).
    [string[]]$AdditionalIps = @(),
    # Incluir la IP y el nombre de Tailscale (si está conectado).
    [switch]$NoTailscale,
    # IPs en las que TitanMDM atiende el 443 sin nombre ("auto" = IP de Tailscale).
    [string[]]$ExclusiveIps = @("auto"),
    # Puerto HTTPS para entrar por IP LAN sin chocar con otros sitios (0 = no publicar).
    [int]$IpHttpsPort = 8443,
    # IP a registrar en el archivo hosts local ("" = IP LAN, "none" = omitir).
    [string]$HostsFileIp = "",
    [string]$FrontendUpstream = "http://127.0.0.1:3020",
    [string]$ApiUpstream = "http://127.0.0.1:8020",
    [string]$SiteName = "TitanMDM-Https",
    [string]$SitePath = (Join-Path $env:SystemDrive "inetpub\TitanMDM-Https"),
    [string]$CaName = "TitanMDM Root CA",
    [string]$CertificateDirectory = (Join-Path $env:ProgramData "TitanMDM\certs"),
    [int]$CertificateDays = 397,
    [string]$ShareHttpsWithSite = ""
)

$ErrorActionPreference = "Stop"

. (Join-Path $PSScriptRoot "TitanMDM.Network.ps1")

function Write-Step([string]$Message) {
    Write-Host "`n[HTTPS] $Message" -ForegroundColor Cyan
}

$principal = New-Object Security.Principal.WindowsPrincipal([Security.Principal.WindowsIdentity]::GetCurrent())
if (-not $principal.IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)) {
    throw "Ejecute este script en PowerShell como Administrador."
}

# ------------------------------------------------------------
# Detección de red
# ------------------------------------------------------------
Write-Step "Detectando direcciones"

if (-not $LanIp) { $LanIp = Get-TitanLanIp }
if (-not $LanIp) { throw "No se pudo detectar la IP LAN; use -LanIp." }

$tailscale = $null
if (-not $NoTailscale) { $tailscale = Get-TitanTailscale }

$dnsNames = @($HostName) + @($AdditionalDnsNames)
$ips = @($LanIp) + @($AdditionalIps)

if ($tailscale) {
    if ($tailscale.DnsName) { $dnsNames += $tailscale.DnsName }
    if ($tailscale.Ip) { $ips += $tailscale.Ip }
}

$dnsNames = @($dnsNames | Where-Object { $_ } | ForEach-Object { $_.ToLowerInvariant() } | Select-Object -Unique)
$ips = @($ips | Where-Object { $_ } | Select-Object -Unique)
foreach ($ip in $ips) {
    $parsed = $null
    if (-not [System.Net.IPAddress]::TryParse($ip, [ref]$parsed)) { throw "IP inválida: $ip" }
}

$exclusive = @()
foreach ($item in $ExclusiveIps) {
    if ($item -eq "auto") {
        if ($tailscale -and $tailscale.Ip) { $exclusive += $tailscale.Ip }
    }
    elseif ($item) {
        $exclusive += $item
    }
}
$exclusive = @($exclusive | Select-Object -Unique)

Write-Host "  IP LAN:       $LanIp"
if ($tailscale) {
    Write-Host "  Tailscale:    $($tailscale.Ip)  $($tailscale.DnsName)"
    if ($tailscale.CertDomains.Count -eq 0) {
        Write-Host "  tailscale cert: no disponible (habilite HTTPS en la consola de Tailscale); se usa la CA interna."
    }
}
else {
    Write-Host "  Tailscale:    no detectado"
}

# ------------------------------------------------------------
# 0. Prerrequisitos de IIS
# ------------------------------------------------------------
Write-Step "Validando IIS, URL Rewrite, ARR y WebSockets"

foreach ($feature in @("IIS-WebServerRole", "IIS-WebServer", "IIS-WebSockets", "IIS-StaticContent", "IIS-HttpRedirect", "IIS-ManagementConsole")) {
    $state = Get-WindowsOptionalFeature -Online -FeatureName $feature -ErrorAction SilentlyContinue
    if ($state -and $state.State -ne "Enabled") {
        Write-Host "  Habilitando $feature..."
        Enable-WindowsOptionalFeature -Online -FeatureName $feature -All -NoRestart | Out-Null
    }
}

Import-Module WebAdministration
$appcmd = Join-Path $env:SystemRoot "System32\inetsrv\appcmd.exe"

$globalModules = (& $appcmd list config -section:system.webServer/globalModules) -join "`n"
if ($globalModules -notmatch "RewriteModule") {
    throw "Falta IIS URL Rewrite 2.1: https://www.iis.net/downloads/microsoft/url-rewrite"
}
if ($globalModules -notmatch "ApplicationRequestRouting") {
    throw "Falta Application Request Routing 3.0: https://www.iis.net/downloads/microsoft/application-request-routing"
}

& $appcmd set config -section:system.webServer/proxy /enabled:True /preserveHostHeader:True /reverseRewriteHostInResponseHeaders:False /timeout:00:10:00 /commit:apphost | Out-Null

$allowed = (& $appcmd list config -section:system.webServer/rewrite/allowedServerVariables) -join "`n"
foreach ($variable in @("HTTP_X_FORWARDED_PROTO", "HTTP_X_FORWARDED_HOST", "HTTP_HOST")) {
    if ($allowed -notmatch [regex]::Escape($variable)) {
        & $appcmd set config -section:system.webServer/rewrite/allowedServerVariables "/+[name='$variable']" /commit:apphost | Out-Null
    }
}

# ------------------------------------------------------------
# 1. CA raíz interna
# ------------------------------------------------------------
Write-Step "CA raíz interna ($CaName)"
New-Item -ItemType Directory -Force -Path $CertificateDirectory | Out-Null

$ca = Get-ChildItem Cert:\LocalMachine\My |
    Where-Object { $_.Subject -eq "CN=$CaName, O=TitanMDM" -and $_.HasPrivateKey -and $_.NotAfter -gt (Get-Date).AddYears(1) } |
    Sort-Object NotAfter -Descending |
    Select-Object -First 1

if ($ca) {
    Write-Host "  Reutilizando CA existente ($($ca.Thumbprint), vence $($ca.NotAfter.ToString('yyyy-MM-dd')))."
}
else {
    $ca = New-SelfSignedCertificate `
        -Subject "CN=$CaName, O=TitanMDM" `
        -FriendlyName $CaName `
        -CertStoreLocation Cert:\LocalMachine\My `
        -KeyAlgorithm RSA -KeyLength 4096 -HashAlgorithm SHA256 `
        -KeyExportPolicy NonExportable `
        -KeyUsage CertSign, CRLSign, DigitalSignature `
        -KeyUsageProperty Sign `
        -NotAfter (Get-Date).AddYears(10) `
        -TextExtension @("2.5.29.19={critical}{text}ca=1&pathlength=0")
    Write-Host "  CA creada: $($ca.Thumbprint)" -ForegroundColor Green
}

$caFile = Join-Path $CertificateDirectory "TitanMDM-RootCA.cer"
Export-Certificate -Cert $ca -FilePath $caFile -Type CERT -Force | Out-Null

if (-not (Get-ChildItem Cert:\LocalMachine\Root | Where-Object Thumbprint -eq $ca.Thumbprint)) {
    Import-Certificate -FilePath $caFile -CertStoreLocation Cert:\LocalMachine\Root | Out-Null
    Write-Host "  CA instalada en Cert:\LocalMachine\Root." -ForegroundColor Green
}

# ------------------------------------------------------------
# 2. Certificado del sitio
# ------------------------------------------------------------
Write-Step "Certificado TLS (SAN: $((@($dnsNames | ForEach-Object { "DNS:$_" }) + @($ips | ForEach-Object { "IP:$_" })) -join ', '))"

$sanTag = "[" + ((@($dnsNames) + @($ips)) -join ",") + "]"
$friendly = "TitanMDM HTTPS $sanTag"

$leaf = Get-ChildItem Cert:\LocalMachine\My |
    Where-Object {
        $_.FriendlyName -eq $friendly -and
        $_.HasPrivateKey -and
        $_.Issuer -eq $ca.Subject -and
        $_.NotAfter -gt (Get-Date).AddDays(30)
    } |
    Sort-Object NotAfter -Descending |
    Select-Object -First 1

if ($leaf) {
    Write-Host "  Reutilizando certificado vigente ($($leaf.Thumbprint), vence $($leaf.NotAfter.ToString('yyyy-MM-dd')))."
}
else {
    $sanEntries = @($dnsNames | ForEach-Object { "DNS=$_" }) + @($ips | ForEach-Object { "IPAddress=$_" })
    $leaf = New-SelfSignedCertificate `
        -Subject "CN=$HostName, O=TitanMDM" `
        -FriendlyName $friendly `
        -Signer $ca `
        -CertStoreLocation Cert:\LocalMachine\My `
        -KeyAlgorithm RSA -KeyLength 2048 -HashAlgorithm SHA256 `
        -KeyExportPolicy NonExportable `
        -KeyUsage DigitalSignature, KeyEncipherment `
        -NotAfter (Get-Date).AddDays($CertificateDays) `
        -TextExtension @(
            "2.5.29.17={text}$($sanEntries -join '&')",
            "2.5.29.37={text}1.3.6.1.5.5.7.3.1"
        )
    Write-Host "  Certificado creado: $($leaf.Thumbprint)" -ForegroundColor Green
}

# ------------------------------------------------------------
# 3. Contenido del sitio
# ------------------------------------------------------------
Write-Step "Sitio IIS $SiteName"
New-Item -ItemType Directory -Force -Path $SitePath | Out-Null

$frontend = $FrontendUpstream.TrimEnd("/")
$api = $ApiUpstream.TrimEnd("/")
$frontendHost = ([Uri]$frontend).Authority

$webConfig = @"
<?xml version="1.0" encoding="UTF-8"?>
<!--
  TitanMDM - HTTPS (generado por deploy\Setup-TitanMDM-Https.ps1).
  /api y /hubs -> $api ; resto -> $frontend
-->
<configuration>
  <system.webServer>
    <rewrite>
      <rules>
        <!-- La CA y su guía se descargan también por HTTP (el dispositivo aún no confía en la CA). -->
        <rule name="TitanMDM CA" stopProcessing="true">
          <match url="^(TitanMDM-RootCA\.cer|certificado\.html)$" />
          <action type="None" />
        </rule>

        <rule name="HTTP a HTTPS" stopProcessing="true">
          <match url="(.*)" />
          <conditions>
            <add input="{HTTPS}" pattern="^OFF$" />
          </conditions>
          <action type="Redirect" url="https://{HTTP_HOST}/{R:1}" redirectType="Found" />
        </rule>

        <rule name="TitanMDM API y SignalR" stopProcessing="true">
          <match url="^(api|hubs)/(.*)" />
          <serverVariables>
            <set name="HTTP_X_FORWARDED_PROTO" value="https" />
            <set name="HTTP_X_FORWARDED_HOST" value="{HTTP_HOST}" />
          </serverVariables>
          <action type="Rewrite" url="$api/{R:1}/{R:2}" appendQueryString="true" />
        </rule>

        <rule name="TitanMDM Frontend" stopProcessing="true">
          <match url="(.*)" />
          <serverVariables>
            <set name="HTTP_X_FORWARDED_PROTO" value="https" />
            <set name="HTTP_X_FORWARDED_HOST" value="{HTTP_HOST}" />
            <set name="HTTP_HOST" value="$frontendHost" />
          </serverVariables>
          <action type="Rewrite" url="$frontend/{R:1}" appendQueryString="true" />
        </rule>
      </rules>

      <outboundRules>
        <rule name="HSTS" preCondition="IsHttps">
          <match serverVariable="RESPONSE_Strict_Transport_Security" pattern=".*" />
          <action type="Rewrite" value="max-age=31536000" />
        </rule>
        <preConditions>
          <preCondition name="IsHttps">
            <add input="{HTTPS}" pattern="^ON$" />
          </preCondition>
        </preConditions>
      </outboundRules>
    </rewrite>

    <httpErrors errorMode="Custom" existingResponse="PassThrough" />

    <staticContent>
      <remove fileExtension=".cer" />
      <mimeMap fileExtension=".cer" mimeType="application/x-x509-ca-cert" />
    </staticContent>

    <security>
      <requestFiltering removeServerHeader="true">
        <!-- 1 GB: APK grandes del catálogo; cada API valida su propio límite. -->
        <requestLimits maxAllowedContentLength="1073741824" />
      </requestFiltering>
    </security>
  </system.webServer>

  <!-- Descarga limpia en Safari (perfil) y Chrome (archivo), sin pestañas en blanco. -->
  <location path="TitanMDM-RootCA.cer">
    <system.webServer>
      <httpProtocol>
        <customHeaders>
          <add name="Content-Disposition" value="attachment; filename=&quot;TitanMDM-RootCA.cer&quot;" />
          <add name="Cache-Control" value="no-cache" />
        </customHeaders>
      </httpProtocol>
    </system.webServer>
  </location>
</configuration>
"@
[IO.File]::WriteAllText((Join-Path $SitePath "web.config"), $webConfig, (New-Object Text.UTF8Encoding($false)))

Copy-Item $caFile (Join-Path $SitePath "TitanMDM-RootCA.cer") -Force

$sha256 = [BitConverter]::ToString(
    [Security.Cryptography.SHA256]::Create().ComputeHash($ca.RawData)).Replace("-", ":")

$urlList = @($dnsNames | ForEach-Object { "https://$_/" })
$urlList += @($exclusive | ForEach-Object { "https://$_/" })
if ($IpHttpsPort -gt 0) { $urlList += "https://${LanIp}:$IpHttpsPort/" }
$urlItems = ($urlList | ForEach-Object { "<li><a href=`"$_`">$_</a></li>" }) -join ""

# Guía estática (funciona por HTTP antes de confiar en la CA). La guía
# completa e interactiva está en la aplicación: /instalar
$guide = @"
<!doctype html>
<html lang="es">
<head>
<meta charset="utf-8">
<meta name="viewport" content="width=device-width, initial-scale=1">
<title>Certificado TitanMDM</title>
<style>
  :root { --bg:#f8fbff; --card:#fff; --text:#172033; --muted:#5b6780; --primary:#4f6cf7; --border:#e4e9f1; --tab:#eef2fb; }
  @media (prefers-color-scheme: dark) { :root { --bg:#0f1525; --card:#161e33; --text:#e8ecf6; --muted:#9aa6c0; --border:#26304a; --tab:#1d2742; } }
  * { box-sizing:border-box; }
  body { margin:0; background:var(--bg); color:var(--text); font:15px/1.55 system-ui, -apple-system, "Segoe UI", sans-serif; }
  main { max-width:720px; margin:0 auto; padding:24px 16px 48px; }
  h1 { font-size:21px; margin:0 0 6px; }
  p, li { color:var(--muted); }
  .button { display:inline-block; background:var(--primary); color:#fff; padding:12px 18px; border-radius:10px; text-decoration:none; font-weight:700; }
  code { word-break:break-all; font-size:12px; }
  .tabs { margin-top:18px; }
  .tabs input { position:absolute; opacity:0; }
  .tabs label { display:inline-block; padding:10px 14px; margin-right:4px; border-radius:10px 10px 0 0; background:var(--tab); cursor:pointer; font-weight:600; }
  .tabs input:checked + label { background:var(--card); color:var(--primary); border:1px solid var(--border); border-bottom-color:var(--card); }
  .panel { display:none; background:var(--card); border:1px solid var(--border); border-radius:0 12px 12px 12px; padding:6px 16px; }
  #t-ios:checked ~ .p-ios, #t-android:checked ~ .p-android, #t-windows:checked ~ .p-windows { display:block; }
</style>
</head>
<body>
<main>
  <h1>Certificado de seguridad de TitanMDM</h1>
  <p>Instálelo <strong>una vez</strong> por dispositivo para abrir TitanMDM por HTTPS sin advertencias e instalarlo como aplicación.</p>
  <p><a class="button" href="/TitanMDM-RootCA.cer">Descargar certificado</a></p>
  <p>Huella SHA-256: <code>$sha256</code></p>

  <div class="tabs">
    <input type="radio" name="t" id="t-ios" checked><label for="t-ios">iPhone / iPad</label>
    <input type="radio" name="t" id="t-android"><label for="t-android">Android</label>
    <input type="radio" name="t" id="t-windows"><label for="t-windows">Windows</label>

    <div class="panel p-ios"><ol>
      <li>Abra esta página en <strong>Safari</strong>, toque <em>Descargar certificado</em> y elija <em>Permitir</em>.</li>
      <li>Ajustes &rarr; <em>Perfil descargado</em> &rarr; <em>Instalar</em>.</li>
      <li>Ajustes &rarr; General &rarr; Información &rarr; <em>Ajustes de confianza de certificados</em> &rarr; active <strong>TitanMDM Root CA</strong>.</li>
      <li>Abra TitanMDM por HTTPS en Safari &rarr; botón <strong>Compartir</strong> &rarr; <strong>Agregar a pantalla de inicio</strong>.</li>
    </ol></div>

    <div class="panel p-android"><ol>
      <li>Toque <em>Descargar certificado</em> en Chrome.</li>
      <li>Ajustes &rarr; Seguridad y privacidad &rarr; Más ajustes de seguridad &rarr; <em>Cifrado y credenciales</em> &rarr; <em>Instalar un certificado</em> &rarr; <em>Certificado de CA</em>.</li>
      <li><em>Instalar de todos modos</em> y elija <code>TitanMDM-RootCA.cer</code>.</li>
      <li>Abra TitanMDM por HTTPS en Chrome &rarr; <strong>Instalar</strong> (o menú &#8942; &rarr; <em>Instalar aplicación</em>).</li>
    </ol></div>

    <div class="panel p-windows"><ol>
      <li>Abra el archivo descargado &rarr; <em>Instalar certificado</em>.</li>
      <li><em>Equipo local</em> &rarr; <em>Entidades de certificación raíz de confianza</em>.</li>
      <li>Reinicie el navegador y use el ícono <em>Instalar</em> de la barra de direcciones.</li>
    </ol></div>
  </div>

  <p>Direcciones HTTPS de TitanMDM:</p>
  <ul>$urlItems</ul>
</main>
</body>
</html>
"@
[IO.File]::WriteAllText((Join-Path $SitePath "certificado.html"), $guide, (New-Object Text.UTF8Encoding($false)))

# ------------------------------------------------------------
# 4. Sitio, pool y bindings
# ------------------------------------------------------------
$poolName = $SiteName
if (-not (Test-Path "IIS:\AppPools\$poolName")) {
    New-WebAppPool -Name $poolName | Out-Null
}
Set-ItemProperty "IIS:\AppPools\$poolName" -Name managedRuntimeVersion -Value ""

# Compartir 443 con un sitio existente que lo ocupa por IP.
if ($ShareHttpsWithSite) {
    $shared = Get-Website -Name $ShareHttpsWithSite
    if (-not $shared) {
        Write-Host "  No existe el sitio IIS '$ShareHttpsWithSite': no hay nada que compartir."
    }

    $ipBindings = @($shared | ForEach-Object { $_.bindings.Collection } | Where-Object {
        $_.protocol -eq "https" -and $_.bindingInformation -match "^\d{1,3}(\.\d{1,3}){3}:443:$"
    })

    foreach ($binding in $ipBindings) {
        $ipPort = $binding.bindingInformation.TrimEnd(":")
        $wildcardOwner = Get-Website | Where-Object {
            $_.bindings.Collection | Where-Object { $_.protocol -eq "https" -and $_.bindingInformation -eq "*:443:" }
        }
        if ($wildcardOwner -and $wildcardOwner.name -ne $ShareHttpsWithSite) {
            throw "*:443 ya lo usa el sitio '$($wildcardOwner.name)'; no se modifica '$ShareHttpsWithSite'."
        }

        $hash = $binding.certificateHash
        if (-not $hash) {
            $hash = ((netsh http show sslcert ipport=$ipPort) | Select-String -Pattern "([0-9a-fA-F]{40})").Matches |
                Select-Object -First 1 -ExpandProperty Value
        }
        if (-not $hash) { throw "No se encontró el certificado de $ipPort en '$ShareHttpsWithSite'." }

        Write-Host "  '$ShareHttpsWithSite': ${ipPort} -> *:443 (mismo certificado $hash)"
        $ip = $ipPort.Split(":")[0]
        Remove-WebBinding -Name $ShareHttpsWithSite -Protocol https -IPAddress $ip -Port 443 -HostHeader ""
        & netsh http delete sslcert ipport=$ipPort | Out-Null

        if (-not (Get-WebBinding -Name $ShareHttpsWithSite -Protocol https -IPAddress "*" -Port 443 -HostHeader "")) {
            New-WebBinding -Name $ShareHttpsWithSite -Protocol https -IPAddress "*" -Port 443 -HostHeader "" -SslFlags 0
        }
        (Get-WebBinding -Name $ShareHttpsWithSite -Protocol https -IPAddress "*" -Port 443 -HostHeader "").AddSslCertificate($hash, "My")
    }
}

# Bindings deseados: protocolo, IP, puerto, host, sslFlags
$desired = @()
foreach ($name in $dnsNames) {
    $desired += , @("http", "*", 80, $name, 0)
    $desired += , @("https", "*", 443, $name, 1)
}
foreach ($ip in $exclusive) {
    $desired += , @("http", $ip, 80, "", 0)
    $desired += , @("https", $ip, 443, "", 0)
}
if ($IpHttpsPort -gt 0) {
    $desired += , @("https", "*", $IpHttpsPort, "", 0)
}

# Conflictos con otros sitios (no se toca nada ajeno).
$wanted = $desired | ForEach-Object { "$($_[1]):$($_[2]):$($_[3])" }
foreach ($site in Get-Website | Where-Object Name -ne $SiteName) {
    foreach ($binding in $site.bindings.Collection) {
        if ($wanted -contains $binding.bindingInformation) {
            throw "El binding $($binding.bindingInformation) ya lo usa el sitio '$($site.name)'. No se modifica."
        }
    }
}

if (-not (Get-Website -Name $SiteName)) {
    New-Website -Name $SiteName -PhysicalPath $SitePath -ApplicationPool $poolName -Port 80 -HostHeader $HostName -Force | Out-Null
}
else {
    Set-ItemProperty "IIS:\Sites\$SiteName" -Name physicalPath -Value $SitePath
    Set-ItemProperty "IIS:\Sites\$SiteName" -Name applicationPool -Value $poolName
}

foreach ($item in $desired) {
    $protocol, $ip, $port, $header, $flags = $item

    $binding = Get-WebBinding -Name $SiteName -Protocol $protocol -Port $port -IPAddress $ip -HostHeader $header
    if (-not $binding) {
        if ($protocol -eq "https") {
            New-WebBinding -Name $SiteName -Protocol https -IPAddress $ip -Port $port -HostHeader $header -SslFlags $flags
        }
        else {
            New-WebBinding -Name $SiteName -Protocol http -IPAddress $ip -Port $port -HostHeader $header
        }
        $binding = Get-WebBinding -Name $SiteName -Protocol $protocol -Port $port -IPAddress $ip -HostHeader $header
    }

    if ($protocol -eq "https") {
        # Renovación: se reemplaza el certificado del binding si cambió.
        if ($binding.certificateHash -and $binding.certificateHash -ne $leaf.Thumbprint) {
            try { $binding.RemoveSslCertificate() } catch { }
        }
        if ($binding.certificateHash -ne $leaf.Thumbprint) {
            $binding.AddSslCertificate($leaf.Thumbprint, "My")
        }
    }
    Write-Host "  $protocol ${ip}:${port}:$header"
}

& $appcmd set config $SiteName -section:system.webServer/webSocket /enabled:True /pingInterval:00:00:30 /commit:apphost | Out-Null

if ((Get-Website -Name $SiteName).State -ne "Started") {
    Start-Website -Name $SiteName
}

# ------------------------------------------------------------
# 5. Firewall y archivo hosts
# ------------------------------------------------------------
Write-Step "Firewall y archivo hosts"
$ports = @(80, 443)
if ($IpHttpsPort -gt 0) { $ports += $IpHttpsPort }

$rule = Get-NetFirewallRule -DisplayName "TitanMDM HTTPS (IIS)" -ErrorAction SilentlyContinue
if ($rule) {
    $rule | Set-NetFirewallPortFilter -Protocol TCP -LocalPort $ports
}
else {
    New-NetFirewallRule -DisplayName "TitanMDM HTTPS (IIS)" -Direction Inbound -Protocol TCP -LocalPort $ports -Action Allow -Profile Domain, Private | Out-Null
}

# La interfaz de Tailscale suele quedar en perfil "Público": regla solo para ella.
if ($tailscale -and (Get-NetAdapter -Name "Tailscale" -ErrorAction SilentlyContinue)) {
    $tsRule = Get-NetFirewallRule -DisplayName "TitanMDM HTTPS (Tailscale)" -ErrorAction SilentlyContinue
    if ($tsRule) {
        $tsRule | Set-NetFirewallPortFilter -Protocol TCP -LocalPort $ports
    }
    else {
        New-NetFirewallRule -DisplayName "TitanMDM HTTPS (Tailscale)" -Direction Inbound -Protocol TCP -LocalPort $ports -InterfaceAlias "Tailscale" -Action Allow -Profile Any | Out-Null
    }
}
Write-Host "  Puertos abiertos: $($ports -join ', ')"

if ($HostsFileIp -ne "none") {
    $hostsIp = $(if ($HostsFileIp) { $HostsFileIp } else { $LanIp })
    $hostsPath = Join-Path $env:SystemRoot "System32\drivers\etc\hosts"
    $lines = @(Get-Content $hostsPath -ErrorAction SilentlyContinue)
    $pattern = "^\s*\S+\s+" + [regex]::Escape($HostName) + "(\s|$)"
    if ($lines | Where-Object { $_ -match $pattern -and $_ -notmatch "^\s*#" }) {
        $updated = $lines | ForEach-Object {
            if ($_ -match $pattern -and $_ -notmatch "^\s*#") { "$hostsIp`t$HostName`t# TitanMDM" } else { $_ }
        }
        Set-Content -Path $hostsPath -Value $updated -Encoding ASCII
    }
    else {
        Add-Content -Path $hostsPath -Value "$hostsIp`t$HostName`t# TitanMDM" -Encoding ASCII
    }
    Write-Host "  hosts: $hostsIp $HostName"
}

# ------------------------------------------------------------
# 6. Verificación (certificado validado por Windows)
# ------------------------------------------------------------
Write-Step "Verificando"

function Test-TitanTls([string]$Name, [string]$Ip, [int]$Port) {
    $tcp = New-Object Net.Sockets.TcpClient
    try {
        $tcp.Connect($Ip, $Port)
        $script:tlsErrors = "None"
        $ssl = New-Object Net.Security.SslStream($tcp.GetStream(), $false, {
            param($s, $c, $ch, $e) $script:tlsErrors = "$e"; $true })
        $ssl.AuthenticateAsClient($Name)
        $cert = New-Object Security.Cryptography.X509Certificates.X509Certificate2($ssl.RemoteCertificate)
        $ssl.Dispose()
        return @{ Subject = $cert.Subject; Thumbprint = $cert.Thumbprint; Errors = $script:tlsErrors }
    }
    finally {
        $tcp.Dispose()
    }
}

$targets = @()
foreach ($name in $dnsNames) { $targets += , @($name, $LanIp, 443, "https://$name/") }
foreach ($ip in $exclusive) { $targets += , @($ip, $ip, 443, "https://$ip/") }
if ($IpHttpsPort -gt 0) { $targets += , @($LanIp, $LanIp, $IpHttpsPort, "https://${LanIp}:$IpHttpsPort/") }

$curl = Join-Path $env:SystemRoot "System32\curl.exe"
$failures = 0
foreach ($target in $targets) {
    $name, $ip, $port, $url = $target
    try {
        $tls = Test-TitanTls $name $ip $port
        $ok = $tls.Thumbprint -eq $leaf.Thumbprint -and $tls.Errors -eq "None"
        $resolve = "${name}:${port}:$ip"
        $codes = foreach ($path in @("", "api/health/ready", "manifest.webmanifest", "sw.js", "icons/icon-512.png", "api/pwa/root-ca")) {
            & $curl -s --ssl-no-revoke -o NUL -w "%{http_code}" --resolve $resolve "$url$path"
        }
        $status = $(if ($ok -and -not ($codes | Where-Object { $_ -ne "200" })) { "OK" } else { $failures++; "FALLA" })
        Write-Host ("  [{0}] {1,-48} TLS:{2}  /:{3} api:{4} manifest:{5} sw:{6} icono:{7} CA:{8}" -f $status, $url, $tls.Errors, $codes[0], $codes[1], $codes[2], $codes[3], $codes[4], $codes[5])
    }
    catch {
        $failures++
        Write-Warning "  [FALLA] $url -> $($_.Exception.Message)"
    }
}

$headers = & $curl -s -D - -o NUL "http://${HostName}/TitanMDM-RootCA.cer" --resolve "${HostName}:80:$LanIp"
Write-Host "  CA por HTTP: $((($headers | Select-String -Pattern '^(HTTP/|Content-Type|Content-Disposition|Content-Length)') | ForEach-Object { $_.Line.Trim() }) -join ' | ')"

Write-Host ""
foreach ($url in $urlList) { Write-Host "  $url" -ForegroundColor Green }
Write-Host "  Guía:        http://$HostName/certificado.html  y  /instalar en la aplicación"
Write-Host "  SHA-256 CA:  $sha256"

if ($failures -gt 0) {
    throw "$failures dirección(es) no pasaron la verificación."
}
