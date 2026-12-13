using System.Collections.Generic;
using DialogKit.Core;
using Xunit;

namespace DialogKit.Tests;

public class ParamBagTests
{
    [Fact]
    public void NormalizesNumbersToDouble()
    {
        var p = ParamBag.Of(("a", 3), ("b", 2.5f), ("c", 7L));
        Assert.IsType<double>(p["a"]);
        Assert.Equal(3, p.GetInt("a"));
        Assert.Equal(2.5, p.GetDouble("b"));
        Assert.Equal(7.0, p["c"]);
    }

    [Fact]
    public void TypedGettersUseFallbacks()
    {
        var p = ParamBag.Of(("s", "x"), ("flag", true), ("n", "4.5"));
        Assert.Equal("x", p.GetString("s"));
        Assert.Equal("dflt", p.GetString("missing", "dflt"));
        Assert.Null(p.GetStringOrNull("missing"));
        Assert.True(p.GetBool("flag"));
        Assert.Equal(4.5, p.GetDouble("n"));
        Assert.Equal(-1, p.GetInt("missing", -1));
    }

    [Fact]
    public void EqualityIsStructuralIncludingLists()
    {
        var a = ParamBag.Of(("l", new List<object?> { 1, "x" }), ("k", 2));
        var b = ParamBag.Of(("k", 2.0), ("l", new object?[] { 1.0, "x" }));
        Assert.Equal(a, b);
        Assert.NotEqual(a, b.With("k", 3));
    }

    [Fact]
    public void WithReturnsCopy()
    {
        var a = ParamBag.Of(("k", 1));
        var b = a.With("k", 2);
        Assert.Equal(1, a.GetInt("k"));
        Assert.Equal(2, b.GetInt("k"));
    }
}
