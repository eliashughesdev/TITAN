package com.titanmdm.agent.launcher

import org.junit.Assert.assertEquals
import org.junit.Assert.assertFalse
import org.junit.Assert.assertTrue
import org.junit.Test

class EnrollmentDiagnosticsTest {

    @Test
    fun inscrito_esperaElPerfilYNoOfreceInscribir() {
        val state = EnrollmentDiagnostics(enrolled = true, server = "http://172.21.20.14:8020/")

        assertEquals("Esperando configuración administrada", state.title)
        assertTrue(state.detail.contains("Despliegues"))
        assertFalse(state.canEnrollManually)
    }

    @Test
    fun credencialRechazada_explicaQueNoHaceFaltaRestablecer() {
        val state = EnrollmentDiagnostics(
            enrolled = false,
            server = "http://172.21.20.14:8020/",
            attempts = 1,
            lastError = "La credencial de inscripción no es válida.",
            failedPermanently = true,
        )

        assertEquals("No se pudo inscribir el equipo", state.title)
        assertTrue(state.detail.contains("no hace falta restablecer"))
        assertTrue(state.canEnrollManually)
    }

    @Test
    fun servidorInalcanzable_sugiereUrlDeRed() {
        val state = EnrollmentDiagnostics(
            enrolled = false,
            server = "http://localhost:3020/",
            attempts = 4,
            lastError = "Failed to connect",
        )

        assertEquals("Reintentando la inscripción en TitanMDM", state.title)
        assertTrue(state.detail.contains("172.21.20.14"))
        assertTrue(state.canEnrollManually)
    }

    @Test
    fun sinDatos_ofreceInscribir() {
        val state = EnrollmentDiagnostics(enrolled = false, server = null)

        assertEquals("Equipo sin inscribir en TitanMDM", state.title)
        assertTrue(state.canEnrollManually)
    }
}
