using BatteryInspector.Core.Insight;
using Microsoft.Win32;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.Graphics.Gdi;
using Windows.Win32.UI.Accessibility;
using Windows.Win32.UI.WindowsAndMessaging;

namespace BatteryInspector.Tray;

/// <summary>
/// Draws the icon next to the clock. It is the number of watts, with a line under it while the charger is plugged in, or
/// a battery when nothing flows. A warning turns it into an amber tile and a problem into a red one, which stands out from
/// plain digits even without colour.
/// </summary>
internal sealed unsafe class TrayArt
{
    private readonly int size;
    private readonly string? number;
    private readonly bool isPluggedIn;
    private readonly double level;
    private readonly uint colour;
    private readonly uint? tile;

    private TrayArt(int size, string? number, bool isPluggedIn, double level, uint colour, uint? tile)
    {
        this.size = size;
        this.number = number;
        this.isPluggedIn = isPluggedIn;
        this.level = level;
        this.colour = colour;
        this.tile = tile;

        // Two readings with the same name look the same, so there is nothing to draw again.
        Name = $"{size} {number ?? $"battery {level:0}"} {isPluggedIn} {colour:X} {tile:X}";
    }

    public string Name { get; }

    public static TrayArt For(NowInsight now, int size)
    {
        bool isLight = Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", "SystemUsesLightTheme", 0) is 1;
        string? number = now.Map?.BatteryWatts?.Replace(" W", "");
        (uint colour, uint? tile) = now.Severity switch
        {
            Severity.Problem => (0xFFFFFFu, 0xD13438u),
            Severity.Warning => (0x1A1A1Au, 0xFFC83Du),
            _ when ContrastColour() is { } contrast => (contrast, (uint?)null),
            Severity.Good => (isLight ? 0x0F7B0Fu : 0x6CCB5Fu, null),
            _ => (isLight ? 0x1B1B1Bu : 0xFFFFFFu, null),
        };
        return new(size, number, now.Map?.ChargerFeedsLaptop == true, now.Map?.Level ?? 0, colour, tile);
    }

    /// <summary>The colour of text in the contrast theme that someone chose, or null when there is none.</summary>
    private static uint? ContrastColour()
    {
        var contrast = new HIGHCONTRASTW { cbSize = (uint)sizeof(HIGHCONTRASTW) };
        if (!PInvoke.SystemParametersInfo(SYSTEM_PARAMETERS_INFO_ACTION.SPI_GETHIGHCONTRAST, contrast.cbSize, &contrast, 0) || (contrast.dwFlags & HIGHCONTRASTW_FLAGS.HCF_HIGHCONTRASTON) == 0)
        {
            return null;
        }

        // Windows puts red last and blue first.
        uint text = PInvoke.GetSysColor(SYS_COLOR_INDEX.COLOR_WINDOWTEXT);
        return ((text & 0xFF) << 16) | (text & 0xFF00) | ((text >> 16) & 0xFF);
    }

    public HICON Draw()
    {
        var info = new BITMAPINFO
        {
            bmiHeader = new BITMAPINFOHEADER { biSize = (uint)sizeof(BITMAPINFOHEADER), biWidth = size, biHeight = -size, biPlanes = 1, biBitCount = 32 },
        };
        HDC canvas = PInvoke.CreateCompatibleDC(default);
        void* bits;
        HBITMAP image = PInvoke.CreateDIBSection(canvas, &info, DIB_USAGE.DIB_RGB_COLORS, &bits, default, 0);
        HGDIOBJ before = PInvoke.SelectObject(canvas, (HGDIOBJ)image);
        var pixels = new Span<uint>(bits, size * size);

        // Everything is drawn in white first. How white a pixel is then says how solid it should be.
        if (number is not null)
        {
            DrawNumber(canvas, pixels, number);
        }
        else
        {
            DrawBattery(pixels);
        }
        for (int i = 0; i < pixels.Length; i++)
        {
            uint solid = Math.Max(pixels[i] & 0xFF, Math.Max((pixels[i] >> 8) & 0xFF, (pixels[i] >> 16) & 0xFF));
            pixels[i] = tile is { } back
                ? IsCorner(i % size, i / size) ? 0 : 0xFF000000 | Mix(back, colour, solid)
                : (solid << 24) | colour;
        }

        HBITMAP mask = PInvoke.CreateBitmap(size, size, 1, 1, null);
        var parts = new ICONINFO { fIcon = true, hbmColor = image, hbmMask = mask };
        HICON icon = PInvoke.CreateIconIndirect(&parts);
        PInvoke.SelectObject(canvas, before);
        PInvoke.DeleteObject((HGDIOBJ)image);
        PInvoke.DeleteObject((HGDIOBJ)mask);
        PInvoke.DeleteDC(canvas);
        return icon;
    }

    private void DrawNumber(HDC canvas, Span<uint> pixels, string text)
    {
        // For Segoe UI, as a share of the size that a font is asked for: how tall digits are, and the space above them.
        const double digitHeight = 0.7, spaceAbove = 0.38;

        // The line under the number, and the space that keeps it apart. A tile says enough about the charger without one.
        int line = isPluggedIn && tile is null ? Math.Max(2, size / 8) : 0, gap = line > 0 ? Math.Max(1, size / 16) : 0;
        double room = size - line - gap, tallest = tile is null ? room : size * 0.66;
        int widest = tile is null ? size + 1 : size - size / 8;
        PInvoke.SetBkMode(canvas, BACKGROUND_MODE.TRANSPARENT);
        PInvoke.SetTextColor(canvas, new COLORREF(0xFFFFFF));

        // The biggest digits that fit.
        HFONT font = default;
        HGDIOBJ original = default;
        SIZE taken;
        int height = (int)(tallest / digitHeight) + 1;
        do
        {
            height--;
            var wanted = new LOGFONTW { lfHeight = -height, lfWeight = 600, lfQuality = FONT_QUALITY.ANTIALIASED_QUALITY, lfFaceName = "Segoe UI" };
            HFONT smaller = PInvoke.CreateFontIndirect(&wanted);
            HGDIOBJ previous = PInvoke.SelectObject(canvas, (HGDIOBJ)smaller);
            if (font.IsNull)
            {
                original = previous;
            }
            else
            {
                PInvoke.DeleteObject((HGDIOBJ)font);
            }
            font = smaller;
            fixed (char* p = text)
            {
                PInvoke.GetTextExtentPoint32W(canvas, p, text.Length, &taken);
            }
        }
        while (taken.cx > widest && height > 7);

        var place = new RECT { left = -size, right = 2 * size, top = (int)Math.Round((room - digitHeight * height) / 2 - spaceAbove * height), bottom = size };
        fixed (char* p = text)
        {
            PInvoke.DrawText(canvas, p, text.Length, &place, DRAW_TEXT_FORMAT.DT_CENTER | DRAW_TEXT_FORMAT.DT_NOCLIP | DRAW_TEXT_FORMAT.DT_SINGLELINE);
        }
        PInvoke.SelectObject(canvas, original);
        PInvoke.DeleteObject((HGDIOBJ)font);
        Fill(pixels, size / 8, size - line, size - 2 * (size / 8), line);
    }

    private bool IsCorner(int x, int y)
    {
        int fromSide = Math.Min(x, size - 1 - x), fromEnd = Math.Min(y, size - 1 - y);
        return fromSide + fromEnd < size / 8;
    }

    private static uint Mix(uint back, uint front, uint share)
    {
        uint mixed = 0;
        for (int shift = 0; shift < 24; shift += 8)
        {
            uint b = (back >> shift) & 0xFF, f = (front >> shift) & 0xFF;
            mixed |= ((b * (255 - share) + f * share) / 255) << shift;
        }
        return mixed;
    }

    private void DrawBattery(Span<uint> pixels)
    {
        int edge = Math.Max(1, size / 12), height = size * 5 / 8, top = (size - height) / 2, width = size - size / 8;
        Fill(pixels, 0, top, width, height);
        Fill(pixels, edge, top + edge, width - 2 * edge, height - 2 * edge, 0);
        Fill(pixels, width, top + height / 3, size - width, height - 2 * (height / 3));
        int inside = width - 4 * edge;
        Fill(pixels, 2 * edge, top + 2 * edge, (int)Math.Round(inside * Math.Clamp(level, 0, 100) / 100), height - 4 * edge);
    }

    private void Fill(Span<uint> pixels, int left, int top, int width, int height, uint value = 0xFFFFFF)
    {
        for (int y = top; y < top + height; y++)
        {
            pixels.Slice(y * size + left, width).Fill(value);
        }
    }
}
