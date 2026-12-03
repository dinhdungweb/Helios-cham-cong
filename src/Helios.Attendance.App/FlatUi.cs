using System.Drawing.Drawing2D;
using System.Drawing.Text;
using Helios.Attendance.Presentation;

namespace Helios.Attendance.App;

/// <summary>Colors, fonts and drawing helpers for the flat UI.</summary>
internal static class FlatTheme
{
    public const int ControlRadius = 6;

    public static readonly Color Canvas = C(0xF4F5F7);
    public static readonly Color Surface = C(AttendancePalette.Surface);
    public static readonly Color Ink = C(0x20242D);
    public static readonly Color Muted = C(0x535C6C);
    public static readonly Color Subtle = C(0x687386);
    public static readonly Color Border = C(0xDBDFE6);
    public static readonly Color BorderStrong = C(0xC4CAD4);
    public static readonly Color Soft = C(0xF6F7F9);
    public static readonly Color Hover = C(0xEEF0F3);
    public static readonly Color Accent = C(0x8B5408);
    public static readonly Color AccentTint = C(0xFFF3D9);
    public static readonly Color Gold = C(0xF6C45D);
    public static readonly Color GoldHover = C(0xEDB447);
    public static readonly Color Sidebar = C(0x20242D);
    public static readonly Color SidebarSurface = C(0x292E39);
    public static readonly Color SidebarBorder = C(0x383F4C);
    public static readonly Color SidebarSelected = C(0x393329);
    public static readonly Color SidebarText = C(0xD9DDE6);
    public static readonly Color SidebarMuted = C(0xAAB4C4);
    public static readonly Color SidebarSuccess = C(0x87DCAC);
    public static readonly Color Success = C(AttendancePalette.Success);
    public static readonly Color SuccessTint = C(AttendancePalette.SuccessTint);
    public static readonly Color Warning = C(AttendancePalette.Warning);
    public static readonly Color WarningTint = C(AttendancePalette.WarningTint);
    public static readonly Color Danger = C(AttendancePalette.Danger);
    public static readonly Color DangerTint = C(AttendancePalette.DangerTint);
    public static readonly Color Neutral = C(AttendancePalette.Neutral);
    public static readonly Color NeutralTint = C(AttendancePalette.NeutralTint);

    /// <summary>Segoe MDL2 Assets (Windows 10+) or Segoe Fluent Icons; null hides icons.</summary>
    public static readonly string? IconFamily = FindIconFamily();

    public static Color C(int rgb) => Color.FromArgb(unchecked((int)0xFF000000) | rgb);

    public static Font? IconFont(float size) => IconFamily is null ? null : new Font(IconFamily, size, GraphicsUnit.Point);

    public static (Color Back, Color Fore) PillColors(PillKind kind) => kind switch
    {
        PillKind.Success => (SuccessTint, Success),
        PillKind.Warning => (WarningTint, Warning),
        PillKind.Danger => (DangerTint, Danger),
        PillKind.Accent => (AccentTint, Accent),
        _ => (NeutralTint, Neutral)
    };

    public static GraphicsPath Rounded(RectangleF bounds, float radius)
    {
        var path = new GraphicsPath();
        var diameter = Math.Min(radius * 2, Math.Min(bounds.Width, bounds.Height));
        if (diameter <= 0)
        {
            path.AddRectangle(bounds);
            return path;
        }

        var arc = new RectangleF(bounds.Location, new SizeF(diameter, diameter));
        path.AddArc(arc, 180, 90);
        arc.X = bounds.Right - diameter;
        path.AddArc(arc, 270, 90);
        arc.Y = bounds.Bottom - diameter;
        path.AddArc(arc, 0, 90);
        arc.X = bounds.Left;
        path.AddArc(arc, 90, 90);
        path.CloseFigure();
        return path;
    }

    public static void FillRounded(Graphics graphics, Color color, RectangleF bounds, float radius)
    {
        using var path = Rounded(bounds, radius);
        using var brush = new SolidBrush(color);
        graphics.FillPath(brush, path);
    }

    public static void DrawRounded(Graphics graphics, Color color, RectangleF bounds, float radius, float width = 1)
    {
        using var path = Rounded(bounds, radius);
        using var pen = new Pen(color, width);
        graphics.DrawPath(pen, path);
    }

    /// <summary>Draws a status pill (dot + text) at the left of <paramref name="cell"/>.</summary>
    public static void DrawPill(Graphics graphics, Rectangle cell, string text, PillKind kind, Font font, bool dot = true)
    {
        if (string.IsNullOrEmpty(text))
        {
            return;
        }

        var (back, fore) = PillColors(kind);
        var textSize = TextRenderer.MeasureText(graphics, text, font, Size.Empty, TextFormatFlags.NoPadding);
        var dotSpace = dot ? 12 : 0;
        var height = Math.Min(22, cell.Height - 6);
        var width = Math.Min(textSize.Width + dotSpace + 18, cell.Width - 8);
        var pill = new Rectangle(cell.X + 8, cell.Y + (cell.Height - height) / 2, width, height);
        var mode = graphics.SmoothingMode;
        graphics.SmoothingMode = SmoothingMode.AntiAlias;
        FillRounded(graphics, back, pill, height / 2f);
        if (dot)
        {
            using var brush = new SolidBrush(fore);
            graphics.FillEllipse(brush, pill.X + 9, pill.Y + height / 2f - 3, 6, 6);
        }

        graphics.SmoothingMode = mode;
        var textBounds = new Rectangle(pill.X + 9 + dotSpace, pill.Y, pill.Width - 18 - dotSpace + 2, pill.Height);
        TextRenderer.DrawText(graphics, text, font, textBounds, fore,
            TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.NoPadding | TextFormatFlags.EndEllipsis);
    }

    private static string? FindIconFamily()
    {
        try
        {
            using var fonts = new InstalledFontCollection();
            foreach (var name in new[] { "Segoe Fluent Icons", "Segoe MDL2 Assets" })
            {
                if (fonts.Families.Any(family => family.Name == name))
                {
                    return name;
                }
            }
        }
        catch (Exception)
        {
        }

        return null;
    }
}

internal enum PillKind { Neutral, Success, Warning, Danger, Accent }

/// <summary>Segoe MDL2 Assets code points (shared with Segoe Fluent Icons).</summary>
internal static class Glyphs
{
    public const string Home = "";
    public const string Queue = "";
    public const string Search = "";
    public const string History = "";
    public const string Devices = "";
    public const string Link = "";
    public const string Help = "";
    public const string Download = "";
    public const string Upload = "";
    public const string Edit = "";
    public const string Send = "";
    public const string Add = "";
    public const string Save = "";
    public const string Refresh = "";
    public const string Delete = "";
    public const string Folder = "";
    public const string Connect = "";
    public const string Settings = "";
    public const string Sync = "";
    public const string ChevronLeft = "";
    public const string ChevronRight = "";
    public const string Forward = "";
    public const string Error = "";
    public const string Clock = "";
}

internal enum FlatButtonKind { Secondary, Primary, Danger, Ghost }

/// <summary>Rounded flat button with an optional icon glyph.</summary>
internal sealed class FlatButton : Button
{
    private bool _hover;
    private bool _pressed;
    private Font? _iconFont;

    public FlatButton()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                 ControlStyles.ResizeRedraw | ControlStyles.SupportsTransparentBackColor, true);
        FlatStyle = FlatStyle.Flat;
        FlatAppearance.BorderSize = 0;
        BackColor = Color.Transparent;
        Cursor = Cursors.Hand;
        Height = 36;
    }

    public FlatButtonKind Kind { get; set; }

    public string? Glyph { get; set; }

    public override Size GetPreferredSize(Size proposedSize)
    {
        var text = TextRenderer.MeasureText(Text, Font, Size.Empty, TextFormatFlags.NoPadding);
        var icon = HasIcon ? 16 + (string.IsNullOrEmpty(Text) ? 0 : 8) : 0;
        var width = Padding.Left + Padding.Right + icon + text.Width + 4;
        return new Size(Math.Max(width, MinimumSize.Width), Math.Max(36, MinimumSize.Height));
    }

    protected override void OnMouseEnter(EventArgs e)
    {
        _hover = true;
        Invalidate();
        base.OnMouseEnter(e);
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        _hover = _pressed = false;
        Invalidate();
        base.OnMouseLeave(e);
    }

    protected override void OnMouseDown(MouseEventArgs mevent)
    {
        _pressed = mevent.Button == MouseButtons.Left;
        Invalidate();
        base.OnMouseDown(mevent);
    }

    protected override void OnMouseUp(MouseEventArgs mevent)
    {
        _pressed = false;
        Invalidate();
        base.OnMouseUp(mevent);
    }

    protected override void OnEnabledChanged(EventArgs e)
    {
        Cursor = Enabled ? Cursors.Hand : Cursors.Default;
        Invalidate();
        base.OnEnabledChanged(e);
    }

    protected override void OnPaint(PaintEventArgs pevent)
    {
        var g = pevent.Graphics;
        ButtonRenderer.DrawParentBackground(g, ClientRectangle, this);
        g.SmoothingMode = SmoothingMode.AntiAlias;

        var (back, fore, border) = Colors();
        var bounds = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f);
        var radius = LogicalToDeviceUnits(FlatTheme.ControlRadius);
        if (back != Color.Transparent)
        {
            FlatTheme.FillRounded(g, back, bounds, radius);
        }

        if (border != Color.Transparent)
        {
            FlatTheme.DrawRounded(g, border, bounds, radius);
        }

        if (Focused && ShowFocusCues)
        {
            FlatTheme.DrawRounded(g, FlatTheme.Accent, new RectangleF(1.5f, 1.5f, Width - 3.5f, Height - 3.5f), radius - 1, 2);
        }

        var text = TextRenderer.MeasureText(g, Text, Font, Size.Empty, TextFormatFlags.NoPadding);
        var iconWidth = HasIcon ? 16 : 0;
        var gap = HasIcon && !string.IsNullOrEmpty(Text) ? 8 : 0;
        var x = (Width - (iconWidth + gap + text.Width)) / 2;
        if (HasIcon)
        {
            _iconFont ??= FlatTheme.IconFont(10.5f);
            TextRenderer.DrawText(g, Glyph, _iconFont, new Rectangle(x, 0, iconWidth, Height), fore,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
        }

        TextRenderer.DrawText(g, Text, Font, new Rectangle(x + iconWidth + gap, 0, text.Width + 2, Height), fore,
            TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _iconFont?.Dispose();
        }

        base.Dispose(disposing);
    }

    private bool HasIcon => !string.IsNullOrEmpty(Glyph) && FlatTheme.IconFamily is not null;

    private (Color Back, Color Fore, Color Border) Colors()
    {
        if (!Enabled)
        {
            return Kind == FlatButtonKind.Ghost
                ? (Color.Transparent, FlatTheme.Subtle, Color.Transparent)
                : (FlatTheme.Soft, FlatTheme.Subtle, FlatTheme.Border);
        }

        var active = _hover || _pressed;
        return Kind switch
        {
            FlatButtonKind.Primary => (active ? FlatTheme.GoldHover : FlatTheme.Gold, FlatTheme.Ink, Color.Transparent),
            FlatButtonKind.Danger => (active ? FlatTheme.DangerTint : FlatTheme.Surface, FlatTheme.Danger,
                active ? FlatTheme.Danger : FlatTheme.BorderStrong),
            FlatButtonKind.Ghost => (active ? FlatTheme.AccentTint : Color.Transparent, ForeColor, Color.Transparent),
            _ => (active ? FlatTheme.Hover : FlatTheme.Surface, FlatTheme.Ink, FlatTheme.BorderStrong)
        };
    }
}

internal sealed class FlatInputFrame : Panel
{
    private Color _borderColor = FlatTheme.BorderStrong;

    public FlatInputFrame()
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        BackColor = FlatTheme.Surface;
    }

    public Color BorderColor
    {
        get => _borderColor;
        set
        {
            if (_borderColor != value)
            {
                _borderColor = value;
                Invalidate();
            }
        }
    }

    protected override void OnPaintBackground(PaintEventArgs e)
    {
        using var canvas = new SolidBrush(Parent?.BackColor ?? FlatTheme.Surface);
        e.Graphics.FillRectangle(canvas, e.ClipRectangle);
        if (Width <= 1 || Height <= 1)
        {
            return;
        }

        var thickness = LogicalToDeviceUnits(1);
        var inner = Rectangle.Inflate(ClientRectangle, -thickness, -thickness);
        var radius = LogicalToDeviceUnits(FlatTheme.ControlRadius);
        var graphics = e.Graphics;
        var state = graphics.Save();
        graphics.SmoothingMode = SmoothingMode.AntiAlias;
        graphics.PixelOffsetMode = PixelOffsetMode.Half;
        FlatTheme.FillRounded(graphics, BorderColor, ClientRectangle, radius);
        if (inner.Width > 0 && inner.Height > 0)
        {
            FlatTheme.FillRounded(graphics, BackColor, inner, radius - thickness);
        }
        graphics.Restore(state);
    }
}

internal sealed class ChevronButton : Control
{
    private ArrowDirection _direction;
    private bool _hovered;

    public ChevronButton(ArrowDirection direction, string accessibleName)
    {
        _direction = direction;
        AccessibleName = accessibleName;
        AccessibleRole = AccessibleRole.PushButton;
        BackColor = FlatTheme.Surface;
        Cursor = Cursors.Hand;
        TabStop = false;
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                 ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw |
                 ControlStyles.StandardClick, true);
    }

    public ArrowDirection Direction
    {
        get => _direction;
        set
        {
            _direction = value;
            Invalidate();
        }
    }

    protected override void OnMouseEnter(EventArgs e)
    {
        base.OnMouseEnter(e);
        _hovered = true;
        Invalidate();
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        base.OnMouseLeave(e);
        _hovered = false;
        Invalidate();
    }

    protected override AccessibleObject CreateAccessibilityInstance() => new ChevronAccessibleObject(this);

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.KeyCode is Keys.Space or Keys.Enter)
        {
            e.SuppressKeyPress = true;
            OnClick(EventArgs.Empty);
        }
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        if (Width <= 4 || Height <= 4)
        {
            return;
        }

        var graphics = e.Graphics;
        graphics.SmoothingMode = SmoothingMode.AntiAlias;
        var scale = DeviceDpi / 96f;
        var state = graphics.Save();
        graphics.TranslateTransform(Width / 2f, Height / 2f);
        graphics.RotateTransform(Direction switch
        {
            ArrowDirection.Up => 180,
            ArrowDirection.Left => 90,
            ArrowDirection.Right => -90,
            _ => 0
        });
        graphics.ScaleTransform(scale, scale);
        var color = !Enabled ? FlatTheme.Subtle : _hovered ? FlatTheme.Ink : FlatTheme.Muted;
        using var pen = new Pen(color, 1.6f)
        {
            StartCap = LineCap.Round,
            EndCap = LineCap.Round,
            LineJoin = LineJoin.Round
        };
        graphics.DrawLines(pen, new PointF[] { new(-4.5f, -2.25f), new(0, 2.25f), new(4.5f, -2.25f) });
        graphics.Restore(state);
    }

    private sealed class ChevronAccessibleObject(ChevronButton owner) : ControlAccessibleObject(owner)
    {
        public override string DefaultAction => "Bấm";

        public override void DoDefaultAction()
        {
            if (owner.Enabled)
            {
                owner.OnClick(EventArgs.Empty);
            }
        }
    }
}

/// <summary>Sidebar navigation item: icon, label, optional count badge.</summary>
internal sealed class NavButton : Button
{
    private bool _hover;
    private bool _selected;
    private string _badge = string.Empty;
    private Font? _iconFont;
    private Font? _badgeFont;

    public NavButton()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                 ControlStyles.ResizeRedraw | ControlStyles.SupportsTransparentBackColor, true);
        FlatStyle = FlatStyle.Flat;
        FlatAppearance.BorderSize = 0;
        BackColor = Color.Transparent;
        Cursor = Cursors.Hand;
    }

    public string? Glyph { get; set; }

    public Color BadgeColor { get; set; } = FlatTheme.Accent;

    public bool Selected
    {
        get => _selected;
        set
        {
            _selected = value;
            AccessibleDescription = value ? "Trang hiện tại" : null;
            Invalidate();
        }
    }

    public string Badge
    {
        get => _badge;
        set
        {
            _badge = value ?? string.Empty;
            Invalidate();
        }
    }

    protected override void OnMouseEnter(EventArgs e)
    {
        _hover = true;
        Invalidate();
        base.OnMouseEnter(e);
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        _hover = false;
        Invalidate();
        base.OnMouseLeave(e);
    }

    protected override void OnPaint(PaintEventArgs pevent)
    {
        var g = pevent.Graphics;
        ButtonRenderer.DrawParentBackground(g, ClientRectangle, this);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        var bounds = new RectangleF(0, 0, Width - 1, Height - 1);
        if (_selected || _hover)
        {
            FlatTheme.FillRounded(g, _selected ? FlatTheme.SidebarSelected : FlatTheme.SidebarSurface, bounds, 8);
        }

        if (Focused && ShowFocusCues)
        {
            FlatTheme.DrawRounded(g, FlatTheme.Gold, new RectangleF(1, 1, Width - 3, Height - 3), 7, 1.5f);
        }

        var fore = _selected ? FlatTheme.Gold : FlatTheme.SidebarText;
        var left = 12;
        if (!string.IsNullOrEmpty(Glyph) && FlatTheme.IconFamily is not null)
        {
            _iconFont ??= FlatTheme.IconFont(11f);
            TextRenderer.DrawText(g, Glyph, _iconFont, new Rectangle(left, 0, 18, Height), fore,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
            left += 30;
        }

        var badgeWidth = 0;
        if (_badge.Length > 0)
        {
            _badgeFont ??= new Font(Font.FontFamily, 7.5f, FontStyle.Bold);
            var size = TextRenderer.MeasureText(g, _badge, _badgeFont, Size.Empty, TextFormatFlags.NoPadding);
            badgeWidth = Math.Max(22, size.Width + 12);
            var badge = new Rectangle(Width - badgeWidth - 10, (Height - 18) / 2, badgeWidth, 18);
            FlatTheme.FillRounded(g, BadgeColor, badge, 9);
            TextRenderer.DrawText(g, _badge, _badgeFont, badge, Color.White,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
            badgeWidth += 14;
        }

        using var font = new Font(Font, _selected ? FontStyle.Bold : FontStyle.Regular);
        TextRenderer.DrawText(g, Text, font, new Rectangle(left, 0, Width - left - badgeWidth - 8, Height), fore,
            TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _iconFont?.Dispose();
            _badgeFont?.Dispose();
        }

        base.Dispose(disposing);
    }
}

/// <summary>Bordered card; when clickable, hovering highlights the border.</summary>
internal sealed class FlatCard : Panel
{
    private const int Radius = 12;
    private bool _hover;

    public FlatCard()
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        BackColor = FlatTheme.Surface;
    }

    public Color BorderColor { get; set; } = FlatTheme.Border;

    /// <summary>Makes the card and everything inside it act as one button.</summary>
    public void MakeClickable(Action onClick, string accessibleName)
    {
        AccessibleRole = AccessibleRole.PushButton;
        AccessibleName = accessibleName;
        void Hook(Control control)
        {
            control.Cursor = Cursors.Hand;
            control.Click += (_, _) => onClick();
            control.MouseEnter += (_, _) => SetHover(true);
            control.MouseLeave += (_, _) => SetHover(ClientRectangle.Contains(PointToClient(Cursor.Position)));
            foreach (Control child in control.Controls)
            {
                Hook(child);
            }
        }

        Hook(this);
    }

    protected override void OnPaintBackground(PaintEventArgs e)
    {
        if (Width <= 0 || Height <= 0)
        {
            return;
        }

        using var canvas = new SolidBrush(Parent?.BackColor ?? FlatTheme.Canvas);
        e.Graphics.FillRectangle(canvas, e.ClipRectangle);
        e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
        FlatTheme.FillRounded(e.Graphics, BackColor, ClientRectangle, LogicalToDeviceUnits(Radius));
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
        var outline = new RectangleF(0.5f, 0.5f, Width - 1, Height - 1);
        FlatTheme.DrawRounded(e.Graphics, _hover ? FlatTheme.Accent : BorderColor, outline, LogicalToDeviceUnits(Radius));
    }

    private void SetHover(bool hover)
    {
        if (_hover != hover)
        {
            _hover = hover;
            Invalidate();
        }
    }
}

/// <summary>Square tile with a centered icon glyph on a tinted background.</summary>
internal sealed class IconTile : Control
{
    private Font? _iconFont;

    public IconTile(string glyph, PillKind kind)
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                 ControlStyles.SupportsTransparentBackColor, true);
        BackColor = Color.Transparent;
        Glyph = glyph;
        Kind = kind;
        Size = new Size(36, 36);
        TabStop = false;
    }

    public string Glyph { get; }

    public PillKind Kind { get; }

    protected override void OnPaint(PaintEventArgs e)
    {
        var (back, fore) = FlatTheme.PillColors(Kind);
        e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
        FlatTheme.FillRounded(e.Graphics, back, new RectangleF(0, 0, Width - 1, Height - 1), 8);
        if (FlatTheme.IconFamily is not null)
        {
            _iconFont ??= FlatTheme.IconFont(12f);
            TextRenderer.DrawText(e.Graphics, Glyph, _iconFont, ClientRectangle, fore,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _iconFont?.Dispose();
        }

        base.Dispose(disposing);
    }
}
