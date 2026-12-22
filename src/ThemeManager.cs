using System.Windows;
using System.Windows.Media;
using Microsoft.Win32;

namespace Noxium;

public static class Palette
{
    // Each accent carries a light-theme ink and a dark-theme ink. The default "cobalt" accent
    // is Noxium's primary blue (#3551D2 light, #7087FF dark) — see docs\helium_reverse_engineering.md.
    public record Accent(string Id, string Label, string Dark, string Light);

    public static readonly Accent[] Accents =
    {
        new("cobalt", "Cobalt", "#7087FF", "#3551D2"),
        new("iris", "Iris", "#8B95FF", "#4E5BD8"),
        new("sage", "Sage", "#5FCB98", "#167C56"),
        new("rose", "Rose", "#F27CA5", "#C23A6C"),
        new("amber", "Amber", "#E5B34A", "#946400"),
        new("sky", "Sky", "#5DB8EC", "#0B6FA6"),
        new("violet", "Violet", "#AE8BF5", "#6842C9"),
    };

    public static Accent GetAccent(string id) => Accents.FirstOrDefault(a => a.Id == id) ?? Accents[0];

    // tile background colours for letter favicons (white text)
    static readonly string[] TileHex =
    {
        "#4C63D2", "#C25A2A", "#1B8060", "#B8446F", "#96690E", "#1C76A8", "#7450C2", "#4A7F3C", "#A4473A", "#3A6BA8", "#8E468C", "#0E7F7E"
    };

    public static Color Hex(string hex)
    {
        try { return (Color)ColorConverter.ConvertFromString(hex); }
        catch { return Color.FromRgb(0x35, 0x51, 0xD2); }
    }

    public static SolidColorBrush Brush(string hex)
    {
        var b = new SolidColorBrush(Hex(hex));
        b.Freeze();
        return b;
    }

    static int StableHash(string s)
    {
        unchecked
        {
            uint h = 2166136261;
            foreach (var c in s) { h ^= c; h *= 16777619; }
            return (int)(h & 0x7fffffff);
        }
    }

    public static Color TileColor(string seed)
    {
        if (string.IsNullOrEmpty(seed)) seed = "?";
        return Hex(TileHex[StableHash(seed.ToLowerInvariant()) % TileHex.Length]);
    }

    public static SolidColorBrush TileBrush(string seed)
    {
        var b = new SolidColorBrush(TileColor(seed));
        b.Freeze();
        return b;
    }
}

/// <summary>
/// Theme tokens. Light is the default and follows Helium's measured grayscale chrome:
/// white window/toolbar (#FFFFFF), #EDEDED omnibox + active tab fill, #E9E9E9 hairlines,
/// #1F1F1F ink, cobalt #3551D2 accent. Dark is a restrained neutral set.
/// </summary>
public static class ThemeManager
{
    public static bool IsDark { get; private set; }
    public static string AccentHex { get; private set; } = "#3551D2";
    public static Color AccentColor { get; private set; } = Palette.Hex("#3551D2");
    public static Color BgColor { get; private set; } = Palette.Hex("#FFFFFF");
    public static Color BgColorDark { get; private set; } = Palette.Hex("#202124");

    public static bool SystemPrefersLight()
    {
        try
        {
            var v = Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", "AppsUseLightTheme", 1);
            return v is int i && i == 1;
        }
        catch { return true; }
    }

    public static bool ResolveDark(Settings s) => s.Theme switch
    {
        "light" => false,
        "dark" => true,
        _ => !SystemPrefersLight()
    };

    public static void Apply(Settings s)
    {
        bool dark = ResolveDark(s);
        IsDark = dark;
        var acc = Palette.GetAccent(s.Accent);
        AccentHex = dark ? acc.Dark : acc.Light;
        AccentColor = Palette.Hex(AccentHex);

        var r = Application.Current.Resources;
        void B(string key, string hex)
        {
            var b = new SolidColorBrush(Palette.Hex(hex));
            b.Freeze();
            r[key] = b;
        }
        void C(string key, Color c)
        {
            var b = new SolidColorBrush(c);
            b.Freeze();
            r[key] = b;
        }

        if (dark)
        {
            BgColorDark = Palette.Hex("#202124");
            BgColor = BgColorDark;
            B("Bg", "#202124");            // window, tab strip, toolbar
            B("Sidebar", "#202124");       // sidebar / rail
            B("Panel", "#292A2D");         // cards, popups, dialogs, active sidebar row
            B("Fill", "#35363A");          // omnibox pill, active top tab
            B("FillHover", "#2E2F33");     // tab / toolbar hover
            B("PanelHover", "#2E2F33");
            B("PanelActive", "#3C4043");
            B("Border", "#3C4043");
            B("BorderStrong", "#4C4F53");
            B("Text", "#E8EAED");
            B("Muted", "#9AA0A6");
            B("Faint", "#80868B");
            B("Accent", acc.Dark);
            B("AccentHover", Lighten(Palette.Hex(acc.Dark), 0.14));
            B("AccentText", "#0B1020");
            B("Danger", "#F28B82");
            B("Good", "#81C995");
            B("Scrim", "#99000000");
            B("CardShadow", "#66000000");
            C("AccentSoft", Color.FromArgb(0xFF, 0x2C, 0x35, 0x63));
            C("AccentBorder", Palette.Hex(AccentHex));
        }
        else
        {
            BgColorDark = Palette.Hex("#202124");
            BgColor = Palette.Hex("#FFFFFF");
            B("Bg", "#FFFFFF");
            B("Sidebar", "#F7F7F8");
            B("Panel", "#FFFFFF");
            B("Fill", "#EDEDED");
            B("FillHover", "#F3F4F6");
            B("PanelHover", "#F1F3F4");
            B("PanelActive", "#E3E5E8");
            B("Border", "#E9E9E9");
            B("BorderStrong", "#DADCE0");
            B("Text", "#1F1F1F");
            B("Muted", "#5F6368");
            B("Faint", "#80868B");
            B("Accent", acc.Light);
            B("AccentHover", Darken(Palette.Hex(acc.Light), 0.12));
            B("AccentText", "#FFFFFF");
            B("Danger", "#D93025");
            B("Good", "#188038");
            B("Scrim", "#66000000");
            B("CardShadow", "#24000000");
            C("AccentSoft", Color.FromArgb(0xFF, 0xDE, 0xE1, 0xFF));
            C("AccentBorder", Palette.Hex(AccentHex));
        }
        C("TextSoft", dark ? Color.FromArgb(0x14, 255, 255, 255) : Color.FromArgb(0x0D, 0, 0, 0));
    }

    static string Lighten(Color c, double amt)
    {
        byte L(byte v) => (byte)Math.Clamp(v + (255 - v) * amt, 0, 255);
        return $"#{L(c.R):X2}{L(c.G):X2}{L(c.B):X2}";
    }

    static string Darken(Color c, double amt)
    {
        byte D(byte v) => (byte)Math.Clamp(v * (1 - amt), 0, 255);
        return $"#{D(c.R):X2}{D(c.G):X2}{D(c.B):X2}";
    }

    public static Brush Get(string key) => (Brush)Application.Current.Resources[key];

    public static string ThemeJson(Settings s)
    {
        bool dark = ResolveDark(s);
        string bg = dark ? "#202124" : "#FFFFFF";
        string sidebar = dark ? "#202124" : "#F7F7F8";
        string panel = dark ? "#292A2D" : "#FFFFFF";
        string fill = dark ? "#35363A" : "#EDEDED";
        string fillHover = dark ? "#2E2F33" : "#F3F4F6";
        string panelHover = dark ? "#2E2F33" : "#F1F3F4";
        string panelActive = dark ? "#3C4043" : "#E3E5E8";
        string border = dark ? "#3C4043" : "#E9E9E9";
        string borderStrong = dark ? "#4C4F53" : "#DADCE0";
        string text = dark ? "#E8EAED" : "#1F1F1F";
        string muted = dark ? "#9AA0A6" : "#5F6368";
        string faint = dark ? "#80868B" : "#80868B";
        string accent = dark ? Palette.GetAccent(s.Accent).Dark : Palette.GetAccent(s.Accent).Light;
        var obj = new
        {
            dark,
            bg,
            sidebar,
            panel,
            fill,
            fillHover,
            panelHover,
            panelActive,
            border,
            borderStrong,
            text,
            muted,
            faint,
            accent,
            accentText = dark ? "#0B1020" : "#FFFFFF",
            accentSoft = dark ? "#2C3563" : "#DEE1FF",
            accentHover = dark ? Lighten(Palette.Hex(Palette.GetAccent(s.Accent).Dark), 0.14) : Darken(Palette.Hex(Palette.GetAccent(s.Accent).Light), 0.12),
            danger = dark ? "#F28B82" : "#D93025",
            good = dark ? "#81C995" : "#188038"
        };
        return System.Text.Json.JsonSerializer.Serialize(obj);
    }
}
