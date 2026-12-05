using System.Security.Claims;
using System.Net.Mail;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Shop.Application.Abstractions;
using Shop.Domain.Entities;
using Shop.Infrastructure.Persistence;

namespace Shop.WebApi.Controllers;

public record InventoryAdjustmentRequest(Guid ProductId, int Delta, string Reason);
public record ProductImageUpdateRequest(int SortOrder, string? AltText);

/// <summary>Quantity allocations to move into a split shipment.</summary>
public sealed record SplitShipmentItemsRequest(IReadOnlyList<ShipmentSplitItem> Items);

[ApiController]
[Authorize(Roles = "Admin")]
[Route("api/v1/[controller]")]
public class AdminController : ControllerBase
{
    private readonly IProductRepository _productRepository;
    private readonly ICategoryRepository _categoryRepository;
    private readonly ICheckoutService _checkoutService;
    private readonly IInventoryService _inventoryService;
    private readonly IAuditLogService _auditLogService;
    private readonly CommerceDbContext _dbContext;
    private readonly IWebHostEnvironment _environment;
    private readonly IConfiguration _configuration;

    public AdminController(
        IProductRepository productRepository,
        ICategoryRepository categoryRepository,
        ICheckoutService checkoutService,
        IInventoryService inventoryService,
        IAuditLogService auditLogService,
        CommerceDbContext dbContext,
        IWebHostEnvironment environment,
        IConfiguration configuration)
    {
        _productRepository = productRepository;
        _categoryRepository = categoryRepository;
        _checkoutService = checkoutService;
        _inventoryService = inventoryService;
        _auditLogService = auditLogService;
        _dbContext = dbContext;
        _environment = environment;
        _configuration = configuration;
    }

    [HttpGet("categories")]
    public async Task<ActionResult<IReadOnlyList<Category>>> GetCategories(CancellationToken cancellationToken)
    {
        return Ok(await _categoryRepository.GetAllAsync(cancellationToken));
    }

    [HttpPost("categories")]
    public async Task<ActionResult<Category>> CreateCategory(
        [FromBody] Category category,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(category.Name))
        {
            return BadRequest("Category name is required.");
        }

        var existingCategory = await _categoryRepository.GetBySlugAsync(
            NormalizeCategorySlug(category.Slug, category.Name),
            cancellationToken);
        if (existingCategory is not null)
        {
            return Conflict("A category with this slug already exists.");
        }

        var created = await _categoryRepository.AddAsync(category, cancellationToken);
        await WriteAuditAsync("CategoryCreated", "Category", created.Id.ToString(), $"Created category '{created.Name}'.", cancellationToken);
        return Created($"/api/v1/categories/{created.Slug}", created);
    }

    [HttpPut("categories/{id:guid}")]
    public async Task<ActionResult<Category>> UpdateCategory(
        Guid id,
        [FromBody] Category category,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(category.Name))
        {
            return BadRequest("Category name is required.");
        }

        var existingCategory = await _categoryRepository.GetBySlugAsync(
            NormalizeCategorySlug(category.Slug, category.Name),
            cancellationToken);
        if (existingCategory is not null && existingCategory.Id != id)
        {
            return Conflict("A category with this slug already exists.");
        }

        category.Id = id;
        var updated = await _categoryRepository.UpdateAsync(category, cancellationToken);
        if (updated is null)
        {
            return NotFound();
        }

        await WriteAuditAsync("CategoryUpdated", "Category", id.ToString(), $"Updated category '{updated.Name}'.", cancellationToken);
        return Ok(updated);
    }

    [HttpDelete("categories/{id:guid}")]
    public async Task<ActionResult> DeleteCategory(Guid id, CancellationToken cancellationToken)
    {
        var deleted = await _categoryRepository.DeleteAsync(id, cancellationToken);
        if (deleted)
        {
            await WriteAuditAsync("CategoryDeleted", "Category", id.ToString(), "Deactivated an unused category.", cancellationToken);
            return NoContent();
        }

        var category = await _categoryRepository.GetAllAsync(cancellationToken);
        return category.Any(current => current.Id == id)
            ? Conflict("Remove or reassign active products before deleting this category.")
            : NotFound();
    }

    [HttpGet("products")]
    public async Task<ActionResult<IReadOnlyList<Product>>> GetProducts(CancellationToken cancellationToken)
    {
        var products = await _productRepository.GetAllForAdministrationAsync(cancellationToken);
        return Ok(products);
    }

    [HttpPost("products")]
    public async Task<ActionResult<Product>> CreateProduct(
        [FromBody] Product product,
        CancellationToken cancellationToken)
    {
        if (!IsValidProduct(product, out var validationError))
        {
            return BadRequest(validationError);
        }
        if (!IsValidPublicationStatus(product.PublicationStatus))
        {
            return BadRequest("Publication status must be Draft, Published, or Archived.");
        }
        var productConflict = await ValidateProductUniquenessAsync(product, null, cancellationToken);
        if (productConflict is not null)
        {
            return Conflict(productConflict);
        }

        var created = await _productRepository.AddAsync(product, cancellationToken);
        await WriteAuditAsync("ProductCreated", "Product", created.Id.ToString(), $"Created product '{created.Name}'.", cancellationToken);
        return Created($"/api/v1/catalog/{created.Slug}", created);
    }

    [HttpPut("products/{id:guid}")]
    public async Task<ActionResult<Product>> UpdateProduct(
        Guid id,
        [FromBody] Product product,
        CancellationToken cancellationToken)
    {
        if (id == Guid.Empty)
        {
            return BadRequest("Product id is required.");
        }

        if (!IsValidProduct(product, out var validationError))
        {
            return BadRequest(validationError);
        }
        if (!IsValidPublicationStatus(product.PublicationStatus))
        {
            return BadRequest("Publication status must be Draft, Published, or Archived.");
        }

        var products = await _productRepository.GetAllForAdministrationAsync(cancellationToken);
        var existing = products.FirstOrDefault(item => item.Id == id);
        if (existing is null)
        {
            return NotFound();
        }
        var productConflict = await ValidateProductUniquenessAsync(product, id, cancellationToken);
        if (productConflict is not null)
        {
            return Conflict(productConflict);
        }

        product.Id = id;
        var updated = await _productRepository.UpdateAsync(product, cancellationToken);
        await WriteAuditAsync("ProductUpdated", "Product", id.ToString(), $"Updated product '{updated.Name}'.", cancellationToken);
        return Ok(updated);
    }

    [HttpPost("products/{id:guid}/publish")]
    public async Task<ActionResult<Product>> PublishProduct(Guid id, CancellationToken cancellationToken)
    {
        var products = await _productRepository.GetAllForAdministrationAsync(cancellationToken);
        var product = products.FirstOrDefault(item => item.Id == id);
        if (product is null)
        {
            return NotFound();
        }

        product.PublicationStatus = "Published";
        product.IsActive = true;
        var updated = await _productRepository.UpdateAsync(product, cancellationToken);
        await WriteAuditAsync("ProductPublished", "Product", id.ToString(), $"Published product '{updated.Name}'.", cancellationToken);
        return Ok(updated);
    }

    [HttpPost("products/{id:guid}/archive")]
    public async Task<ActionResult<Product>> ArchiveProduct(Guid id, CancellationToken cancellationToken)
    {
        var products = await _productRepository.GetAllForAdministrationAsync(cancellationToken);
        var product = products.FirstOrDefault(item => item.Id == id);
        if (product is null)
        {
            return NotFound();
        }

        product.PublicationStatus = "Archived";
        product.IsActive = false;
        var updated = await _productRepository.UpdateAsync(product, cancellationToken);
        await WriteAuditAsync("ProductArchived", "Product", id.ToString(), $"Archived product '{updated.Name}'.", cancellationToken);
        return Ok(updated);
    }

    [HttpPost("products/{id:guid}/images")]
    [Consumes("multipart/form-data")]
    [RequestSizeLimit(52 * 1024 * 1024)]
    public async Task<ActionResult<IReadOnlyList<ProductImage>>> UploadProductImages(
        Guid id,
        [FromForm] List<IFormFile> files,
        CancellationToken cancellationToken)
    {
        if (!_environment.IsDevelopment())
        {
            return Problem(
                statusCode: StatusCodes.Status503ServiceUnavailable,
                title: "Local product image uploads are available only in Development.");
        }

        if (files.Count is < 1 or > 10 || files.Any(file => file.Length is <= 0 or > 5 * 1024 * 1024))
        {
            return BadRequest("Upload between 1 and 10 images, each no larger than 5 MB.");
        }

        var products = await _productRepository.GetAllForAdministrationAsync(cancellationToken);
        var product = products.FirstOrDefault(current => current.Id == id);
        if (product is null)
        {
            return NotFound();
        }

        var existingImages = await _dbContext.ProductImages
            .Where(image => image.ProductId == id)
            .OrderBy(image => image.SortOrder)
            .ToListAsync(cancellationToken);
        if (existingImages.Count + files.Count > 10)
        {
            return BadRequest("A product can have at most 10 images.");
        }

        var formats = new List<(string Extension, string ContentType)>(files.Count);
        foreach (var file in files)
        {
            var format = await DetectImageFormatAsync(file, cancellationToken);
            if (format is null)
            {
                return BadRequest("Only valid JPEG, PNG, and WebP image files are accepted.");
            }

            formats.Add(format.Value);
        }

        var imageDirectory = GetLocalImageDirectory();
        Directory.CreateDirectory(imageDirectory);
        var uploaded = new List<ProductImage>();
        var savedPaths = new List<string>();
        try
        {
            for (var index = 0; index < files.Count; index++)
            {
                var file = files[index];
                var format = formats[index];
                var imageId = Guid.NewGuid();
                var image = new ProductImage
                {
                    Id = imageId,
                    ProductId = id,
                    FileName = $"{Guid.NewGuid():N}.{format.Extension}",
                    ContentType = format.ContentType,
                    Url = $"/api/v1/catalog/images/{imageId:D}",
                    SortOrder = existingImages.Count + uploaded.Count,
                    CreatedAtUtc = DateTimeOffset.UtcNow
                };
                var path = Path.Combine(imageDirectory, image.FileName);
                savedPaths.Add(path);
                await using (var stream = new FileStream(
                                 path,
                                 FileMode.CreateNew,
                                 FileAccess.Write,
                                 FileShare.None,
                                 81920,
                                 FileOptions.Asynchronous | FileOptions.SequentialScan))
                {
                    await file.CopyToAsync(stream, cancellationToken);
                }

                uploaded.Add(image);
            }

            _dbContext.ProductImages.AddRange(uploaded);
            await _dbContext.SaveChangesAsync(cancellationToken);
        }
        catch
        {
            foreach (var path in savedPaths)
            {
                if (System.IO.File.Exists(path))
                {
                    System.IO.File.Delete(path);
                }
            }

            throw;
        }

        await WriteAuditAsync(
            "ProductImagesUploaded",
            "Product",
            id.ToString(),
            $"Uploaded {uploaded.Count} image(s) for product '{product.Name}'.",
            cancellationToken);
        return Ok(uploaded);
    }

    [HttpPut("products/{id:guid}/images/{imageId:guid}")]
    public async Task<ActionResult<ProductImage>> UpdateProductImage(
        Guid id,
        Guid imageId,
        [FromBody] ProductImageUpdateRequest request,
        CancellationToken cancellationToken)
    {
        if (!_environment.IsDevelopment())
        {
            return Problem(
                statusCode: StatusCodes.Status503ServiceUnavailable,
                title: "Local product image management is available only in Development.");
        }

        if (request.SortOrder is < 0 or > 9 || request.AltText?.Length > 300)
        {
            return BadRequest("Image order must be between 0 and 9 and alt text must be 300 characters or fewer.");
        }

        var images = await _dbContext.ProductImages
            .Where(image => image.ProductId == id)
            .OrderBy(image => image.SortOrder)
            .ToListAsync(cancellationToken);
        var target = images.FirstOrDefault(image => image.Id == imageId);
        if (target is null)
        {
            return NotFound();
        }

        images.Remove(target);
        images.Insert(Math.Min(request.SortOrder, images.Count), target);
        target.AltText = string.IsNullOrWhiteSpace(request.AltText) ? null : request.AltText.Trim();
        for (var index = 0; index < images.Count; index++)
        {
            images[index].SortOrder = index;
        }

        await _dbContext.SaveChangesAsync(cancellationToken);
        await WriteAuditAsync(
            "ProductImageUpdated",
            "Product",
            id.ToString(),
            $"Updated product image order and metadata for image {imageId}.",
            cancellationToken);
        return Ok(target);
    }

    [HttpDelete("products/{id:guid}/images/{imageId:guid}")]
    public async Task<IActionResult> DeleteProductImage(
        Guid id,
        Guid imageId,
        CancellationToken cancellationToken)
    {
        if (!_environment.IsDevelopment())
        {
            return Problem(
                statusCode: StatusCodes.Status503ServiceUnavailable,
                title: "Local product image management is available only in Development.");
        }

        var image = await _dbContext.ProductImages.FirstOrDefaultAsync(
            current => current.Id == imageId && current.ProductId == id,
            cancellationToken);
        if (image is null)
        {
            return NotFound();
        }

        var path = Path.Combine(GetLocalImageDirectory(), Path.GetFileName(image.FileName));
        if (System.IO.File.Exists(path))
        {
            System.IO.File.Delete(path);
        }

        _dbContext.ProductImages.Remove(image);
        var remainingImages = await _dbContext.ProductImages
            .Where(current => current.ProductId == id && current.Id != imageId)
            .OrderBy(current => current.SortOrder)
            .ToListAsync(cancellationToken);
        for (var index = 0; index < remainingImages.Count; index++)
        {
            remainingImages[index].SortOrder = index;
        }

        await _dbContext.SaveChangesAsync(cancellationToken);
        await WriteAuditAsync("ProductImageDeleted", "Product", id.ToString(), "Deleted a product image.", cancellationToken);
        return NoContent();
    }

    [HttpDelete("products/{id:guid}")]
    public async Task<ActionResult> DeleteProduct(Guid id, CancellationToken cancellationToken)
    {
        var products = await _productRepository.GetAllForAdministrationAsync(cancellationToken);
        var product = products.FirstOrDefault(current => current.Id == id);
        var deleted = await _productRepository.DeleteAsync(id, cancellationToken);
        if (!deleted)
        {
            return NotFound();
        }

        await WriteAuditAsync("ProductDeleted", "Product", id.ToString(), $"Deactivated product '{product?.Name ?? id.ToString()}'.", cancellationToken);
        return NoContent();
    }

    [HttpPost("products/{id:guid}/variants/{variantId:guid}/inventory")]
    public async Task<ActionResult<ProductVariant>> AdjustVariantInventory(
        Guid id,
        Guid variantId,
        [FromBody] VariantInventoryAdjustmentRequest request,
        CancellationToken cancellationToken)
    {
        try
        {
            await _inventoryService.AdjustAsync(
                new InventoryAdjustmentCommand(
                    id,
                    variantId,
                    request.Delta,
                    request.Reason,
                    GetAdminCustomerId()),
                cancellationToken);
        }
        catch (KeyNotFoundException)
        {
            return NotFound();
        }
        catch (ArgumentException exception)
        {
            return BadRequest(exception.Message);
        }
        catch (InvalidOperationException exception)
        {
            return Conflict(exception.Message);
        }

        var result = await _dbContext.ProductVariants.AsNoTracking()
            .FirstAsync(current => current.Id == variantId, cancellationToken);
        await WriteAuditAsync(
            "VariantInventoryAdjusted",
            "ProductVariant",
            variantId.ToString(),
            $"Adjusted stock by {request.Delta}. Reason: {request.Reason.Trim()}",
            cancellationToken);
        return Ok(result);
    }

    [HttpGet("orders")]
    public async Task<ActionResult<IReadOnlyList<OrderSummaryDto>>> GetOrders(CancellationToken cancellationToken)
    {
        var orders = await _checkoutService.GetAllOrdersAsync(cancellationToken);
        return Ok(orders);
    }

    [HttpPatch("orders/{id:guid}/status")]
    public async Task<ActionResult<OrderSummaryDto>> UpdateOrderStatus(
        Guid id,
        [FromBody] StatusUpdateRequest request,
        CancellationToken cancellationToken)
    {
        var allowedStatuses = new[] { "Processing", "Shipped", "Delivered", "Cancelled", "Refunded" };
        if (string.IsNullOrWhiteSpace(request.Status) ||
            !allowedStatuses.Contains(request.Status, StringComparer.OrdinalIgnoreCase))
        {
            return BadRequest($"Status must be one of: {string.Join(", ", allowedStatuses)}.");
        }

        if (!string.IsNullOrWhiteSpace(request.TrackingUrl) &&
            (request.TrackingUrl.Trim().Length > 2048 ||
             !Uri.TryCreate(request.TrackingUrl, UriKind.Absolute, out var trackingUri) ||
             trackingUri.Scheme != Uri.UriSchemeHttps))
        {
            return BadRequest("Tracking URL must be an absolute HTTPS URL.");
        }

        if (request.CarrierName?.Trim().Length > 100 ||
            request.TrackingNumber?.Trim().Length > 120 ||
            request.Description?.Trim().Length > 500 ||
            request.Location?.Trim().Length > 200)
        {
            return BadRequest("Carrier, tracking, description, or location exceeds the allowed length.");
        }

        if (request.EstimatedDeliveryAtUtc <= DateTimeOffset.UtcNow)
        {
            return BadRequest("Estimated delivery must be a future date.");
        }

        try
        {
            var order = await _checkoutService.UpdateOrderStatusAsync(
                id,
                new OrderFulfillmentUpdate(
                    request.Status,
                    request.CarrierName,
                    request.TrackingNumber,
                    request.TrackingUrl,
                    request.EstimatedDeliveryAtUtc,
                    request.Description,
                    request.Location),
                cancellationToken);
            await WriteAuditAsync(
                "OrderStatusUpdated",
                "Order",
                id.ToString(),
                $"Changed order status to '{order.Status}' and updated delivery tracking.",
                cancellationToken);
            return Ok(order);
        }
        catch (KeyNotFoundException)
        {
            return NotFound();
        }
        catch (InvalidOperationException exception)
        {
            return Conflict(exception.Message);
        }
    }

    [HttpPatch("orders/{id:guid}/shipments/{shipmentId:guid}")]
    public async Task<ActionResult<OrderSummaryDto>> UpdateShipment(
        Guid id,
        Guid shipmentId,
        [FromBody] StatusUpdateRequest request,
        CancellationToken cancellationToken)
    {
        var allowedStatuses = new[] { "Processing", "Shipped", "Delivered", "Cancelled", "Refunded" };
        if (string.IsNullOrWhiteSpace(request.Status) ||
            !allowedStatuses.Contains(request.Status, StringComparer.OrdinalIgnoreCase))
        {
            return BadRequest($"Shipment status must be one of: {string.Join(", ", allowedStatuses)}.");
        }

        if (!string.IsNullOrWhiteSpace(request.TrackingUrl) &&
            (request.TrackingUrl.Trim().Length > 2048 ||
             !Uri.TryCreate(request.TrackingUrl, UriKind.Absolute, out var trackingUri) ||
             trackingUri.Scheme != Uri.UriSchemeHttps))
        {
            return BadRequest("Tracking URL must be an absolute HTTPS URL.");
        }

        if (!string.IsNullOrWhiteSpace(request.LabelUrl) &&
            (request.LabelUrl.Trim().Length > 2048 ||
             !Uri.TryCreate(request.LabelUrl, UriKind.Absolute, out var labelUri) ||
             labelUri.Scheme != Uri.UriSchemeHttps))
        {
            return BadRequest("Shipment label URL must be an absolute HTTPS URL.");
        }

        if (request.CarrierName?.Trim().Length > 100 ||
            request.TrackingNumber?.Trim().Length > 120 ||
            request.Description?.Trim().Length > 500 ||
            request.Location?.Trim().Length > 200)
        {
            return BadRequest("Carrier, tracking, description, or location exceeds the allowed length.");
        }

        if (request.EstimatedDeliveryAtUtc.HasValue &&
            request.EstimatedDeliveryAtUtc.Value <= DateTimeOffset.UtcNow)
        {
            return BadRequest("Estimated delivery must be a future date.");
        }

        try
        {
            var order = await _checkoutService.UpdateShipmentAsync(
                id,
                shipmentId,
                new ShipmentFulfillmentUpdate(
                    request.Status,
                    request.CarrierName,
                    request.TrackingNumber,
                    request.TrackingUrl,
                    request.EstimatedDeliveryAtUtc,
                    request.Description,
                    request.Location,
                    LabelUrl: request.LabelUrl),
                cancellationToken);
            await WriteAuditAsync(
                "ShipmentUpdated",
                "OrderShipment",
                shipmentId.ToString(),
                $"Updated shipment status to '{request.Status}' for order '{order.OrderNumber}'.",
                cancellationToken);
            return Ok(order);
        }
        catch (KeyNotFoundException)
        {
            return NotFound();
        }
        catch (InvalidOperationException exception)
        {
            return Conflict(exception.Message);
        }
    }

    [HttpPost("orders/{id:guid}/shipments/{shipmentId:guid}/split")]
    public async Task<ActionResult<OrderSummaryDto>> SplitShipment(
        Guid id,
        Guid shipmentId,
        [FromBody] SplitShipmentItemsRequest request,
        CancellationToken cancellationToken)
    {
        try
        {
            var order = await _checkoutService.SplitShipmentAsync(
                new ShipmentSplitRequest(id, shipmentId, request.Items),
                cancellationToken);
            await WriteAuditAsync(
                "ShipmentSplit",
                "OrderShipment",
                shipmentId.ToString(),
                $"Split shipment allocations for order '{order.OrderNumber}'.",
                cancellationToken);
            return Ok(order);
        }
        catch (ArgumentException exception)
        {
            return BadRequest(exception.Message);
        }
        catch (KeyNotFoundException)
        {
            return NotFound();
        }
        catch (InvalidOperationException exception)
        {
            return Conflict(exception.Message);
        }
    }

    [HttpPost("inventory/adjustments")]
    public async Task<ActionResult<Product>> AdjustInventory(
        [FromBody] InventoryAdjustmentRequest request,
        CancellationToken cancellationToken)
    {
        InventoryStockDto adjusted;
        try
        {
            adjusted = await _inventoryService.AdjustAsync(
                new InventoryAdjustmentCommand(
                    request.ProductId,
                    null,
                    request.Delta,
                    request.Reason,
                    GetAdminCustomerId()),
                cancellationToken);
        }
        catch (KeyNotFoundException)
        {
            return NotFound();
        }
        catch (ArgumentException exception)
        {
            return BadRequest(exception.Message);
        }
        catch (InvalidOperationException exception)
        {
            return Conflict(exception.Message);
        }

        var updated = await _productRepository.GetByIdAsync(request.ProductId, cancellationToken);
        if (updated is null)
        {
            throw new InvalidOperationException("Product inventory adjustment completed but the product could not be reloaded.");
        }

        await WriteAuditAsync(
            "InventoryAdjusted",
            "Product",
            request.ProductId.ToString(),
            $"Adjusted stock by {request.Delta}; new quantity {adjusted.StockQuantity}. Reason: {request.Reason.Trim()}",
            cancellationToken);
        return Ok(updated);
    }

    [HttpGet("inventory/low-stock")]
    public async Task<ActionResult<IReadOnlyList<InventoryStockDto>>> GetLowStock(
        [FromQuery] int threshold = 5,
        [FromQuery] int limit = 100,
        CancellationToken cancellationToken = default)
    {
        if (threshold is < 0 or > 1_000_000 || limit is < 1 or > 500)
        {
            return BadRequest("Threshold must be between 0 and 1000000 and limit between 1 and 500.");
        }

        return Ok(await _inventoryService.GetLowStockAsync(threshold, limit, cancellationToken));
    }

    [HttpGet("inventory/movements")]
    public async Task<ActionResult<IReadOnlyList<InventoryMovementDto>>> GetInventoryMovements(
        [FromQuery] Guid? productId,
        [FromQuery] Guid? productVariantId,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 50,
        CancellationToken cancellationToken = default)
    {
        try
        {
            return Ok(await _inventoryService.GetMovementsAsync(
                productId,
                productVariantId,
                page,
                pageSize,
                cancellationToken));
        }
        catch (ArgumentException exception)
        {
            return BadRequest(exception.Message);
        }
    }

    [HttpGet("audit-logs")]
    public async Task<ActionResult<AuditLogPage>> GetAuditLogs(
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 25,
        [FromQuery] string? action = null,
        [FromQuery] string? entityType = null,
        [FromQuery] string? actorEmail = null,
        [FromQuery] string? entityId = null,
        [FromQuery] DateTimeOffset? fromUtc = null,
        [FromQuery] DateTimeOffset? toUtc = null,
        CancellationToken cancellationToken = default)
    {
        if (page < 1 || page > 1_000_000 || pageSize is < 1 or > 100 ||
            action?.Length > 100 || entityType?.Length > 100 ||
            actorEmail?.Length > 320 || entityId?.Length > 100 ||
            !IsValidAuditRange(fromUtc, toUtc))
        {
            return BadRequest("Audit filters, page, page size, or UTC date range are invalid.");
        }

        var logs = await _auditLogService.GetPageAsync(
            page,
            pageSize,
            action,
            entityType,
            cancellationToken,
            actorEmail,
            entityId,
            fromUtc,
            toUtc);
        return Ok(logs);
    }

    private static bool IsValidAuditRange(DateTimeOffset? fromUtc, DateTimeOffset? toUtc)
    {
        if (!fromUtc.HasValue || !toUtc.HasValue)
        {
            return true;
        }

        var range = toUtc.Value - fromUtc.Value;
        return range > TimeSpan.Zero && range <= TimeSpan.FromDays(366);
    }

    private Task WriteAuditAsync(
        string action,
        string entityType,
        string entityId,
        string details,
        CancellationToken cancellationToken)
    {
        Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var actorId);
        return _auditLogService.WriteAsync(
            new AuditLogEntry(
                actorId == Guid.Empty ? null : actorId,
                User.FindFirstValue(ClaimTypes.Email) ?? "unknown",
                User.FindFirstValue(ClaimTypes.Role) ?? "Admin",
                action,
                entityType,
                entityId,
                details,
                HttpContext.Connection.RemoteIpAddress?.ToString()),
            cancellationToken);
    }

    private Guid? GetAdminCustomerId()
    {
        return Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var actorId)
            ? actorId
            : null;
    }

    private async Task<string?> ValidateProductUniquenessAsync(
        Product product,
        Guid? excludedProductId,
        CancellationToken cancellationToken)
    {
        var products = await _productRepository.GetAllForAdministrationAsync(cancellationToken);
        var slug = NormalizeProductSlug(product.Slug, product.Name);
        if (products.Any(existing =>
                (!excludedProductId.HasValue || existing.Id != excludedProductId.Value) &&
                string.Equals(existing.Slug, slug, StringComparison.OrdinalIgnoreCase)))
        {
            return "A product with this slug already exists.";
        }

        var existingSkus = products
            .Where(existing => !excludedProductId.HasValue || existing.Id != excludedProductId.Value)
            .SelectMany(existing => existing.Variants.Select(variant => variant.Sku).Append(existing.Sku))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        if (existingSkus.Contains(product.Sku.Trim()))
        {
            return "A product or variant with this SKU already exists.";
        }

        if (product.Variants.Any(variant =>
                existingSkus.Contains(variant.Sku.Trim())))
        {
            return "A product or variant with this SKU already exists.";
        }

        var variantSkuSet = product.Variants.Select(variant => variant.Sku.Trim()).ToHashSet(StringComparer.OrdinalIgnoreCase);
        if (variantSkuSet.Contains(product.Sku))
        {
            return "A product and its variants cannot share the same SKU.";
        }

        var activeCategories = await _categoryRepository.GetAllAsync(cancellationToken);
        return activeCategories.Any(category => category.Id == product.CategoryId)
            ? null
            : "Choose an active product category.";
    }

    private static bool IsValidProduct(Product product, out string validationError)
    {
        if (string.IsNullOrWhiteSpace(product.Name) || product.Name.Trim().Length > 200)
        {
            validationError = "Product name is required and must be 200 characters or fewer.";
            return false;
        }

        if (string.IsNullOrWhiteSpace(product.Sku) || product.Sku.Trim().Length > 80)
        {
            validationError = "A product SKU is required and must be 80 characters or fewer.";
            return false;
        }

        if (product.Slug?.Trim().Length > 220 ||
            product.Description?.Length > 4000 ||
            product.CardOffer?.Length > 500 ||
            product.ImageUrl?.Length > 2048)
        {
            validationError = "Slug, description, offer, or image URL exceeds the allowed length.";
            return false;
        }

        if (product.Price < 0 || product.StockQuantity < 0)
        {
            validationError = "Price and stock quantity cannot be negative.";
            return false;
        }

        if (product.Currency?.Length != 3)
        {
            validationError = "Currency must be a three-character ISO code.";
            return false;
        }

        if (!string.IsNullOrWhiteSpace(product.ImageUrl) &&
            (!Uri.TryCreate(product.ImageUrl, UriKind.Absolute, out var imageUri) ||
             imageUri.Scheme != Uri.UriSchemeHttps))
        {
            validationError = "Product images must use an absolute HTTPS URL.";
            return false;
        }

        if (product.Brand?.Trim().Length > 120)
        {
            validationError = "Brand must be 120 characters or fewer.";
            return false;
        }

        if (product.SeoTitle?.Length > 70 || product.SeoDescription?.Length > 180)
        {
            validationError = "SEO title must be 70 characters or fewer and SEO description must be 180 characters or fewer.";
            return false;
        }

        if (string.IsNullOrWhiteSpace(product.SellerName) || product.SellerName.Trim().Length > 120)
        {
            validationError = "Seller name is required and must be 120 characters or fewer.";
            return false;
        }

        if (string.IsNullOrWhiteSpace(product.SellerContactEmail) ||
            product.SellerContactEmail.Trim().Length > 320 ||
            !MailAddress.TryCreate(product.SellerContactEmail.Trim(), out _))
        {
            validationError = "A valid seller contact email is required.";
            return false;
        }

        if (product.EstimatedDeliveryDays is < 1 or > 90)
        {
            validationError = "Estimated delivery must be between 1 and 90 days.";
            return false;
        }

        if (product.DiscountPercentage is < 0 or > 100)
        {
            validationError = "Discount percentage must be between 0 and 100.";
            return false;
        }

        if (product.Variants is null || product.Variants.Count > 100)
        {
            validationError = "A product can have at most 100 variants.";
            return false;
        }

        if (product.Variants.Any(variant =>
                string.IsNullOrWhiteSpace(variant.Name) ||
                variant.Name.Trim().Length > 200 ||
                string.IsNullOrWhiteSpace(variant.Sku) ||
                variant.Sku.Trim().Length > 80 ||
                variant.StockQuantity < 0 ||
                variant.Price < 0 ||
                variant.DiscountPercentage is < 0 or > 100))
        {
            validationError = "Variant names, SKUs, prices, discounts, or stock values are invalid.";
            return false;
        }

        if (product.Variants.Select(variant => variant.Name.Trim()).Distinct(StringComparer.OrdinalIgnoreCase).Count() != product.Variants.Count ||
            product.Variants.Select(variant => variant.Sku.Trim()).Distinct(StringComparer.OrdinalIgnoreCase).Count() != product.Variants.Count)
        {
            validationError = "Variant names and SKUs must be unique within the product.";
            return false;
        }

        if (product.CategoryId == Guid.Empty)
        {
            validationError = "A product category is required.";
            return false;
        }

        validationError = string.Empty;
        return true;
    }

    private static bool IsValidPublicationStatus(string? status) =>
        status is "Draft" or "Published" or "Archived";

    private static string NormalizeProductSlug(string? slug, string name)
    {
        var value = string.IsNullOrWhiteSpace(slug) ? name : slug;
        return string.Join('-', value.Trim().ToLowerInvariant()
            .Split([' ', '-'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));
    }

    private string GetLocalImageDirectory()
    {
        var configuredPath = _configuration["ProductImages:LocalPath"];
        return string.IsNullOrWhiteSpace(configuredPath)
            ? Path.Combine(_environment.ContentRootPath, "App_Data", "product-images")
            : Path.IsPathRooted(configuredPath)
                ? configuredPath
                : Path.Combine(_environment.ContentRootPath, configuredPath);
    }

    private static async Task<(string Extension, string ContentType)?> DetectImageFormatAsync(
        IFormFile file,
        CancellationToken cancellationToken)
    {
        var header = new byte[12];
        await using var stream = file.OpenReadStream();
        var read = await stream.ReadAsync(header.AsMemory(), cancellationToken);
        if (read >= 3 && header[0] == 0xFF && header[1] == 0xD8 && header[2] == 0xFF)
        {
            return ("jpg", "image/jpeg");
        }

        if (read >= 8 && header.AsSpan(0, 8).SequenceEqual(new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 }))
        {
            return ("png", "image/png");
        }

        if (read >= 12 &&
            header.AsSpan(0, 4).SequenceEqual("RIFF"u8) &&
            header.AsSpan(8, 4).SequenceEqual("WEBP"u8))
        {
            return ("webp", "image/webp");
        }

        return null;
    }

    private static string NormalizeCategorySlug(string slug, string name)
    {
        var value = string.IsNullOrWhiteSpace(slug) ? name : slug;
        return string.Join('-', value.Trim().ToLowerInvariant()
            .Split([' ', '-'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));
    }
}

public record StatusUpdateRequest(
    string Status,
    string? CarrierName = null,
    string? TrackingNumber = null,
    string? TrackingUrl = null,
    DateTimeOffset? EstimatedDeliveryAtUtc = null,
    string? Description = null,
    string? Location = null,
    string? LabelUrl = null);
public record VariantInventoryAdjustmentRequest(int Delta, string Reason);
