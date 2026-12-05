namespace Shop.Application.Abstractions;

/// <summary>One safe storefront content block. Text is rendered as text, never as HTML.</summary>
public sealed record ContentBlockDto(string Type, string Text, string? ImageUrl = null, string? LinkUrl = null);

/// <summary>A public or administrative view of a content page.</summary>
public sealed record ContentPageDto(
    Guid Id,
    string Slug,
    string Title,
    string Summary,
    IReadOnlyList<ContentBlockDto> Blocks,
    string Status,
    DateTimeOffset? ScheduledAtUtc,
    DateTimeOffset? PublishedAtUtc,
    DateTimeOffset UpdatedAtUtc,
    int Version);

/// <summary>Request to create or update a content page.</summary>
public sealed record SaveContentPageRequest(
    string Slug,
    string Title,
    string Summary,
    IReadOnlyList<ContentBlockDto> Blocks,
    string Status,
    DateTimeOffset? ScheduledAtUtc,
    string ChangeReason);

/// <summary>Historical page version available for review or rollback.</summary>
public sealed record ContentPageVersionDto(
    Guid Id,
    int Version,
    Guid ActorId,
    string ChangeReason,
    DateTimeOffset CreatedAtUtc);

public interface IContentManagementService
{
    Task<IReadOnlyList<ContentPageDto>> GetPublicPagesAsync(CancellationToken cancellationToken = default);
    Task<ContentPageDto?> GetPublicPageAsync(string slug, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<ContentPageDto>> GetAdminPagesAsync(CancellationToken cancellationToken = default);
    Task<ContentPageDto?> GetAdminPageAsync(Guid id, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<ContentPageVersionDto>> GetHistoryAsync(Guid id, CancellationToken cancellationToken = default);
    Task<ContentPageDto> CreateAsync(SaveContentPageRequest request, Guid actorId, CancellationToken cancellationToken = default);
    Task<ContentPageDto?> UpdateAsync(Guid id, SaveContentPageRequest request, Guid actorId, CancellationToken cancellationToken = default);
    Task<ContentPageDto?> RollbackAsync(Guid id, int version, Guid actorId, string reason, CancellationToken cancellationToken = default);
    Task<int> PublishScheduledAsync(CancellationToken cancellationToken = default);
}
