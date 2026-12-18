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
            ["oak"] = T("#E2CDB0", "#F6ECDC", "#8A6840", "#AE8C63", "#7A5A38", "#33271E", "#624C38", "#9A2318", "#7B4B22", "#FFFFFF", "#1F5C33", "#7E3F00", "#EAD9BF"),
            ["aluminium"] = T("#E3E6EA", "#F6F7F8", "#A7A8AA", "#BEC0C2", "#818386", "#15181C", "#4E5661", "#B42318", "#1D5FA6", "#FFFFFF", "#12663A", "#984C00", "#DDDEE0"),
            ["night"] = T("#1B1518", "#2E2529", "#665A5F", "#504549", "#7E7076", "#F5E9DC", "#B3A29A", "#FF8375", "#EDB57C", "#2A1B10", "#62C67D", "#F0B44C", "#43363B"),
            ["tomato"] = T("#EEE7DD", "#FBF8F3", "#8F795F", "#B09B83", "#77624C", "#2E2826", "#65574C", "#A3123F", "#B93A2B", "#FFFFFF", "#1F6B38", "#8A4500", "#E9DFD1"),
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

        /// <summary>The theme the user picked (Settings), in the shared settings file; Ink until one is picked.</summary>
        public static string Saved
        {
            get
            {
                string s = CuttingBoard.Agent.Settings.Get(CuttingBoard.Agent.Settings.Theme, Default);
                // names from before 2026-12-18; Graphite's is Ink, the default
                s = s switch { "maple" => "night", "paper" or "board" => "tomato", "wood" => "oak", _ => s };
                return All.ContainsKey(s) ? s : Default;
            }
            set => CuttingBoard.Agent.Settings.Set(CuttingBoard.Agent.Settings.Theme, value);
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
