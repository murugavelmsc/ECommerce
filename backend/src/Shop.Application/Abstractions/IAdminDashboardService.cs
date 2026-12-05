namespace Shop.Application.Abstractions;

public record AdminDashboardProductDto(Guid Id, string Name, int StockQuantity, decimal Price);
public record AdminDashboardRevenueDto(string Date, decimal Revenue);
public record AdminDashboardStatusDto(string Status, int Count);

public record AdminDashboardDto(
    int TotalCustomers,
    int ActiveProducts,
    int TotalOrders,
    int PendingOrders,
    decimal PaidRevenue,
    double AverageRating,
    int TotalReviews,
    IReadOnlyList<AdminDashboardProductDto> LowStockProducts,
    IReadOnlyList<AdminDashboardRevenueDto> RevenueByDay,
    IReadOnlyList<AdminDashboardStatusDto> OrdersByStatus,
    IReadOnlyList<ProductReviewDto> RecentReviews);

public interface IAdminDashboardService
{
    Task<AdminDashboardDto> GetDashboardAsync(CancellationToken cancellationToken = default);
}
