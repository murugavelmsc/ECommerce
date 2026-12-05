using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using Shop.Application.Abstractions;
using Shop.Domain.Entities;
using System.Data;

namespace Shop.Infrastructure.Persistence;

public sealed class EntityContentManagementService(CommerceDbContext dbContext) : IContentManagementService
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);
    private static readonly Regex SlugPattern = new("^[a-z0-9]+(?:-[a-z0-9]+)*$", RegexOptions.Compiled);

    public async Task<IReadOnlyList<ContentPageDto>> GetPublicPagesAsync(CancellationToken cancellationToken = default)
    {
        var now = DateTimeOffset.UtcNow;
        var pages = await dbContext.ContentPages.AsNoTracking()
            .Where(page => page.Status == "Published" && page.PublishedAtUtc <= now)
            .OrderBy(page => page.Title)
            .Take(100)
            .ToListAsync(cancellationToken);
        return pages.Select(page => Map(page)).ToList();
    }

    public async Task<ContentPageDto?> GetPublicPageAsync(string slug, CancellationToken cancellationToken = default)
    {
        var normalizedSlug = slug.Trim().ToLowerInvariant();
        var now = DateTimeOffset.UtcNow;
        var page = await dbContext.ContentPages.AsNoTracking()
            .FirstOrDefaultAsync(
                item => item.Slug == normalizedSlug && item.Status == "Published" && item.PublishedAtUtc <= now,
                cancellationToken);
        return page is null ? null : Map(page);
    }

    public async Task<IReadOnlyList<ContentPageDto>> GetAdminPagesAsync(CancellationToken cancellationToken = default)
    {
        var pages = await dbContext.ContentPages.AsNoTracking()
            .OrderByDescending(page => page.UpdatedAtUtc)
            .Take(200)
            .ToListAsync(cancellationToken);
        return pages.Select(page => Map(page)).ToList();
    }

    public async Task<ContentPageDto?> GetAdminPageAsync(Guid id, CancellationToken cancellationToken = default)
    {
        var page = await dbContext.ContentPages.AsNoTracking()
            .FirstOrDefaultAsync(item => item.Id == id, cancellationToken);
        return page is null ? null : Map(page);
    }

    public async Task<IReadOnlyList<ContentPageVersionDto>> GetHistoryAsync(Guid id, CancellationToken cancellationToken = default)
    {
        if (!await dbContext.ContentPages.AnyAsync(page => page.Id == id, cancellationToken))
        {
            return [];
        }

        return await dbContext.ContentPublicationHistory.AsNoTracking()
            .Where(history => history.ContentPageId == id)
            .OrderByDescending(history => history.Version)
            .Take(100)
            .Select(history => new ContentPageVersionDto(
                history.Id, history.Version, history.ActorId, history.ChangeReason, history.CreatedAtUtc))
            .ToListAsync(cancellationToken);
    }

    public async Task<ContentPageDto> CreateAsync(
        SaveContentPageRequest request,
        Guid actorId,
        CancellationToken cancellationToken = default)
    {
        Validate(request, actorId);
        var slug = request.Slug.Trim().ToLowerInvariant();
        await using var transaction = await dbContext.Database.BeginTransactionAsync(
            IsolationLevel.Serializable,
            cancellationToken);
        if (await dbContext.ContentPages.AnyAsync(page => page.Slug == slug, cancellationToken))
        {
            throw new InvalidOperationException("A content page already uses this slug.");
        }

        var now = DateTimeOffset.UtcNow;
        var page = new ContentPage
        {
            Id = Guid.NewGuid(),
            Slug = slug,
            Title = request.Title.Trim(),
            Summary = request.Summary.Trim(),
            BlocksJson = SerializeBlocks(request.Blocks),
            Status = request.Status,
            ScheduledAtUtc = request.Status == "Scheduled" ? request.ScheduledAtUtc : null,
            PublishedAtUtc = request.Status == "Published" ? now : null,
            CreatedById = actorId,
            UpdatedById = actorId,
            CreatedAtUtc = now,
            UpdatedAtUtc = now,
            CurrentVersion = 1
        };
        dbContext.ContentPages.Add(page);
        dbContext.ContentPublicationHistory.Add(NewHistory(page, actorId, request.ChangeReason.Trim(), 1, now));
        await dbContext.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return Map(page, 1);
    }

    public async Task<ContentPageDto?> UpdateAsync(
        Guid id,
        SaveContentPageRequest request,
        Guid actorId,
        CancellationToken cancellationToken = default)
    {
        Validate(request, actorId);
        await using var transaction = await dbContext.Database.BeginTransactionAsync(
            IsolationLevel.Serializable,
            cancellationToken);
        var page = await dbContext.ContentPages
            .FirstOrDefaultAsync(item => item.Id == id, cancellationToken);
        if (page is null)
        {
            return null;
        }

        var slug = request.Slug.Trim().ToLowerInvariant();
        if (await dbContext.ContentPages.AnyAsync(item => item.Id != id && item.Slug == slug, cancellationToken))
        {
            throw new InvalidOperationException("A content page already uses this slug.");
        }

        var now = DateTimeOffset.UtcNow;
        page.Slug = slug;
        page.Title = request.Title.Trim();
        page.Summary = request.Summary.Trim();
        page.BlocksJson = SerializeBlocks(request.Blocks);
        page.Status = request.Status;
        page.ScheduledAtUtc = request.Status == "Scheduled" ? request.ScheduledAtUtc : null;
        page.PublishedAtUtc = request.Status == "Published" ? page.PublishedAtUtc ?? now : null;
        page.UpdatedById = actorId;
        page.UpdatedAtUtc = now;
        page.CurrentVersion++;
        dbContext.ContentPublicationHistory.Add(NewHistory(
            page, actorId, request.ChangeReason.Trim(), page.CurrentVersion, now));
        await dbContext.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return Map(page);
    }

    public async Task<ContentPageDto?> RollbackAsync(
        Guid id,
        int version,
        Guid actorId,
        string reason,
        CancellationToken cancellationToken = default)
    {
        if (version < 1 || actorId == Guid.Empty || string.IsNullOrWhiteSpace(reason) || reason.Trim().Length > 500)
        {
            throw new ArgumentException("A valid version, actor, and rollback reason are required.");
        }

        await using var transaction = await dbContext.Database.BeginTransactionAsync(
            IsolationLevel.Serializable,
            cancellationToken);
        var page = await dbContext.ContentPages.FirstOrDefaultAsync(item => item.Id == id, cancellationToken);
        if (page is null)
        {
            return null;
        }

        var previousVersion = await dbContext.ContentPublicationHistory.AsNoTracking()
            .FirstOrDefaultAsync(
                item => item.ContentPageId == id && item.Version == version,
                cancellationToken);
        if (previousVersion is null)
        {
            return null;
        }

        var snapshot = JsonSerializer.Deserialize<PageSnapshot>(previousVersion.SnapshotJson, JsonOptions)
            ?? throw new InvalidOperationException("The stored content version is invalid.");
        if (await dbContext.ContentPages.AnyAsync(
                item => item.Id != id && item.Slug == snapshot.Slug,
                cancellationToken))
        {
            throw new InvalidOperationException("The historical slug is currently used by another content page.");
        }

        var now = DateTimeOffset.UtcNow;
        page.Slug = snapshot.Slug;
        page.Title = snapshot.Title;
        page.Summary = snapshot.Summary;
        page.BlocksJson = snapshot.BlocksJson;
        page.Status = snapshot.Status;
        page.ScheduledAtUtc = snapshot.ScheduledAtUtc;
        page.PublishedAtUtc = snapshot.PublishedAtUtc;
        page.UpdatedById = actorId;
        page.UpdatedAtUtc = now;
        page.CurrentVersion++;
        dbContext.ContentPublicationHistory.Add(NewHistory(
            page, actorId, reason.Trim(), page.CurrentVersion, now));
        await dbContext.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return Map(page);
    }

    public async Task<int> PublishScheduledAsync(CancellationToken cancellationToken = default)
    {
        var now = DateTimeOffset.UtcNow;
        var pages = await dbContext.ContentPages
            .Where(page => page.Status == "Scheduled" && page.ScheduledAtUtc <= now)
            .OrderBy(page => page.ScheduledAtUtc)
            .Take(100)
            .ToListAsync(cancellationToken);
        if (pages.Count == 0)
        {
            return 0;
        }

        foreach (var page in pages)
        {
            page.Status = "Published";
            page.PublishedAtUtc = now;
            page.UpdatedAtUtc = now;
            page.CurrentVersion++;
            dbContext.ContentPublicationHistory.Add(NewHistory(
                page, Guid.Empty, "Automatically published at the scheduled time.", page.CurrentVersion, now));
        }

        await dbContext.SaveChangesAsync(cancellationToken);
        return pages.Count;
    }

    private static ContentPublicationHistory NewHistory(
        ContentPage page,
        Guid actorId,
        string reason,
        int version,
        DateTimeOffset now) =>
        new()
        {
            Id = Guid.NewGuid(),
            ContentPageId = page.Id,
            Version = version,
            SnapshotJson = JsonSerializer.Serialize(new PageSnapshot(
                page.Slug, page.Title, page.Summary, page.BlocksJson, page.Status,
                page.ScheduledAtUtc, page.PublishedAtUtc), JsonOptions),
            ActorId = actorId,
            ChangeReason = reason,
            CreatedAtUtc = now
        };

    private static ContentPageDto Map(ContentPage page, int? knownVersion = null) =>
        new(
            page.Id,
            page.Slug,
            page.Title,
            page.Summary,
            JsonSerializer.Deserialize<List<ContentBlockDto>>(page.BlocksJson, JsonOptions) ?? [],
            page.Status,
            page.ScheduledAtUtc,
            page.PublishedAtUtc,
            page.UpdatedAtUtc,
            page.CurrentVersion);

    private static string SerializeBlocks(IReadOnlyList<ContentBlockDto> blocks) =>
        JsonSerializer.Serialize(blocks, JsonOptions);

    private static void Validate(SaveContentPageRequest request, Guid actorId)
    {
        if (actorId == Guid.Empty ||
            string.IsNullOrWhiteSpace(request.Slug) ||
            request.Slug.Length > 160 ||
            !SlugPattern.IsMatch(request.Slug.Trim().ToLowerInvariant()) ||
            string.IsNullOrWhiteSpace(request.Title) ||
            request.Title.Trim().Length > 180 ||
            request.Summary is null ||
            request.Summary.Trim().Length > 500 ||
            string.IsNullOrWhiteSpace(request.ChangeReason) ||
            request.ChangeReason.Trim().Length > 500 ||
            request.Blocks is null ||
            request.Blocks.Count > 100 ||
            request.Status is not ("Draft" or "Scheduled" or "Published"))
        {
            throw new ArgumentException("Provide a valid slug, title, content, status, and change reason.");
        }

        if (request.Status == "Scheduled" &&
            (request.ScheduledAtUtc is null || request.ScheduledAtUtc <= DateTimeOffset.UtcNow))
        {
            throw new ArgumentException("Scheduled content must have a future publication time.");
        }

        foreach (var block in request.Blocks)
        {
            if (block is null ||
                block.Type is not ("Text" or "Image" or "Link") ||
                block.Text is null ||
                block.Text.Length > 12000)
            {
                throw new ArgumentException("Content blocks must use a supported type and stay within the text limit.");
            }

            if (block.Type == "Image" && !IsSafeHttpsUrl(block.ImageUrl))
            {
                throw new ArgumentException("Image blocks require a valid HTTPS image URL.");
            }

            if (block.Type == "Link" && !IsSafeHttpsUrl(block.LinkUrl))
            {
                throw new ArgumentException("Link blocks require a valid HTTPS URL.");
            }
        }

        if (SerializeBlocks(request.Blocks).Length > 40000)
        {
            throw new ArgumentException("The content page is too large.");
        }
    }

    private static bool IsSafeHttpsUrl(string? value) =>
        Uri.TryCreate(value, UriKind.Absolute, out var uri) &&
        uri.Scheme == Uri.UriSchemeHttps &&
        string.IsNullOrEmpty(uri.UserInfo);

    private sealed record PageSnapshot(
        string Slug,
        string Title,
        string Summary,
        string BlocksJson,
        string Status,
        DateTimeOffset? ScheduledAtUtc,
        DateTimeOffset? PublishedAtUtc);
}
