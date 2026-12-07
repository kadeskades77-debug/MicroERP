using MicroERP.Application.Common.Utils;
using Xunit;

namespace MicroERP.SelfServiceTests;

public sealed class SensitiveValueMaskerTests
{
    [Fact]
    public void Mask_LongValue_KeepsOnlyLastFourCharacters()
    {
        var masked = SensitiveValueMasker.Mask("1234567890123456");

        Assert.Equal("************3456", masked);
    }

    [Fact]
    public void Mask_LongValue_DoesNotContainLeadingRawCharacters()
    {
        const string raw = "9876543210123456";

        var masked = SensitiveValueMasker.Mask(raw);

        Assert.NotNull(masked);
        Assert.DoesNotContain(raw, masked);
        Assert.StartsWith("*", masked);
        Assert.EndsWith("3456", masked);
    }

    [Theory]
    [InlineData("1234", "****")]
    [InlineData("12", "**")]
    [InlineData("1", "*")]
    public void Mask_ShortValue_IsFullyMasked(string value, string expected)
    {
        Assert.Equal(expected, SensitiveValueMasker.Mask(value));
    }

    [Fact]
    public void Mask_NullOrEmpty_ReturnsNull()
    {
        Assert.Null(SensitiveValueMasker.Mask(null));
        Assert.Null(SensitiveValueMasker.Mask(string.Empty));
    }
}
