using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Media;
using Windows.UI;

namespace AmtPtpControlPanel.WinUI3
{
    /// <summary>
    /// The five colour themes of the Vellum screens (vault: Screens/CuttingBoard/_doc.json, Tools/screens/gen_screens.py
    /// THEMES). Each token is one brush in Theme.xaml (Cb&lt;Token&gt;Brush); applying a theme recolours those brushes,
    /// so everything bound to them follows. Ink is the default.
    /// </summary>
    internal static class Themes
    {
        public const string Default = "ink";

        private static readonly string[] Tokens =
            { "paper", "tile", "line", "divider", "edge", "text", "dim", "loud", "accent", "onaccent", "good", "warn", "selection" };

        public static readonly Dictionary<string, Dictionary<string, string>> All = new()
        {
            ["graphite"] = T("#131416", "#242527", "#58595B", "#48494B", "#6D6E70", "#E8E9EB", "#9A9EA6", "#F06A62", "#4F70A8", "#FFFFFF", "#3FAE72", "#E0883A", "#353638"),
            ["aluminium"] = T("#E3E6EA", "#F6F7F8", "#A7A8AA", "#BEC0C2", "#818386", "#15181C", "#4E5661", "#B42318", "#1D5FA6", "#FFFFFF", "#12663A", "#984C00", "#DDDEE0"),
            ["maple"] = T("#16120E", "#28241F", "#5C5751", "#4D4842", "#726D66", "#EFE8DF", "#A69B8F", "#EC7060", "#C98A4B", "#16120E", "#8DB872", "#E0B04F", "#39342F"),
            ["paper"] = T("#EEEDEA", "#FEFEFD", "#AEAEAD", "#C6C5C4", "#898887", "#1C1B19", "#64615B", "#B3261E", "#2D5B8A", "#FFFFFF", "#23663F", "#8F4507", "#E4E4E3"),
            ["ink"] = T("#0B0B0C", "#202021", "#545455", "#464647", "#6A6A6A", "#F5F5F5", "#9A9A9C", "#FF6B5E", "#F5F5F5", "#0B0B0C", "#6FCF97", "#F2994A", "#313132"),
        };

        public static string Current { get; private set; } = Default;

        private static Dictionary<string, string> T(params string[] colors) =>
            Tokens.Zip(colors).ToDictionary(p => p.First, p => p.Second);

        /// <summary>Recolours the Cb*Brush resources. Call once at start, and again when the user picks a theme.</summary>
        public static void Apply(string name)
        {
            if (!All.TryGetValue(name, out var theme))
                theme = All[name = Default];
            Current = name;
            ResourceDictionary res = Application.Current.Resources;
            foreach (var (token, hex) in theme)
                if (res.TryGetValue(BrushKey(token), out object? b) && b is SolidColorBrush brush)
                    brush.Color = Parse(hex);
        }

        /// <summary>The theme the user picked (Settings), saved per user; Ink until one is picked.</summary>
        public static string Saved
        {
            get
            {
                using var k = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(@"Software\CuttingBoard");
                return k?.GetValue("Theme") is string s && All.ContainsKey(s) ? s : Default;
            }
            set
            {
                using var k = Microsoft.Win32.Registry.CurrentUser.CreateSubKey(@"Software\CuttingBoard");
                k.SetValue("Theme", value, Microsoft.Win32.RegistryValueKind.String);
            }
        }

        /// <summary>A brush of one token of a theme that may not be the current one (the Settings theme tiles).</summary>
        public static SolidColorBrush Brush(string theme, string token) => new(Parse(All[theme][token]));

        public static bool IsDark => Luminance(Color("paper")) < 0.5;

        public static Color Color(string token) => Parse(All[Current][token]);

        public static string BrushKey(string token) =>
            "Cb" + (token == "onaccent" ? "OnAccent" : char.ToUpperInvariant(token[0]) + token[1..]) + "Brush";

        /// <summary><paramref name="wanted"/> when it stands out on <paramref name="background"/> (contrast at least
        /// 3:1), else <paramref name="fallback"/>: Ink's white accent can't mark a finger on a white pad.</summary>
        public static Color Readable(Color wanted, Color background, Color fallback) =>
            Contrast(wanted, background) >= 3 ? wanted : fallback;

        public static double Contrast(Color a, Color b)
        {
            double la = Luminance(a), lb = Luminance(b);
            return (Math.Max(la, lb) + 0.05) / (Math.Min(la, lb) + 0.05);
        }

        public static double Luminance(Color c)
        {
            static double Ch(byte v)
            {
                double s = v / 255.0;
                return s <= 0.03928 ? s / 12.92 : Math.Pow((s + 0.055) / 1.055, 2.4);
            }
            return 0.2126 * Ch(c.R) + 0.7152 * Ch(c.G) + 0.0722 * Ch(c.B);
        }

        private static Color Parse(string hex) =>
            Windows.UI.Color.FromArgb(255, Convert.ToByte(hex[1..3], 16), Convert.ToByte(hex[3..5], 16), Convert.ToByte(hex[5..7], 16));
    }
}
