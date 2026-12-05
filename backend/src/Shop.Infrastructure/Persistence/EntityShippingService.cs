using Microsoft.EntityFrameworkCore;
using Shop.Application.Abstractions;
using Shop.Domain.Entities;

namespace Shop.Infrastructure.Persistence;

public sealed class EntityShippingService(
    CommerceDbContext dbContext,
    ICheckoutService checkoutService) : IShippingService
{
    public async Task<CarrierShipmentEventResult> ProcessCarrierEventAsync(
        CarrierShipmentEvent carrierEvent,
        CancellationToken cancellationToken = default)
    {
        var provider = carrierEvent.Provider.Trim();
        var eventId = carrierEvent.ProviderEventId.Trim();
        var trackingNumber = carrierEvent.TrackingNumber.Trim();
        if (provider.Length is 0 or > 80 ||
            eventId.Length is 0 or > 160 ||
            trackingNumber.Length is 0 or > 120 ||
            carrierEvent.EventType is not ("Processing" or "Shipped" or "Delivered"))
        {
            throw new ArgumentException("Carrier event details are invalid.");
        }

        var storedEvent = await dbContext.ShipmentWebhookEvents
            .FirstOrDefaultAsync(
                webhook => webhook.Provider == provider && webhook.ProviderEventId == eventId,
                cancellationToken);
        if (storedEvent is not null &&
            (!string.Equals(storedEvent.TrackingNumber, trackingNumber, StringComparison.Ordinal) ||
             !string.Equals(storedEvent.EventType, carrierEvent.EventType, StringComparison.Ordinal)))
        {
            throw new ArgumentException("Carrier event identifier was already used for a different event.");
        }

        if (storedEvent?.ProcessedAtUtc is not null)
        {
            return new CarrierShipmentEventResult(Duplicate: true, Processed: true);
        }

        if (storedEvent is null)
        {
            storedEvent = new ShipmentWebhookEvent
            {
                Id = Guid.NewGuid(),
                Provider = provider,
                ProviderEventId = eventId,
                TrackingNumber = trackingNumber,
                EventType = carrierEvent.EventType,
                SignatureVerified = true,
                ReceivedAtUtc = DateTimeOffset.UtcNow
            };
            dbContext.ShipmentWebhookEvents.Add(storedEvent);
        }
        else
        {
            storedEvent.ProcessingError = null;
        }

        await dbContext.SaveChangesAsync(cancellationToken);

        try
        {
            var matchingShipments = await dbContext.OrderShipments.AsNoTracking()
                .Where(current => current.TrackingNumber == trackingNumber)
                .Select(current => new { current.OrderId, current.Id })
                .Take(2)
                .ToListAsync(cancellationToken);
            if (matchingShipments.Count == 0)
            {
                throw new KeyNotFoundException("No shipment matches the supplied tracking number.");
            }
            if (matchingShipments.Count > 1)
            {
                throw new InvalidOperationException("Tracking number matches multiple shipments and cannot be processed safely.");
            }
            var shipment = matchingShipments[0];

            await checkoutService.UpdateShipmentAsync(
                shipment.OrderId,
                shipment.Id,
                new ShipmentFulfillmentUpdate(
                    carrierEvent.EventType,
                    null,
                    trackingNumber,
                    null,
                    null,
                    carrierEvent.Description,
                    carrierEvent.Location,
                    carrierEvent.OccurredAtUtc),
                cancellationToken);
            storedEvent.ProcessedAtUtc = DateTimeOffset.UtcNow;
            await dbContext.SaveChangesAsync(cancellationToken);
            return new CarrierShipmentEventResult(Duplicate: false, Processed: true);
        }
        catch (InvalidOperationException exception)
        {
            storedEvent.ProcessingError = Truncate(exception.Message);
            await dbContext.SaveChangesAsync(cancellationToken);
            throw;
        }
        catch (KeyNotFoundException exception)
        {
            storedEvent.ProcessingError = Truncate(exception.Message);
            await dbContext.SaveChangesAsync(cancellationToken);
            throw;
        }
    }

    private static string Truncate(string message) =>
        message.Length <= 500 ? message : message[..500];
}
