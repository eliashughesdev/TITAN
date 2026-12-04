package com.titanmdm.agent.launcher

import org.junit.Assert.assertEquals
import org.junit.Assert.assertFalse
import org.junit.Assert.assertTrue
import org.junit.Test

/** ✅ Fix: etiquetas partidas en dos líneas en la pantalla de 4" de la CK65. */
class TitanLauncherLayoutTest {

    @Test
    fun ck65UsaDosColumnasEIconoCompacto() {
        assertTrue(TitanLauncherLayout.isCompact(360))
        assertEquals(2, TitanLauncherLayout.columns(360, 3))
        assertEquals(2, TitanLauncherLayout.columns(360, 5))
        assertEquals(48, TitanLauncherLayout.iconSizeDp(360, 72))
    }

    @Test
    fun pantallasGrandesRespetanElPerfil() {
        assertFalse(TitanLauncherLayout.isCompact(600))
        assertEquals(4, TitanLauncherLayout.columns(600, 4))
        assertEquals(3, TitanLauncherLayout.columns(600, 1))
        assertEquals(72, TitanLauncherLayout.iconSizeDp(600, 72))
    }

    @Test
    fun anchoDesconocidoNoSeTrataComoCompacto() {
        assertFalse(TitanLauncherLayout.isCompact(0))
        assertEquals(3, TitanLauncherLayout.columns(0, 3))
    }
}
