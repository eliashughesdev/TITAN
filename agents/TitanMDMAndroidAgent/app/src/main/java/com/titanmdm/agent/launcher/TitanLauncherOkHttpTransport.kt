package com.titanmdm.agent.launcher

import android.os.Looper
import okhttp3.OkHttpClient
import okhttp3.Request
import java.util.concurrent.TimeUnit

/**
 * [deviceHeaders] devuelve la identidad del equipo para una URL, o null.
 * El llamador solo la entrega para recursos del servidor inscrito.
 */
class TitanLauncherOkHttpTransport(
    private val deviceHeaders: (String) -> Map<String, String>? = { null }
) : TitanLauncherHttpTransport {
    private val client = OkHttpClient.Builder()
        .followRedirects(false)
        .followSslRedirects(false)
        .callTimeout(20, TimeUnit.SECONDS)
        .build()

    override fun get(url: String): TitanLauncherHttpResponse {
        if (Looper.myLooper() == Looper.getMainLooper()) {
            throw IllegalStateException(
                "La descarga del launcher no puede ejecutarse en el hilo principal."
            )
        }

        val builder = Request.Builder().url(url).get()
        deviceHeaders(url)?.forEach { (name, value) -> builder.header(name, value) }
        val request = builder.build()
        client.newCall(request).execute().use { response ->
            val bytes = if (response.isSuccessful) {
                response.body?.bytes() ?: ByteArray(0)
            } else {
                ByteArray(0)
            }
            return TitanLauncherHttpResponse(
                statusCode = response.code,
                location = response.header("Location"),
                bytes = bytes
            )
        }
    }
}
