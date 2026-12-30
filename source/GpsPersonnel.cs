using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows.Forms;
using Windows.Media.Core;
using Windows.Media.Playback;
using Windows.Media.SpeechSynthesis;
using Timer = System.Windows.Forms.Timer;

internal sealed class Preferences
{
    public bool Enabled { get; set; }
    public bool Voice { get; set; }
    public bool Banner { get; set; }
    public int X { get; set; }
    public int Y { get; set; }
    public string Key { get; set; }
    public string VoiceId { get; set; }
    public string VoiceStyle { get; set; }
    public int PilotLimit { get; set; }
    public bool PilotTraffic { get; set; }
    public bool PilotRules { get; set; }

    public Preferences()
    {
        Enabled = Voice = Banner = true;
        X = 50;
        Y = 6;
        Key = "F1";
        VoiceStyle = "standard";
        PilotLimit = 65;
        PilotTraffic = PilotRules = true;
    }
}

internal sealed class VoiceStyle
{
    internal static readonly VoiceStyle[] Choices = {
        new VoiceStyle("standard", "Standard", 1.00, 1.00),
        new VoiceStyle("calm", "Posée", 0.87, 0.96),
        new VoiceStyle("lively", "Dynamique", 1.20, 1.06),
        new VoiceStyle("low", "Grave", 0.94, 0.80),
        new VoiceStyle("high", "Aiguë", 1.06, 1.20),
    };

    internal readonly string Id;
    internal readonly string Label;
    internal readonly double Rate;
    internal readonly double Pitch;

    private VoiceStyle(string id, string label, double rate, double pitch)
    {
        Id = id;
        Label = label;
        Rate = rate;
        Pitch = pitch;
    }

    public override string ToString() { return Label; }
}

internal sealed class VoiceChoice
{
    internal readonly VoiceInformation Info;
    internal VoiceChoice(VoiceInformation info) { Info = info; }
    public override string ToString() { return Info.DisplayName + "  ·  " + Info.Language; }
}

internal sealed class RouteState
{
    public bool active { get; set; }
    public string kind { get; set; }
    public string session { get; set; }
    public int route { get; set; }
    public int sequence { get; set; }
    public string turn { get; set; }
    public string road { get; set; }
    public string nextRoad { get; set; }
    public int meters { get; set; }
    public int seconds { get; set; }
    public double speed { get; set; }
    public bool? known { get; set; }
}

internal sealed class RouteEnvelope
{
    public RouteState navigation { get; set; }
    public PilotState pilot { get; set; }
}

internal sealed class PilotState
{
    public bool ready { get; set; }
    public bool active { get; set; }
    public string reason { get; set; }
    public string session { get; set; }
    public long command { get; set; }
    public int cap { get; set; }
    public double beat { get; set; }
}

internal static class Phrases
{
    internal static readonly Dictionary<string, string> Defaults = new Dictionary<string, string>
    {
        {"gauche", "Dans {distance} mètres, tourne à gauche."},
        {"droite", "Dans {distance} mètres, tourne à droite."},
        {"demiTour", "Dans {distance} mètres, fais demi-tour."},
        {"sortieGauche", "Dans {distance} mètres, prends la sortie à gauche."},
        {"sortieDroite", "Dans {distance} mètres, prends la sortie à droite."},
        {"gaucheMaintenant", "Tourne à gauche."},
        {"droiteMaintenant", "Tourne à droite."},
        {"demiTourMaintenant", "Fais demi-tour."},
        {"sortieGaucheMaintenant", "Prends la sortie à gauche."},
        {"sortieDroiteMaintenant", "Prends la sortie à droite."},
        {"continuer", "Suis {route} pendant environ {temps}."},
        {"continuerSansDuree", "Continue sur {route}."},
        {"rejoindre", "Rejoins le tracé GPS."},
        {"recalcul", "Itinéraire recalculé."},
        {"arrivee", "Tu es arrivé à destination."},
        {"routeInconnue", "la route actuelle"},
        {"test", "Dans 200 mètres, tourne à droite."}
    };

    internal static string Duration(int seconds)
    {
        if (seconds < 60)
            return (Math.Max(5, (int)Math.Round(seconds / 5.0) * 5)) + " secondes";
        int minutes = (int)Math.Round(seconds / 60.0);
        return minutes == 1 ? "une minute" : minutes + " minutes";
    }

    internal static string Render(Dictionary<string, string> values, string key, RouteState route, int distance)
    {
        string street = String.IsNullOrWhiteSpace(route.road) ? values["routeInconnue"] : route.road;
        string following = String.IsNullOrWhiteSpace(route.nextRoad) ? values["routeInconnue"] : route.nextRoad;
        return values[key].Replace("{distance}", distance.ToString(CultureInfo.InvariantCulture))
            .Replace("{temps}", Duration(route.seconds))
            .Replace("{route}", street)
            .Replace("{routeSuivante}", following);
    }
}

internal sealed class Announcer
{
    private string journey;
    private string lastTurn;
    private int level;
    private bool straightSpoken;
    private bool arrivalSpoken;
    private bool rejoinSpoken;
    private DateTime lastVoice = DateTime.MinValue;

    internal void Reset()
    {
        journey = lastTurn = null;
        level = 0;
        straightSpoken = arrivalSpoken = rejoinSpoken = false;
        lastVoice = DateTime.MinValue;
    }

    internal static string Direction(string kind)
    {
        switch (kind)
        {
            case "left": return "gauche";
            case "right": return "droite";
            case "uturn": return "demiTour";
            case "exitLeft": return "sortieGauche";
            case "exitRight": return "sortieDroite";
            default: return null;
        }
    }

    internal static int AdvanceDistance(RouteState route)
    {
        double warningSeconds = route.kind == "exitLeft" || route.kind == "exitRight" ? 18 : 13;
        return (int)Math.Max(200, Math.Min(500, route.speed * warningSeconds));
    }

    internal static int TurnDistance(RouteState route)
    {
        return (int)Math.Max(23, Math.Min(75, route.speed * 3.2));
    }

    internal string Next(RouteState route, DateTime now, out int distance)
    {
        distance = route.meters;
        string current = route.session + ":" + route.route;
        if (journey != current)
        {
            bool recalculated = journey != null;
            Reset();
            journey = current;
            if (recalculated)
            {
                lastVoice = now;
                return "recalcul";
            }
        }

        if (route.kind == "arrive" && !arrivalSpoken)
        {
            arrivalSpoken = true;
            lastVoice = now;
            return "arrivee";
        }
        if ((now - lastVoice).TotalSeconds < 3)
            return null;

        if (route.kind == "rejoin")
        {
            if (rejoinSpoken) return null;
            rejoinSpoken = true;
            lastVoice = now;
            return "rejoindre";
        }
        rejoinSpoken = false;

        string direction = Direction(route.kind);
        if (direction != null && route.meters <= AdvanceDistance(route))
        {
            int currentLevel = route.meters <= TurnDistance(route) ? 2 : 1;
            if (lastTurn != route.turn)
            {
                lastTurn = route.turn;
                level = 0;
            }
            if (level < currentLevel)
            {
                level = currentLevel;
                lastVoice = now;
                straightSpoken = false;
                distance = Math.Max(10, (int)Math.Round(route.meters / 10.0) * 10);
                return currentLevel == 2 ? direction + "Maintenant" : direction;
            }
        }
        else if (route.kind != "arrive" && route.meters > Math.Max(280, AdvanceDistance(route)) && !straightSpoken)
        {
            straightSpoken = true;
            lastVoice = now;
            return route.known == false ? "continuerSansDuree" : "continuer";
        }
        return null;
    }
}

internal static class GpsTheme
{
    internal static readonly Color Ink = Color.FromArgb(22, 16, 33);
    internal static readonly Color Panel = Color.FromArgb(37, 27, 51);
    internal static readonly Color Border = Color.FromArgb(77, 54, 91);
    internal static readonly Color White = Color.FromArgb(255, 247, 252);
    internal static readonly Color Muted = Color.FromArgb(205, 184, 219);
    internal static readonly Color Pink = Color.FromArgb(255, 117, 179);
    internal static readonly Color Peach = Color.FromArgb(255, 181, 131);

    internal static GraphicsPath Rounded(Rectangle bounds, int radius)
    {
        var path = new GraphicsPath();
        int d = Math.Min(radius * 2, Math.Min(bounds.Width, bounds.Height));
        if (d <= 1) { path.AddRectangle(bounds); return path; }
        path.AddArc(bounds.Left, bounds.Top, d, d, 180, 90);
        path.AddArc(bounds.Right - d, bounds.Top, d, d, 270, 90);
        path.AddArc(bounds.Right - d, bounds.Bottom - d, d, d, 0, 90);
        path.AddArc(bounds.Left, bounds.Bottom - d, d, d, 90, 90);
        path.CloseFigure();
        return path;
    }

    internal static void ClipRounded(Control control, int radius)
    {
        if (control.ClientSize.Width < 2 || control.ClientSize.Height < 2)
            return;
        using (var path = Rounded(control.ClientRectangle, radius))
        {
            Region old = control.Region;
            control.Region = new Region(path);
            if (old != null) old.Dispose();
        }
    }

    internal static void Fill(Graphics canvas, Rectangle bounds, int radius, Color fill, Color? stroke = null)
    {
        using (var path = Rounded(bounds, radius))
        using (var brush = new SolidBrush(fill))
        {
            canvas.FillPath(brush, path);
            if (stroke.HasValue)
                using (var pen = new Pen(stroke.Value)) canvas.DrawPath(pen, path);
        }
    }

    internal static void Gradient(Graphics canvas, Rectangle bounds, int radius, Color start, Color end)
    {
        if (bounds.Width < 1 || bounds.Height < 1)
            return;
        using (var path = Rounded(bounds, radius))
        using (var brush = new LinearGradientBrush(bounds, start, end, LinearGradientMode.ForwardDiagonal))
            canvas.FillPath(brush, path);
    }

    internal const TextFormatFlags Center = TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter |
        TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine;
}

internal sealed class GpsSwitch : CheckBox
{
    private bool hovered;

    internal GpsSwitch(string label)
    {
        Text = label;
        AutoSize = false;
        Size = new Size(420, 38);
        Cursor = Cursors.Hand;
        SetStyle(ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer, true);
        CheckedChanged += delegate { Invalidate(); };
        GotFocus += delegate { Invalidate(); };
        LostFocus += delegate { Invalidate(); };
        MouseEnter += delegate { hovered = true; Invalidate(); };
        MouseLeave += delegate { hovered = false; Invalidate(); };
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var canvas = e.Graphics;
        canvas.SmoothingMode = SmoothingMode.AntiAlias;
        canvas.Clear(GpsTheme.Panel);
        if (hovered || Focused)
            GpsTheme.Fill(canvas, new Rectangle(0, 1, Width - 1, Height - 2), 9,
                Color.FromArgb(51, 36, 68), Focused ? (Color?)GpsTheme.Border : null);
        TextRenderer.DrawText(canvas, Text, Font, new Rectangle(10, 0, Width - 74, Height),
            GpsTheme.White, TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine);
        var track = new Rectangle(Width - 57, 8, 44, 22);
        if (Checked)
            GpsTheme.Gradient(canvas, track, 11, GpsTheme.Pink, GpsTheme.Peach);
        else
            GpsTheme.Fill(canvas, track, 11, Color.FromArgb(68, 51, 84), GpsTheme.Border);
        using (var thumb = new SolidBrush(Checked ? GpsTheme.Ink : GpsTheme.Muted))
            canvas.FillEllipse(thumb, track.X + (Checked ? 24 : 4), track.Y + 4, 14, 14);
    }
}

internal sealed class GpsButton : Control
{
    private bool hovered;
    internal bool Selected { get; set; }
    private readonly bool accent;
    private readonly bool closeIcon;

    internal GpsButton(string label, bool prominent, bool closeIcon)
    {
        Text = label;
        accent = prominent;
        this.closeIcon = closeIcon;
        Cursor = Cursors.Hand;
        AccessibleRole = AccessibleRole.PushButton;
        TabStop = true;
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
            ControlStyles.OptimizedDoubleBuffer | ControlStyles.Opaque |
            ControlStyles.Selectable | ControlStyles.StandardClick, true);
        GotFocus += delegate { Invalidate(); };
        LostFocus += delegate { Invalidate(); };
        MouseEnter += delegate { hovered = true; Invalidate(); };
        MouseLeave += delegate { hovered = false; Invalidate(); };
        EnabledChanged += delegate { Invalidate(); };
        TextChanged += delegate { Invalidate(); };
    }

    protected override void OnSizeChanged(EventArgs e)
    {
        base.OnSizeChanged(e);
        GpsTheme.ClipRounded(this, 10);
    }

    protected override bool IsInputKey(Keys key)
    {
        Keys code = key & Keys.KeyCode;
        return code == Keys.Space || code == Keys.Enter || base.IsInputKey(key);
    }

    protected override void OnKeyUp(KeyEventArgs e)
    {
        if (e.KeyCode == Keys.Space || e.KeyCode == Keys.Enter)
        {
            OnClick(EventArgs.Empty);
            e.Handled = true;
        }
        base.OnKeyUp(e);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var canvas = e.Graphics;
        canvas.SmoothingMode = SmoothingMode.AntiAlias;
        var area = new Rectangle(1, 1, Width - 2, Height - 2);
        bool highlighted = Enabled && (accent || Selected);
        canvas.Clear(highlighted ? GpsTheme.Pink : GpsTheme.Panel);
        if (highlighted)
            GpsTheme.Gradient(canvas, ClientRectangle, 0, hovered ? GpsTheme.Peach : GpsTheme.Pink, GpsTheme.Peach);
        else
            GpsTheme.Fill(canvas, area, 9, hovered ? Color.FromArgb(60, 42, 75) : GpsTheme.Panel, GpsTheme.Border);
        if (!closeIcon && Focused && ShowFocusCues)
        {
            var inset = Rectangle.Inflate(area, -3, -3);
            using (var outline = GpsTheme.Rounded(inset, 7))
            using (var pen = new Pen(highlighted ? Color.FromArgb(130, 59, 100) : GpsTheme.Pink))
                canvas.DrawPath(pen, outline);
        }
        if (closeIcon)
        {
            float cx = Width / 2f, cy = Height / 2f;
            using (var pen = new Pen(hovered ? GpsTheme.Pink : GpsTheme.Muted, 1.65f))
            {
                pen.StartCap = pen.EndCap = LineCap.Round;
                canvas.DrawLine(pen, cx - 4.5f, cy - 4.5f, cx + 4.5f, cy + 4.5f);
                canvas.DrawLine(pen, cx + 4.5f, cy - 4.5f, cx - 4.5f, cy + 4.5f);
            }
            return;
        }
        Color textColor = !Enabled ? GpsTheme.Muted : highlighted ? GpsTheme.Ink : GpsTheme.White;
        TextRenderer.DrawText(canvas, Text, Font, area, textColor, GpsTheme.Center);
    }
}

internal sealed class GpsSlider : Control
{
    private int value;
    internal event EventHandler ValueChanged;

    internal GpsSlider()
    {
        Size = new Size(266, 28);
        TabStop = true;
        Cursor = Cursors.Hand;
        AccessibleRole = AccessibleRole.Slider;
        SetStyle(ControlStyles.UserPaint | ControlStyles.Selectable | ControlStyles.OptimizedDoubleBuffer, true);
        GotFocus += delegate { Invalidate(); };
        LostFocus += delegate { Invalidate(); };
    }

    internal int Value
    {
        get { return value; }
        set
        {
            int next = Math.Max(0, Math.Min(100, value));
            if (next == this.value) return;
            this.value = next;
            AccessibleDescription = next + " %";
            Invalidate();
            if (ValueChanged != null) ValueChanged(this, EventArgs.Empty);
        }
    }

    protected override bool IsInputKey(Keys key)
    {
        Keys code = key & Keys.KeyCode;
        return code == Keys.Left || code == Keys.Right || code == Keys.Home || code == Keys.End || base.IsInputKey(key);
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        switch (e.KeyCode)
        {
            case Keys.Left: Value -= e.Shift ? 10 : 1; break;
            case Keys.Right: Value += e.Shift ? 10 : 1; break;
            case Keys.Home: Value = 0; break;
            case Keys.End: Value = 100; break;
            default: base.OnKeyDown(e); return;
        }
        e.Handled = true;
        e.SuppressKeyPress = true;
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (e.Button != MouseButtons.Left) return;
        Focus();
        Capture = true;
        MoveThumb(e.X);
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (Capture && e.Button == MouseButtons.Left) MoveThumb(e.X);
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        if (e.Button == MouseButtons.Left) Capture = false;
    }

    private void MoveThumb(int x)
    {
        Value = (int)Math.Round((x - 9) * 100.0 / (Width - 18));
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var canvas = e.Graphics;
        canvas.SmoothingMode = SmoothingMode.AntiAlias;
        canvas.Clear(GpsTheme.Panel);
        if (Focused)
            GpsTheme.Fill(canvas, new Rectangle(0, 1, Width - 1, Height - 3), 9, GpsTheme.Panel, GpsTheme.Muted);
        var track = new Rectangle(9, Height / 2 - 3, Width - 18, 6);
        GpsTheme.Fill(canvas, track, 3, Color.FromArgb(74, 54, 91));
        int filled = (int)Math.Round(track.Width * Value / 100.0);
        if (filled > 0)
            GpsTheme.Gradient(canvas, new Rectangle(track.X, track.Y, filled, track.Height), 3, GpsTheme.Pink, GpsTheme.Peach);
        using (var brush = new SolidBrush(GpsTheme.White))
            canvas.FillEllipse(brush, track.X + filled - 6, Height / 2 - 6, 12, 12);
    }
}

internal sealed class GpsPicker : ComboBox
{
    internal GpsPicker(string label)
    {
        AccessibleName = label;
        BackColor = GpsTheme.Ink;
        ForeColor = GpsTheme.White;
        FlatStyle = FlatStyle.Flat;
        DropDownStyle = ComboBoxStyle.DropDownList;
        DrawMode = DrawMode.OwnerDrawFixed;
        ItemHeight = 24;
        MaxDropDownItems = 8;
        DropDown += delegate { Invalidate(); };
        DropDownClosed += delegate { Invalidate(); };
        GotFocus += delegate { Invalidate(); };
        LostFocus += delegate { Invalidate(); };
        SelectedIndexChanged += delegate { Invalidate(); };
    }

    protected override CreateParams CreateParams
    {
        get
        {
            var parameters = base.CreateParams;
            parameters.Style &= ~0x00800000;
            parameters.ExStyle &= ~0x00000200;
            return parameters;
        }
    }

    protected override void OnSizeChanged(EventArgs e)
    {
        base.OnSizeChanged(e);
        GpsTheme.ClipRounded(this, 8);
    }

    protected override void WndProc(ref Message message)
    {
        if (message.Msg == 0x0014)
        {
            message.Result = (IntPtr)1; // WM_ERASEBKGND: this control paints its full surface.
            return;
        }
        if (message.Msg == 0x000F && ClientSize.Width > 2 && ClientSize.Height > 2)
        {
            using (var window = Graphics.FromHwnd(Handle))
            using (var frame = BufferedGraphicsManager.Current.Allocate(window, ClientRectangle))
            {
                var canvas = frame.Graphics;
                canvas.SmoothingMode = SmoothingMode.AntiAlias;
                canvas.Clear(GpsTheme.Ink);
                GpsTheme.Fill(canvas, new Rectangle(1, 1, Width - 2, Height - 2), 7, GpsTheme.Ink,
                    Focused || DroppedDown ? GpsTheme.Pink : GpsTheme.Border);
                TextRenderer.DrawText(canvas, GetItemText(SelectedItem), Font,
                    new Rectangle(10, 0, Width - 38, Height),
                    Enabled ? GpsTheme.White : GpsTheme.Muted,
                    TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine |
                    TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis);
                var x = Width - 15;
                var y = Height / 2;
                using (var pen = new Pen(GpsTheme.Muted, 1.5f))
                {
                    pen.StartCap = pen.EndCap = LineCap.Round;
                    canvas.DrawLines(pen, new[] {
                        new Point(x - 4, y - 2), new Point(x, y + 2), new Point(x + 4, y - 2)
                    });
                }
                frame.Render();
            }
            ValidateRect(Handle, IntPtr.Zero);
            message.Result = IntPtr.Zero;
            return;
        }
        base.WndProc(ref message);
    }

    [DllImport("user32.dll")] private static extern bool ValidateRect(IntPtr window, IntPtr rectangle);

    protected override void OnDrawItem(DrawItemEventArgs e)
    {
        bool highlighted = (e.State & DrawItemState.Selected) != 0 &&
            (e.State & DrawItemState.ComboBoxEdit) == 0;
        var fill = highlighted ? Color.FromArgb(78, 44, 85) : GpsTheme.Ink;
        using (var background = new SolidBrush(fill))
            e.Graphics.FillRectangle(background, e.Bounds);
        if (e.Index < 0 || e.Index >= Items.Count)
            return;
        var bounds = Rectangle.Inflate(e.Bounds, -6, 0);
        TextRenderer.DrawText(e.Graphics, Items[e.Index].ToString(), Font, bounds,
            highlighted ? GpsTheme.Peach : GpsTheme.White,
            TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine |
            TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis);
    }
}

internal sealed class BannerWindow : Form
{
    private string icon = "↑";
    private string title = "";
    private string detail = "";
    private readonly Font iconFont = new Font("Segoe UI Symbol", 23, FontStyle.Bold);
    private readonly Font titleFont = new Font("Segoe UI", 13, FontStyle.Bold);
    private readonly Font detailFont = new Font("Segoe UI", 10, FontStyle.Regular);

    internal BannerWindow()
    {
        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        TopMost = true;
        DoubleBuffered = true;
        AccessibleName = "Indication GPS";
        Size = new Size(430, 98);
    }

    protected override void OnSizeChanged(EventArgs e)
    {
        base.OnSizeChanged(e);
        GpsTheme.ClipRounded(this, 21);
    }

    protected override bool ShowWithoutActivation { get { return true; } }

    protected override CreateParams CreateParams
    {
        get
        {
            CreateParams parameters = base.CreateParams;
            parameters.ExStyle |= 0x08000000 | 0x00000020 | 0x00000080;
            return parameters;
        }
    }

    internal void ShowMessage(Rectangle game, Preferences settings, string symbol, string heading, string subtext, Rectangle reserved)
    {
        int width = Math.Max(250, Math.Min(430, game.Width - 28));
        int pad = 14;
        int x = game.Left + pad + Math.Max(0, game.Width - width - pad * 2) * settings.X / 100;
        int y = game.Top + pad + Math.Max(0, game.Height - Height - pad * 2) * settings.Y / 100;
        var proposed = new Rectangle(x, y, width, Height);
        if (proposed.IntersectsWith(reserved))
            proposed.Y = Math.Min(game.Bottom - Height - pad, reserved.Bottom + 8);
        Bounds = proposed;
        if (icon != symbol || title != heading || detail != subtext)
        {
            icon = symbol;
            title = heading;
            detail = subtext;
            Invalidate();
        }
        if (!Visible)
            Show();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var canvas = e.Graphics;
        canvas.SmoothingMode = SmoothingMode.AntiAlias;
        canvas.Clear(GpsTheme.Ink);
        var card = new Rectangle(1, 1, Width - 3, Height - 3);
        GpsTheme.Gradient(canvas, card, 20, Color.FromArgb(57, 36, 77), GpsTheme.Ink);
        using (var outline = GpsTheme.Rounded(card, 20))
        using (var pen = new Pen(GpsTheme.Border)) canvas.DrawPath(pen, outline);
        var arrowTile = new Rectangle(14, 17, 64, 64);
        GpsTheme.Gradient(canvas, arrowTile, 16, GpsTheme.Pink, GpsTheme.Peach);
        TextRenderer.DrawText(canvas, icon, iconFont, arrowTile, GpsTheme.Ink, GpsTheme.Center);
        var noPrefix = TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis;
        var titleBounds = new Rectangle(92, detail.Length == 0 ? 17 : 13, Width - 107, detail.Length == 0 ? 64 : 48);
        TextRenderer.DrawText(canvas, title, titleFont, titleBounds, GpsTheme.White,
            noPrefix | TextFormatFlags.WordBreak | TextFormatFlags.VerticalCenter);
        TextRenderer.DrawText(canvas, detail, detailFont, new Rectangle(92, 63, Width - 107, 21),
            GpsTheme.Muted, noPrefix | TextFormatFlags.SingleLine);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) { iconFont.Dispose(); titleFont.Dispose(); detailFont.Dispose(); }
        base.Dispose(disposing);
    }
}

internal sealed class PilotBanner : Form
{
    private readonly Timer animation = new Timer { Interval = 30 };
    private readonly Stopwatch motion = new Stopwatch();
    private readonly Font heading = new Font("Segoe UI Semibold", 13);
    private readonly Font small = new Font("Segoe UI", 9);
    private int cap;

    internal PilotBanner()
    {
        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        TopMost = true;
        DoubleBuffered = true;
        AccessibleName = "Pilote auto actif";
        ClientSize = new Size(326, 90);
        GpsTheme.ClipRounded(this, 17);
        animation.Tick += delegate { Invalidate(); };
        VisibleChanged += delegate
        {
            animation.Enabled = Visible;
            if (Visible) motion.Restart();
        };
    }

    protected override bool ShowWithoutActivation { get { return true; } }

    protected override CreateParams CreateParams
    {
        get
        {
            CreateParams parameters = base.CreateParams;
            parameters.ExStyle |= 0x08000000 | 0x00000020 | 0x00000080;
            return parameters;
        }
    }

    internal void ShowActive(Rectangle game, int currentCap)
    {
        Location = new Point(game.Left + (game.Width - Width) / 2, game.Top + 16);
        cap = currentCap;
        if (!Visible) Show();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics canvas = e.Graphics;
        canvas.SmoothingMode = SmoothingMode.AntiAlias;
        canvas.Clear(GpsTheme.Ink);
        Rectangle body = new Rectangle(1, 1, Width - 3, Height - 3);
        GpsTheme.Gradient(canvas, body, 16, Color.FromArgb(62, 36, 80), GpsTheme.Ink);
        using (var outline = GpsTheme.Rounded(body, 16))
        using (var pen = new Pen(GpsTheme.Border)) canvas.DrawPath(pen, outline);
        using (var brush = new SolidBrush(GpsTheme.Pink)) canvas.FillEllipse(brush, 36, 23, 8, 8);
        TextRenderer.DrawText(canvas, "Pilote auto actif", heading, new Rectangle(51, 10, 230, 32),
            GpsTheme.White, GpsTheme.Center);
        TextRenderer.DrawText(canvas, "Consigne " + cap + " km/h", small, new Rectangle(12, 39, Width - 24, 20),
            GpsTheme.Muted, GpsTheme.Center);
        using (var pen = new Pen(GpsTheme.Border)) canvas.DrawLine(pen, 18, 60, Width - 18, 60);
        const string credit = "Developped By Ducratif";
        const TextFormatFlags flags = TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine;
        int textWidth = TextRenderer.MeasureText(credit, small, Size.Empty, flags).Width;
        Rectangle strip = new Rectangle(19, 62, Width - 38, 21);
        int left = strip.Right - (int)(motion.Elapsed.TotalSeconds * 60 % (strip.Width + textWidth));
        GraphicsState saved = canvas.Save();
        canvas.SetClip(strip);
        TextRenderer.DrawText(canvas, credit, small, new Point(left, 66), GpsTheme.Peach,
            flags | TextFormatFlags.PreserveGraphicsClipping);
        canvas.Restore(saved);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) { animation.Dispose(); heading.Dispose(); small.Dispose(); }
        base.Dispose(disposing);
    }
}

internal sealed class CreditHero : Control
{
    private static readonly Color[] Sunset =
    {
        GpsTheme.Peach, GpsTheme.Pink, Color.FromArgb(196, 163, 255), Color.FromArgb(255, 215, 161)
    };
    private static readonly float[] GradientStops = { 0f, .20f, .40f, .60f, .80f, 1f };
    private readonly Color[] frameColors = new Color[GradientStops.Length];
    private readonly Timer timer = new Timer { Interval = 40 };
    private readonly Stopwatch motion = new Stopwatch();
    private readonly Font dateFont = new Font("Segoe UI Semibold", 10);
    private readonly Font wordmark = new Font("Arial Black", 68, FontStyle.Regular, GraphicsUnit.Pixel);

    internal CreditHero()
    {
        AccessibleName = "Ducratif, développé en 2027";
        AccessibleRole = AccessibleRole.StaticText;
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
            ControlStyles.OptimizedDoubleBuffer | ControlStyles.Opaque, true);
        timer.Tick += delegate { Invalidate(); };
    }

    protected override void OnVisibleChanged(EventArgs e)
    {
        base.OnVisibleChanged(e);
        if (Disposing || IsDisposed) return;
        timer.Enabled = Visible;
        if (Visible) motion.Start();
        else motion.Stop();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics canvas = e.Graphics;
        canvas.SmoothingMode = SmoothingMode.AntiAlias;
        canvas.Clear(GpsTheme.Ink);
        Rectangle bounds = new Rectangle(1, 1, Width - 3, Height - 3);
        using (GraphicsPath card = GpsTheme.Rounded(bounds, 21))
        {
            using (var dusk = new LinearGradientBrush(bounds, Color.FromArgb(59, 33, 99),
                Color.FromArgb(29, 15, 44), 90f))
                canvas.FillPath(dusk, card);
            GraphicsState unclipped = canvas.Save();
            canvas.SetClip(card);
            DrawHorizon(canvas);
            canvas.Restore(unclipped);
            using (var outline = new Pen(Color.FromArgb(105, 65, 134)))
                canvas.DrawPath(outline, card);
        }

        using (var name = new GraphicsPath())
        {
            name.AddString("Ducratif", wordmark.FontFamily, (int)wordmark.Style, wordmark.Size,
                PointF.Empty, StringFormat.GenericTypographic);
            RectangleF lettering = name.GetBounds();
            using (var center = new Matrix())
            {
                center.Translate((Width - lettering.Width) / 2 - lettering.X,
                    (Height - lettering.Height) / 2 - lettering.Y - 12);
                name.Transform(center);
            }
            lettering = name.GetBounds();
            using (var gradient = new LinearGradientBrush(lettering, GpsTheme.Peach, GpsTheme.Peach, 0f))
            {
                double phase = motion.Elapsed.TotalSeconds % 7 / 7 * Sunset.Length;
                for (int i = 0; i < frameColors.Length; i++)
                    frameColors[i] = SunsetColor(phase + GradientStops[i] * 2.8);
                gradient.InterpolationColors = new ColorBlend { Colors = frameColors, Positions = GradientStops };
                canvas.FillPath(gradient, name);
            }
        }

        Rectangle date = new Rectangle((Width - 164) / 2, Height - 49, 164, 28);
        GpsTheme.Fill(canvas, date, 12, Color.FromArgb(47, 29, 64), Color.FromArgb(122, 76, 130));
        TextRenderer.DrawText(canvas, "Développé en 2027", dateFont, date, GpsTheme.White, GpsTheme.Center);
    }

    private static Color SunsetColor(double phase)
    {
        int step = (int)phase;
        double blend = phase - step;
        Color from = Sunset[step % Sunset.Length];
        Color to = Sunset[(step + 1) % Sunset.Length];
        return Color.FromArgb(
            (int)(from.R + (to.R - from.R) * blend),
            (int)(from.G + (to.G - from.G) * blend),
            (int)(from.B + (to.B - from.B) * blend));
    }

    private void DrawHorizon(Graphics canvas)
    {
        var sun = new Rectangle(Width / 2 - 64, 18, 128, 128);
        using (var brush = new LinearGradientBrush(sun, Color.FromArgb(83, 255, 170, 143),
            Color.FromArgb(9, 255, 118, 175), 90f))
            canvas.FillEllipse(brush, sun);
        using (var ring = new Pen(Color.FromArgb(49, 245, 163, 232)))
        {
            canvas.DrawEllipse(ring, Rectangle.Inflate(sun, 14, 14));
            canvas.DrawEllipse(ring, Rectangle.Inflate(sun, 28, 28));
        }
        using (var horizon = new Pen(Color.FromArgb(39, 237, 130, 216)))
        {
            int y = Height / 2 + 19;
            foreach (int spacing in new[] { 0, 7, 17, 31, 51, 79 })
                canvas.DrawLine(horizon, 0, y + spacing, Width, y + spacing);
            for (int x = -Width; x <= Width * 2; x += 73)
                canvas.DrawLine(horizon, Width / 2 + (x - Width / 2) / 6, y, x, Height);
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            timer.Stop();
            timer.Dispose();
            dateFont.Dispose();
            wordmark.Dispose();
        }
        base.Dispose(disposing);
    }
}

internal sealed class GpsMenu : Form
{
    private readonly string root = AppDomain.CurrentDomain.BaseDirectory;
    private readonly JavaScriptSerializer json = new JavaScriptSerializer { MaxJsonLength = 65536 };
    private readonly Timer timer = new Timer { Interval = 200 };
    private readonly BannerWindow banner = new BannerWindow();
    private readonly PilotBanner pilotBanner = new PilotBanner();
    private readonly Panel[] pages = { new Panel(), new Panel(), new Panel() };
    private readonly GpsButton[] tabs = new GpsButton[3];
    private readonly Label pilotStatus = new Label();
    private readonly Label pilotLimitValue = new Label();
    private readonly GpsSlider pilotLimit = new GpsSlider();
    private readonly GpsSwitch pilotTraffic = new GpsSwitch("Adapter la vitesse au trafic");
    private readonly GpsSwitch pilotRules = new GpsSwitch("Respecter le code de la route");
    private GpsButton pilotToggle;
    private int tabIndex;
    private PilotState pilot;
    private long pilotCommand;
    private string pilotAction;
    private DateTime pilotReplyUntil;
    private DateTime pilotSettingsDue = DateTime.MaxValue;
    private string pilotIssue;
    private readonly Announcer announcer = new Announcer();
    private readonly Label status = new Label();
    private readonly Label keyLabel = new Label();
    private readonly GpsSwitch enabled = new GpsSwitch("Activer le GPS personnel");
    private readonly GpsSwitch spoken = new GpsSwitch("Annonces vocales");
    private readonly GpsSwitch visual = new GpsSwitch("Notification à l’écran");
    private readonly GpsSlider horizontal = new GpsSlider();
    private readonly GpsSlider vertical = new GpsSlider();
    private readonly GpsPicker voicePicker = new GpsPicker("Voix Windows");
    private readonly GpsPicker stylePicker = new GpsPicker("Style de voix");
    private readonly Label horizontalValue = new Label();
    private readonly Label verticalValue = new Label();
    private readonly Font headingFont = new Font("Bahnschrift SemiCondensed", 27, FontStyle.Bold);
    private readonly Font smallFont = new Font("Segoe UI", 9);
    private readonly Font labelFont = new Font("Segoe UI Semibold", 10);
    private readonly Font contactFont = new Font("Bahnschrift SemiBold", 17, FontStyle.Regular, GraphicsUnit.Pixel);
    private readonly Dictionary<string, string> phrases = new Dictionary<string, string>(Phrases.Defaults);
    private NotifyIcon tray;
    private CancellationTokenSource speaking;
    private RouteState spokenRoute;
    private string spokenKey;
    private Preferences settings;
    private bool quitting;
    private bool shortcutRegistered;
    private string effectiveKey;
    private string speechWarning = "";
    private DateTime phraseStamp;
    private DateTime routeStamp;
    private DateTime routeFileStamp;
    private DateTime pilotStamp;
    private RouteState current;
    private IntPtr gameWindow;
    private DateTime arrivalUntil;
    private string arrivalId;
    private DateTime nextGameSearch;
    private bool gameFound;
    private bool routeReported;
    private bool openOnConnect;
    private readonly string settingsPath;
    private readonly string phrasesPath;
    private readonly string routePath;
    private readonly string pilotCommandPath;

    internal GpsMenu(bool openOnConnect)
    {
        this.openOnConnect = openOnConnect;
        settingsPath = Path.Combine(root, "gps-personnel-reglages.json");
        phrasesPath = Path.Combine(root, "phrases-gps.json");
        routePath = Path.Combine(root, "scripts", ".data", "GpsPersonnel.json");
        pilotCommandPath = Path.Combine(root, "scripts", "GpsPersonnelCommande.luau");
        settings = ReadJson<Preferences>(settingsPath) ?? new Preferences();
        settings.X = Limit(settings.X);
        settings.Y = Limit(settings.Y);
        settings.PilotLimit = Math.Max(20, Math.Min(160, settings.PilotLimit));
        Text = "GPS personnel";
        AccessibleName = Text;
        Font = new Font("Segoe UI", 10);
        BackColor = GpsTheme.Ink;
        ForeColor = GpsTheme.White;
        FormBorderStyle = FormBorderStyle.None;
        DoubleBuffered = true;
        ShowInTaskbar = openOnConnect;
        TopMost = true;
        KeyPreview = true;
        AutoScaleMode = AutoScaleMode.None;
        StartPosition = FormStartPosition.Manual;
        ClientSize = new Size(486, 622);
        GpsTheme.ClipRounded(this, 24);

        SetLabel(new Label(), "GPS personnel", new Rectangle(24, 22, 322, 55),
            headingFont, GpsTheme.White, ContentAlignment.MiddleLeft);
        SetLabel(keyLabel, "F1", new Rectangle(370, 34, 41, 28),
            labelFont, GpsTheme.White, ContentAlignment.MiddleCenter);
        var close = MakeButton("", false, new Rectangle(421, 29, 38, 38), delegate { Hide(); }, true);
        close.AccessibleName = "Fermer le menu GPS";
        close.TabStop = false;
        Controls.Add(close);
        int firstGpsControl = Controls.Count;

        enabled.Font = spoken.Font = visual.Font = labelFont;
        enabled.Location = new Point(32, 99);
        spoken.Location = new Point(32, 138);
        visual.Location = new Point(32, 177);
        Controls.AddRange(new Control[] { enabled, spoken, visual });

        AddPicker(voicePicker, "Voix Windows", 244);
        AddPicker(stylePicker, "Style de voix", 278);

        SetLabel(new Label(), "Position de la notification", new Rectangle(39, 335, 345, 24),
            labelFont, GpsTheme.White, ContentAlignment.MiddleLeft);
        AddSlider(horizontal, horizontalValue, "Horizontale", 367);
        AddSlider(vertical, verticalValue, "Verticale", 402);
        Controls.Add(MakeButton("Tester la voix", true, new Rectangle(24, 462, 124, 38),
            delegate { Speak(phrases["test"], true); }));
        Controls.Add(MakeButton("Modifier les phrases", false, new Rectangle(156, 462, 153, 38), OpenPhrases));
        Controls.Add(MakeButton("Guidage d’origine", false, new Rectangle(317, 462, 145, 38), ShowNativeSettings));
        SetLabel(status, "", new Rectangle(25, 505, 435, 33),
            smallFont, GpsTheme.Muted, ContentAlignment.MiddleLeft);
        Control[] gpsControls = Controls.Cast<Control>().Skip(firstGpsControl).ToArray();
        BuildTabs(gpsControls);
        SetLabel(new Label(), "© by Ducratif", new Rectangle(25, 591, 435, 19),
            smallFont, GpsTheme.Muted, ContentAlignment.MiddleRight);

        enabled.Checked = settings.Enabled;
        spoken.Checked = settings.Voice;
        visual.Checked = settings.Banner;
        horizontal.Value = settings.X;
        vertical.Value = settings.Y;
        UpdatePositionLabels();
        enabled.CheckedChanged += ChangeOptions;
        spoken.CheckedChanged += ChangeOptions;
        visual.CheckedChanged += ChangeOptions;
        horizontal.ValueChanged += ChangeOptions;
        vertical.ValueChanged += ChangeOptions;
        KeyDown += delegate(object sender, KeyEventArgs args)
        {
            if (args.KeyCode == Keys.Escape) { Hide(); args.Handled = true; }
        };
        FormClosing += delegate(object sender, FormClosingEventArgs args)
        {
            if (!quitting && args.CloseReason == CloseReason.UserClosing) { args.Cancel = true; Hide(); }
        };
        BuildTray();
        ReloadPhrases();
        InitializeVoice();
        Log(speechWarning == "" ? "Compagnon démarré." : "Compagnon démarré. " + speechWarning);
        timer.Tick += delegate { RefreshNavigation(); };
        timer.Start();
    }

    private static int Limit(int value) { return Math.Min(100, Math.Max(0, value)); }

    private void BuildTabs(Control[] gpsControls)
    {
        string[] titles = { "GPS vocal", "Conduite automatique", "Crédits" };
        Rectangle[] tabBounds = { new Rectangle(24, 96, 116, 35), new Rectangle(148, 96, 204, 35), new Rectangle(360, 96, 102, 35) };
        for (int i = 0; i < pages.Length; i++)
        {
            int index = i;
            tabs[i] = MakeButton(titles[i], false, tabBounds[i], delegate { SelectTab(index); });
            Controls.Add(tabs[i]);
            pages[i].Bounds = new Rectangle(0, 138, Width, 451);
            pages[i].BackColor = Color.Transparent;
            Controls.Add(pages[i]);
        }
        foreach (Control control in gpsControls)
        {
            pages[0].Controls.Add(control);
            control.Top -= 90;
        }

        Panel panel = pages[1];
        pilotToggle = MakeButton("Activer le pilote", true, new Rectangle(34, 24, 418, 48), TogglePilot);
        pilotToggle.Font = labelFont;
        pilotToggle.Enabled = false;
        panel.Controls.Add(pilotToggle);
        AddPageLabel(panel, pilotStatus, "Connexion au jeu…", new Rectangle(38, 78, 410, 43), smallFont, GpsTheme.Muted);
        AddPageLabel(panel, new Label(), "Limiteur de vitesse", new Rectangle(38, 155, 265, 26), labelFont, GpsTheme.White);
        AddPageLabel(panel, pilotLimitValue, "", new Rectangle(371, 155, 74, 26), labelFont, GpsTheme.Peach);
        pilotLimit.AccessibleName = "Limiteur de vitesse";
        pilotLimit.Bounds = new Rectangle(39, 183, 408, 28);
        pilotLimit.Value = (settings.PilotLimit - 20) * 100 / 140;
        pilotLimitValue.Text = settings.PilotLimit + " km/h";
        panel.Controls.Add(pilotLimit);
        pilotTraffic.Font = pilotRules.Font = labelFont;
        pilotTraffic.Location = new Point(32, 219);
        pilotRules.Location = new Point(32, 262);
        pilotTraffic.Checked = settings.PilotTraffic;
        pilotRules.Checked = settings.PilotRules;
        panel.Controls.AddRange(new Control[] { pilotTraffic, pilotRules });
        AddPageLabel(panel, new Label(), "Freine, accélère ou braque pour reprendre la main.", new Rectangle(38, 334, 405, 36),
            smallFont, GpsTheme.Muted);
        pilotLimit.ValueChanged += ChangePilotSettings;
        pilotTraffic.CheckedChanged += ChangePilotSettings;
        pilotRules.CheckedChanged += ChangePilotSettings;

        BuildCredits(pages[2]);
        SelectTab(0);
    }

    private void BuildCredits(Panel page)
    {
        page.Controls.Add(new CreditHero { Bounds = new Rectangle(23, 12, 439, 228) });
        AddContact(page, "Discord", "ducratifoff", 255, "Copier", delegate(object sender, EventArgs args)
        {
            var button = (GpsButton)sender;
            try
            {
                Clipboard.SetText("ducratifoff");
                button.Text = "Copié";
            }
            catch (ExternalException) { button.Text = "Réessayer"; }
        });
        AddContact(page, "YouTube", "@DucraDev", 341, "Ouvrir ↗", delegate(object sender, EventArgs args)
        {
            try
            {
                Process.Start(new ProcessStartInfo("https://www.youtube.com/@DucraDev") { UseShellExecute = true });
            }
            catch (Win32Exception) { ((GpsButton)sender).Text = "Réessayer"; }
        });
    }

    private void AddContact(Panel page, string platform, string handle, int top, string action, EventHandler onClick)
    {
        AddPageLabel(page, new Label(), platform, new Rectangle(98, top + 14, 200, 18), smallFont, GpsTheme.Muted);
        AddPageLabel(page, new Label(), handle, new Rectangle(98, top + 33, 200, 23), contactFont, GpsTheme.White);
        GpsButton button = MakeButton(action, false, new Rectangle(349, top + 21, 95, 32), onClick);
        button.AccessibleName = action + " " + platform;
        page.VisibleChanged += delegate { if (page.Visible) button.Text = action; };
        page.Controls.Add(button);
    }

    private void AddPageLabel(Panel page, Label label, string value, Rectangle bounds, Font font, Color color)
    {
        SetLabel(label, value, bounds, font, color, ContentAlignment.MiddleLeft);
        page.Controls.Add(label);
    }

    private void SelectTab(int selected)
    {
        tabIndex = selected;
        for (int i = 0; i < tabs.Length; i++)
        {
            pages[i].Visible = i == selected;
            tabs[i].Selected = i == selected;
            tabs[i].Invalidate();
        }
        Invalidate();
    }

    private void SetLabel(Label label, string value, Rectangle bounds, Font font, Color color, ContentAlignment alignment)
    {
        label.Text = value;
        label.Bounds = bounds;
        label.BackColor = Color.Transparent;
        label.ForeColor = color;
        label.Font = font;
        label.TextAlign = alignment;
        label.UseMnemonic = false;
        Controls.Add(label);
    }

    private void AddSlider(GpsSlider slider, Label value, string label, int top)
    {
        SetLabel(new Label(), label, new Rectangle(39, top, 99, 28),
            smallFont, GpsTheme.Muted, ContentAlignment.MiddleLeft);
        slider.AccessibleName = "Position " + label.ToLowerInvariant();
        slider.Location = new Point(141, top);
        Controls.Add(slider);
        SetLabel(value, "", new Rectangle(410, top, 35, 28),
            smallFont, GpsTheme.White, ContentAlignment.MiddleRight);
    }

    private void AddPicker(GpsPicker picker, string label, int top)
    {
        SetLabel(new Label(), label, new Rectangle(39, top, 108, 27),
            labelFont, GpsTheme.White, ContentAlignment.MiddleLeft);
        picker.Bounds = new Rectangle(157, top, 286, 28);
        picker.Font = smallFont;
        Controls.Add(picker);
    }

    private void UpdatePositionLabels()
    {
        horizontalValue.Text = horizontal.Value + " %";
        verticalValue.Text = vertical.Value + " %";
    }

    protected override void OnPaintBackground(PaintEventArgs e)
    {
        var canvas = e.Graphics;
        canvas.SmoothingMode = SmoothingMode.AntiAlias;
        canvas.Clear(GpsTheme.Ink);
        GpsTheme.Gradient(canvas, new Rectangle(0, 0, Width, 90), 0,
            Color.FromArgb(61, 34, 78), Color.FromArgb(42, 24, 56));
        GpsTheme.Gradient(canvas, new Rectangle(24, 82, Width - 48, 3), 1, GpsTheme.Pink, GpsTheme.Peach);
        GpsTheme.Fill(canvas, new Rectangle(370, 34, 41, 28), 8, GpsTheme.Panel, GpsTheme.Border);
        if (tabIndex == 0)
        {
            GpsTheme.Fill(canvas, new Rectangle(23, 144, Width - 47, 123), 14, GpsTheme.Panel, GpsTheme.Border);
            GpsTheme.Fill(canvas, new Rectangle(23, 282, Width - 47, 77), 14, GpsTheme.Panel, GpsTheme.Border);
            GpsTheme.Fill(canvas, new Rectangle(23, 374, Width - 47, 121), 14, GpsTheme.Panel, GpsTheme.Border);
        }
        else if (tabIndex == 1)
        {
            GpsTheme.Fill(canvas, new Rectangle(23, 146, Width - 47, 121), 14, GpsTheme.Panel, GpsTheme.Border);
            GpsTheme.Fill(canvas, new Rectangle(23, 279, Width - 47, 171), 14, GpsTheme.Panel, GpsTheme.Border);
        }
        else
        {
            PaintContact(canvas, 393, Color.FromArgb(176, 163, 255), false);
            PaintContact(canvas, 479, Color.FromArgb(255, 151, 164), true);
        }
        using (var pen = new Pen(GpsTheme.Border))
            canvas.DrawLine(pen, 25, 589, Width - 26, 589);
        using (var outline = GpsTheme.Rounded(new Rectangle(1, 1, Width - 3, Height - 3), 23))
        using (var pen = new Pen(GpsTheme.Border)) canvas.DrawPath(pen, outline);
    }

    private void PaintContact(Graphics canvas, int top, Color accent, bool video)
    {
        var card = new Rectangle(23, top, Width - 47, 74);
        GpsTheme.Fill(canvas, card, 15, GpsTheme.Panel, GpsTheme.Border);
        GpsTheme.Fill(canvas, new Rectangle(40, top + 16, 43, 42), 12,
            Color.FromArgb(57, accent), Color.FromArgb(115, accent));
        float y = top + 37;
        using (var brush = new SolidBrush(accent))
        {
            if (video)
            {
                canvas.FillPolygon(brush, new[] { new PointF(58, y - 7), new PointF(58, y + 7), new PointF(70, y) });
            }
            else
            {
                canvas.FillEllipse(brush, 52, y - 7, 20, 13);
                canvas.FillPolygon(brush, new[] { new PointF(54, y + 2), new PointF(55, y + 9), new PointF(61, y + 4) });
                using (var eye = new SolidBrush(GpsTheme.Panel))
                {
                    canvas.FillEllipse(eye, 57, y - 2, 3, 3);
                    canvas.FillEllipse(eye, 64, y - 2, 3, 3);
                }
            }
        }
    }

    private GpsButton MakeButton(string label, bool prominent, Rectangle bounds, EventHandler handler, bool closeIcon = false)
    {
        var button = new GpsButton(label, prominent, closeIcon)
        {
            Bounds = bounds, Font = smallFont, BackColor = GpsTheme.Ink
        };
        button.Click += handler;
        return button;
    }

    private T ReadJson<T>(string path) where T : class
    {
        try
        {
            using (var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            {
                if (stream.Length > 65536)
                    return null;
                using (var reader = new StreamReader(stream, Encoding.UTF8, true))
                    return json.Deserialize<T>(reader.ReadToEnd());
            }
        }
        catch (IOException) { return null; }
        catch (UnauthorizedAccessException) { return null; }
        catch (ArgumentException) { return null; }
        catch (InvalidOperationException) { return null; }
    }

    private void BuildTray()
    {
        var menu = new ContextMenuStrip();
        menu.Items.Add("Ouvrir le GPS personnel", null, delegate { ShowMenu(); });
        menu.Items.Add("Quitter le GPS personnel", null, delegate { Exit(); });
        tray = new NotifyIcon
        {
            Icon = SystemIcons.Information, Text = "GPS personnel · en attente de Vodka",
            ContextMenuStrip = menu, Visible = true
        };
        tray.DoubleClick += delegate { ShowMenu(); };
    }

    private void InitializeVoice()
    {
        stylePicker.Items.AddRange(VoiceStyle.Choices);
        stylePicker.SelectedItem = VoiceStyle.Choices.FirstOrDefault(style => style.Id == settings.VoiceStyle)
            ?? VoiceStyle.Choices[0];
        try
        {
            var voices = SpeechSynthesizer.AllVoices.Select(voice => new VoiceChoice(voice))
                .OrderBy(voice => !IsFrench(voice.Info.Language))
                .ThenBy(voice => voice.Info.DisplayName, StringComparer.CurrentCultureIgnoreCase)
                .ToArray();
            voicePicker.Items.AddRange(voices);
            voicePicker.SelectedItem = voices.FirstOrDefault(voice => voice.Info.Id == settings.VoiceId)
                ?? voices.FirstOrDefault(voice => IsFrench(voice.Info.Language))
                ?? voices.FirstOrDefault(voice => voice.Info.Id == SpeechSynthesizer.DefaultVoice.Id)
                ?? voices.FirstOrDefault();
        }
        catch (Exception e)
        {
            Log("Inventaire des voix Windows indisponible : " + e.Message);
        }
        bool available = voicePicker.SelectedIndex >= 0;
        voicePicker.Enabled = stylePicker.Enabled = available;
        if (!available)
            speechWarning = "Aucune voix de synthèse compatible disponible.";
        voicePicker.SelectedIndexChanged += ChangeVoice;
        stylePicker.SelectedIndexChanged += ChangeVoice;
    }

    private static bool IsFrench(string language)
    {
        return language.Equals("fr", StringComparison.OrdinalIgnoreCase)
            || language.StartsWith("fr-", StringComparison.OrdinalIgnoreCase);
    }

    private void ChangeVoice(object sender, EventArgs args)
    {
        var choice = voicePicker.SelectedItem as VoiceChoice;
        var style = stylePicker.SelectedItem as VoiceStyle;
        if (choice == null || style == null)
            return;

        CancelVoice();
        settings.VoiceId = choice.Info.Id;
        settings.VoiceStyle = style.Id;
        speechWarning = "";
        SaveOptions();
    }

    private void ChangeOptions(object sender, EventArgs args)
    {
        UpdatePositionLabels();
        settings.Enabled = enabled.Checked;
        settings.Voice = spoken.Checked;
        settings.Banner = visual.Checked;
        settings.X = horizontal.Value;
        settings.Y = vertical.Value;
        SaveOptions();
        if (!settings.Enabled || !settings.Voice)
        {
            CancelVoice();
            announcer.Reset();
        }
        DrawBanner();
    }

    private void ChangePilotSettings(object sender, EventArgs args)
    {
        if (sender == pilotLimit)
            settings.PilotLimit = 20 + (int)Math.Round(pilotLimit.Value * 28 / 100.0) * 5;
        settings.PilotTraffic = pilotTraffic.Checked;
        settings.PilotRules = pilotRules.Checked;
        pilotLimitValue.Text = settings.PilotLimit + " km/h";
        SaveOptions();
        if (pilot != null && pilot.active)
            pilotSettingsDue = DateTime.UtcNow.AddMilliseconds(350);
    }

    private void TogglePilot(object sender, EventArgs args)
    {
        if (!PilotFresh(DateTime.UtcNow) || pilotAction == "start" || pilotAction == "stop" || (!pilot.active && !pilot.ready))
            return;
        SendPilotCommand(pilot.active ? "stop" : "start");
        UpdatePilot(DateTime.UtcNow);
    }

    internal static string PilotCommandSource(string session, long id, string action, Preferences options, long expires)
    {
        if (String.IsNullOrEmpty(session) || !Regex.IsMatch(session, @"\A[0-9]+:[0-9.eE+\-]+\z") ||
            (action != "start" && action != "stop" && action != "settings"))
            throw new ArgumentException("Session de conduite invalide.");
        return String.Format(CultureInfo.InvariantCulture,
            "local sent = false\nvise.on_tick(function()\n" +
            "    if sent or vise.time.now() > {6} then return end\n" +
            "    sent = vise.events.emit(\"ducratif.gps.pilot\", {{session=\"{0}\",id={1},action=\"{2}\",limit={3},traffic={4},rules={5}}}) > 0\nend)\n",
            session, id, action, options.PilotLimit, options.PilotTraffic ? "true" : "false",
            options.PilotRules ? "true" : "false", expires);
    }

    private void SendPilotCommand(string action)
    {
        if (pilot == null) return;
        long id = Math.Max(Math.Max(pilotCommand, pilot.command) + 1, DateTime.UtcNow.Ticks / 1000);
        string temporary = pilotCommandPath + ".tmp";
        try
        {
            long expires = DateTimeOffset.UtcNow.ToUnixTimeSeconds() + 10;
            string source = PilotCommandSource(pilot.session, id, action, settings, expires);
            File.WriteAllText(temporary, source, new UTF8Encoding(false));
            if (File.Exists(pilotCommandPath))
                File.Replace(temporary, pilotCommandPath, null, true);
            else
                File.Move(temporary, pilotCommandPath);
            pilotCommand = id;
            pilotAction = action;
            pilotReplyUntil = DateTime.UtcNow.AddSeconds(6);
            pilotSettingsDue = DateTime.MaxValue;
            pilotIssue = null;
        }
        catch (Exception e)
        {
            if (!(e is IOException || e is UnauthorizedAccessException || e is ArgumentException))
                throw;
            pilotSettingsDue = DateTime.MaxValue;
            pilotIssue = "Commande indisponible. Vérifie le dossier scripts.";
            Log(pilotIssue + " " + e.Message);
        }
    }

    private bool PilotFresh(DateTime now)
    {
        return gameWindow != IntPtr.Zero && pilot != null && Math.Abs((now - pilotStamp).TotalSeconds) < 3.5;
    }

    private void UpdatePilot(DateTime now)
    {
        bool fresh = PilotFresh(now);
        if (pilotAction != null && fresh && pilot.command >= pilotCommand)
            pilotAction = null;
        if (pilotAction != null && now >= pilotReplyUntil)
        {
            pilotAction = null;
            pilotIssue = "VISE n’a pas confirmé la commande.";
        }
        if (fresh && pilot.active && pilotAction == null && now >= pilotSettingsDue)
            SendPilotCommand("settings");
        if (!fresh || !pilot.active)
            pilotSettingsDue = DateTime.MaxValue;

        bool active = fresh && pilot.active;
        bool pending = pilotAction == "start" || pilotAction == "stop";
        pilotToggle.Enabled = fresh && !pending && (active || pilot.ready);
        pilotToggle.Text = active ? "Désactiver le pilote" : "Activer le pilote";
        if (pilotIssue != null) pilotStatus.Text = pilotIssue;
        else if (pending) pilotStatus.Text = "Commande en cours…";
        else if (!fresh) pilotStatus.Text = "Connexion à VISE en attente.";
        else if (active) pilotStatus.Text = "Le pilote suit ton itinéraire GPS.";
        else
        {
            switch (pilot.reason)
            {
                case "manual": pilotStatus.Text = "Tu as repris la main."; break;
                case "arrived": pilotStatus.Text = "Destination atteinte."; break;
                case "removed": pilotStatus.Text = "Point GPS supprimé. Pilote arrêté."; break;
                case "changed": pilotStatus.Text = "Destination modifiée. Pilote arrêté."; break;
                case "blocked": pilotStatus.Text = "Le véhicule est bloqué. Reprends la main."; break;
                default: pilotStatus.Text = pilot.ready ? "L’itinéraire GPS est prêt." :
                    pilot.reason == "vehicle" ? "Prends le volant d’une voiture ou d’une moto." :
                    "Place un point GPS et attends le tracé."; break;
            }
        }
        Rectangle bounds;
        if (active && GameBounds(out bounds) && (GetForegroundWindow() == gameWindow || Visible))
            pilotBanner.ShowActive(bounds, pilot.cap);
        else
            pilotBanner.Hide();
    }

    private void SaveOptions()
    {
        try { File.WriteAllText(settingsPath, json.Serialize(settings), new UTF8Encoding(false)); }
        catch (IOException) { status.Text = "Enregistrement des réglages indisponible."; }
        catch (UnauthorizedAccessException) { status.Text = "Enregistrement des réglages indisponible."; }
    }

    private void ReloadPhrases()
    {
        DateTime changed = File.GetLastWriteTimeUtc(phrasesPath);
        if (changed == phraseStamp)
            return;
        var edited = ReadJson<Dictionary<string, string>>(phrasesPath);
        if (edited == null)
            return;
        foreach (var fallback in Phrases.Defaults)
        {
            string value;
            phrases[fallback.Key] = edited.TryGetValue(fallback.Key, out value) && value != null
                ? value : fallback.Value;
        }
        phraseStamp = changed;
    }

    private void OpenPhrases(object sender, EventArgs args)
    {
        if (File.Exists(phrasesPath))
            Process.Start(new ProcessStartInfo { FileName = "notepad.exe", Arguments = "\"" + phrasesPath + "\"" });
    }

    private void ShowNativeSettings(object sender, EventArgs args)
    {
        MessageBox.Show(this,
            "Pour masquer la consigne au-dessus de la mini-carte, ouvre les paramètres de GTA VI.\n\n"
            + "Interface → Navigation → Indicateurs de virage GPS → Désactivé.\n\n"
            + "Laisse « Itinéraire GPS » activé pour garder le tracé et le guidage du mod.",
            "Indications de GTA VI", MessageBoxButtons.OK, MessageBoxIcon.Information);
    }

    internal void Exit()
    {
        if (pilot != null && (pilot.active || pilotAction == "start"))
            SendPilotCommand("stop");
        quitting = true;
        timer.Stop();
        if (shortcutRegistered) UnregisterHotKey(Handle, 1);
        tray.Visible = false;
        tray.Dispose();
        CancelVoice();
        banner.Dispose();
        pilotBanner.Dispose();
        Close();
        Application.ExitThread();
    }

    private async void Speak(string message, bool test)
    {
        var voice = voicePicker.SelectedItem as VoiceChoice;
        var style = stylePicker.SelectedItem as VoiceStyle;
        if (voice == null || style == null || String.IsNullOrWhiteSpace(message))
            return;
        if (speaking != null)
        {
            if (!test) return;
            CancelVoice();
        }

        var request = new CancellationTokenSource();
        speaking = request;
        try
        {
            using (var synthesizer = new SpeechSynthesizer())
            {
                synthesizer.Voice = voice.Info;
                synthesizer.Options.SpeakingRate = style.Rate;
                synthesizer.Options.AudioPitch = style.Pitch;
                using (var wave = await synthesizer.SynthesizeTextToStreamAsync(message).AsTask(request.Token))
                    await PlayVoice(wave, request.Token);
            }
        }
        catch (OperationCanceledException) { }
        catch (Exception e)
        {
            if (!request.IsCancellationRequested)
            {
                speechWarning = "La lecture de cette voix Windows a échoué.";
                Log("Synthèse vocale : " + e.Message);
            }
        }
        finally
        {
            if (speaking == request)
            {
                speaking = null;
                spokenRoute = null;
                spokenKey = null;
            }
            request.Dispose();
        }
    }

    private static async Task PlayVoice(SpeechSynthesisStream wave, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        using (var source = MediaSource.CreateFromStream(wave, wave.ContentType))
        using (var player = new MediaPlayer())
        {
            var completed = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            player.CommandManager.IsEnabled = false;
            player.MediaEnded += delegate { completed.TrySetResult(true); };
            player.MediaFailed += delegate(MediaPlayer sender, MediaPlayerFailedEventArgs args)
            {
                completed.TrySetException(new InvalidOperationException(args.ErrorMessage));
            };
            using (token.Register(delegate { completed.TrySetCanceled(); }))
            {
                token.ThrowIfCancellationRequested();
                player.Source = source;
                player.Play();
                await completed.Task;
            }
        }
    }

    private void CancelVoice()
    {
        var previous = speaking;
        speaking = null;
        spokenRoute = null;
        spokenKey = null;
        if (previous != null) previous.Cancel();
    }

    private void RefreshNavigation()
    {
        DateTime now = DateTime.UtcNow;
        if (now >= nextGameSearch)
        {
            gameWindow = FindGame();
            nextGameSearch = now.AddSeconds(1);
            if (gameFound != (gameWindow != IntPtr.Zero))
            {
                gameFound = gameWindow != IntPtr.Zero;
                Log(gameFound ? "Fenêtre Vodka détectée." : "Fenêtre Vodka fermée.");
            }
        }
        if (openOnConnect && gameWindow != IntPtr.Zero)
        {
            openOnConnect = false;
            ShowMenu();
        }
        IntPtr foreground = GetForegroundWindow();
        bool gameFocused = gameWindow != IntPtr.Zero && foreground == gameWindow;
        bool menuFocused = Visible && foreground == Handle;
        UpdateShortcut(gameFocused || menuFocused);
        ReloadPhrases();

        DateTime changed = File.GetLastWriteTimeUtc(routePath);
        if (changed != routeFileStamp)
        {
            var update = ReadJson<RouteEnvelope>(routePath);
            if (update != null)
            {
                routeFileStamp = changed;
                if (update.navigation != null && (current == null ||
                    current.session != update.navigation.session || current.sequence != update.navigation.sequence))
                {
                    current = update.navigation;
                    routeStamp = changed;
                }
                if (update.pilot != null && (pilot == null || pilot.session != update.pilot.session || pilot.beat != update.pilot.beat))
                {
                    pilot = update.pilot;
                    pilotStamp = changed;
                }
                if (!routeReported && current != null && current.active)
                {
                    routeReported = true;
                    Log("Premier itinéraire reçu.");
                }
            }
        }
        if (!gameFocused && !menuFocused && !Visible)
            CancelVoice();
        if (spokenRoute != null && VoiceIsOutdated(now))
            CancelVoice();

        if (gameFocused && settings.Enabled && settings.Voice && Fresh(now)
            && voicePicker.SelectedIndex >= 0 && speaking == null)
        {
            int distance;
            string key = announcer.Next(current, now, out distance);
            if (key != null)
            {
                Speak(Phrases.Render(phrases, key, current, distance), false);
                spokenRoute = speaking != null ? current : null;
                spokenKey = key;
            }
        }
        UpdatePilot(now);
        DrawBanner();
        if (Visible)
        {
            string connection = gameWindow == IntPtr.Zero ? "Vodka en attente." :
                Fresh(now) ? "Itinéraire reçu." : "Choisis une destination et monte dans un véhicule.";
            status.Text = connection + (speechWarning == "" ? "" : Environment.NewLine + speechWarning);
        }
    }

    private bool Fresh(DateTime now)
    {
        return current != null && current.active && Math.Abs((now - routeStamp).TotalSeconds) < 3.5;
    }

    private bool VoiceIsOutdated(DateTime now)
    {
        if (!Fresh(now) || current.session != spokenRoute.session || current.route != spokenRoute.route)
            return true;
        switch (spokenKey)
        {
            case "rejoindre":
                return current.kind != "rejoin";
            case "continuer":
            case "continuerSansDuree":
                return current.kind == "rejoin" || current.kind == "arrive" ||
                    (Announcer.Direction(current.kind) != null && current.meters <= Announcer.TurnDistance(current));
            default:
                return Announcer.Direction(spokenRoute.kind) != null &&
                    (current.turn != spokenRoute.turn || current.kind != spokenRoute.kind);
        }
    }

    private void DrawBanner()
    {
        Rectangle bounds;
        if (!GameBounds(out bounds) || !settings.Enabled || !settings.Banner)
        {
            banner.Hide();
            return;
        }
        bool preview = Visible && tabIndex == 0;
        Rectangle reserved = pilotBanner.Visible ? pilotBanner.Bounds : Rectangle.Empty;
        if (preview)
        {
            banner.ShowMessage(bounds, settings, "↱", "Dans 200 mètres, tourne à droite", "Aperçu de la position", reserved);
            return;
        }
        if (GetForegroundWindow() != gameWindow || !Fresh(DateTime.UtcNow))
        {
            banner.Hide();
            return;
        }
        string icon = "↑";
        string key = current.known == false ? "continuerSansDuree" : "continuer";
        string detail = current.road;
        string direction = Announcer.Direction(current.kind);
        if (direction != null && current.meters <= Math.Max(320, Announcer.AdvanceDistance(current)))
        {
            key = current.meters <= Announcer.TurnDistance(current) ? direction + "Maintenant" : direction;
            icon = current.kind == "left" || current.kind == "exitLeft" ? "↰" :
                current.kind == "right" || current.kind == "exitRight" ? "↱" : "↶";
            detail = String.IsNullOrWhiteSpace(current.nextRoad) ? current.road : current.nextRoad;
        }
        if (current.kind == "rejoin")
        {
            key = "rejoindre";
            icon = "↑";
            detail = "";
        }
        if (current.kind == "arrive")
        {
            string id = current.session + ":" + current.route;
            if (id != arrivalId)
            {
                arrivalId = id;
                arrivalUntil = DateTime.UtcNow.AddSeconds(6);
            }
            if (DateTime.UtcNow > arrivalUntil) { banner.Hide(); return; }
            key = "arrivee";
            icon = "✓";
            detail = "";
        }
        int displayDistance = current.meters >= 30 ? (int)Math.Round(current.meters / 10.0) * 10 : current.meters;
        string heading = Phrases.Render(phrases, key, current, displayDistance);
        if (String.IsNullOrWhiteSpace(heading)) { banner.Hide(); return; }
        banner.ShowMessage(bounds, settings, icon, heading, detail ?? "", reserved);
    }

    private IntPtr FindGame()
    {
        foreach (var process in Process.GetProcessesByName("vodka"))
        using (process)
        {
            try
            {
                if (!String.Equals(Path.GetDirectoryName(process.MainModule.FileName),
                    root.TrimEnd(Path.DirectorySeparatorChar), StringComparison.OrdinalIgnoreCase))
                    continue;
                IntPtr selected = IntPtr.Zero;
                long largest = 0;
                EnumWindows(delegate(IntPtr window, IntPtr unused)
                {
                    uint pid;
                    GetWindowThreadProcessId(window, out pid);
                    RECT rect;
                    if (pid != process.Id || !IsWindowVisible(window) || !GetClientRect(window, out rect))
                        return true;
                    long area = (long)rect.Right * rect.Bottom;
                    if (rect.Right >= 300 && rect.Bottom >= 250 && area > largest)
                    {
                        selected = window;
                        largest = area;
                    }
                    return true;
                }, IntPtr.Zero);
                if (selected != IntPtr.Zero)
                    return selected;
            }
            catch (Win32Exception) { }
            catch (InvalidOperationException) { }
        }
        return IntPtr.Zero;
    }

    private bool GameBounds(out Rectangle bounds)
    {
        bounds = Rectangle.Empty;
        RECT area;
        POINT origin = new POINT();
        if (gameWindow == IntPtr.Zero || IsIconic(gameWindow) ||
            !GetClientRect(gameWindow, out area) || !ClientToScreen(gameWindow, ref origin))
            return false;
        bounds = new Rectangle(origin.X, origin.Y, area.Right, area.Bottom);
        return bounds.Width >= 300 && bounds.Height >= 250;
    }

    private void UpdateShortcut(bool focused)
    {
        if (!focused)
        {
            if (shortcutRegistered) UnregisterHotKey(Handle, 1);
            shortcutRegistered = false;
            return;
        }
        if (shortcutRegistered)
            return;
        Keys requested;
        if (!Enum.TryParse<Keys>(settings.Key, true, out requested) || requested < Keys.F1 || requested > Keys.F12)
            requested = Keys.F1;
        foreach (Keys key in new[] { requested, Keys.F8, Keys.F12 }.Distinct())
        {
            if (!RegisterHotKey(Handle, 1, 0x4000, (uint)key))
                continue;
            shortcutRegistered = true;
            effectiveKey = key.ToString();
            keyLabel.Text = effectiveKey;
            keyLabel.AccessibleName = effectiveKey + " pour ouvrir ou fermer";
            tray.Text = "GPS personnel · " + effectiveKey;
            if (key != requested)
                Log("Raccourci " + effectiveKey + " utilisé, " + requested + " étant déjà réservé.");
            break;
        }
    }

    private void Log(string text)
    {
        try { File.AppendAllText(Path.Combine(root, "gps-personnel.log"), text + Environment.NewLine, Encoding.UTF8); }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }

    protected override void WndProc(ref Message message)
    {
        if (message.Msg == 0x0312 && message.WParam.ToInt32() == 1)
        {
            if (Visible) Hide();
            else ShowMenu();
        }
        base.WndProc(ref message);
    }

    private void ShowMenu()
    {
        Rectangle bounds;
        if (!GameBounds(out bounds)) return;
        Location = new Point(bounds.Left + 22, bounds.Top + 85);
        Show();
        Activate();
        DrawBanner();
    }

    [StructLayout(LayoutKind.Sequential)] private struct RECT { public int Left, Top, Right, Bottom; }
    [StructLayout(LayoutKind.Sequential)] private struct POINT { public int X, Y; }
    private delegate bool EnumWindowsCallback(IntPtr window, IntPtr argument);
    [DllImport("user32.dll")] private static extern bool EnumWindows(EnumWindowsCallback callback, IntPtr argument);
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr window, out uint pid);
    [DllImport("user32.dll")] private static extern bool IsWindowVisible(IntPtr window);
    [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] private static extern bool GetClientRect(IntPtr window, out RECT area);
    [DllImport("user32.dll")] private static extern bool ClientToScreen(IntPtr window, ref POINT point);
    [DllImport("user32.dll")] private static extern bool IsIconic(IntPtr window);
    [DllImport("user32.dll")] private static extern bool RegisterHotKey(IntPtr window, int id, uint modifiers, uint key);
    [DllImport("user32.dll")] private static extern bool UnregisterHotKey(IntPtr window, int id);
}

internal static class Program
{
    [STAThread]
    private static int Main(string[] args)
    {
        if (args.Contains("--self-test"))
            return SelfTest();
        using (var gate = new System.Threading.Mutex(false, "Local\\GpsPersonnel." +
            AppDomain.CurrentDomain.BaseDirectory.ToUpperInvariant().GetHashCode().ToString("X8")))
        {
            if (!gate.WaitOne(0)) return 0;
            try
            {
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                using (var menu = new GpsMenu(args.Contains("--ouvrir-menu")))
                {
                    // Crée la fenêtre de réception du raccourci sans afficher le menu.
                    IntPtr handle = menu.Handle;
                    Application.Run();
                }
            }
            finally { gate.ReleaseMutex(); }
        }
        return 0;
    }

    private static int SelfTest()
    {
        var envelope = new JavaScriptSerializer().Deserialize<RouteEnvelope>(
            "{\"navigation\":{\"active\":true,\"session\":\"1\",\"kind\":\"right\",\"meters\":190,\"route\":1,\"turn\":\"a\",\"seconds\":15,\"road\":\"Ocean Drive\"}}");
        var route = envelope.navigation;
        var nav = new Announcer();
        int distance;
        DateTime now = DateTime.UtcNow;
        if (!route.active || nav.Next(route, now, out distance) != "droite" || distance != 190) return 1;
        if (nav.Next(route, now.AddSeconds(4), out distance) != null) return 2;
        route.meters = 19;
        if (nav.Next(route, now.AddSeconds(5), out distance) != "droiteMaintenant") return 3;
        route.kind = "arrive";
        if (nav.Next(route, now.AddSeconds(6), out distance) != "arrivee") return 4;
        if (nav.Next(route, now.AddSeconds(15), out distance) != null) return 5;
        route.route = 2;
        route.kind = "straight";
        route.meters = 600;
        if (nav.Next(route, now.AddSeconds(16), out distance) != "recalcul") return 6;
        if (nav.Next(route, now.AddSeconds(20), out distance) != "continuer") return 7;
        if (Phrases.Render(Phrases.Defaults, "continuer", route, 600) !=
            "Suis Ocean Drive pendant environ 15 secondes.") return 8;
        route.route = 3;
        route.kind = "exitRight";
        route.speed = 25;
        route.turn = "b";
        route.meters = 430;
        nav.Reset();
        if (nav.Next(route, now, out distance) != "sortieDroite" || distance != 430) return 9;
        route.meters = 68;
        if (nav.Next(route, now.AddSeconds(12), out distance) != "sortieDroiteMaintenant") return 10;
        route.kind = "rejoin";
        if (nav.Next(route, now.AddSeconds(17), out distance) != "rejoindre") return 11;
        if (nav.Next(route, now.AddSeconds(21), out distance) != null) return 12;
        route.kind = "straight";
        route.meters = 600;
        route.known = false;
        if (nav.Next(route, now.AddSeconds(22), out distance) != "continuerSansDuree") return 13;
        var defaults = new JavaScriptSerializer().Deserialize<Preferences>("{\"Enabled\":true}");
        if (defaults.PilotLimit != 65 || !defaults.PilotRules || !defaults.PilotTraffic) return 14;
        string command = GpsMenu.PilotCommandSource("1798578022:33077.533889599996", 321, "start", defaults, 1798578100);
        if (!command.Contains("action=\"start\",limit=65,traffic=true,rules=true") || !command.Contains("1798578100"))
            return 15;
        return 0;
    }
}
