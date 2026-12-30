using BatteryInspector.Core.History;
using BatteryInspector.Core.Insight;
using BatteryInspector.Core.Reading;

namespace BatteryInspector.Core.Tests;

public class NowTests
{
    [Theory]
    [InlineData("On battery", Severity.Info, "Running on battery", "Normal", "37% left, about 2 h 20 min.")]
    [InlineData("Phone charger", Severity.Problem, "Plugged in, but losing charge", "Losing charge", "The laptop uses more power than the charger gives, so the battery makes up the rest. 36% left, about 4 h 30 min.")]
    [InlineData("USB-C charger", Severity.Good, "Charging normally", "Normal", "37% full. About 40 min to 80%, and about 1 h 25 min to full.")]
    [InlineData("The laptop's own charger", Severity.Good, "Charging normally", "Normal", "37% full. About 35 min to 80%, and about 1 h 20 min to full.")]
    [InlineData("A slow USB-C charger", Severity.Warning, "Charging slowly", "Slow", "37% full. About 1 h 40 min to 80%, and about 2 h 35 min to full.")]
    [InlineData("Almost full", Severity.Good, "Almost full", "Normal", "92% full. About 30 min to full. Charging slows down on purpose near the end.")]
    [InlineData("Fully charged", Severity.Good, "Fully charged", "Not needed", "The laptop now runs on the charger, and the battery is resting.")]
    [InlineData("Charging limit", Severity.Info, "Plugged in, not charging", "On hold", "The battery is staying at 80%. Many laptops stop early on purpose, which helps the battery last for years.")]
    [InlineData("Charger too weak to use", Severity.Problem, "The charger isn't charging this laptop", "Normal", "A USB-C charger is plugged in, but the laptop runs on its battery. 37% left, about 2 h 10 min.")]
    [InlineData("Almost empty", Severity.Problem, "The battery is almost empty", "Normal", "7% left, about 25 min.")]
    public void Every_situation_is_explained(string moment, Severity severity, string title, string verdict, string detail)
    {
        SamplePc pc = SamplePc.Open(Make.Sample("contoso-laptop.json"));
        pc.Moment = pc.Moments.Index().Single(m => m.Item.Name == moment).Index;
        PowerReading reading = pc.Read();

        NowInsight now = Make.Now(reading, UsualPower.Learn(pc.ReadHistory(), [], reading.Design));

        Assert.Equal((severity, title, verdict, detail), (now.Severity, now.Title, now.Speed!.Verdict, now.Detail));
        Assert.True(now.Summary.Length < 128, "Windows cuts off longer text next to the clock.");
    }

    [Fact]
    public void Picture_shows_where_the_power_comes_from()
    {
        Assert.Equal(PlugKind.UsbC, Make.Now(Make.Reading(50, 30, true, Make.Charger(20, 3, UsbCCharging.Normal))).Map!.Plug);
        Assert.Equal(PlugKind.Other, Make.Now(Make.Reading(50, 30, true, new UsbCPort { Number = 1 })).Map!.Plug);
        Assert.Equal(PlugKind.Unknown, Make.Now(Make.Reading(50, 30, true) with { UsbCPorts = null }).Map!.Plug);
        Assert.Equal(PlugKind.None, Make.Now(Make.Reading(50, -9, false, new UsbCPort { Number = 1 })).Map!.Plug);

        PowerMap losing = Make.Now(Make.Reading(50, -6, true)).Map!;
        Assert.True(losing is { ChargerFeedsLaptop: true, BatteryFeedsLaptop: true, ChargerFeedsBattery: false, BatteryWatts: "6 W" });
    }

    [Fact]
    public void Verdict_always_matches_the_marker_on_the_scale()
    {
        for (double watts = 1; watts < 80; watts += 0.5)
        {
            SpeedScale speed = Make.Now(Make.Reading(50, watts, true)).Speed!;
            string expected = watts > speed.Normal!.Value.High ? "Fast" : speed.Normal.Value.Contains(watts) ? "Normal" : speed.Verdict;
            Assert.Equal(expected, speed.Verdict);
            Assert.Equal(expected is not ("Fast" or "Normal"), speed.Verdict is "Slow" or "Very slow");
            Assert.InRange(watts, 0, speed.Max);
        }
    }

    [Fact]
    public void Problem_is_told_once_after_it_has_lasted_a_minute()
    {
        var alerts = new Alerts();
        NowInsight losing = Make.Now(Make.Reading(50, -6, true)), onBattery = Make.Now(Make.Reading(50, -9, false));
        bool After(double minutes, NowInsight now) => alerts.IsDue(now, Make.Noon.AddMinutes(minutes));

        Assert.Equal([false, false, true, false], [After(0, losing), After(0.5, losing), After(1, losing), After(30, losing)]);

        // Plugging in again is a new chance to get it right.
        Assert.Equal([false, false, true], [After(31, onBattery), After(32, losing), After(33, losing)]);
    }

    [Fact]
    public void Moment_of_heavy_use_isnt_worth_a_notification()
    {
        var alerts = new Alerts();
        NowInsight losing = Make.Now(Make.Reading(50, -6, true)), charging = Make.Now(Make.Reading(50, 40, true));

        for (double minute = 0; minute < 20; minute++)
        {
            Assert.False(alerts.IsDue(losing, Make.Noon.AddMinutes(minute)));
            Assert.False(alerts.IsDue(charging, Make.Noon.AddMinutes(minute + 0.5)));
        }
    }

    [Fact]
    public void Slow_charging_is_told_unless_windows_already_did()
    {
        NowInsight slow = Make.Now(Make.Reading(50, 12, true)), slowUsbC = Make.Now(Make.Reading(50, 12, true, Make.Charger(5, 3, UsbCCharging.Slow)));
        bool IsTold(NowInsight now)
        {
            var alerts = new Alerts();
            return alerts.IsDue(now, Make.Noon) | alerts.IsDue(now, Make.Noon.AddMinutes(4));
        }

        Assert.Equal((Severity.Warning, Severity.Warning), (slow.Severity, slowUsbC.Severity));
        Assert.True(IsTold(slow));
        Assert.False(IsTold(slowUsbC));
    }

    [Fact]
    public void Full_battery_may_drift_without_a_warning()
    {
        Assert.Equal(Situation.Full, Make.Now(Make.Reading(99, -1.5, true)).Situation);
        Assert.Equal("0 W", Make.Now(Make.Reading(100, -0.3, true)).Speed!.Value);
        Assert.Equal(Situation.LosingCharge, Make.Now(Make.Reading(99, -8, true)).Situation);
        Assert.Equal(Situation.LosingCharge, Make.Now(Make.Reading(60, -1.5, true)).Situation);
    }

    [Fact]
    public void Plugging_in_isnt_judged_before_the_battery_had_time_to_react()
    {
        var steady = new SteadyWatts();
        UsualPower usual = UsualPower.Learn(new(), [], 60);
        NowInsight After(double seconds, double watts, bool pluggedIn)
        {
            PowerReading reading = Make.Reading(50, watts, pluggedIn) with { Time = Make.Noon.AddSeconds(seconds) };
            steady.Add(reading);
            return NowInsight.From(reading, steady, usual, "Test laptop");
        }

        Assert.Equal(Situation.OnBattery, After(0, -10, false).Situation);
        Assert.Equal(Situation.JustPluggedIn, After(2, -10, true).Situation);
        Assert.Equal(Situation.Charging, After(4, 25, true).Situation);
        Assert.Equal(Situation.LosingCharge, After(30, -10, true).Situation);
    }

    [Fact]
    public void Slow_start_isnt_a_warning_until_it_has_had_time_to_speed_up()
    {
        // What a Surface Laptop 4 does at 12%: 12 W for a minute and a half, and then 21 W.
        NowInsight After(double minutes, double watts, params UsbCPort[] ports)
        {
            var steady = new SteadyWatts();
            steady.Add(Make.Reading(12, -10, false));
            NowInsight now = null!;
            for (double minute = 0; minute <= minutes; minute += 0.5)
            {
                PowerReading reading = Make.Reading(12, watts, true, ports) with { Time = Make.Noon.AddMinutes(minute + 0.1) };
                steady.Add(reading);
                now = NowInsight.From(reading, steady, UsualPower.Learn(new(), [.. Enumerable.Repeat(29.0, 60)], 46), "Test laptop");
            }
            return now;
        }

        Assert.Equal((Severity.Info, "Charging", "Just started"), (After(1, 12).Severity, After(1, 12).Title, After(1, 12).Speed!.Verdict));
        Assert.DoesNotContain("min", After(1, 12).Summary);
        Assert.Equal((Severity.Good, "Charging normally"), (After(1, 21).Severity, After(1, 21).Title));
        Assert.Equal((Severity.Warning, "Charging slowly"), (After(4, 12).Severity, After(4, 12).Title));
        Assert.Equal(Severity.Warning, After(1, 12, Make.Charger(5, 3, UsbCCharging.Slow)).Severity);
    }

    [Fact]
    public void Charging_while_in_use_is_normal()
    {
        // The same laptop takes 15 to 20 W while someone uses it, and 29 W while nobody does.
        UsualPower usual = UsualPower.Learn(new(), [.. Enumerable.Repeat(29.0, 60)], 46);

        Assert.Equal(["Normal", "Normal", "Slow", "Very slow"],
            new[] { 29.0, 15.4, 13.7, 5.4 }.Select(watts => Make.Now(Make.Reading(40, watts, true), usual).Speed!.Verdict));
    }

    [Fact]
    public void Time_left_follows_a_new_charger_quickly_and_a_busy_moment_slowly()
    {
        var steady = new SteadyWatts();
        void Read(int second, double watts, bool pluggedIn) => steady.Add(Make.Reading(50, watts, pluggedIn) with { Time = Make.Noon.AddSeconds(second) });

        for (int second = 0; second <= 600; second += 5)
        {
            Read(second, -8, false);
        }
        Read(605, -40, false);
        Assert.InRange(steady.Watts!.Value, -10, -8);

        Read(610, 0, true);
        Read(615, 30, true);
        Read(620, 30, true);
        Assert.InRange(steady.Watts!.Value, 20, 30);
    }

    [Fact]
    public void Battery_that_doesnt_measure_watts_still_gets_an_answer()
    {
        PowerReading reading = Make.Reading(50, null, true);
        NowInsight now = Make.Now(reading with { Batteries = [reading.Batteries[0] with { Charging = true, FullCapacity = null, Remaining = null, DesignCapacity = null }] });

        Assert.Equal(("Charging", "50% full.", "Unknown"), (now.Title, now.Detail, now.Speed!.Value));
    }

    [Fact]
    public void Pc_without_a_battery_says_so() =>
        Assert.Equal((Situation.NoBattery, null), (Make.Now(new PowerReading()) is var now ? now.Situation : default, Make.Now(new PowerReading()).Map));

    [Fact]
    public void Summary_of_a_pc_without_a_battery_says_it_once()
    {
        PowerReading none = new() { Time = Make.Noon };
        string text = Report.Write("Test desktop", none, Make.Now(none), HealthInsight.From(none, new()), new() { Title = "", Detail = "" });

        Assert.Equal(1, text.Split("have a battery").Length - 1);
        Assert.DoesNotContain("Exact numbers", text);
    }

    [Fact]
    public void Normal_speed_is_learned_from_earlier_charging()
    {
        // 25 Wh in 40 minutes is 37.5 W. The last one got full, so there is no telling how long that took.
        PowerHistory history = new()
        {
            Usage =
            [
                Make.Usage(0, 40, UsageKind.InUse, true, 20, 70),
                Make.Usage(100, 140, UsageKind.Asleep, true, 20, 70),
                Make.Usage(200, 240, UsageKind.InUse, true, 20, 70),
                Make.Usage(300, 900, UsageKind.InUse, true, 20, 100),
            ],
        };

        UsualPower usual = UsualPower.Learn(history, [], 60);

        Assert.True(usual.IsLearned);
        Assert.InRange(37.5, usual.ChargingAt(50)!.Value.Low, usual.ChargingAt(50)!.Value.High);
        Assert.True(usual.ChargingAt(95)!.Value.High < usual.ChargingAt(50)!.Value.Low, "Charging slows down near the top.");
    }

    [Fact]
    public void Weak_chargers_dont_become_normal()
    {
        UsualPower usual = UsualPower.Learn(new(), [.. Enumerable.Repeat(7.0, 600)], 60);

        Assert.False(usual.IsLearned);
        Assert.False(usual.ChargingAt(50)!.Value.Contains(7));
    }

    [Theory]
    [InlineData(0.3, "less than a minute", "a minute")]
    [InlineData(7.4, "7 min", "about 7 min")]
    [InlineData(58, "58 min", "about 1 h")]
    [InlineData(192, "3 h 12 min", "about 3 h 15 min")]
    [InlineData(1500, "1 day 1 h", "about 1 day 1 h")]
    [InlineData(6000, "4 days 4 h", "more than 2 days")]
    public void Durations_read_naturally(double minutes, string exact, string about) =>
        Assert.Equal((exact, about), (Words.Duration(TimeSpan.FromMinutes(minutes)), Words.About(TimeSpan.FromMinutes(minutes))));

    [Theory]
    [InlineData(24.6, "25 W")]
    [InlineData(0.42, "0.4 W")]
    [InlineData(-6.2, "\u22126 W")]
    [InlineData(-0.01, "0 W")]
    public void Watts_read_naturally(double watts, string text) => Assert.Equal(text, Words.Watts(watts));

    [Fact]
    public void Numbers_stay_on_the_same_line_as_their_unit() =>
        Assert.Equal("About 1\u00A0h 40\u00A0min to 80%. This USB\u2011C charger gives up to 27\u00A0W, or 2 hats.", Words.KeepTogether("About 1 h 40 min to 80%. This USB-C charger gives up to 27 W, or 2 hats."));
}
