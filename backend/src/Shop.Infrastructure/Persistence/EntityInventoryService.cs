using Microsoft.EntityFrameworkCore;
using Shop.Application.Abstractions;
using Shop.Domain.Entities;

namespace Shop.Infrastructure.Persistence;

public sealed class EntityInventoryService(CommerceDbContext dbContext) : IInventoryService
{
    public async Task<InventoryStockDto> AdjustAsync(
        InventoryAdjustmentCommand command,
        CancellationToken cancellationToken = default)
    {
        if (command.ProductId == Guid.Empty ||
            command.Delta is 0 or < -1_000_000 or > 1_000_000 ||
            string.IsNullOrWhiteSpace(command.Reason) ||
            command.Reason.Trim().Length > 500)
        {
            throw new ArgumentException("A product, a non-zero stock adjustment, and a reason of at most 500 characters are required.");
        }

        await using var transaction = await dbContext.Database.BeginTransactionAsync(
            System.Data.IsolationLevel.Serializable,
            cancellationToken);

        Product? product;
        ProductVariant? variant = null;
        if (command.ProductVariantId.HasValue)
        {
            variant = await dbContext.ProductVariants.AsNoTracking()
                .FirstOrDefaultAsync(
                    current => current.Id == command.ProductVariantId.Value &&
                               current.ProductId == command.ProductId &&
                               current.IsActive,
                    cancellationToken);
            product = variant is null
                ? null
                : await dbContext.Products.AsNoTracking()
                    .FirstOrDefaultAsync(current => current.Id == command.ProductId, cancellationToken);
        }
        else
        {
            product = await dbContext.Products.AsNoTracking()
                .Include(current => current.Variants)
                .FirstOrDefaultAsync(current => current.Id == command.ProductId, cancellationToken);
            if (product?.Variants.Any(current => current.IsActive) == true)
            {
                throw new InvalidOperationException("Adjust inventory on each active product variant instead.");
            }
        }

        if (product is null || (command.ProductVariantId.HasValue && variant is null))
        {
            throw new KeyNotFoundException("Product or active product variant was not found.");
        }

        if (command.ProductVariantId.HasValue)
        {
            var variantUpdated = await dbContext.ProductVariants
                .Where(current => current.Id == command.ProductVariantId.Value &&
                                  (command.Delta > 0
                                      ? current.StockQuantity <= int.MaxValue - command.Delta
                                      : current.StockQuantity >= -command.Delta))
                .ExecuteUpdateAsync(
                    setters => setters.SetProperty(
                        current => current.StockQuantity,
                        current => current.StockQuantity + command.Delta),
                    cancellationToken);
            if (variantUpdated != 1)
            {
                throw new InvalidOperationException("The stock adjustment would make variant inventory negative.");
            }

            var productUpdated = await dbContext.Products
                .Where(current => current.Id == command.ProductId &&
                                  (command.Delta > 0
                                      ? current.StockQuantity <= int.MaxValue - command.Delta
                                      : current.StockQuantity >= -command.Delta))
                .ExecuteUpdateAsync(
                    setters => setters.SetProperty(
                        current => current.StockQuantity,
                        current => current.StockQuantity + command.Delta),
                    cancellationToken);
            if (productUpdated != 1)
            {
                throw new InvalidOperationException("Product inventory summary is inconsistent.");
            }
        }
        else
        {
            var productUpdated = await dbContext.Products
                .Where(current => current.Id == command.ProductId &&
                                  (command.Delta > 0
                                      ? current.StockQuantity <= int.MaxValue - command.Delta
                                      : current.StockQuantity >= -command.Delta))
                .ExecuteUpdateAsync(
                    setters => setters.SetProperty(
                        current => current.StockQuantity,
                        current => current.StockQuantity + command.Delta),
                    cancellationToken);
            if (productUpdated != 1)
            {
                throw new InvalidOperationException("The stock adjustment would make inventory negative.");
            }
        }

        dbContext.StockMovements.Add(new StockMovement
        {
            Id = Guid.NewGuid(),
            ProductId = command.ProductId,
            ProductVariantId = command.ProductVariantId,
            QuantityDelta = command.Delta,
            Type = "Adjustment",
            Reason = command.Reason.Trim(),
            CreatedByCustomerId = command.AdjustedByCustomerId,
            CreatedAtUtc = DateTimeOffset.UtcNow
        });
        var currentStock = command.ProductVariantId.HasValue
            ? await dbContext.ProductVariants.AsNoTracking()
                .Where(current => current.Id == command.ProductVariantId.Value)
                .Select(current => current.StockQuantity)
                .SingleAsync(cancellationToken)
            : await dbContext.Products.AsNoTracking()
                .Where(current => current.Id == command.ProductId)
                .Select(current => current.StockQuantity)
                .SingleAsync(cancellationToken);

        await dbContext.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        return new InventoryStockDto(
            product.Id,
            command.ProductVariantId,
            product.Name,
            variant?.Sku ?? product.Sku,
            currentStock);
    }

    public async Task<IReadOnlyList<InventoryStockDto>> GetLowStockAsync(
        int threshold,
        int limit,
        CancellationToken cancellationToken = default)
    {
        var products = await dbContext.Products.AsNoTracking()
            .Where(product => !product.Variants.Any(variant => variant.IsActive) &&
                              product.StockQuantity <= threshold)
            .OrderBy(product => product.StockQuantity)
            .ThenBy(product => product.Name)
            .Take(limit)
            .Select(product => new InventoryStockDto(
                product.Id,
                null,
                product.Name,
                product.Sku,
                product.StockQuantity))
            .ToListAsync(cancellationToken);

        var variants = await dbContext.ProductVariants.AsNoTracking()
            .Where(variant => variant.IsActive && variant.StockQuantity <= threshold)
            .OrderBy(variant => variant.StockQuantity)
            .ThenBy(variant => variant.Product!.Name)
            .Take(limit - products.Count)
            .Select(variant => new InventoryStockDto(
                variant.ProductId,
                variant.Id,
                variant.Product!.Name,
                variant.Sku,
                variant.StockQuantity))
            .ToListAsync(cancellationToken);
        return products.Concat(variants)
            .OrderBy(stock => stock.StockQuantity)
            .ThenBy(stock => stock.ProductName)
            .ThenBy(stock => stock.Sku)
            .Take(limit)
            .ToList();
    }

    public async Task<IReadOnlyList<InventoryMovementDto>> GetMovementsAsync(
        Guid? productId,
        Guid? productVariantId,
        int page,
        int pageSize,
        CancellationToken cancellationToken = default)
    {
        if (page is < 1 or > 1_000_000 || pageSize is < 1 or > 200 ||
            (productVariantId.HasValue && !productId.HasValue))
        {
            throw new ArgumentException("A valid page, page size, and optional product filter are required.");
        }

        var query = dbContext.StockMovements.AsNoTracking().AsQueryable();
        if (productId.HasValue)
        {
            query = query.Where(movement => movement.ProductId == productId.Value);
        }
        if (productVariantId.HasValue)
        {
            query = query.Where(movement => movement.ProductVariantId == productVariantId.Value);
        }

        return await query
            .OrderByDescending(movement => movement.CreatedAtUtc)
            .ThenByDescending(movement => movement.Id)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Select(movement => new InventoryMovementDto(
                movement.Id,
                movement.ProductId,
                movement.ProductVariantId,
                movement.QuantityDelta,
                movement.Type,
                movement.Reason,
                movement.ReferenceId,
                movement.CreatedByCustomerId,
                movement.CreatedAtUtc))
            .ToListAsync(cancellationToken);
    }

    public async Task<int> ExpireReservationsAsync(CancellationToken cancellationToken = default)
    {
        await using var transaction = await dbContext.Database.BeginTransactionAsync(
            System.Data.IsolationLevel.Serializable,
            cancellationToken);
        var now = DateTimeOffset.UtcNow;
        var reservations = await dbContext.StockReservations
            .Where(reservation => reservation.Status == "Reserved" && reservation.ExpiresAtUtc <= now)
            .OrderBy(reservation => reservation.ExpiresAtUtc)
            .Take(200)
            .ToListAsync(cancellationToken);
        if (reservations.Count == 0)
        {
            await transaction.CommitAsync(cancellationToken);
            return 0;
        }

        var orderIds = reservations.Select(reservation => reservation.OrderId).Distinct().ToList();
        var orders = await dbContext.Orders
            .Include(order => order.StatusHistory)
            .Include(order => order.Shipments).ThenInclude(shipment => shipment.StatusHistory)
            .Where(order => orderIds.Contains(order.Id))
            .ToDictionaryAsync(order => order.Id, cancellationToken);
        var capturedOrderIds = await dbContext.Payments.AsNoTracking()
            .Where(payment => orderIds.Contains(payment.OrderId) && payment.Status == "Captured")
            .Select(payment => payment.OrderId)
            .Distinct()
            .ToListAsync(cancellationToken);
        var captured = capturedOrderIds.ToHashSet();
        var expiredCount = 0;

        foreach (var reservation in reservations)
        {
            if (!orders.TryGetValue(reservation.OrderId, out var order))
            {
                throw new InvalidOperationException($"Stock reservation {reservation.Id} references a missing order.");
            }

            if (captured.Contains(order.Id))
            {
                reservation.Status = "Committed";
                reservation.UpdatedAtUtc = now;
                continue;
            }

            await RestoreReservationAsync(reservation, cancellationToken);
            reservation.Status = "Expired";
            reservation.UpdatedAtUtc = now;
            dbContext.StockMovements.Add(new StockMovement
            {
                Id = Guid.NewGuid(),
                ProductId = reservation.ProductId,
                ProductVariantId = reservation.ProductVariantId,
                QuantityDelta = reservation.Quantity,
                Type = "ReservationExpired",
                Reason = "Unpaid checkout inventory reservation expired.",
                ReferenceId = reservation.OrderId,
                CreatedAtUtc = now
            });
            expiredCount++;
        }

        foreach (var order in orders.Values.Where(order => !captured.Contains(order.Id)))
        {
            if (order.Status == "PendingPayment")
            {
                order.Status = "PaymentFailed";
                order.StatusHistory.Add(new OrderStatusHistory
                {
                    Id = Guid.NewGuid(),
                    Status = order.Status,
                    Description = "Inventory reservation expired before payment was confirmed.",
                    OccurredAtUtc = now
                });
            }

            foreach (var shipment in order.Shipments.Where(shipment =>
                         shipment.Status is "PendingPayment" or "Confirmed"))
            {
                shipment.Status = "Cancelled";
                shipment.StatusHistory.Add(new OrderShipmentStatusHistory
                {
                    Id = Guid.NewGuid(),
                    Status = shipment.Status,
                    Description = "Shipment cancelled because the unpaid inventory reservation expired.",
                    OccurredAtUtc = now
                });
            }
        }

        await dbContext.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return expiredCount;
    }

    private async Task RestoreReservationAsync(
        StockReservation reservation,
        CancellationToken cancellationToken)
    {
        if (reservation.ProductVariantId.HasValue)
        {
            var variantUpdated = await dbContext.ProductVariants
                .Where(variant => variant.Id == reservation.ProductVariantId.Value)
                .ExecuteUpdateAsync(
                    update => update.SetProperty(
                        variant => variant.StockQuantity,
                        variant => variant.StockQuantity + reservation.Quantity),
                    cancellationToken);
            var productUpdated = await dbContext.Products
                .Where(product => product.Id == reservation.ProductId)
                .ExecuteUpdateAsync(
                    update => update.SetProperty(
                        product => product.StockQuantity,
                        product => product.StockQuantity + reservation.Quantity),
                    cancellationToken);
            if (variantUpdated != 1 || productUpdated != 1)
            {
                throw new InvalidOperationException("Expired reservation inventory could not be restored consistently.");
            }

            return;
        }

        var updated = await dbContext.Products
            .Where(product => product.Id == reservation.ProductId)
            .ExecuteUpdateAsync(
                update => update.SetProperty(
                    product => product.StockQuantity,
                    product => product.StockQuantity + reservation.Quantity),
                cancellationToken);
        if (updated != 1)
        {
            throw new InvalidOperationException("Expired reservation inventory could not be restored.");
        }
    }
}
