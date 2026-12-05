using Shop.Domain.Entities;
using Xunit;

namespace Shop.Domain.Tests;

public class ProductTests
{
    [Fact]
    public void EffectivePrice_AppliesDiscountAndRoundsToTwoDecimalPlaces()
    {
        var product = new Product
        {
            Price = 19.99m,
            DiscountPercentage = 12.5m,
        };

        Assert.Equal(17.49m, product.EffectivePrice);
    }

    [Fact]
    public void StockStatus_UsesActiveVariantStockWhenVariantsExist()
    {
        var product = new Product
        {
            StockQuantity = 10,
            Variants =
            [
                new ProductVariant { IsActive = true, StockQuantity = 0 },
                new ProductVariant { IsActive = false, StockQuantity = 5 },
            ],
        };

        Assert.Equal("out-of-stock", product.StockStatus);
    }

    [Fact]
    public void CartTotalAmount_SumsUnitPriceTimesQuantity()
    {
        var cart = new Cart
        {
            Items =
            [
                new CartItem { UnitPrice = 12.50m, Quantity = 2 },
                new CartItem { UnitPrice = 3.25m, Quantity = 3 },
            ],
        };

        Assert.Equal(34.75m, cart.TotalAmount);
    }
}
