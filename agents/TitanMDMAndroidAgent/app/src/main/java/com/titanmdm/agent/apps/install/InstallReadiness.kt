package com.titanmdm.agent.apps.install

import android.app.admin.DevicePolicyManager
import android.content.Context
import android.provider.Settings

/**
 * ¿Puede este equipo instalar apps del catálogo sin que nadie toque la
 * pantalla?
 *
 * - Device Owner: sí, Android instala en silencio.
 * - Sin Device Owner (inscripción manual, p. ej. CK65 sin cámara): hacen
 *   falta dos ajustes que solo puede conceder una persona, una vez:
 *     1. "Instalar apps desconocidas" para TitanMDM Agent.
 *     2. El servicio de accesibilidad "instalación automática" del agente,
 *        que pulsa "Instalar" solo en las instalaciones que inicia el agente.
 *   Sin el paso 2 la instalación sigue siendo posible, pero el operador
 *   tiene que tocar la notificación "Toca para instalar".
 */
data class InstallReadiness(
    val deviceOwner: Boolean,
    val unknownSourcesAllowed: Boolean,
    val autoConfirmEnabled: Boolean,
) {
    /** Puede instalar (aunque sea pidiendo un toque). */
    val canInstall: Boolean get() = deviceOwner || unknownSourcesAllowed

    /** Instala sin intervención de nadie. */
    val unattended: Boolean get() = deviceOwner || (unknownSourcesAllowed && autoConfirmEnabled)

    /** Pasos pendientes, en el orden en que hay que hacerlos. */
    val missingSteps: List<String>
        get() = when {
            deviceOwner -> emptyList()
            else -> buildList {
                if (!unknownSourcesAllowed) add(STEP_UNKNOWN_SOURCES)
                if (!autoConfirmEnabled) add(STEP_AUTO_CONFIRM)
            }
        }

    /** Código que se reporta a la consola (inventario / resultado de comandos). */
    val mode: String
        get() = when {
            deviceOwner -> "DEVICE_OWNER"
            unattended -> "ACCESSIBILITY"
            unknownSourcesAllowed -> "USER_CONFIRMATION"
            else -> "BLOCKED"
        }

    fun describeMissing(): String =
        if (missingSteps.isEmpty()) "Instalación automática lista."
        else "Falta en el equipo: " + missingSteps.joinToString("; ") + "."

    companion object {
        const val STEP_UNKNOWN_SOURCES =
            "permitir \"Instalar apps desconocidas\" a TitanMDM Agent"
        const val STEP_AUTO_CONFIRM =
            "activar la instalación automática de TitanMDM en Ajustes > Accesibilidad"

        /** Nombre del servicio tal como aparece en ENABLED_ACCESSIBILITY_SERVICES. */
        fun serviceComponent(packageName: String): String =
            "$packageName/${InstallConfirmationService::class.java.name}"

        /**
         * Android guarda los servicios activos como "pkg/clase:pkg2/clase2" y,
         * según la versión, con el nombre corto de la clase (pkg/.Clase).
         */
        fun isServiceEnabled(enabledServices: String?, packageName: String): Boolean {
            if (enabledServices.isNullOrBlank()) return false
            val full = serviceComponent(packageName)
            val short = "$packageName/" +
                InstallConfirmationService::class.java.name.removePrefix(packageName)
            return enabledServices
                .split(':')
                .map { it.trim() }
                .any { it.equals(full, ignoreCase = true) || it.equals(short, ignoreCase = true) }
        }

        fun of(context: Context): InstallReadiness {
            val app = context.applicationContext
            val deviceOwner = runCatching {
                app.getSystemService(DevicePolicyManager::class.java)
                    ?.isDeviceOwnerApp(app.packageName) == true
            }.getOrDefault(false)

            val unknownSources = runCatching {
                app.packageManager.canRequestPackageInstalls()
            }.getOrDefault(false)

            val enabled = runCatching {
                Settings.Secure.getString(
                    app.contentResolver,
                    Settings.Secure.ENABLED_ACCESSIBILITY_SERVICES
                )
            }.getOrNull()

            return InstallReadiness(
                deviceOwner = deviceOwner,
                unknownSourcesAllowed = unknownSources,
                autoConfirmEnabled = isServiceEnabled(enabled, app.packageName),
            )
        }
    }
}
