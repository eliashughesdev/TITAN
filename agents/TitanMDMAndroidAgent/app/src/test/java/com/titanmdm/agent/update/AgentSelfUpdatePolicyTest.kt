package com.titanmdm.agent.update

import org.junit.Assert.assertFalse
import org.junit.Assert.assertTrue
import org.junit.Test

/** ✅ OTA del agente: cuándo consultar y cuándo instalar una versión nueva. */
class AgentSelfUpdatePolicyTest {

    private val own = "com.titanmdm.agent"
    private val now = 10_000_000_000L

    @Test
    fun consultaCadaQuinceMinutosOForzada() {
        assertTrue(AgentSelfUpdatePolicy.shouldCheck(null, now, force = false))
        assertFalse(AgentSelfUpdatePolicy.shouldCheck(now - 60_000, now, force = false))
        assertTrue(AgentSelfUpdatePolicy.shouldCheck(now - AgentSelfUpdatePolicy.CHECK_INTERVAL_MS, now, force = false))
        assertTrue(AgentSelfUpdatePolicy.shouldCheck(now - 60_000, now, force = true))
        // Reloj atrasado: no queda bloqueado.
        assertTrue(AgentSelfUpdatePolicy.shouldCheck(now + 60_000, now, force = false))
    }

    @Test
    fun instalaSoloUnaVersionMayorDelPropioAgente() {
        assertTrue(AgentSelfUpdatePolicy.shouldInstall(own, 10, own, 11, null, null, now))
        assertFalse(AgentSelfUpdatePolicy.shouldInstall(own, 11, own, 11, null, null, now))
        assertFalse(AgentSelfUpdatePolicy.shouldInstall(own, 12, own, 11, null, null, now))
        assertFalse(AgentSelfUpdatePolicy.shouldInstall(own, 10, "com.otra.app", 99, null, null, now))
    }

    @Test
    fun versionQueFalloSeReintentaPasadasSeisHoras() {
        val failedAt = now - 60_000
        assertFalse(AgentSelfUpdatePolicy.shouldInstall(own, 10, own, 11, 11, failedAt, now))
        assertTrue(AgentSelfUpdatePolicy.shouldInstall(own, 10, own, 12, 11, failedAt, now))
        assertTrue(
            AgentSelfUpdatePolicy.shouldInstall(
                own, 10, own, 11, 11, now - AgentSelfUpdatePolicy.FAILED_RETRY_MS, now
            )
        )
    }
}
