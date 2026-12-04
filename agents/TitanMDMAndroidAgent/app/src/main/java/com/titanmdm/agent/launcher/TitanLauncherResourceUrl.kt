package com.titanmdm.agent.launcher

import java.net.IDN
import java.net.InetAddress
import java.net.URI
import com.titanmdm.agent.core.config.ServerEndpointStore

/**
 * Valida destinos de fondo y logotipo. Rechaza file:, content:, http:,
 * credenciales y direcciones internas. No descarga nada.
 */
object TitanLauncherResourceUrl {

    private val allowedExtensions = setOf("png", "jpg", "jpeg", "webp")
    private val blockedSuffixes = setOf(
        "localhost",
        "local",
        "internal",
        "localdomain",
        "lan",
        "home",
        "home.arpa",
        "intranet"
    )

    /** Ruta con la que el propio servidor TitanMDM sirve logo y fondo. */
    const val SERVER_ASSET_PATH = "/api/device/launcher-assets/"

    /**
     * Servidor TitanMDM con el que se inscribió el equipo. On-premise suele
     * ser http:// y una IP privada: sus recursos del launcher se aceptan
     * igual, solo en [SERVER_ASSET_PATH] y con extensión de imagen.
     */
    var trustedServer: () -> String? = { ServerEndpointStore.current() }

    fun normalize(raw: String?): String? = normalize(raw, trustedServer())

    fun normalize(raw: String?, server: String?): String? {
        fromTrustedServer(raw, server)?.let { return it }
        return normalizePublic(raw)
    }

    /**
     * Recurso servido por el mismo servidor TitanMDM (mismo host; el puerto
     * puede ser el del API o el de la consola, que reenvía /api).
     */
    fun fromTrustedServer(raw: String?, server: String?): String? {
        val value = raw?.trim().orEmpty()
        if (value.isEmpty() || value.length > 2048 || server.isNullOrBlank()) return null
        if (value.contains('\\') || value.contains('@') || value.contains(' ')) return null

        val uri = runCatching { URI(value) }.getOrNull() ?: return null
        val serverUri = runCatching { URI(server.trim()) }.getOrNull() ?: return null

        val scheme = uri.scheme?.lowercase()
        if (scheme != "http" && scheme != "https") return null
        if (!uri.userInfo.isNullOrEmpty() || !uri.rawQuery.isNullOrEmpty() || !uri.rawFragment.isNullOrEmpty()) return null

        val host = uri.host?.trim()?.trimEnd('.')?.lowercase().orEmpty()
        val serverHost = serverUri.host?.trim()?.trimEnd('.')?.lowercase().orEmpty()
        if (host.isEmpty() || serverHost.isEmpty()) return null

        val path = uri.rawPath.orEmpty()
        if (!path.startsWith(SERVER_ASSET_PATH) || path.contains("..") || path.contains('%')) return null

        val extension = path.substringAfterLast('.', "").lowercase()
        if (extension !in allowedExtensions) return null

        if (host == serverHost) {
            val port = if (uri.port == -1) "" else ":${uri.port}"
            return "$scheme://$host$port$path"
        }

        /*
         * Recurso de TitanMDM publicado con otro nombre del mismo servidor
         * (p. ej. https://titanmdm.local desde la consola): la handheld no
         * resuelve .local ni confía en ese certificado. Se descarga siempre
         * del servidor con el que se inscribió el equipo.
         */
        val serverScheme = serverUri.scheme?.lowercase()
        if (serverScheme != "http" && serverScheme != "https") return null
        val serverPort = if (serverUri.port == -1) "" else ":${serverUri.port}"
        return "$serverScheme://$serverHost$serverPort$path"
    }

    /**
     * La URL (ya normalizada) es un recurso del servidor inscrito: solo a
     * esas se les envía la identidad del equipo, nunca a un CDN externo.
     */
    fun isTrustedServerAsset(url: String?, server: String?): Boolean {
        if (url.isNullOrBlank() || server.isNullOrBlank()) return false
        val uri = runCatching { URI(url.trim()) }.getOrNull() ?: return false
        val serverUri = runCatching { URI(server.trim()) }.getOrNull() ?: return false
        val host = uri.host?.trim()?.trimEnd('.')?.lowercase().orEmpty()
        val serverHost = serverUri.host?.trim()?.trimEnd('.')?.lowercase().orEmpty()
        return host.isNotEmpty() &&
            host == serverHost &&
            uri.rawPath.orEmpty().startsWith(SERVER_ASSET_PATH)
    }

    private fun normalizePublic(raw: String?): String? {
        val value = raw?.trim().orEmpty()
        if (value.isEmpty() || value.length > 2048) return null
        if (value.contains('\\') || value.contains('@') || value.contains(' ')) return null
        if (value.startsWith("data:", ignoreCase = true) ||
            value.contains("base64", ignoreCase = true)
        ) {
            return null
        }

        val uri = try {
            URI(value)
        } catch (_: Exception) {
            return null
        }

        if (!uri.isAbsolute || !uri.scheme.equals("https", ignoreCase = true)) return null
        if (!uri.userInfo.isNullOrEmpty()) return null
        val host = uri.host?.trim()?.trimEnd('.')?.lowercase().orEmpty()
        if (host.isEmpty() || host.all { it.isDigit() } || !isPublicHost(host)) return null

        val path = try {
            // Sobrecarga (String, String): la de Charset requiere API 33 (CK65 usa Android 8-11).
            java.net.URLDecoder.decode(uri.rawPath ?: uri.path.orEmpty(), "UTF-8")
        } catch (_: Exception) {
            return null
        }
        val extension = path.substringAfterLast('.', "").lowercase()
        if (extension !in allowedExtensions) return null

        val port = if (uri.port == -1) "" else ":${uri.port}"
        val query = if (uri.rawQuery.isNullOrEmpty()) "" else "?${uri.rawQuery}"
        return "https://$host$port$path$query"
    }

    fun isPublicHost(host: String): Boolean {
        val normalized = IDN.toASCII(host).trim().trimEnd('.').lowercase()
        if (normalized.isEmpty()) return false
        if (normalized == "metadata" || normalized == "metadata.google.internal") return false
        if (normalized.endsWith(".nip.io") || normalized.endsWith(".sslip.io")) return false
        if (blockedSuffixes.any { normalized == it || normalized.endsWith(".$it") }) {
            return false
        }

        val looksLikeIp = normalized.contains(':') ||
            normalized.count { it == '.' } == 3 &&
            normalized.all { it.isDigit() || it == '.' }
        val address = if (looksLikeIp) {
            runCatching { InetAddress.getByName(normalized) }.getOrNull()
        } else {
            null
        }
        if (looksLikeIp) {
            if (address == null ||
                address.isAnyLocalAddress || address.isLoopbackAddress ||
                address.isLinkLocalAddress || address.isSiteLocalAddress ||
                address.isMulticastAddress
            ) {
                return false
            }
            val bytes = address.address
            if (bytes.size == 4 && isPrivateOrReservedIPv4(bytes)) return false
            if (bytes.size == 16) {
                val first = bytes[0].toInt() and 0xFF
                if (first == 0xFC || first == 0xFD || first == 0xFE || first == 0xFF) {
                    return false
                }
            }
        }
        return normalized.contains('.')
    }

    private fun isPrivateOrReservedIPv4(bytes: ByteArray): Boolean {
        val a = bytes[0].toInt() and 0xFF
        val b = bytes[1].toInt() and 0xFF
        val c = bytes[2].toInt() and 0xFF
        return a == 0 || a == 10 || a == 127 ||
            (a == 100 && b in 64..127) ||
            (a == 169 && b == 254) ||
            (a == 172 && b in 16..31) ||
            (a == 192 && b == 168) ||
            (a == 192 && b == 0 && c == 2) ||
            (a == 198 && (b == 18 || b == 19 || b == 51)) ||
            (a == 203 && b == 0 && c == 113) ||
            a >= 224
    }
}
