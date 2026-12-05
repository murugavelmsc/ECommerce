using Microsoft.EntityFrameworkCore;
using Shop.Domain.Entities;
using Shop.Infrastructure.Identity;

namespace Shop.Infrastructure.Persistence;

public static class CommerceDatabaseInitializer
{
    public static async Task MigrateAndSeedAsync(CommerceDbContext dbContext, CancellationToken cancellationToken = default)
    {
        await dbContext.Database.MigrateAsync(cancellationToken);

        var adminExists = await dbContext.Customers.AnyAsync(
            customer => customer.NormalizedEmail == "ADMIN@SHOP.LOCAL",
            cancellationToken);
        if (adminExists)
        {
            return;
        }

        dbContext.Customers.Add(new Customer
        {
            Id = Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa"),
            Email = "admin@shop.local",
            NormalizedEmail = "ADMIN@SHOP.LOCAL",
            FirstName = "Admin",
            LastName = "User",
            Password = PasswordHashing.Hash("Password123!"),
            Role = "Admin",
            EmailVerified = true,
            CreatedAtUtc = DateTimeOffset.UtcNow
        });
        await dbContext.SaveChangesAsync(cancellationToken);
    }
}
