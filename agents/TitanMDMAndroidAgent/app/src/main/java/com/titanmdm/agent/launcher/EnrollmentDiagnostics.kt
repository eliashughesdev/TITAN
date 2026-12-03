package com.titanmdm.agent.launcher

import android.content.Context
import com.titanmdm.agent.core.config.ServerEndpointStore
import com.titanmdm.agent.core.storage.AgentIdentityStore
import com.titanmdm.agent.enrollment.auto.PendingEnrollmentStore

/**
 * Estado de inscripción que muestra el Titan Launcher mientras espera su
 * perfil. Antes solo decía "Esperando configuración administrada" y, si la
 * inscripción por QR había fallado (URL inalcanzable, credencial vencida),
 * el operador no tenía forma de saberlo ni de corregirlo.
 */
data class EnrollmentDiagnostics(
    val enrolled: Boolean,
    val server: String?,
    val attempts: Int = 0,
    val lastError: String? = null,
    val failedPermanently: Boolean = false,
) {
    /** Título de la tarjeta. */
    val title: String
        get() = when {
            enrolled -> "Esperando configuración administrada"
            failedPermanently -> "No se pudo inscribir el equipo"
            attempts > 0 -> "Reintentando la inscripción en TitanMDM"
            server != null -> "Inscribiendo el equipo en TitanMDM"
            else -> "Equipo sin inscribir en TitanMDM"
        }

    /** Explicación para el operador. */
    val detail: String
        get() = when {
            enrolled ->
                "El equipo está inscrito. El perfil de Titan Launcher llega en la próxima sincronización " +
                    "después de asignarlo en la consola (Titan Launcher › Despliegues)."
            failedPermanently ->
                "El servidor rechazó la credencial de inscripción (vencida, revocada o ya usada). " +
                    "Genere una credencial nueva en la consola e inscriba el equipo con el botón de abajo; no hace falta restablecer de fábrica."
            attempts > 0 ->
                "No se pudo contactar al servidor. Verifique la red Wi-Fi y que la URL del servidor sea alcanzable desde el equipo " +
                    "(por ejemplo http://172.21.20.14:8020, no localhost ni titanmdm.local)."
            server != null -> "Registrando el equipo en el servidor…"
            else -> "Inscriba el equipo con la credencial de la consola (escáner o manual)."
        }

    /** El operador debe poder abrir la inscripción manual. */
    val canEnrollManually: Boolean
        get() = !enrolled

    companion object {
        suspend fun of(context: Context): EnrollmentDiagnostics {
            val app = context.applicationContext
            ServerEndpointStore.init(app)

            val enrolled = try {
                AgentIdentityStore(app).isEnrolled()
            } catch (_: Exception) {
                false
            }
            val pending = runCatching { PendingEnrollmentStore(app).get() }.getOrNull()

            return EnrollmentDiagnostics(
                enrolled = enrolled,
                server = pending?.serverUrl ?: ServerEndpointStore.current(),
                attempts = pending?.attempts ?: 0,
                lastError = pending?.lastError,
                failedPermanently = pending?.failedPermanently == true,
            )
        }
    }
}
