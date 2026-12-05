using Shop.Domain.Entities;

namespace Shop.Application.Abstractions;

public record CartItemRequest(Guid ProductId, int Quantity, string? CustomerId = null, Guid? ProductVariantId = null);
public record MergeCartRequest(Guid GuestCustomerId);
public record CartItemDto(
    Guid Id,
    Guid ProductId,
    string ProductName,
    decimal UnitPrice,
    int Quantity,
    string Currency,
    Guid? ProductVariantId = null,
    string? VariantName = null);
public record CartSummaryDto(Guid CustomerId, IReadOnlyList<CartItemDto> Items, decimal TotalAmount, string Currency);

public interface ICartService
{
    Task<CartSummaryDto> GetCartAsync(Guid customerId, CancellationToken cancellationToken = default);
    Task<CartSummaryDto> AddItemAsync(CartItemRequest request, CancellationToken cancellationToken = default);
    Task<CartSummaryDto> UpdateItemAsync(
        Guid itemId,
        int quantity,
        Guid? customerId = null,
        CancellationToken cancellationToken = default);
    Task<CartSummaryDto> RemoveItemAsync(
        Guid itemId,
        Guid? customerId = null,
        CancellationToken cancellationToken = default);
    Task ClearCartAsync(Guid customerId, CancellationToken cancellationToken = default);
    Task<CartSummaryDto> MergeCartAsync(Guid customerId, Guid guestCustomerId, CancellationToken cancellationToken = default);
}
