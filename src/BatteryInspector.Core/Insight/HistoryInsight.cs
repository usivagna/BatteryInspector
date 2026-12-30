using System.Globalization;
using BatteryInspector.Core.History;

namespace BatteryInspector.Core.Insight;

/// <summary>One session, ready to show.</summary>
public sealed record HistoryRow(SessionKind Kind, string Time, string Title, string Detail, string Change, Severity Severity);

public sealed record HistoryDay(string Title, IReadOnlyList<HistoryRow> Rows);

/// <summary>What the battery has been doing, newest first, and the line to draw for it.</summary>
public sealed record HistoryInsight
{
    /// <summary>A sleep may use this much of the battery each hour before it counts as a lot.</summary>
    private const double NormalSleepPerHour = 1;

    // From POWER_MONITOR_REQUEST_REASON. The others are technical, or say nothing about what a person did.
    private const int PowerButton = 1, Lid = 15, Keyboard = 31, Mouse = 32, Touchpad = 33, Pen = 34, Fingerprint = 44, Touch = 54;

    public required string Title { get; init; }

    public required string Detail { get; init; }

    public IReadOnlyList<HistoryDay> Days { get; init; } = [];

    /// <summary>Oldest first.</summary>
    public IReadOnlyList<Session> Sessions { get; init; } = [];

    /// <summary>Windows' own records, for the chart. Oldest first.</summary>
    public IReadOnlyList<UsageEntry> Usage { get; init; } = [];

    /// <summary>How the last sleep of at least two hours went, which is usually the night, or null when there wasn't one lately.</summary>
    public Fact? LastSleep { get; init; }

    public static HistoryInsight From(PowerHistory history, UsualPower usual, DateTimeOffset now)
    {
        IReadOnlyList<Session> sessions = Insight.Sessions.From(history);
        if (sessions.Count == 0)
        {
            return new()
            {
                Title = "Nothing to show yet",
                Detail = "Windows starts keeping track once the laptop has been used for a while.",
            };
        }

        DateTime today = now.LocalDateTime.Date;
        return new()
        {
            Title = "What your battery has been doing",
            Detail = Totals(sessions, now.AddDays(-7)),
            Days =
            [
                .. from session in sessions.Reverse()
                   group Describe(session, usual, now) by session.Start.LocalDateTime.Date into day
                   select new HistoryDay(DayName(day.Key, today), [.. day]),
            ],
            Sessions = sessions,
            Usage = history.Usage,
            LastSleep = sessions.LastOrDefault(s => s.Kind == SessionKind.Asleep && s.Length >= TimeSpan.FromHours(2) && s.End > now.AddDays(-3)) is { } sleep
                ? DescribeSleep(sleep)
                : null,
        };
    }

    public static string DayName(DateTime day, DateTime today) =>
        day == today ? "Today"
        : day == today.AddDays(-1) ? "Yesterday"
        : string.Create(CultureInfo.CurrentCulture, $"{day:dddd}, {day:M}");

    private static string Totals(IReadOnlyList<Session> sessions, DateTimeOffset since)
    {
        string text = $"In the last 7 days it was used on battery for {Total(SessionKind.OnBattery)}, plugged in for {Total(SessionKind.PluggedIn)} and asleep for {Total(SessionKind.Asleep)}.";
        int weak = sessions.Count(s => s.End > since && LostCharge(s));
        return weak == 0 ? text : $"{text} The charger couldn't keep up {(weak == 1 ? "once" : $"{weak} times")}.";

        string Total(SessionKind kind)
        {
            // A session that began earlier only counts from there.
            double hours = sessions.Where(s => s.Kind == kind && s.End > since).Sum(s => (s.End - (s.Start > since ? s.Start : since)).TotalHours);
            return hours < 1 ? "less than an hour" : Words.Duration(TimeSpan.FromHours(Math.Round(hours)));
        }
    }

    private static HistoryRow Describe(Session session, UsualPower usual, DateTimeOffset now)
    {
        string length = Words.Duration(session.Length), change = Change(session.Change), time = Time(session, now);
        switch (session.Kind)
        {
            case SessionKind.OnBattery:
                bool enough = session.Length > TimeSpan.FromMinutes(5) && session.Watts < 0;
                string use = !enough || usual.InUse is not { } range ? "" : -session.Watts > range.High ? " More than usual." : -session.Watts < range.Low ? " Less than usual." : "";
                return new(session.Kind, time, "Used on battery", enough ? $"{length}, about {Words.Watts(-session.Watts)}.{use}" : $"{length}.", change, Severity.Info);

            case SessionKind.PluggedIn when LostCharge(session):
                return new(session.Kind, time, "Plugged in, but lost charge",
                    $"{length}, losing about {Words.Watts(-session.Watts)}. The charger couldn't keep up.", change, Severity.Problem);

            case SessionKind.PluggedIn when session.Change >= 1:
                bool full = session.EndLevel >= 97;
                bool slow = !full && session.Length > TimeSpan.FromMinutes(10) && session.EndLevel <= 80 && session.Watts < usual.ChargingAt(session.EndLevel)?.Low;
                return new(session.Kind, time, $"Charged to {Words.Percent(session.EndLevel)}",
                    full ? $"Plugged in for {length}." : $"{length}, about {Words.Watts(session.Watts)}.{(slow ? " Slower than usual." : "")}",
                    change, slow ? Severity.Warning : Severity.Info);

            case SessionKind.PluggedIn:
                return new(session.Kind, time, session.EndLevel >= 95 ? "Plugged in, already full" : $"Plugged in, stayed at {Words.Percent(session.EndLevel)}", $"{length}.", change, Severity.Info);

            case SessionKind.Asleep:
                bool lot = UsedALot(session);
                return new(session.Kind, time, "Asleep",
                    $"{length}.{(lot ? " Used a lot for a laptop that is asleep." : "")}{WokeUp(session.WakeReason)}", change, lot ? Severity.Warning : Severity.Info);

            default:
                return new(session.Kind, time,
                    !session.StoppedUnexpectedly ? "Turned off" : session.StartLevel <= 6 ? "Ran out of battery" : "Turned off suddenly",
                    $"{length}.{(session.StoppedUnexpectedly && session.StartLevel > 6 ? " Windows didn't get to shut down." : "")}{(session.Change >= 1 ? " It kept charging." : "")}",
                    change, session.StoppedUnexpectedly ? Severity.Problem : Severity.Info);
        }
    }

    private static Fact DescribeSleep(Session sleep)
    {
        bool lot = UsedALot(sleep);
        string used = sleep.Change > -0.5 ? "almost nothing" : Words.Percent(-sleep.Change);
        return new($"Used {used} in {Words.Duration(sleep.Length)} of sleep",
            lot ? "That is a lot. Something may have kept it partly awake." : "That is normal.", lot ? Severity.Warning : Severity.Good);
    }

    private static bool LostCharge(Session session) => session is { Kind: SessionKind.PluggedIn, Change: <= -2, Watts: <= -1 };

    private static bool UsedALot(Session sleep) => -sleep.Change > 3 && -sleep.Change / sleep.Length.TotalHours > NormalSleepPerHour;

    private static string WokeUp(int reason) => reason switch
    {
        PowerButton => " Woke up when you pressed the power button.",
        Lid => " Woke up when you opened the lid.",
        Keyboard => " Woke up when you pressed a key.",
        Mouse => " Woke up when you moved the mouse.",
        Touchpad => " Woke up when you used the touchpad.",
        Pen => " Woke up when you used the pen.",
        Touch => " Woke up when you touched the screen.",
        Fingerprint => " Woke up when you used the fingerprint reader.",
        _ => "",
    };

    private static string Change(double percent) =>
        Math.Round(percent) switch { 0 => "", > 0 and var up => $"+{Words.Percent(up)}", var down => $"\u2212{Words.Percent(-down)}" };

    private static string Time(Session session, DateTimeOffset now)
    {
        DateTime start = session.Start.LocalDateTime, end = session.End.LocalDateTime;
        string from = start.ToString("t", CultureInfo.CurrentCulture), to = end.ToString("t", CultureInfo.CurrentCulture);
        return now - session.End < TimeSpan.FromMinutes(3) ? $"{from} to now"
            : from == to ? from
            : end.Date == start.Date ? $"{from} to {to}"
            : end.Date == start.Date.AddDays(1) ? $"{from} to {to} the next day"
            : string.Create(CultureInfo.CurrentCulture, $"{from} to {end:ddd} {to}");
    }
}
