# Battery Inspector

**See how fast your laptop charges, how long the battery will last, and what happens while it sleeps. In plain words.**

### [Download for Windows](https://github.com/usivagna/BatteryInspector/releases/latest)

Free, for Windows 10 and 11. Works with every kind of charger: USB-C, a round plug or a magnetic one.

**See how it works in two minutes**, with sound and captions:

https://github.com/user-attachments/assets/7479b3b5-b3f9-4ebc-b54a-d3ab3a35ee94

![The app says "Charging normally" with a green check mark. The laptop charges at 36 W, and 19 to 46 W is normal for it.](docs/now.png)

## What it can tell you

- **Is it charging as fast as it should?** You see the speed right now, next to what is normal for *your* laptop.
- **Is this charger strong enough?** With USB-C you see how much power the charger can give. If it's too weak, the app says so and says what to do.
- **How long do I have left?** The time until the battery is empty, or full, at the speed of this moment.
- **Is my battery worn out?** How much it still holds, compared to when it was new.
- **Why was it empty this morning?** What the battery lost while the laptop was asleep, and what woke it up.

## Four signs tell you how much it matters

Every message has a color, a shape and a word, so you can tell them apart at a glance. That also works if you don't see colors well.

| | Sign | What it means | For example |
|---|---|---|---|
| <img src="docs/sign-info.svg" width="32" alt=""> | Blue circle | **Information.** Nothing to do. | Running on battery |
| <img src="docs/sign-good.svg" width="32" alt=""> | Green circle with a check mark | **All good.** | Charging normally |
| <img src="docs/sign-warning.svg" width="32" alt=""> | Yellow triangle | **Warning.** It works, but could be better. | Charging slowly |
| <img src="docs/sign-problem.svg" width="32" alt=""> | Red stop sign | **Problem.** Something to fix now. | Plugged in, but losing charge |

When there is something to fix, the bold line under it says how:

![A red banner with a stop sign says "Plugged in, but losing charge" and to use a stronger charger](docs/problem.png)

## Install it

1. Download **BatteryInspector-…-setup.exe** from the [latest release](https://github.com/usivagna/BatteryInspector/releases/latest) and open it.
2. Windows may say that it protected your PC, because the app is new and isn't signed. Choose **More info**, then **Run anyway**.
3. Choose **Install**. It takes a few seconds, and it doesn't ask for an administrator.

You need Windows 11, or Windows 10 version 1809 or later. Nothing else needs installing first.

To remove it, go to Windows' **Settings > Apps > Installed apps**. Nothing stays behind.

## Use it

### Look next to the clock

The number is how many watts go into or out of your battery right now.

| | |
|---|---|
| <img src="docs/icon-battery.png" width="40" alt="8"> | **Plain number:** the laptop runs on its battery. A bigger number empties it sooner. |
| <img src="docs/icon-charging.png" width="40" alt="36 in green, underlined"> | **Green with a line under it:** the battery is charging. A bigger number fills it sooner. |
| <img src="docs/icon-warning.png" width="40" alt="14 on yellow"> | **On yellow:** there is a warning. |
| <img src="docs/icon-problem.png" width="40" alt="4 on red"> | **On red:** there is a problem. |
| <img src="docs/icon-full.png" width="40" alt="A full battery"> | **A battery:** nothing goes in or out, usually because it's full. |

**Click it** for the short version:

<img src="docs/flyout.png" width="350" alt="A small window: charging normally, 37% full, about 40 minutes to 80%, 36 W, which is normal.">

**Right-click it** to close the app, or to choose whether it starts by itself.

**Can't see it?** Windows hides new icons. Select the **^** arrow next to the clock, then drag the number onto the taskbar.

### Open the app

| Page | What you see there |
|---|---|
| **Now** | What is happening, where the power goes, and how fast. The green part of the scale is what's normal for your laptop. |
| **Battery health** | How much the battery still holds, how often it was charged, how it has aged, and how to make it last. |
| **History** | When the laptop was used, plugged in, asleep and off, and what each of those did to the battery. |

**Copy summary** puts everything into plain text, so that you can send it to someone who helps you.

If charging goes wrong while the window is closed, you get a notification. You can turn that off in the app's settings, behind the gear.

| Battery health | History |
|---|---|
| ![The battery holds 92% of what it did when new](docs/health.png) | ![How full the battery was over a week, and what happened each day](docs/history.png) |

## How it knows what's normal

No laptop tells Windows how fast it should charge. So the app looks at how fast *yours* has charged before, which Windows keeps a record of. Charging is slow when it's below half of that. It's normal that it isn't at full speed while you use the laptop, or in the first minutes after you plug it in. A battery also takes less power as it fills up, so what is normal goes down with it, most of all above 80%.

On a new laptop there is no record yet. Then the app estimates it from the size of the battery, and says that it does.

## Good to know

- **It's light.** As an icon it takes about 7 MB of memory and practically no processor time. It rests completely while the screen is off.
- **It's private.** The app never goes online. It keeps its settings, and the charging speeds it has learned, in a small folder on your PC.
- **It doesn't update itself.** To get a new version, download it and install it over the old one. Your settings stay.
- **It only looks.** It can't change how your laptop charges. If the battery stops at 80%, that is a setting from your laptop's maker.
- **Laptops differ.** Some batteries don't report their watts or how often they were charged. The app then says so instead of guessing.
- **Only USB-C chargers say how strong they are.** With any other plug, look for the number of watts (W) printed on the charger.

---

## For developers

Battery Inspector is C# with WinUI 3, compiled to native code. It starts as a small Win32 program that is only the icon. WinUI loads when someone opens a window, and is unloaded again two minutes after the last one closes.

| Folder | |
|---|---|
| `src\BatteryInspector.Core` | Reads from Windows, and turns that into what the app says. Nothing here depends on the user interface. |
| `src\BatteryInspector.App` | The icon, the flyout and the window. |
| `tests` | Tests for the core. |
| `samples` | Made-up laptops, for trying out situations you don't have. |
| `installer` | The setup program, and a script that tries it out. |

### Where the information comes from

| What | Where |
|---|---|
| Level, watts, capacity, charge cycles | The battery itself, with `IOCTL_BATTERY_QUERY_INFORMATION` and `IOCTL_BATTERY_QUERY_STATUS` |
| USB-C ports, and what the charger offers | `UsbCApi.dll`, which Windows' own settings and notifications use |
| History, capacity over time | `powercfg /batteryreport` |
| Sleep, what woke it up, sudden shutdowns | The System event log |

None of this needs an administrator.

> [!NOTE]
> Microsoft doesn't document `UsbCApi.dll`. The app checks everything it gets from it, and works without it. It then can't tell how strong a USB-C charger is.

### Build and test

You need Windows and the [.NET 10 SDK](https://dotnet.microsoft.com/download).

```powershell
dotnet test --project tests\BatteryInspector.Core.Tests -p:Platform=x64
dotnet run --project src\BatteryInspector.App -p:Platform=x64
```

To see a laptop with every kind of situation, pick one from the list at the top of the window:

```powershell
dotnet run --project src\BatteryInspector.App -p:Platform=x64 -- --sample "$PWD\samples\contoso-laptop.json"
```

### Make a release

Run the **Release** workflow from the Actions tab and type a version number, or push a tag such as `v1.2.0`. It builds one setup program for x64 and Arm64, installs, starts, updates and removes it on both kinds of PC, and only then publishes it.
