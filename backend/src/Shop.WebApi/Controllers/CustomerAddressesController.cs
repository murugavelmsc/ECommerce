using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Shop.Application.Abstractions;

namespace Shop.WebApi.Controllers;

[ApiController]
[Authorize(Roles = "Customer")]
[Route("api/v1/account/addresses")]
public sealed class CustomerAddressesController(ICustomerAddressService addressService) : ControllerBase
{
    [HttpGet]
    public async Task<ActionResult<IReadOnlyList<CustomerAddressDto>>> Get(CancellationToken cancellationToken)
    {
        var customerId = GetCustomerId();
        if (customerId is null)
        {
            return Unauthorized();
        }

        return Ok(await addressService.GetAddressesAsync(customerId.Value, cancellationToken));
    }

    [HttpPost]
    public async Task<ActionResult<CustomerAddressDto>> Create(
        [FromBody] CustomerAddressRequest request,
        CancellationToken cancellationToken)
    {
        var customerId = GetCustomerId();
        if (customerId is null)
        {
            return Unauthorized();
        }

        try
        {
            var address = await addressService.CreateAddressAsync(customerId.Value, request, cancellationToken);
            return CreatedAtAction(nameof(Get), new { id = address.Id }, address);
        }
        catch (ArgumentException exception)
        {
            return BadRequest(exception.Message);
        }
        catch (InvalidOperationException exception)
        {
            return Conflict(exception.Message);
        }
    }

    [HttpPut("{addressId:guid}")]
    public async Task<ActionResult<CustomerAddressDto>> Update(
        Guid addressId,
        [FromBody] CustomerAddressRequest request,
        CancellationToken cancellationToken)
    {
        var customerId = GetCustomerId();
        if (customerId is null)
        {
            return Unauthorized();
        }

        try
        {
            var address = await addressService.UpdateAddressAsync(customerId.Value, addressId, request, cancellationToken);
            return address is null ? NotFound() : Ok(address);
        }
        catch (ArgumentException exception)
        {
            return BadRequest(exception.Message);
        }
    }

    [HttpDelete("{addressId:guid}")]
    public async Task<IActionResult> Delete(Guid addressId, CancellationToken cancellationToken)
    {
        var customerId = GetCustomerId();
        if (customerId is null)
        {
            return Unauthorized();
        }

        return await addressService.DeleteAddressAsync(customerId.Value, addressId, cancellationToken)
            ? NoContent()
            : NotFound();
    }

    private Guid? GetCustomerId()
    {
        return Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var customerId)
            ? customerId
            : null;
    }
}
