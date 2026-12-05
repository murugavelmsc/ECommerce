namespace Shop.Application.Abstractions;

/// <summary>Financial totals for one currency within the requested UTC date range.</summary>
public sealed record ReportCurrencyTotals(
    string Currency,
    decimal GrossSales,
    decimal Discounts,
    decimal Tax,
    decimal Shipping,
    decimal NetSales,
    decimal Refunds);

/// <summary>Sales totals grouped by a storefront product.</summary>
public sealed record ReportProductRow(Guid ProductId, string ProductName, int UnitsSold, decimal GrossSales, string Currency);

/// <summary>Sales totals grouped by product category.</summary>
public sealed record ReportCategoryRow(Guid? CategoryId, string CategoryName, int UnitsSold, decimal GrossSales, string Currency);

/// <summary>Order totals grouped by lifecycle status.</summary>
public sealed record ReportOrderStatusRow(string Status, int Count);

/// <summary>Payment failure totals grouped by currency.</summary>
public sealed record ReportPaymentFailureRow(string Currency, int Count, decimal Amount);

/// <summary>Represents an order whose fulfillment appears overdue.</summary>
public sealed record ReportFulfillmentDelayRow(
    Guid OrderId,
    Guid? ShipmentId,
    string OrderNumber,
    string SellerName,
    string Status,
    DateTimeOffset? EstimatedDeliveryAtUtc,
    string Currency);

/// <summary>Admin sales and operations report for an inclusive UTC date range.</summary>
public sealed record AdminReportDto(
    DateOnly From,
    DateOnly To,
    IReadOnlyList<ReportCurrencyTotals> TotalsByCurrency,
    IReadOnlyList<ReportProductRow> TopProducts,
    IReadOnlyList<ReportCategoryRow> CategorySales,
    IReadOnlyList<ReportOrderStatusRow> OrdersByStatus,
    IReadOnlyList<ReportPaymentFailureRow> PaymentFailures,
    IReadOnlyList<ReportFulfillmentDelayRow> FulfillmentDelays);

public interface IAdminReportingService
{
    Task<AdminReportDto> GetReportAsync(DateOnly from, DateOnly to, CancellationToken cancellationToken = default);
    Task<string> ExportCsvAsync(string reportType, DateOnly from, DateOnly to, CancellationToken cancellationToken = default);
}
