namespace Shop.Domain.ValueObjects;

public record Money(decimal Amount, string Currency)
{
    public static Money Zero(string currency = "USD") => new(0m, currency);

    public override string ToString() => $"{Amount:0.00} {Currency}";
}
