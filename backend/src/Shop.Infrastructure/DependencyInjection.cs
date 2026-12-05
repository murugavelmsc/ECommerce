using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Shop.Application.Abstractions;
using Shop.Infrastructure.Identity;
using Shop.Infrastructure.Payments;
using Shop.Infrastructure.Persistence;
using Shop.Infrastructure.Notifications;

namespace Shop.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddInfrastructure(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        var connectionString = configuration.GetConnectionString("CommerceDb");
        if (string.IsNullOrWhiteSpace(connectionString))
        {
            throw new InvalidOperationException("Connection string 'CommerceDb' was not configured.");
        }

        services.AddDbContext<CommerceDbContext>(options => options.UseSqlServer(connectionString));
        services.AddSingleton(serviceProvider =>
        {
            var providerConfiguration = serviceProvider.GetRequiredService<IConfiguration>();
            var client = new HttpClient();
            client.BaseAddress = new Uri("https://api.razorpay.com/v1/");
            client.Timeout = TimeSpan.FromSeconds(20);
            var keyId = providerConfiguration["Payments:Razorpay:KeyId"];
            var keySecret = providerConfiguration["Payments:Razorpay:KeySecret"];
            if (!string.IsNullOrWhiteSpace(keyId) && !string.IsNullOrWhiteSpace(keySecret))
            {
                var credentials = Convert.ToBase64String(
                    System.Text.Encoding.UTF8.GetBytes($"{keyId}:{keySecret}"));
                client.DefaultRequestHeaders.Authorization =
                    new System.Net.Http.Headers.AuthenticationHeaderValue("Basic", credentials);
            }

            return client;
        });
        services.AddScoped<ICategoryRepository, EntityCategoryRepository>();
        services.AddScoped<IAuditLogService, EntityAuditLogService>();
        services.AddScoped<ISecurityEventService, EntitySecurityEventService>();
        services.AddScoped<IBackgroundOperationsService, EntityBackgroundOperationsService>();
        services.AddScoped<IProductReviewService, EntityProductReviewService>();
        services.AddScoped<IReturnService, EntityReturnService>();
        services.AddScoped<INotificationManagementService, EntityNotificationManagementService>();
        services.AddScoped<INotificationProcessor, NotificationProcessor>();
        services.AddScoped<ICustomerAddressService, EntityCustomerAddressService>();
        services.AddScoped<IAdminDashboardService, EntityAdminDashboardService>();
        services.AddScoped<IAdminReportingService, EntityAdminReportingService>();
        services.AddScoped<IContentManagementService, EntityContentManagementService>();
        services.AddScoped<ISupportService, EntitySupportService>();
        services.AddScoped<IProductRepository, EntityProductRepository>();
        services.AddScoped<IAuthService, EntityAuthService>();
        services.AddSingleton<IEmailSender, SmtpEmailSender>();
        services.AddScoped<ICartService, EntityCartService>();
        services.AddScoped<IWishlistService, EntityWishlistService>();
        services.AddScoped<ICheckoutService, EntityCheckoutService>();
        services.AddScoped<IInventoryService, EntityInventoryService>();
        services.AddScoped<IShippingService, EntityShippingService>();
        services.AddScoped<IPaymentService, RazorpayPaymentService>();
        return services;
    }
}
