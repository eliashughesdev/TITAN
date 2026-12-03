namespace TitanMDM.Api.Inventory;

/// <summary>
/// Lectura del cuerpo reenviado a Inventario Edge.
///
/// Conserva EXACTAMENTE la conversion historica (texto UTF-8 -> un byte por
/// caracter) para no cambiar lo que recibe el servicio interno; solo deja de
/// bloquear el hilo con .Result (riesgo de agotar el thread pool).
/// </summary>
public static class InventoryRequestBody
{
    public static async Task<byte[]> ReadLegacyBytesAsync(
        Stream body,
        CancellationToken cancellationToken)
    {
        using var reader =
            new StreamReader(
                body,
                leaveOpen: true);

        var text =
            await reader.ReadToEndAsync(
                cancellationToken);

        return text
            .Select(character => (byte)character)
            .ToArray();
    }
}
