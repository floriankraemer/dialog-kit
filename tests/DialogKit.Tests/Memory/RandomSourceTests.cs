using System;
using System.Linq;
using DialogKit.Core;
using Xunit;

namespace DialogKit.Tests.Memory;

public class RandomSourceTests
{
    [Fact]
    public void SeededSystemSourceIsReproducibleAndInRange()
    {
        var a = new SystemRandomSource(42);
        var b = new SystemRandomSource(42);
        for (var i = 0; i < 100; i++)
        {
            var value = a.NextDouble();
            Assert.Equal(value, b.NextDouble());
            Assert.InRange(value, 0.0, 1.0 - double.Epsilon);
        }
    }

    [Fact]
    public void UnseededSystemSourceProducesValuesInRange()
    {
        var source = new SystemRandomSource();
        for (var i = 0; i < 100; i++) Assert.InRange(source.NextDouble(), 0.0, 0.999999999);
    }

    [Fact]
    public void SequenceReturnsValuesInOrderAndLoops()
    {
        var source = new SequenceRandomSource(new[] { 0.1, 0.5, 0.9 });
        var values = Enumerable.Range(0, 7).Select(_ => source.NextDouble()).ToArray();
        Assert.Equal(new[] { 0.1, 0.5, 0.9, 0.1, 0.5, 0.9, 0.1 }, values);
    }

    [Fact]
    public void EmptySequenceIsRejected()
    {
        Assert.Throws<ArgumentException>(() => new SequenceRandomSource(Array.Empty<double>()));
    }

    [Theory]
    [InlineData(-0.1)]
    [InlineData(1.0)]
    [InlineData(2.0)]
    public void SequenceValuesMustBeInUnitInterval(double bad)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new SequenceRandomSource(new[] { 0.2, bad }));
    }
}
