package com.titanmdm.agent.launcher

import org.junit.Assert.assertEquals
import org.junit.Assert.assertNull
import org.junit.Test

/** On-premise: logo y fondo servidos por el propio servidor TitanMDM. */
class TitanLauncherTrustedServerTest {

    private val server = "http://172.21.20.14:8020"
    private val asset = "/api/device/launcher-assets/0b8c9f0e-1111-2222-3333-444455556666.png"

    @Test
    fun aceptaRecursosDelServidorPropioPorHttpEIpPrivada() {
        assertEquals(
            "http://172.21.20.14:8020$asset",
            TitanLauncherResourceUrl.normalize("http://172.21.20.14:8020$asset", server)
        )
        // La consola (:3020) reenvía /api al API: mismo servidor.
        assertEquals(
            "http://172.21.20.14:3020$asset",
            TitanLauncherResourceUrl.normalize("http://172.21.20.14:3020$asset", server)
        )
    }

    @Test
    fun rechazaOtrosHostsRutasOExtensiones() {
        assertNull(TitanLauncherResourceUrl.normalize("http://10.0.0.9$asset", server))
        assertNull(TitanLauncherResourceUrl.normalize("http://172.21.20.14:8020/api/devices/secret.png", server))
        assertNull(TitanLauncherResourceUrl.normalize("http://172.21.20.14:8020/api/device/launcher-assets/x.exe", server))
        assertNull(TitanLauncherResourceUrl.normalize("http://172.21.20.14:8020/api/device/launcher-assets/../x.png", server))
        assertNull(TitanLauncherResourceUrl.normalize("http://172.21.20.14:8020/api/device/launcher-assets/%2e%2e/x.png", server))
        assertNull(TitanLauncherResourceUrl.normalize("http://user@172.21.20.14:8020$asset", server))
        assertNull(TitanLauncherResourceUrl.normalize("file:///sdcard$asset", server))
    }

    @Test
    fun sinServidorInscrito_siguenLasReglasPublicas() {
        assertNull(TitanLauncherResourceUrl.normalize("http://172.21.20.14:8020$asset", null))
        assertEquals(
            "https://cdn.empresa.com/fondo.png",
            TitanLauncherResourceUrl.normalize("https://cdn.empresa.com/fondo.png", null)
        )
    }
}
