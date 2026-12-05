using Microsoft.EntityFrameworkCore;
using Shop.Application.Abstractions;
using Shop.Domain.Entities;

namespace Shop.Infrastructure.Persistence;

public sealed class EntityCartService(CommerceDbContext dbContext, IProductRepository productRepository) : ICartService
{
    public async Task<CartSummaryDto> GetCartAsync(Guid customerId, CancellationToken cancellationToken = default)
    {
        var cart = await dbContext.Carts.AsNoTracking()
            .Include(current => current.Items)
            .FirstOrDefaultAsync(current => current.CustomerId == customerId, cancellationToken);
        return cart is null
            ? new CartSummaryDto(customerId, Array.Empty<CartItemDto>(), 0, "USD")
            : Map(cart);
    }

    public async Task<CartSummaryDto> AddItemAsync(CartItemRequest request, CancellationToken cancellationToken = default)
    {
        if (!Guid.TryParse(request.CustomerId, out var customerId) || customerId == Guid.Empty)
        {
            throw new InvalidOperationException("CustomerId is required to add an item to the cart.");
        }

        if (request.Quantity is <= 0 or > 99)
        {
            throw new InvalidOperationException("Quantity must be between 1 and 99.");
        }

        var product = await productRepository.GetByIdAsync(request.ProductId, cancellationToken);
        if (product is null)
        {
            throw new InvalidOperationException("Product not found.");
        }

        var activeVariants = product.Variants.Where(variant => variant.IsActive).ToList();
        var variant = request.ProductVariantId.HasValue
            ? activeVariants.FirstOrDefault(current => current.Id == request.ProductVariantId.Value)
            : null;
        if (request.ProductVariantId.HasValue && variant is null)
        {
            throw new InvalidOperationException("The selected product variant is unavailable.");
        }

        if (!request.ProductVariantId.HasValue && activeVariants.Count > 0)
        {
            throw new InvalidOperationException("Select a product variant before adding this item to the cart.");
        }

        var available = variant?.StockQuantity ?? product.StockQuantity;
        if (available < request.Quantity)
        {
            throw new InvalidOperationException("The requested quantity is not currently available.");
        }

        var effectivePrice = GetEffectivePrice(product, variant);
        var cart = await dbContext.Carts
            .Include(current => current.Items)
            .FirstOrDefaultAsync(current => current.CustomerId == customerId, cancellationToken);
        if (cart is null)
        {
            cart = new Cart { CustomerId = customerId, Currency = product.Currency };
            dbContext.Carts.Add(cart);
        }
        else if (cart.Items.Count > 0 &&
                 !string.Equals(cart.Currency, product.Currency, StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException("A cart cannot contain products priced in different currencies.");
        }
        else
        {
            cart.Currency = product.Currency;
        }

        var existing = cart.Items.FirstOrDefault(item =>
            item.ProductId == request.ProductId &&
            item.ProductVariantId == request.ProductVariantId);
        if (existing is not null && existing.Quantity + request.Quantity > Math.Min(99, available))
        {
            throw new InvalidOperationException("The requested quantity is not currently available.");
        }

        if (existing is null)
        {
            cart.Items.Add(new CartItem
            {
                Id = Guid.NewGuid(),
                CartId = cart.Id,
                ProductId = product.Id,
                ProductVariantId = variant?.Id,
                ProductName = product.Name,
                VariantName = variant?.Name,
                UnitPrice = effectivePrice,
                Quantity = request.Quantity,
                Currency = product.Currency
            });
        }
        else
        {
            existing.Quantity += request.Quantity;
            existing.UnitPrice = effectivePrice;
            existing.ProductName = product.Name;
            existing.VariantName = variant?.Name;
        }

        cart.UpdatedAtUtc = DateTimeOffset.UtcNow;
        await dbContext.SaveChangesAsync(cancellationToken);
        return Map(cart);
    }

    public async Task<CartSummaryDto> UpdateItemAsync(
        Guid itemId,
        int quantity,
        Guid? ownerCustomerId = null,
        CancellationToken cancellationToken = default)
    {
        var item = await dbContext.CartItems.Include(current => current.Cart)
            .FirstOrDefaultAsync(
                current => current.Id == itemId &&
                    (ownerCustomerId == null || current.Cart!.CustomerId == ownerCustomerId),
                cancellationToken);
        if (item?.Cart is null)
        {
            throw new InvalidOperationException("Cart item not found.");
        }

        if (quantity <= 0)
        {
            dbContext.CartItems.Remove(item);
        }
        else
        {
            if (quantity > 99)
            {
                throw new InvalidOperationException("Quantity cannot exceed 99.");
            }

            var product = await productRepository.GetByIdAsync(item.ProductId, cancellationToken)
                ?? throw new InvalidOperationException("Product is no longer available.");
            var variant = item.ProductVariantId.HasValue
                ? product.Variants.FirstOrDefault(current =>
                    current.Id == item.ProductVariantId.Value && current.IsActive)
                : null;
            if (item.ProductVariantId.HasValue && variant is null)
            {
                throw new InvalidOperationException("The selected product variant is unavailable.");
            }
            if (!item.ProductVariantId.HasValue && product.Variants.Any(current => current.IsActive))
            {
                throw new InvalidOperationException("The selected product variant is unavailable.");
            }

            var available = variant?.StockQuantity ?? product.StockQuantity;
            if (quantity > available)
            {
                throw new InvalidOperationException("The requested quantity is not currently available.");
            }

            item.Quantity = quantity;
            item.UnitPrice = GetEffectivePrice(product, variant);
            item.ProductName = product.Name;
            item.VariantName = variant?.Name;
        }

        item.Cart.UpdatedAtUtc = DateTimeOffset.UtcNow;
        await dbContext.SaveChangesAsync(cancellationToken);
        return await GetCartAsync(item.Cart.CustomerId, cancellationToken);
    }

    public async Task<CartSummaryDto> RemoveItemAsync(
        Guid itemId,
        Guid? ownerCustomerId = null,
        CancellationToken cancellationToken = default)
    {
        var item = await dbContext.CartItems.Include(current => current.Cart)
            .FirstOrDefaultAsync(
                current => current.Id == itemId &&
                    (ownerCustomerId == null || current.Cart!.CustomerId == ownerCustomerId),
                cancellationToken);
        if (item?.Cart is null)
        {
            throw new InvalidOperationException("Cart item not found.");
        }

        var cartOwnerId = item.Cart.CustomerId;
        item.Cart.UpdatedAtUtc = DateTimeOffset.UtcNow;
        dbContext.CartItems.Remove(item);
        await dbContext.SaveChangesAsync(cancellationToken);
        return await GetCartAsync(cartOwnerId, cancellationToken);
    }

    public async Task ClearCartAsync(Guid customerId, CancellationToken cancellationToken = default)
    {
        var cart = await dbContext.Carts.Include(current => current.Items)
            .FirstOrDefaultAsync(current => current.CustomerId == customerId, cancellationToken);
        if (cart is null)
        {
            return;
        }

        dbContext.CartItems.RemoveRange(cart.Items);
        cart.UpdatedAtUtc = DateTimeOffset.UtcNow;
        await dbContext.SaveChangesAsync(cancellationToken);
    }

    public async Task<CartSummaryDto> MergeCartAsync(
        Guid customerId,
        Guid guestCustomerId,
        CancellationToken cancellationToken = default)
    {
        if (customerId == Guid.Empty || guestCustomerId == Guid.Empty || customerId == guestCustomerId)
        {
            throw new InvalidOperationException("A distinct guest cart customer id is required.");
        }

        await using var transaction = await dbContext.Database.BeginTransactionAsync(cancellationToken);
        var guestCart = await dbContext.Carts.Include(current => current.Items)
            .FirstOrDefaultAsync(current => current.CustomerId == guestCustomerId, cancellationToken);
        if (guestCart is null || guestCart.Items.Count == 0)
        {
            return await GetCartAsync(customerId, cancellationToken);
        }

        var customerCart = await dbContext.Carts.Include(current => current.Items)
            .FirstOrDefaultAsync(current => current.CustomerId == customerId, cancellationToken);
        if (customerCart is null)
        {
            customerCart = new Cart
            {
                CustomerId = customerId,
                Currency = guestCart.Currency,
                UpdatedAtUtc = DateTimeOffset.UtcNow
            };
            dbContext.Carts.Add(customerCart);
        }
        else if (customerCart.Items.Count > 0 &&
                 !string.Equals(customerCart.Currency, guestCart.Currency, StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException("Guest and account carts use different currencies and cannot be merged.");
        }
        else
        {
            customerCart.Currency = guestCart.Currency;
        }

        foreach (var guestItem in guestCart.Items)
        {
            var product = await productRepository.GetByIdAsync(guestItem.ProductId, cancellationToken);
            if (product is null)
            {
                continue;
            }

            var variant = guestItem.ProductVariantId.HasValue
                ? product.Variants.FirstOrDefault(current =>
                    current.Id == guestItem.ProductVariantId.Value && current.IsActive)
                : null;
            if (guestItem.ProductVariantId.HasValue && variant is null)
            {
                continue;
            }
            if (!guestItem.ProductVariantId.HasValue && product.Variants.Any(current => current.IsActive))
            {
                continue;
            }

            var existingItem = customerCart.Items.FirstOrDefault(item =>
                item.ProductId == product.Id &&
                item.ProductVariantId == guestItem.ProductVariantId);
            var newQuantity = (existingItem?.Quantity ?? 0) + guestItem.Quantity;
            var available = variant?.StockQuantity ?? product.StockQuantity;
            if (newQuantity > 99 || newQuantity > available)
            {
                throw new InvalidOperationException($"Cart merge exceeds the available quantity for {product.Name}.");
            }

            if (existingItem is null)
            {
                customerCart.Items.Add(new CartItem
                {
                    Id = Guid.NewGuid(),
                    CartId = customerCart.Id,
                    ProductId = product.Id,
                    ProductVariantId = variant?.Id,
                    ProductName = product.Name,
                    VariantName = variant?.Name,
                    UnitPrice = GetEffectivePrice(product, variant),
                    Quantity = guestItem.Quantity,
                    Currency = product.Currency
                });
            }
            else
            {
                existingItem.Quantity = newQuantity;
                existingItem.UnitPrice = GetEffectivePrice(product, variant);
                existingItem.ProductName = product.Name;
                existingItem.VariantName = variant?.Name;
            }
        }

        customerCart.UpdatedAtUtc = DateTimeOffset.UtcNow;
        dbContext.Carts.Remove(guestCart);
        await dbContext.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return await GetCartAsync(customerId, cancellationToken);
    }

    private static CartSummaryDto Map(Cart cart)
    {
        var items = cart.Items.Select(item => new CartItemDto(
            item.Id,
            item.ProductId,
            item.ProductName,
            item.UnitPrice,
            item.Quantity,
            item.Currency,
            item.ProductVariantId,
            item.VariantName)).ToList();
        return new CartSummaryDto(cart.CustomerId, items, cart.TotalAmount, cart.Currency);
    }

    private static decimal GetEffectivePrice(Product product, ProductVariant? variant)
    {
        var price = variant?.Price ?? product.Price;
        var discount = variant?.DiscountPercentage ?? product.DiscountPercentage;
        return Math.Round(price * (1 - discount / 100), 2);
    }
}
