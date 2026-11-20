using System.Globalization;
using Innovayse.Hostpanel.Plugins.Plesk.Domain;

namespace Innovayse.Hostpanel.Plugins.Plesk.Tests.Domain;

/// <summary>Tests for <see cref="PleskTrafficPeriod"/>: the month traffic is counted over.</summary>
public sealed class PleskTrafficPeriodTests
{
    /// <summary>A moment in a month starts that month, and the month is read in UTC.</summary>
    /// <param name="moment">The moment, as ISO text with an offset.</param>
    /// <param name="expected">The first day of the month it falls in, in UTC.</param>
    [Theory]
    [InlineData("2026-11-14T09:30:00+00:00", "2026-11-01")]
    [InlineData("2026-11-01T00:00:00+00:00", "2026-11-01")]
    [InlineData("2026-11-30T23:59:59+00:00", "2026-11-01")]
    [InlineData("2026-12-01T01:00:00+03:00", "2026-11-01")]
    public void StartOf_IsTheFirstDayOfTheUtcMonth(string moment, string expected)
    {
        var start = PleskTrafficPeriod.StartOf(DateTimeOffset.Parse(moment, CultureInfo.InvariantCulture));

        start.Should().Be(DateOnly.Parse(expected, CultureInfo.InvariantCulture));
    }
}
