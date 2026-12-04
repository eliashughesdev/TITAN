/**
 * Subidas grandes (APK de ~80 MB o más) a través del servidor de la consola
 * (`vite preview` en :3020, que reenvía /api al API). Node corta por defecto
 * cualquier petición que dure más de 5 minutos (requestTimeout = 300 s): por
 * Wi-Fi o VPN la subida quedaba incompleta y el API respondía 400
 * ("Failed to read the request form"). Se desactiva ese corte.
 */
export interface TimeoutServer {
  requestTimeout: number
}

export function allowLargeUploads(server: TimeoutServer | null | undefined): void {
  if (server) {
    server.requestTimeout = 0
  }
}
