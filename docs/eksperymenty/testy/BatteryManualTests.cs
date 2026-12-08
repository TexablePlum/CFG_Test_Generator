using System;
using Xunit;

public sealed class BatteryManualTests
{
    [Theory]
    [InlineData(0, 1, 0)]
    [InlineData(1, 1, 1)]
    [InlineData(5, 1, 4)]
    public void CountsCycles(int charge, int demand, int expected)
    {
        Assert.Equal(expected, Battery.Cycles(charge, demand));
    }

    [Fact]
    public void RejectsZeroDemand()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => Battery.Cycles(0, 0));
    }
}
