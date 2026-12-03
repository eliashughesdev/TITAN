# Informe de Mejora y Optimización — TitanMDM On‑Premise

| Campo | Valor |
|---|---|
| **Producto** | TitanMDM Enterprise (on‑premise) |
| **Fecha** | 2026‑12‑03 |
| **Tipo** | Auditoría técnica de solo lectura + plan de mejora |
| **Alcance** | Backend .NET, frontend React, agentes Windows, integración Python/Ponches, despliegue IIS, CI y repositorio |
| **Estado del repositorio** | Revisado sin modificar código ni datos |

> **Modo de esta revisión:** análisis estático de código, configuración, migraciones, workflows y métricas del repositorio. No se ejecutó build, pruebas ni escaneo de vulnerabilidades en red; donde aplica se indica el comando recomendado.

---

## 0. Restricciones obligatorias para toda corrección

Toda mejora derivada de este informe debe aplicarse bajo estas reglas. **Ninguna corrección puede romper funcionalidad existente ni alterar/eliminar registros de la base de datos.**

### 0.1 No romper funcionalidad actual

1. **Cambios aditivos primero.** Añadir endpoints, campos, parámetros y políticas antes de modificar o retirar los existentes.
2. **Compatibilidad de contratos.** No cambiar la forma de las respuestas existentes sin versionado o periodo de coexistencia. Los DTO y rutas actuales se conservan.
3. **Feature flags.** Toda funcionalidad nueva o cambio de comportamiento debe poder activarse/desactivarse por configuración (`appsettings` o variable de entorno) sin recompilar.
4. **Cobertura antes del cambio.** Añadir pruebas que capturen el comportamiento actual (caracterización) antes de refactorizar; las 440 pruebas existentes deben seguir en verde.
5. **Despliegue progresivo.** Validar en staging y en un piloto (TIC / 5–10 endpoints / una localidad) antes de producción.
6. **Rollback preparado.** Cada cambio debe tener plan de reversa: binario anterior, configuración anterior y migración reversible cuando aplique.
7. **Sin cambios silenciosos de UI.** No eliminar rutas, botones ni módulos; los cambios visuales deben preservar navegación y permisos.

### 0.2 No afectar registros de la base de datos

1. **Migraciones solo aditivas (expand‑contract).** Añadir tablas/columnas/índices; nunca eliminar o renombrar columnas con datos en el mismo release. El retiro (contract) va en un release posterior.
2. **Prohibido `DROP`/`TRUNCATE`/`DELETE` masivo** en scripts de mejora. Cualquier limpieza de datos requiere script separado, aprobación y backup previo.
3. **Backup verificado antes de migrar.** Full backup + prueba de restore en ambiente aislado antes de tocar producción.
4. **Migraciones fuera del arranque en producción.** `AutoMigrate=false` y `SeedOnStartup=false`; ejecutar migraciones como paso controlado del despliegue.
5. **Transaccional e idempotente.** Cada migración debe poder ejecutarse dos veces sin efectos duplicados ni pérdida de datos.
6. **Sin bloqueos largos.** Crear índices con `ONLINE=ON` cuando la edición de SQL Server lo permita; evitar locks de tabla prolongados.
7. **Respetar datos existentes.** Nuevas columnas nullable o con `DEFAULT`; backfill por lotes; nunca sobrescribir datos de negocio.
8. **Soft‑delete, no borrado físico.** Mantener el patrón actual; no introducir borrados físicos en datos históricos (auditoría, tickets, ubicaciones, correos).
9. **Prueba de upgrade N‑1 → N** y de restore, documentada, antes de cada release.
10. **Trazabilidad.** Registrar en el release qué migraciones se aplican, duración, resultado y evidencia de backup.

> **Regla de oro:** si un cambio no puede aplicarse sin downtime, sin pérdida de datos o sin romper un contrato existente, se divide en fases y se aplica con expand‑contract.

---

## 1. Resumen ejecutivo

TitanMDM es un sistema grande y maduro: **~239k líneas C#, ~161k líneas TS/TSX, ~14k líneas Python**, 72 controladores, 52 migraciones EF Core, 440 pruebas, RBAC con scopes, agentes Windows, Android Enterprise, Helpdesk, Ponches y un asistente IA. La base arquitectónica (monolito modular en capas, EF Core, JWT, SignalR, PWA, lazy loading) es sólida.

El mayor valor no está en reescribir, sino en **cerrar brechas de seguridad operativa, endurecer el ciclo de vida (migraciones/backup/observabilidad) y reducir deuda de mantenibilidad** (controladores/servicios "Dios", capa de datos inconsistente en frontend, dependencias Python sin lock).

**Veredicto:** funcionalmente listo, pero con brechas P0/P1 que deben resolverse antes de exponerlo como servicio administrativo privilegiado en producción multi‑localidad.

### 1.1 Métricas objetivas

| Dimensión | Valor |
|---|---|
| Archivos C# (sin `obj/bin`) | 633 |
| Líneas C# | ~238.749 |
| Archivos TS/TSX (sin `node_modules`) | 468 |
| Líneas TS/TSX | ~161.394 |
| Python (Ponches) | ~14.065 líneas, 156 archivos |
| Agentes Windows | 67 archivos C# |
| Controladores API | 72 |
| Migraciones EF Core | 52 (desde 2026‑09‑17) |
| Pruebas `[Fact]/[Theory]` | 440 |
| Configuraciones EF (`Configurations/`) | 63 |
| `AsNoTracking` | 609 usos |
| `CancellationToken` | 1.181 usos |
| `Nullable`/`ImplicitUsings` | habilitados en todos los proyectos |
| Workflows CI | backend, frontend, ponches, CodeQL, SBOM, Dependabot |

---

## 2. Fortalezas (lo que ya está bien)

- **Arquitectura en capas** limpia: `Domain → Application → Infrastructure → Api`.
- **RBAC real** con permisos atómicos, scopes por sitio/organización y filtros de autorización.
- **JWT con rotación de refresh tokens** y detección de reutilización parcial (`AuthenticationService.cs`).
- **Autenticación de dispositivos** por cabeceras `X-Titan-Device-Id`/`X-Titan-Device-Secret` (no anónima).
- **Secretos externalizados** vía variables de entorno del servicio (`titanmdm.secrets.example.json`); no hay claves reales versionadas.
- **Data Protection** persistida en disco (`Program.cs:83-108`).
- **EF Core** con reintentos (`EnableRetryOnFailure`), transacciones envueltas en `ExecutionStrategy`, `AsNoTracking` extendido.
- **Frontend** con `React.lazy` (75 imports), `Suspense`, `react-query` y PWA.
- **Salud** `/live`, `/ready`, `/api/health` y supervisión del proceso Python.
- **Supply chain**: Dependabot, CodeQL, SBOM, `.gitignore` maduro.
- **Instaladores y despliegue** PowerShell/IIS documentados.
- **440 pruebas** unitarias/integración.

---

## 3. Hallazgos priorizados

### P0 — Críticos (bloquean producción segura)

| # | Hallazgo | Evidencia | Impacto | Corrección segura |
|---|---|---|---|---|
| 1 | ✅ **Sin rate limiting ni bloqueo de cuenta en login** | `AddRateLimiter`/`UseRateLimiter` = 0; `AuthenticationService.LoginAsync` no registra intentos fallidos | Fuerza bruta / credential stuffing contra `/api/auth/login` | Añadir `AddRateLimiter` (fixed/sliding window por IP+usuario) + lockout exponencial + auditoría de fallos. **Sin tocar el flujo de login exitoso ni los usuarios existentes**; solo se añade contador y política. |
| 2 | ✅ (mitigado) **Migración y seed automáticos en producción** | `appsettings.Production.json`: `AutoMigrate=true`, `SeedOnStartup=true` | Migraciones en arranque, riesgo multi‑instancia, seed accidental | Poner `AutoMigrate=false` y `SeedOnStartup=false` en producción; ejecutar migraciones como paso explícito del despliegue con backup previo. **No cambia el esquema ni los datos**; solo el momento de aplicación. |
| 3 | ✅ **Dependencia `xlsx@0.18.5` vulnerable** | `package.json` | Prototype pollution / ReDoS conocidos (CVE‑2023‑30533, CVE‑2024‑22363) | Actualizar/eliminar `xlsx`; ya existe `exceljs`. **Validar exportaciones existentes** (misma salida) antes de retirar la librería. |
| 4 | ✅ (fase 1) **Tokens JWT en `sessionStorage` sin CSP** | `auth/tokenStorage.ts`; `Content-Security-Policy` = 0 | Robo de token vía XSS | Cookies `HttpOnly`+`SameSite`+CSRF **o** CSP estricta con nonces. **Fase 1:** añadir CSP (no rompe login). **Fase 2:** migrar almacenamiento con coexistencia temporal. |

### P1 — Alto (deuda relevante / riesgo operativo)

| # | Hallazgo | Evidencia | Corrección segura |
|---|---|---|---|
| 5 | ✅ **Sin manejo global de excepciones / ProblemDetails** | `UseExceptionHandler`=0, `AddProblemDetails`=0 | Middleware de errores + `ProblemDetails` + `correlationId`. **Mantener el formato actual** para endpoints que ya lo consumen; aplicar solo a errores no controlados. |
| 6 | ✅ **Sync‑over‑async** en controlador | `InventoryController.cs:1256` (`ReadToEndAsync().Result`) | Convertir a `await` con `CancellationToken`. **Mismo comportamiento funcional**, sin deadlock. |
| 7 | ✅ **Sin `ErrorBoundary` en React** | 0 usos; `App.tsx` | Añadir boundary global y por ruta que muestre fallback y permita reintentar. **No altera rutas ni datos**. |
| 8 | ✅ **CI de frontend no ejecuta tests** | `frontend-ci.yml` solo lint+build | Añadir `npm test` + umbral de cobertura. **No cambia código de producción**. |
| 9 | ✅ **Backend CI sin umbral de cobertura ni escaneo de vulnerabilidades** | `backend-ci.yml` | `dotnet test --collect` + `dotnet list package --vulnerable`. Solo pipeline. |
| 10 | ✅ **Python sin lock de dependencias y con 1 test** | `requirements.txt` con rangos `>=`; 1 `test_*.py` para 14k LOC | `pip-compile`/`uv.lock` + `pip-audit` + suite real. **Fijar versiones actuales**, no actualizar a ciegas. |
| 11 | ✅ (parcial) **Sin backup/restore ni DR automatizados** | No hay scripts de backup en repo | Scripts SQL full/diff/log + restore probado. **Solo lectura/creación de backups**, nunca borrado. |
| 12 | **Sin observabilidad estructurada** | Sin OpenTelemetry, sin `/metrics`, sin correlation IDs globales | OTel + logs estructurados + métricas. **Aditivo**, no altera respuestas. |
| 13 | **Sin tokens de concurrencia** | `RowVersion`/`IsRowVersion` = 0 | Añadir `rowversion` en tickets, dispositivos, activos (lost updates). **Columna aditiva nullable**, sin cambios en datos existentes. |
| 14 | **Controladores/servicios "Dios"** | `PonchesController` 50 KB, `InventoryController` 49 KB, `InventoryService` 59 KB, varios Helpdesk 40 KB+ | Extraer casos de uso/servicios con pruebas de caracterización. **Refactor sin cambio de contrato**. |
| 15 | **Lógica de desactivación de workers frágil** | `Program.cs:459-478` filtra por namespace `"TitanMDM"` | Usar flag explícito por worker. **Mismo comportamiento por defecto**. |

### P2 — Medio (rendimiento, mantenibilidad, higiene)

| # | Hallazgo | Evidencia | Corrección segura |
|---|---|---|---|
| 16 | 52 migraciones sin baseline consolidado | `Migrations/` | Baseline + migraciones nuevas. **No reescribir el historial en producción**; consolidar solo para instalaciones nuevas con script validado. |
| 17 | GUID aleatorios como PK | `Guid.NewGuid` 118 usos | `Guid.CreateVersion7()` o `NEWSEQUENTIALID()` para **tablas nuevas**; no migrar PKs existentes. |
| 18 | Sin filtros globales de soft‑delete | `HasQueryFilter`=0 | Filtro global o repositorio que garantice exclusión. **Validar que no oculte datos legítimos**. |
| 19 | Paginación no uniforme | 95 `Skip/Take` | Estandarizar paginación + proyección a DTO. **Parámetros opcionales** para no romper consumidores. |
| 20 | Caché solo para Ponches | `IMemoryCache` solo en `PonchesQueryCache` | Cachear dashboard/catálogos con invalidación. **TTL corto y flag de desactivación**. |
| 21 | Capa de datos frontend inconsistente | 27 archivos importan `axios` directo; `react-query` solo 22 usos | Migrar gradualmente a `apiClient` + hooks. **Mantener funciones actuales** durante la transición. |
| 22 | ✅ Librerías de hoja de cálculo duplicadas | `xlsx` (415 KB) + `exceljs` (908 KB) | Elegir una. **Comparar salida de exportaciones** antes de retirar. |
| 23 | Binario de 14 MB versionado | `deploy/app-debug.apk` | Mover a artefactos/release. **No afecta runtime**; solo higiene del repo. |
| 24 | ✅ (parcial) Sin `.editorconfig`/analyzers/`TreatWarningsAsErrors` | Ausente | `Directory.Build.props` + analyzers. **Adoptar por proyecto**, empezando por warnings no bloqueantes. |
| 25 | ✅ Sin `global.json` (SDK no fijado) | Ausente | Fijar versión .NET. Solo build. |
| 26 | Health solo verifica SQL | `Program.cs:634-780` | Health checks de Python, storage, SignalR, latencia SQL. **Aditivo** a endpoints actuales. |
| 27 | Sin backplane de SignalR / lock distribuido | Instancia única por flag | Abstraer backplane y coordinación de workers. **Mantener modo actual por defecto**. |
| 28 | CORS con `AllowAnyHeader/AllowAnyMethod` | `Program.cs:309-315` | Restringir a lo necesario. **Probar preflight** antes de aplicar. |
| 29 | ✅ Claves Data Protection sin cifrar en reposo | `PersistKeysToFileSystem` | `ProtectKeysWithDpapi`/certificado. **Rotación planificada** para no invalidar sesiones. |
| 30 | ✅ (parcial) Auth de dispositivo sin límite de intentos | Controladores `Device*` | Rate limit + rotación de secreto. **No invalidar secretos activos**. |

### P3 — Bajo (estética / nice‑to‑have)

- ✅ Documentos de auditoría en raíz (`auditoria.md`, `auditoria_titanmdm.md`, `planificacion.md`) → mover a `docs/`.
- Strings en español hardcodeados; sin i18n.
- Componentes de página muy grandes (`InventoryScreens.tsx` 93 KB, `PolicyEditorPage.tsx` 83 KB).
- CSS monolítico (222 KB) sin división por ruta.
- Sin auditoría de accesibilidad (WCAG) ni pruebas visuales.
- `.env` de Ponches presente en carpeta (no versionado): confirmar que nunca estuvo en historial y rotar si aplica.

---

## 4. Oportunidades por dominio

### 4.1 Backend / API
- ✅ Middleware único de errores + `ProblemDetails` + `correlationId` en logs y respuestas.
- ✅ (parcial: auth e inscripción) `AddRateLimiter` con políticas: `auth`, `device`, `reports`, `remote`.
- `AddHealthChecks()` con tags `live`/`ready` y checks de dependencias.
- `RequestTimeouts`, `MaxRequestBodySize` y límites de subida explícitos.
- Proyecciones `Select(...)` a DTO en listados para evitar traer entidades completas.
- `AsSplitQuery` donde haya colecciones incluidas.
- `IDbContextFactory` en workers para evitar ciclos de vida scoped problemáticos.
- Consolidar envoltorio de respuesta (`ApiResponse<T>`/ProblemDetails) — hoy conviven `Ok(...)` (196) y `ActionResult<T>` (7).
- Documentar y limitar los 4 controladores que validan por cabecera de dispositivo.

### 4.2 Persistencia / SQL Server
- Baseline de migraciones y migración fuera del arranque.
- Índices: revisar DMV `sys.dm_db_missing_index_*` y planes reales.
- `rowversion` para concurrencia optimista (aditivo).
- GUID secuenciales para tablas nuevas.
- Filtro global de soft‑delete con validación.
- Revisar precisión decimal (solo 4 `HasPrecision`).
- Estrategia de retención/archivado para `AuditEvents`, `DeviceLocations`, `GeofenceEvents`, `HelpdeskEmailMessages` (archivar, no borrar).

### 4.3 Frontend
- ✅ `ErrorBoundary` global + por módulo.
- Unificar en `apiClient` + `react-query`.
- ✅ (CSP; cookies pendientes) Tokens en cookies `HttpOnly` o CSP estricta.
- ✅ Eliminar `xlsx` (mantener `exceljs`) validando salidas.
- Route‑level CSS y análisis de bundle.
- ✅ (parcial: tests sí, accesibilidad no) Tests en CI y pruebas de accesibilidad.
- Dividir páginas >40 KB en subcomponentes/hooks.

### 4.4 Agentes Windows
- Verificar **firma de código** de EXE/MSI y self‑update con hash/firma.
- Confirmar cola offline, backoff y `command acknowledgement`.
- Mantener `IHttpClientFactory`; revisar el único `new HttpClient()`.
- Añadir telemetría/diagnóstico y límites de recursos en RemoteHost.

### 4.5 Python / Ponches
- ✅ Lock de dependencias (`uv`/`pip-tools`) y separar dependencias de test/build del runtime.
- ✅ `pip-audit` en CI.
- Ampliar tests (hoy 1 archivo) para sincronización, BioTime y exportaciones.
- Health real de BioTime/relojes y timeouts explícitos.
- Servicio con identidad propia y límites.

### 4.6 Despliegue / Operaciones
- ✅ (parcial: falta programar y probar restore) Backup/restore SQL + storage + certificados, con prueba de restore.
- Staging equivalente y checklist pre‑go‑live automatizado.
- ✅ (parcial: falta HSTS) Endurecer IIS (CSP, `X-Frame-Options`, `Referrer-Policy`, `Permissions-Policy`, HSTS) y verificar emisión real.
- `ForwardedHeaders` con proxies conocidos si hay balanceador.
- Instaladores idempotentes con rollback probado.

### 4.7 Calidad / CI / Repositorio
- `Directory.Build.props` + `Directory.Packages.props` (versiones centralizadas).
- ✅ (parcial: solo .editorconfig) `.editorconfig`, analyzers, `dotnet format` y warnings‑as‑errors progresivos.
- ✅ `global.json` para fijar SDK .NET 10.
- ✅ (parcial: falta E2E) CI: cobertura, `dotnet list package --vulnerable`, `npm audit`, `pip-audit`, E2E Playwright.
- Sacar binarios (`.apk`) del repo y usar almacenamiento de artefactos.
- ✅ Mover auditorías sueltas a `docs/`.

---

## 5. Quick wins (bajo esfuerzo, alto impacto)

1. ✅ (login e inscripción) `AddRateLimiter` en login y endpoints de dispositivo.
2. ✅ `UseExceptionHandler` + `ProblemDetails` + `correlationId`.
3. ✅ Reemplazar el `.Result` de `InventoryController.cs:1256` por `await`.
4. ✅ Añadir `ErrorBoundary` en `main.tsx`/`App.tsx`.
5. ✅ Añadir `npm test` y `dotnet test --collect` con umbral al CI.
6. ✅ Actualizar/eliminar `xlsx@0.18.5`.
7. ✅ (mitigado con backup previo) `AutoMigrate=false` y `SeedOnStartup=false` en producción.
8. Mover `deploy/app-debug.apk` fuera del repositorio.
9. ✅ Añadir `global.json` y `.editorconfig`.
10. ✅ (falta HSTS) Cabeceras de seguridad (CSP base, `X-Frame-Options`, `Referrer-Policy`, `Permissions-Policy`).

---

## 6. Roadmap sugerido

| Horizonte | Objetivo | Acciones |
|---|---|---|
| **0–30 días** | Cerrar riesgo P0/P1 | Rate limiting, lockout, ProblemDetails, ErrorBoundary, `.Result`, xlsx, migraciones fuera de arranque, tests en CI |
| **30–90 días** | Endurecer operación | Backup/restore probado, health checks completos, OTel/logs estructurados, rowversion, baseline de migraciones, lock de Python |
| **90–180 días** | Escalar y mantener | Reducir controladores "Dios", unificar capa de datos frontend, índices/caché, staging + E2E, firma de binarios, i18n/accesibilidad |

Cada fase debe respetar la sección 0 (no romper funcionalidad, no afectar datos) y cerrar con evidencia de pruebas y restore.

---

## 7. Riesgo de no actuar

- **Seguridad:** fuerza bruta sin freno, robo de sesión por XSS, dependencia vulnerable y errores 500 con trazas.
- **Operación:** migraciones/seed automáticos pueden corromper o bloquear un despliegue multi‑instancia; sin backup probado, un incidente es irrecuperable en el RTO esperado.
- **Mantenibilidad:** controladores de 50 KB y capa de datos frontend mixta encarecen cada cambio y aumentan regresiones.
- **Escalabilidad:** sin backplane/locks distribuidos, el crecimiento a 9 localidades depende de una sola instancia.

---

## 8. Definition of Done para cada corrección

Una mejora se considera terminada solo si cumple:

- [ ] Comportamiento actual cubierto por prueba de caracterización.
- [ ] Suite completa (unitarias + integración) en verde.
- [ ] Cambio compatible: sin retirar rutas, campos ni permisos existentes.
- [ ] Migración (si aplica) aditiva, idempotente y probada en copia de la base.
- [ ] Backup + restore verificado antes del despliegue.
- [ ] Plan de rollback documentado y probado.
- [ ] Feature flag o configuración para desactivar el cambio sin recompilar.
- [ ] Validado en staging y en piloto antes de producción.
- [ ] Sin pérdida ni alteración de registros existentes.
- [ ] Documentación y evidencia de release actualizadas.

---

## 9. Comandos de verificación sugeridos (solo lectura)

```powershell
# Backend
dotnet build TitanMDM.slnx --configuration Release
dotnet test tests/TitanMDM.UnitTests/TitanMDM.UnitTests.csproj
dotnet test tests/TitanMDM.IntegrationTests/TitanMDM.IntegrationTests.csproj
dotnet list TitanMDM.slnx package --vulnerable --include-transitive

# Frontend
npm ci
npm run lint
npm test
npm run build
npm audit

# Python
pip install -r integrations/ponches/backend/requirements.txt
pip-audit
python -m pytest integrations/ponches/backend/tests -q
```

---

*Informe generado en modo solo lectura. El estado de las correcciones aplicadas está en la sección 10.*

---

## 10. Estado de aplicación (2026‑12‑03)

Aplicado bajo la sección 0: sin cambios de esquema ni de registros, con flags de configuración y pruebas nuevas por cada corrección. Verificación final: backend 571 pruebas (298 unitarias + 260 integración + 13 RemoteHost), frontend 263, Python 17 y script de backup 18; todas en verde.

| # | Hallazgo | Estado | Corrección | Desactivar sin recompilar | Pruebas |
|---|---|---|---|---|---|
| 1 | Rate limiting y bloqueo de login | ✅ | Límite por IP en login, intercambio Entra y validación/registro de inscripción; bloqueo progresivo por cuenta en memoria (5 fallos → 1 min, se duplica hasta 15 min). No escribe en la BD | `Security:RateLimiting:Enabled`, `Security:LoginLockout:Enabled` | `LoginLockoutTests`, `HardeningPipelineTests` |
| 2 | Migraciones en el arranque | ✅ (mitigado) | Se mantiene `AutoMigrate=true` (no hay paso de migración en los instaladores; apagarlo rompería el próximo despliegue). Se añade un backup `COPY_ONLY` + `CHECKSUM` automático antes de aplicar migraciones pendientes | `Database:BackupBeforeMigrate`, `Database:RequireBackupBeforeMigrate` | `PreMigrationBackupTests` |
| 3 | `xlsx@0.18.5` vulnerable | ✅ | Retirada; las 3 exportaciones usan ExcelJS a través de `utils/spreadsheetExport.ts` con el mismo contenido | — | `spreadsheetExport.test.ts`, prueba de humo en Chrome |
| 4 | CSP (fase 1) | ✅ | CSP en el build (`<meta>`) y en `web.config` (cabecera + `frame-ancestors`). Sin `unsafe-inline`/`unsafe-eval` en scripts. Prueba en Chrome headless: 0 violaciones | `TITAN_CSP=off` al compilar; comentar la cabecera en `web.config` | `csp.config.test.ts` |
| 5 | Manejo global de errores | ✅ | `ProblemDetails` 500 sin trazas internas, `correlationId` en cuerpo, cabecera `X-Correlation-Id` y logs. Errores ya controlados conservan su formato | `Security:ExceptionHandler:Enabled` | `HardeningPipelineTests` |
| 6 | `.Result` en `InventoryController` | ✅ | Lectura asíncrona con `CancellationToken`, mismos bytes enviados | — | `InventoryRequestBodyTests` |
| 7 | `ErrorBoundary` | ✅ | Global y por ruta (el menú sigue visible); detecta chunks obsoletos tras un despliegue | — | `ErrorBoundary.test.tsx` |
| 8 | CI frontend sin tests | ✅ | `npm test` antes del lint; `npm audit` informativo | — | — |
| 9 | CI backend sin cobertura ni escaneo | ✅ | Cobertura (artefacto), NuGet vulnerables (bloqueante; hoy 0), pruebas del script de backup | — | — |
| 10 | Python sin lock | ✅ | `requirements.lock.txt` con las versiones exactas de producción; CI en Python 3.14 con el lock; `pip-audit` informativo | — | `test_requirements_lock.py` |
| 11 | Backup/restore | ✅ (parcial) | `deploy/Backup-TitanMDM.ps1`: full `COPY_ONLY`/diff/log + `RESTORE VERIFYONLY`; nunca borra ni restaura. Falta programarlo y probar un restore en un entorno aislado | — | `tests/scripts/Backup-TitanMDM.Tests.ps1` |
| 22 | Dos librerías de hoja de cálculo | ✅ | Queda solo ExcelJS (resuelto junto con #3) | — | `spreadsheetExport.test.ts` |
| 24 | `.editorconfig` | ✅ | Convenciones básicas, sin severidades de analizadores | — | — |
| 25 | `global.json` | ✅ | SDK .NET 10 (`rollForward: latestFeature`) | — | — |
| 29 | Claves de Data Protection en claro | ✅ | Las claves nuevas se cifran con DPAPI (ámbito máquina); las existentes se siguen leyendo, así que no se invalidan sesiones | `DataProtection:ProtectKeysWithDpapi` | `DataProtectionDpapiCompatibilityTests` |
| 30 | Límite de intentos en dispositivos | ✅ (parcial) | Limitado solo en inscripción anónima. Heartbeat/comandos no, porque muchos equipos comparten IP (NAT) | `Security:RateLimiting:Enabled` | `LoginLockoutTests` |
| P3 | Auditorías en la raíz | ✅ | Movidas a `docs/auditorias/` | — | — |
| — | Cabeceras de seguridad en el API | ✅ | `nosniff`, `X-Frame-Options`, `Referrer-Policy` también detrás de `vite preview` | `Security:Headers:Enabled` | `HardeningPipelineTests` |

**Pendiente (requiere decisión, migración de esquema o refactor mayor):** 12 OpenTelemetry, 13 `rowversion` (cambio de esquema), 14 controladores grandes, 15 flag por worker, 16–20 (baseline de migraciones, GUID secuenciales, filtros de soft‑delete, paginación, caché), 21 capa de datos del frontend, 23 APK versionado (lo usa el aprovisionamiento), 26–28 (health checks, backplane, CORS), migrar tokens a cookies `HttpOnly` (fase 2 de #4).

**Hallazgos nuevos durante la aplicación:**

- `InventoryController` reenvía el cuerpo convirtiendo cada carácter a un byte (Latin‑1): un carácter fuera de Latin‑1 (p. ej. `€`, comillas tipográficas) se trunca. Se conservó para no cambiar lo que recibe Inventario Edge; conviene confirmar la codificación que espera ese servicio y enviar UTF‑8.
- `npm audit --omit=dev`: `react-router` 7.18.4 (CVE de SSR, no aplica a SPA), `ws`/`follow-redirects` (solo Node). Hay parches compatibles, pero el npm del servidor bloquea descargas remotas (`EALLOWREMOTE`); actualizar desde un equipo con acceso al registro.
- `python-jose 3.3.0` (CVE‑2024‑33663/33664): no aplica, porque `jwt.decode` fija `HS256` y no se usa JWE. Aun así conviene migrar a `PyJWT`.
- `npm run lint` ya fallaba antes de estos cambios (errores existentes en `ReportsPage`, `WindowsModuleCompletion` y `AdvancedReports`); no se añadieron errores nuevos.
- Los tests de Vitest fallan en Windows si la terminal abre el proyecto como `c:\` en minúscula (Vitest se carga dos veces). Ejecutar desde `C:\`.
