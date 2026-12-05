using Microsoft.EntityFrameworkCore;
using Shop.Domain.Entities;

namespace Shop.Infrastructure.Persistence;

public sealed class CommerceDbContext(DbContextOptions<CommerceDbContext> options) : DbContext(options)
{
    public DbSet<Category> Categories => Set<Category>();
    public DbSet<Product> Products => Set<Product>();
    public DbSet<ProductVariant> ProductVariants => Set<ProductVariant>();
    public DbSet<ProductImage> ProductImages => Set<ProductImage>();
    public DbSet<Customer> Customers => Set<Customer>();
    public DbSet<AccountActionToken> AccountActionTokens => Set<AccountActionToken>();
    public DbSet<AuthToken> AuthTokens => Set<AuthToken>();
    public DbSet<Cart> Carts => Set<Cart>();
    public DbSet<CartItem> CartItems => Set<CartItem>();
    public DbSet<WishlistItem> WishlistItems => Set<WishlistItem>();
    public DbSet<Order> Orders => Set<Order>();
    public DbSet<OrderItem> OrderItems => Set<OrderItem>();
    public DbSet<AuditLog> AuditLogs => Set<AuditLog>();
    public DbSet<SecurityEvent> SecurityEvents => Set<SecurityEvent>();
    public DbSet<BackgroundJobLease> BackgroundJobLeases => Set<BackgroundJobLease>();
    public DbSet<ProductReview> ProductReviews => Set<ProductReview>();
    public DbSet<CustomerAddress> CustomerAddresses => Set<CustomerAddress>();
    public DbSet<OrderStatusHistory> OrderStatusHistory => Set<OrderStatusHistory>();
    public DbSet<OrderShipment> OrderShipments => Set<OrderShipment>();
    public DbSet<OrderShipmentItem> OrderShipmentItems => Set<OrderShipmentItem>();
    public DbSet<OrderShipmentStatusHistory> OrderShipmentStatusHistory => Set<OrderShipmentStatusHistory>();
    public DbSet<Promotion> Promotions => Set<Promotion>();
    public DbSet<CouponRedemption> CouponRedemptions => Set<CouponRedemption>();
    public DbSet<TaxRule> TaxRules => Set<TaxRule>();
    public DbSet<ShippingOption> ShippingOptions => Set<ShippingOption>();
    public DbSet<Payment> Payments => Set<Payment>();
    public DbSet<PaymentTransaction> PaymentTransactions => Set<PaymentTransaction>();
    public DbSet<PaymentWebhookEvent> PaymentWebhookEvents => Set<PaymentWebhookEvent>();
    public DbSet<PaymentRefund> PaymentRefunds => Set<PaymentRefund>();
    public DbSet<PaymentReconciliationRun> PaymentReconciliationRuns => Set<PaymentReconciliationRun>();
    public DbSet<OrderAdjustment> OrderAdjustments => Set<OrderAdjustment>();
    public DbSet<StockMovement> StockMovements => Set<StockMovement>();
    public DbSet<StockReservation> StockReservations => Set<StockReservation>();
    public DbSet<ShipmentWebhookEvent> ShipmentWebhookEvents => Set<ShipmentWebhookEvent>();
    public DbSet<ReturnRequest> ReturnRequests => Set<ReturnRequest>();
    public DbSet<ReturnItem> ReturnItems => Set<ReturnItem>();
    public DbSet<ReturnStatusHistory> ReturnStatusHistory => Set<ReturnStatusHistory>();
    public DbSet<ReviewModerationHistory> ReviewModerationHistory => Set<ReviewModerationHistory>();
    public DbSet<NotificationTemplate> NotificationTemplates => Set<NotificationTemplate>();
    public DbSet<OutboxMessage> OutboxMessages => Set<OutboxMessage>();
    public DbSet<NotificationJob> NotificationJobs => Set<NotificationJob>();
    public DbSet<NotificationDeliveryLog> NotificationDeliveryLogs => Set<NotificationDeliveryLog>();
    public DbSet<ContentPage> ContentPages => Set<ContentPage>();
    public DbSet<ContentPublicationHistory> ContentPublicationHistory => Set<ContentPublicationHistory>();
    public DbSet<SupportTicket> SupportTickets => Set<SupportTicket>();
    public DbSet<SupportMessage> SupportMessages => Set<SupportMessage>();
    public DbSet<SupportStatusHistory> SupportStatusHistory => Set<SupportStatusHistory>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<Category>(entity =>
        {
            entity.ToTable("Categories");
            entity.HasKey(category => category.Id);
            entity.Property(category => category.Name).HasMaxLength(120).IsRequired();
            entity.Property(category => category.Slug).HasMaxLength(140).IsRequired();
            entity.Property(category => category.Description).HasMaxLength(1000);
            entity.HasIndex(category => category.Slug).IsUnique();
            entity.HasData(
                new Category { Id = Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa"), Name = "Lighting", Slug = "lighting", Description = "Lighting for home and work" },
                new Category { Id = Guid.Parse("bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb"), Name = "Seating", Slug = "seating", Description = "Chairs and comfortable seating" },
                new Category { Id = Guid.Parse("cccccccc-cccc-cccc-cccc-cccccccccccc"), Name = "Workspace", Slug = "workspace", Description = "Desks and workspace essentials" });
        });

        modelBuilder.Entity<Product>(entity =>
        {
            entity.ToTable("Products", table =>
            {
                table.HasCheckConstraint("CK_Products_Price_NonNegative", "[Price] >= 0");
                table.HasCheckConstraint("CK_Products_DiscountPercentage_Range", "[DiscountPercentage] >= 0 AND [DiscountPercentage] <= 100");
                table.HasCheckConstraint("CK_Products_StockQuantity_NonNegative", "[StockQuantity] >= 0");
            });
            entity.HasKey(product => product.Id);
            entity.Property(product => product.Name).HasMaxLength(200).IsRequired();
            entity.Property(product => product.Brand).HasMaxLength(120).IsRequired().HasDefaultValue("Unbranded");
            entity.Property(product => product.SellerName).HasMaxLength(120).IsRequired().HasDefaultValue("MarketMate");
            entity.Property(product => product.SellerContactEmail).HasMaxLength(320).IsRequired().HasDefaultValue("");
            entity.Property(product => product.EstimatedDeliveryDays).HasDefaultValue(5);
            entity.Property(product => product.PublicationStatus).HasMaxLength(20).IsRequired().HasDefaultValue("Draft");
            entity.Property(product => product.SeoTitle).HasMaxLength(70);
            entity.Property(product => product.SeoDescription).HasMaxLength(180);
            entity.Property(product => product.Slug).HasMaxLength(220).IsRequired();
            entity.Property(product => product.Sku).HasMaxLength(80).IsRequired();
            entity.Property(product => product.Description).HasMaxLength(4000);
            entity.Property(product => product.Price).HasPrecision(18, 2);
            entity.Property(product => product.DiscountPercentage).HasPrecision(5, 2);
            entity.Property(product => product.Currency).HasMaxLength(3).IsRequired();
            entity.Property(product => product.ImageUrl).HasMaxLength(2048);
            entity.Property(product => product.CardOffer).HasMaxLength(500);
            entity.Ignore(product => product.EffectivePrice);
            entity.Ignore(product => product.StockStatus);
            entity.Ignore(product => product.AverageRating);
            entity.Ignore(product => product.ReviewCount);
            entity.HasIndex(product => product.Slug).IsUnique();
            entity.HasIndex(product => product.Sku).IsUnique();
            entity.HasOne(product => product.Category)
                .WithMany(category => category.Products)
                .HasForeignKey(product => product.CategoryId)
                .OnDelete(DeleteBehavior.Restrict);
            entity.HasMany(product => product.Variants)
                .WithOne(variant => variant.Product)
                .HasForeignKey(variant => variant.ProductId)
                .OnDelete(DeleteBehavior.Cascade);
            entity.HasMany(product => product.Images)
                .WithOne(image => image.Product)
                .HasForeignKey(image => image.ProductId)
                .OnDelete(DeleteBehavior.Cascade);
            entity.HasData(
                new Product
                {
                    Id = Guid.Parse("11111111-1111-1111-1111-111111111111"),
                    CategoryId = Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa"),
                    Name = "Aurora Lamp", Brand = "Northstar", SellerName = "MarketMate Home", SellerContactEmail = "support@shop.local", Slug = "aurora-lamp", Sku = "AUR-1001",
                    Description = "Elegant ambient lighting for modern interiors.",
                    Price = 129.99m, Currency = "USD",
                    ImageUrl = "https://images.unsplash.com/photo-1505693416388-ac5ce068fe85?auto=format&fit=crop&w=900&q=80",
                    IsFeatured = true, IsActive = true, StockQuantity = 12
                    , PublicationStatus = "Published"
                },
                new Product
                {
                    Id = Guid.Parse("22222222-2222-2222-2222-222222222222"),
                    CategoryId = Guid.Parse("bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb"),
                    Name = "Orbit Chair", Brand = "Form & Field", SellerName = "MarketMate Living", SellerContactEmail = "support@shop.local", Slug = "orbit-chair", Sku = "ORB-2002",
                    Description = "A minimal lounge chair for focused productivity.",
                    Price = 249m, Currency = "USD",
                    ImageUrl = "https://images.unsplash.com/photo-1505693416388-ac5ce068fe85?auto=format&fit=crop&w=900&q=80",
                    IsFeatured = true, IsActive = true, StockQuantity = 5
                    , PublicationStatus = "Published"
                },
                new Product
                {
                    Id = Guid.Parse("33333333-3333-3333-3333-333333333333"),
                    CategoryId = Guid.Parse("cccccccc-cccc-cccc-cccc-cccccccccccc"),
                    Name = "Harbor Desk", Brand = "Workwell", SellerName = "MarketMate Workspace", SellerContactEmail = "support@shop.local", Slug = "harbor-desk", Sku = "HAR-3003",
                    Description = "Compact workspace desk built for everyday use.",
                    Price = 498.50m, Currency = "USD",
                    ImageUrl = "https://images.unsplash.com/photo-1497366754035-f200968a6e72?auto=format&fit=crop&w=900&q=80",
                    IsFeatured = true, IsActive = true, StockQuantity = 0
                    , PublicationStatus = "Published"
                });
        });

        modelBuilder.Entity<ProductVariant>(entity =>
        {
            entity.ToTable("ProductVariants", table =>
            {
                table.HasCheckConstraint("CK_ProductVariants_StockQuantity_NonNegative", "[StockQuantity] >= 0");
                table.HasCheckConstraint("CK_ProductVariants_Price_NonNegative", "[Price] IS NULL OR [Price] >= 0");
                table.HasCheckConstraint("CK_ProductVariants_DiscountPercentage_Range", "[DiscountPercentage] IS NULL OR ([DiscountPercentage] >= 0 AND [DiscountPercentage] <= 100)");
            });
            entity.HasKey(variant => variant.Id);
            entity.Property(variant => variant.Name).HasMaxLength(200).IsRequired();
            entity.Property(variant => variant.Sku).HasMaxLength(80).IsRequired();
            entity.Property(variant => variant.Price).HasPrecision(18, 2);
            entity.Property(variant => variant.DiscountPercentage).HasPrecision(5, 2);
            entity.HasIndex(variant => variant.Sku).IsUnique();
            entity.HasIndex(variant => new { variant.ProductId, variant.Name }).IsUnique();
        });

        modelBuilder.Entity<ProductImage>(entity =>
        {
            entity.ToTable("ProductImages");
            entity.HasKey(image => image.Id);
            entity.Property(image => image.Url).HasMaxLength(2048).IsRequired();
            entity.Property(image => image.FileName).HasMaxLength(100).IsRequired();
            entity.Property(image => image.ContentType).HasMaxLength(100).IsRequired();
            entity.Property(image => image.AltText).HasMaxLength(300);
            entity.HasIndex(image => new { image.ProductId, image.SortOrder });
        });

        modelBuilder.Entity<Customer>(entity =>
        {
            entity.ToTable("Customers");
            entity.HasKey(customer => customer.Id);
            entity.Property(customer => customer.Email).HasMaxLength(320).IsRequired();
            entity.Property(customer => customer.FirstName).HasMaxLength(100).IsRequired();
            entity.Property(customer => customer.LastName).HasMaxLength(100).IsRequired();
            entity.Property(customer => customer.Password).HasMaxLength(500).IsRequired();
            entity.Property(customer => customer.Role).HasMaxLength(30).IsRequired();
            entity.Property(customer => customer.NormalizedEmail).HasMaxLength(320).IsRequired();
            entity.HasIndex(customer => customer.NormalizedEmail).IsUnique();
            entity.HasIndex(customer => customer.Email).IsUnique();
        });

        modelBuilder.Entity<AccountActionToken>(entity =>
        {
            entity.ToTable("AccountActionTokens");
            entity.HasKey(token => token.TokenHash);
            entity.Property(token => token.TokenHash).HasMaxLength(64);
            entity.Property(token => token.Purpose).HasMaxLength(40).IsRequired();
            entity.Property(token => token.TargetEmail).HasMaxLength(320);
            entity.HasIndex(token => new { token.CustomerId, token.Purpose, token.ExpiresAtUtc });
            entity.HasOne<Customer>()
                .WithMany()
                .HasForeignKey(token => token.CustomerId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<AuthToken>(entity =>
        {
            entity.ToTable("AuthTokens");
            entity.HasKey(token => token.TokenHash);
            entity.Property(token => token.TokenHash).HasMaxLength(64);
            entity.HasIndex(token => token.ExpiresAtUtc);
            entity.HasOne(token => token.Customer)
                .WithMany()
                .HasForeignKey(token => token.CustomerId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<Cart>(entity =>
        {
            entity.ToTable("Carts");
            entity.HasKey(cart => cart.Id);
            entity.Property(cart => cart.Currency).HasMaxLength(3).IsRequired();
            entity.HasIndex(cart => cart.CustomerId).IsUnique();
            entity.HasMany(cart => cart.Items)
                .WithOne(item => item.Cart)
                .HasForeignKey(item => item.CartId)
                .OnDelete(DeleteBehavior.Cascade);
            entity.Ignore(cart => cart.TotalAmount);
        });

        modelBuilder.Entity<CartItem>(entity =>
        {
            entity.ToTable("CartItems", table =>
            {
                table.HasCheckConstraint("CK_CartItems_Quantity_Positive", "[Quantity] > 0");
                table.HasCheckConstraint("CK_CartItems_UnitPrice_NonNegative", "[UnitPrice] >= 0");
            });

            entity.HasKey(item => item.Id);
            entity.Property(item => item.ProductName).HasMaxLength(200).IsRequired();
            entity.Property(item => item.UnitPrice).HasPrecision(18, 2);
            entity.Property(item => item.Currency).HasMaxLength(3).IsRequired();
            entity.Property(item => item.VariantName).HasMaxLength(200);
            entity.HasIndex(item => new { item.CartId, item.ProductId, item.ProductVariantId }).IsUnique().HasFilter(null);
            entity.HasOne<ProductVariant>()
                .WithMany()
                .HasForeignKey(item => item.ProductVariantId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<WishlistItem>(entity =>
        {
            entity.ToTable("WishlistItems");
            entity.HasKey(item => item.Id);
            entity.HasIndex(item => new { item.CustomerId, item.ProductId }).IsUnique();
            entity.HasIndex(item => new { item.CustomerId, item.CreatedAtUtc });
            entity.HasOne(item => item.Customer)
                .WithMany()
                .HasForeignKey(item => item.CustomerId)
                .OnDelete(DeleteBehavior.Cascade);
            entity.HasOne(item => item.Product)
                .WithMany()
                .HasForeignKey(item => item.ProductId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<Order>(entity =>
        {
            entity.ToTable("Orders", table =>
            {
                table.HasCheckConstraint("CK_Orders_TotalAmount_NonNegative", "[TotalAmount] >= 0");
                table.HasCheckConstraint("CK_Orders_SubtotalAmount_NonNegative", "[SubtotalAmount] >= 0");
                table.HasCheckConstraint(
                    "CK_Orders_PromotionDiscountAmount_Range",
                    "[PromotionDiscountAmount] >= 0 AND [PromotionDiscountAmount] <= [SubtotalAmount]");
                table.HasCheckConstraint("CK_Orders_ShippingAmount_NonNegative", "[ShippingAmount] >= 0");
                table.HasCheckConstraint("CK_Orders_TaxRatePercentage_Range", "[TaxRatePercentage] >= 0 AND [TaxRatePercentage] <= 100");
                table.HasCheckConstraint("CK_Orders_TaxAmount_NonNegative", "[TaxAmount] >= 0");
                table.HasCheckConstraint(
                    "CK_Orders_AdjustmentAmount_TotalNonNegative",
                    "[TotalAmount] = [SubtotalAmount] - [PromotionDiscountAmount] + [ShippingAmount] + [TaxAmount] + [AdjustmentAmount] AND [TotalAmount] >= 0");
                table.HasCheckConstraint(
                    "CK_Orders_TotalMatchesPricingSnapshot",
                    "[TotalAmount] = [SubtotalAmount] - [PromotionDiscountAmount] + [ShippingAmount] + [TaxAmount] + [AdjustmentAmount]");
            });
            entity.HasKey(order => order.Id);
            entity.Property(order => order.OrderNumber).HasMaxLength(40).IsRequired();
            entity.Property(order => order.Email).HasMaxLength(320).IsRequired();
            entity.Property(order => order.ShippingAddress).HasMaxLength(1000).IsRequired();
            entity.Property(order => order.Status).HasMaxLength(40).IsRequired();
            entity.Property(order => order.CouponCode).HasMaxLength(40);
            entity.Property(order => order.ShippingMethod).HasMaxLength(80).IsRequired().HasDefaultValue("Standard");
            entity.Property(order => order.IdempotencyKey).HasMaxLength(100);
            entity.Property(order => order.RequestFingerprint).HasMaxLength(64);
            entity.Property(order => order.SubtotalAmount).HasPrecision(18, 2);
            entity.Property(order => order.PromotionDiscountAmount).HasPrecision(18, 2);
            entity.Property(order => order.ShippingAmount).HasPrecision(18, 2);
            entity.Property(order => order.TaxRatePercentage).HasPrecision(5, 2);
            entity.Property(order => order.TaxAmount).HasPrecision(18, 2);
            entity.Property(order => order.AdjustmentAmount).HasPrecision(18, 2);
            entity.Property(order => order.TotalAmount).HasPrecision(18, 2);
            entity.Property(order => order.Currency).HasMaxLength(3).IsRequired();
            entity.Property(order => order.PaymentMethod).HasMaxLength(40).IsRequired();
            entity.Property(order => order.PaymentProvider).HasMaxLength(80).IsRequired();
            entity.Property(order => order.ShippingRecipientName).HasMaxLength(120);
            entity.Property(order => order.ShippingPhone).HasMaxLength(40);
            entity.Property(order => order.DestinationCountryCode).HasMaxLength(2);
            entity.Property(order => order.DestinationCurrencyPreference).HasMaxLength(3).IsRequired().HasDefaultValue("USD");
            entity.Property(order => order.CarrierName).HasMaxLength(100);
            entity.Property(order => order.TrackingNumber).HasMaxLength(120);
            entity.Property(order => order.TrackingUrl).HasMaxLength(2048);
            entity.HasIndex(order => order.OrderNumber).IsUnique();
            entity.HasIndex(order => new { order.CustomerId, order.CreatedAtUtc });
            entity.HasIndex(order => new { order.CreatedAtUtc, order.Status });
            entity.HasIndex(order => order.Email);
            entity.HasIndex(order => new { order.CustomerId, order.IdempotencyKey })
                .IsUnique()
                .HasFilter("[IdempotencyKey] IS NOT NULL");
            entity.HasOne<ShippingOption>()
                .WithMany()
                .HasForeignKey(order => order.ShippingOptionId)
                .OnDelete(DeleteBehavior.Restrict);
            entity.HasMany(order => order.Items)
                .WithOne(item => item.Order)
                .HasForeignKey(item => item.OrderId)
                .OnDelete(DeleteBehavior.Cascade);
            entity.HasMany(order => order.Shipments)
                .WithOne(shipment => shipment.Order)
                .HasForeignKey(shipment => shipment.OrderId)
                .OnDelete(DeleteBehavior.Cascade);
            entity.HasMany(order => order.Adjustments)
                .WithOne(adjustment => adjustment.Order)
                .HasForeignKey(adjustment => adjustment.OrderId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<OrderItem>(entity =>
        {
            entity.ToTable("OrderItems", table =>
            {
                table.HasCheckConstraint("CK_OrderItems_Quantity_Positive", "[Quantity] > 0");
                table.HasCheckConstraint("CK_OrderItems_UnitPrice_NonNegative", "[UnitPrice] >= 0");
                table.HasCheckConstraint(
                    "CK_OrderItems_PricingSnapshots_NonNegative",
                    "[OriginalUnitPrice] >= 0 AND [ProductDiscountAmount] >= 0 AND [PromotionDiscountAmount] >= 0 AND [TaxAmount] >= 0");
            });
            entity.HasKey(item => item.Id);
            entity.Property(item => item.ProductName).HasMaxLength(200).IsRequired();
            entity.Property(item => item.VariantName).HasMaxLength(200);
            entity.Property(item => item.VariantSku).HasMaxLength(80);
            entity.Property(item => item.Sku).HasMaxLength(80).IsRequired().HasDefaultValue("");
            entity.Property(item => item.UnitPrice).HasPrecision(18, 2);
            entity.Property(item => item.OriginalUnitPrice).HasPrecision(18, 2);
            entity.Property(item => item.ProductDiscountAmount).HasPrecision(18, 2);
            entity.Property(item => item.PromotionDiscountAmount).HasPrecision(18, 2);
            entity.Property(item => item.TaxAmount).HasPrecision(18, 2);
            entity.Property(item => item.Currency).HasMaxLength(3).IsRequired();
            entity.Property(item => item.SellerName).HasMaxLength(120).IsRequired().HasDefaultValue("MarketMate");
            entity.Property(item => item.SellerContactEmail).HasMaxLength(320).IsRequired().HasDefaultValue("");
        });

        modelBuilder.Entity<OrderAdjustment>(entity =>
        {
            entity.ToTable("OrderAdjustments", table =>
            {
                table.HasCheckConstraint("CK_OrderAdjustments_Amount_Positive", "[Amount] > 0");
                table.HasCheckConstraint(
                    "CK_OrderAdjustments_Type_Valid",
                    "[Type] IN (N'Charge', N'Discount')");
            });
            entity.HasKey(adjustment => adjustment.Id);
            entity.Property(adjustment => adjustment.Type).HasMaxLength(20).IsRequired();
            entity.Property(adjustment => adjustment.Amount).HasPrecision(18, 2);
            entity.Property(adjustment => adjustment.Currency).HasMaxLength(3).IsRequired();
            entity.Property(adjustment => adjustment.Reason).HasMaxLength(500).IsRequired();
            entity.HasIndex(adjustment => new { adjustment.OrderId, adjustment.CreatedAtUtc });
        });

        modelBuilder.Entity<Payment>(entity =>
        {
            entity.ToTable("Payments", table =>
            {
                table.HasCheckConstraint("CK_Payments_Amount_Positive", "[Amount] > 0");
                table.HasCheckConstraint(
                    "CK_Payments_RefundedAmount_Range",
                    "[RefundedAmount] >= 0 AND [RefundedAmount] <= [Amount]");
            });
            entity.HasKey(payment => payment.Id);
            entity.Property(payment => payment.Provider).HasMaxLength(40).IsRequired();
            entity.Property(payment => payment.Status).HasMaxLength(40).IsRequired();
            entity.Property(payment => payment.Amount).HasPrecision(18, 2);
            entity.Property(payment => payment.RefundedAmount).HasPrecision(18, 2);
            entity.Property(payment => payment.Currency).HasMaxLength(3).IsRequired();
            entity.Property(payment => payment.ProviderReference).HasMaxLength(100).IsRequired();
            entity.Property(payment => payment.ProviderPaymentLinkId).HasMaxLength(100);
            entity.Property(payment => payment.ProviderPaymentId).HasMaxLength(100);
            entity.Property(payment => payment.CheckoutUrl).HasMaxLength(2048);
            entity.Property(payment => payment.FailureCode).HasMaxLength(100);
            entity.Property(payment => payment.FailureDescription).HasMaxLength(500);
            entity.HasIndex(payment => payment.OrderId).IsUnique();
            entity.HasIndex(payment => new { payment.Provider, payment.ProviderPaymentLinkId }).IsUnique()
                .HasFilter("[ProviderPaymentLinkId] IS NOT NULL");
            entity.HasIndex(payment => new { payment.Provider, payment.ProviderPaymentId }).IsUnique()
                .HasFilter("[ProviderPaymentId] IS NOT NULL");
            entity.HasIndex(payment => new { payment.Status, payment.CreatedAtUtc });
            entity.HasOne(payment => payment.Order)
                .WithMany(order => order.Payments)
                .HasForeignKey(payment => payment.OrderId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<PaymentTransaction>(entity =>
        {
            entity.ToTable("PaymentTransactions", table =>
            {
                table.HasCheckConstraint("CK_PaymentTransactions_Amount_NonNegative", "[Amount] >= 0");
            });
            entity.HasKey(transaction => transaction.Id);
            entity.Property(transaction => transaction.Type).HasMaxLength(40).IsRequired();
            entity.Property(transaction => transaction.Status).HasMaxLength(40).IsRequired();
            entity.Property(transaction => transaction.ProviderReference).HasMaxLength(100);
            entity.Property(transaction => transaction.Amount).HasPrecision(18, 2);
            entity.Property(transaction => transaction.Currency).HasMaxLength(3).IsRequired();
            entity.Property(transaction => transaction.FailureCode).HasMaxLength(100);
            entity.Property(transaction => transaction.Description).HasMaxLength(500);
            entity.HasIndex(transaction => new { transaction.PaymentId, transaction.OccurredAtUtc });
            entity.HasOne(transaction => transaction.Payment)
                .WithMany(payment => payment.Transactions)
                .HasForeignKey(transaction => transaction.PaymentId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<PaymentWebhookEvent>(entity =>
        {
            entity.ToTable("PaymentWebhookEvents");
            entity.HasKey(webhookEvent => webhookEvent.Id);
            entity.Property(webhookEvent => webhookEvent.Provider).HasMaxLength(40).IsRequired();
            entity.Property(webhookEvent => webhookEvent.ProviderEventId).HasMaxLength(120).IsRequired();
            entity.Property(webhookEvent => webhookEvent.EventType).HasMaxLength(120).IsRequired();
            entity.Property(webhookEvent => webhookEvent.ProviderPaymentId).HasMaxLength(100);
            entity.Property(webhookEvent => webhookEvent.ProcessingError).HasMaxLength(500);
            entity.HasIndex(webhookEvent => new { webhookEvent.Provider, webhookEvent.ProviderEventId }).IsUnique();
            entity.HasIndex(webhookEvent => new { webhookEvent.ProcessedAtUtc, webhookEvent.ReceivedAtUtc });
        });

        modelBuilder.Entity<PaymentRefund>(entity =>
        {
            entity.ToTable("PaymentRefunds", table =>
            {
                table.HasCheckConstraint("CK_PaymentRefunds_Amount_Positive", "[Amount] > 0");
            });
            entity.HasKey(refund => refund.Id);
            entity.Property(refund => refund.ProviderRefundId).HasMaxLength(100);
            entity.Property(refund => refund.Amount).HasPrecision(18, 2);
            entity.Property(refund => refund.Currency).HasMaxLength(3).IsRequired();
            entity.Property(refund => refund.Status).HasMaxLength(40).IsRequired();
            entity.Property(refund => refund.Reason).HasMaxLength(500).IsRequired();
            entity.HasIndex(refund => refund.ReturnRequestId).IsUnique()
                .HasFilter("[ReturnRequestId] IS NOT NULL");
            entity.HasIndex(refund => new { refund.PaymentId, refund.CreatedAtUtc });
            entity.HasIndex(refund => new { refund.Status, refund.CreatedAtUtc });
            entity.HasIndex(refund => refund.ProviderRefundId).IsUnique()
                .HasFilter("[ProviderRefundId] IS NOT NULL");
            entity.HasOne(refund => refund.Payment)
                .WithMany(payment => payment.Refunds)
                .HasForeignKey(refund => refund.PaymentId)
                .OnDelete(DeleteBehavior.Restrict);
            entity.HasOne(refund => refund.ReturnRequest)
                .WithMany()
                .HasForeignKey(refund => refund.ReturnRequestId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<PaymentReconciliationRun>(entity =>
        {
            entity.ToTable("PaymentReconciliationRuns");
            entity.HasKey(run => run.Id);
            entity.Property(run => run.Provider).HasMaxLength(40).IsRequired();
            entity.Property(run => run.Status).HasMaxLength(40).IsRequired();
            entity.Property(run => run.Summary).HasMaxLength(2000);
            entity.HasIndex(run => run.StartedAtUtc);
        });

        modelBuilder.Entity<OrderShipment>(entity =>
        {
            entity.ToTable("OrderShipments");
            entity.HasKey(shipment => shipment.Id);
            entity.Property(shipment => shipment.SellerName).HasMaxLength(120).IsRequired();
            entity.Property(shipment => shipment.SellerContactEmail).HasMaxLength(320).IsRequired();
            entity.Property(shipment => shipment.Status).HasMaxLength(40).IsRequired();
            entity.Property(shipment => shipment.CarrierName).HasMaxLength(100);
            entity.Property(shipment => shipment.TrackingNumber).HasMaxLength(120);
            entity.Property(shipment => shipment.TrackingUrl).HasMaxLength(2048);
            entity.Property(shipment => shipment.LabelUrl).HasMaxLength(2048);
            entity.HasIndex(shipment => new { shipment.OrderId, shipment.SellerName, shipment.SellerContactEmail });
            entity.HasMany(shipment => shipment.Items)
                .WithOne(item => item.Shipment)
                .HasForeignKey(item => item.ShipmentId)
                .OnDelete(DeleteBehavior.Cascade);
            entity.HasMany(shipment => shipment.StatusHistory)
                .WithOne(history => history.Shipment)
                .HasForeignKey(history => history.ShipmentId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<OrderShipmentItem>(entity =>
        {
            entity.ToTable("OrderShipmentItems", table =>
                table.HasCheckConstraint("CK_OrderShipmentItems_Quantity_Positive", "[Quantity] > 0"));
            entity.HasKey(item => new { item.ShipmentId, item.OrderItemId });
            entity.Property(item => item.Quantity).HasDefaultValue(1);
            entity.HasIndex(item => item.OrderItemId);
            entity.HasOne(item => item.OrderItem)
                .WithMany()
                .HasForeignKey(item => item.OrderItemId)
                .OnDelete(DeleteBehavior.NoAction);
        });

        modelBuilder.Entity<StockMovement>(entity =>
        {
            entity.ToTable("StockMovements", table =>
                table.HasCheckConstraint("CK_StockMovements_QuantityDelta_NonZero", "[QuantityDelta] <> 0"));
            entity.HasKey(movement => movement.Id);
            entity.Property(movement => movement.Type).HasMaxLength(40).IsRequired();
            entity.Property(movement => movement.Reason).HasMaxLength(500).IsRequired();
            entity.HasIndex(movement => new { movement.ProductId, movement.ProductVariantId, movement.CreatedAtUtc });
            entity.HasIndex(movement => movement.ReferenceId);
        });

        modelBuilder.Entity<StockReservation>(entity =>
        {
            entity.ToTable("StockReservations", table =>
            {
                table.HasCheckConstraint("CK_StockReservations_Quantity_Positive", "[Quantity] > 0");
                table.HasCheckConstraint(
                    "CK_StockReservations_Status_Valid",
                    "[Status] IN (N'Reserved', N'Committed', N'Released', N'Expired')");
            });
            entity.HasKey(reservation => reservation.Id);
            entity.Property(reservation => reservation.Status).HasMaxLength(20).IsRequired();
            entity.HasIndex(reservation => reservation.OrderItemId).IsUnique();
            entity.HasIndex(reservation => new { reservation.Status, reservation.ExpiresAtUtc });
            entity.HasIndex(reservation => reservation.OrderId);
        });

        modelBuilder.Entity<ShipmentWebhookEvent>(entity =>
        {
            entity.ToTable("ShipmentWebhookEvents");
            entity.HasKey(webhook => webhook.Id);
            entity.Property(webhook => webhook.Provider).HasMaxLength(80).IsRequired();
            entity.Property(webhook => webhook.ProviderEventId).HasMaxLength(160).IsRequired();
            entity.Property(webhook => webhook.TrackingNumber).HasMaxLength(120).IsRequired();
            entity.Property(webhook => webhook.EventType).HasMaxLength(40).IsRequired();
            entity.Property(webhook => webhook.ProcessingError).HasMaxLength(500);
            entity.HasIndex(webhook => new { webhook.Provider, webhook.ProviderEventId }).IsUnique();
            entity.HasIndex(webhook => new { webhook.ProcessedAtUtc, webhook.ReceivedAtUtc });
        });

        modelBuilder.Entity<OrderShipmentStatusHistory>(entity =>
        {
            entity.ToTable("OrderShipmentStatusHistory");
            entity.HasKey(history => history.Id);
            entity.Property(history => history.Status).HasMaxLength(40).IsRequired();
            entity.Property(history => history.Description).HasMaxLength(500).IsRequired();
            entity.Property(history => history.Location).HasMaxLength(200);
            entity.HasIndex(history => new { history.ShipmentId, history.OccurredAtUtc });
        });

        modelBuilder.Entity<Promotion>(entity =>
        {
            entity.ToTable("Promotions", table =>
            {
                table.HasCheckConstraint(
                    "CK_Promotions_DiscountValue_Valid",
                    "[DiscountValue] > 0 AND (([DiscountType] = N'Percentage' AND [DiscountValue] <= 100) OR [DiscountType] = N'FixedAmount')");
                table.HasCheckConstraint("CK_Promotions_MinimumSubtotal_NonNegative", "[MinimumSubtotal] >= 0");
                table.HasCheckConstraint(
                    "CK_Promotions_RedemptionLimits_Positive",
                    "([MaximumRedemptions] IS NULL OR [MaximumRedemptions] > 0) AND [MaximumRedemptionsPerCustomer] > 0");
                table.HasCheckConstraint("CK_Promotions_RedemptionCount_NonNegative", "[RedemptionCount] >= 0");
            });
            entity.HasKey(promotion => promotion.Id);
            entity.Property(promotion => promotion.Code).HasMaxLength(40).IsRequired();
            entity.Property(promotion => promotion.NormalizedCode).HasMaxLength(40).IsRequired();
            entity.Property(promotion => promotion.DiscountType).HasMaxLength(20).IsRequired();
            entity.Property(promotion => promotion.DiscountValue).HasPrecision(18, 2);
            entity.Property(promotion => promotion.MinimumSubtotal).HasPrecision(18, 2);
            entity.Property(promotion => promotion.Currency).HasMaxLength(3).IsRequired();
            entity.HasIndex(promotion => promotion.NormalizedCode).IsUnique();
            entity.HasIndex(promotion => new { promotion.IsActive, promotion.StartsAtUtc, promotion.EndsAtUtc });
        });

        modelBuilder.Entity<CouponRedemption>(entity =>
        {
            entity.ToTable("CouponRedemptions", table =>
            {
                table.HasCheckConstraint("CK_CouponRedemptions_DiscountAmount_NonNegative", "[DiscountAmount] >= 0");
            });
            entity.HasKey(redemption => redemption.Id);
            entity.Property(redemption => redemption.DiscountAmount).HasPrecision(18, 2);
            entity.HasIndex(redemption => new { redemption.PromotionId, redemption.OrderId }).IsUnique();
            entity.HasIndex(redemption => new { redemption.PromotionId, redemption.CustomerId });
            entity.HasOne(redemption => redemption.Promotion)
                .WithMany()
                .HasForeignKey(redemption => redemption.PromotionId)
                .OnDelete(DeleteBehavior.Restrict);
            entity.HasOne(redemption => redemption.Order)
                .WithMany()
                .HasForeignKey(redemption => redemption.OrderId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<TaxRule>(entity =>
        {
            entity.ToTable("TaxRules", table =>
            {
                table.HasCheckConstraint(
                    "CK_TaxRules_TaxRatePercentage_Range",
                    "[TaxRatePercentage] >= 0 AND [TaxRatePercentage] <= 100");
                table.HasCheckConstraint("CK_TaxRules_ShippingFee_NonNegative", "[ShippingFee] >= 0");
            });
            entity.HasKey(rule => rule.Id);
            entity.Property(rule => rule.CountryCode).HasMaxLength(2).IsRequired();
            entity.Property(rule => rule.Currency).HasMaxLength(3).IsRequired();
            entity.Property(rule => rule.TaxRatePercentage).HasPrecision(5, 2);
            entity.Property(rule => rule.ShippingFee).HasPrecision(18, 2);
            entity.HasIndex(rule => new { rule.CountryCode, rule.Currency }).IsUnique();
            entity.HasIndex(rule => rule.IsActive);
        });

        modelBuilder.Entity<ShippingOption>(entity =>
        {
            entity.ToTable("ShippingOptions", table =>
            {
                table.HasCheckConstraint("CK_ShippingOptions_Fee_NonNegative", "[Fee] >= 0");
                table.HasCheckConstraint(
                    "CK_ShippingOptions_EstimatedDeliveryDays_Range",
                    "[EstimatedDeliveryDays] >= 1 AND [EstimatedDeliveryDays] <= 365");
            });
            entity.HasKey(option => option.Id);
            entity.Property(option => option.CountryCode).HasMaxLength(2).IsRequired();
            entity.Property(option => option.Currency).HasMaxLength(3).IsRequired();
            entity.Property(option => option.Name).HasMaxLength(80).IsRequired();
            entity.Property(option => option.Fee).HasPrecision(18, 2);
            entity.HasIndex(option => new { option.CountryCode, option.Currency, option.Name }).IsUnique();
            entity.HasIndex(option => new { option.CountryCode, option.Currency, option.IsActive });
        });

        modelBuilder.Entity<AuditLog>(entity =>
        {
            entity.ToTable("AuditLogs");
            entity.HasKey(log => log.Id);
            entity.Property(log => log.ActorEmail).HasMaxLength(320).IsRequired();
            entity.Property(log => log.ActorRole).HasMaxLength(30).IsRequired();
            entity.Property(log => log.Action).HasMaxLength(100).IsRequired();
            entity.Property(log => log.EntityType).HasMaxLength(100).IsRequired();
            entity.Property(log => log.EntityId).HasMaxLength(100).IsRequired();
            entity.Property(log => log.Details).HasMaxLength(2000).IsRequired();
            entity.Property(log => log.IpAddress).HasMaxLength(64);
            entity.Property(log => log.CorrelationId).HasMaxLength(64).IsRequired().HasDefaultValue("");
            entity.HasIndex(log => log.OccurredAtUtc);
            entity.HasIndex(log => new { log.EntityType, log.EntityId, log.OccurredAtUtc });
            entity.HasIndex(log => new { log.ActorEmail, log.OccurredAtUtc });
            entity.HasIndex(log => log.CorrelationId);
        });

        modelBuilder.Entity<SecurityEvent>(entity =>
        {
            entity.ToTable("SecurityEvents");
            entity.HasKey(item => item.Id);
            entity.Property(item => item.EventType).HasMaxLength(80).IsRequired();
            entity.Property(item => item.Outcome).HasMaxLength(40).IsRequired();
            entity.Property(item => item.Details).HasMaxLength(500).IsRequired();
            entity.Property(item => item.IpAddress).HasMaxLength(64);
            entity.Property(item => item.CorrelationId).HasMaxLength(64).IsRequired();
            entity.HasIndex(item => new { item.EventType, item.OccurredAtUtc });
            entity.HasIndex(item => new { item.IpAddress, item.OccurredAtUtc });
            entity.HasIndex(item => item.CorrelationId);
        });

        modelBuilder.Entity<BackgroundJobLease>(entity =>
        {
            entity.ToTable("BackgroundJobLeases");
            entity.HasKey(lease => lease.JobName);
            entity.Property(lease => lease.JobName).HasMaxLength(100);
            entity.Property(lease => lease.OwnerId).HasMaxLength(64).IsRequired();
            entity.HasData(new BackgroundJobLease
            {
                JobName = "PaymentReconciliation",
                OwnerId = "",
                LockedUntilUtc = DateTimeOffset.MinValue
            });
        });

        modelBuilder.Entity<ProductReview>(entity =>
        {
            entity.ToTable("ProductReviews", table =>
            {
                table.HasCheckConstraint("CK_ProductReviews_Rating_Range", "[Rating] >= 1 AND [Rating] <= 5");
            });

            modelBuilder.Entity<CustomerAddress>(entity =>
            {
                entity.ToTable("CustomerAddresses");
                entity.HasKey(address => address.Id);
                entity.Property(address => address.Label).HasMaxLength(40).IsRequired();
                entity.Property(address => address.RecipientName).HasMaxLength(120).IsRequired();
                entity.Property(address => address.Phone).HasMaxLength(40).IsRequired();
                entity.Property(address => address.Line1).HasMaxLength(200).IsRequired();
                entity.Property(address => address.Line2).HasMaxLength(200).IsRequired();
                entity.Property(address => address.City).HasMaxLength(100).IsRequired();
                entity.Property(address => address.StateOrRegion).HasMaxLength(100).IsRequired();
                entity.Property(address => address.PostalCode).HasMaxLength(20).IsRequired();
                entity.Property(address => address.CountryCode).HasMaxLength(2).IsRequired();
                entity.Property(address => address.CurrencyPreference).HasMaxLength(3).IsRequired();
                entity.HasIndex(address => new { address.CustomerId, address.IsDefault });
                entity.HasIndex(address => address.CustomerId)
                    .IsUnique()
                    .HasFilter("[IsDefault] = 1");
                entity.HasOne(address => address.Customer)
                    .WithMany()
                    .HasForeignKey(address => address.CustomerId)
                    .OnDelete(DeleteBehavior.Cascade);
            });

            modelBuilder.Entity<OrderStatusHistory>(entity =>
            {
                entity.ToTable("OrderStatusHistory");
                entity.HasKey(history => history.Id);
                entity.Property(history => history.Status).HasMaxLength(40).IsRequired();
                entity.Property(history => history.Description).HasMaxLength(500).IsRequired();
                entity.Property(history => history.Location).HasMaxLength(200);
                entity.HasIndex(history => new { history.OrderId, history.OccurredAtUtc });
                entity.HasOne(history => history.Order)
                    .WithMany(order => order.StatusHistory)
                    .HasForeignKey(history => history.OrderId)
                    .OnDelete(DeleteBehavior.Cascade);
            });
            entity.HasKey(review => review.Id);
            entity.Property(review => review.CustomerName).HasMaxLength(201).IsRequired();
            entity.Property(review => review.Title).HasMaxLength(120).IsRequired();
            entity.Property(review => review.Comment).HasMaxLength(2000).IsRequired();
            entity.Property(review => review.IsVerifiedPurchase).HasDefaultValue(false);
            entity.HasIndex(review => new { review.ProductId, review.CustomerId }).IsUnique();
            entity.HasIndex(review => new { review.ProductId, review.IsVisible, review.CreatedAtUtc });
            entity.HasOne(review => review.Product)
                .WithMany()
                .HasForeignKey(review => review.ProductId)
                .OnDelete(DeleteBehavior.Restrict);
            entity.HasOne(review => review.Customer)
                .WithMany()
                .HasForeignKey(review => review.CustomerId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<ReturnRequest>(entity =>
        {
            entity.ToTable("ReturnRequests");
            entity.HasKey(request => request.Id);
            entity.Property(request => request.Reason).HasMaxLength(500).IsRequired();
            entity.Property(request => request.EvidenceUrl).HasMaxLength(2048);
            entity.Property(request => request.Status).HasMaxLength(30).IsRequired();
            entity.Property(request => request.DecisionNote).HasMaxLength(500);
            entity.Property(request => request.InspectionNote).HasMaxLength(500);
            entity.HasIndex(request => new { request.CustomerId, request.CreatedAtUtc });
            entity.HasIndex(request => new { request.OrderId, request.Status });
            entity.HasOne(request => request.Order)
                .WithMany()
                .HasForeignKey(request => request.OrderId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<ReturnItem>(entity =>
        {
            entity.ToTable("ReturnItems", table =>
                table.HasCheckConstraint("CK_ReturnItems_Quantity_Positive", "[Quantity] > 0"));
            entity.HasKey(item => item.Id);
            entity.Property(item => item.InspectionCondition).HasMaxLength(100);
            entity.HasIndex(item => new { item.ReturnRequestId, item.OrderItemId }).IsUnique();
            entity.HasOne(item => item.ReturnRequest)
                .WithMany(request => request.Items)
                .HasForeignKey(item => item.ReturnRequestId)
                .OnDelete(DeleteBehavior.Cascade);
            entity.HasOne(item => item.OrderItem)
                .WithMany()
                .HasForeignKey(item => item.OrderItemId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<ReturnStatusHistory>(entity =>
        {
            entity.ToTable("ReturnStatusHistory");
            entity.HasKey(history => history.Id);
            entity.Property(history => history.Status).HasMaxLength(30).IsRequired();
            entity.Property(history => history.Description).HasMaxLength(500).IsRequired();
            entity.HasIndex(history => new { history.ReturnRequestId, history.OccurredAtUtc });
            entity.HasOne(history => history.ReturnRequest)
                .WithMany(request => request.StatusHistory)
                .HasForeignKey(history => history.ReturnRequestId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<ReviewModerationHistory>(entity =>
        {
            entity.ToTable("ReviewModerationHistory");
            entity.HasKey(history => history.Id);
            entity.Property(history => history.Reason).HasMaxLength(500).IsRequired();
            entity.HasIndex(history => new { history.ReviewId, history.OccurredAtUtc });
            entity.HasOne(history => history.Review)
                .WithMany()
                .HasForeignKey(history => history.ReviewId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<ContentPage>(entity =>
        {
            entity.ToTable("ContentPages");
            entity.HasKey(page => page.Id);
            entity.Property(page => page.Slug).HasMaxLength(160).IsRequired();
            entity.Property(page => page.Title).HasMaxLength(180).IsRequired();
            entity.Property(page => page.Summary).HasMaxLength(500).IsRequired();
            entity.Property(page => page.BlocksJson).HasMaxLength(40000).IsRequired();
            entity.Property(page => page.Status).HasMaxLength(20).IsRequired();
            entity.Property(page => page.CurrentVersion).IsRequired();
            entity.HasIndex(page => page.Slug).IsUnique();
            entity.HasIndex(page => new { page.Status, page.ScheduledAtUtc });
            entity.HasMany(page => page.History)
                .WithOne(history => history.ContentPage)
                .HasForeignKey(history => history.ContentPageId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<ContentPublicationHistory>(entity =>
        {
            entity.ToTable("ContentPublicationHistory");
            entity.HasKey(history => history.Id);
            entity.Property(history => history.SnapshotJson).HasMaxLength(45000).IsRequired();
            entity.Property(history => history.ChangeReason).HasMaxLength(500).IsRequired();
            entity.HasIndex(history => new { history.ContentPageId, history.Version }).IsUnique();
        });

        modelBuilder.Entity<SupportTicket>(entity =>
        {
            entity.ToTable("SupportTickets");
            entity.HasKey(ticket => ticket.Id);
            entity.Property(ticket => ticket.TicketNumber).HasMaxLength(30).IsRequired();
            entity.Property(ticket => ticket.Subject).HasMaxLength(180).IsRequired();
            entity.Property(ticket => ticket.Status).HasMaxLength(20).IsRequired();
            entity.Property(ticket => ticket.Priority).HasMaxLength(20).IsRequired();
            entity.HasIndex(ticket => ticket.TicketNumber).IsUnique();
            entity.HasIndex(ticket => new { ticket.Status, ticket.Priority, ticket.UpdatedAtUtc });
            entity.HasIndex(ticket => new { ticket.CustomerId, ticket.CreatedAtUtc });
            entity.HasOne(ticket => ticket.Customer)
                .WithMany()
                .HasForeignKey(ticket => ticket.CustomerId)
                .OnDelete(DeleteBehavior.Restrict);
            entity.HasOne(ticket => ticket.Order)
                .WithMany()
                .HasForeignKey(ticket => ticket.OrderId)
                .OnDelete(DeleteBehavior.Restrict);
            entity.HasMany(ticket => ticket.Messages)
                .WithOne(message => message.SupportTicket)
                .HasForeignKey(message => message.SupportTicketId)
                .OnDelete(DeleteBehavior.Cascade);
            entity.HasMany(ticket => ticket.StatusHistory)
                .WithOne(history => history.SupportTicket)
                .HasForeignKey(history => history.SupportTicketId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<SupportMessage>(entity =>
        {
            entity.ToTable("SupportMessages");
            entity.HasKey(message => message.Id);
            entity.Property(message => message.AuthorRole).HasMaxLength(30).IsRequired();
            entity.Property(message => message.Body).HasMaxLength(5000).IsRequired();
            entity.HasIndex(message => new { message.SupportTicketId, message.CreatedAtUtc });
        });

        modelBuilder.Entity<SupportStatusHistory>(entity =>
        {
            entity.ToTable("SupportStatusHistory");
            entity.HasKey(history => history.Id);
            entity.Property(history => history.Status).HasMaxLength(20).IsRequired();
            entity.Property(history => history.Description).HasMaxLength(500).IsRequired();
            entity.Property(history => history.IsInternal).IsRequired();
            entity.HasIndex(history => new { history.SupportTicketId, history.OccurredAtUtc });
        });

        modelBuilder.Entity<NotificationTemplate>(entity =>
        {
            entity.ToTable("NotificationTemplates");
            entity.HasKey(template => template.Id);
            entity.Property(template => template.Key).HasMaxLength(100).IsRequired();
            entity.Property(template => template.SubjectTemplate).HasMaxLength(300).IsRequired();
            entity.Property(template => template.BodyTemplate).HasMaxLength(12000).IsRequired();
            entity.HasIndex(template => template.Key).IsUnique();
            entity.HasData(
                Template("10000000-0000-0000-0000-000000000001", "EmailVerification", "Verify your MarketMate email", "<p>Hello {{firstName}},</p><p><a href=\"{{actionUrl}}\">Verify your email address</a></p><p>{{expiryNote}}</p>"),
                Template("10000000-0000-0000-0000-000000000002", "PasswordReset", "Reset your MarketMate password", "<p>Hello {{firstName}},</p><p><a href=\"{{actionUrl}}\">Reset your password</a></p><p>{{expiryNote}}</p>"),
                Template("10000000-0000-0000-0000-000000000003", "EmailChange", "Verify your new MarketMate email", "<p>Hello {{firstName}},</p><p><a href=\"{{actionUrl}}\">Verify your new email address</a></p><p>{{expiryNote}}</p>"),
                Template("10000000-0000-0000-0000-000000000004", "OrderConfirmation", "Order {{orderNumber}} confirmed", "<p>Your order {{orderNumber}} is confirmed.</p><p>Total: {{currency}} {{totalAmount}}</p><p>Estimated delivery: {{estimatedDelivery}}</p>"),
                Template("10000000-0000-0000-0000-000000000005", "PaymentStatus", "Payment update for {{orderNumber}}", "<p>Payment for order {{orderNumber}} is {{paymentStatus}}.</p>"),
                Template("10000000-0000-0000-0000-000000000006", "ShipmentUpdate", "Shipment update for {{orderNumber}}", "<p>Your {{sellerName}} shipment for order {{orderNumber}} is {{shipmentStatus}}.</p><p>Tracking: {{trackingNumber}}</p><p>{{trackingUrl}}</p>"),
                Template("10000000-0000-0000-0000-000000000007", "OrderCancellation", "Order {{orderNumber}} cancelled", "<p>Order {{orderNumber}} has been cancelled.</p>"),
                Template("10000000-0000-0000-0000-000000000008", "RefundStatus", "Refund update for {{orderNumber}}", "<p>Your refund for order {{orderNumber}} is {{refundStatus}}.</p>"),
                Template("10000000-0000-0000-0000-000000000009", "ReturnStatus", "Return request update", "<p>Your return request for order {{orderNumber}} is {{returnStatus}}.</p>"));
        });

        modelBuilder.Entity<OutboxMessage>(entity =>
        {
            entity.ToTable("OutboxMessages");
            entity.HasKey(message => message.Id);
            entity.Property(message => message.Type).HasMaxLength(100).IsRequired();
            entity.Property(message => message.Payload).HasMaxLength(16000).IsRequired();
            entity.HasIndex(message => new { message.ProcessedAtUtc, message.CreatedAtUtc });
        });

        modelBuilder.Entity<NotificationJob>(entity =>
        {
            entity.ToTable("NotificationJobs", table =>
                table.HasCheckConstraint("CK_NotificationJobs_AttemptCount_NonNegative", "[AttemptCount] >= 0"));
            entity.HasKey(job => job.Id);
            entity.Property(job => job.TemplateKey).HasMaxLength(100).IsRequired();
            entity.Property(job => job.Recipient).HasMaxLength(320).IsRequired();
            entity.Property(job => job.DataJson).HasMaxLength(16000).IsRequired();
            entity.Property(job => job.Status).HasMaxLength(20).IsRequired();
            entity.Property(job => job.LastError).HasMaxLength(1000);
            entity.HasIndex(job => new { job.Status, job.NextAttemptAtUtc });
            entity.HasIndex(job => job.OutboxMessageId).IsUnique();
            entity.HasOne(job => job.OutboxMessage)
                .WithMany()
                .HasForeignKey(job => job.OutboxMessageId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<NotificationDeliveryLog>(entity =>
        {
            entity.ToTable("NotificationDeliveryLogs");
            entity.HasKey(log => log.Id);
            entity.Property(log => log.Status).HasMaxLength(20).IsRequired();
            entity.Property(log => log.Error).HasMaxLength(1000);
            entity.HasIndex(log => new { log.NotificationJobId, log.AttemptNumber }).IsUnique();
            entity.HasOne(log => log.NotificationJob)
                .WithMany()
                .HasForeignKey(log => log.NotificationJobId)
                .OnDelete(DeleteBehavior.Cascade);
        });
    }

    private static NotificationTemplate Template(
        string id,
        string key,
        string subject,
        string body) =>
        new()
        {
            Id = Guid.Parse(id),
            Key = key,
            SubjectTemplate = subject,
            BodyTemplate = body,
            IsEnabled = true,
            UpdatedAtUtc = new DateTimeOffset(2026, 10, 20, 0, 0, 0, TimeSpan.Zero)
        };
}
