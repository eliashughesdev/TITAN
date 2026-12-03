# TitanMDM: despliegue en Windows Server + IIS

## Arquitectura

```
Navegador / Agentes ──HTTPS──► IIS (sitio TitanMDM)
                                 ├─ /            → web\ (build Vite, SPA)
                                 ├─ /api/*       → ARR proxy → 127.0.0.1:8020
                                 └─ /hubs/*      → ARR proxy (WebSockets) → 127.0.0.1:8020
                                                     │
                       Servicio Windows TitanMDMService (Kestrel, .NET 10)
                                                     │
                                SQL Server (TitanMdmDatabase / ItamDatabase)
                       Python Ponches/Fiorella (uvicorn 127.0.0.1:8127), proceso hijo
                       supervisado por TitanMDMService (PythonServiceSupervisor)
```

El API escucha solo en loopback. IIS es el único punto de entrada público y se encarga del TLS, la compresión y las cabeceras de seguridad. Si los agentes ya instalados apuntan a `http://servidor:8020`, instale con `-ApiBindAddress 0.0.0.0 -OpenApiFirewallPort` o reconfigúrelos con la URL pública de IIS.

## Prerrequisitos del servidor

| Componente | Notas |
|---|---|
| IIS con Static Content, HTTP Errors, Static Compression y **WebSocket Protocol** | El instalador agrega las características que falten |
| **URL Rewrite 2.1** | https://www.iis.net/downloads/microsoft/url-rewrite |
| **Application Request Routing 3.0** | El instalador habilita el proxy a nivel servidor |
| ASP.NET Core Runtime 10 (Hosting Bundle) | No hace falta si publica con `-SelfContained` |
| Python 3.11+ (para todos los usuarios) | El instalador crea `InstallRoot\ponches\.venv` e instala `requirements.txt` |
| NSSM (opcional) | Solo con `-PonchesMode Nssm` (modo anterior) |

> **¿Por qué no alojar el API dentro del Application Pool?** Un pool se recicla y se detiene por inactividad: cortaría las conexiones SignalR de los agentes y de los chats de Fiorella y Titan, los servicios en segundo plano y el proceso de Python. Por eso el API corre como servicio de Windows e IIS solo hace de proxy (`web.config` del frontend, con WebSockets para `/hubs`).

## Atajo: todo en un paso

```powershell
# Solo paquete
.\deploy\Deploy-To-IIS.ps1 -OutputDir C:\Releases\TitanMDM-1.0.4

# Paquete + instalación + verificación de permisos (como Administrador, en el servidor)
.\deploy\Deploy-To-IIS.ps1 -Install -HostName titanmdm.empresa.local `
    -CertificateThumbprint <huella> -SecretsFile C:\TitanMDM-Secrets\titanmdm.secrets.json
```

## Solo servicio de Windows (sin IIS)

`deploy\Install-WindowsService.ps1` instala el API como **TitanMDMService**: toma el binario Release (el `api\` del paquete o `dotnet publish -c Release` desde el repositorio), lo copia a `%ProgramFiles%\TitanMDMpi`, prepara Python en `%ProgramFiles%\TitanMDM\ponches` y registra el servicio con `sc.exe`:

- Inicio **automático** con Windows (`-StartupType AutomaticDelayed` para retrasarlo).
- Recuperación: reinicio a los 5 s, 15 s y 60 s, con el contador a cero cada 24 h, también si el proceso termina con error.
- Cuenta virtual `NT SERVICE\TitanMDMService` con permisos mínimos.
- Al arrancar el servicio, el API lanza Python. Si Python cae, lo reinicia, y al detener el servicio lo termina sin dejar huérfanos.

```powershell
.\deploy\Install-WindowsService.ps1 -ValidateOnly                       # comprueba sin cambiar nada
.\deploy\Install-WindowsService.ps1 -SecretsFile C:\TitanMDM-Secrets	itanmdm.secrets.json -OpenFirewall
.\deploy\Install-WindowsService.ps1 -Uninstall                          # quita el servicio, conserva datos
```

Si existe el servicio de versiones anteriores (`TitanMDM.Api`), ambos instaladores copian sus secretos al nuevo servicio y lo deshabilitan, para que no compitan por el puerto.

## 1. Generar el paquete (en la máquina de build)

```powershell
.\deploy\iis\Publish-TitanMDM.ps1 -OutputDir C:\Releases\TitanMDM-1.0.0
```

El script verifica los tipos del frontend, construye Vite (incluye `public\web.config`) y ejecuta `dotnet publish` (Release, win-x64). Además excluye `appsettings.Development.json` y agrega `appsettings.Production.json`.

## 2. Secretos

Copie `titanmdm.secrets.example.json` **fuera del repositorio**, por ejemplo a `C:\TitanMDM-Secrets\titanmdm.secrets.json`, y complételo. El instalador guarda esos valores como variables de entorno del servicio, en `HKLM\SYSTEM\CurrentControlSet\Services\TitanMDMService\Environment`, con ACL restringida a SYSTEM y Administradores. Nunca quedan en `appsettings`.

Claves obligatorias: `ConnectionStrings__TitanMdmDatabase`, `Jwt__SigningKey` (al menos 32 caracteres), `Jwt__Issuer` y `Jwt__Audience`.

Asistentes virtuales (cada uno con su propia clave de OpenRouter):

| Clave | Uso |
|---|---|
| `AI__OpenRouter__ApiKey` | **Titan**: asistente técnico del API .NET (MDM, flota, políticas) y clasificación de Helpdesk |
| `AI__Fiorella__OpenRouterApiKey` | **Fiorella**: el API la entrega a Python como `FIORELLA_OPENROUTER_KEY` al lanzarlo |
| `Ponches__IntegrationKey` | Clave compartida API ↔ Python (el supervisor la pasa como `TITAN_PONCHES_INTEGRATION_KEY`) |

Los modelos se fijan en `appsettings.json` (`AI:OpenRouter:AssistantModel` y `AI:Fiorella:Model`). Los modelos `:free` de OpenRouter cambian con el tiempo: si uno deja de responder, cámbielo por otro con soporte de *tools*.

El supervisor no hereda a Python los secretos del API (`ConnectionStrings__*`, `Jwt__*`, `AI__*`, ...): Python solo recibe lo que usa. Las credenciales de BioTime van en `InstallRoot\ponches\.env` (`DB_SERVER`, `DB_NAME`, `DB_AUTH`, ...), que el paquete nunca incluye.

## 3. Instalar o actualizar (en el servidor, como Administrador)

```powershell
.\deploy\Install-TitanMDM.ps1 `
    -PackageDir C:\Releases\TitanMDM-1.0.0 `
    -HostName titanmdm.empresa.local `
    -CertificateThumbprint <huella del certificado en LocalMachine\My> `
    -SecretsFile C:\TitanMDM-Secrets\titanmdm.secrets.json `
    -PythonExe "C:\Program Files\Python312\python.exe"
```

El script es idempotente: vuelva a ejecutarlo con un paquete nuevo para actualizar. Antes de copiar respalda la versión anterior en `InstallRoot\backup\` y conserva los 5 respaldos más recientes. En una actualización `-SecretsFile` es opcional, porque se conservan los valores ya guardados.

### Servicio `TitanMDMService`

- Usa el soporte nativo de .NET (`UseWindowsService`). El content root es la carpeta publicada.
- Inicio automático retrasado. Ante un fallo se reinicia a los 10 s, 30 s y 60 s.
- Corre con la cuenta virtual `NT SERVICE\TitanMDMService`. Para SQL con autenticación integrada:
  - SQL en otro servidor: conceda acceso a la cuenta de equipo `DOMINIO\SERVIDOR$`.
  - SQL local: conceda acceso al login `NT SERVICE\TitanMDMService`.
  - También puede usar `-ServiceCredential` con una gMSA o cuenta de servicio.
- Los logs van al Visor de eventos, en *Aplicación*, con origen `TitanMDM.Api`.
- Si no hay SQL disponible al arrancar, el servicio termina con un mensaje explícito y el SCM lo reintenta.

### Python (Ponches / Fiorella)

- `-PonchesMode Supervised` (por defecto): el código va a `InstallRoot\ponches` y TitanMDMService lo lanza al arrancar. Si Python cae, se reinicia a los 5 s, con espera creciente hasta 60 s si cae al arrancar. Al detener el servicio se termina el proceso. Además, un Job Object de Windows evita procesos huérfanos aunque el API muera de golpe. Si ya hay algo escuchando en el puerto (stack de desarrollo, servicio NSSM), no lanza otra instancia.
- En cada actualización se conservan `.venv`, `.env` y `data\`. Si existía el servicio NSSM `TitanMDM.Ponches`, se detiene y se deshabilita.
- `-PonchesMode Nssm -PonchesDir ... -NssmPath ...`: modo anterior, con servicio separado.
- `-PonchesMode None`: sin Python. Helpdesk, MDM e ITAM siguen funcionando.

### Datos persistentes

Adjuntos de Helpdesk, paquetes de software (APK) y recursos del launcher se guardan en `%ProgramData%\TitanMDM` (`HelpdeskAttachments__StoragePath`, `SoftwarePackages__StoragePath` y `AndroidManagement__LauncherAssetRoot`), no en `api\App_Data`, que el instalador reemplaza en cada versión. Si una instalación anterior tenía datos en `api\App_Data`, se migran una sola vez.

### CORS

En producción el frontend y el API comparten origen gracias al proxy de IIS, así que CORS solo aplica a orígenes externos. El instalador fija `Cors__AllowedOrigins__0` con la URL pública derivada de `-HostName`.

## Verificación

```powershell
Invoke-WebRequest http://127.0.0.1:8020/api/health/ready      # directo
Invoke-WebRequest https://titanmdm.empresa.local/api/health/ready  # vía IIS
Get-Service TitanMDMService
Invoke-WebRequest http://127.0.0.1:8127/        # Python (supervisado por el API)
Get-WinEvent -ProviderName TitanMDM.Api -MaxEvents 50 | Where-Object Message -like "*Python*"
```

## Rollback

```powershell
Stop-Service TitanMDMService
robocopy C:\inetpub\TitanMDM\backup\<fecha>\api C:\inetpub\TitanMDM\api /MIR
robocopy C:\inetpub\TitanMDM\backup\<fecha>\web C:\inetpub\TitanMDM\web /MIR
Start-Service TitanMDMService
```

### Rollback de permisos (RBAC)

La sincronización del catálogo de permisos no borra datos: desactiva los códigos heredados y copia sus asignaciones a `ArchivedRolePermissions`. Para volver al modelo anterior (con el servicio **detenido** y la versión previa del API):

```powershell
sqlcmd -S "$env:COMPUTERNAME\SQLEXPRESS" -E -d TitanMDM -i db\rollback_permission_catalog.sql
```

## Servidor actual de trabajo (`172.21.20.14`)

Sin IIS, el frontend se sirve en `:3020` (`vite preview` de `dist\`, servicio `TitanMDMWeb`) y reenvía `/api` y `/hubs` (WebSockets) al API en `:8020`. El navegador solo habla con su mismo origen, así que el bundle no contiene IPs. Actualización sincronizada de ambos lados (como Administrador):

```powershell
.\deploy\Update-TitanMDM.ps1                              # 172.21.20.14
.\deploy\Update-TitanMDM.ps1 -PublicHost 192.168.2.200    # migración final
```

El script respalda la base (`COPY_ONLY`, verificado), compila el frontend, actualiza `TitanMDMService` con CORS restringido a `http://<host>:3020` y a la URL limpia, reinicia el frontend y verifica `/api/health/ready` directo y vía proxy. El destino del proxy de Vite se cambia con `TITAN_API_TARGET` (por defecto `http://127.0.0.1:8020`).

## URL limpia HTTPS (`https://titanmdm.local`) con CA interna

Un solo comando (PowerShell como Administrador) crea la CA raíz interna, el certificado del sitio (SAN `DNS:titanmdm.local`, `IP:172.21.20.14`), el sitio IIS `TitanMDM-Https` (80 → 443, `/api` y `/hubs` con WebSockets hacia `:8020`, resto hacia `:3020`), la regla de firewall, la entrada del archivo `hosts` local y la guía de instalación del certificado:

```powershell
.\deploy\Setup-TitanMDM-Https.ps1                 # solo HTTPS
.\deploy\Update-TitanMDM.ps1 -SetupHttps          # actualización completa + HTTPS
```

Requiere IIS con **URL Rewrite 2.1** y **ARR 3.0** (ya presentes en `172.21.20.14`). La clave privada de la CA queda **no exportable** en el servidor; solo se publica la parte pública `TitanMDM-RootCA.cer`. El certificado del sitio dura 397 días (límite de iOS/Chrome); volver a ejecutar el script lo renueva cuando faltan menos de 30 días.

**DNS para el resto de la red** (servidor DNS interno / controlador de dominio):

| Etapa | Registro A |
|-------|------------|
| Ahora | `titanmdm.local → 172.21.20.14` |
| Migración final | `titanmdm.local → 192.168.2.200` |

```powershell
Add-DnsServerResourceRecordA -ZoneName "<zona>" -Name "titanmdm" -IPv4Address 172.21.20.14
```

Sin DNS, cada equipo puede agregar `172.21.20.14 titanmdm.local` a su archivo `hosts`. En la migración final:

```powershell
.\deploy\Update-TitanMDM.ps1 -PublicHost 192.168.2.200 -SetupHttps
```

La CA se reutiliza (los dispositivos no tienen que volver a instalarla); solo se emite un certificado nuevo con la IP nueva.

**Certificado en cada dispositivo:** `http://titanmdm.local/certificado.html` (también desde el menú de usuario → *Certificado e instalar app*). La página ofrece la descarga de `TitanMDM-RootCA.cer`, su huella SHA-256 y los pasos para Windows, Android, iOS/iPadOS y macOS. En equipos del dominio conviene distribuirla por GPO (*Entidades de certificación raíz de confianza*).

## PWA (aplicación instalable)

El build incluye `manifest.webmanifest`, íconos (`/icons`, normales y *maskable*) y `sw.js`. El Service Worker nunca intercepta `/api`, `/hubs`, peticiones con `Authorization` ni métodos distintos de GET; solo guarda en caché el shell y los assets con hash. `web.config` desactiva la caché de `sw.js` y del manifest para que cada despliegue llegue a los equipos instalados.

> **Requisito de los navegadores:** el Service Worker y el botón *Instalar* solo existen en contextos seguros (**HTTPS** o `localhost`). Sobre `http://172.21.20.14:3020` la aplicación funciona y es responsive, pero Chrome/Edge no ofrecen instalarla (iOS sí permite *Agregar a pantalla de inicio*). Para instalarla en todos los equipos publique por IIS con un certificado de la CA interna:
>
> ```powershell
> .\deploy\Deploy-To-IIS.ps1 -Install -HostName titanmdm.local -CertificateThumbprint <huella>
> ```
>
> Los equipos deben confiar en la CA interna (GPO). Cuando el navegador ofrece la instalación aparece el botón de descarga en la barra superior de TitanMDM.
