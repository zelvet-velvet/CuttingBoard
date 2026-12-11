using CuttingBoard.Agent;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace AmtPtpControlPanel.WinUI3.Pages
{
    /// <summary>
    /// Number pad (Vellum Number pad): the keypad on the trackpad, what was typed under it; the settings beside it,
    /// then the pill shown on screen while it's on and where it sits.
    /// </summary>
    public sealed class NumberPadPage : PageBase
    {
        private static readonly string[][] Calculator = { new[] { "7", "8", "9", "÷" }, new[] { "4", "5", "6", "×" }, new[] { "1", "2", "3", "−" }, new[] { "0", ".", "⌫", "+" } };
        private static readonly string[][] Phone = { new[] { "1", "2", "3", "÷" }, new[] { "4", "5", "6", "×" }, new[] { "7", "8", "9", "−" }, new[] { "0", ".", "⌫", "+" } };

        private readonly Grid _keys = new();
        private readonly TextBlock _typed = Ui.Text("12.5", 16, semibold: true, font: "CbMonoFont");

        public NumberPadPage() : base("Number pad", "Type numbers on the trackpad")
        {
            // every choice goes into the shared settings file (the agent's number pad, Phase 4, reads it)
            bool phone = Settings.Get(Settings.NumberPadLayout, "789") == "123";
            ShowKeys(phone ? Phone : Calculator);
            var typed = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10, Height = 32 };
            typed.Children.Add(Ui.Text("Typed", 13, "dim"));
            typed.Children.Add(_typed);
            var clear = Ui.Button("Clear", width: 80);
            clear.Click += (_, _) => _typed.Text = "";
            var left = PadCard("Keypad", "The pointer stops while it's on", Pad(_keys), typed, clear);

            var right = Ui.Rows(Ui.SettingsCardHeight(false, 6), 16, null);
            right.Children.Add(Ui.SettingsCard(null,
                ("Number pad", null, null, Ui.Switch(Settings.GetBool(Settings.NumberPadOn, false), v => Settings.SetBool(Settings.NumberPadOn, v))),
                ("Turn on", null, null, Choice(Settings.NumberPadTurnOn, "Firm press corner", "From the tray")),
                ("Turn off", null, null, Choice(Settings.NumberPadTurnOff, "Same press", "Auto off only")),
                ("Layout", null, null, Ui.Segmented(new[] { "789", "123" }, phone ? 1 : 0, i =>
                {
                    ShowKeys(i == 0 ? Calculator : Phone);
                    Settings.Set(Settings.NumberPadLayout, i == 0 ? "789" : "123");
                })),
                ("Haptic per key", null, null, Ui.Switch(Settings.GetBool(Settings.NumberPadHaptic, true), v => Settings.SetBool(Settings.NumberPadHaptic, v))),
                ("Auto off", null, null, Choice(Settings.NumberPadAutoOff, "Never", "After 10 s idle", "After 30 s idle", "After 1 min idle"))));
            right.Children.Add(Ui.At(OnScreen(), 2));
            TwoColumns(left, right);
        }

        /// <summary>A dropdown 170 wide showing the saved choice (the default where none is saved: the first one, or the
        /// design's default for Auto off) and saving a new pick.</summary>
        private static Button Choice(string key, params string[] choices)
        {
            string fallback = key == Settings.NumberPadAutoOff ? "After 30 s idle" : choices[0];
            string saved = Settings.Get(key, fallback);
            return Ui.Dropdown(Array.IndexOf(choices, saved) >= 0 ? saved : fallback, 170, choices, v => Settings.Set(key, v));
        }

        /// <summary>4 × 4 keys, 12 from the surface's edge and 8 apart; the operators dim. A click types the key.</summary>
        private void ShowKeys(string[][] layout)
        {
            _keys.Children.Clear();
            _keys.RowDefinitions.Clear();
            _keys.ColumnDefinitions.Clear();
            _keys.Padding = new Thickness(12);
            _keys.RowSpacing = 8;
            _keys.ColumnSpacing = 8;
            for (int i = 0; i < 4; i++)
            {
                _keys.RowDefinitions.Add(new RowDefinition());
                _keys.ColumnDefinitions.Add(new ColumnDefinition());
            }
            for (int r = 0; r < 4; r++)
                for (int c = 0; c < 4; c++)
                {
                    string k = layout[r][c];
                    UIElement label = k == "⌫" ? Lucide.Icon("delete", 22, "text") : Ui.Text(k, 20, c == 3 ? "dim" : "text", semibold: true, font: "CbMonoFont");
                    ((FrameworkElement)label).HorizontalAlignment = HorizontalAlignment.Center;
                    var key = new Button
                    {
                        Content = label,
                        HorizontalAlignment = HorizontalAlignment.Stretch,
                        VerticalAlignment = VerticalAlignment.Stretch,
                        CornerRadius = new CornerRadius(8),
                        BorderThickness = new Thickness(1),
                    };
                    Ui.Paint(key, "tile", "line");
                    key.Click += (_, _) => _typed.Text = k == "⌫" ? (_typed.Text.Length > 0 ? _typed.Text[..^1] : "") : _typed.Text + k;
                    _keys.Children.Add(Ui.At(key, r, c));
                }
        }

        /// <summary>On screen: head, the pill (36 high at (20, 78)), then the Position row 126 down.</summary>
        private static Border OnScreen()
        {
            var g = new Grid();
            Ui.CardHead(g, "On screen", "While it's on, above the taskbar");
            var pill = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Padding = new Thickness(14, 0, 14, 0) };
            pill.Children.Add(Lucide.Icon("calculator", 16, "accent"));
            pill.Children.Add(Ui.Text("Number pad", 13, semibold: true));
            pill.Children.Add(Ui.Text("Firm press to stop", 12, "dim"));
            g.Children.Add(new Border
            {
                Child = pill, Height = 36, CornerRadius = new CornerRadius(18), Background = Ui.B("paper"), BorderBrush = Ui.B("line"),
                BorderThickness = new Thickness(1), HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top,
                Margin = new Thickness(20, 78, 0, 0),
            });
            var pos = Ui.SettingRow(0, true, "Position", null, Choice(Settings.NumberPadPosition, "Above the taskbar", "Top of the screen", "Hidden"));
            pos.Margin = new Thickness(0, 126, 0, 0);
            g.Children.Add(pos);
            return Ui.Card(g);
        }
    }
}
