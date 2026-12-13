using DialogKit.Core;
using Xunit;

namespace DialogKit.Tests.Memory;

public class InMemoryStandingStoreTests
{
    [Fact]
    public void MissingValuesAreZero()
    {
        var store = new InMemoryStandingStore();
        Assert.Equal(0.0, store.GetCharacter("p", "c"));
        Assert.Equal(0.0, store.GetFaction("p", "f"));
    }

    [Fact]
    public void CharacterAndFactionValuesAreIndependentAndPerPlayer()
    {
        var store = new InMemoryStandingStore();
        store.SetCharacter("p1", "c", 5);
        store.SetFaction("p1", "c", -3);
        store.SetCharacter("p2", "c", 7);

        Assert.Equal(5.0, store.GetCharacter("p1", "c"));
        Assert.Equal(-3.0, store.GetFaction("p1", "c"));
        Assert.Equal(7.0, store.GetCharacter("p2", "c"));
        Assert.Equal(0.0, store.GetFaction("p2", "c"));
    }
}
