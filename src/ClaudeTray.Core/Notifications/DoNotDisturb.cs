using System.Globalization;
using ClaudeTray.Core.Settings;

namespace ClaudeTray.Core.Notifications;

/// <summary>The "Do not disturb" choices of the tray menu.</summary>
public enum DoNotDisturbChoice
{
    Off,
    ThirtyMinutes,
    OneHour,
    UntilTomorrow,
}

/// <summary>Muting notifications for a while (PLAN.md §4.3). The end time is kept in <see cref="AppSettings.DoNotDisturbUntil"/>.</summary>
public static class DoNotDisturb
{
    /// <summary>"Until tomorrow" ends at this hour of the next day, local time.</summary>
    public const int TomorrowHour = 8;

    public static bool IsActive(AppSettings settings, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(settings);
        return settings.DoNotDisturbUntil > now;
    }

    /// <summary>When a choice made at <paramref name="now"/> ends; null for <see cref="DoNotDisturbChoice.Off"/>.</summary>
    public static DateTimeOffset? Until(DoNotDisturbChoice choice, DateTimeOffset now, TimeZoneInfo? zone = null) => choice switch
    {
        DoNotDisturbChoice.ThirtyMinutes => now.AddMinutes(30),
        DoNotDisturbChoice.OneHour => now.AddHours(1),
        DoNotDisturbChoice.UntilTomorrow => TomorrowMorning(now, zone ?? TimeZoneInfo.Local),
        _ => null,
    };

    /// <summary>"Notifications paused until 14:30", "… until tomorrow 08:00"; null when not paused.</summary>
    public static string? Describe(AppSettings settings, DateTimeOffset now, TimeZoneInfo? zone = null) =>
        EndText(settings, now, zone) is { } end ? $"Notifications paused {end}" : null;

    /// <summary>"until 14:30", "until tomorrow 08:00", "until Fri 08:00"; null when not paused.</summary>
    public static string? EndText(AppSettings settings, DateTimeOffset now, TimeZoneInfo? zone = null)
    {
        ArgumentNullException.ThrowIfNull(settings);
        if (settings.DoNotDisturbUntil is not { } until || until <= now)
        {
            return null;
        }

        zone ??= TimeZoneInfo.Local;
        var end = TimeZoneInfo.ConvertTime(until, zone);
        var today = TimeZoneInfo.ConvertTime(now, zone).Date;
        var time = end.ToString("HH:mm", CultureInfo.InvariantCulture);
        var day = (end.Date - today).Days switch
        {
            0 => "",
            1 => "tomorrow ",
            _ => end.ToString("ddd ", CultureInfo.InvariantCulture),
        };
        return $"until {day}{time}";
    }

    private static DateTimeOffset TomorrowMorning(DateTimeOffset now, TimeZoneInfo zone)
    {
        var local = TimeZoneInfo.ConvertTime(now, zone).DateTime.Date.AddDays(1).AddHours(TomorrowHour);
        return new DateTimeOffset(local, zone.GetUtcOffset(local));
    }
}
