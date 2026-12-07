using MicroERP.Application.Common.Security;
using Xunit;

namespace MicroERP.PublicCareersTests;

public sealed class TrackingSecurityOptionsTests
{
    private const string ValidKey =
        "AAECAwQFBgcICQoLDA0ODxAREhMUFRYXGBkaGxwdHh8g";

    [Fact]
    public void TryDecodeKey_ValidThirtyTwoByteKey_ReturnsTrueAndExactBytes()
    {
        var decoded = Convert.FromBase64String(ValidKey);

        var ok = TrackingSecurityOptions.TryDecodeKey(ValidKey, out var key);

        Assert.True(ok);
        Assert.Equal(decoded, key);
        Assert.Equal(32, key.Length);
    }

    [Fact]
    public void TryDecodeKey_LongerKey_IsAccepted()
    {
        var longKey = Convert.ToBase64String(
            Enumerable.Range(0, 64).Select(i => (byte)i).ToArray());

        var ok = TrackingSecurityOptions.TryDecodeKey(longKey, out var key);

        Assert.True(ok);
        Assert.Equal(64, key.Length);
    }

    [Fact]
    public void TryDecodeKey_NullEmptyOrWhitespace_ReturnsFalse()
    {
        Assert.False(TrackingSecurityOptions.TryDecodeKey(null, out var nullKey));
        Assert.Empty(nullKey);

        Assert.False(TrackingSecurityOptions.TryDecodeKey("", out var emptyKey));
        Assert.Empty(emptyKey);

        Assert.False(
            TrackingSecurityOptions.TryDecodeKey("   ", out var whiteKey));
        Assert.Empty(whiteKey);
    }

    [Fact]
    public void TryDecodeKey_NotBase64_ReturnsFalse()
    {
        var ok = TrackingSecurityOptions.TryDecodeKey(
            "this-is-not-base64!!",
            out var key);

        Assert.False(ok);
        Assert.Empty(key);
    }

    [Fact]
    public void TryDecodeKey_TooShort_ReturnsFalse()
    {
        var shortKey = Convert.ToBase64String(new byte[16]);

        var ok = TrackingSecurityOptions.TryDecodeKey(shortKey, out var key);

        Assert.False(ok);
        Assert.Empty(key);
    }

    [Fact]
    public void TryDecodeKey_SurroundingWhitespace_IsTrimmed()
    {
        var ok = TrackingSecurityOptions.TryDecodeKey(
            $"  {ValidKey}  ",
            out var key);

        Assert.True(ok);
        Assert.Equal(32, key.Length);
    }

    [Fact]
    public void SectionNameAndMinimumLength_AreUnchanged()
    {
        Assert.Equal("TrackingSecurity", TrackingSecurityOptions.SectionName);
        Assert.Equal(32, TrackingSecurityOptions.MinimumKeyLength);
    }
}
