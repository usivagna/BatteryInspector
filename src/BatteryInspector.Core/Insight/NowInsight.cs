using BatteryInspector.Core.History;
using BatteryInspector.Core.Reading;

namespace BatteryInspector.Core.Insight;

/// <summary>How much something matters to the person reading it. Each one looks different everywhere in the app.</summary>
public enum Severity
{
    /// <summary>Just a fact.</summary>
    Info,

    Good,

    /// <summary>Works, but not as well as it could.</summary>
    Warning,

    /// <summary>Doesn't work, or won't for much longer.</summary>
    Problem,
}

public enum Situation
{
    NoBattery,
    OnBattery,

    /// <summary>A USB-C charger is connected, but the laptop doesn't use it.</summary>
    ChargerIgnored,
    JustPluggedIn,
    Charging,
    LosingCharge,
    Full,

    /// <summary>Plugged in and not full, but not charging either.</summary>
    Holding,
}

/// <summary>A short statement and what it means.</summary>
public sealed record Fact(string Title, string Detail, Severity Severity = Severity.Info);

/// <summary>The current watts next to what is normal.</summary>
public sealed record SpeedScale
{
    public required string Title { get; init; }

    public required string Value { get; init; }

    /// <summary>One or two words, such as "Normal".</summary>
    public required string Verdict { get; init; }

    public Severity Severity { get; init; }

    /// <summary>Where the marker goes. Null when the battery doesn't measure watts.</summary>
    public double? Watts { get; init; }

    public WattRange? Normal { get; init; }

    /// <summary>Watts at the right end of the scale.</summary>
    public double Max { get; init; }

    public required string Explanation { get; init; }

    /// <summary>What a watt is, and how the app knows what is normal.</summary>
    public required string Help { get; init; }
}

public enum PlugKind { None, UsbC, Other, Unknown }

/// <summary>The picture of where power comes from and where it goes.</summary>
public sealed record PowerMap
{
    public PlugKind Plug { get; init; }

    public required string ChargerTitle { get; init; }

    public required string ChargerDetail { get; init; }

    public bool ChargerFeedsLaptop { get; init; }

    public required string LaptopTitle { get; init; }

    public required string LaptopDetail { get; init; }

    public bool BatteryFeedsLaptop { get; init; }

    public bool ChargerFeedsBattery { get; init; }

    /// <summary>Watts on the wire to the battery, or null when nothing flows.</summary>
    public string? BatteryWatts { get; init; }

    public Severity BatterySeverity { get; init; }

    public double Level { get; init; }
}

/// <summary>What is going on with the power right now, in plain words.</summary>
public sealed record NowInsight
{
    /// <summary>Below this many watts nothing worth mentioning flows. Batteries drift by a little all the time.</summary>
    private const double Trickle = 0.3;

    public required Situation Situation { get; init; }

    public Severity Severity { get; init; }

    public required string Title { get; init; }

    public required string Detail { get; init; }

    /// <summary>What to do about it, if there is something to do.</summary>
    public string? Tip { get; init; }

    public SpeedScale? Speed { get; init; }

    public PowerMap? Map { get; init; }

    public Fact? Charger { get; init; }

    /// <summary>One or two short lines for the icon next to the clock.</summary>
    public required string Summary { get; init; }

    public static NowInsight From(PowerReading reading, SteadyWatts steady, UsualPower usual, string pcName)
    {
        if (!reading.HasBattery)
        {
            return new NowInsight
            {
                Situation = Situation.NoBattery,
                Title = "This PC doesn't have a battery",
                Detail = "Battery Inspector is for laptops and tablets, so there is nothing to show here.",
                Summary = "This PC doesn't have a battery",
            };
        }

        UsbCPort? usbC = reading.UsbCPorts?.FirstOrDefault(p => p.TakesPower);
        Situation situation = Judge(reading, steady, usbC);
        double watts = steady.Watts ?? reading.Watts ?? 0;

        // A slow start says nothing yet, unless Windows already knows that the charger is weak.
        bool justStarted = situation == Situation.Charging && steady.IsStarting
            && usbC?.Charging is not (UsbCCharging.Slow or UsbCCharging.VerySlow)
            && reading.Watts < usual.ChargingAt(reading.Level)?.Low;
        var writer = new Writer(reading, usual, usbC, situation, watts, justStarted);
        SpeedScale speed = writer.Speed();
        (string title, string detail, string? tip, Severity severity) = writer.Headline(speed.Verdict);
        return new NowInsight
        {
            Situation = situation,
            Severity = severity,
            Title = title,
            Detail = detail,
            Tip = tip,
            Speed = speed,
            Map = writer.Map(pcName, severity),
            Charger = writer.Charger(),
            Summary = writer.Summary(speed, title),
        };
    }

    private static Situation Judge(PowerReading reading, SteadyWatts steady, UsbCPort? usbC)
    {
        double? watts = reading.Watts;
        bool charging = watts > Trickle || (watts is null && reading.Batteries.Any(b => b.Charging));
        bool draining = watts < -Trickle || (watts is null && reading.Batteries.Any(b => b.Discharging));
        if (!reading.PluggedIn)
        {
            return usbC is not null && !charging && !steady.IsSettling ? Situation.ChargerIgnored : Situation.OnBattery;
        }

        // A full battery may give a little back now and then, so near the top it takes more to call it a problem.
        double notable = reading.Level >= 95 ? 3 : 1;
        return charging ? Situation.Charging
            : steady.IsSettling ? Situation.JustPluggedIn
            : draining && watts is null or < 0 && -(watts ?? -notable) >= notable ? Situation.LosingCharge
            : reading.Level >= 95 ? Situation.Full
            : Situation.Holding;
    }

    /// <summary>Puts one situation into words.</summary>
    private sealed class Writer(PowerReading reading, UsualPower usual, UsbCPort? usbC, Situation situation, double watts, bool justStarted)
    {
        private const string Slow = "Slow", VerySlow = "Very slow", Fast = "Fast", Normal = "Normal";

        private readonly string level = Words.Percent(reading.Level);

        public (string Title, string Detail, string? Tip, Severity Severity) Headline(string speed)
        {
            switch (situation)
            {
                case Situation.OnBattery when reading.Level <= 10:
                    return ("The battery is almost empty", $"{level} left{TimeLeft(", ")}.", "Plug in the charger now, or save your work.", Severity.Problem);

                case Situation.OnBattery when reading.Level <= 20:
                    return ("The battery is getting low", $"{level} left{TimeLeft(", ")}.", "Plug in the charger soon.", Severity.Warning);

                case Situation.OnBattery:
                    return ("Running on battery", $"{level} left{TimeLeft(", ")}.", null, Severity.Info);

                case Situation.ChargerIgnored:
                    return ("The charger isn't charging this laptop",
                        $"A USB-C charger is plugged in, but the laptop runs on its battery. {level} left{TimeLeft(", ")}.",
                        "The charger is probably too weak. Use the one that came with the laptop, or a stronger USB-C charger.", Severity.Problem);

                case Situation.JustPluggedIn:
                    return ("Plugged in", $"{level} full. Checking how fast it charges…", null, Severity.Info);

                case Situation.LosingCharge:
                    return ("Plugged in, but losing charge",
                        $"The laptop uses more power than the charger gives, so the battery makes up the rest. {level} left{TimeLeft(", ")}.",
                        usbC?.Agreed is { } weak
                            ? $"This charger gives up to {Words.Watts(weak.Watts)}. Use a stronger one, or close apps that are working hard."
                            : "Use the charger that came with the laptop, or close apps that are working hard.",
                        Severity.Problem);

                case Situation.Full:
                    return ("Fully charged", "The laptop now runs on the charger, and the battery is resting.", null, Severity.Good);

                case Situation.Holding:
                    return ("Plugged in, not charging",
                        $"The battery is staying at {level}. Many laptops stop early on purpose, which helps the battery last for years.",
                        "If you didn't expect this, look for a battery or charging limit in your laptop maker's app.", Severity.Info);
            }

            if (justStarted)
            {
                return ("Charging", $"{level} full. It has only just started, and often gets faster in the first few minutes.", null, Severity.Info);
            }
            string progress = $"{level} full{TimeToFull()}.";
            return speed switch
            {
                Slow or VerySlow => (speed == Slow ? "Charging slowly" : "Charging very slowly", progress, SlowTip(), Severity.Warning),
                Fast => ("Charging fast", progress, null, Severity.Good),
                Normal when reading.Level >= 90 => ("Almost full", $"{progress} Charging slows down on purpose near the end.", null, Severity.Good),
                Normal => ("Charging normally", progress, null, Severity.Good),
                _ => ("Charging", progress, null, Severity.Good),
            };
        }

        public SpeedScale Speed()
        {
            bool onBattery = situation is Situation.OnBattery or Situation.ChargerIgnored;
            double? now = reading.Watts;
            if (onBattery)
            {
                double? used = now is { } w ? Math.Max(0, -w) : null;
                WattRange? range = usual.InUse;
                (string verdict, Severity severity) =
                    used is null || range is null ? ("", Severity.Info)
                    : used < range.Value.Low ? ("Less than usual", Severity.Good)
                    // A busy laptop isn't a problem, so this only says so.
                    : used > range.Value.High ? ("More than usual", Severity.Info)
                    : (Normal, Severity.Good);
                return new SpeedScale
                {
                    Title = "Power use",
                    Value = used is null ? "Unknown" : Words.Watts(used.Value),
                    Verdict = verdict,
                    Severity = severity,
                    Watts = used,
                    Normal = range,
                    Max = Math.Max(Math.Max((range?.High ?? 0) * 1.6, (used ?? 0) * 1.1), 10),
                    Explanation = used is null ? NoWatts
                        : range is { } r ? $"This laptop usually uses {Words.Watts(r)} on battery."
                        : "What is usual shows up here after about an hour of use on battery.",
                    Help = "Watts (W) say how fast power flows. On battery, a bigger number empties the battery sooner. " +
                        "What is usual comes from the last two weeks.",
                };
            }

            WattRange? normal = usual.ChargingAt(reading.Level);
            string whose = usual.IsLearned ? "this laptop" : "a battery of this size";

            // A resting battery drifts by a fraction of a watt, which would only make people wonder.
            bool rests = situation is Situation.Full or Situation.Holding && now is > -1 and < 1;
            var scale = new SpeedScale
            {
                Title = "Charging speed",
                Value = now is null ? "Unknown" : Words.Watts(rests ? 0 : now.Value),
                Verdict = "",
                Watts = now is null ? null : Math.Max(0, now.Value),
                Normal = normal,
                Max = Math.Max((usual.ChargingAt(0)?.High ?? 0) * 1.15, Math.Max((now ?? 0) * 1.1, 10)),
                Explanation = now is null ? NoWatts
                    : normal is { } n ? $"Normal for {whose} at {level} is {Words.Watts(n)}."
                    : "",
                Help = "Watts (W) say how fast power flows. While charging, a bigger number fills the battery sooner. " + (usual.IsLearned
                    ? "What is normal comes from how this laptop has charged before."
                    : "What is normal is an estimate, which gets better once the laptop has charged a few times."),
            };
            return situation switch
            {
                Situation.Full => scale with { Verdict = "Not needed", Severity = Severity.Good, Normal = null, Explanation = "The battery is full, so nothing has to flow into it." },
                Situation.Holding => scale with { Verdict = "On hold", Normal = null, Explanation = "The laptop has stopped charging for now." },
                Situation.JustPluggedIn => scale with { Verdict = "Checking…" },
                Situation.LosingCharge => scale with { Verdict = "Losing charge", Severity = Severity.Problem },
                _ when now is null || normal is null => scale,
                _ when justStarted => scale with { Verdict = "Just started" },
                _ when now < normal.Value.Low * 0.4 => scale with { Verdict = VerySlow, Severity = Severity.Warning },
                _ when now < normal.Value.Low => scale with { Verdict = Slow, Severity = Severity.Warning },
                _ when now > normal.Value.High => scale with { Verdict = Fast, Severity = Severity.Good },
                _ => scale with { Verdict = Normal, Severity = Severity.Good },
            };
        }

        public PowerMap Map(string pcName, Severity severity)
        {
            bool drains = situation is Situation.OnBattery or Situation.ChargerIgnored or Situation.LosingCharge;
            bool fills = situation == Situation.Charging;
            PlugKind plug = Plug;
            return new PowerMap
            {
                Plug = plug,
                ChargerTitle = plug switch { PlugKind.None => "No charger", PlugKind.UsbC => "USB-C charger", _ => "Charger" },
                ChargerDetail = situation == Situation.ChargerIgnored ? "Not used"
                    : plug switch
                    {
                        PlugKind.None => "Not plugged in",
                        PlugKind.UsbC when usbC?.Agreed is { } power => $"Up to {Words.Watts(power.Watts)}",
                        PlugKind.Other => "Not USB-C",
                        _ => "Plugged in",
                    },
                ChargerFeedsLaptop = reading.PluggedIn,
                LaptopTitle = pcName,
                LaptopDetail = situation == Situation.LosingCharge ? "Uses both" : reading.PluggedIn ? "Runs on the charger" : "Runs on the battery",
                BatteryFeedsLaptop = drains,
                ChargerFeedsBattery = fills,
                BatteryWatts = (drains || fills) && reading.Watts is { } w ? Words.Watts(Math.Abs(w)) : null,
                BatterySeverity = severity,
                Level = reading.Level,
            };
        }

        public Fact Charger()
        {
            switch (Plug)
            {
                case PlugKind.None:
                    int ports = reading.UsbCPorts?.Count(p => p.CanCharge) ?? 0, all = reading.UsbCPorts?.Count ?? 0;
                    return new("No charger plugged in", ports switch
                    {
                        0 => "Plug one in to see how fast it charges.",
                        1 when all == 1 => "This laptop can charge through its USB-C port.",
                        _ when ports == all => $"This laptop can charge through any of its {ports} USB-C ports.",
                        _ => $"This laptop can charge through {ports} of its {all} USB-C ports.",
                    });

                case PlugKind.UsbC:
                    string size = usbC?.Agreed is { } power ? $", up to {Words.Watts(power.Watts)}" : "";
                    return new($"USB-C charger{size}", usbC?.Charging switch
                    {
                        _ when situation is Situation.ChargerIgnored => "The laptop isn't using it.",
                        _ when situation is Situation.LosingCharge => "Too weak for what the laptop is doing now.",
                        UsbCCharging.Normal => "Strong enough for this laptop.",
                        UsbCCharging.Slow => "Weaker than this laptop needs to charge at full speed.",
                        UsbCCharging.VerySlow => "Far weaker than this laptop needs.",
                        _ => "Plugged into a USB-C port.",
                    }, situation is Situation.ChargerIgnored or Situation.LosingCharge ? Severity.Problem
                        : usbC?.Charging is UsbCCharging.Slow or UsbCCharging.VerySlow ? Severity.Warning
                        : Severity.Info);

                case PlugKind.Other:
                    return new("Charger in the laptop's charging port", situation is Situation.LosingCharge
                            ? "Too weak for what the laptop is doing now. Its watts (W) are printed on it."
                            : "It isn't USB-C, so Windows can't tell how strong it is. Its watts (W) are printed on it.",
                        situation is Situation.LosingCharge ? Severity.Problem : Severity.Info);

                default:
                    return new("Plugged in", "This laptop doesn't tell Windows which port the power comes from.");
            }
        }

        /// <summary>Fits in the 127 characters that Windows allows for an icon next to the clock.</summary>
        public string Summary(SpeedScale speed, string title) => situation switch
        {
            Situation.OnBattery or Situation.ChargerIgnored =>
                $"{level}, on battery{TimeLeft(", ")}" + Line("Using", speed.Value, "usual:", speed.Normal),
            Situation.Charging => $"{level}{TimeToFull(brief: true)}" + Line("Charging at", speed.Value, "normal:", speed.Normal),
            Situation.LosingCharge => $"{level}, plugged in but losing charge" + Line("Losing", Words.Watts(Math.Abs(reading.Watts ?? 0)), "normal: gaining", speed.Normal),
            Situation.Full => "Fully charged",
            _ => $"{level}, {char.ToLowerInvariant(title[0])}{title[1..]}",
        };

        private const string NoWatts = "This battery doesn't tell Windows how fast it charges.";

        private PlugKind Plug =>
            usbC is not null ? PlugKind.UsbC
            : !reading.PluggedIn ? PlugKind.None
            : reading.UsbCPorts is null ? PlugKind.Unknown
            : PlugKind.Other;

        private static string Line(string doing, string value, string normal, WattRange? range) =>
            value == "Unknown" ? "" : $"\n{doing} {value}" + (range is { } r ? $" ({normal} {Words.Watts(r)})" : "");

        private string TimeLeft(string before) =>
            reading.Remaining is { } left && watts < -Trickle ? $"{before}{Words.About(TimeSpan.FromHours(left / -watts))}" : "";

        private string TimeToFull(bool brief = false)
        {
            if (reading.Full is not { } full || watts <= Trickle || justStarted)
            {
                return "";
            }

            // When it is well below what the battery could take, the charger or a busy laptop sets the speed, not the level.
            double could = usual.FullSpeed is { } speed ? speed * ChargeCurve.SpeedAt(reading.Level) : watts;
            bool heldBack = watts < could * 0.8;
            double fullSpeed = heldBack ? usual.FullSpeed!.Value : watts / ChargeCurve.SpeedAt(reading.Level);
            double limit = heldBack ? watts : double.PositiveInfinity;
            string To(double target) => Words.About(ChargeCurve.Time(reading.Level, target, full, fullSpeed, limit));

            return reading.Level >= 99.5 ? ""
                : brief ? $", full in {To(100)}"
                : reading.Level < 70 ? $". {char.ToUpperInvariant(To(80)[0])}{To(80)[1..]} to 80%, and {To(100)} to full"
                : $". {char.ToUpperInvariant(To(100)[0])}{To(100)[1..]} to full";
        }

        private string SlowTip()
        {
            bool weak = usbC?.Charging is UsbCCharging.Slow or UsbCCharging.VerySlow ||
                usbC?.Agreed is { } agreed && usual.FullSpeed is { } speed && agreed.Watts < speed;
            return weak && usbC?.Agreed is { } power
                ? $"This charger gives up to {Words.Watts(power.Watts)}, and this laptop can take more. A stronger one fills it faster."
                : weak ? "This charger is weaker than this laptop needs. A stronger one fills it faster."
                : "The laptop may be busy or warm, or the charger may be weaker than usual.";
        }
    }
}
