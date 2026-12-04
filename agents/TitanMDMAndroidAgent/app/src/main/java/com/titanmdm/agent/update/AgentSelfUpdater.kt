package com.titanmdm.agent.update

import android.app.admin.DevicePolicyManager
import android.content.Context
import android.util.Log
import com.titanmdm.agent.apps.install.ApkDownloader
import com.titanmdm.agent.apps.install.SilentPackageInstaller
import com.titanmdm.agent.core.network.TitanApiClient
import com.titanmdm.agent.core.storage.AgentIdentityStore
import kotlinx.coroutines.sync.Mutex
import kotlinx.coroutines.sync.withLock

/**
 * Actualización remota (OTA) del propio agente, sin USB/ADB.
 *
 * Cada 15 minutos (en el ciclo de sincronización) pregunta al servidor por
 * la versión más nueva de com.titanmdm.agent publicada en el Catálogo. Si
 * es mayor que la instalada: descarga con la identidad del equipo, valida
 * SHA-256, paquete y versión del archivo, e instala encima en silencio con
 * PackageInstaller (Device Owner). Android solo acepta la actualización si
 * está firmada con el mismo certificado. Al reemplazarse, el sistema
 * reinicia el agente (MY_PACKAGE_REPLACED).
 */
object AgentSelfUpdater {

    private const val TAG = "TitanAgentUpdate"
    private const val PREFS = "titanmdm_agent_update"
    private const val KEY_LAST_CHECK = "last_check_at"
    private const val KEY_FAILED_VERSION = "failed_version"
    private const val KEY_FAILED_AT = "failed_at"
    private const val KEY_LAST_RESULT = "last_result"

    private val mutex = Mutex()

    sealed interface Outcome {
        data object Skipped : Outcome
        data object UpToDate : Outcome
        data class Failed(val code: String, val message: String) : Outcome
        data object Installing : Outcome
    }

    /** Último resultado legible (diagnóstico local). */
    fun lastResult(context: Context): String? =
        prefs(context).getString(KEY_LAST_RESULT, null)

    suspend fun check(context: Context, force: Boolean = false): Outcome = mutex.withLock {
        val app = context.applicationContext
        val prefs = prefs(app)
        val now = System.currentTimeMillis()

        val lastCheck = prefs.getLong(KEY_LAST_CHECK, -1L).takeIf { it >= 0 }
        if (!AgentSelfUpdatePolicy.shouldCheck(lastCheck, now, force)) return Outcome.Skipped

        // Sin Device Owner Android pediría confirmación al operador.
        val deviceOwner = runCatching {
            app.getSystemService(DevicePolicyManager::class.java)
                ?.isDeviceOwnerApp(app.packageName) == true
        }.getOrDefault(false)
        if (!deviceOwner) return Outcome.Skipped

        val identity = AgentIdentityStore(app).get() ?: return Outcome.Skipped
        prefs.edit().putLong(KEY_LAST_CHECK, now).apply()

        val response = runCatching {
            TitanApiClient.service.getAgentUpdate(identity.deviceId, identity.deviceSecret)
        }.getOrElse {
            return record(app, Outcome.Failed("CHECK_ERROR", it.message ?: "Error de red"))
        }
        if (response.code() == 204) return record(app, Outcome.UpToDate)
        if (!response.isSuccessful) {
            return record(app, Outcome.Failed("CHECK_HTTP_${response.code()}", "El servidor respondió HTTP ${response.code()}."))
        }
        val offer = response.body() ?: return record(app, Outcome.UpToDate)

        val installer = SilentPackageInstaller(app)
        val installed = installer.installedVersionCode(app.packageName) ?: 0L
        val failedVersion = prefs.getLong(KEY_FAILED_VERSION, -1L).takeIf { it >= 0 }
        val failedAt = prefs.getLong(KEY_FAILED_AT, -1L).takeIf { it >= 0 }

        if (!AgentSelfUpdatePolicy.shouldInstall(
                app.packageName, installed, offer.packageName, offer.versionCode,
                failedVersion, failedAt, now
            )
        ) {
            return record(app, Outcome.UpToDate)
        }

        Log.i(TAG, "Actualizando agente $installed -> ${offer.versionCode} (${offer.versionName}).")

        val apk = when (val download = ApkDownloader(app).download(
            identity, offer.downloadUrl, offer.sha256, "titanmdm-agent-${offer.versionCode}"
        )) {
            is ApkDownloader.Outcome.Downloaded -> download.file
            is ApkDownloader.Outcome.Failed -> return fail(app, offer.versionCode, download.code, download.message)
        }

        val archive = installer.readArchive(apk)
        if (archive == null ||
            archive.packageName != app.packageName ||
            archive.versionCode != offer.versionCode
        ) {
            apk.delete()
            return fail(app, offer.versionCode, "ARCHIVE_MISMATCH", "El APK descargado no es el agente esperado.")
        }

        // Si la instalación tiene éxito Android detiene este proceso.
        record(app, Outcome.Installing)
        return when (val result = installer.install(apk, app.packageName)) {
            SilentPackageInstaller.Outcome.Installed -> Outcome.Installing
            is SilentPackageInstaller.Outcome.Failed -> {
                apk.delete()
                fail(app, offer.versionCode, result.code, result.message)
            }
        }
    }

    private fun fail(context: Context, version: Long, code: String, message: String): Outcome {
        prefs(context).edit()
            .putLong(KEY_FAILED_VERSION, version)
            .putLong(KEY_FAILED_AT, System.currentTimeMillis())
            .apply()
        Log.w(TAG, "No se pudo actualizar el agente a $version: $code $message")
        return record(context, Outcome.Failed(code, message))
    }

    private fun record(context: Context, outcome: Outcome): Outcome {
        val text = when (outcome) {
            Outcome.Skipped -> return outcome
            Outcome.UpToDate -> "Agente al día"
            Outcome.Installing -> "Instalando actualización del agente"
            is Outcome.Failed -> "Actualización fallida: ${outcome.code}"
        }
        prefs(context).edit().putString(KEY_LAST_RESULT, text).apply()
        return outcome
    }

    private fun prefs(context: Context) =
        context.applicationContext.getSharedPreferences(PREFS, Context.MODE_PRIVATE)
}
