using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using Shop.Application.Abstractions;
using Shop.Domain.Entities;

namespace Shop.Infrastructure.Persistence;

public sealed class EntityCustomerAddressService(CommerceDbContext dbContext) : ICustomerAddressService
{
    private static readonly Regex CountryCodePattern = new("^[A-Z]{2}$", RegexOptions.Compiled);
    private static readonly Regex CurrencyCodePattern = new("^[A-Z]{3}$", RegexOptions.Compiled);

    public async Task<IReadOnlyList<CustomerAddressDto>> GetAddressesAsync(
        Guid customerId,
        CancellationToken cancellationToken = default)
    {
        var addresses = await dbContext.CustomerAddresses.AsNoTracking()
            .Where(address => address.CustomerId == customerId)
            .OrderByDescending(address => address.IsDefault)
            .ThenBy(address => address.CreatedAtUtc)
            .ToListAsync(cancellationToken);
        return addresses.Select(Map).ToList();
    }

    public async Task<CustomerAddressDto> CreateAddressAsync(
        Guid customerId,
        CustomerAddressRequest request,
        CancellationToken cancellationToken = default)
    {
        Validate(request);
        var addressCount = await dbContext.CustomerAddresses.CountAsync(
            address => address.CustomerId == customerId,
            cancellationToken);
        if (addressCount >= 10)
        {
            throw new InvalidOperationException("You can save up to 10 delivery addresses.");
        }

        var addresses = await dbContext.CustomerAddresses
            .Where(address => address.CustomerId == customerId)
            .ToListAsync(cancellationToken);
        var address = new CustomerAddress
        {
            Id = Guid.NewGuid(),
            CustomerId = customerId,
            CreatedAtUtc = DateTimeOffset.UtcNow
        };
        Apply(address, request);
        if (request.IsDefault || addresses.Count == 0)
        {
            await using var transaction = addresses.Count > 0
                ? await dbContext.Database.BeginTransactionAsync(cancellationToken)
                : null;
            foreach (var existing in addresses)
            {
                existing.IsDefault = false;
            }

            if (addresses.Count > 0)
            {
                await dbContext.SaveChangesAsync(cancellationToken);
            }

            address.IsDefault = true;
            dbContext.CustomerAddresses.Add(address);
            await dbContext.SaveChangesAsync(cancellationToken);
            if (transaction is not null)
            {
                await transaction.CommitAsync(cancellationToken);
            }

            return Map(address);
        }

        dbContext.CustomerAddresses.Add(address);
        await dbContext.SaveChangesAsync(cancellationToken);
        return Map(address);
    }

    public async Task<CustomerAddressDto?> UpdateAddressAsync(
        Guid customerId,
        Guid addressId,
        CustomerAddressRequest request,
        CancellationToken cancellationToken = default)
    {
        Validate(request);
        var address = await dbContext.CustomerAddresses
            .FirstOrDefaultAsync(
                current => current.Id == addressId && current.CustomerId == customerId,
                cancellationToken);
        if (address is null)
        {
            return null;
        }

        var wasDefault = address.IsDefault;
        var addresses = await dbContext.CustomerAddresses
            .Where(current => current.CustomerId == customerId)
            .ToListAsync(cancellationToken);
        var replacement = wasDefault && !request.IsDefault
            ? addresses
                .Where(existing => existing.Id != addressId)
                .OrderBy(existing => existing.CreatedAtUtc)
                .FirstOrDefault()
            : null;
        Apply(address, request);
        address.UpdatedAtUtc = DateTimeOffset.UtcNow;
        if (request.IsDefault || replacement is not null)
        {
            foreach (var existing in addresses)
            {
                existing.IsDefault = false;
            }

            address.IsDefault = false;
            await using var transaction = await dbContext.Database.BeginTransactionAsync(cancellationToken);
            await dbContext.SaveChangesAsync(cancellationToken);
            (request.IsDefault ? address : replacement!).IsDefault = true;
            await dbContext.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
        }
        else if (wasDefault)
        {
            address.IsDefault = true;
            await dbContext.SaveChangesAsync(cancellationToken);
        }
        else
        {
            await dbContext.SaveChangesAsync(cancellationToken);
        }

        return Map(address);
    }

    public async Task<bool> DeleteAddressAsync(
        Guid customerId,
        Guid addressId,
        CancellationToken cancellationToken = default)
    {
        var address = await dbContext.CustomerAddresses
            .FirstOrDefaultAsync(
                current => current.Id == addressId && current.CustomerId == customerId,
                cancellationToken);
        if (address is null)
        {
            return false;
        }

        var wasDefault = address.IsDefault;
        var replacement = wasDefault
            ? await dbContext.CustomerAddresses
                .Where(current => current.CustomerId == customerId && current.Id != addressId)
                .OrderBy(current => current.CreatedAtUtc)
                .FirstOrDefaultAsync(cancellationToken)
            : null;
        if (replacement is not null)
        {
            await using var transaction = await dbContext.Database.BeginTransactionAsync(cancellationToken);
            address.IsDefault = false;
            await dbContext.SaveChangesAsync(cancellationToken);
            replacement.IsDefault = true;
            dbContext.CustomerAddresses.Remove(address);
            await dbContext.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            return true;
        }

        dbContext.CustomerAddresses.Remove(address);
        await dbContext.SaveChangesAsync(cancellationToken);
        return true;
    }

    private static void Validate(CustomerAddressRequest request)
    {
        if (string.IsNullOrWhiteSpace(request.Label) || request.Label.Trim().Length > 40 ||
            string.IsNullOrWhiteSpace(request.RecipientName) || request.RecipientName.Trim().Length > 120 ||
            string.IsNullOrWhiteSpace(request.Phone) || request.Phone.Trim().Length > 40 ||
            string.IsNullOrWhiteSpace(request.Line1) || request.Line1.Trim().Length > 200 ||
            (request.Line2?.Trim().Length ?? 0) > 200 ||
            string.IsNullOrWhiteSpace(request.City) || request.City.Trim().Length > 100 ||
            string.IsNullOrWhiteSpace(request.StateOrRegion) || request.StateOrRegion.Trim().Length > 100 ||
            string.IsNullOrWhiteSpace(request.PostalCode) || request.PostalCode.Trim().Length > 20 ||
            string.IsNullOrWhiteSpace(request.CountryCode) ||
            string.IsNullOrWhiteSpace(request.CurrencyPreference) ||
            !CountryCodePattern.IsMatch(request.CountryCode.Trim().ToUpperInvariant()) ||
            !CurrencyCodePattern.IsMatch(request.CurrencyPreference.Trim().ToUpperInvariant()))
        {
            throw new ArgumentException(
                "Address fields are invalid. Country must be an ISO 3166-1 alpha-2 code and currency an ISO 4217 code.");
        }
    }

    private static void Apply(CustomerAddress address, CustomerAddressRequest request)
    {
        address.Label = request.Label.Trim();
        address.RecipientName = request.RecipientName.Trim();
        address.Phone = request.Phone.Trim();
        address.Line1 = request.Line1.Trim();
        address.Line2 = request.Line2?.Trim() ?? string.Empty;
        address.City = request.City.Trim();
        address.StateOrRegion = request.StateOrRegion.Trim();
        address.PostalCode = request.PostalCode.Trim();
        address.CountryCode = request.CountryCode.Trim().ToUpperInvariant();
        address.CurrencyPreference = request.CurrencyPreference.Trim().ToUpperInvariant();
        address.IsDefault = request.IsDefault;
        address.UpdatedAtUtc = DateTimeOffset.UtcNow;
    }

    private static CustomerAddressDto Map(CustomerAddress address)
    {
        return new CustomerAddressDto(
            address.Id,
            address.Label,
            address.RecipientName,
            address.Phone,
            address.Line1,
            address.Line2,
            address.City,
            address.StateOrRegion,
            address.PostalCode,
            address.CountryCode,
            address.CurrencyPreference,
            address.IsDefault);
    }
}
