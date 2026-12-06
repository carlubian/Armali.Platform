namespace Blackwing.Api.Platform.Time;

/// <summary>
/// The household time zone (<c>Europe/Madrid</c>) used for calendar-day rules such
/// as one star per tag per day and month grouping.
/// </summary>
internal sealed class AppTimeZone(TimeProvider timeProvider)
{
    public const string ZoneId = "Europe/Madrid";

    public TimeZoneInfo Zone { get; } = TimeZoneInfo.FindSystemTimeZoneById(ZoneId);

    public DateTimeOffset Now => TimeZoneInfo.ConvertTime(timeProvider.GetUtcNow(), Zone);

    public DateOnly Today => DateOnly.FromDateTime(Now.DateTime);
}
