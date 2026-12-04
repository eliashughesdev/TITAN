package com.titanmdm.agent.launcher

/**
 * Cuadrícula del launcher según el ancho de pantalla. En handhelds de 4"
 * (CK65, ~360 dp) tres columnas partían "Warehouse Management" y
 * "Disponible" en dos líneas: ahí se usan dos columnas y texto compacto.
 */
object TitanLauncherLayout {

    /** Ancho (dp) por debajo del cual la pantalla se considera compacta. */
    const val COMPACT_WIDTH_DP = 400

    fun isCompact(screenWidthDp: Int): Boolean =
        screenWidthDp in 1 until COMPACT_WIDTH_DP

    fun columns(screenWidthDp: Int, configured: Int): Int =
        if (isCompact(screenWidthDp)) 2 else configured.coerceIn(3, 5)

    /** Ícono más chico en pantallas compactas para dejar espacio al texto. */
    fun iconSizeDp(screenWidthDp: Int, configured: Int): Int =
        if (isCompact(screenWidthDp)) configured.coerceIn(40, 48) else configured.coerceIn(40, 96)
}
