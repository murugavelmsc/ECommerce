using System.Net;
using System.Net.Mail;
using Microsoft.Extensions.Configuration;
using Shop.Application.Abstractions;

namespace Shop.Infrastructure.Identity;

public sealed class SmtpEmailSender(IConfiguration configuration) : IEmailSender
{
    private string? Host => configuration["Email:Smtp:Host"];
    private string? FromAddress => configuration["Email:Smtp:FromAddress"];
    public bool IsConfigured => !string.IsNullOrWhiteSpace(Host) &&
                               !string.IsNullOrWhiteSpace(FromAddress) &&
                               int.TryParse(configuration["Email:Smtp:Port"], out var port) &&
                               port is > 0 and <= 65535;

    public async Task SendAsync(
        string recipient,
        string subject,
        string body,
        CancellationToken cancellationToken = default)
    {
        if (!IsConfigured)
        {
            throw new InvalidOperationException("Email delivery is not configured.");
        }

        var from = new MailAddress(FromAddress!);
        using var message = new MailMessage(from, new MailAddress(recipient))
        {
            Subject = subject,
            Body = body,
            IsBodyHtml = true
        };

        using var client = new SmtpClient(Host!, int.Parse(configuration["Email:Smtp:Port"]!))
        {
            EnableSsl = bool.TryParse(configuration["Email:Smtp:EnableSsl"], out var enableSsl) && enableSsl,
            UseDefaultCredentials = false
        };
        var username = configuration["Email:Smtp:Username"];
        var password = configuration["Email:Smtp:Password"];
        if (!string.IsNullOrWhiteSpace(username))
        {
            client.Credentials = new NetworkCredential(username, password);
        }

        await client.SendMailAsync(message, cancellationToken);
    }
}
