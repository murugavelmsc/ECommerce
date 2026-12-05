using System.Text.Json;
using Shop.Domain.Entities;
using Shop.Infrastructure.Persistence;

namespace Shop.Infrastructure.Notifications;

public static class NotificationOutbox
{
    public static void Enqueue(
        CommerceDbContext dbContext,
        string templateKey,
        string recipient,
        IReadOnlyDictionary<string, string> data,
        DateTimeOffset? createdAtUtc = null)
    {
        if (string.IsNullOrWhiteSpace(templateKey) ||
            string.IsNullOrWhiteSpace(recipient) ||
            recipient.Length > 320 ||
            templateKey.Length > 100)
        {
            throw new ArgumentException("Notification template and recipient are required.");
        }

        var now = createdAtUtc ?? DateTimeOffset.UtcNow;
        var messageId = Guid.NewGuid();
        var serializedData = JsonSerializer.Serialize(data);
        var payload = JsonSerializer.Serialize(new
        {
            templateKey,
            recipient,
            data
        });
        if (payload.Length > 16000 || serializedData.Length > 16000)
        {
            throw new ArgumentException("Notification payload exceeds the supported size.");
        }

        dbContext.OutboxMessages.Add(new OutboxMessage
        {
            Id = messageId,
            Type = "EmailNotification",
            Payload = payload,
            CreatedAtUtc = now
        });
        dbContext.NotificationJobs.Add(new NotificationJob
        {
            Id = Guid.NewGuid(),
            OutboxMessageId = messageId,
            TemplateKey = templateKey,
            Recipient = recipient,
            DataJson = serializedData,
            Status = "Pending",
            NextAttemptAtUtc = now,
            CreatedAtUtc = now
        });
    }
}
