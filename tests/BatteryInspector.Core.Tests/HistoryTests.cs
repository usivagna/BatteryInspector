using BatteryInspector.Core.History;
using BatteryInspector.Core.Insight;
using BatteryInspector.Core.Reading;

namespace BatteryInspector.Core.Tests;

public class HistoryTests
{
    [Fact]
    public void Brief_interruptions_dont_split_a_session()
    {
        IReadOnlyList<Session> sessions = From(
            Make.Usage(0, 60, UsageKind.InUse, true, 20, 60),
            Make.Usage(60, 61, UsageKind.InUse, false, 60, 60),     // a loose plug
            Make.Usage(61, 90, UsageKind.InUse, true, 60, 75),
            Make.Usage(90, 400, UsageKind.Asleep, false, 75, 74),
            Make.Usage(400, 404, UsageKind.InUse, false, 74, 73),   // awake for a moment during the night
            Make.Usage(404, 700, UsageKind.Asleep, false, 73, 72),
            Make.Usage(700, 760, UsageKind.InUse, false, 72, 55));

        Assert.Equal(
            [(SessionKind.PluggedIn, 20, 75), (SessionKind.Asleep, 75, 72), (SessionKind.OnBattery, 72, 55)],
            sessions.Select(s => (s.Kind, (int)s.StartLevel, (int)s.EndLevel)));
    }

    [Fact]
    public void Hibernating_counts_as_asleep_and_shutting_down_as_off()
    {
        UsageEntry[] usage =
        [
            Make.Usage(0, 60, UsageKind.InUse, false, 90, 80),
            Make.Usage(60, 400, UsageKind.Suspended, false, 80, 79),
            Make.Usage(400, 460, UsageKind.InUse, false, 79, 60),
        ];

        Assert.Equal(SessionKind.Asleep, From(usage, Make.Event(399, PowerEventKind.Started, 2))[1].Kind);
        Assert.Equal(SessionKind.Off, From(usage, Make.Event(399, PowerEventKind.Started, 1))[1].Kind);
        Assert.Equal(SessionKind.Asleep, From(usage)[1].Kind);
    }

    [Fact]
    public void Restarting_doesnt_count_as_off() =>
        Assert.Equal(SessionKind.OnBattery, Assert.Single(From(
            [
                Make.Usage(0, 60, UsageKind.InUse, false, 90, 80),
                Make.Usage(60, 62, UsageKind.Suspended, false, 80, 80),
                Make.Usage(62, 120, UsageKind.InUse, false, 80, 70),
            ], Make.Event(61.5, PowerEventKind.Started))).Kind);

    [Fact]
    public void Charger_that_couldnt_keep_up_stands_out()
    {
        HistoryInsight history = Insight(
            [
                Make.Usage(-120, -60, UsageKind.InUse, false, 50, 25),
                Make.Usage(-60, 0, UsageKind.InUse, true, 25, 13),
            ]);

        HistoryRow row = history.Days[0].Rows[0];
        Assert.Equal(("Plugged in, but lost charge", "\u221212%", Severity.Problem), (row.Title, row.Change, row.Severity));
        Assert.Equal("1 h, losing about 6 W. The charger couldn't keep up.", row.Detail);
        Assert.EndsWith("The charger couldn't keep up once.", history.Detail);
    }

    [Fact]
    public void Sleep_says_what_woke_it_and_whether_it_used_too_much()
    {
        PowerEvent[] lid = [Make.Event(-600, PowerEventKind.StandbyStarted, 15), Make.Event(-60.5, PowerEventKind.StandbyEnded, 15)];
        UsageEntry[] Night(double endLevel) =>
            [Make.Usage(-600, -60, UsageKind.Asleep, false, 80, endLevel), Make.Usage(-60, 0, UsageKind.InUse, false, endLevel, endLevel - 10)];

        HistoryInsight calm = Insight(Night(76), lid), restless = Insight(Night(50), lid);

        Assert.Equal("9 h. Woke up when you opened the lid.", calm.Days[0].Rows[1].Detail);
        Assert.Equal(("Used 4% in 9 h of sleep", "That is normal."), (calm.LastSleep!.Title, calm.LastSleep.Detail));
        Assert.Equal((Severity.Info, Severity.Warning), (calm.Days[0].Rows[1].Severity, restless.Days[0].Rows[1].Severity));
        Assert.StartsWith("That is a lot.", restless.LastSleep!.Detail);
    }

    [Theory]
    [InlineData(5, "Ran out of battery")]
    [InlineData(60, "Turned off suddenly")]
    public void Sudden_stop_is_explained(double level, string title)
    {
        HistoryInsight history = Insight(
            [
                Make.Usage(-300, -200, UsageKind.InUse, false, level + 20, level),
                Make.Usage(-200, -60, UsageKind.Suspended, false, level, level),
                Make.Usage(-60, 0, UsageKind.InUse, true, level, level + 30),
            ],
            Make.Event(-60, PowerEventKind.Started), Make.Event(-59.8, PowerEventKind.StoppedUnexpectedly));

        Assert.Equal(title, history.Days[0].Rows[1].Title);
    }

    [Fact]
    public void Weekly_totals_only_count_the_last_week()
    {
        const int day = 24 * 60;
        HistoryInsight history = Insight([Make.Usage(-12 * day, -6 * day, UsageKind.Asleep, false, 90, 70), Make.Usage(-6 * day, 0, UsageKind.InUse, true, 70, 100)]);

        Assert.Equal("In the last 7 days it was used on battery for less than an hour, plugged in for 6 days and asleep for 1 day.", history.Detail);
    }

    [Theory]
    [InlineData(61_000, "as good as new", 100)]
    [InlineData(50_000, "in good shape", 83)]
    [InlineData(40_000, "showing its age", 67)]
    [InlineData(20_000, "worn out", 33)]
    public void Health_is_judged_by_what_the_battery_still_holds(int full, string verdict, double percent)
    {
        PowerReading reading = Make.Reading(50, -8, false);
        HealthInsight health = HealthInsight.From(reading with { Batteries = [reading.Batteries[0] with { FullCapacity = full }] }, new());

        Assert.Contains(verdict, health.Title);
        Assert.Equal(percent, Math.Round(health.Percent!.Value));
    }

    [Fact]
    public void Health_isnt_guessed_when_a_battery_doesnt_report_it()
    {
        PowerReading reading = Make.Reading(50, -8, false);
        BatteryReading silent = reading.Batteries[0] with { DesignCapacity = null };

        Assert.Null(HealthInsight.From(reading with { Batteries = [silent] }, new()).Percent);
        Assert.Null(HealthInsight.From(reading with { Batteries = [reading.Batteries[0], silent] }, new()).Percent);
    }

    [Fact]
    public void Two_batteries_count_as_one_but_are_listed_separately()
    {
        PowerReading reading = Make.Reading(50, -8, false);
        reading = reading with { Batteries = [reading.Batteries[0], reading.Batteries[0] with { FullCapacity = 20_000, Remaining = 20_000, Level = 100, Rate = 0 }] };

        Assert.Equal((-8.0, 70.0, 64), (reading.Watts, reading.Full, (int)reading.Level));
        Assert.Equal(["Battery 1: 50% full", "Battery 2: 100% full"], HealthInsight.From(reading, new()).Facts.Select(f => f.Title));
    }

    [Fact]
    public void Report_has_no_serial_numbers_and_covers_every_page()
    {
        SamplePc pc = SamplePc.Open(Make.Sample("fabrikam-notebook.json"));
        PowerReading reading = pc.Read();
        PowerHistory history = pc.ReadHistory();
        UsualPower usual = UsualPower.Learn(history, [], reading.Design);

        string report = Report.Write(pc.PcName, reading, Make.Now(reading, usual), HealthInsight.From(reading, history), HistoryInsight.From(history, usual, reading.Time));

        Assert.All(["Fabrikam Notebook 15", "Charging normally", "Your battery is worn out", "Charge cycles: 812", "Turned off"], part => Assert.Contains(part, report));
        Assert.DoesNotContain("serial", report, StringComparison.OrdinalIgnoreCase);
    }

    private static IReadOnlyList<Session> From(params UsageEntry[] usage) => Sessions.From(new() { Usage = usage });

    private static IReadOnlyList<Session> From(UsageEntry[] usage, params PowerEvent[] events) => Sessions.From(new() { Usage = usage, Events = events });

    private static HistoryInsight Insight(UsageEntry[] usage, params PowerEvent[] events)
    {
        PowerHistory history = new() { Usage = usage, Events = events };
        return HistoryInsight.From(history, UsualPower.Learn(history, [], 60), Make.Noon);
    }
}
