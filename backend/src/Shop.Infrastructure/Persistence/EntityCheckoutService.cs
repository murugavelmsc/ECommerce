using Microsoft.EntityFrameworkCore;
using Shop.Application.Abstractions;
using Shop.Domain.Entities;
using Shop.Infrastructure.Notifications;
using System.ComponentModel.DataAnnotations;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace Shop.Infrastructure.Persistence;

public sealed class EntityCheckoutService(CommerceDbContext dbContext, ICartService cartService) : ICheckoutService
{
    private sealed record CheckoutLine(
        CartItemDto Item,
        Product Product,
        ProductVariant? Variant,
        decimal UnitPrice);

    private sealed record CartLines(
        CartSummaryDto Cart,
        IReadOnlyList<CheckoutLine> Items);

    private sealed record QuoteValues(
        string Currency,
        string CountryCode,
        decimal SubtotalAmount,
        decimal PromotionDiscountAmount,
        string? CouponCode,
        Guid ShippingOptionId,
        decimal ShippingAmount,
        string ShippingMethod,
        int EstimatedDeliveryDays,
        decimal TaxRatePercentage,
        decimal TaxAmount,
        decimal TotalAmount,
        Guid? PromotionId);

    public async Task<OrderSummaryDto> PlaceOrderAsync(CheckoutRequest request, CancellationToken cancellationToken = default)
    {
        if (request.CustomerId == Guid.Empty)
        {
            throw new InvalidOperationException("CustomerId is required.");
        }

        if (string.IsNullOrWhiteSpace(request.Email) ||
            request.Email.Length > 320 ||
            !new EmailAddressAttribute().IsValid(request.Email) ||
            string.IsNullOrWhiteSpace(request.ShippingAddress) ||
            request.ShippingAddress.Length > 1000 ||
            string.IsNullOrWhiteSpace(request.PaymentMethod) ||
            string.IsNullOrWhiteSpace(request.PaymentProvider))
        {
            throw new InvalidOperationException("Email, shipping address, payment method, and payment provider are required.");
        }

        var idempotencyKey = ValidateIdempotencyKey(request.IdempotencyKey);
        var fingerprint = CreateRequestFingerprint(request);
        var existingOrder = await FindIdempotentOrderAsync(
            request.CustomerId,
            idempotencyKey,
            cancellationToken);
        if (existingOrder is not null)
        {
            return GetIdempotentReplay(existingOrder, fingerprint);
        }

        try
        {
            return await PlaceOrderCoreAsync(request, idempotencyKey, fingerprint, cancellationToken);
        }
        catch (DbUpdateException)
        {
            var concurrentOrder = await FindIdempotentOrderAsync(
                request.CustomerId,
                idempotencyKey,
                cancellationToken);
            if (concurrentOrder is null)
            {
                throw;
            }

            return GetIdempotentReplay(concurrentOrder, fingerprint);
        }
    }

    private async Task<OrderSummaryDto> PlaceOrderCoreAsync(
        CheckoutRequest request,
        string idempotencyKey,
        string fingerprint,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(request.Email))
        {
            throw new InvalidOperationException("Email is required.");
        }

        if (!request.TermsAccepted)
        {
            throw new InvalidOperationException("Confirm the delivery details and accept the purchase terms before placing the order.");
        }

        if (!request.ShippingOptionId.HasValue)
        {
            throw new InvalidOperationException("Choose an available delivery method before placing the order.");
        }

        if (string.IsNullOrWhiteSpace(request.ShippingAddress))
        {
            throw new InvalidOperationException("Shipping address is required.");
        }

        await using var transaction = await dbContext.Database.BeginTransactionAsync(
            System.Data.IsolationLevel.Serializable,
            cancellationToken);
        var concurrentRequest = await FindIdempotentOrderAsync(
            request.CustomerId,
            idempotencyKey,
            cancellationToken);
        if (concurrentRequest is not null)
        {
            await transaction.RollbackAsync(cancellationToken);
            return GetIdempotentReplay(concurrentRequest, fingerprint);
        }

        CustomerAddress? savedAddress = null;
        if (request.AddressId.HasValue)
        {
            savedAddress = await dbContext.CustomerAddresses.AsNoTracking()
                .FirstOrDefaultAsync(
                    address => address.Id == request.AddressId.Value && address.CustomerId == request.CustomerId,
                    cancellationToken);
            if (savedAddress is null)
            {
                throw new InvalidOperationException("The selected delivery address was not found.");
            }
        }

        var validatedCart = await LoadValidatedCartLinesAsync(request.CustomerId, cancellationToken);
        var cart = validatedCart.Cart;
        var cartLines = validatedCart.Items;
        var products = cartLines.Select(line => line.Product).DistinctBy(product => product.Id).ToList();
        var productsById = products.ToDictionary(product => product.Id);
        var countryCode = NormalizeCountryCode(savedAddress?.CountryCode ?? request.CountryCode);

        var quote = await CalculateQuoteAsync(
            request.CustomerId,
            countryCode,
            cart.Currency,
            cartLines.Sum(line => line.UnitPrice * line.Item.Quantity),
            request.CouponCode,
            request.ShippingOptionId,
            reservePromotion: true,
            cancellationToken);
        var totalAmount = quote.TotalAmount;
        var estimatedDeliveryAtUtc = DateTimeOffset.UtcNow.AddDays(
            Math.Max(
                products.Count == 0 ? 5 : products.Max(product => product.EstimatedDeliveryDays),
                quote.EstimatedDeliveryDays));
        var status = string.Equals(request.PaymentMethod, "CashOnDelivery", StringComparison.Ordinal)
            ? "Confirmed"
            : "PendingPayment";
        var shippingAddress = savedAddress is null
            ? request.ShippingAddress
            : FormatAddress(savedAddress);
        var createdAtUtc = DateTimeOffset.UtcNow;
        var orderItems = cartLines.Select(line =>
            {
                return new OrderItem
                {
                    Id = Guid.NewGuid(),
                    ProductId = line.Item.ProductId,
                    ProductVariantId = line.Variant?.Id,
                    ProductName = line.Product.Name,
                    VariantName = line.Variant?.Name,
                    VariantSku = line.Variant?.Sku,
                    Sku = line.Variant?.Sku ?? line.Product.Sku,
                    UnitPrice = line.UnitPrice,
                    OriginalUnitPrice = line.Variant?.Price ?? line.Product.Price,
                    Quantity = line.Item.Quantity,
                    Currency = line.Product.Currency,
                    SellerName = line.Product.SellerName,
                    SellerContactEmail = line.Product.SellerContactEmail
                };
            }).ToList();
        AllocateOrderLinePricing(orderItems, quote);
        var shipments = orderItems
            .GroupBy(item => new { item.SellerName, item.SellerContactEmail })
            .Select(group =>
            {
                var shipment = new OrderShipment
                {
                    Id = Guid.NewGuid(),
                    SellerName = group.Key.SellerName,
                    SellerContactEmail = group.Key.SellerContactEmail,
                    Status = status,
                    EstimatedDeliveryAtUtc = DateTimeOffset.UtcNow.AddDays(
                        Math.Max(
                            group.Max(item => productsById[item.ProductId].EstimatedDeliveryDays),
                            quote.EstimatedDeliveryDays)),
                    CreatedAtUtc = createdAtUtc,
                    Items = group.Select(item => new OrderShipmentItem
                    {
                        ShipmentId = Guid.Empty,
                        OrderItemId = item.Id,
                        Quantity = item.Quantity,
                        OrderItem = item
                    }).ToList(),
                    StatusHistory =
                    [
                        new OrderShipmentStatusHistory
                        {
                            Id = Guid.NewGuid(),
                            Status = status,
                            Description = string.Equals(request.PaymentMethod, "CashOnDelivery", StringComparison.Ordinal)
                                ? "Order placed with payment due on delivery."
                                : "Order placed; payment is required before fulfillment.",
                            OccurredAtUtc = createdAtUtc
                        }
                    ]
                };
                foreach (var shipmentItem in shipment.Items)
                {
                    shipmentItem.Shipment = shipment;
                }

                return shipment;
            }).ToList();
        var order = new Order
        {
            Id = Guid.NewGuid(),
            OrderNumber = $"SO-{DateTime.UtcNow:yyyyMMdd}-{Guid.NewGuid().ToString("N")[..8].ToUpperInvariant()}",
            CustomerId = request.CustomerId,
            Email = request.Email,
            ShippingAddress = shippingAddress,
            Status = status,
            TotalAmount = totalAmount,
            SubtotalAmount = quote.SubtotalAmount,
            PromotionDiscountAmount = quote.PromotionDiscountAmount,
            CouponCode = quote.CouponCode,
            ShippingAmount = quote.ShippingAmount,
            TaxRatePercentage = quote.TaxRatePercentage,
            TaxAmount = quote.TaxAmount,
            Currency = cart.Currency,
            ShippingOptionId = quote.ShippingOptionId,
            ShippingMethod = quote.ShippingMethod,
            IdempotencyKey = idempotencyKey,
            RequestFingerprint = fingerprint,
            TermsAcceptedAtUtc = createdAtUtc,
            PaymentMethod = request.PaymentMethod,
            PaymentProvider = request.PaymentProvider,
            ShippingRecipientName = savedAddress?.RecipientName,
            ShippingPhone = savedAddress?.Phone,
            DestinationCountryCode = quote.CountryCode,
            DestinationCurrencyPreference = savedAddress?.CurrencyPreference ?? cart.Currency,
            EstimatedDeliveryAtUtc = estimatedDeliveryAtUtc,
            CreatedAtUtc = createdAtUtc,
            Items = orderItems,
            Shipments = shipments,
            StatusHistory =
            [
                new OrderStatusHistory
                {
                    Id = Guid.NewGuid(),
                    Status = status,
                    Description = string.Equals(request.PaymentMethod, "CashOnDelivery", StringComparison.Ordinal)
                        ? "Order placed; payment is due on delivery."
                        : "Order placed; payment is required before fulfillment.",
                    OccurredAtUtc = createdAtUtc
                }
            ]
        };

        foreach (var lineGroup in cartLines.GroupBy(line => new { line.Item.ProductId, VariantId = line.Variant?.Id }))
        {
            var quantity = lineGroup.Sum(line => line.Item.Quantity);
            var variantId = lineGroup.Key.VariantId;
            var affectedRows = variantId.HasValue
                ? await dbContext.ProductVariants
                    .Where(variant => variant.Id == variantId.Value &&
                                      variant.IsActive &&
                                      variant.StockQuantity >= quantity &&
                                      dbContext.Products.Any(product =>
                                          product.Id == variant.ProductId &&
                                          product.IsActive &&
                                          product.PublicationStatus == "Published" &&
                                          product.Category != null &&
                                          product.Category.IsActive))
                    .ExecuteUpdateAsync(
                        update => update.SetProperty(
                            variant => variant.StockQuantity,
                            variant => variant.StockQuantity - quantity),
                        cancellationToken)
                : await dbContext.Products
                    .Where(product => product.Id == lineGroup.Key.ProductId &&
                                      product.IsActive &&
                                      product.PublicationStatus == "Published" &&
                                      product.StockQuantity >= quantity)
                    .ExecuteUpdateAsync(
                        update => update.SetProperty(
                            product => product.StockQuantity,
                            product => product.StockQuantity - quantity),
                        cancellationToken);
            if (affectedRows != 1)
            {
                throw new InvalidOperationException("Inventory changed during checkout. Refresh your cart and try again.");
            }

            if (variantId.HasValue)
            {
                var aggregateUpdated = await dbContext.Products
                    .Where(product => product.Id == lineGroup.Key.ProductId &&
                                      product.StockQuantity >= quantity)
                    .ExecuteUpdateAsync(
                        update => update.SetProperty(
                            product => product.StockQuantity,
                            product => product.StockQuantity - quantity),
                        cancellationToken);
                if (aggregateUpdated != 1)
                {
                    throw new InvalidOperationException("Product inventory summary is inconsistent. Contact store support.");
                }
            }

            dbContext.StockMovements.Add(new StockMovement
            {
                Id = Guid.NewGuid(),
                ProductId = lineGroup.Key.ProductId,
                ProductVariantId = variantId,
                QuantityDelta = -quantity,
                Type = "ReservationCreated",
                Reason = "Inventory reserved for checkout.",
                ReferenceId = order.Id,
                CreatedAtUtc = createdAtUtc
            });
        }

        dbContext.Orders.Add(order);
        var reservationStatus = string.Equals(
            request.PaymentMethod,
            "CashOnDelivery",
            StringComparison.OrdinalIgnoreCase)
            ? "Committed"
            : "Reserved";
        foreach (var orderItem in orderItems)
        {
            dbContext.StockReservations.Add(new StockReservation
            {
                Id = Guid.NewGuid(),
                OrderId = order.Id,
                OrderItemId = orderItem.Id,
                ProductId = orderItem.ProductId,
                ProductVariantId = orderItem.ProductVariantId,
                Quantity = orderItem.Quantity,
                Status = reservationStatus,
                ExpiresAtUtc = createdAtUtc.AddMinutes(30),
                CreatedAtUtc = createdAtUtc
            });
        }
        if (quote.PromotionId.HasValue)
        {
            dbContext.CouponRedemptions.Add(new CouponRedemption
            {
                Id = Guid.NewGuid(),
                PromotionId = quote.PromotionId.Value,
                CustomerId = request.CustomerId,
                OrderId = order.Id,
                DiscountAmount = quote.PromotionDiscountAmount,
                RedeemedAtUtc = createdAtUtc
            });
        }
        var storedCart = await dbContext.Carts
            .Include(current => current.Items)
            .FirstOrDefaultAsync(current => current.CustomerId == request.CustomerId, cancellationToken);
        if (storedCart is not null)
        {
            dbContext.CartItems.RemoveRange(storedCart.Items);
            storedCart.UpdatedAtUtc = DateTimeOffset.UtcNow;
        }

        NotificationOutbox.Enqueue(
            dbContext,
            "OrderConfirmation",
            order.Email,
            new Dictionary<string, string>
            {
                ["orderNumber"] = order.OrderNumber,
                ["currency"] = order.Currency,
                ["totalAmount"] = order.TotalAmount.ToString("F2", System.Globalization.CultureInfo.InvariantCulture),
                ["estimatedDelivery"] = order.EstimatedDeliveryAtUtc?.ToString("u") ?? "To be confirmed"
            },
            createdAtUtc);
        await dbContext.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return Map(order);
    }

    public async Task<PricingQuoteDto> GetPricingQuoteAsync(
        PricingQuoteRequest request,
        CancellationToken cancellationToken = default)
    {
        if (request.CustomerId == Guid.Empty)
        {
            throw new InvalidOperationException("CustomerId is required.");
        }

        var countryCode = NormalizeCountryCode(request.CountryCode);
        var cart = await LoadValidatedCartLinesAsync(request.CustomerId, cancellationToken);
        var subtotal = cart.Items.Sum(line => line.UnitPrice * line.Item.Quantity);
        var quote = await CalculateQuoteAsync(
            request.CustomerId,
            countryCode,
            cart.Cart.Currency,
            subtotal,
            request.CouponCode,
            request.ShippingOptionId,
            reservePromotion: false,
            cancellationToken);
        return new PricingQuoteDto(
            quote.Currency,
            quote.CountryCode,
            quote.SubtotalAmount,
            quote.PromotionDiscountAmount,
            quote.CouponCode,
            quote.ShippingAmount,
            quote.ShippingOptionId,
            quote.ShippingMethod,
            quote.EstimatedDeliveryDays,
            quote.TaxRatePercentage,
            quote.TaxAmount,
            quote.TotalAmount);
    }

    public async Task<PricingQuoteDto> ValidateCheckoutAsync(
        CheckoutValidationRequest request,
        CancellationToken cancellationToken = default)
    {
        if (request.CustomerId == Guid.Empty)
        {
            throw new InvalidOperationException("CustomerId is required.");
        }

        if (!request.ShippingOptionId.HasValue)
        {
            throw new InvalidOperationException("Choose a delivery method before validating checkout.");
        }

        CustomerAddress? address = null;
        if (request.AddressId.HasValue)
        {
            address = await dbContext.CustomerAddresses.AsNoTracking()
                .FirstOrDefaultAsync(
                    current => current.Id == request.AddressId.Value &&
                               current.CustomerId == request.CustomerId,
                    cancellationToken);
            if (address is null)
            {
                throw new InvalidOperationException("The selected delivery address was not found.");
            }
        }

        var countryCode = NormalizeCountryCode(address?.CountryCode ?? request.CountryCode);
        var cart = await LoadValidatedCartLinesAsync(request.CustomerId, cancellationToken);
        await EnsureInventoryAvailableAsync(cart.Items, cancellationToken);
        return await GetPricingQuoteAsync(
            new PricingQuoteRequest(
                request.CustomerId,
                countryCode,
                request.CouponCode,
                request.ShippingOptionId),
            cancellationToken);
    }

    private async Task<CartLines> LoadValidatedCartLinesAsync(
        Guid customerId,
        CancellationToken cancellationToken)
    {
        var cart = await cartService.GetCartAsync(customerId, cancellationToken);
        if (cart.Items.Count == 0)
        {
            throw new InvalidOperationException("Cart is empty.");
        }

        if (cart.Items.Any(item => !string.Equals(item.Currency, cart.Currency, StringComparison.OrdinalIgnoreCase)))
        {
            throw new InvalidOperationException("A cart cannot contain products priced in different currencies.");
        }

        var productIds = cart.Items.Select(item => item.ProductId).Distinct().ToList();
        var products = await dbContext.Products.AsNoTracking()
            .Include(product => product.Category)
            .Include(product => product.Variants)
            .Where(product => productIds.Contains(product.Id))
            .ToListAsync(cancellationToken);
        var productsById = products.ToDictionary(product => product.Id);
        var lines = new List<CheckoutLine>();
        foreach (var item in cart.Items)
        {
            if (!productsById.TryGetValue(item.ProductId, out var product) ||
                !product.IsActive ||
                product.PublicationStatus != "Published" ||
                product.Category?.IsActive != true)
            {
                throw new InvalidOperationException($"Product {item.ProductName} is no longer available.");
            }

            if (!string.Equals(product.Currency, cart.Currency, StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidOperationException("A cart cannot contain products priced in different currencies.");
            }

            var variant = item.ProductVariantId.HasValue
                ? product.Variants.FirstOrDefault(current =>
                    current.Id == item.ProductVariantId.Value && current.IsActive)
                : null;
            if (item.ProductVariantId.HasValue && variant is null)
            {
                throw new InvalidOperationException($"The selected variant for {product.Name} is no longer available.");
            }

            if (!item.ProductVariantId.HasValue && product.Variants.Any(current => current.IsActive))
            {
                throw new InvalidOperationException($"Select an available variant for {product.Name}.");
            }

            lines.Add(new CheckoutLine(item, product, variant, GetEffectivePrice(product, variant)));
        }

        return new CartLines(cart, lines);
    }

    private async Task EnsureInventoryAvailableAsync(
        IReadOnlyList<CheckoutLine> items,
        CancellationToken cancellationToken)
    {
        foreach (var group in items.GroupBy(line => new
                 {
                     line.Item.ProductId,
                     VariantId = line.Variant?.Id
                 }))
        {
            var quantity = group.Sum(line => line.Item.Quantity);
            var availableQuantity = group.Key.VariantId.HasValue
                ? await dbContext.ProductVariants.AsNoTracking()
                    .Where(variant => variant.Id == group.Key.VariantId.Value && variant.IsActive)
                    .Select(variant => (int?)variant.StockQuantity)
                    .SingleOrDefaultAsync(cancellationToken)
                : await dbContext.Products.AsNoTracking()
                    .Where(product => product.Id == group.Key.ProductId)
                    .Select(product => (int?)product.StockQuantity)
                    .SingleOrDefaultAsync(cancellationToken);

            if (!availableQuantity.HasValue || availableQuantity.Value < quantity)
            {
                throw new InvalidOperationException(
                    $"Insufficient inventory for {group.First().Product.Name}. Refresh your cart and try again.");
            }

            if (group.Key.VariantId.HasValue)
            {
                var aggregateQuantity = await dbContext.Products.AsNoTracking()
                    .Where(product => product.Id == group.Key.ProductId)
                    .Select(product => (int?)product.StockQuantity)
                    .SingleOrDefaultAsync(cancellationToken);
                if (!aggregateQuantity.HasValue || aggregateQuantity.Value < quantity)
                {
                    throw new InvalidOperationException(
                        $"Insufficient inventory for {group.First().Product.Name}. Refresh your cart and try again.");
                }
            }
        }
    }

    private async Task<QuoteValues> CalculateQuoteAsync(
        Guid customerId,
        string countryCode,
        string currency,
        decimal subtotal,
        string? couponCode,
        Guid? shippingOptionId,
        bool reservePromotion,
        CancellationToken cancellationToken)
    {
        var taxRule = await dbContext.TaxRules.AsNoTracking().FirstOrDefaultAsync(
            rule => rule.CountryCode == countryCode &&
                    rule.Currency == currency &&
                    rule.IsActive,
            cancellationToken)
            ?? throw new InvalidOperationException(
                $"No active tax and shipping rule is configured for {countryCode} and {currency}.");

        var shippingOptionQuery = dbContext.ShippingOptions.AsNoTracking()
            .Where(option => option.CountryCode == countryCode &&
                             option.Currency == currency &&
                             option.IsActive);
        var shippingOption = shippingOptionId.HasValue
            ? await shippingOptionQuery.FirstOrDefaultAsync(
                option => option.Id == shippingOptionId.Value,
                cancellationToken)
            : await shippingOptionQuery
                .OrderBy(option => option.Fee)
                .ThenBy(option => option.Name)
                .FirstOrDefaultAsync(cancellationToken);
        if (shippingOption is null)
        {
            throw new InvalidOperationException(
                shippingOptionId.HasValue
                    ? "The selected delivery method is no longer available for this destination."
                    : $"No active delivery methods are configured for {countryCode} and {currency}.");
        }

        Promotion? promotion = null;
        var promotionDiscount = 0m;
        if (!string.IsNullOrWhiteSpace(couponCode))
        {
            var normalizedCode = NormalizeCouponCode(couponCode);
            promotion = await dbContext.Promotions.FirstOrDefaultAsync(
                current => current.NormalizedCode == normalizedCode &&
                           current.IsActive &&
                           current.StartsAtUtc <= DateTimeOffset.UtcNow &&
                           (current.EndsAtUtc == null || current.EndsAtUtc > DateTimeOffset.UtcNow),
                cancellationToken)
                ?? throw new InvalidOperationException("This coupon is invalid, inactive, or expired.");

            if (!string.Equals(promotion.Currency, currency, StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidOperationException("This coupon is not valid for the cart currency.");
            }

            if (subtotal < promotion.MinimumSubtotal)
            {
                throw new InvalidOperationException(
                    $"This coupon requires a minimum item subtotal of {currency} {promotion.MinimumSubtotal:F2}.");
            }

            if (reservePromotion)
            {
                var now = DateTimeOffset.UtcNow;
                var reserved = await dbContext.Promotions
                    .Where(current => current.Id == promotion.Id &&
                                      current.IsActive &&
                                      current.StartsAtUtc <= now &&
                                      (current.EndsAtUtc == null || current.EndsAtUtc > now) &&
                                      (current.MaximumRedemptions == null ||
                                       current.RedemptionCount < current.MaximumRedemptions))
                    .ExecuteUpdateAsync(
                        updates => updates.SetProperty(
                            current => current.RedemptionCount,
                            current => current.RedemptionCount + 1),
                    cancellationToken);
                if (reserved != 1)
                {
                    throw new InvalidOperationException("This coupon has reached its redemption limit.");
                }
            }
            else if (promotion.MaximumRedemptions.HasValue &&
                     promotion.RedemptionCount >= promotion.MaximumRedemptions.Value)
            {
                throw new InvalidOperationException("This coupon has reached its redemption limit.");
            }

            var customerRedemptions = await dbContext.CouponRedemptions.CountAsync(
                redemption => redemption.PromotionId == promotion.Id &&
                              redemption.CustomerId == customerId,
                cancellationToken);
            if (customerRedemptions >= promotion.MaximumRedemptionsPerCustomer)
            {
                throw new InvalidOperationException("You have already used this coupon the maximum number of times.");
            }

            promotionDiscount = promotion.DiscountType == "Percentage"
                ? RoundMoney(subtotal * promotion.DiscountValue / 100)
                : Math.Min(subtotal, promotion.DiscountValue);
        }

        var shipping = shippingOption.Fee;
        var tax = RoundMoney((subtotal - promotionDiscount + shipping) * taxRule.TaxRatePercentage / 100);
        return new QuoteValues(
            currency,
            countryCode,
            RoundMoney(subtotal),
            promotionDiscount,
            promotion?.Code,
            shippingOption.Id,
            shipping,
            shippingOption.Name,
            shippingOption.EstimatedDeliveryDays,
            taxRule.TaxRatePercentage,
            tax,
            RoundMoney(subtotal - promotionDiscount + shipping + tax),
            promotion?.Id);
    }

    private static string NormalizeCountryCode(string? countryCode)
    {
        if (string.IsNullOrWhiteSpace(countryCode) ||
            countryCode.Trim().Length != 2 ||
            !countryCode.Trim().All(char.IsAsciiLetter))
        {
            throw new InvalidOperationException("A two-letter destination country code is required.");
        }

        return countryCode.Trim().ToUpperInvariant();
    }

    private static string NormalizeCouponCode(string couponCode)
    {
        var normalized = couponCode.Trim().ToUpperInvariant();
        if (normalized.Length is 0 or > 40 ||
            normalized.Any(character => !char.IsAsciiLetterOrDigit(character) && character is not '-' and not '_'))
        {
            throw new InvalidOperationException("Coupon code format is invalid.");
        }

        return normalized;
    }

    private static decimal RoundMoney(decimal amount) =>
        decimal.Round(amount, 2, MidpointRounding.AwayFromZero);

    public async Task<IReadOnlyList<OrderSummaryDto>> GetOrdersAsync(Guid customerId, CancellationToken cancellationToken = default)
    {
        var orders = await dbContext.Orders.AsNoTracking()
            .Include(order => order.Items)
            .Include(order => order.Adjustments)
            .Include(order => order.StatusHistory)
            .Include(order => order.Shipments).ThenInclude(shipment => shipment.Items).ThenInclude(item => item.OrderItem)
            .Include(order => order.Shipments).ThenInclude(shipment => shipment.StatusHistory)
            .Where(order => order.CustomerId == customerId)
            .OrderByDescending(order => order.CreatedAtUtc)
            .ToListAsync(cancellationToken);
        return orders.Select(Map).ToList();
    }

    public async Task<OrderSummaryDto?> GetOrderAsync(Guid orderId, CancellationToken cancellationToken = default)
    {
        var order = await dbContext.Orders.AsNoTracking()
            .Include(current => current.Items)
            .Include(current => current.Adjustments)
            .Include(current => current.StatusHistory)
            .Include(current => current.Shipments).ThenInclude(shipment => shipment.Items).ThenInclude(item => item.OrderItem)
            .Include(current => current.Shipments).ThenInclude(shipment => shipment.StatusHistory)
            .FirstOrDefaultAsync(current => current.Id == orderId, cancellationToken);
        return order is null ? null : Map(order);
    }

    public async Task<OrderSummaryDto?> GetOrderAsync(
        Guid orderId,
        Guid customerId,
        CancellationToken cancellationToken = default)
    {
        var order = await dbContext.Orders.AsNoTracking()
            .Include(current => current.Items)
            .Include(current => current.Adjustments)
            .Include(current => current.StatusHistory)
            .Include(current => current.Shipments).ThenInclude(shipment => shipment.Items).ThenInclude(item => item.OrderItem)
            .Include(current => current.Shipments).ThenInclude(shipment => shipment.StatusHistory)
            .FirstOrDefaultAsync(
                current => current.Id == orderId && current.CustomerId == customerId,
                cancellationToken);
        return order is null ? null : Map(order);
    }

    public async Task<OrderSummaryDto> CancelOrderAsync(
        Guid orderId,
        Guid customerId,
        CancellationToken cancellationToken = default)
    {
        await using var transaction = await dbContext.Database.BeginTransactionAsync(
            System.Data.IsolationLevel.Serializable,
            cancellationToken);
        var order = await dbContext.Orders.Include(current => current.Items)
            .Include(current => current.Adjustments)
            .Include(current => current.StatusHistory)
            .Include(current => current.Shipments).ThenInclude(shipment => shipment.Items).ThenInclude(item => item.OrderItem)
            .Include(current => current.Shipments).ThenInclude(shipment => shipment.StatusHistory)
            .FirstOrDefaultAsync(current => current.Id == orderId, cancellationToken)
            ?? throw new KeyNotFoundException("Order not found.");
        if (order.CustomerId != customerId)
        {
            throw new UnauthorizedAccessException("You can only cancel your own orders.");
        }

        if (!string.Equals(order.Status, "PendingPayment", StringComparison.OrdinalIgnoreCase) &&
            !string.Equals(order.Status, "PaymentFailed", StringComparison.OrdinalIgnoreCase) &&
            !string.Equals(order.Status, "Confirmed", StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException("This order can no longer be cancelled.");
        }

        var activePaymentExists = await dbContext.Payments.AsNoTracking()
            .AnyAsync(payment =>
                payment.OrderId == orderId &&
                payment.Status != "Failed" &&
                payment.Status != "Cancelled" &&
                payment.Status != "InitiationFailed",
                cancellationToken);
        if (activePaymentExists)
        {
            throw new InvalidOperationException(
                "The online payment attempt must be confirmed as failed or cancelled before this order can be cancelled.");
        }

        await RestoreOrderInventoryAsync(order.Id, GetRestockItems(order), cancellationToken);
        order.Status = "Cancelled";
        order.StatusHistory.Add(new OrderStatusHistory
        {
            Id = Guid.NewGuid(),
            Status = order.Status,
            Description = "Order cancelled by customer.",
            OccurredAtUtc = DateTimeOffset.UtcNow
        });
        foreach (var shipment in order.Shipments.Where(shipment =>
                     !string.Equals(shipment.Status, "Delivered", StringComparison.OrdinalIgnoreCase) &&
                     !string.Equals(shipment.Status, "Cancelled", StringComparison.OrdinalIgnoreCase) &&
                     !string.Equals(shipment.Status, "Refunded", StringComparison.OrdinalIgnoreCase)))
        {
            shipment.Status = "Cancelled";
            shipment.StatusHistory.Add(new OrderShipmentStatusHistory
            {
                Id = Guid.NewGuid(),
                Status = shipment.Status,
                Description = "Shipment cancelled with the order.",
                OccurredAtUtc = DateTimeOffset.UtcNow
            });
        }

        NotificationOutbox.Enqueue(
            dbContext,
            "OrderCancellation",
            order.Email,
            new Dictionary<string, string>
            {
                ["orderNumber"] = order.OrderNumber
            });
        await dbContext.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return Map(order);
    }

    public async Task<IReadOnlyList<OrderSummaryDto>> GetAllOrdersAsync(CancellationToken cancellationToken = default)
    {
        var orders = await dbContext.Orders.AsNoTracking()
            .Include(order => order.Items)
            .Include(order => order.Adjustments)
            .Include(order => order.StatusHistory)
            .Include(order => order.Shipments).ThenInclude(shipment => shipment.Items).ThenInclude(item => item.OrderItem)
            .Include(order => order.Shipments).ThenInclude(shipment => shipment.StatusHistory)
            .OrderByDescending(order => order.CreatedAtUtc)
            .ToListAsync(cancellationToken);
        return orders.Select(Map).ToList();
    }

    public async Task<OrderSummaryDto> UpdateOrderStatusAsync(
        Guid orderId,
        OrderFulfillmentUpdate update,
        CancellationToken cancellationToken = default)
    {
        await using var transaction = await dbContext.Database.BeginTransactionAsync(
            System.Data.IsolationLevel.Serializable,
            cancellationToken);
        var order = await dbContext.Orders.Include(current => current.Items)
            .Include(current => current.Adjustments)
            .Include(current => current.StatusHistory)
            .Include(current => current.Shipments).ThenInclude(shipment => shipment.Items).ThenInclude(item => item.OrderItem)
            .Include(current => current.Shipments).ThenInclude(shipment => shipment.StatusHistory)
            .FirstOrDefaultAsync(current => current.Id == orderId, cancellationToken)
            ?? throw new InvalidOperationException("Order not found.");
        var targetStatus = NormalizeFulfillmentStatus(update.Status);
        if (targetStatus is not null &&
            !IsAllowedOrderTransition(order.Status, targetStatus))
        {
            throw new InvalidOperationException(
                $"Order cannot transition from {order.Status} to {targetStatus}.");
        }

        var releasesInventory = targetStatus == "Cancelled";
        if (releasesInventory)
        {
            var activePaymentExists = await dbContext.Payments.AsNoTracking()
                .AnyAsync(payment =>
                    payment.OrderId == orderId &&
                    payment.Status != "Failed" &&
                    payment.Status != "Cancelled" &&
                    payment.Status != "InitiationFailed",
                    cancellationToken);
            if (activePaymentExists)
            {
                throw new InvalidOperationException(
                    "An online payment attempt must be confirmed as failed or cancelled before this order can be cancelled.");
            }

            await RestoreOrderInventoryAsync(order.Id, GetRestockItems(order), cancellationToken);
        }

        if (targetStatus is not null)
        {
            order.Status = targetStatus;
            if (order.Status is "Processing" or "Shipped" or "Delivered")
            {
                foreach (var shipment in order.Shipments.Where(shipment =>
                             !string.Equals(shipment.Status, order.Status, StringComparison.OrdinalIgnoreCase)))
                {
                    shipment.Status = order.Status;
                    shipment.StatusHistory.Add(new OrderShipmentStatusHistory
                    {
                        Id = Guid.NewGuid(),
                        Status = shipment.Status,
                        Description = $"Shipment status updated to {shipment.Status.ToLowerInvariant()} with the order.",
                        OccurredAtUtc = DateTimeOffset.UtcNow
                    });
                }
            }
            else if (string.Equals(order.Status, "Cancelled", StringComparison.OrdinalIgnoreCase))
            {
                foreach (var shipment in order.Shipments.Where(shipment =>
                             !string.Equals(shipment.Status, "Cancelled", StringComparison.OrdinalIgnoreCase)))
                {
                    shipment.Status = "Cancelled";
                    shipment.StatusHistory.Add(new OrderShipmentStatusHistory
                    {
                        Id = Guid.NewGuid(),
                        Status = shipment.Status,
                        Description = "Shipment cancelled with the order.",
                        OccurredAtUtc = DateTimeOffset.UtcNow
                    });
                }
            }
        }

        if (update.CarrierName is not null)
        {
            order.CarrierName = NullIfBlank(update.CarrierName);
        }

        if (update.TrackingNumber is not null)
        {
            order.TrackingNumber = NullIfBlank(update.TrackingNumber);
        }

        if (update.TrackingUrl is not null)
        {
            order.TrackingUrl = NullIfBlank(update.TrackingUrl);
        }
        order.EstimatedDeliveryAtUtc = update.EstimatedDeliveryAtUtc ?? order.EstimatedDeliveryAtUtc;
        order.StatusHistory.Add(new OrderStatusHistory
        {
            Id = Guid.NewGuid(),
            Status = order.Status,
            Description = string.IsNullOrWhiteSpace(update.Description)
                ? $"Order status updated to {order.Status}."
                : update.Description.Trim(),
            Location = NullIfBlank(update.Location),
            OccurredAtUtc = DateTimeOffset.UtcNow
        });
        var shipmentStatuses = order.Shipments
            .Select(current => current.Status)
            .ToList();
        var aggregateStatus = shipmentStatuses.All(status =>
                string.Equals(status, "Delivered", StringComparison.OrdinalIgnoreCase))
            ? "Delivered"
            : shipmentStatuses.All(status =>
                string.Equals(status, "Shipped", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(status, "Delivered", StringComparison.OrdinalIgnoreCase))
                ? "Shipped"
                : shipmentStatuses.Any(status =>
                    string.Equals(status, "Processing", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(status, "Shipped", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(status, "Delivered", StringComparison.OrdinalIgnoreCase))
                    ? "Processing"
                    : order.Status;
        if (!string.Equals(order.Status, aggregateStatus, StringComparison.OrdinalIgnoreCase) &&
            IsAllowedOrderTransition(order.Status, aggregateStatus))
        {
            order.Status = aggregateStatus;
            order.StatusHistory.Add(new OrderStatusHistory
            {
                Id = Guid.NewGuid(),
                Status = aggregateStatus,
                Description = $"Order status updated to {aggregateStatus} from shipment progress.",
                OccurredAtUtc = DateTimeOffset.UtcNow
            });
        }
        await dbContext.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return Map(order);
    }

    public async Task<OrderSummaryDto> UpdateShipmentAsync(
        Guid orderId,
        Guid shipmentId,
        ShipmentFulfillmentUpdate update,
        CancellationToken cancellationToken = default)
    {
        await using var transaction = await dbContext.Database.BeginTransactionAsync(
            System.Data.IsolationLevel.Serializable,
            cancellationToken);
        var order = await dbContext.Orders
            .Include(current => current.Items)
            .Include(current => current.Adjustments)
            .Include(current => current.StatusHistory)
            .Include(current => current.Shipments).ThenInclude(shipment => shipment.Items).ThenInclude(item => item.OrderItem)
            .Include(current => current.Shipments).ThenInclude(shipment => shipment.StatusHistory)
            .FirstOrDefaultAsync(current => current.Id == orderId, cancellationToken)
            ?? throw new KeyNotFoundException("Order not found.");
        var shipment = order.Shipments.FirstOrDefault(current => current.Id == shipmentId)
            ?? throw new KeyNotFoundException("Shipment not found.");
        var targetStatus = NormalizeFulfillmentStatus(update.Status);
        if (targetStatus is null || !IsAllowedShipmentTransition(shipment.Status, targetStatus))
        {
            throw new InvalidOperationException(
                $"Shipment cannot transition from {shipment.Status} to {update.Status}.");
        }
        if (targetStatus == "Processing" &&
            shipment.Status != targetStatus &&
            order.Status is not ("Paid" or "Confirmed" or "Processing"))
        {
            throw new InvalidOperationException("Shipment processing requires a paid or confirmed order.");
        }
        if (targetStatus is "Shipped" or "Delivered" &&
            shipment.Status != targetStatus &&
            order.Status is not ("Paid" or "Confirmed" or "Processing" or "Shipped"))
        {
            throw new InvalidOperationException("Shipment dispatch requires a paid or confirmed order.");
        }
        if (update.OccurredAtUtc.HasValue &&
            shipment.StatusHistory.Any(history => history.OccurredAtUtc > update.OccurredAtUtc.Value))
        {
            throw new InvalidOperationException("Carrier event is older than the latest shipment status event.");
        }

        var previousShipmentStatus = shipment.Status;
        shipment.Status = targetStatus;
        if (update.CarrierName is not null)
        {
            shipment.CarrierName = NullIfBlank(update.CarrierName);
        }

        if (update.TrackingNumber is not null)
        {
            shipment.TrackingNumber = NullIfBlank(update.TrackingNumber);
        }

        if (update.TrackingUrl is not null)
        {
            shipment.TrackingUrl = NullIfBlank(update.TrackingUrl);
        }

        if (update.LabelUrl is not null)
        {
            shipment.LabelUrl = NullIfBlank(update.LabelUrl);
        }

        shipment.EstimatedDeliveryAtUtc = update.EstimatedDeliveryAtUtc ?? shipment.EstimatedDeliveryAtUtc;
        shipment.StatusHistory.Add(new OrderShipmentStatusHistory
        {
            Id = Guid.NewGuid(),
            Status = shipment.Status,
            Description = string.IsNullOrWhiteSpace(update.Description)
                ? $"Shipment status updated to {shipment.Status}."
                : update.Description.Trim(),
            Location = NullIfBlank(update.Location),
            OccurredAtUtc = update.OccurredAtUtc ?? DateTimeOffset.UtcNow
        });
        var shipmentStatuses = order.Shipments.Select(current => current.Status).ToList();
        var aggregateStatus = shipmentStatuses.All(status => status == "Delivered")
            ? "Delivered"
            : shipmentStatuses.All(status => status is "Shipped" or "Delivered")
                ? "Shipped"
                : shipmentStatuses.Any(status => status is "Processing" or "Shipped" or "Delivered")
                    ? "Processing"
                    : order.Status;
        if (aggregateStatus != order.Status && IsAllowedOrderTransition(order.Status, aggregateStatus))
        {
            order.Status = aggregateStatus;
            order.StatusHistory.Add(new OrderStatusHistory
            {
                Id = Guid.NewGuid(),
                Status = aggregateStatus,
                Description = $"Order status updated to {aggregateStatus} from shipment progress.",
                OccurredAtUtc = DateTimeOffset.UtcNow
            });
        }

        if (previousShipmentStatus != shipment.Status)
        {
            NotificationOutbox.Enqueue(
                dbContext,
                "ShipmentUpdate",
                order.Email,
                new Dictionary<string, string>
                {
                    ["orderNumber"] = order.OrderNumber,
                    ["sellerName"] = shipment.SellerName,
                    ["shipmentStatus"] = shipment.Status,
                    ["trackingNumber"] = shipment.TrackingNumber ?? "Not available",
                    ["trackingUrl"] = shipment.TrackingUrl ?? string.Empty
                });
        }
        await dbContext.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return Map(order);
    }

    public async Task<OrderSummaryDto> SplitShipmentAsync(
        ShipmentSplitRequest request,
        CancellationToken cancellationToken = default)
    {
        if (request.OrderId == Guid.Empty ||
            request.SourceShipmentId == Guid.Empty ||
            request.Items is null ||
            request.Items.Count is 0 or > 100 ||
            request.Items.Any(item => item.OrderItemId == Guid.Empty || item.Quantity <= 0) ||
            request.Items.Select(item => item.OrderItemId).Distinct().Count() != request.Items.Count)
        {
            throw new ArgumentException("A shipment split requires unique order items with positive quantities.");
        }

        await using var transaction = await dbContext.Database.BeginTransactionAsync(
            System.Data.IsolationLevel.Serializable,
            cancellationToken);
        var order = await dbContext.Orders
            .Include(current => current.Items)
            .Include(current => current.Adjustments)
            .Include(current => current.StatusHistory)
            .Include(current => current.Shipments).ThenInclude(shipment => shipment.Items).ThenInclude(item => item.OrderItem)
            .Include(current => current.Shipments).ThenInclude(shipment => shipment.StatusHistory)
            .FirstOrDefaultAsync(current => current.Id == request.OrderId, cancellationToken)
            ?? throw new KeyNotFoundException("Order not found.");
        if (order.Status is not ("Paid" or "Confirmed" or "Processing"))
        {
            throw new InvalidOperationException("Only paid or confirmed orders can be split into shipments.");
        }

        var source = order.Shipments.FirstOrDefault(shipment => shipment.Id == request.SourceShipmentId)
            ?? throw new KeyNotFoundException("Source shipment not found.");
        if (source.Status != "Processing")
        {
            throw new InvalidOperationException("Only a processing shipment can be split.");
        }

        var allocations = new List<(OrderShipmentItem SourceItem, int Quantity)>();
        foreach (var requestedItem in request.Items)
        {
            var sourceItem = source.Items.FirstOrDefault(item => item.OrderItemId == requestedItem.OrderItemId)
                ?? throw new InvalidOperationException("Every split item must belong to the source shipment.");
            if (requestedItem.Quantity > sourceItem.Quantity)
            {
                throw new InvalidOperationException("A split quantity cannot exceed its current shipment allocation.");
            }

            allocations.Add((sourceItem, requestedItem.Quantity));
        }
        if (source.Items.Sum(sourceItem =>
                sourceItem.Quantity -
                allocations.Where(allocation => allocation.SourceItem.OrderItemId == sourceItem.OrderItemId)
                    .Sum(allocation => allocation.Quantity)) <= 0)
        {
            throw new InvalidOperationException("A shipment split must leave at least one item allocation in the source shipment.");
        }

        var now = DateTimeOffset.UtcNow;
        foreach (var allocation in allocations)
        {
            if (allocation.SourceItem.Quantity == allocation.Quantity)
            {
                source.Items.Remove(allocation.SourceItem);
                dbContext.OrderShipmentItems.Remove(allocation.SourceItem);
            }
            else
            {
                allocation.SourceItem.Quantity -= allocation.Quantity;
            }
        }

        var split = new OrderShipment
        {
            Id = Guid.NewGuid(),
            OrderId = order.Id,
            SellerName = source.SellerName,
            SellerContactEmail = source.SellerContactEmail,
            Status = "Processing",
            EstimatedDeliveryAtUtc = source.EstimatedDeliveryAtUtc,
            CreatedAtUtc = now,
            Items = allocations.Select(allocation => new OrderShipmentItem
            {
                ShipmentId = Guid.Empty,
                OrderItemId = allocation.SourceItem.OrderItemId,
                OrderItem = allocation.SourceItem.OrderItem,
                Quantity = allocation.Quantity
            }).ToList(),
            StatusHistory =
            [
                new OrderShipmentStatusHistory
                {
                    Id = Guid.NewGuid(),
                    Status = "Processing",
                    Description = "Shipment split from an existing seller shipment.",
                    OccurredAtUtc = now
                }
            ]
        };
        foreach (var item in split.Items)
        {
            item.Shipment = split;
        }

        order.Shipments.Add(split);
        dbContext.OrderShipments.Add(split);
        await dbContext.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return Map(order);
    }

    private static OrderSummaryDto Map(Order order)
    {
        return new OrderSummaryDto(
            order.Id,
            order.OrderNumber,
            order.Status,
            order.Email,
            order.ShippingAddress,
            order.TotalAmount,
            order.Currency,
            order.PaymentMethod,
            order.PaymentProvider,
            order.SubtotalAmount,
            order.PromotionDiscountAmount,
            order.CouponCode,
            order.ShippingAmount,
            order.TaxRatePercentage,
            order.TaxAmount,
            order.CreatedAtUtc,
            order.Items.Select(item => new OrderItemDto(
                item.Id,
                item.ProductName,
                item.UnitPrice,
                item.Quantity,
                item.Currency,
                item.SellerName,
                item.SellerContactEmail,
                item.ProductVariantId,
                item.VariantName,
                item.VariantSku,
                item.Sku,
                item.OriginalUnitPrice,
                item.ProductDiscountAmount,
                item.PromotionDiscountAmount,
                item.TaxAmount)).ToList(),
            order.ShippingRecipientName,
            order.ShippingPhone,
            order.DestinationCountryCode,
            order.DestinationCurrencyPreference,
            order.EstimatedDeliveryAtUtc,
            order.CarrierName,
            order.TrackingNumber,
            order.TrackingUrl,
            order.StatusHistory.OrderBy(history => history.OccurredAtUtc)
                .Select(history => new OrderStatusHistoryDto(
                    history.Id,
                    history.Status,
                    history.Description,
                    history.Location,
                    history.OccurredAtUtc))
                .ToList(),
            order.Shipments.OrderBy(shipment => shipment.SellerName)
                .Select(shipment => new OrderShipmentDto(
                    shipment.Id,
                    shipment.SellerName,
                    shipment.SellerContactEmail,
                    shipment.Status,
                    shipment.CarrierName,
                    shipment.TrackingNumber,
                    shipment.TrackingUrl,
                    shipment.EstimatedDeliveryAtUtc,
                    shipment.CreatedAtUtc,
                    shipment.Items
                        .Where(item => item.OrderItem is not null)
                        .Select(item => new OrderShipmentItemDto(
                            item.OrderItemId,
                            item.OrderItem!.ProductName,
                            item.Quantity,
                            item.OrderItem.VariantName))
                        .ToList(),
                    shipment.StatusHistory.OrderBy(history => history.OccurredAtUtc)
                        .Select(history => new OrderStatusHistoryDto(
                            history.Id,
                            history.Status,
                            history.Description,
                            history.Location,
                            history.OccurredAtUtc))
                        .ToList(),
                    shipment.LabelUrl))
                .ToList(),
            order.ShippingMethod,
            TermsAcceptedAtUtc: order.TermsAcceptedAtUtc,
            Adjustments: order.Adjustments
                        .OrderBy(adjustment => adjustment.CreatedAtUtc)
                        .Select(adjustment => new OrderAdjustmentDto(
                            adjustment.Id,
                            adjustment.Type,
                            adjustment.Amount,
                            adjustment.Currency,
                            adjustment.Reason,
                            adjustment.CreatedAtUtc))
                        .ToList());
    }

    private static void AllocateOrderLinePricing(
        IReadOnlyList<OrderItem> items,
        QuoteValues quote)
    {
        var remainingPromotion = quote.PromotionDiscountAmount;
        var remainingTax = quote.TaxAmount;
        var lineSubtotal = items.Sum(item => item.UnitPrice * item.Quantity);
        var taxableSubtotal = Math.Max(0, lineSubtotal - quote.PromotionDiscountAmount);

        for (var index = 0; index < items.Count; index++)
        {
            var item = items[index];
            item.ProductDiscountAmount = Math.Round(
                Math.Max(0, item.OriginalUnitPrice - item.UnitPrice) * item.Quantity,
                2,
                MidpointRounding.AwayFromZero);

            var lineAmount = item.UnitPrice * item.Quantity;
            var isLast = index == items.Count - 1;
            item.PromotionDiscountAmount = isLast
                ? remainingPromotion
                : AllocateAmount(quote.PromotionDiscountAmount, lineAmount, lineSubtotal, remainingPromotion);
            remainingPromotion -= item.PromotionDiscountAmount;

            var taxableLineAmount = Math.Max(0, lineAmount - item.PromotionDiscountAmount);
            item.TaxAmount = isLast
                ? remainingTax
                : AllocateAmount(quote.TaxAmount, taxableLineAmount, taxableSubtotal, remainingTax);
            remainingTax -= item.TaxAmount;
        }
    }

    private static decimal AllocateAmount(decimal total, decimal lineAmount, decimal subtotal, decimal remaining)
    {
        if (subtotal <= 0 || remaining <= 0)
        {
            return 0;
        }

        return Math.Min(
            remaining,
            Math.Round(total * lineAmount / subtotal, 2, MidpointRounding.AwayFromZero));
    }

    private static decimal GetEffectivePrice(Product product, ProductVariant? variant)
    {
        var price = variant?.Price ?? product.Price;
        var discount = variant?.DiscountPercentage ?? product.DiscountPercentage;
        return Math.Round(price * (1 - discount / 100), 2);
    }

    private async Task RestoreOrderInventoryAsync(
        Guid orderId,
        IReadOnlyCollection<OrderItem> items,
        CancellationToken cancellationToken)
    {
        var expectedQuantities = items
            .GroupBy(item => new { item.ProductId, item.ProductVariantId })
            .ToDictionary(group => group.Key, group => group.Sum(item => item.Quantity));
        var reservations = await dbContext.StockReservations
            .Where(reservation => reservation.OrderId == orderId &&
                                  (reservation.Status == "Reserved" || reservation.Status == "Committed"))
            .ToListAsync(cancellationToken);

        var reservedQuantities = reservations
            .GroupBy(reservation => new { reservation.ProductId, reservation.ProductVariantId })
            .ToDictionary(group => group.Key, group => group.Sum(reservation => reservation.Quantity));
        if (expectedQuantities.Count != reservedQuantities.Count ||
            expectedQuantities.Any(entry =>
                !reservedQuantities.TryGetValue(entry.Key, out var reserved) || reserved != entry.Value))
        {
            throw new InvalidOperationException(
                "Active stock reservations do not match the quantities eligible for cancellation. Inventory was not changed.");
        }

        var now = DateTimeOffset.UtcNow;
        foreach (var group in reservations.GroupBy(reservation =>
                     new { reservation.ProductId, reservation.ProductVariantId }))
        {
            var quantity = group.Sum(reservation => reservation.Quantity);
            if (group.Key.ProductVariantId.HasValue)
            {
                var variantUpdated = await dbContext.ProductVariants
                    .Where(variant => variant.Id == group.Key.ProductVariantId.Value &&
                                      variant.StockQuantity <= int.MaxValue - quantity)
                    .ExecuteUpdateAsync(
                        update => update.SetProperty(
                            variant => variant.StockQuantity,
                            variant => variant.StockQuantity + quantity),
                        cancellationToken);
                var productUpdated = await dbContext.Products
                    .Where(product => product.Id == group.Key.ProductId &&
                                      product.StockQuantity <= int.MaxValue - quantity)
                    .ExecuteUpdateAsync(
                        update => update.SetProperty(
                            product => product.StockQuantity,
                            product => product.StockQuantity + quantity),
                        cancellationToken);
                if (variantUpdated != 1 || productUpdated != 1)
                {
                    throw new InvalidOperationException("Inventory could not be restored consistently.");
                }
            }
            else
            {
                var productUpdated = await dbContext.Products
                    .Where(product => product.Id == group.Key.ProductId &&
                                      product.StockQuantity <= int.MaxValue - quantity)
                    .ExecuteUpdateAsync(
                        update => update.SetProperty(
                            product => product.StockQuantity,
                            product => product.StockQuantity + quantity),
                        cancellationToken);
                if (productUpdated != 1)
                {
                    throw new InvalidOperationException("Inventory could not be restored consistently.");
                }
            }

            dbContext.StockMovements.Add(new StockMovement
            {
                Id = Guid.NewGuid(),
                ProductId = group.Key.ProductId,
                ProductVariantId = group.Key.ProductVariantId,
                QuantityDelta = quantity,
                Type = "ReservationReleased",
                Reason = "Inventory restored after order cancellation.",
                ReferenceId = orderId,
                CreatedAtUtc = now
            });
        }

        foreach (var reservation in reservations)
        {
            reservation.Status = "Released";
            reservation.UpdatedAtUtc = now;
        }
    }

    private static IReadOnlyCollection<OrderItem> GetRestockItems(Order order)
    {
        if (order.Shipments.Count == 0)
        {
            return order.Items;
        }

        return order.Shipments
            .Where(shipment =>
                !string.Equals(shipment.Status, "Delivered", StringComparison.OrdinalIgnoreCase) &&
                !string.Equals(shipment.Status, "Cancelled", StringComparison.OrdinalIgnoreCase) &&
                !string.Equals(shipment.Status, "Refunded", StringComparison.OrdinalIgnoreCase))
            .SelectMany(shipment => shipment.Items)
            .Where(item => item.OrderItem is not null)
            .GroupBy(item => item.OrderItemId)
            .Select(group =>
            {
                var item = group.First().OrderItem!;
                return new OrderItem
                {
                    Id = item.Id,
                    ProductId = item.ProductId,
                    ProductVariantId = item.ProductVariantId,
                    Quantity = group.Sum(shipmentItem => shipmentItem.Quantity)
                };
            })
            .ToList();
    }

    private async Task<Order?> FindIdempotentOrderAsync(
        Guid customerId,
        string idempotencyKey,
        CancellationToken cancellationToken)
    {
        return await dbContext.Orders.AsNoTracking()
            .Include(order => order.Items)
            .Include(order => order.Adjustments)
            .Include(order => order.StatusHistory)
            .Include(order => order.Shipments).ThenInclude(shipment => shipment.Items).ThenInclude(item => item.OrderItem)
            .Include(order => order.Shipments).ThenInclude(shipment => shipment.StatusHistory)
            .FirstOrDefaultAsync(
                order => order.CustomerId == customerId && order.IdempotencyKey == idempotencyKey,
                cancellationToken);
    }

    private static OrderSummaryDto GetIdempotentReplay(Order order, string fingerprint)
    {
        if (!string.Equals(order.RequestFingerprint, fingerprint, StringComparison.Ordinal))
        {
            throw new IdempotencyKeyConflictException(
                "This idempotency key was already used for a different checkout request.");
        }

        return Map(order) with { WasIdempotentReplay = true };
    }

    private static string ValidateIdempotencyKey(string? idempotencyKey)
    {
        if (string.IsNullOrWhiteSpace(idempotencyKey) ||
            idempotencyKey.Length is < 16 or > 100 ||
            idempotencyKey.Any(character =>
                !char.IsAsciiLetterOrDigit(character) && character is not '-' and not '_'))
        {
            throw new InvalidOperationException("A valid Idempotency-Key header is required.");
        }

        return idempotencyKey;
    }

    private static string CreateRequestFingerprint(CheckoutRequest request)
    {
        var canonicalRequest = new
        {
            request.CustomerId,
            Email = request.Email.Trim().ToUpperInvariant(),
            ShippingAddress = request.ShippingAddress.Trim(),
            PaymentMethod = request.PaymentMethod.Trim().ToUpperInvariant(),
            PaymentProvider = request.PaymentProvider.Trim().ToUpperInvariant(),
            request.AddressId,
            CountryCode = string.IsNullOrWhiteSpace(request.CountryCode)
                ? null
                : request.CountryCode.Trim().ToUpperInvariant(),
            CouponCode = string.IsNullOrWhiteSpace(request.CouponCode)
                ? null
                : request.CouponCode.Trim().ToUpperInvariant(),
            request.ShippingOptionId,
            request.TermsAccepted
        };
        return Convert.ToHexString(SHA256.HashData(
            Encoding.UTF8.GetBytes(JsonSerializer.Serialize(canonicalRequest))));
    }

    private static string FormatAddress(CustomerAddress address)
    {
        return string.Join(", ", new[]
        {
            address.RecipientName,
            address.Line1,
            address.Line2,
            address.City,
            address.StateOrRegion,
            address.PostalCode,
            address.CountryCode
        }.Where(part => !string.IsNullOrWhiteSpace(part)));
    }

    private static string? NullIfBlank(string? value)
    {
        return string.IsNullOrWhiteSpace(value) ? null : value.Trim();
    }

    private static bool IsAllowedOrderTransition(string current, string next)
    {
        var normalizedNext = next.Trim();
        return current switch
        {
            "PendingPayment" or "PaymentFailed" =>
                string.Equals(normalizedNext, "Cancelled", StringComparison.OrdinalIgnoreCase),
            "Confirmed" =>
                string.Equals(normalizedNext, "Processing", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(normalizedNext, "Cancelled", StringComparison.OrdinalIgnoreCase),
            "Paid" => string.Equals(normalizedNext, "Processing", StringComparison.OrdinalIgnoreCase),
            "Processing" => string.Equals(normalizedNext, "Shipped", StringComparison.OrdinalIgnoreCase),
            "Shipped" => string.Equals(normalizedNext, "Delivered", StringComparison.OrdinalIgnoreCase),
            _ => false
        };
    }

    private static string? NormalizeFulfillmentStatus(string? status)
    {
        if (string.IsNullOrWhiteSpace(status))
        {
            return null;
        }

        return status.Trim().ToLowerInvariant() switch
        {
            "processing" => "Processing",
            "shipped" => "Shipped",
            "delivered" => "Delivered",
            "cancelled" or "canceled" => "Cancelled",
            "pendingpayment" => "PendingPayment",
            "paymentfailed" => "PaymentFailed",
            "confirmed" => "Confirmed",
            "paid" => "Paid",
            "refunded" => "Refunded",
            _ => status.Trim()
        };
    }

    private static bool IsAllowedShipmentTransition(string current, string next)
    {
        var normalizedNext = next.Trim();
        if (string.Equals(current, normalizedNext, StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        return current switch
        {
            "PendingPayment" or "Confirmed" =>
                string.Equals(normalizedNext, "Processing", StringComparison.OrdinalIgnoreCase),
            "Processing" => string.Equals(normalizedNext, "Shipped", StringComparison.OrdinalIgnoreCase),
            "Shipped" => string.Equals(normalizedNext, "Delivered", StringComparison.OrdinalIgnoreCase),
            _ => false
        };
    }
}
