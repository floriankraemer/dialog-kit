using System;
using System.Collections.Generic;
using DialogKit.Core;
using DialogKit.Tests.Rules.Fakes;
using Xunit;

namespace DialogKit.Tests.Rules;

public class HelperTests
{
    [Theory]
    [InlineData("<", 1.0, 2.0, true)]
    [InlineData("<", 2.0, 2.0, false)]
    [InlineData("<=", 2.0, 2.0, true)]
    [InlineData("==", 2.0, 2.0, true)]
    [InlineData("!=", 2.0, 3.0, true)]
    [InlineData(">=", 3.0, 2.0, true)]
    [InlineData(">", 2.0, 3.0, false)]
    public void NumericComparisons(string op, double l, double r, bool expected) =>
        Assert.Equal(expected, Comparison.Apply(op, l, r));

    [Fact]
    public void NumericStringsCompareNumerically()
    {
        Assert.True(Comparison.Apply("==", "5", 5.0));
        Assert.True(Comparison.Apply(">", "10", "9"));
    }

    [Fact]
    public void StringsOnlySupportEquality()
    {
        Assert.True(Comparison.Apply("==", "a", "a"));
        Assert.False(Comparison.Apply("==", "a", "A"));
        Assert.True(Comparison.Apply("!=", "a", "b"));
        Assert.False(Comparison.Apply("<", "a", "b"));
        Assert.False(Comparison.Apply(">=", "b", "a"));
    }

    [Fact]
    public void NullHandling()
    {
        Assert.True(Comparison.Apply("==", null, null));
        Assert.False(Comparison.Apply("==", null, "x"));
        Assert.True(Comparison.Apply("!=", null, "x"));
        Assert.False(Comparison.Apply(">", null, 1.0));
    }

    [Fact]
    public void BoolsCompareAsEquality()
    {
        Assert.True(Comparison.Apply("==", true, true));
        Assert.False(Comparison.Apply("==", true, false));
    }

    [Fact]
    public void UnknownOperatorThrows() => Assert.Throws<DialogException>(() => Comparison.Apply("~", 1.0, 1.0));

    [Fact]
    public void OwnersResolve()
    {
        var ctx = new TestWorld().Context();
        Assert.Equal("", VariableOwners.Resolve(VariableScope.Global, ctx));
        Assert.Equal("p1", VariableOwners.Resolve(VariableScope.Player, ctx));
        Assert.Equal("p1/npc1", VariableOwners.Resolve(VariableScope.Character, ctx));
        Assert.Equal("s1", VariableOwners.Resolve(VariableScope.Dialog, ctx));
        Assert.Equal("p1/", VariableOwners.Resolve(VariableScope.Character, new TestWorld().Context(withCharacter: false)));
    }

    [Theory]
    [InlineData("global", VariableScope.Global)]
    [InlineData("player", VariableScope.Player)]
    [InlineData("character", VariableScope.Character)]
    [InlineData("dialog", VariableScope.Dialog)]
    [InlineData("", VariableScope.Dialog)]
    [InlineData(null, VariableScope.Dialog)]
    [InlineData("GLOBAL", VariableScope.Global)]
    public void ScopesParse(string? text, VariableScope expected) => Assert.Equal(expected, VariableScopes.Parse(text ?? ""));

    [Fact]
    public void UnknownScopeThrows() => Assert.Throws<DialogException>(() => VariableScopes.Parse("galaxy"));

    [Fact]
    public void TruthinessRules()
    {
        Assert.False(Truthiness.IsTruthy(null));
        Assert.True(Truthiness.IsTruthy(true));
        Assert.False(Truthiness.IsTruthy(false));
        Assert.True(Truthiness.IsTruthy(2.0));
        Assert.False(Truthiness.IsTruthy(0.0));
        Assert.True(Truthiness.IsTruthy("x"));
        Assert.False(Truthiness.IsTruthy(""));
        Assert.True(Truthiness.IsTruthy(new List<object?> { 1.0 }.AsReadOnly()));
        Assert.False(Truthiness.IsTruthy(new List<object?>().AsReadOnly()));
    }
}
