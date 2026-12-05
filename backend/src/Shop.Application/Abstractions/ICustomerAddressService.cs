using Shop.Domain.Entities;

namespace Shop.Application.Abstractions;

public record CustomerAddressRequest(
    string Label,
    string RecipientName,
    string Phone,
    string Line1,
    string? Line2,
    string City,
    string StateOrRegion,
    string PostalCode,
    string CountryCode,
    string CurrencyPreference,
    bool IsDefault);

public record CustomerAddressDto(
    Guid Id,
    string Label,
    string RecipientName,
    string Phone,
    string Line1,
    string? Line2,
    string City,
    string StateOrRegion,
    string PostalCode,
    string CountryCode,
    string CurrencyPreference,
    bool IsDefault);

public interface ICustomerAddressService
{
    Task<IReadOnlyList<CustomerAddressDto>> GetAddressesAsync(Guid customerId, CancellationToken cancellationToken = default);
    Task<CustomerAddressDto> CreateAddressAsync(Guid customerId, CustomerAddressRequest request, CancellationToken cancellationToken = default);
    Task<CustomerAddressDto?> UpdateAddressAsync(Guid customerId, Guid addressId, CustomerAddressRequest request, CancellationToken cancellationToken = default);
    Task<bool> DeleteAddressAsync(Guid customerId, Guid addressId, CancellationToken cancellationToken = default);
}
