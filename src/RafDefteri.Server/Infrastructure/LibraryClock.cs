// SPDX-FileCopyrightText: 2026 Xolmir
// SPDX-License-Identifier: MIT

using System.Globalization;

namespace RafDefteri.Server.Infrastructure;

public interface ILibraryClock
{
    DateTimeOffset UtcNow { get; }
    long UtcNowUnix { get; }
    DateOnly TodayIstanbul { get; }
    string TodayIstanbulIso { get; }
    string TimeZoneId { get; }
    void SetOverride(DateTimeOffset? utcNow);
}

public sealed class LibraryClock : ILibraryClock
{
    private readonly TimeZoneInfo _tz;
    private readonly bool _allowOverride;
    private DateTimeOffset? _overrideUtc;

    public string TimeZoneId { get; }

    public LibraryClock(string timeZoneId, bool allowOverride)
    {
        TimeZoneId = string.IsNullOrWhiteSpace(timeZoneId) ? "Europe/Istanbul" : timeZoneId;
        _tz = ResolveTimeZone(TimeZoneId);
        _allowOverride = allowOverride;
    }

    public DateTimeOffset UtcNow => _overrideUtc ?? DateTimeOffset.UtcNow;
    public long UtcNowUnix => UtcNow.ToUnixTimeSeconds();

    public DateOnly TodayIstanbul
    {
        get
        {
            var local = TimeZoneInfo.ConvertTime(UtcNow, _tz);
            return DateOnly.FromDateTime(local.DateTime);
        }
    }

    public string TodayIstanbulIso => TodayIstanbul.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    public void SetOverride(DateTimeOffset? utcNow)
    {
        if (!_allowOverride)
            throw new InvalidOperationException("Saat geçersiz kılma yalnızca test ortamında etkindir.");
        _overrideUtc = utcNow;
    }

    public static int CalculateOverdueDays(string sonTeslimIso, DateOnly todayIstanbul)
    {
        var due = DateOnly.ParseExact(sonTeslimIso, "yyyy-MM-dd", CultureInfo.InvariantCulture);
        var diff = todayIstanbul.DayNumber - due.DayNumber;
        return diff > 0 ? diff : 0;
    }

    private static TimeZoneInfo ResolveTimeZone(string id)
    {
        try
        {
            return TimeZoneInfo.FindSystemTimeZoneById(id);
        }
        catch (TimeZoneNotFoundException)
        {
            if (string.Equals(id, "Europe/Istanbul", StringComparison.OrdinalIgnoreCase))
                return TimeZoneInfo.FindSystemTimeZoneById("Turkey Standard Time");
            throw;
        }
    }
}
