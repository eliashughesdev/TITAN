package com.titanmdm.agent.apps.install

import org.junit.Assert.assertEquals
import org.junit.Assert.assertFalse
import org.junit.Assert.assertTrue
import org.junit.Test

class InstallReadinessTest {

    private val pkg = "com.titanmdm.agent"
    private val service = "com.titanmdm.agent/com.titanmdm.agent.apps.install.InstallConfirmationService"

    @Test
    fun deviceOwner_instalaSinIntervencion() {
        val readiness = InstallReadiness(deviceOwner = true, unknownSourcesAllowed = false, autoConfirmEnabled = false)

        assertTrue(readiness.canInstall)
        assertTrue(readiness.unattended)
        assertTrue(readiness.missingSteps.isEmpty())
        assertEquals("DEVICE_OWNER", readiness.mode)
    }

    @Test
    fun sinDeviceOwner_conAmbosAjustes_esDesatendido() {
        val readiness = InstallReadiness(deviceOwner = false, unknownSourcesAllowed = true, autoConfirmEnabled = true)

        assertTrue(readiness.unattended)
        assertEquals("ACCESSIBILITY", readiness.mode)
        assertEquals("Instalación automática lista.", readiness.describeMissing())
    }

    @Test
    fun sinAccesibilidad_requiereUnToque() {
        val readiness = InstallReadiness(deviceOwner = false, unknownSourcesAllowed = true, autoConfirmEnabled = false)

        assertTrue(readiness.canInstall)
        assertFalse(readiness.unattended)
        assertEquals("USER_CONFIRMATION", readiness.mode)
        assertEquals(listOf(InstallReadiness.STEP_AUTO_CONFIRM), readiness.missingSteps)
    }

    @Test
    fun sinOrigenesDesconocidos_noPuedeInstalar() {
        val readiness = InstallReadiness(deviceOwner = false, unknownSourcesAllowed = false, autoConfirmEnabled = true)

        assertFalse(readiness.canInstall)
        assertFalse(readiness.unattended)
        assertEquals("BLOCKED", readiness.mode)
        assertTrue(readiness.describeMissing().contains("Instalar apps desconocidas"))
    }

    @Test
    fun pasosPendientes_enOrden() {
        val readiness = InstallReadiness(deviceOwner = false, unknownSourcesAllowed = false, autoConfirmEnabled = false)

        assertEquals(
            listOf(InstallReadiness.STEP_UNKNOWN_SOURCES, InstallReadiness.STEP_AUTO_CONFIRM),
            readiness.missingSteps
        )
    }

    @Test
    fun servicioActivo_seDetectaEnFormatoLargoYCorto() {
        assertTrue(InstallReadiness.isServiceEnabled(service, pkg))
        assertTrue(InstallReadiness.isServiceEnabled("com.android.talkback/.TalkBack:$service", pkg))
        assertTrue(
            InstallReadiness.isServiceEnabled(
                "com.titanmdm.agent/.apps.install.InstallConfirmationService",
                pkg
            )
        )
    }

    @Test
    fun servicioInactivoOAjeno_noCuenta() {
        assertFalse(InstallReadiness.isServiceEnabled(null, pkg))
        assertFalse(InstallReadiness.isServiceEnabled("", pkg))
        assertFalse(InstallReadiness.isServiceEnabled("com.android.talkback/.TalkBack", pkg))
        assertFalse(
            InstallReadiness.isServiceEnabled(
                "com.evil/com.titanmdm.agent.apps.install.InstallConfirmationService",
                pkg
            )
        )
    }
}

class InstallConfirmLabelTest {

    @Test
    fun confirmaInstalarYActualizarSinImportarMayusculas() {
        listOf("Install", "INSTALAR", "instalar", " Actualizar ", "UPDATE", "Siguiente", "NEXT")
            .forEach { assertTrue(it, InstallConfirmationService.isConfirmLabel(it)) }
    }

    @Test
    fun nuncaPulsaOtrosBotones() {
        listOf(
            "Instalar de todas formas",
            "Install anyway",
            "Cancelar",
            "Cancel",
            "Ajustes",
            "Settings",
            "Desinstalar",
            "Abrir",
            ""
        ).forEach { assertFalse(it, InstallConfirmationService.isConfirmLabel(it)) }
    }
}
