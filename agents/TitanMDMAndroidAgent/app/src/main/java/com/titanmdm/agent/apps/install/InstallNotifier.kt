package com.titanmdm.agent.apps.install

import android.Manifest
import android.app.NotificationChannel
import android.app.NotificationManager
import android.app.PendingIntent
import android.content.Context
import android.content.Intent
import android.content.pm.PackageManager
import android.net.Uri
import android.os.Build
import android.provider.Settings
import androidx.core.app.NotificationCompat
import androidx.core.content.ContextCompat

/**
 * Avisos al operador cuando una instalación necesita una persona
 * (equipos sin Device Owner): "Toca para instalar" o "Permite que
 * TitanMDM instale apps". Antes la instalación fallaba en silencio.
 */
object InstallNotifier {
    private const val CHANNEL_ID = "titan_app_install"
    private const val SOURCES_NOTIFICATION_ID = 41_000

    fun showConfirm(context: Context, packageName: String, confirm: Intent) {
        val app = context.applicationContext
        val open = PendingIntent.getActivity(
            app,
            notificationId(packageName),
            confirm.addFlags(Intent.FLAG_ACTIVITY_NEW_TASK),
            PendingIntent.FLAG_IMMUTABLE or PendingIntent.FLAG_UPDATE_CURRENT
        )

        post(
            app,
            notificationId(packageName),
            "TitanMDM: instalación pendiente",
            "Toca para instalar $packageName.",
            open
        )
    }

    fun showUnknownSources(context: Context) {
        val app = context.applicationContext
        val settings = Intent(
            Settings.ACTION_MANAGE_UNKNOWN_APP_SOURCES,
            Uri.parse("package:${app.packageName}")
        ).addFlags(Intent.FLAG_ACTIVITY_NEW_TASK)

        val open = PendingIntent.getActivity(
            app,
            SOURCES_NOTIFICATION_ID,
            settings,
            PendingIntent.FLAG_IMMUTABLE or PendingIntent.FLAG_UPDATE_CURRENT
        )

        post(
            app,
            SOURCES_NOTIFICATION_ID,
            "TitanMDM necesita permiso para instalar apps",
            "Toca y activa \"Permitir de esta fuente\" para instalar las apps de trabajo.",
            open
        )
    }

    fun clear(context: Context, packageName: String) {
        runCatching {
            context.getSystemService(NotificationManager::class.java)
                ?.cancel(notificationId(packageName))
        }
    }

    private fun notificationId(packageName: String): Int =
        42_000 + (packageName.hashCode() and 0x0FFF)

    private fun post(
        context: Context,
        id: Int,
        title: String,
        text: String,
        open: PendingIntent
    ) {
        val manager = context.getSystemService(NotificationManager::class.java) ?: return

        manager.createNotificationChannel(
            NotificationChannel(
                CHANNEL_ID,
                "Instalación de apps",
                NotificationManager.IMPORTANCE_HIGH
            ).apply { description = "Instalaciones de TitanMDM que requieren un toque." }
        )

        val notification = NotificationCompat.Builder(context, CHANNEL_ID)
            .setSmallIcon(android.R.drawable.stat_sys_download_done)
            .setContentTitle(title)
            .setContentText(text)
            .setStyle(NotificationCompat.BigTextStyle().bigText(text))
            .setCategory(NotificationCompat.CATEGORY_RECOMMENDATION)
            .setPriority(NotificationCompat.PRIORITY_HIGH)
            .setAutoCancel(true)
            .setContentIntent(open)
            .build()

        runCatching {
            if (Build.VERSION.SDK_INT < Build.VERSION_CODES.TIRAMISU ||
                ContextCompat.checkSelfPermission(
                    context,
                    Manifest.permission.POST_NOTIFICATIONS
                ) == PackageManager.PERMISSION_GRANTED
            ) {
                manager.notify(id, notification)
            }
        }
    }
}
