using Microsoft.EntityFrameworkCore;
using Shop.Application.Abstractions;

namespace Shop.Infrastructure.Persistence;

public sealed class EntityAdminDashboardService(
    CommerceDbContext dbContext,
    IProductReviewService reviewService) : IAdminDashboardService
{
    public async Task<AdminDashboardDto> GetDashboardAsync(CancellationToken cancellationToken = default)
    {
        var utcToday = DateTimeOffset.UtcNow.Date;
        var rangeStart = new DateTimeOffset(utcToday.AddDays(-6), TimeSpan.Zero);

        var totalCustomers = await dbContext.Customers.CountAsync(cancellationToken);
        var activeProducts = await dbContext.Products.CountAsync(product => product.IsActive, cancellationToken);
        var totalOrders = await dbContext.Orders.CountAsync(cancellationToken);
        var pendingOrders = await dbContext.Orders.CountAsync(
            order => order.Status == "PendingPayment" || order.Status == "Processing",
            cancellationToken);
        var paidPayments = dbContext.Payments.AsNoTracking()
            .Where(payment =>
                payment.Currency == "USD" &&
                (payment.Status == "Captured" ||
                 payment.Status == "PartiallyRefunded" ||
                 payment.Status == "Refunded"));
        var paidRevenue = await paidPayments
            .SumAsync(payment => (decimal?)(payment.Amount - payment.RefundedAmount), cancellationToken) ?? 0;
        var visibleReviewStats = await dbContext.ProductReviews
            .Where(review => review.IsVisible)
            .GroupBy(_ => 1)
            .Select(group => new { Average = group.Average(review => (double)review.Rating), Count = group.Count() })
            .FirstOrDefaultAsync(cancellationToken);
        var lowStockProducts = await dbContext.Products.AsNoTracking()
            .Where(product => product.IsActive && product.StockQuantity <= 5)
            .OrderBy(product => product.StockQuantity)
            .ThenBy(product => product.Name)
            .Take(8)
            .Select(product => new AdminDashboardProductDto(
                product.Id,
                product.Name,
                product.StockQuantity,
                product.EffectivePrice))
            .ToListAsync(cancellationToken);
        var revenueRows = await paidPayments
            .Where(order =>
                order.CapturedAtUtc >= rangeStart)
            .GroupBy(payment => payment.CapturedAtUtc!.Value.Date)
            .Select(group => new { Date = group.Key, Revenue = group.Sum(payment => payment.Amount) })
            .ToListAsync(cancellationToken);
        var revenueByDate = revenueRows.ToDictionary(row => row.Date, row => row.Revenue);
        var revenueByDay = Enumerable.Range(0, 7)
            .Select(offset =>
            {
                var date = utcToday.AddDays(-6 + offset);
                return new AdminDashboardRevenueDto(
                    date.ToString("yyyy-MM-dd"),
                    revenueByDate.GetValueOrDefault(date, 0));
            })
            .ToList();
        var statusRows = await dbContext.Orders.AsNoTracking()
            .GroupBy(order => order.Status)
            .Select(group => new { Status = group.Key, Count = group.Count() })
            .OrderByDescending(row => row.Count)
            .ToListAsync(cancellationToken);
        var recentReviews = await reviewService.GetRecentReviewsAsync(8, cancellationToken);
        var ordersByStatus = statusRows
            .Select(row => new AdminDashboardStatusDto(row.Status, row.Count))
            .ToList();

        return new AdminDashboardDto(
            totalCustomers,
            activeProducts,
            totalOrders,
            pendingOrders,
            paidRevenue,
            visibleReviewStats?.Average ?? 0,
            visibleReviewStats?.Count ?? 0,
            lowStockProducts,
            revenueByDay,
            ordersByStatus,
            recentReviews);
    }
}
