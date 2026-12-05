using System.Globalization;
using System.Text;
using Microsoft.EntityFrameworkCore;
using Shop.Application.Abstractions;

namespace Shop.Infrastructure.Persistence;

public sealed class EntityAdminReportingService(CommerceDbContext dbContext) : IAdminReportingService
{
    private const int MaximumRangeDays = 366;
    private const int MaximumExportRows = 10000;

    public async Task<AdminReportDto> GetReportAsync(
        DateOnly from,
        DateOnly to,
        CancellationToken cancellationToken = default)
    {
        ValidateRange(from, to);
        var (start, endExclusive) = UtcRange(from, to);
        var placedOrders = dbContext.Orders.AsNoTracking()
            .Where(order => order.CreatedAtUtc >= start && order.CreatedAtUtc < endExclusive);
        var completedOrders = placedOrders.Where(order =>
            order.Status != "Cancelled" &&
            order.Status != "Refunded" &&
            order.Status != "PaymentFailed" &&
            order.Status != "PendingPayment");

        var orderFinancialRows = await completedOrders
            .GroupBy(order => order.Currency)
            .Select(group => new
            {
                Currency = group.Key,
                PromotionDiscounts = group.Sum(order => order.PromotionDiscountAmount),
                Tax = group.Sum(order => order.TaxAmount),
                Shipping = group.Sum(order => order.ShippingAmount)
            })
            .ToListAsync(cancellationToken);
        var itemFinancialRows = await (
                from item in dbContext.OrderItems.AsNoTracking()
                join order in completedOrders on item.OrderId equals order.Id
                group item by item.Currency into grouped
                select new
                {
                    Currency = grouped.Key,
                    Gross = grouped.Sum(item => item.OriginalUnitPrice * item.Quantity),
                    ProductDiscounts = grouped.Sum(item => item.ProductDiscountAmount),
                    PromotionDiscounts = grouped.Sum(item => item.PromotionDiscountAmount)
                })
            .ToListAsync(cancellationToken);

        var refundRows = await dbContext.PaymentRefunds.AsNoTracking()
            .Where(refund => refund.Status == "Processed" &&
                             refund.CreatedAtUtc >= start &&
                             refund.CreatedAtUtc < endExclusive)
            .GroupBy(refund => refund.Currency)
            .Select(group => new { Currency = group.Key, Amount = group.Sum(refund => refund.Amount) })
            .ToListAsync(cancellationToken);
        var orderFinancialByCurrency = orderFinancialRows.ToDictionary(row => row.Currency);
        var itemFinancialByCurrency = itemFinancialRows.ToDictionary(row => row.Currency);
        var refundsByCurrency = refundRows.ToDictionary(row => row.Currency, row => row.Amount);
        var currencies = orderFinancialRows.Select(row => row.Currency)
            .Union(itemFinancialRows.Select(row => row.Currency))
            .Union(refundRows.Select(row => row.Currency))
            .Distinct(StringComparer.Ordinal)
            .OrderBy(currency => currency);
        var totals = currencies.Select(currency =>
        {
            orderFinancialByCurrency.TryGetValue(currency, out var orderAmounts);
            itemFinancialByCurrency.TryGetValue(currency, out var itemAmounts);
            var gross = itemAmounts?.Gross ?? 0;
            var discounts = (itemAmounts?.ProductDiscounts ?? 0) +
                            (itemAmounts?.PromotionDiscounts ?? orderAmounts?.PromotionDiscounts ?? 0);
            return new ReportCurrencyTotals(
                currency,
                gross,
                discounts,
                orderAmounts?.Tax ?? 0,
                orderAmounts?.Shipping ?? 0,
                gross - discounts,
                refundsByCurrency.GetValueOrDefault(currency));
        }).ToList();

        var productSales = await (
                from item in dbContext.OrderItems.AsNoTracking()
                join order in completedOrders on item.OrderId equals order.Id
                group item by new { item.ProductId, item.ProductName, item.Currency } into grouped
                orderby grouped.Sum(item => item.Quantity) descending
                select new ReportProductRow(
                    grouped.Key.ProductId,
                    grouped.Key.ProductName,
                    grouped.Sum(item => item.Quantity),
                    grouped.Sum(item => item.OriginalUnitPrice * item.Quantity),
                    grouped.Key.Currency))
            .Take(20)
            .ToListAsync(cancellationToken);

        var categorySales = await (
                from item in dbContext.OrderItems.AsNoTracking()
                join order in completedOrders on item.OrderId equals order.Id
                join product in dbContext.Products.AsNoTracking() on item.ProductId equals product.Id
                join category in dbContext.Categories.AsNoTracking() on product.CategoryId equals category.Id
                group item by new { product.CategoryId, category.Name, item.Currency } into grouped
                orderby grouped.Sum(item => item.Quantity) descending
                select new ReportCategoryRow(
                    grouped.Key.CategoryId,
                    grouped.Key.Name,
                    grouped.Sum(item => item.Quantity),
                    grouped.Sum(item => item.OriginalUnitPrice * item.Quantity),
                    grouped.Key.Currency))
            .Take(100)
            .ToListAsync(cancellationToken);

        var statusRows = await placedOrders
            .GroupBy(order => order.Status)
            .Select(group => new { Status = group.Key, Count = group.Count() })
            .OrderByDescending(row => row.Count)
            .ToListAsync(cancellationToken);

        var paymentFailures = await (
                from payment in dbContext.Payments.AsNoTracking()
                join order in dbContext.Orders.AsNoTracking() on payment.OrderId equals order.Id
                where payment.Status == "Failed" &&
                      order.CreatedAtUtc >= start &&
                      order.CreatedAtUtc < endExclusive
                group payment by payment.Currency into grouped
                orderby grouped.Key
                select new ReportPaymentFailureRow(grouped.Key, grouped.Count(), grouped.Sum(payment => payment.Amount)))
            .ToListAsync(cancellationToken);

        var now = DateTimeOffset.UtcNow;
        var delayedShipments = await dbContext.OrderShipments.AsNoTracking()
            .Where(shipment =>
                shipment.Order!.CreatedAtUtc >= start &&
                shipment.Order.CreatedAtUtc < endExclusive &&
                shipment.EstimatedDeliveryAtUtc < now &&
                shipment.Status != "Delivered" &&
                shipment.Status != "Cancelled" &&
                shipment.Order.Status != "Cancelled" &&
                shipment.Order.Status != "Refunded")
            .Select(shipment => new ReportFulfillmentDelayRow(
                shipment.OrderId,
                shipment.Id,
                shipment.Order!.OrderNumber,
                shipment.SellerName,
                shipment.Status,
                shipment.EstimatedDeliveryAtUtc,
                shipment.Order.Currency))
            .ToListAsync(cancellationToken);
        var delayedOrdersWithoutShipments = await dbContext.Orders.AsNoTracking()
            .Where(order =>
                order.CreatedAtUtc >= start &&
                order.CreatedAtUtc < endExclusive &&
                !dbContext.OrderShipments.Any(shipment => shipment.OrderId == order.Id) &&
                order.EstimatedDeliveryAtUtc < now &&
                order.Status != "Delivered" &&
                order.Status != "Cancelled" &&
                order.Status != "Refunded")
            .Select(order => new ReportFulfillmentDelayRow(
                order.Id,
                null,
                order.OrderNumber,
                "Order",
                order.Status,
                order.EstimatedDeliveryAtUtc,
                order.Currency))
            .ToListAsync(cancellationToken);
        var delays = delayedShipments
            .Concat(delayedOrdersWithoutShipments)
            .OrderBy(row => row.EstimatedDeliveryAtUtc)
            .Take(100)
            .ToList();

        return new AdminReportDto(
            from,
            to,
            totals,
            productSales,
            categorySales,
            statusRows.Select(row => new ReportOrderStatusRow(row.Status, row.Count)).ToList(),
            paymentFailures,
            delays);
    }

    public async Task<string> ExportCsvAsync(
        string reportType,
        DateOnly from,
        DateOnly to,
        CancellationToken cancellationToken = default)
    {
        ValidateRange(from, to);
        var (start, endExclusive) = UtcRange(from, to);
        var csv = new StringBuilder();
        switch (reportType.Trim().ToLowerInvariant())
        {
            case "orders":
            {
                csv.AppendLine("OrderNumber,CreatedAtUtc,Status,Currency,Subtotal,Discount,Tax,Shipping,Total");
                var rows = await dbContext.Orders.AsNoTracking()
                    .Where(order => order.CreatedAtUtc >= start && order.CreatedAtUtc < endExclusive)
                    .OrderBy(order => order.CreatedAtUtc)
                    .Take(MaximumExportRows + 1)
                    .Select(order => new
                    {
                        order.OrderNumber,
                        order.CreatedAtUtc,
                        order.Status,
                        order.Currency,
                        order.SubtotalAmount,
                        order.PromotionDiscountAmount,
                        order.TaxAmount,
                        order.ShippingAmount,
                        order.TotalAmount
                    })
                    .ToListAsync(cancellationToken);
                EnsureExportWithinLimit(rows.Count);
                foreach (var row in rows)
                {
                    csv.AppendLine(string.Join(',', Escape(row.OrderNumber), row.CreatedAtUtc.ToString("O", CultureInfo.InvariantCulture),
                        Escape(row.Status), Escape(row.Currency), Number(row.SubtotalAmount), Number(row.PromotionDiscountAmount),
                        Number(row.TaxAmount), Number(row.ShippingAmount), Number(row.TotalAmount)));
                }

                break;
            }
            case "products":
            {
                csv.AppendLine("ProductId,ProductName,Currency,UnitsSold,GrossSales");
                var rows = await (
                        from item in dbContext.OrderItems.AsNoTracking()
                        join order in dbContext.Orders.AsNoTracking() on item.OrderId equals order.Id
                        where order.CreatedAtUtc >= start && order.CreatedAtUtc < endExclusive &&
                              order.Status != "Cancelled" && order.Status != "Refunded" &&
                              order.Status != "PaymentFailed" && order.Status != "PendingPayment"
                        group item by new { item.ProductId, item.ProductName, item.Currency } into grouped
                        orderby grouped.Key.ProductName, grouped.Key.Currency
                        select new ReportProductRow(
                            grouped.Key.ProductId,
                            grouped.Key.ProductName,
                            grouped.Sum(item => item.Quantity),
                            grouped.Sum(item => item.OriginalUnitPrice * item.Quantity),
                            grouped.Key.Currency))
                    .Take(MaximumExportRows + 1)
                    .ToListAsync(cancellationToken);
                EnsureExportWithinLimit(rows.Count);
                foreach (var row in rows)
                {
                    csv.AppendLine(string.Join(',', row.ProductId, Escape(row.ProductName), Escape(row.Currency),
                        row.UnitsSold.ToString(CultureInfo.InvariantCulture), Number(row.GrossSales)));
                }

                break;
            }
            case "categories":
            {
                csv.AppendLine("CategoryId,CategoryName,Currency,UnitsSold,GrossSales");
                var rows = await (
                        from item in dbContext.OrderItems.AsNoTracking()
                        join order in dbContext.Orders.AsNoTracking() on item.OrderId equals order.Id
                        join product in dbContext.Products.AsNoTracking() on item.ProductId equals product.Id
                        join category in dbContext.Categories.AsNoTracking() on product.CategoryId equals category.Id
                        where order.CreatedAtUtc >= start && order.CreatedAtUtc < endExclusive &&
                              order.Status != "Cancelled" && order.Status != "Refunded" &&
                              order.Status != "PaymentFailed" && order.Status != "PendingPayment"
                        group item by new { product.CategoryId, category.Name, item.Currency } into grouped
                        orderby grouped.Key.Name, grouped.Key.Currency
                        select new ReportCategoryRow(
                            grouped.Key.CategoryId,
                            grouped.Key.Name,
                            grouped.Sum(item => item.Quantity),
                            grouped.Sum(item => item.OriginalUnitPrice * item.Quantity),
                            grouped.Key.Currency))
                    .Take(MaximumExportRows + 1)
                    .ToListAsync(cancellationToken);
                EnsureExportWithinLimit(rows.Count);
                foreach (var row in rows)
                {
                    csv.AppendLine(string.Join(',', row.CategoryId, Escape(row.CategoryName), Escape(row.Currency),
                        row.UnitsSold.ToString(CultureInfo.InvariantCulture), Number(row.GrossSales)));
                }

                break;
            }
            default:
                throw new ArgumentException("Report type must be orders, products, or categories.", nameof(reportType));
        }

        return csv.ToString();
    }

    private static (DateTimeOffset Start, DateTimeOffset EndExclusive) UtcRange(DateOnly from, DateOnly to) =>
        (new DateTimeOffset(from.ToDateTime(TimeOnly.MinValue), TimeSpan.Zero),
         new DateTimeOffset(to.AddDays(1).ToDateTime(TimeOnly.MinValue), TimeSpan.Zero));

    private static void ValidateRange(DateOnly from, DateOnly to)
    {
        if (from > to || to.DayNumber - from.DayNumber >= MaximumRangeDays)
        {
            throw new ArgumentException($"Choose an inclusive UTC date range of at most {MaximumRangeDays} days.");
        }
    }

    private static string Number(decimal value) => value.ToString(CultureInfo.InvariantCulture);

    private static string Escape(string value)
    {
        var safeValue = value.TrimStart() is { Length: > 0 } trimmed &&
                        trimmed[0] is '=' or '+' or '-' or '@'
            ? $"'{value}"
            : value;
        return $"\"{safeValue.Replace("\"", "\"\"")}\"";
    }

    private static void EnsureExportWithinLimit(int rowCount)
    {
        if (rowCount > MaximumExportRows)
        {
            throw new InvalidOperationException(
                $"The export exceeds {MaximumExportRows} rows. Narrow the date range before exporting.");
        }
    }
}
