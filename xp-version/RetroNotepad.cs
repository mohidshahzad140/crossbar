using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Forms;

[assembly: System.Reflection.AssemblyTitle("Retro Notepad")]
[assembly: System.Reflection.AssemblyProduct("Retro Notepad")]
[assembly: System.Reflection.AssemblyVersion("1.0.0.0")]

static class Native
{
    [StructLayout(LayoutKind.Sequential)]
    public struct ScrollInfo { public int Size, Mask, Min, Max, Page, Pos, TrackPos; }
    [StructLayout(LayoutKind.Sequential)]
    public struct MinMaxInfo { public Point Reserved, MaxSize, MaxPosition, MinTrack, MaxTrack; }

    [DllImport("user32.dll")] public static extern IntPtr SendMessage(IntPtr h, int msg, IntPtr w, IntPtr l);
    [DllImport("user32.dll")] public static extern bool GetScrollInfo(IntPtr h, int bar, ref ScrollInfo si);
    [DllImport("dwmapi.dll")] public static extern int DwmSetWindowAttribute(IntPtr h, int attr, ref int value, int size);
}

static class Xp
{
    public static readonly Color Face = Color.FromArgb(0xEC, 0xE9, 0xD8);
    public static readonly Color Shadow = Color.FromArgb(0xAC, 0xA8, 0x99);
    public static readonly Color Highlight = Color.FromArgb(0x31, 0x6A, 0xC5);
    public static readonly Font Ui = new Font("Tahoma", 8.25f);
    public static readonly Font Title = new Font("Trebuchet MS", 10f, FontStyle.Bold);
    static readonly float scale = GetScale();

    static float GetScale() { using (var g = Graphics.FromHwnd(IntPtr.Zero)) return g.DpiX / 96f; }
    public static int S(int px) { return (int)Math.Round(px * scale); }
    public static Color Hex(int rgb) { return Color.FromArgb(255, Color.FromArgb(rgb)); }

    public static GraphicsPath Round(Rectangle r, int radius)
    {
        int d = radius * 2;
        var p = new GraphicsPath();
        p.AddArc(r.X, r.Y, d, d, 180, 90);
        p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
        p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
        p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
        p.CloseFigure();
        return p;
    }

    public static void Gradient(Graphics g, Rectangle r, float angle, float[] stops, params int[] colors)
    {
        if (r.Width <= 0 || r.Height <= 0) return;
        using (var b = new LinearGradientBrush(r, Color.Black, Color.Black, angle))
        {
            b.InterpolationColors = new ColorBlend { Positions = stops, Colors = colors.Select(Hex).ToArray() };
            g.FillRectangle(b, r);
        }
    }

    public static void Button(Graphics g, Rectangle r, int radius, int top, int bottom, int border)
    {
        g.SmoothingMode = SmoothingMode.AntiAlias;
        r.Width--; r.Height--;
        using (var p = Round(r, radius))
        using (var b = new LinearGradientBrush(new Rectangle(r.X, r.Y - 1, r.Width + 1, r.Height + 2), Hex(top), Hex(bottom), 60f))
        using (var pen = new Pen(Hex(border)))
        {
            g.FillPath(b, p);
            g.DrawPath(pen, p);
        }
    }
}

/// Window with a hand-drawn Luna frame. Resizing, snapping and the system menu stay native.
class XpForm : Form
{
    protected static readonly int Edge = Xp.S(4), Caption = Xp.S(30), Btn = Xp.S(21);
    readonly bool sizable;
    readonly Bitmap icon;
    bool active = true;
    int hot = -1, down = -1; // 0 close, 1 maximize, 2 minimize

    public XpForm(bool sizable)
    {
        this.sizable = sizable;
        AutoScaleMode = AutoScaleMode.None;
        FormBorderStyle = FormBorderStyle.None;
        DoubleBuffered = true;
        ResizeRedraw = true;
        BackColor = Xp.Face;
        Font = Xp.Ui;
        Padding = new Padding(Edge, Caption, Edge, Edge);
        Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
        icon = Icon.ToBitmap();
        ShowInTaskbar = sizable;
    }

    protected override CreateParams CreateParams
    {
        get
        {
            var cp = base.CreateParams;
            cp.Style |= 0x80000;                                // WS_SYSMENU
            if (sizable) cp.Style |= 0x40000 | 0x20000 | 0x10000; // thick frame, minimize, maximize
            return cp;
        }
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        int square = 1;
        Native.DwmSetWindowAttribute(Handle, 33, ref square, 4); // no Windows 11 rounding; ignored elsewhere
        ShapeCorners();
    }

    protected override void OnResize(EventArgs e) { base.OnResize(e); ShapeCorners(); }

    void ShapeCorners()
    {
        if (WindowState == FormWindowState.Minimized) return;
        Region old = Region;
        if (WindowState == FormWindowState.Maximized) Region = null;
        else
        {
            var r = new Region(new Rectangle(0, 0, Width, Height));
            int[] inset = { 5, 3, 2, 1, 1 };
            for (int y = 0; y < inset.Length; y++)
            {
                int w = Xp.S(inset[y]), t = Xp.S(y), h = Xp.S(y + 1) - t;
                r.Exclude(new Rectangle(0, t, w, h));
                r.Exclude(new Rectangle(Width - w, t, w, h));
            }
            Region = r;
        }
        if (old != null) old.Dispose();
    }

    Rectangle ButtonRect(int i)
    {
        return new Rectangle(Width - Xp.S(6) - Btn - i * (Btn + Xp.S(2)), Xp.S(5), Btn, Btn);
    }

    int ButtonAt(Point p)
    {
        for (int i = 0; i < (sizable ? 3 : 1); i++) if (ButtonRect(i).Contains(p)) return i;
        return -1;
    }

    protected override void WndProc(ref Message m)
    {
        switch (m.Msg)
        {
            case 0x83: m.Result = IntPtr.Zero; return;       // WM_NCCALCSIZE: client area is the whole window
            case 0x85: return;                               // WM_NCPAINT
            case 0x86:                                       // WM_NCACTIVATE: -1 stops the native frame drawing
                active = m.WParam != IntPtr.Zero;
                m.LParam = new IntPtr(-1);
                base.WndProc(ref m);
                Invalidate();
                return;
            case 0x24:                                       // WM_GETMINMAXINFO: do not cover the taskbar
                base.WndProc(ref m);
                var mm = (Native.MinMaxInfo)Marshal.PtrToStructure(m.LParam, typeof(Native.MinMaxInfo));
                var s = Screen.FromHandle(m.HWnd);
                mm.MaxPosition = new Point(s.WorkingArea.X - s.Bounds.X, s.WorkingArea.Y - s.Bounds.Y);
                mm.MaxSize = new Point(s.WorkingArea.Size);
                Marshal.StructureToPtr(mm, m.LParam, false);
                return;
            case 0x84:                                       // WM_NCHITTEST
                long l = m.LParam.ToInt64();
                m.Result = new IntPtr(HitTest(PointToClient(new Point((short)l, (short)(l >> 16)))));
                return;
        }
        base.WndProc(ref m);
    }

    int HitTest(Point p)
    {
        if (ButtonAt(p) >= 0) return 1;
        if (sizable && WindowState == FormWindowState.Normal)
        {
            int c = Edge * 3;
            bool l = p.X < Edge, r = p.X >= Width - Edge, t = p.Y < Edge, b = p.Y >= Height - Edge;
            if (l || r || t || b)
            {
                l = p.X < c; r = p.X >= Width - c; t = p.Y < c; b = p.Y >= Height - c;
                if (t) return l ? 13 : r ? 14 : 12;
                if (b) return l ? 16 : r ? 17 : 15;
                return l ? 10 : 11;
            }
        }
        if (p.Y >= Caption) return 1;
        return sizable && p.X < Xp.S(26) ? 3 : 2; // icon opens the system menu, the rest drags
    }

    protected override void OnMouseMove(MouseEventArgs e) { base.OnMouseMove(e); SetHot(ButtonAt(e.Location)); }
    protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); SetHot(-1); }
    void SetHot(int i) { if (hot != i) { hot = i; Invalidate(); } }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (e.Button == MouseButtons.Left) { down = ButtonAt(e.Location); Invalidate(); }
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        int hit = down == ButtonAt(e.Location) ? down : -1;
        down = -1;
        Invalidate();
        if (hit == 0) Close();
        if (hit == 1) WindowState = WindowState == FormWindowState.Maximized ? FormWindowState.Normal : FormWindowState.Maximized;
        if (hit == 2) WindowState = FormWindowState.Minimized;
    }

    protected override void OnTextChanged(EventArgs e) { base.OnTextChanged(e); Invalidate(); }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        var g = e.Graphics;
        int[] frame = active ? new[] { 0x0019CF, 0x0831D9, 0x166AEE, 0x0855DD } : new[] { 0x5B68C5, 0x6A7ED6, 0x8DA9EB, 0x7F98E0 };
        for (int i = 0; i < Edge; i++)
            using (var pen = new Pen(Xp.Hex(frame[Math.Min(3, i * 4 / Edge)])))
                g.DrawRectangle(pen, i, i, Width - 1 - 2 * i, Height - 1 - 2 * i);

        var bar = new Rectangle(0, 0, Width, Caption);
        if (active)
            Xp.Gradient(g, bar, 90, new[] { 0, .08f, .4f, .88f, .94f, 1 }, 0x0997FF, 0x0053EE, 0x0050EE, 0x0066FF, 0x005BFF, 0x003DD7);
        else
            Xp.Gradient(g, bar, 90, new[] { 0, .08f, .4f, .88f, .94f, 1 }, 0x9DB9EB, 0x7F9FE3, 0x7A96DF, 0x8AA6E8, 0x86A2E6, 0x7B93DC);

        int x = Xp.S(8);
        if (sizable)
        {
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.DrawImage(icon, new Rectangle(Xp.S(7), Xp.S(7), Xp.S(16), Xp.S(16)));
            x = Xp.S(27);
        }
        var text = new Rectangle(x, 0, ButtonRect(sizable ? 2 : 0).X - x - Xp.S(4), Caption);
        var flags = TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding;
        if (active)
            TextRenderer.DrawText(g, Text, Xp.Title, new Rectangle(text.X + 1, text.Y + 1, text.Width, text.Height), Xp.Hex(0x0F1089), flags);
        TextRenderer.DrawText(g, Text, Xp.Title, text, active ? Color.White : Xp.Hex(0xD8E4F8), flags);

        for (int i = 0; i < (sizable ? 3 : 1); i++) DrawButton(g, i);
    }

    void DrawButton(Graphics g, int i)
    {
        var r = ButtonRect(i);
        bool pressed = down == i && hot == i, lit = hot == i && !pressed;
        int top = i == 0 ? 0xF0A088 : 0x7FA8F8, bottom = i == 0 ? 0xC83A14 : 0x1C4FD8;
        if (lit) { top = i == 0 ? 0xFFC0A8 : 0xA8C8FF; bottom = i == 0 ? 0xF05A30 : 0x3B78F5; }
        if (pressed) { top = i == 0 ? 0xA03010 : 0x1840A8; bottom = i == 0 ? 0xD06040 : 0x3868D0; }
        if (!active && !lit && !pressed) { top = i == 0 ? 0xDDA9A5 : 0xA3B9F0; bottom = i == 0 ? 0xC07A78 : 0x6D8CE0; }
        Xp.Button(g, r, Xp.S(3), top, bottom, active ? 0xFFFFFF : 0xD0DCF8);

        g.SmoothingMode = SmoothingMode.None;
        int x = r.X, y = r.Y;
        using (var pen = new Pen(Color.White, Xp.S(2)))
        {
            if (i == 0)
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.DrawLine(pen, x + Xp.S(6), y + Xp.S(6), x + Xp.S(14), y + Xp.S(14));
                g.DrawLine(pen, x + Xp.S(14), y + Xp.S(6), x + Xp.S(6), y + Xp.S(14));
                g.SmoothingMode = SmoothingMode.None;
            }
            else if (i == 2) g.FillRectangle(Brushes.White, x + Xp.S(5), y + Xp.S(13), Xp.S(7), Xp.S(3));
            else if (WindowState == FormWindowState.Maximized)
            {
                Box(g, x + Xp.S(8), y + Xp.S(5), Xp.S(8), Xp.S(7));
                using (var b = new SolidBrush(Xp.Hex(bottom))) g.FillRectangle(b, x + Xp.S(5), y + Xp.S(9), Xp.S(8), Xp.S(7));
                Box(g, x + Xp.S(5), y + Xp.S(9), Xp.S(8), Xp.S(7));
            }
            else Box(g, x + Xp.S(5), y + Xp.S(5), Xp.S(11), Xp.S(11));
        }
    }

    static void Box(Graphics g, int x, int y, int w, int h)
    {
        int t = Xp.S(1);
        g.FillRectangle(Brushes.White, x, y, w, Xp.S(3));
        g.FillRectangle(Brushes.White, x, y, t, h);
        g.FillRectangle(Brushes.White, x + w - t, y, t, h);
        g.FillRectangle(Brushes.White, x, y + h - t, w, t);
    }
}

class XpButton : Button
{
    bool hot, down;
    public XpButton(string text, DialogResult result)
    {
        Text = text;
        DialogResult = result;
        Size = new Size(Xp.S(75), Xp.S(23));
    }
    protected override void OnMouseEnter(EventArgs e) { hot = true; base.OnMouseEnter(e); Invalidate(); }
    protected override void OnMouseLeave(EventArgs e) { hot = false; base.OnMouseLeave(e); Invalidate(); }
    protected override void OnMouseDown(MouseEventArgs e) { down = true; base.OnMouseDown(e); Invalidate(); }
    protected override void OnMouseUp(MouseEventArgs e) { down = false; base.OnMouseUp(e); Invalidate(); }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(Xp.Face);
        bool pressed = down && hot;
        Xp.Button(g, ClientRectangle, Xp.S(3), pressed ? 0xD8D4C4 : 0xFFFFFF, pressed ? 0xEDEBE2 : 0xE3E0D0, Enabled ? 0x003C74 : 0xC9C7BA);
        if (Enabled && (hot || Focused || IsDefault) && !pressed)
        {
            var r = Rectangle.Inflate(ClientRectangle, -Xp.S(1), -Xp.S(1));
            r.Width--; r.Height--;
            using (var p = Xp.Round(r, Xp.S(2)))
            using (var pen = new Pen(Xp.Hex(hot ? 0xF8B636 : 0x9DBBEE), Xp.S(2))) g.DrawPath(pen, p);
        }
        if (Focused && ShowFocusCues) ControlPaint.DrawFocusRectangle(g, Rectangle.Inflate(ClientRectangle, -Xp.S(4), -Xp.S(4)));
        TextRenderer.DrawText(g, Text, Font, ClientRectangle, Enabled ? Color.Black : Xp.Shadow,
            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | (ShowKeyboardCues ? 0 : TextFormatFlags.HidePrefix));
    }
}

class XpCheck : CheckBox
{
    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(Xp.Face);
        int s = Xp.S(13), y = (Height - s) / 2;
        g.FillRectangle(Brushes.White, 0, y, s, s);
        using (var pen = new Pen(Xp.Hex(0x1C5180))) g.DrawRectangle(pen, 0, y, s - 1, s - 1);
        if (Checked)
            using (var pen = new Pen(Xp.Hex(0x21A121), Xp.S(2)))
                g.DrawLines(pen, new[] { new Point(Xp.S(3), y + Xp.S(6)), new Point(Xp.S(5), y + Xp.S(9)), new Point(Xp.S(10), y + Xp.S(3)) });
        var r = new Rectangle(s + Xp.S(4), 0, Width - s - Xp.S(4), Height);
        TextRenderer.DrawText(g, Text, Font, r, Color.Black, TextFormatFlags.VerticalCenter | (ShowKeyboardCues ? 0 : TextFormatFlags.HidePrefix));
        if (Focused && ShowFocusCues) ControlPaint.DrawFocusRectangle(g, r);
    }
}

class XpScroll : Control
{
    readonly bool vertical;
    readonly Timer repeat = new Timer();
    int max, page, value;           // value runs 0..max-page
    int part = -1, hot = -1;        // 0 back arrow, 1 forward arrow, 2 page back, 3 page forward, 4 thumb
    int grab;
    public event Action<int> Scrolled;

    public XpScroll(bool vertical)
    {
        this.vertical = vertical;
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
        SetStyle(ControlStyles.Selectable, false);
        repeat.Tick += delegate { repeat.Interval = 50; Step(); };
    }

    protected override void Dispose(bool disposing) { if (disposing) repeat.Dispose(); base.Dispose(disposing); }

    public void SetState(int max, int page, int value)
    {
        if (max == this.max && page == this.page && value == this.value) return;
        this.max = max; this.page = page; this.value = value;
        Invalidate();
    }

    bool Active { get { return max > page; } }
    int Len { get { return vertical ? Height : Width; } }
    int Thick { get { return vertical ? Width : Height; } }
    int Arrow { get { return Math.Min(Thick, Len / 2); } }
    int Track { get { return Len - 2 * Arrow; } }
    int ThumbLen { get { return Math.Min(Track, Math.Max(Xp.S(14), (int)((long)Track * page / Math.Max(1, max)))); } }
    int ThumbPos { get { return Arrow + (int)((long)(Track - ThumbLen) * value / Math.Max(1, max - page)); } }
    Rectangle Slice(int pos, int len) { return vertical ? new Rectangle(0, pos, Width, len) : new Rectangle(pos, 0, len, Height); }

    int PartAt(int p)
    {
        if (p < Arrow) return 0;
        if (p >= Len - Arrow) return 1;
        return p < ThumbPos ? 2 : p >= ThumbPos + ThumbLen ? 3 : 4;
    }

    void GoTo(int v)
    {
        v = Math.Max(0, Math.Min(max - page, v));
        if (v != value && Scrolled != null) Scrolled(v);
    }

    void Step()
    {
        // paging stops once the thumb reaches the pointer
        if (part >= 2 && PartAt(Along(PointToClient(MousePosition))) != part) return;
        int line = vertical ? 1 : Xp.S(16);
        GoTo(value + (part == 0 ? -line : part == 1 ? line : part == 2 ? -page : page));
    }

    int Along(Point p) { return vertical ? p.Y : p.X; }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (!Active || e.Button != MouseButtons.Left) return;
        part = PartAt(Along(e.Location));
        if (part == 4) grab = Along(e.Location) - ThumbPos;
        else { Step(); repeat.Interval = 300; repeat.Start(); }
        Invalidate();
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (part == 4 && Track > ThumbLen)
            GoTo((int)Math.Round((double)(Along(e.Location) - grab - Arrow) * (max - page) / (Track - ThumbLen)));
        int h = PartAt(Along(e.Location));
        if (h != hot) { hot = h; Invalidate(); }
    }

    protected override void OnMouseUp(MouseEventArgs e) { base.OnMouseUp(e); part = -1; repeat.Stop(); Invalidate(); }
    protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); hot = -1; Invalidate(); }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        Xp.Gradient(g, ClientRectangle, vertical ? 0 : 90, new[] { 0, .5f, 1 }, 0xEEEDE5, 0xF8F8F4, 0xFEFEFB);
        Face(g, Slice(0, Arrow), 0);
        Face(g, Slice(Len - Arrow, Arrow), 1);
        Chevron(g, Slice(0, Arrow), -1);
        Chevron(g, Slice(Len - Arrow, Arrow), 1);
        if (!Active || Track < ThumbLen) return;

        var t = Slice(ThumbPos, ThumbLen);
        Face(g, t, 4);
        if (ThumbLen < Xp.S(20)) return;
        int one = Xp.S(1), w = Xp.S(6);
        for (int i = -2; i < 2; i++)
        {
            int cx = t.X + t.Width / 2, cy = t.Y + t.Height / 2, o = i * Xp.S(2);
            var light = vertical ? new Rectangle(cx - w / 2, cy + o, w, one) : new Rectangle(cx + o, cy - w / 2, one, w);
            var dark = light;
            dark.Offset(one, one);
            using (var b = new SolidBrush(Xp.Hex(0x8CB0F8))) g.FillRectangle(b, dark);
            using (var b = new SolidBrush(Xp.Hex(0xEEF4FE))) g.FillRectangle(b, light);
        }
    }

    void Face(Graphics g, Rectangle r, int id)
    {
        r.Inflate(-1, -1);
        if (!Active) Xp.Button(g, r, Xp.S(2), 0xF7F7F2, 0xEBEAE0, 0xE0DFD3);
        else if (part == id) Xp.Button(g, r, Xp.S(2), 0x9EB4F0, 0xAEC2F6, 0x7F98DC);
        else if (hot == id) Xp.Button(g, r, Xp.S(2), 0xFDFFFF, 0xC4D7FD, 0x98B1E4);
        else Xp.Button(g, r, Xp.S(2), 0xE1EAFE, 0xB9CBF9, 0x98B1E4);
        g.SmoothingMode = SmoothingMode.None;
    }

    void Chevron(Graphics g, Rectangle r, int dir)
    {
        int cx = r.X + r.Width / 2, cy = r.Y + r.Height / 2, a = Xp.S(4), b = Xp.S(2);
        Point[] pts = vertical
            ? new[] { new Point(cx - a, cy - b * dir), new Point(cx, cy + b * dir), new Point(cx + a, cy - b * dir) }
            : new[] { new Point(cx - b * dir, cy - a), new Point(cx + b * dir, cy), new Point(cx - b * dir, cy + a) };
        g.SmoothingMode = SmoothingMode.AntiAlias;
        using (var pen = new Pen(Xp.Hex(Active ? 0x4D6185 : 0xC9C9BE), Xp.S(2))) g.DrawLines(pen, pts);
        g.SmoothingMode = SmoothingMode.None;
    }
}

class XpColors : ProfessionalColorTable
{
    public override Color MenuStripGradientBegin { get { return Xp.Face; } }
    public override Color MenuStripGradientEnd { get { return Xp.Face; } }
    public override Color MenuItemSelected { get { return Xp.Highlight; } }
    public override Color MenuItemSelectedGradientBegin { get { return Xp.Highlight; } }
    public override Color MenuItemSelectedGradientEnd { get { return Xp.Highlight; } }
    public override Color MenuItemPressedGradientBegin { get { return Xp.Highlight; } }
    public override Color MenuItemPressedGradientMiddle { get { return Xp.Highlight; } }
    public override Color MenuItemPressedGradientEnd { get { return Xp.Highlight; } }
    public override Color MenuItemBorder { get { return Xp.Highlight; } }
    public override Color MenuBorder { get { return Xp.Shadow; } }
    public override Color ToolStripDropDownBackground { get { return Color.White; } }
    public override Color ImageMarginGradientBegin { get { return Color.White; } }
    public override Color ImageMarginGradientMiddle { get { return Color.White; } }
    public override Color ImageMarginGradientEnd { get { return Color.White; } }
    public override Color SeparatorDark { get { return Xp.Shadow; } }
    public override Color CheckBackground { get { return Color.White; } }
    public override Color CheckSelectedBackground { get { return Color.White; } }
    public override Color ButtonSelectedBorder { get { return Color.White; } }
}

class XpMenuRenderer : ToolStripProfessionalRenderer
{
    public XpMenuRenderer() : base(new XpColors()) { RoundedEdges = false; }
    protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)
    {
        e.TextColor = !e.Item.Enabled ? Xp.Shadow : e.Item.Selected || e.Item.Pressed ? Color.White : Color.Black;
        base.OnRenderItemText(e);
    }
}

/// XP-style message box.
class XpBox : XpForm
{
    XpBox(string message, string[] labels, DialogResult[] results) : base(false)
    {
        Text = "Retro Notepad";
        StartPosition = FormStartPosition.CenterParent;
        var label = new Label { Text = message, UseMnemonic = false, Left = Xp.S(62), Top = Caption + Xp.S(16), AutoSize = true, MaximumSize = new Size(Xp.S(380), 0) };
        Controls.Add(label);
        int bw = Xp.S(75), gap = Xp.S(6), all = labels.Length * (bw + gap) - gap;
        Width = Math.Max(label.Left + label.PreferredWidth + Xp.S(24), all + Xp.S(60));
        int y = Math.Max(label.Top + label.PreferredHeight, Caption + Xp.S(50)) + Xp.S(16);
        Height = y + Xp.S(23) + Xp.S(16);
        for (int i = 0; i < labels.Length; i++)
        {
            var b = new XpButton(labels[i], results[i]) { Left = (Width - all) / 2 + i * (bw + gap), Top = y };
            Controls.Add(b);
            if (i == 0) AcceptButton = b;
            if (i == labels.Length - 1) CancelButton = b;
        }
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        int x = Xp.S(18), y = Caption + Xp.S(14), s = Xp.S(32);
        var tri = new[] { new Point(x + s / 2, y), new Point(x + s, y + s - Xp.S(3)), new Point(x, y + s - Xp.S(3)) };
        using (var b = new LinearGradientBrush(new Rectangle(x, y - 1, s, s + 2), Xp.Hex(0xFFF27A), Xp.Hex(0xFFC800), 90f)) g.FillPolygon(b, tri);
        using (var pen = new Pen(Xp.Hex(0xA07800), Xp.S(1)) { LineJoin = LineJoin.Round }) g.DrawPolygon(pen, tri);
        g.FillRectangle(Brushes.Black, x + s / 2 - Xp.S(1), y + Xp.S(10), Xp.S(3), Xp.S(9));
        g.FillRectangle(Brushes.Black, x + s / 2 - Xp.S(1), y + Xp.S(21), Xp.S(3), Xp.S(3));
    }

    static DialogResult Run(IWin32Window owner, string message, string[] labels, DialogResult[] results)
    {
        System.Media.SystemSounds.Exclamation.Play();
        using (var box = new XpBox(message, labels, results)) return box.ShowDialog(owner);
    }
    public static void Tell(IWin32Window owner, string message)
    {
        Run(owner, message, new[] { "OK" }, new[] { DialogResult.OK });
    }
    public static bool Confirm(IWin32Window owner, string message)
    {
        return Run(owner, message, new[] { "&Yes", "&No" }, new[] { DialogResult.Yes, DialogResult.No }) == DialogResult.Yes;
    }
    public static DialogResult AskSave(IWin32Window owner, string message)
    {
        return Run(owner, message, new[] { "&Yes", "&No", "Cancel" }, new[] { DialogResult.Yes, DialogResult.No, DialogResult.Cancel });
    }
}

/// Reads and writes text files without changing encoding, BOM or line endings.
class TextFile
{
    public string Text;
    public Encoding Encoding;

    public static TextFile Read(string path)
    {
        byte[] bytes;
        using (var f = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
        using (var m = new MemoryStream()) { f.CopyTo(m); bytes = m.ToArray(); }

        // UTF-32 LE goes before UTF-16 LE because their BOMs start the same way.
        var withBom = new Encoding[] { new UTF8Encoding(true), new UTF32Encoding(false, true), new UnicodeEncoding(false, true), new UnicodeEncoding(true, true) };
        Encoding enc = withBom.FirstOrDefault(c => bytes.Take(c.GetPreamble().Length).SequenceEqual(c.GetPreamble()));
        if (enc == null)
        {
            try { new UTF8Encoding(false, true).GetCharCount(bytes); enc = new UTF8Encoding(false); }
            catch (DecoderFallbackException) { enc = Encoding.Default; } // the PC's ANSI code page
        }
        int skip = enc.GetPreamble().Length;
        var file = new TextFile { Encoding = enc, Text = enc.GetString(bytes, skip, bytes.Length - skip) };
        if (file.Text.IndexOf('\0') >= 0 || !Encode(file.Text, enc).SequenceEqual(bytes))
            throw new IOException("This does not look like a plain text file. Opening it here could damage it, so it was left alone.");
        return file;
    }

    static byte[] Encode(string text, Encoding enc) { return enc.GetPreamble().Concat(enc.GetBytes(text)).ToArray(); }

    public static bool CanEncode(string text, Encoding enc) { return enc.GetString(enc.GetBytes(text)) == text; }

    public static void Write(string path, string text, Encoding enc)
    {
        byte[] bytes = Encode(text, enc);
        // Replace the old file only after the new one is fully on disk. Links are written through, not replaced.
        if (File.Exists(path) && (File.GetAttributes(path) & FileAttributes.ReparsePoint) == 0)
        {
            string temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                using (var f = new FileStream(temp, FileMode.CreateNew)) { f.Write(bytes, 0, bytes.Length); f.Flush(true); }
                try { File.Replace(temp, path, null); return; }
                catch (IOException) { }                 // some drives cannot replace in place
                catch (PlatformNotSupportedException) { }
            }
            catch (UnauthorizedAccessException) { }     // folder is read-only but the file may not be
            finally { if (File.Exists(path)) try { File.Delete(temp); } catch (SystemException) { } }
        }
        File.WriteAllBytes(path, bytes);
    }
}

/// The native edit control, told to accept Unix and old Mac line breaks as they are.
class EditBox : TextBox
{
    public string Eol = "\r\n";

    public EditBox()
    {
        Multiline = true;
        BorderStyle = BorderStyle.None;
        ScrollBars = ScrollBars.Both;
        WordWrap = false;
        AcceptsTab = true;
        HideSelection = false;
        MaxLength = 0;
    }

    public IntPtr Send(int msg, int w, int l) { return Native.SendMessage(Handle, msg, new IntPtr(w), new IntPtr(l)); }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        Send(0x150A, 3, 3); // EM_SETEXTENDEDSTYLE: allow lone CR and lone LF
        ApplyEol();
    }

    void ApplyEol() { Send(0x150C, Eol == "\n" ? 3 : Eol == "\r" ? 2 : 1, 0); } // EM_SETENDOFLINE

    public void Load(string text)
    {
        int crlf = Count(text, "\r\n"), lf = Count(text, "\n") - crlf, cr = Count(text, "\r") - crlf;
        Eol = lf > crlf && lf >= cr ? "\n" : cr > crlf ? "\r" : "\r\n";
        ApplyEol();
        Text = text;
        Select(0, 0);
    }

    static int Count(string s, string what)
    {
        int n = 0;
        for (int i = 0; (i = s.IndexOf(what, i, StringComparison.Ordinal)) >= 0; i += what.Length) n++;
        return n;
    }

    public void SetWrap(bool wrap)
    {
        // Changing wrap recreates the control, so put the text back once it accepts all line breaks again.
        string text = Text;
        int start = SelectionStart, length = SelectionLength;
        Text = "";
        WordWrap = wrap;
        Text = text;
        Select(start, length);
        ScrollToCaret();
    }

    protected override void WndProc(ref Message m)
    {
        if (m.Msg == 0x302) // WM_PASTE: match the file's line endings
        {
            string t = Clipboard.GetText();
            if (t != "") Paste(t.Replace("\r\n", "\n").Replace("\r", "\n").Replace("\n", Eol));
            return;
        }
        base.WndProc(ref m);
    }
}

class FindForm : XpForm
{
    readonly MainForm main;
    readonly TextBox what = new TextBox(), with = new TextBox();
    readonly XpCheck matchCase = new XpCheck { Text = "Match &case" };
    readonly Label withLabel = new Label { Text = "Re&place with:", AutoSize = true };
    readonly XpButton replace = new XpButton("&Replace", DialogResult.None), replaceAll = new XpButton("Replace &All", DialogResult.None);

    public FindForm(MainForm main) : base(false)
    {
        this.main = main;
        StartPosition = FormStartPosition.Manual;
        Width = Xp.S(380);
        int x = Xp.S(90), y = Caption + Xp.S(12), row = Xp.S(29), bx = Width - Xp.S(90);
        var next = new XpButton("&Find Next", DialogResult.None) { Left = bx, Top = y };
        var cancel = new XpButton("Cancel", DialogResult.None) { Left = bx };
        Controls.Add(new Label { Text = "Fi&nd what:", AutoSize = true, Left = Xp.S(12), Top = y + Xp.S(4) });
        Place(what, x, y + 1, bx - x - Xp.S(12));
        withLabel.Location = new Point(Xp.S(12), y + row + Xp.S(4));
        Controls.Add(withLabel);
        Place(with, x, y + row + 1, what.Width);
        matchCase.SetBounds(Xp.S(12), y + 2 * row, Xp.S(120), Xp.S(22));
        replace.Location = new Point(bx, y + row);
        replaceAll.Location = new Point(bx, y + 2 * row);
        Controls.AddRange(new Control[] { matchCase, next, replace, replaceAll, cancel });
        AcceptButton = next;
        CancelButton = cancel;
        next.Click += delegate { FindNext(this); };
        cancel.Click += delegate { Hide(); };
        replace.Click += delegate
        {
            if (what.Text != "" && string.Equals(main.Box.SelectedText, what.Text, Rule)) main.Box.Paste(with.Text);
            FindNext(this);
        };
        replaceAll.Click += delegate { ReplaceAll(what.Text, with.Text); };
        FormClosing += delegate(object s, FormClosingEventArgs e)
        {
            if (e.CloseReason == CloseReason.UserClosing) { e.Cancel = true; Hide(); }
        };
    }

    void Place(Control c, int x, int y, int w) { c.SetBounds(x, y, w, Xp.S(21)); Controls.Add(c); }

    StringComparison Rule { get { return matchCase.Checked ? StringComparison.Ordinal : StringComparison.OrdinalIgnoreCase; } }

    public void Open(bool replacing)
    {
        Text = replacing ? "Replace" : "Find";
        withLabel.Visible = with.Visible = replace.Visible = replaceAll.Visible = replacing;
        int row = Xp.S(29), y = Caption + Xp.S(12);
        ((Control)CancelButton).Top = y + (replacing ? 3 : 1) * row;
        Height = ((Control)CancelButton).Bottom + Xp.S(14);
        string sel = main.Box.SelectedText;
        if (sel != "" && sel.IndexOfAny(new[] { '\r', '\n' }) < 0) what.Text = sel;
        if (!Visible)
        {
            Location = new Point(main.Left + (main.Width - Width) / 2, main.Top + Xp.S(90));
            Show(main);
        }
        Activate();
        what.Focus();
        what.SelectAll();
    }

    public void FindNext(IWin32Window owner)
    {
        if (what.Text == "") { Open(false); return; }
        var box = main.Box;
        string text = box.Text;
        int i = text.IndexOf(what.Text, box.SelectionStart + box.SelectionLength, Rule);
        if (i < 0) i = text.IndexOf(what.Text, 0, Rule); // carry on from the top
        if (i < 0) { XpBox.Tell(owner, "Cannot find \"" + what.Text + "\""); return; }
        box.Select(i, what.Text.Length);
        box.ScrollToCaret();
    }

    public void ReplaceAll(string find, string put)
    {
        if (find == "") return;
        string text = main.Box.Text;
        var sb = new StringBuilder();
        int from = 0, i;
        while ((i = text.IndexOf(find, from, Rule)) >= 0)
        {
            sb.Append(text, from, i - from).Append(put);
            from = i + find.Length;
        }
        if (from == 0) { XpBox.Tell(this, "Cannot find \"" + find + "\""); return; }
        sb.Append(text, from, text.Length - from);
        main.Box.SelectAll();
        main.Box.Paste(sb.ToString()); // Paste, unlike Text, can be undone
        main.Box.Select(0, 0);
    }
}

class MainForm : XpForm
{
    const string AppName = "Retro Notepad";
    const string Filter = "Text Documents (*.txt)|*.txt|All Files (*.*)|*.*";
    static readonly string SettingsPath = Path.Combine(Application.StartupPath, "settings.txt");

    public readonly EditBox Box = new EditBox();
    readonly Panel host = new Panel { Dock = DockStyle.Fill }, view = new Panel(), status = new Panel { Dock = DockStyle.Bottom, Height = Xp.S(22) };
    readonly XpScroll vbar = new XpScroll(true), hbar = new XpScroll(false);
    readonly ToolStripMenuItem wrapItem, statusItem;
    readonly FindForm find;
    string path, saved = "", position = "";
    Encoding encoding = new UTF8Encoding(false);

    public MainForm() : base(true)
    {
        Size = new Size(Xp.S(700), Xp.S(500));
        MinimumSize = new Size(Xp.S(260), Xp.S(180));
        Box.Font = new Font("Lucida Console", 10f);
        view.BackColor = Color.White;
        view.Controls.Add(Box);
        host.Controls.AddRange(new Control[] { view, vbar, hbar });
        host.Layout += delegate { Arrange(); };
        host.Paint += delegate(object s, PaintEventArgs e) { Sunken(e.Graphics, host.ClientRectangle); };

        status.Paint += PaintStatus;
        status.Resize += delegate { status.Invalidate(); };

        var menu = new MenuStrip { Renderer = new XpMenuRenderer(), Font = Xp.Ui, Padding = new Padding(0, 1, 0, 1), BackColor = Xp.Face };
        var file = TopMenu(menu, "&File");
        Item(file, "&New", Keys.Control | Keys.N, delegate { if (OkToDiscard()) SetDocument(null, "", new UTF8Encoding(false)); });
        Item(file, "&Open...", Keys.Control | Keys.O, delegate { OpenDialog(); });
        Item(file, "&Save", Keys.Control | Keys.S, delegate { Save(); });
        Item(file, "Save &As...", Keys.Control | Keys.Shift | Keys.S, delegate { SaveAs(); });
        file.DropDownItems.Add(new ToolStripSeparator());
        Item(file, "E&xit", Keys.None, delegate { Close(); });

        var edit = TopMenu(menu, "&Edit");
        EditItems(edit.DropDownItems);
        edit.DropDownItems.Insert(7, new ToolStripSeparator());
        edit.DropDownItems.Insert(7, NewItem("&Replace...", Keys.Control | Keys.H, delegate { find.Open(true); }));
        edit.DropDownItems.Insert(7, NewItem("Find &Next", Keys.F3, delegate { find.FindNext(this); }));
        edit.DropDownItems.Insert(7, NewItem("&Find...", Keys.Control | Keys.F, delegate { find.Open(false); }));
        edit.DropDownOpening += delegate { UpdateEditItems(edit.DropDownItems); };

        var format = TopMenu(menu, "F&ormat");
        wrapItem = Item(format, "&Word Wrap", Keys.None, delegate { SetWrap(!Box.WordWrap); SaveSettings(); });
        Item(format, "&Font...", Keys.None, delegate { ChooseFont(); });
        statusItem = Item(TopMenu(menu, "&View"), "&Status Bar", Keys.None, delegate { ShowStatus(!status.Visible); SaveSettings(); });
        statusItem.Checked = true;

        var context = new ContextMenuStrip { Renderer = new XpMenuRenderer(), Font = Xp.Ui };
        EditItems(context.Items);
        context.Opening += delegate { UpdateEditItems(context.Items); };
        Box.ContextMenuStrip = context;

        Controls.AddRange(new Control[] { host, status, menu }); // docking runs last to first
        MainMenuStrip = menu;
        find = new FindForm(this);

        vbar.Scrolled += delegate(int v) { Box.Send(0xB6, 0, v - Info(1).Pos); Sync(); }; // EM_LINESCROLL
        hbar.Scrolled += delegate(int v)
        {
            int ch = Math.Max(1, TextRenderer.MeasureText("0000000000", Box.Font, Size.Empty, TextFormatFlags.NoPadding).Width / 10);
            int d = v - Info(0).Pos;
            Box.Send(0xB6, d / ch == 0 ? Math.Sign(d) : d / ch, 0);
            Sync();
        };
        Application.Idle += OnIdle;
        LoadSettings();
        SetDocument(null, "", encoding);
        ActiveControl = Box;
    }

    // ---- menus ----

    static ToolStripMenuItem TopMenu(MenuStrip bar, string text)
    {
        var m = new ToolStripMenuItem(text) { Padding = new Padding(Xp.S(3), 0, Xp.S(3), 0) };
        bar.Items.Add(m);
        return m;
    }

    static ToolStripMenuItem NewItem(string text, Keys keys, EventHandler click)
    {
        return new ToolStripMenuItem(text, null, click) { ShortcutKeys = keys };
    }

    static ToolStripMenuItem Item(ToolStripMenuItem parent, string text, Keys keys, EventHandler click)
    {
        var item = NewItem(text, keys, click);
        parent.DropDownItems.Add(item);
        return item;
    }

    // The edit control handles these keys itself, so the menu only shows them.
    void EditItems(ToolStripItemCollection items)
    {
        items.Add(new ToolStripMenuItem("&Undo", null, delegate { Box.Undo(); }) { Name = "undo", ShortcutKeyDisplayString = "Ctrl+Z" });
        items.Add(new ToolStripSeparator());
        items.Add(new ToolStripMenuItem("Cu&t", null, delegate { Box.Cut(); }) { Name = "cut", ShortcutKeyDisplayString = "Ctrl+X" });
        items.Add(new ToolStripMenuItem("&Copy", null, delegate { Box.Copy(); }) { Name = "copy", ShortcutKeyDisplayString = "Ctrl+C" });
        items.Add(new ToolStripMenuItem("&Paste", null, delegate { Box.Paste(); }) { Name = "paste", ShortcutKeyDisplayString = "Ctrl+V" });
        items.Add(new ToolStripMenuItem("De&lete", null, delegate { Box.Paste(""); }) { Name = "delete", ShortcutKeyDisplayString = "Del" });
        items.Add(new ToolStripSeparator());
        items.Add(new ToolStripMenuItem("Select &All", null, delegate { Box.SelectAll(); }) { ShortcutKeys = Keys.Control | Keys.A });
    }

    void UpdateEditItems(ToolStripItemCollection items)
    {
        items["undo"].Enabled = Box.CanUndo;
        items["cut"].Enabled = items["copy"].Enabled = items["delete"].Enabled = Box.SelectionLength > 0;
        items["paste"].Enabled = Clipboard.ContainsText();
    }

    // ---- document ----

    // Comparing the text itself means undoing back to the saved state counts as unchanged.
    public bool Dirty { get { return Box.Text != saved; } }

    void SetDocument(string newPath, string text, Encoding enc)
    {
        path = newPath;
        encoding = enc;
        saved = text;
        Box.Load(text);
        ShowName();
    }

    void ShowName() { Text = (path == null ? "Untitled" : Path.GetFileName(path)) + " - " + AppName; }

    bool OkToDiscard()
    {
        if (!Dirty) return true;
        var answer = XpBox.AskSave(this, "The text in the " + (path ?? "Untitled") + " file has changed.\n\nDo you want to save the changes?");
        return answer == DialogResult.Yes ? Save() : answer == DialogResult.No;
    }

    public void OpenFile(string name)
    {
        try
        {
            name = Path.GetFullPath(name);
            if (!File.Exists(name) && !Directory.Exists(name))
            {
                if (XpBox.Confirm(this, "Cannot find the " + name + " file.\n\nDo you want to create a new file?"))
                    SetDocument(name, "", new UTF8Encoding(false));
                return;
            }
            var f = TextFile.Read(name);
            SetDocument(name, f.Text, f.Encoding);
        }
        catch (Exception ex) { XpBox.Tell(this, "Could not open " + name + ".\n\n" + ex.Message); }
    }

    void OpenDialog()
    {
        if (!OkToDiscard()) return;
        using (var d = new OpenFileDialog { Filter = Filter })
            if (d.ShowDialog(this) == DialogResult.OK) OpenFile(d.FileName);
    }

    public bool Save() { return path == null ? SaveAs() : SaveTo(path); }

    bool SaveAs()
    {
        using (var d = new SaveFileDialog { Filter = Filter, DefaultExt = "txt", FileName = path == null ? "" : Path.GetFileName(path) })
        {
            if (path != null) d.InitialDirectory = Path.GetDirectoryName(path);
            return d.ShowDialog(this) == DialogResult.OK && SaveTo(d.FileName);
        }
    }

    bool SaveTo(string name)
    {
        string text = Box.Text;
        var enc = encoding;
        try
        {
            if (!TextFile.CanEncode(text, enc))
            {
                if (!XpBox.Confirm(this, "This file uses an older encoding (" + enc.EncodingName + ") that cannot store some of the characters you typed.\n\nSave it as UTF-8 instead, so nothing is lost?"))
                    return false;
                enc = new UTF8Encoding(false);
            }
            TextFile.Write(name, text, enc);
        }
        catch (Exception ex)
        {
            XpBox.Tell(this, "Could not save " + name + ".\n\n" + ex.Message + "\n\nYour text is still open in this window.");
            return false;
        }
        path = name;
        encoding = enc;
        saved = text;
        ShowName();
        return true;
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        base.OnFormClosing(e);
        e.Cancel = !OkToDiscard();
    }

    protected override void OnFormClosed(FormClosedEventArgs e) { Application.Idle -= OnIdle; base.OnFormClosed(e); }

    // ---- format, view, settings ----

    public void SetWrap(bool wrap)
    {
        Box.SetWrap(wrap);
        wrapItem.Checked = wrap;
        hbar.Visible = !wrap;
        Arrange();
    }

    void ShowStatus(bool show) { status.Visible = statusItem.Checked = show; }

    void ChooseFont()
    {
        using (var d = new FontDialog { Font = Box.Font, ShowEffects = false, AllowVerticalFonts = false })
        {
            try { if (d.ShowDialog(this) != DialogResult.OK) return; Box.Font = d.Font; }
            catch (ArgumentException) { XpBox.Tell(this, "That font cannot be used here. Pick a TrueType font."); return; }
        }
        SaveSettings();
    }

    void LoadSettings()
    {
        try
        {
            string[] s = File.ReadAllLines(SettingsPath);
            Box.Font = (Font)new FontConverter().ConvertFromInvariantString(s[0]);
            SetWrap(bool.Parse(s[1]));
            ShowStatus(bool.Parse(s[2]));
        }
        catch (Exception) { } // first run or a damaged file: keep the defaults
    }

    void SaveSettings()
    {
        try { File.WriteAllLines(SettingsPath, new[] { new FontConverter().ConvertToInvariantString(Box.Font), Box.WordWrap.ToString(), status.Visible.ToString() }); }
        catch (SystemException) { } // preferences only, never worth interrupting over
    }

    // ---- layout and scroll bars ----

    // The native scroll bars still do the maths, but sit outside "view" where they are clipped off.
    void Arrange()
    {
        int b = Xp.S(2), bar = Xp.S(17), low = Box.WordWrap ? 0 : bar;
        int w = Math.Max(1, host.Width - 2 * b - bar), h = Math.Max(1, host.Height - 2 * b - low);
        view.SetBounds(b, b, w, h);
        Box.SetBounds(0, 0, w + SystemInformation.VerticalScrollBarWidth, h + (Box.WordWrap ? 0 : SystemInformation.HorizontalScrollBarHeight));
        vbar.SetBounds(b + w, b, bar, h);
        hbar.SetBounds(b, b + h, w, bar);
        host.Invalidate();
    }

    Native.ScrollInfo Info(int bar)
    {
        var si = new Native.ScrollInfo { Size = 28, Mask = 7 };
        Native.GetScrollInfo(Box.Handle, bar, ref si);
        return si;
    }

    void Sync()
    {
        var v = Info(1);
        vbar.SetState(v.Max + 1, v.Page, v.Pos);
        if (Box.WordWrap) return;
        var h = Info(0);
        hbar.SetState(h.Max + 1, h.Page, h.Pos);
    }

    int lastCaret = -1, lastLength = -1;

    void OnIdle(object sender, EventArgs e)
    {
        Sync();
        int caret = Box.SelectionStart, length = Box.TextLength;
        if (caret == lastCaret && length == lastLength) return;
        lastCaret = caret;
        lastLength = length;
        position = Position(caret);
        status.Invalidate();
    }

    public string Position(int caret)
    {
        int line, col;
        if (!Box.WordWrap)
        {
            line = Box.GetLineFromCharIndex(caret);
            col = caret - Box.GetFirstCharIndexFromLine(line);
        }
        else // count real lines, not wrapped ones
        {
            string before = Box.Text.Substring(0, caret).Replace("\r\n", "\n").Replace('\r', '\n');
            line = before.Count(c => c == '\n');
            col = before.Length - before.LastIndexOf('\n') - 1;
        }
        return "Ln " + (line + 1) + ", Col " + (col + 1);
    }

    static void Sunken(Graphics g, Rectangle r)
    {
        using (var pen = new Pen(Xp.Hex(0x7F9DB9))) g.DrawRectangle(pen, r.X, r.Y, r.Width - 1, r.Height - 1);
    }

    void PaintStatus(object sender, PaintEventArgs e)
    {
        var g = e.Graphics;
        int w = status.Width, h = status.Height, x = Math.Max(0, w - Xp.S(190));
        Xp.Gradient(g, status.ClientRectangle, 90, new[] { 0, .15f, 1 }, 0xC9C5B0, 0xF1EFE2, 0xECE9D8);
        using (var pen = new Pen(Xp.Shadow)) g.DrawLine(pen, x, Xp.S(4), x, h - Xp.S(4));
        g.DrawLine(Pens.White, x + 1, Xp.S(4), x + 1, h - Xp.S(4));
        TextRenderer.DrawText(g, position, Xp.Ui, new Rectangle(x + Xp.S(8), 0, Xp.S(160), h), Color.Black, TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
        int d = Xp.S(2), step = Xp.S(4);
        using (var b = new SolidBrush(Xp.Shadow))
            for (int i = 0; i < 3; i++)
                for (int j = 0; j <= i; j++)
                {
                    int gx = w - Xp.S(4) - j * step, gy = h - Xp.S(4) - (2 - i) * step;
                    g.FillRectangle(Brushes.White, gx + 1, gy + 1, d, d);
                    g.FillRectangle(b, gx, gy, d, d);
                }
    }
}

static class Program
{
    [STAThread]
    static void Main(string[] args)
    {
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        var form = new MainForm();
        // Joining covers callers that forget to quote a path with spaces.
        if (args.Length > 0) form.Shown += delegate { form.OpenFile(string.Join(" ", args)); };
        Application.Run(form);
    }
}
