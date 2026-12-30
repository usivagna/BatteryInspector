using System.Collections.Concurrent;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using BatteryInspector.Core.Insight;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.System.Power;
using Windows.Win32.UI.Shell;
using Windows.Win32.UI.WindowsAndMessaging;

namespace BatteryInspector.Tray;

/// <summary>
/// The icon next to the clock, and the hidden window behind it that Windows talks to. It works before WinUI is loaded,
/// and keeps working afterwards.
/// </summary>
internal sealed unsafe class TrayWindow : IDisposable
{
    private const string ClassName = "BatteryInspector.Tray";
    private const uint IconMessage = PInvoke.WM_APP + 1;
    private const uint WorkMessage = PInvoke.WM_APP + 2;
    private const uint ShowMessage = PInvoke.WM_APP + 3;
    private const uint IconId = 1;

    /// <summary>Choosing the icon with the keyboard. It is NIN_SELECT with NINF_KEY added.</summary>
    private const uint KeySelect = PInvoke.NIN_SELECT | 1;
    private const nuint TimerId = 1;
    private const int OpenCommand = 1, StartupCommand = 2, ExitCommand = 3;

    /// <summary>GUID_CONSOLE_DISPLAY_STATE, which is 0 while the screen is off.</summary>
    private static readonly Guid DisplayState = new("6fe69556-704a-47a0-8f24-c28d936fda47");

    private static TrayWindow? current;

    private readonly ConcurrentQueue<Action> work = [];
    private readonly PowerMonitor monitor;
    private readonly Settings settings;
    private readonly HWND window;
    private readonly HPOWERNOTIFY displayNotification;
    private readonly uint taskbarCreated;
    private HICON icon;
    private HICON sign;
    private string shownIcon = "";
    private bool isShown;
    private Request? asked;

    public TrayWindow(PowerMonitor monitor, Settings settings)
    {
        this.monitor = monitor;
        this.settings = settings;
        current = this;
        fixed (char* name = ClassName)
        {
            var type = new WNDCLASSEXW
            {
                cbSize = (uint)sizeof(WNDCLASSEXW),
                lpfnWndProc = &OnMessage,
                hInstance = PInvoke.GetModuleHandle(default(PCWSTR)),
                lpszClassName = name,
            };
            PInvoke.RegisterClassEx(&type);

            // Never shown, but not a message-only window either, because those miss what Windows announces to everyone.
            window = PInvoke.CreateWindowEx(0, name, name, WINDOW_STYLE.WS_POPUP, 0, 0, 0, 0, default, default, type.hInstance, null);
        }

        // Explorer sends this when it starts again after a crash, and has then forgotten every icon.
        fixed (char* name = "TaskbarCreated")
        {
            taskbarCreated = PInvoke.RegisterWindowMessage(name);
        }
        fixed (Guid* display = &DisplayState)
        {
            displayNotification = PInvoke.RegisterPowerSettingNotification((HANDLE)(nint)window, display, REGISTER_NOTIFICATION_FLAGS.DEVICE_NOTIFY_WINDOW_HANDLE);
        }
    }

    /// <summary>Someone clicked the icon, or started the app again.</summary>
    public event Action<Request>? Requested;

    public event Action? ExitRequested;

    /// <summary>Tells the copy of the app that is already running to show its window.</summary>
    public static void ShowTheOneRunning()
    {
        fixed (char* name = ClassName)
        {
            HWND other = PInvoke.FindWindow(name, null);
            uint process;
            if (!other.IsNull && PInvoke.GetWindowThreadProcessId(other, &process) != 0)
            {
                PInvoke.AllowSetForegroundWindow(process);
                PInvoke.PostMessage(other, ShowMessage, default, default);
            }
        }
    }

    /// <summary>Waits as just an icon. Returns null when someone chose to exit.</summary>
    public Request? WaitForRequest()
    {
        MSG message;
        while (asked is null && PInvoke.GetMessage(&message, default, 0, 0) > 0)
        {
            PInvoke.TranslateMessage(&message);
            PInvoke.DispatchMessage(&message);
        }
        return asked;
    }

    /// <summary>Runs something on the UI thread, whether or not WinUI is loaded.</summary>
    public void Post(Action action)
    {
        work.Enqueue(action);
        PInvoke.PostMessage(window, WorkMessage, default, default);
    }

    /// <summary>Windows may shift the timer a little, so that the processor can handle several at once and rest longer.</summary>
    public void SetTimer(int milliseconds)
    {
        if (milliseconds == 0)
        {
            PInvoke.KillTimer(window, TimerId);
        }
        else
        {
            PInvoke.SetCoalescableTimer(window, TimerId, (uint)milliseconds, null, (uint)milliseconds / 5);
        }
    }

    /// <summary>Shows the latest reading.</summary>
    public void Update()
    {
        if (!settings.ShowIcon)
        {
            Remove();
            return;
        }

        TrayArt art = TrayArt.For(monitor.Now, SizeOnTaskbar(SYSTEM_METRICS_INDEX.SM_CXSMICON));
        if (art.Name != shownIcon || !isShown)
        {
            HICON old = icon;
            icon = art.Draw();
            shownIcon = art.Name;
            Notify(NOTIFY_ICON_DATA_FLAGS.NIF_ICON | NOTIFY_ICON_DATA_FLAGS.NIF_TIP);
            PInvoke.DestroyIcon(old);
        }
        else
        {
            Notify(NOTIFY_ICON_DATA_FLAGS.NIF_TIP);
        }
    }

    /// <summary>Explains once that closing the window leaves the icon.</summary>
    public void SayItKeepsRunning()
    {
        if (isShown && !settings.KnowsItKeepsRunning)
        {
            settings.KnowsItKeepsRunning = true;
            settings.Save();
            Tell(Severity.Info, "Still here, next to the clock", "The icon keeps showing how fast the battery charges or empties. Right-click it to exit.");
        }
    }

    /// <summary>
    /// Shows a notification with the sign that belongs to the level, the same as in the window. Windows' own signs for
    /// information and errors are both circles. The title says it in words too, because a sign is easy to miss once
    /// several notifications are in a list.
    /// </summary>
    public void Tell(Severity severity, string title, string text)
    {
        if (!isShown)
        {
            return;
        }
        string level = severity switch { Severity.Warning => "Warning: ", Severity.Problem => "Problem: ", _ => "" };
        if (level.Length > 0)
        {
            title = level + char.ToLowerInvariant(title[0]) + title[1..];
        }

        HICON before = sign;
        sign = LoadSign(severity);
        Notify(NOTIFY_ICON_DATA_FLAGS.NIF_INFO, title, text, !sign.IsNull ? NOTIFY_ICON_INFOTIP_FLAGS.NIIF_USER | NOTIFY_ICON_INFOTIP_FLAGS.NIIF_LARGE_ICON : severity switch
        {
            Severity.Warning => NOTIFY_ICON_INFOTIP_FLAGS.NIIF_WARNING,
            Severity.Problem => NOTIFY_ICON_INFOTIP_FLAGS.NIIF_ERROR,
            _ => NOTIFY_ICON_INFOTIP_FLAGS.NIIF_INFO,
        }, sign);

        // Windows uses the sign after this returns, and drops the notification if it is gone by then.
        PInvoke.DestroyIcon(before);
    }

    private static HICON LoadSign(Severity severity)
    {
        int size = SizeOnTaskbar(SYSTEM_METRICS_INDEX.SM_CXICON);
        fixed (char* file = Path.Combine(AppContext.BaseDirectory, "Assets", $"{severity}.ico"))
        {
            return (HICON)PInvoke.LoadImage(default(HINSTANCE), file, GDI_IMAGE_TYPE.IMAGE_ICON, size, size, IMAGE_FLAGS.LR_LOADFROMFILE).Value;
        }
    }

    /// <summary>Where the icon is on the screen, or null when Windows doesn't say.</summary>
    public RECT? IconPlace()
    {
        var which = new NOTIFYICONIDENTIFIER { cbSize = (uint)sizeof(NOTIFYICONIDENTIFIER), hWnd = window, uID = IconId };
        RECT place;
        return isShown && PInvoke.Shell_NotifyIconGetRect(&which, &place).Succeeded ? place : null;
    }

    public void Dispose()
    {
        Remove();
        PInvoke.UnregisterPowerSettingNotification(displayNotification);
        PInvoke.DestroyWindow(window);
        PInvoke.DestroyIcon(icon);
        PInvoke.DestroyIcon(sign);
        current = null;
    }

    private void Notify(NOTIFY_ICON_DATA_FLAGS what, string title = "", string text = "", NOTIFY_ICON_INFOTIP_FLAGS signKind = 0, HICON ownSign = default)
    {
        var data = new NOTIFYICONDATAW
        {
            cbSize = (uint)sizeof(NOTIFYICONDATAW),
            hWnd = window,
            uID = IconId,
            uFlags = what | NOTIFY_ICON_DATA_FLAGS.NIF_SHOWTIP,
            hIcon = icon,
            szTip = monitor.Now.Summary,
            szInfoTitle = title,
            szInfo = text,
            dwInfoFlags = signKind | NOTIFY_ICON_INFOTIP_FLAGS.NIIF_RESPECT_QUIET_TIME,
            hBalloonIcon = ownSign,
        };
        if (!isShown)
        {
            data.uFlags |= NOTIFY_ICON_DATA_FLAGS.NIF_MESSAGE | NOTIFY_ICON_DATA_FLAGS.NIF_ICON | NOTIFY_ICON_DATA_FLAGS.NIF_TIP;
            data.uCallbackMessage = IconMessage;
            isShown = PInvoke.Shell_NotifyIcon(NOTIFY_ICON_MESSAGE.NIM_ADD, &data);
            data.Anonymous.uVersion = PInvoke.NOTIFYICON_VERSION_4;
            PInvoke.Shell_NotifyIcon(NOTIFY_ICON_MESSAGE.NIM_SETVERSION, &data);
        }
        else if (!PInvoke.Shell_NotifyIcon(NOTIFY_ICON_MESSAGE.NIM_MODIFY, &data))
        {
            // Explorer lost it. The next reading puts it back.
            isShown = false;
        }
    }

    private void Remove()
    {
        if (isShown)
        {
            var data = new NOTIFYICONDATAW { cbSize = (uint)sizeof(NOTIFYICONDATAW), hWnd = window, uID = IconId };
            PInvoke.Shell_NotifyIcon(NOTIFY_ICON_MESSAGE.NIM_DELETE, &data);
            isShown = false;
        }
    }

    private void Ask(Request request)
    {
        if (Requested is { } listener)
        {
            listener(request);
        }
        else
        {
            asked = request;
        }
    }

    private void Quit()
    {
        if (ExitRequested is { } listener)
        {
            listener();
        }
        else
        {
            PInvoke.PostQuitMessage(0);
        }
    }

    private void ShowMenu(int x, int y)
    {
        HMENU menu = PInvoke.CreatePopupMenu();
        Add(OpenCommand, "Open Battery Inspector");
        Add(StartupCommand, "Start when I sign in", settings.StartsWithWindows ? MENU_ITEM_FLAGS.MF_CHECKED : 0);
        PInvoke.AppendMenu(menu, MENU_ITEM_FLAGS.MF_SEPARATOR, 0, default(PCWSTR));
        Add(ExitCommand, "Exit");
        PInvoke.SetMenuDefaultItem(menu, OpenCommand, 0);

        // Without this the menu stays open when someone clicks elsewhere.
        PInvoke.SetForegroundWindow(window);
        int choice = PInvoke.TrackPopupMenuEx(menu, (uint)(TRACK_POPUP_MENU_FLAGS.TPM_RETURNCMD | TRACK_POPUP_MENU_FLAGS.TPM_RIGHTBUTTON), x, y, window, null);
        PInvoke.PostMessage(window, PInvoke.WM_NULL, default, default);
        PInvoke.DestroyMenu(menu);
        switch (choice)
        {
            case OpenCommand:
                Ask(Request.Window);
                break;
            case StartupCommand:
                settings.StartsWithWindows = !settings.StartsWithWindows;
                break;
            case ExitCommand:
                Quit();
                break;
        }

        void Add(int id, string text, MENU_ITEM_FLAGS flags = 0)
        {
            fixed (char* p = text)
            {
                PInvoke.AppendMenu(menu, MENU_ITEM_FLAGS.MF_STRING | flags, (nuint)id, p);
            }
        }
    }

    /// <summary>A size of Windows' own, on the screen that the taskbar is on.</summary>
    private static int SizeOnTaskbar(SYSTEM_METRICS_INDEX which)
    {
        fixed (char* name = "Shell_TrayWnd")
        {
            HWND taskbar = PInvoke.FindWindow(name, null);
            return PInvoke.GetSystemMetricsForDpi(which, taskbar.IsNull ? 96 : PInvoke.GetDpiForWindow(taskbar));
        }
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvStdcall)])]
    private static LRESULT OnMessage(HWND window, uint message, WPARAM wParam, LPARAM lParam) =>
        current is { } tray && tray.window == window && tray.Handle(message, wParam, lParam)
            ? default
            : PInvoke.DefWindowProc(window, message, wParam, lParam);

    private bool Handle(uint message, WPARAM wParam, LPARAM lParam)
    {
        switch (message)
        {
            case WorkMessage:
                while (work.TryDequeue(out Action? action))
                {
                    action();
                }
                return true;

            case PInvoke.WM_TIMER:
                monitor.Read();
                return true;

            case ShowMessage:
                Ask(Request.Window);
                return true;

            case IconMessage:
                switch ((uint)lParam.Value & 0xFFFF)
                {
                    case PInvoke.NIN_SELECT or KeySelect:
                        Ask(Request.Flyout);
                        break;
                    case PInvoke.NIN_BALLOONUSERCLICK:
                        Ask(Request.Window);
                        break;
                    case PInvoke.WM_CONTEXTMENU:
                        ShowMenu((short)(wParam.Value & 0xFFFF), (short)((wParam.Value >> 16) & 0xFFFF));
                        break;
                }
                return true;

            case PInvoke.WM_POWERBROADCAST:
                switch ((uint)wParam.Value)
                {
                    case PInvoke.PBT_APMPOWERSTATUSCHANGE or PInvoke.PBT_APMRESUMEAUTOMATIC:
                        monitor.Hurry();
                        break;
                    case PInvoke.PBT_POWERSETTINGCHANGE when ((POWERBROADCAST_SETTING*)lParam.Value)->PowerSetting == DisplayState:
                        monitor.ScreenChanged(isOn: *(uint*)&((POWERBROADCAST_SETTING*)lParam.Value)->Data != 0);
                        break;
                }
                return false;

            case PInvoke.WM_SETTINGCHANGE or PInvoke.WM_DISPLAYCHANGE:
                // The taskbar may have changed colour or size.
                Update();
                return false;

            // Setup asks this way before it replaces or removes the app.
            case PInvoke.WM_CLOSE:
                Quit();
                return true;

            case PInvoke.WM_ENDSESSION when wParam.Value != 0:
                monitor.Save();
                if (((nuint)lParam.Value & PInvoke.ENDSESSION_CLOSEAPP) != 0)
                {
                    Quit();
                }
                return false;

            default:
                if (message == taskbarCreated)
                {
                    isShown = false;
                    Update();
                }
                return false;
        }
    }
}
