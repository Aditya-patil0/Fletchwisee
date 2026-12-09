using JobAlert.Workers.Send;

namespace JobAlert.Workers.Tests;

public class MessageIdFactoryTests
{
    private static readonly Guid User = Guid.Parse("11111111-2222-3333-4444-555555555555");
    private static readonly DateOnly Date = new(2026, 12, 9);

    [Fact]
    public void Same_delivery_gives_the_same_id_every_time()
    {
        var a = MessageIdFactory.Create(7, User, "morning", Date, "example.com");
        var b = MessageIdFactory.Create(7, User, "morning", Date, "example.com");
        Assert.Equal(a, b);
    }

    [Fact]
    public void Different_deliveries_give_different_ids()
    {
        var a = MessageIdFactory.Create(7, User, "morning", Date, "example.com");
        Assert.NotEqual(a, MessageIdFactory.Create(8, User, "morning", Date, "example.com"));
        Assert.NotEqual(a, MessageIdFactory.Create(7, User, "evening", Date, "example.com"));
        Assert.NotEqual(a, MessageIdFactory.Create(7, User, "morning", Date.AddDays(1), "example.com"));
    }

    [Fact]
    public void Has_the_shape_hash_at_domain_without_brackets()
    {
        var id = MessageIdFactory.Create(7, User, "morning", Date, "example.com");
        Assert.Matches("^[0-9a-f]{64}@example\\.com$", id);
    }
}
