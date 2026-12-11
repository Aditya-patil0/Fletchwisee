using JobAlert.Api.Profile;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace JobAlert.Api.Tests;

public class PhoneProtectorTests
{
    private const string Phone = "+919000000000";
    private static readonly Guid User = Guid.NewGuid();

    private static PhoneProtector New(byte key = 1) => new(
        Options.Create(new EncryptionOptions { Key = Convert.ToBase64String(Enumerable.Repeat(key, 32).ToArray()) }),
        NullLogger<PhoneProtector>.Instance);

    [Fact]
    public void Reads_back_what_it_protected()
    {
        var stored = New().Protect(Phone, User);

        Assert.Equal(Phone, New().Read(stored, User));
        Assert.NotEqual(stored, New().Protect(Phone, User)); // the same number never looks the same
    }

    [Fact]
    public void Returns_nothing_for_another_user_another_key_or_a_damaged_value()
    {
        var stored = New().Protect(Phone, User);

        Assert.Null(New().Read(stored, Guid.NewGuid()));
        Assert.Null(New(key: 2).Read(stored, User));
        Assert.Null(New().Read("v1:AAAA", User));
        Assert.Null(New().Read("x", User));
        Assert.Null(New().Read(null, User));
    }

    [Theory]
    [InlineData("", false)]
    [InlineData("<set via Encryption__Key>", false)]
    [InlineData("c2hvcnQ=", false)]
    [InlineData("bG9jYWwtZGV2LW9ubHktMzItYnl0ZS1waG9uZS1rZXk=", true)]
    public void Accepts_only_a_key_of_32_bytes(string key, bool expected) =>
        Assert.Equal(expected, new EncryptionOptions { Key = key }.HasUsableKey);
}
