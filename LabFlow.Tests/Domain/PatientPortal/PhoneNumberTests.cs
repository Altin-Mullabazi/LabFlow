using LabFlow.Domain.PatientPortal.ValueObjects;
using LabFlow.Domain.Shared;
using Xunit;

namespace LabFlow.Tests.Domain.PatientPortal;

public class PhoneNumberTests
{
    private const string Kosovo = "+383";

    [Theory]
    [InlineData("+38344123456")]
    [InlineData("+383 44 123 456")]
    [InlineData("+383-44-123-456")]
    [InlineData("+383 (44) 123-456")]
    [InlineData("0038344123456")]
    [InlineData("00 383 44 123 456")]
    [InlineData("044 123 456")]
    [InlineData("(044) 123-456")]
    public void Parse_normalizes_to_E164(string raw)
    {
        Assert.Equal("+38344123456", PhoneNumber.Parse(raw, Kosovo).Value);
    }

    [Fact]
    public void A_number_already_in_E164_does_not_use_the_country_code()
    {
        Assert.Equal("+4915112345678", PhoneNumber.Parse("+49 151 12345678", Kosovo).Value);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData(null)]
    [InlineData("44123456")]
    [InlineData("+0123456789")]
    [InlineData("+38344")]
    [InlineData("+3834412345678901")]
    [InlineData("+38344abc456")]
    [InlineData("044 123 456 ext")]
    public void Parse_rejects_an_invalid_number(string? raw)
    {
        Assert.Throws<DomainException>(() => PhoneNumber.Parse(raw!, Kosovo));
    }

    [Fact]
    public void Numbers_written_differently_are_equal_by_value()
    {
        var a = PhoneNumber.Parse("044 123 456", Kosovo);
        var b = PhoneNumber.Parse("+383 44 123-456", Kosovo);

        Assert.Equal(a, b);
        Assert.True(a == b);
        Assert.False(a != b);
        Assert.Equal(a.GetHashCode(), b.GetHashCode());
    }

    [Fact]
    public void Different_numbers_are_not_equal()
    {
        var a = PhoneNumber.Parse("044 123 456", Kosovo);
        var b = PhoneNumber.Parse("044 123 457", Kosovo);

        Assert.NotEqual(a, b);
        Assert.True(a != b);
        Assert.False(a.Equals(null));
    }
}
