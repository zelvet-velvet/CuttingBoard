using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace CuttingBoard.Probe;

/// <summary>
/// The probe drawn like the CuttingBoard app (2026-12-15, the user: "intuitive, easy to use, as the app's design
/// rules"): the Ink theme's colours, cards with a title, setting rows 56 high with a switch, choices as pills.
/// </summary>
internal static class ProbeUi
{
    // Ink (AmtPtpControlPanel.WinUI3/Themes.cs)
    public static readonly Color Paper = Hex("#0B0B0C"), Tile = Hex("#202021"), Line = Hex("#545455"), Divider = Hex("#464647"),
        Edge = Hex("#6A6A6A"), Text = Hex("#F5F5F5"), Dim = Hex("#9A9A9C"), Loud = Hex("#FF6B5E"), Accent = Hex("#F5F5F5"),
        OnAccent = Hex("#0B0B0C"), Good = Hex("#6FCF97"), Warn = Hex("#F2994A"), Selection = Hex("#313132");

    public static readonly Font Body = new("Segoe UI", 10f), Small = new("Segoe UI", 9f), Title = new("Segoe UI Semibold", 11f),
        Head = new("Segoe UI Semibold", 20f), Mono = new("Cascadia Mono", 10f), Big = new("Segoe UI Semibold", 16f);

    private static Color Hex(string h) => ColorTranslator.FromHtml(h);

    public static GraphicsPath Rounded(RectangleF r, float rad)
    {
        var p = new GraphicsPath();
        float d = rad * 2;
        p.AddArc(r.X, r.Y, d, d, 180, 90);
        p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
        p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
        p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
        p.CloseFigure();
        return p;
    }

    public static Label Text1(string text, Font? font = null, Color? color = null) => new()
    {
        Text = text, AutoSize = true, Font = font ?? Body, ForeColor = color ?? Text, BackColor = Color.Transparent,
        Margin = new Padding(0),
    };

    /// <summary>Colours the older tests' plain controls for the dark page.</summary>
    public static void Dark(Control root)
    {
        foreach (Control c in root.Controls)
        {
            switch (c)
            {
                case Card or Toggle or Pills or HandView or PressureGraph or NumberEdit:
                    break;
                case ListBox lb:
                    lb.BackColor = Paper; lb.ForeColor = Text; lb.BorderStyle = BorderStyle.None; lb.Font = new Font("Cascadia Mono", 10f);
                    break;
                case TextBox or NumericUpDown or ComboBox:
                    c.BackColor = Selection; c.ForeColor = Text; c.Font = Body;
                    if (c is TextBox tb) tb.BorderStyle = BorderStyle.FixedSingle;
                    if (c is ComboBox cb) cb.FlatStyle = FlatStyle.Flat;
                    break;
                case Button b:
                    b.FlatStyle = FlatStyle.Flat; b.BackColor = Selection; b.ForeColor = Text; b.Font = Body;
                    b.FlatAppearance.BorderColor = Divider; b.Padding = new Padding(12, 4, 12, 4);
                    b.MinimumSize = new Size(0, 36);
                    break;
                case TrackBar t:
                    t.BackColor = t.Parent?.BackColor ?? Paper;
                    break;
                default:
                    // only controls still in Windows' default colours: the new ones set their own
                    if (c is Label or CheckBox)
                    {
                        // the older tests' 9 pt text up to the app's 10.5 pt (bold notes as a card title)
                        if (c.Font.Size < 10f)
                            c.Font = c.Font.Bold ? Title : new Font("Segoe UI", 10.5f);
                        if (c.ForeColor == SystemColors.GrayText)
                            c.ForeColor = Dim;
                        else if (c.ForeColor == SystemColors.ControlText)
                            c.ForeColor = Text;
                        if (c.BackColor == SystemColors.Control)
                            c.BackColor = Color.Transparent;
                    }
                    else if (c.BackColor == SystemColors.Control)
                        c.BackColor = c.Parent?.BackColor ?? Paper;
                    break;
            }
            Dark(c);
        }
    }
}

/// <summary>A card: the tile colour, rounded, a title at 20 / 16; its content goes in <see cref="Body"/>.</summary>
internal sealed class Card : Panel
{
    public readonly Panel Body = new() { BackColor = ProbeUi.Tile };
    private readonly string _title;

    public Card(string title)
    {
        _title = title;
        DoubleBuffered = true;
        BackColor = ProbeUi.Paper;
        Padding = new Padding(20, title.Length > 0 ? 48 : 16, 20, 16);
        Body.Dock = DockStyle.Fill;
        Controls.Add(Body);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        using GraphicsPath p = ProbeUi.Rounded(new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f), 10);
        using (var b = new SolidBrush(ProbeUi.Tile))
            g.FillPath(b, p);
        using (var pen = new Pen(ProbeUi.Divider))
            g.DrawPath(pen, p);
        if (_title.Length > 0)
            TextRenderer.DrawText(g, _title, ProbeUi.Title, new Point(18, 15), ProbeUi.Text);
    }
}

/// <summary>A switch as the app draws it: a pill, white with a dark knob when on.</summary>
internal sealed class Toggle : Control
{
    private bool _on;
    public event Action<bool>? Changed;

    public Toggle()
    {
        DoubleBuffered = true;
        SetStyle(ControlStyles.SupportsTransparentBackColor | ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint, true);
        BackColor = Color.Transparent;
        Size = new Size(40, 20);
        Cursor = Cursors.Hand;
        Margin = new Padding(0);
    }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public bool On
    {
        get => _on;
        set
        {
            if (_on == value)
                return;
            _on = value;
            Invalidate();
            Changed?.Invoke(value);
        }
    }

    protected override void OnClick(EventArgs e)
    {
        On = !On;
        base.OnClick(e);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        float h = Height - 2, w = Width - 2;
        using GraphicsPath p = ProbeUi.Rounded(new RectangleF(1, 1, w, h), h / 2);
        if (_on)
        {
            using var b = new SolidBrush(ProbeUi.Accent);
            g.FillPath(b, p);
        }
        else
        {
            using var pen = new Pen(ProbeUi.Edge, 1.5f);
            g.DrawPath(pen, p);
        }
        float k = h - 8;
        float x = _on ? 1 + w - 4 - k : 5;
        using var knob = new SolidBrush(_on ? ProbeUi.OnAccent : ProbeUi.Dim);
        g.FillEllipse(knob, x, 1 + 4, k, k);
    }
}

/// <summary>A row of choices, one picked: the app's segmented switch (each segment as wide as the longest).</summary>
internal sealed class Pills : Control
{
    private readonly string[] _items;
    private int _picked;
    private readonly int _segW;
    public event Action<int>? Picked;

    public Pills(string[] items, int picked = 0)
    {
        _items = items;
        _picked = picked;
        DoubleBuffered = true;
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint, true);
        BackColor = ProbeUi.Paper;
        int longest = 0;
        foreach (string s in items)
            longest = Math.Max(longest, TextRenderer.MeasureText(s, ProbeUi.Small).Width);
        _segW = longest + 20;
        Size = new Size(_segW * items.Length + 8, 32);
        Cursor = Cursors.Hand;
    }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public int Selected
    {
        get => _picked;
        set { _picked = value; Invalidate(); Picked?.Invoke(value); }
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        int i = (e.X - 4) / _segW;
        if (i >= 0 && i < _items.Length && i != _picked)
            Selected = i;
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        using (GraphicsPath p = ProbeUi.Rounded(new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f), (Height - 1) / 2f))
        using (var pen = new Pen(ProbeUi.Divider))
            g.DrawPath(pen, p);
        for (int i = 0; i < _items.Length; i++)
        {
            var r = new Rectangle(4 + i * _segW, 4, _segW, Height - 8);
            if (i == _picked)
            {
                using GraphicsPath p = ProbeUi.Rounded(r, r.Height / 2f);
                using var b = new SolidBrush(ProbeUi.Accent);
                g.FillPath(b, p);
            }
            TextRenderer.DrawText(g, _items[i], ProbeUi.Small, r, i == _picked ? ProbeUi.OnAccent : ProbeUi.Text,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
        }
    }
}

/// <summary>Rows in a card, as the app's settings rows: a label (and a dim line under it), the control at the right.</summary>
internal static class Rows
{
    public const int Height = 56;

    public static Panel Row(string label, string? sub, Control control)
    {
        var row = new Panel { Height = Height, Dock = DockStyle.Top, BackColor = ProbeUi.Tile };
        var name = ProbeUi.Text1(label);
        name.Location = new Point(0, sub is null ? 18 : 9);
        row.Controls.Add(name);
        if (sub is not null)
        {
            var s = ProbeUi.Text1(sub, ProbeUi.Small, ProbeUi.Dim);
            s.Location = new Point(0, 30);
            row.Controls.Add(s);
        }
        control.Anchor = AnchorStyles.Right | AnchorStyles.Top;
        row.Controls.Add(control);
        row.Layout += (_, _) => control.Location = new Point(row.Width - control.Width, (Height - control.Height) / 2);
        return row;
    }

    /// <summary>The line between rows.</summary>
    public static Control Rule() => new Panel { Height = 1, Dock = DockStyle.Top, BackColor = ProbeUi.Divider };

    /// <summary>Adds rows top to bottom (Dock Top stacks in reverse, so they are added last first), a rule between each.</summary>
    public static void Fill(Control parent, params Control[] rows)
    {
        for (int i = rows.Length - 1; i >= 0; i--)
        {
            parent.Controls.Add(rows[i]);
            if (i > 0)
                parent.Controls.Add(Rule());
        }
    }
}

/// <summary>
/// A number you can edit, as the app's (design rules, Numbers you can edit): the digits in mono as plain text, the unit
/// right after; a soft tint on hover; a click types (Enter or leaving keeps it, Esc puts it back); the wheel or the
/// arrow keys step it.
/// </summary>
internal sealed class NumberEdit : Panel
{
    private readonly TextBox _box = new() { BorderStyle = BorderStyle.None, Font = ProbeUi.Mono, ForeColor = ProbeUi.Text,
                                            BackColor = ProbeUi.Tile, TextAlign = HorizontalAlignment.Right, Width = 34 };
    private readonly Label _unit;
    private readonly int _min, _max;
    private int _value;
    public event Action<int>? Changed;

    public NumberEdit(int value, int min, int max, string unit)
    {
        _value = value;
        _min = min;
        _max = max;
        BackColor = ProbeUi.Tile;
        Padding = new Padding(6, 6, 8, 6);
        _unit = ProbeUi.Text1(unit, ProbeUi.Body, ProbeUi.Dim);
        _box.Text = value.ToString();
        _box.Location = new Point(6, 7);
        _unit.Location = new Point(_box.Right + 4, 5);
        Controls.Add(_box);
        Controls.Add(_unit);
        Size = new Size(_unit.Right + 10, 32);
        Cursor = Cursors.IBeam;
        Click += (_, _) => _box.Focus();
        _unit.Click += (_, _) => _box.Focus();
        foreach (Control c in new Control[] { this, _box, _unit })
        {
            c.MouseEnter += (_, _) => Tint(true);
            c.MouseLeave += (_, _) => Tint(_box.Focused || ClientRectangle.Contains(PointToClient(Cursor.Position)));
            c.MouseWheel += (_, e) => Set(_value + Math.Sign(e.Delta));
        }
        _box.GotFocus += (_, _) => { Tint(true); _box.SelectAll(); };
        _box.LostFocus += (_, _) => { Commit(); Tint(false); };
        _box.KeyDown += (_, e) =>
        {
            if (e.KeyCode == Keys.Enter) { Commit(); Parent?.Focus(); e.SuppressKeyPress = true; }
            else if (e.KeyCode == Keys.Escape) { _box.Text = _value.ToString(); Parent?.Focus(); e.SuppressKeyPress = true; }
            else if (e.KeyCode == Keys.Up) { Set(_value + 1); e.Handled = true; }
            else if (e.KeyCode == Keys.Down) { Set(_value - 1); e.Handled = true; }
        };
    }

    private void Tint(bool on)
    {
        Color c = on ? ProbeUi.Selection : ProbeUi.Tile;
        BackColor = c;
        _box.BackColor = c;
        Invalidate();
    }

    private void Commit()
    {
        if (int.TryParse(_box.Text.Trim(), out int v))
            Set(v);
        else
            _box.Text = _value.ToString();
    }

    private void Set(int v)
    {
        v = Math.Clamp(v, _min, _max);
        _box.Text = v.ToString();
        if (v == _value)
            return;
        _value = v;
        Changed?.Invoke(v);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        if (!_box.Focused)
            return;
        e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
        using GraphicsPath p = ProbeUi.Rounded(new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f), 6);
        using var pen = new Pen(ProbeUi.Edge);
        e.Graphics.DrawPath(pen, p);
    }
}
