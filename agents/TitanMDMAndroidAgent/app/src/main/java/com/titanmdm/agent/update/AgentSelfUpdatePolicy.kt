package com.titanmdm.agent.update

/** Reglas puras de la actualización remota (OTA) del agente. */
object AgentSelfUpdatePolicy {

    /** Frecuencia de consulta al servidor. */
    const val CHECK_INTERVAL_MS = 15 * 60 * 1000L

    /** Espera antes de reintentar una versión cuya instalación falló. */
    const val FAILED_RETRY_MS = 6 * 60 * 60 * 1000L

    fun shouldCheck(lastCheckAt: Long?, now: Long, force: Boolean): Boolean =
        force ||
            lastCheckAt == null ||
            now < lastCheckAt ||
            now - lastCheckAt >= CHECK_INTERVAL_MS

    fun shouldInstall(
        ownPackage: String,
        installedVersion: Long,
        offeredPackage: String,
        offeredVersion: Long,
        lastFailedVersion: Long?,
        lastFailedAt: Long?,
        now: Long
    ): Boolean {
        if (offeredPackage != ownPackage || offeredVersion <= installedVersion) return false
        val recentlyFailed = lastFailedVersion == offeredVersion &&
            lastFailedAt != null &&
            now >= lastFailedAt &&
            now - lastFailedAt < FAILED_RETRY_MS
        return !recentlyFailed
    }
}
