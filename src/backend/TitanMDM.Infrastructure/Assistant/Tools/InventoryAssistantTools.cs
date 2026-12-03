using System.Text.Json.Nodes;

using TitanMDM.Application.Assistant;
using TitanMDM.Application.Contracts.Persistence;
using TitanMDM.Application.Security;
using TitanMDM.Domain.Entities.Inventory;
using TitanMDM.Infrastructure.Reports;

namespace TitanMDM.Infrastructure.Assistant.Tools;

/// <summary>
/// Consultas de Inventario (activos fijos: CK65, RP4D...) para Titan.
/// Usan el mismo servicio y los mismos filtros que las pantallas.
/// </summary>
internal static class InventoryToolArgs
{
    public static readonly string[] Modules = { "inventory", "dashboard", "reports" };

    public static readonly string[] PeriodHelp =
    {
        "period: today (hoy), pending (pendientes de devolución), overdue (vencidas) o all (todas)",
    };

    /// <summary>Período aceptado; cualquier otro valor se trata como "all".</summary>
    public static string NormalizePeriod(string? value) =>
        (value ?? "all").Trim().ToLowerInvariant() switch
        {
            "today" or "hoy" => "today",
            "pending" or "pendientes" or "pendiente" or "pending-returns" => "pending",
            "overdue" or "vencidas" or "vencida" or "expired" => "overdue",
            _ => "all",
        };

    public static string? Search(JsonObject arguments)
    {
        var raw = arguments.TryGetPropertyValue("search", out var node) ? node?.ToString()?.Trim() : null;

        return string.IsNullOrWhiteSpace(raw) ? null : raw[..Math.Min(120, raw.Length)];
    }
}

public sealed class InventoryOverviewTool : AssistantToolBase
{
    private readonly IInventoryService _inventory;

    public InventoryOverviewTool(IInventoryService inventory)
    {
        _inventory = inventory;
    }

    public override AssistantToolDescriptor Descriptor =>
        new(
            "inventory.overview",
            "Resumen de Inventario",
            "Totales de Inventario: activos (asignados, disponibles, dañados), entregas activas y devueltas, recepciones pendientes, garantías por vencer y valor en libros.",
            AssistantToolKind.Read,
            new[]
            {
                PermissionCodes.Inventory.DashboardView,
                PermissionCodes.Inventory.ReportsView,
                PermissionCodes.Inventory.View,
                PermissionCodes.Inventory.Manage,
            },
            InventoryToolArgs.Modules,
            RequireAnyPermission: true);

    public override async Task<AssistantToolResult> ExecuteAsync(
        AssistantToolContext context,
        JsonObject arguments,
        CancellationToken cancellationToken = default)
    {
        var dashboard = await _inventory.GetDashboardAsync(cancellationToken);

        var summary = new
        {
            dashboard.TotalAssets,
            dashboard.AssignedAssets,
            dashboard.AvailableAssets,
            dashboard.HandHeldAssets,
            dashboard.DamagedAssets,
            dashboard.RetiredAssets,
            dashboard.TotalEmployees,
            entregasActivas = dashboard.ActiveDeliveries,
            entregasDevueltas = dashboard.ReturnedDeliveries,
            recepcionesPendientes = dashboard.PendingReceptions,
            garantiasPorVencer = dashboard.WarrantiesExpiringSoon,
            dashboard.AtRiskAssets,
            dashboard.TotalBranches,
            dashboard.BookValue,
            porSucursal = dashboard.ByBranch.Take(10),
            porEstado = dashboard.ByStatus.Take(10),
        };

        return AssistantToolResult.Ok(
            $"Inventario: {dashboard.TotalAssets} activos, {dashboard.ActiveDeliveries} entregas activas.",
            AssistantDataSanitizer.WrapUntrustedData(
                "inventory.overview",
                AssistantDataSanitizer.ToCompactJson(summary, 3500)));
    }
}

public sealed class InventoryDeliveriesTool : AssistantToolBase
{
    private const int MaxItems = 15;

    private readonly IInventoryService _inventory;

    public InventoryDeliveriesTool(IInventoryService inventory)
    {
        _inventory = inventory;
    }

    public override AssistantToolDescriptor Descriptor =>
        new(
            "inventory.deliveries",
            "Entregas de Inventario",
            "Cuenta y lista entregas de equipos (CK65, RP4D...) a empleados. Argumentos opcionales: " +
            InventoryToolArgs.PeriodHelp[0] + "; search (etiqueta, activo, empleado o código). " +
            "Para \"devoluciones pendientes\" usa period=pending.",
            AssistantToolKind.Read,
            new[]
            {
                PermissionCodes.Inventory.DeliveriesView,
                PermissionCodes.Inventory.View,
                PermissionCodes.Inventory.Manage,
            },
            InventoryToolArgs.Modules,
            RequireAnyPermission: true);

    public override async Task<AssistantToolResult> ExecuteAsync(
        AssistantToolContext context,
        JsonObject arguments,
        CancellationToken cancellationToken = default)
    {
        var period = InventoryToolArgs.NormalizePeriod(ReadString(arguments, "period"));
        var search = InventoryToolArgs.Search(arguments);

        var deliveries = await _inventory.GetDeliveriesAsync(search, null, period, cancellationToken);
        var pending = deliveries.Count(DeliveryReturnState.IsPending);

        var data = new
        {
            periodo = InventoryRecordsExport.PeriodLabel(period),
            busqueda = search,
            total = deliveries.Count,
            pendientesDeDevolucion = pending,
            devueltas = deliveries.Count - pending,
            mostrando = Math.Min(MaxItems, deliveries.Count),
            entregas = deliveries
                .Take(MaxItems)
                .Select(item => new
                {
                    fecha = TabularExcelBuilder.FormatDate(item.DeliveryDate),
                    item.AssetTag,
                    item.AssetName,
                    item.SerialNumber,
                    empleado = item.AssignedToName,
                    item.EmployeeCode,
                    rp4d = item.IncludeRp4d,
                    estado = DeliveryReturnState.IsPending(item) ? "pendiente" : "devuelta",
                    devolucionEsperada = TabularExcelBuilder.FormatDate(item.ExpectedReturn),
                }),
        };

        return AssistantToolResult.Ok(
            $"{deliveries.Count} entregas ({InventoryRecordsExport.PeriodLabel(period)}).",
            AssistantDataSanitizer.WrapUntrustedData(
                "inventory.deliveries",
                AssistantDataSanitizer.ToCompactJson(data, 5000)));
    }
}

public sealed class InventoryReturnsTool : AssistantToolBase
{
    private const int MaxItems = 15;

    private readonly IInventoryService _inventory;

    public InventoryReturnsTool(IInventoryService inventory)
    {
        _inventory = inventory;
    }

    public override AssistantToolDescriptor Descriptor =>
        new(
            "inventory.returns",
            "Devoluciones de Inventario",
            "Cuenta y lista devoluciones ya registradas. Argumentos opcionales: period (today u all) y search. " +
            "Las devoluciones PENDIENTES (equipos aún no devueltos) se consultan con inventory.deliveries period=pending.",
            AssistantToolKind.Read,
            new[]
            {
                PermissionCodes.Inventory.ReturnsView,
                PermissionCodes.Inventory.View,
                PermissionCodes.Inventory.Manage,
            },
            InventoryToolArgs.Modules,
            RequireAnyPermission: true);

    public override async Task<AssistantToolResult> ExecuteAsync(
        AssistantToolContext context,
        JsonObject arguments,
        CancellationToken cancellationToken = default)
    {
        var period = InventoryToolArgs.NormalizePeriod(ReadString(arguments, "period")) == "today" ? "today" : "all";
        var search = InventoryToolArgs.Search(arguments);

        var returns = await _inventory.GetReturnsAsync(search, period, cancellationToken);

        var data = new
        {
            periodo = InventoryRecordsExport.PeriodLabel(period),
            busqueda = search,
            total = returns.Count,
            mostrando = Math.Min(MaxItems, returns.Count),
            devoluciones = returns
                .Take(MaxItems)
                .Select(item => new
                {
                    fecha = TabularExcelBuilder.FormatDate(item.ReturnDate),
                    item.AssetTag,
                    item.AssetName,
                    item.SerialNumber,
                    devueltoPor = item.ReturnedBy,
                    item.EmployeeCode,
                    item.Condition,
                }),
        };

        return AssistantToolResult.Ok(
            $"{returns.Count} devoluciones ({InventoryRecordsExport.PeriodLabel(period)}).",
            AssistantDataSanitizer.WrapUntrustedData(
                "inventory.returns",
                AssistantDataSanitizer.ToCompactJson(data, 5000)));
    }
}

/// <summary>
/// Exporta a Excel entregas o devoluciones. No modifica datos: prepara un
/// enlace de descarga (botón en el chat) al endpoint protegido de Inventario.
/// </summary>
public sealed class InventoryExportTool : AssistantToolBase
{
    private readonly IInventoryService _inventory;

    public InventoryExportTool(IInventoryService inventory)
    {
        _inventory = inventory;
    }

    public override AssistantToolDescriptor Descriptor =>
        new(
            "inventory.export",
            "Exportar entregas o devoluciones a Excel",
            "Prepara un Excel descargable. Argumentos: kind (deliveries = entregas, returns = devoluciones), " +
            InventoryToolArgs.PeriodHelp[0] + " y search opcional. Para devoluciones pendientes: kind=deliveries, period=pending.",
            AssistantToolKind.Read,
            new[]
            {
                PermissionCodes.Inventory.ReportsExport,
                PermissionCodes.Inventory.Manage,
            },
            InventoryToolArgs.Modules,
            RequireAnyPermission: true);

    public override async Task<AssistantToolResult> ExecuteAsync(
        AssistantToolContext context,
        JsonObject arguments,
        CancellationToken cancellationToken = default)
    {
        var rawKind = (ReadString(arguments, "kind") ?? "deliveries").ToLowerInvariant();
        var kind = rawKind is "returns" or "devoluciones" or "devolucion"
            ? InventoryRecordsExport.Returns
            : InventoryRecordsExport.Deliveries;

        var period = InventoryToolArgs.NormalizePeriod(ReadString(arguments, "period"));
        var search = InventoryToolArgs.Search(arguments);

        // Se cuenta antes para no ofrecer un archivo vacío como si tuviera datos.
        var count = kind == InventoryRecordsExport.Returns
            ? (await _inventory.GetReturnsAsync(search, period, cancellationToken)).Count
            : (await _inventory.GetDeliveriesAsync(search, null, period, cancellationToken)).Count;

        if (count == 0)
        {
            return AssistantToolResult.Fail(
                "empty",
                "No hay registros para exportar con esos filtros.");
        }

        var query = $"period={Uri.EscapeDataString(period)}" +
                    (search is null ? string.Empty : $"&q={Uri.EscapeDataString(search)}");

        var label = kind == InventoryRecordsExport.Returns ? "devoluciones" : "entregas";
        var title = $"Excel de {label} ({InventoryRecordsExport.PeriodLabel(period).ToLowerInvariant()}, {count} registros)";

        return AssistantToolResult.Ok(
                $"Archivo listo: {title}. El usuario lo descarga con el botón «Descargar» del chat.",
                AssistantDataSanitizer.ToCompactJson(new { archivo = title, registros = count }, 500))
            with
            {
                Download = new AssistantDownload(
                    title,
                    $"/itam/exports/{kind}?{query}",
                    $"{label}.xlsx"),
            };
    }
}
