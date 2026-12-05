namespace Shop.Application.Abstractions;

public sealed class IdempotencyKeyConflictException(string message) : Exception(message)
{
}

public record CheckoutRequest(
    Guid CustomerId,
    string Email,
    string ShippingAddress,
    string PaymentProvider = "Razorpay",
    string PaymentMethod = "Razorpay",
    Guid? AddressId = null,
    string? CountryCode = null,
    string? CouponCode = null,
    Guid? ShippingOptionId = null,
    bool TermsAccepted = false,
    string? IdempotencyKey = null);
public record OrderItemDto(
    Guid Id,
    string ProductName,
    decimal UnitPrice,
    int Quantity,
    string Currency,
    string SellerName,
    string SellerContactEmail,
    Guid? ProductVariantId = null,
    string? VariantName = null,
    string? VariantSku = null,
    string? Sku = null,
    decimal OriginalUnitPrice = 0,
    decimal ProductDiscountAmount = 0,
    decimal PromotionDiscountAmount = 0,
    decimal TaxAmount = 0);
public record OrderStatusHistoryDto(Guid Id, string Status, string Description, string? Location, DateTimeOffset OccurredAtUtc);
public record OrderShipmentItemDto(Guid OrderItemId, string ProductName, int Quantity, string? VariantName = null);
public record OrderShipmentDto(
    Guid ShipmentId,
    string SellerName,
    string SellerContactEmail,
    string Status,
    string? CarrierName,
    string? TrackingNumber,
    string? TrackingUrl,
    DateTimeOffset? EstimatedDeliveryAtUtc,
    DateTimeOffset CreatedAtUtc,
    IReadOnlyList<OrderShipmentItemDto> Items,
    IReadOnlyList<OrderStatusHistoryDto> StatusHistory,
    string? LabelUrl = null);
public record OrderSummaryDto(
    Guid OrderId,
    string OrderNumber,
    string Status,
    string Email,
    string ShippingAddress,
    decimal TotalAmount,
    string Currency,
    string PaymentMethod,
    string PaymentProvider,
    decimal SubtotalAmount,
    decimal PromotionDiscountAmount,
    string? CouponCode,
    decimal ShippingAmount,
    decimal TaxRatePercentage,
    decimal TaxAmount,
    DateTimeOffset CreatedAtUtc,
    IReadOnlyList<OrderItemDto> Items,
    string? ShippingRecipientName,
    string? ShippingPhone,
    string? DestinationCountryCode,
    string DestinationCurrencyPreference,
    DateTimeOffset? EstimatedDeliveryAtUtc,
    string? CarrierName,
    string? TrackingNumber,
    string? TrackingUrl,
    IReadOnlyList<OrderStatusHistoryDto> StatusHistory,
    IReadOnlyList<OrderShipmentDto> Shipments,
    string ShippingMethod = "Standard",
    bool WasIdempotentReplay = false,
    DateTimeOffset? TermsAcceptedAtUtc = null,
    IReadOnlyList<OrderAdjustmentDto>? Adjustments = null);

public sealed record OrderAdjustmentDto(
    Guid Id,
    string Type,
    decimal Amount,
    string Currency,
    string Reason,
    DateTimeOffset CreatedAtUtc);

public sealed record PricingQuoteRequest(
    Guid CustomerId,
    string CountryCode,
    string? CouponCode,
    Guid? ShippingOptionId = null);

public sealed record CheckoutValidationRequest(
    Guid CustomerId,
    Guid? AddressId,
    string? CountryCode,
    string? CouponCode,
    Guid? ShippingOptionId);

public sealed record PricingQuoteDto(
    string Currency,
    string CountryCode,
    decimal SubtotalAmount,
    decimal PromotionDiscountAmount,
    string? CouponCode,
    decimal ShippingAmount,
    Guid ShippingOptionId,
    string ShippingMethod,
    int EstimatedDeliveryDays,
    decimal TaxRatePercentage,
    decimal TaxAmount,
    decimal TotalAmount);

public record OrderFulfillmentUpdate(
    string Status,
    string? CarrierName,
    string? TrackingNumber,
    string? TrackingUrl,
    DateTimeOffset? EstimatedDeliveryAtUtc,
    string? Description,
    string? Location);

public record ShipmentFulfillmentUpdate(
    string Status,
    string? CarrierName,
    string? TrackingNumber,
    string? TrackingUrl,
    DateTimeOffset? EstimatedDeliveryAtUtc,
    string? Description,
    string? Location,
    DateTimeOffset? OccurredAtUtc = null,
    string? LabelUrl = null);

/// <summary>Order-line quantity to move from a processing shipment into a split shipment.</summary>
public sealed record ShipmentSplitItem(Guid OrderItemId, int Quantity);

/// <summary>Allocations to move out of an existing processing shipment.</summary>
public sealed record ShipmentSplitRequest(
    Guid OrderId,
    Guid SourceShipmentId,
    IReadOnlyList<ShipmentSplitItem> Items);

public sealed record CarrierShipmentEvent(
    string Provider,
    string ProviderEventId,
    string TrackingNumber,
    string EventType,
    string? Description,
    string? Location,
    DateTimeOffset OccurredAtUtc);

public sealed record CarrierShipmentEventResult(bool Duplicate, bool Processed);

public interface ICheckoutService
{
    Task<OrderSummaryDto> PlaceOrderAsync(CheckoutRequest request, CancellationToken cancellationToken = default);
    Task<PricingQuoteDto> ValidateCheckoutAsync(
        CheckoutValidationRequest request,
        CancellationToken cancellationToken = default);
    Task<PricingQuoteDto> GetPricingQuoteAsync(
        PricingQuoteRequest request,
        CancellationToken cancellationToken = default);
    Task<IReadOnlyList<OrderSummaryDto>> GetOrdersAsync(Guid customerId, CancellationToken cancellationToken = default);
    Task<OrderSummaryDto?> GetOrderAsync(Guid orderId, CancellationToken cancellationToken = default);
    Task<OrderSummaryDto?> GetOrderAsync(Guid orderId, Guid customerId, CancellationToken cancellationToken = default);
    Task<OrderSummaryDto> CancelOrderAsync(Guid orderId, Guid customerId, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<OrderSummaryDto>> GetAllOrdersAsync(CancellationToken cancellationToken = default);
    Task<OrderSummaryDto> UpdateOrderStatusAsync(Guid orderId, OrderFulfillmentUpdate update, CancellationToken cancellationToken = default);
    Task<OrderSummaryDto> UpdateShipmentAsync(
        Guid orderId,
        Guid shipmentId,
        ShipmentFulfillmentUpdate update,
        CancellationToken cancellationToken = default);
    Task<OrderSummaryDto> SplitShipmentAsync(
        ShipmentSplitRequest request,
        CancellationToken cancellationToken = default);
}

public interface IInventoryService
{
    Task<InventoryStockDto> AdjustAsync(
        InventoryAdjustmentCommand command,
        CancellationToken cancellationToken = default);
    Task<IReadOnlyList<InventoryStockDto>> GetLowStockAsync(
        int threshold,
        int limit,
        CancellationToken cancellationToken = default);
    Task<IReadOnlyList<InventoryMovementDto>> GetMovementsAsync(
        Guid? productId,
        Guid? productVariantId,
        int page,
        int pageSize,
        CancellationToken cancellationToken = default);
    Task<int> ExpireReservationsAsync(CancellationToken cancellationToken = default);
}

public sealed record InventoryAdjustmentCommand(
    Guid ProductId,
    Guid? ProductVariantId,
    int Delta,
    string Reason,
    Guid? AdjustedByCustomerId);

/// <summary>Stock level for a product SKU or one of its variants.</summary>
public sealed record InventoryStockDto(
    Guid ProductId,
    Guid? ProductVariantId,
    string ProductName,
    string Sku,
    int StockQuantity);

/// <summary>Audited change to a product or variant's on-hand stock.</summary>
public sealed record InventoryMovementDto(
    Guid Id,
    Guid ProductId,
    Guid? ProductVariantId,
    int QuantityDelta,
    string Type,
    string Reason,
    Guid? ReferenceId,
    Guid? CreatedByCustomerId,
    DateTimeOffset CreatedAtUtc);

public interface IShippingService
{
    Task<CarrierShipmentEventResult> ProcessCarrierEventAsync(
        CarrierShipmentEvent carrierEvent,
        CancellationToken cancellationToken = default);
}
