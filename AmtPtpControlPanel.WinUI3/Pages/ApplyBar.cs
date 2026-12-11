using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace AmtPtpControlPanel.WinUI3.Pages
{
    /// <summary>
    /// Unsaved driver settings, at the right of the page header (Vellum apply_button): "n unsaved" (12, warn), Reset (a
    /// text link, 13, dim: throws the changes away) and Apply (primary, shield, 92 wide), 12 apart; shown only while
    /// something is changed. Apply asks for admin the first time only; if it doesn't go through, the reason takes the
    /// count's place until the next change.
    /// </summary>
    public sealed class ApplyBar : StackPanel
    {
        private readonly TextBlock _note = Ui.Text("", 12, "warn");
        private readonly HyperlinkButton _reset = new()
        {
            Content = Ui.Text("Reset", 13, "dim"),
            Padding = new Thickness(4, 0, 4, 0),
            VerticalAlignment = VerticalAlignment.Center,
        };
        private readonly Button _apply = Ui.Button("Apply", primary: true, icon: "shield", width: 92);
        private bool _busy;

        public ApplyBar()
        {
            Orientation = Orientation.Horizontal;
            Spacing = 12;
            Children.Add(_note);
            Children.Add(_reset);
            Children.Add(_apply);
            ToolTipService.SetToolTip(_reset, "Throw these changes away: back to what the trackpad uses now");
            ToolTipService.SetToolTip(_apply, "Writes the driver settings (asks for admin the first time only)");
            Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(_reset, "Reset");
            _reset.Click += (_, _) => DriverSettings.Reset();
            _apply.Click += async (_, _) =>
            {
                // busy: a small ring in the button where the shield was (the button keeps its look, takes no clicks)
                _busy = true;
                _apply.IsHitTestVisible = false;
                _reset.IsEnabled = false;
                var row = (StackPanel)_apply.Content;
                UIElement shield = row.Children[0];
                row.Children[0] = new ProgressRing { Width = 16, Height = 16, IsActive = true, Foreground = Ui.B("onaccent") };
                string? error = await DriverSettings.Apply();
                row.Children[0] = shield;
                _busy = false;
                _apply.IsHitTestVisible = true;
                _reset.IsEnabled = true;
                Show();
                if (error is not null)
                {
                    _note.Text = error;
                    Visibility = Visibility.Visible;
                }
            };
            DriverSettings.Changed += Show;
            Unloaded += (_, _) => DriverSettings.Changed -= Show;
            Show();
        }

        private void Show()
        {
            if (_busy)
                return;
            int n = DriverSettings.Unsaved;
            _note.Text = $"{n} unsaved";
            Visibility = n > 0 ? Visibility.Visible : Visibility.Collapsed;
        }
    }
}
