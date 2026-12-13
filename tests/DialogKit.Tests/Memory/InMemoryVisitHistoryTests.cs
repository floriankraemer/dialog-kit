using DialogKit.Core;
using Xunit;

namespace DialogKit.Tests.Memory;

public class InMemoryVisitHistoryTests
{
    [Fact]
    public void VisitCountStartsAtZeroAndIncrements()
    {
        var history = new InMemoryVisitHistory();
        Assert.Equal(0, history.GetVisitCount("p", "g", "n"));
        history.RecordVisit("p", "g", "n");
        history.RecordVisit("p", "g", "n");
        Assert.Equal(2, history.GetVisitCount("p", "g", "n"));
    }

    [Fact]
    public void VisitsArePerPlayerGraphAndNode()
    {
        var history = new InMemoryVisitHistory();
        history.RecordVisit("p", "g", "n");
        Assert.Equal(0, history.GetVisitCount("other", "g", "n"));
        Assert.Equal(0, history.GetVisitCount("p", "other", "n"));
        Assert.Equal(0, history.GetVisitCount("p", "g", "other"));
    }

    [Fact]
    public void OptionChoicesAreRemembered()
    {
        var history = new InMemoryVisitHistory();
        Assert.False(history.WasOptionChosen("p", "g", "o"));
        history.RecordOptionChosen("p", "g", "o");
        Assert.True(history.WasOptionChosen("p", "g", "o"));
        Assert.False(history.WasOptionChosen("p", "g", "other"));
        Assert.False(history.WasOptionChosen("p2", "g", "o"));
    }
}
