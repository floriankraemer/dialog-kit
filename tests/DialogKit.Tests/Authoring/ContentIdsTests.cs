using DialogKit.Authoring;
using DialogKit.Core;
using Xunit;

namespace DialogKit.Tests.Authoring;

public class ContentIdsTests
{
    [Theory]
    [InlineData("a")]
    [InlineData("shop-keeper_1.v2")]
    [InlineData("0abc")]
    public void AcceptsSafeIds(string id) => Assert.True(ContentIds.IsValid(id));

    [Theory]
    [InlineData("")]
    [InlineData("../x")]
    [InlineData("a/b")]
    [InlineData("a\\b")]
    [InlineData(".hidden")]
    [InlineData("Upper")]
    [InlineData("a b")]
    [InlineData("ü")]
    public void RejectsUnsafeIds(string id) => Assert.False(ContentIds.IsValid(id));

    [Fact]
    public void RejectsNullAndTooLong()
    {
        Assert.False(ContentIds.IsValid(null!));
        Assert.True(ContentIds.IsValid(new string('a', 64)));
        Assert.False(ContentIds.IsValid(new string('a', 65)));
    }

    [Fact]
    public void NormalizeTrimsAndLowercases() => Assert.Equal("my-id", ContentIds.Normalize("  My-Id "));

    [Theory]
    [InlineData("../x")]
    [InlineData("a/b")]
    [InlineData("  ")]
    public void NormalizeThrowsWhenResultInvalid(string raw) =>
        Assert.Throws<DialogException>(() => ContentIds.Normalize(raw));
}
