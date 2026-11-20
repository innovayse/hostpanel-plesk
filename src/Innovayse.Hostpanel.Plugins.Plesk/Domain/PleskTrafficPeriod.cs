namespace Innovayse.Hostpanel.Plugins.Plesk.Domain;

/// <summary>The accounting period traffic is reported for: Plesk's traffic quota is a monthly one.</summary>
public static class PleskTrafficPeriod
{
    /// <summary>Finds the first day of the month a moment falls in, in UTC.</summary>
    /// <param name="now">The moment.</param>
    /// <returns>The first day of that month.</returns>
    public static DateOnly StartOf(DateTimeOffset now)
    {
        var utc = now.UtcDateTime;
        return new DateOnly(utc.Year, utc.Month, 1);
    }
}
