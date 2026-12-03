using TitanMDM.Application.Contracts.Persistence;
using TitanMDM.Domain.Entities.Inventory;

namespace TitanMDM.Infrastructure.Reports;

/// <summary>
/// Exportación a Excel de entregas y devoluciones de Inventario, con los
/// mismos filtros que la pantalla (período y búsqueda). Solo lectura.
/// </summary>
public sealed class InventoryRecordsExport
{
    public const string Deliveries = "deliveries";
    public const string Returns = "returns";

    private readonly IInventoryService _inventory;

    public InventoryRecordsExport(IInventoryService inventory)
    {
        _inventory = inventory;
    }

    public sealed record ExportFile(string FileName, byte[] Content, int Count);

    public static bool IsKnownKind(string? kind) =>
        string.Equals(kind, Deliveries, StringComparison.OrdinalIgnoreCase) ||
        string.Equals(kind, Returns, StringComparison.OrdinalIgnoreCase);

    public static string PeriodLabel(string? period) =>
        (period ?? "all").Trim().ToLowerInvariant() switch
        {
            "today" => "Hoy",
            "pending" or "pending-returns" or "pending_returns" => "Pendientes de devolución",
            "overdue" or "expired" => "Vencidas",
            _ => "Todas",
        };

    public async Task<ExportFile> BuildAsync(
        string kind,
        string? period,
        string? query,
        DateTime nowUtc,
        CancellationToken cancellationToken = default)
    {
        var catalogs = await _inventory.GetCatalogsAsync(cancellationToken);
        var branches = catalogs.Branches.ToDictionary(x => x.Id, x => x.Name, StringComparer.OrdinalIgnoreCase);
        var departments = catalogs.Departments.ToDictionary(x => x.Id, x => x.Name, StringComparer.OrdinalIgnoreCase);

        string? Name(Dictionary<string, string> map, string? id) =>
            id is not null && map.TryGetValue(id, out var name) ? name : id;

        var stamp = nowUtc.ToString("yyyyMMdd_HHmm", System.Globalization.CultureInfo.InvariantCulture);

        var summary = new List<KeyValuePair<string, string>>
        {
            new("Generado (UTC)", nowUtc.ToString("yyyy-MM-dd HH:mm", System.Globalization.CultureInfo.InvariantCulture)),
            new("Período", PeriodLabel(period)),
        };

        if (!string.IsNullOrWhiteSpace(query))
        {
            summary.Add(new("Búsqueda", query.Trim()));
        }

        if (string.Equals(kind, Returns, StringComparison.OrdinalIgnoreCase))
        {
            var returns = await _inventory.GetReturnsAsync(query, period, cancellationToken);
            summary.Insert(0, new("Reporte", "Devoluciones de Inventario"));
            summary.Add(new("Total", returns.Count.ToString(System.Globalization.CultureInfo.InvariantCulture)));

            var rows = returns
                .Select(item => (IReadOnlyList<string?>)new[]
                {
                    TabularExcelBuilder.FormatDate(item.ReturnDate),
                    item.AssetTag,
                    item.AssetName,
                    item.SerialNumber,
                    item.ReturnedBy,
                    item.EmployeeCode,
                    item.ReceivedBy,
                    item.Condition,
                    Name(branches, item.BranchId),
                    Name(departments, item.DepartmentId),
                    item.Notes,
                })
                .ToList();

            return new ExportFile(
                $"devoluciones_{stamp}.xlsx",
                TabularExcelBuilder.Build(
                    "Devoluciones",
                    new[] { "Fecha", "Etiqueta", "Activo", "Serie", "Devuelto por", "Código", "Recibido por", "Condición", "Sucursal", "Departamento", "Notas" },
                    rows,
                    summary),
                returns.Count);
        }

        var deliveries = await _inventory.GetDeliveriesAsync(query, null, period, cancellationToken);
        summary.Insert(0, new("Reporte", "Entregas de Inventario"));
        summary.Add(new("Total", deliveries.Count.ToString(System.Globalization.CultureInfo.InvariantCulture)));

        var deliveryRows = deliveries
            .Select(item => (IReadOnlyList<string?>)new[]
            {
                TabularExcelBuilder.FormatDate(item.DeliveryDate),
                item.AssetTag,
                item.AssetName,
                item.SerialNumber,
                item.AssignedToName,
                item.EmployeeCode,
                Name(branches, item.BranchId),
                Name(departments, item.DepartmentId),
                item.IncludeRp4d ? item.Rp4dSerialNumber ?? "Sí" : "No",
                DeliveryReturnState.IsPending(item) ? "Pendiente" : "Devuelta",
                TabularExcelBuilder.FormatDate(item.ExpectedReturn),
                item.DeliveredBy,
            })
            .ToList();

        return new ExportFile(
            $"entregas_{stamp}.xlsx",
            TabularExcelBuilder.Build(
                "Entregas",
                new[] { "Fecha", "Etiqueta", "Activo", "Serie", "Entregado a", "Código", "Sucursal", "Departamento", "RP4D", "Estado", "Devolución esperada", "Entregó" },
                deliveryRows,
                summary),
            deliveries.Count);
    }
}
