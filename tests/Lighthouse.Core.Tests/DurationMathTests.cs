using Lighthouse.Shared.Scheduling;
using Xunit;

namespace Lighthouse.Core.Tests;

public class DurationMathTests
{
    [Theory]
    [InlineData(null, null, null)]
    [InlineData(0, 0, null)]
    [InlineData(1, 30, 90)]
    [InlineData(2, null, 120)]
    [InlineData(null, 45, 45)]
    [InlineData(0, 90, 90)]
    [InlineData(25, 0, 1440)]
    [InlineData(-3, 20, 20)]
    public void Combine_ReturnsTotalMinutes_ClampedToADay(int? hours, int? minutes, int? expected) =>
        Assert.Equal(expected, DurationMath.Combine(hours, minutes));

    [Theory]
    [InlineData(90, 1, 30)]
    [InlineData(480, 8, 0)]
    [InlineData(45, 0, 45)]
    [InlineData(5000, 24, 0)]
    public void Split_ReturnsHoursAndMinutes(int total, int hours, int minutes) =>
        Assert.Equal((hours, minutes), DurationMath.Split(total));
}