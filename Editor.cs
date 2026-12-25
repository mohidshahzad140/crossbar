using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.TextFormatting;
using System.Windows.Threading;

/// One line of text laid out at one size and width, wrapped into rows.
class Layout
{
    public readonly double Size, Width, RowHeight;
    public readonly Typeface Face;
    public readonly List<TextLine> Rows = new List<TextLine>();
    public readonly List<int> Starts = new List<int>();
    static readonly TextFormatter formatter = TextFormatter.Create();

    public Layout(string text, Typeface face, double size, double width, Brush brush, int hidden = -1)
    {
        Face = face; Size = size; Width = width; RowHeight = Math.Round(size * 1.2);
        var props = new Props(face, size, brush);
        var source = new Source(text, props, new Props(face, size, Brushes.Transparent), hidden);
        var para = new Para(props, RowHeight);
        int at = 0;
        do
        {
            var row = formatter.FormatLine(source, at, Math.Max(size, width), para, null);
            Rows.Add(row);
            Starts.Add(at);
            at += row.Length;
        } while (at < text.Length);
    }

    public double Height { get { return Rows.Count * RowHeight; } }

    int RowOf(int col) { int r = Starts.Count - 1; while (r > 0 && Starts[r] > col) r--; return r; }

    public Rect Caret(int col)
    {
        int r = RowOf(col);
        return new Rect(Rows[r].GetDistanceFromCharacterHit(new CharacterHit(col, 0)), r * RowHeight, 0, RowHeight);
    }

    public int Hit(Point p, int length)
    {
        int r = Math.Max(0, Math.Min(Rows.Count - 1, (int)(p.Y / RowHeight)));
        var h = Rows[r].GetCharacterHitFromDistance(Math.Max(0, p.X));
        int col = Math.Min(length, h.FirstCharacterIndex + h.TrailingLength);
        // The end of a wrapped row belongs to that row, not the next one.
        return r < Rows.Count - 1 && col >= Starts[r + 1] ? Starts[r + 1] - 1 : col;
    }

    public void Draw(DrawingContext dc, Point at)
    {
        for (int i = 0; i < Rows.Count; i++) Rows[i].Draw(dc, new Point(at.X, at.Y + i * RowHeight), InvertAxes.None);
    }

    public IEnumerable<Rect> Range(int from, int to)
    {
        for (int i = 0; i < Rows.Count; i++)
        {
            int a = Math.Max(from, Starts[i]), b = Math.Min(to, Starts[i] + Rows[i].Length);
            if (b <= a) continue;
            foreach (var t in Rows[i].GetTextBounds(a, b - a)) yield return new Rect(t.Rectangle.X, i * RowHeight, t.Rectangle.Width, RowHeight);
        }
    }

    class Props : TextRunProperties
    {
        readonly Typeface face; readonly double size; readonly Brush brush;
        public Props(Typeface f, double s, Brush b) { face = f; size = s; brush = b; }
        public override Brush BackgroundBrush { get { return null; } }
        public override CultureInfo CultureInfo { get { return CultureInfo.CurrentUICulture; } }
        public override double FontHintingEmSize { get { return size; } }
        public override double FontRenderingEmSize { get { return size; } }
        public override Brush ForegroundBrush { get { return brush; } }
        public override TextDecorationCollection TextDecorations { get { return null; } }
        public override TextEffectCollection TextEffects { get { return null; } }
        public override Typeface Typeface { get { return face; } }
    }

    class Para : TextParagraphProperties
    {
        readonly TextRunProperties props; readonly double height;
        public Para(TextRunProperties p, double h) { props = p; height = h; }
        public override TextRunProperties DefaultTextRunProperties { get { return props; } }
        public override bool FirstLineInParagraph { get { return false; } }
        public override FlowDirection FlowDirection { get { return FlowDirection.LeftToRight; } }
        public override double Indent { get { return 0; } }
        public override double LineHeight { get { return height; } }
        public override TextAlignment TextAlignment { get { return TextAlignment.Left; } }
        public override TextMarkerProperties TextMarkerProperties { get { return null; } }
        public override TextWrapping TextWrapping { get { return TextWrapping.Wrap; } }
    }

    class Source : TextSource
    {
        readonly string text; readonly TextRunProperties props, none; readonly int hidden;
        public Source(string t, TextRunProperties p, TextRunProperties n, int h) { text = t; props = p; none = n; hidden = h; }
        public override TextRun GetTextRun(int i)
        {
            if (i >= text.Length) return new TextEndOfParagraph(1);
            if (i == hidden) return new TextCharacters(text, i, 1, none);
            int end = hidden > i ? hidden : text.Length;
            return new TextCharacters(text, i, end - i, props);
        }
        public override TextSpan<CultureSpecificCharacterBufferRange> GetPrecedingText(int i)
        {
            return new TextSpan<CultureSpecificCharacterBufferRange>(0, new CultureSpecificCharacterBufferRange(CultureInfo.CurrentUICulture, CharacterBufferRange.Empty));
        }
        public override int GetTextEffectCharacterIndexFromTextSourceCharacterIndex(int i) { return i; }
    }
}

/// The big text area. The line with the caret swells, the rest step back.
class Editor : FrameworkElement
{
    const double Small = .68;
    static readonly Brush shade = Frozen(Color.FromArgb(70, 0, 0, 0)), select = Frozen(Color.FromArgb(80, 255, 255, 255)), hint = Frozen(Color.FromArgb(120, 255, 255, 255));

    Doc doc;
    double[] tops = new double[1];
    double target, swell = 1, land = 1, goalX = -1;
    int big, shrinking = -1, landRow, landCol, dragRow = -1;
    bool selecting, dragged, thumb, blink = true, animating;
    double grab;
    TimeSpan lastFrame;
    readonly DispatcherTimer blinker = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(530) };

    public Typeface Face = new Typeface("Segoe UI");
    public double Fit = 1, Zoom = 1;
    public event Action Changed = delegate { }, Moved = delegate { };
    public event Action ListFinished = delegate { };

    static Brush Frozen(Color c) { var b = new SolidColorBrush(c); b.Freeze(); return b; }

    public Editor()
    {
        Focusable = true;
        ClipToBounds = true;
        FocusVisualStyle = null;
        Cursor = Cursors.IBeam;
        blinker.Tick += delegate { blink = !blink; InvalidateVisual(); };
        GotKeyboardFocus += delegate { blink = true; blinker.Start(); InvalidateVisual(); };
        LostKeyboardFocus += delegate { blinker.Stop(); InvalidateVisual(); };
    }

    public Doc Doc
    {
        get { return doc; }
        set
        {
            doc = value;
            big = doc.Caret.Row;
            shrinking = -1;
            swell = land = 1;
            target = doc.Scroll;
            goalX = -1;
            Measure();
            ShowCaret();
            InvalidateVisual();
        }
    }

    // ---- sizes and positions ----

    double Base { get { return Math.Max(20, Math.Min(124, Math.Max(40, ActualWidth * .074)) * Fit * Zoom); } }
    double Left { get { return Math.Round(ActualWidth * .07); } }
    bool AnyBox { get { return doc.Lines.Any(l => l.Boxed); } }
    double BoxColumn { get { return Math.Round(Base * .92); } }
    double TextLeft(Line l) { return Left + (l.Boxed ? BoxColumn : 0); }
    double SizeOf(int row)
    {
        double g = row == big ? swell : row == shrinking ? 1 - swell : 0;
        return Base * (Small + (1 - Small) * g);
    }

    Layout Lay(int row)
    {
        var l = doc.Lines[row];
        double size = SizeOf(row), width = ActualWidth - TextLeft(l) - Left;
        if (l.Cache == null || l.Cache.Size != size || l.Cache.Width != width || l.Cache.Face != Face)
            l.Cache = new Layout(l.Text, Face, size, width, Brushes.White);
        return l.Cache;
    }

    void Measure()
    {
        if (doc == null || ActualWidth < 1) return;
        tops = new double[doc.Lines.Count + 1];
        double y = 24;
        for (int i = 0; i < doc.Lines.Count; i++)
        {
            var l = doc.Lines[i];
            tops[i] = y;
            double size = SizeOf(i), width = ActualWidth - TextLeft(l) - Left;
            // Short lines cannot wrap, so skip the costly layout for them.
            y += l.Text.Length * size * 1.1 < width ? Math.Round(size * 1.2) : Lay(i).Height;
            y += Math.Round(Base * (l.Boxed ? .24 : .08));
        }
        tops[doc.Lines.Count] = y;
    }

    double MaxScroll { get { return Math.Max(0, tops[tops.Length - 1] + 48 - ActualHeight); } }

    void ShowCaret()
    {
        if (ActualHeight < 1) return;
        var c = Lay(doc.Caret.Row).Caret(doc.Caret.Col);
        double top = tops[doc.Caret.Row] + c.Top, bottom = top + c.Height;
        if (top - 24 < target) target = top - 24;
        if (bottom + 24 > target + ActualHeight) target = bottom + 24 - ActualHeight;
        target = Math.Max(0, Math.Min(MaxScroll, target));
        Animate();
    }

    protected override void OnRenderSizeChanged(SizeChangedInfo info)
    {
        base.OnRenderSizeChanged(info);
        if (doc == null) return;
        Measure();
        ShowCaret();
        doc.Scroll = target;
    }

    public void Restyle() { Measure(); ShowCaret(); InvalidateVisual(); }

    // ---- animation: only runs while something moves ----

    void Animate()
    {
        if (animating) return;
        animating = true;
        lastFrame = TimeSpan.Zero;
        CompositionTarget.Rendering += Frame;
    }

    void Frame(object sender, EventArgs e)
    {
        var now = ((RenderingEventArgs)e).RenderingTime;
        double dt = lastFrame == TimeSpan.Zero ? .016 : Math.Min(.05, (now - lastFrame).TotalSeconds);
        lastFrame = now;
        bool calm = !SystemParameters.ClientAreaAnimation;
        if (swell < 1) { swell = calm ? 1 : Math.Min(1, swell + dt / .14); Measure(); if (!selecting) ShowCaret(); }
        if (land < 1) land = calm ? 1 : Math.Min(1, land + dt / .16);
        double gap = target - doc.Scroll;
        doc.Scroll = calm || Math.Abs(gap) < .5 ? target : doc.Scroll + gap * (1 - Math.Exp(-dt * 18));
        InvalidateVisual();
        if (swell >= 1 && land >= 1 && doc.Scroll == target) { animating = false; CompositionTarget.Rendering -= Frame; }
    }

    void Swell(int row)
    {
        if (row == big) return;
        shrinking = big;
        big = row;
        swell = 0;
        Animate();
    }

    // ---- drawing ----

    protected override void OnRender(DrawingContext dc)
    {
        dc.DrawRectangle(Brushes.Transparent, null, new Rect(RenderSize));
        if (doc == null || tops.Length != doc.Lines.Count + 1) return;
        for (int i = 0; i < doc.Lines.Count; i++)
        {
            var l = doc.Lines[i];
            double y = tops[i] - doc.Scroll;
            if (y > ActualHeight || tops[i + 1] < doc.Scroll) { l.Cache = null; continue; }
            double x = TextLeft(l), size = SizeOf(i), strength = (size / Base - Small) / (1 - Small);
            var lay = Lay(i);
            bool landing = land < 1 && i == landRow && landCol < l.Text.Length;

            Pos a = doc.Start, b = doc.End;
            if (doc.HasSelection && i >= a.Row && i <= b.Row)
                foreach (var r in lay.Range(i == a.Row ? a.Col : 0, i == b.Row ? b.Col : l.Text.Length + 1))
                    dc.DrawRectangle(select, null, new Rect(x + r.X, y + r.Y, Math.Max(r.Width, size * .2), r.Height));

            dc.PushOpacity(l.Done ? .56 + .14 * strength : .8 + .2 * strength);
            if (l.Boxed) DrawBox(dc, l, y, size, lay.RowHeight);
            var shown = landing ? new Layout(l.Text, Face, size, lay.Width, Brushes.White, landCol) : lay;
            new Layout(l.Text, Face, size, lay.Width, shade, landing ? landCol : -1).Draw(dc, new Point(x, y + size * .035));
            shown.Draw(dc, new Point(x, y));
            if (landing)
            {
                // The newest letter drops onto the line.
                var at = lay.Caret(landCol);
                double ease = 1 - Math.Pow(1 - land, 3), scale = 1.4 - .4 * ease;
                dc.PushOpacity(ease);
                dc.PushTransform(new ScaleTransform(scale, scale, x + at.X + size * .3, y + at.Y + size * .6));
                new Layout(l.Text.Substring(landCol, 1), Face, size, lay.Width, Brushes.White).Draw(dc, new Point(x + at.X, y + at.Y));
                dc.Pop();
                dc.Pop();
            }
            dc.Pop();

            if (i == doc.Caret.Row && blink && IsKeyboardFocused)
            {
                var c = lay.Caret(doc.Caret.Col);
                dc.DrawRectangle(Brushes.White, null, new Rect(x + c.X, y + c.Y + size * .16, Math.Max(2, Math.Round(size * .05)), size * .86));
            }
        }
        if (doc.Lines.Count == 1 && doc.Lines[0].Text == "")
            new Layout(doc.Lines[0].Boxed ? "Type your first item" : "Start typing", Face, Base, ActualWidth, hint).Draw(dc, new Point(TextLeft(doc.Lines[0]) + Base * .12, tops[0] - doc.Scroll));
        if (MaxScroll > 0) dc.DrawRoundedRectangle(thumb ? hint : select, null, Thumb, 2, 2);
    }

    void DrawBox(DrawingContext dc, Line l, double y, double size, double row)
    {
        double r = size * .25;
        var c = new Point(Left + Base * .28, y + row * .52);
        if (!l.Done) { dc.DrawEllipse(null, new Pen(Brushes.White, Math.Max(2, size * .055)), c, r, r); return; }
        dc.DrawEllipse(Brushes.White, null, c, r, r);
        var tick = new StreamGeometry();
        using (var g = tick.Open())
        {
            g.BeginFigure(new Point(c.X - r * .45, c.Y + r * .02), false, false);
            g.LineTo(new Point(c.X - r * .1, c.Y + r * .36), true, true);
            g.LineTo(new Point(c.X + r * .48, c.Y - r * .34), true, true);
        }
        dc.DrawGeometry(null, new Pen(Frozen(Color.FromRgb(0x24, 0x28, 0x3A)), Math.Max(2, size * .06)), tick);
    }

    Rect Thumb
    {
        get
        {
            double h = Math.Max(40, ActualHeight * ActualHeight / (ActualHeight + MaxScroll));
            return new Rect(ActualWidth - 12, (ActualHeight - h) * doc.Scroll / MaxScroll, 4, h);
        }
    }

    // ---- moving the caret ----

    void Go(Pos p, bool extend, string sound = "move", bool keepX = false)
    {
        bool moved = p.Row != doc.Caret.Row;
        doc.MoveTo(doc.Clamp(p), extend);
        if (!keepX) goalX = -1;
        if (moved) Sound.Play(sound);
        Settle();
    }

    void Settle()
    {
        blink = true;
        if (blinker.IsEnabled) { blinker.Stop(); blinker.Start(); }
        if (!selecting) Swell(doc.Caret.Row);
        Measure();
        ShowCaret();
        InvalidateVisual();
        Moved();
    }

    void Vertical(int dir, bool extend)
    {
        var p = doc.Caret;
        var lay = Lay(p.Row);
        var c = lay.Caret(p.Col);
        if (goalX < 0) goalX = c.X / lay.Size;
        double y = c.Y + (dir > 0 ? lay.RowHeight * 1.5 : -lay.RowHeight * .5);
        if (y < 0 || y > lay.Height)
        {
            if (p.Row + dir < 0 || p.Row + dir >= doc.Lines.Count) { Go(new Pos(p.Row, dir < 0 ? 0 : int.MaxValue), extend); return; }
            p.Row += dir;
            lay = Lay(p.Row);
            y = dir > 0 ? 1 : lay.Height - 1;
        }
        p.Col = lay.Hit(new Point(goalX * lay.Size, y), doc.Lines[p.Row].Text.Length);
        Go(p, extend, "move", true);
    }

    Pos Beside(Pos p, int dir, bool word)
    {
        string t = doc.Lines[p.Row].Text;
        if (dir < 0 && p.Col == 0) return p.Row == 0 ? p : new Pos(p.Row - 1, int.MaxValue);
        if (dir > 0 && p.Col >= t.Length) return p.Row == doc.Lines.Count - 1 ? p : new Pos(p.Row + 1, 0);
        int c = p.Col;
        if (!word)
        {
            // Step over whole characters, so emoji and accents never split.
            int[] marks = StringInfo.ParseCombiningCharacters(t);
            return new Pos(p.Row, dir > 0 ? marks.Concat(new[] { t.Length }).First(m => m > c) : marks.Last(m => m < c));
        }
        if (dir > 0) { while (c < t.Length && t[c] != ' ') c++; while (c < t.Length && t[c] == ' ') c++; }
        else { while (c > 0 && t[c - 1] == ' ') c--; while (c > 0 && t[c - 1] != ' ') c--; }
        return new Pos(p.Row, c);
    }

    Pos At(Point p)
    {
        double y = p.Y + doc.Scroll;
        int r = Array.BinarySearch(tops, y);
        r = Math.Max(0, Math.Min(doc.Lines.Count - 1, r < 0 ? ~r - 1 : r));
        var l = doc.Lines[r];
        return new Pos(r, Lay(r).Hit(new Point(p.X - TextLeft(l), y - tops[r]), l.Text.Length));
    }

    // ---- editing ----

    void Edited(string sound)
    {
        goalX = -1;
        Sound.Play(sound);
        if (big >= doc.Lines.Count) { big = doc.Caret.Row; swell = 1; }
        shrinking = -1;
        Settle();
        Changed();
    }

    public void Type(string text)
    {
        doc.Insert(text, true);
        landRow = doc.Caret.Row;
        landCol = doc.Caret.Col - 1;
        land = text.Length == 1 && text != " " ? 0 : 1;
        Edited("key");
        Animate();
    }

    public void Paste()
    {
        string t = null;
        try { if (Clipboard.ContainsText()) t = Clipboard.GetText(); } catch (System.Runtime.InteropServices.COMException) { }
        if (string.IsNullOrEmpty(t)) return;
        doc.Insert(t.Replace("\0", ""));
        Edited("enter");
    }

    public bool Copy()
    {
        if (!doc.HasSelection) return false;
        try { Clipboard.SetDataObject(doc.Selected, true); return true; }
        catch (System.Runtime.InteropServices.COMException) { return false; } // another program is holding the clipboard
    }

    public void Cut() { if (Copy()) { doc.Insert(""); Edited("erase"); } }
    public void Undo() { if (doc.Undo()) Edited("erase"); }
    public void Redo() { if (doc.Redo()) Edited("key"); }
    public void SelectAll() { doc.MoveTo(new Pos(0, 0)); doc.MoveTo(new Pos(doc.Lines.Count - 1, doc.Lines[doc.Lines.Count - 1].Text.Length), true); Settle(); }
    public void Refresh() { Swell(doc.Caret.Row); Settle(); }

    public void Tick(int row)
    {
        var l = doc.Lines[row];
        doc.SetLine(row, true, !l.Done);
        bool finished = !l.Done && doc.AllDone && !doc.Rewarded;
        Edited(l.Done ? "move" : finished ? "" : "done");
        if (finished) { doc.Rewarded = true; ListFinished(); }
    }

    public void ToggleBox()
    {
        var l = doc.Lines[doc.Caret.Row];
        doc.SetLine(doc.Caret.Row, !l.Boxed, false);
        Edited("move");
    }

    public void MoveLine(int by)
    {
        int row = doc.Caret.Row;
        if (!doc.MoveLine(row, by)) return;
        big = doc.Caret.Row; // it is the same line, so it stays big
        Edited("move");
    }

    void Erase(int dir, bool word)
    {
        if (!doc.HasSelection)
        {
            var c = doc.Caret;
            if (dir < 0 && c.Col == 0 && doc.Lines[c.Row].Boxed && c.Row == 0) { ToggleBox(); return; }
            doc.MoveTo(doc.Clamp(Beside(c, dir, word)), true);
            if (!doc.HasSelection) return;
        }
        doc.Insert("");
        Edited("erase");
    }

    protected override void OnTextInput(TextCompositionEventArgs e)
    {
        if (e.Text.Length == 0 || e.Text[0] < ' ' || e.Text[0] == 127) return;
        Type(e.Text);
        e.Handled = true;
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        var mod = Keyboard.Modifiers;
        if ((mod & ModifierKeys.Alt) != 0) return;
        e.Handled = Press(e.Key, (mod & ModifierKeys.Control) != 0, (mod & ModifierKeys.Shift) != 0);
    }

    public bool Press(Key key, bool ctrl, bool shift)
    {
        var c = doc.Caret;
        switch (key)
        {
            case Key.Left: Go(doc.HasSelection && !shift && !ctrl ? doc.Start : Beside(c, -1, ctrl), shift); break;
            case Key.Right: Go(doc.HasSelection && !shift && !ctrl ? doc.End : Beside(c, 1, ctrl), shift); break;
            case Key.Up: Vertical(-1, shift); break;
            case Key.Down: Vertical(1, shift); break;
            case Key.PageUp: if (ctrl) return false; Go(new Pos(Page(-1), c.Col), shift); break;
            case Key.PageDown: if (ctrl) return false; Go(new Pos(Page(1), c.Col), shift); break;
            case Key.Home: Go(ctrl ? new Pos(0, 0) : new Pos(c.Row, 0), shift); break;
            case Key.End: Go(new Pos(ctrl ? int.MaxValue : c.Row, int.MaxValue), shift); break;
            case Key.Back: Erase(-1, ctrl); break;
            case Key.Delete: if (shift) Cut(); else Erase(1, ctrl); break;
            case Key.Enter:
                if (ctrl) { if (doc.Lines[c.Row].Boxed) Tick(c.Row); else ToggleBox(); }
                else { doc.Insert("\n"); doc.Rewarded = false; Edited("enter"); }
                break;
            case Key.Tab: if (ctrl) return false; doc.Insert("\t", true); Edited("key"); break;
            case Key.Insert: if (shift) Paste(); else if (ctrl) Copy(); break;
            default:
                if (!ctrl) return false;
                switch (key)
                {
                    case Key.A: SelectAll(); break;
                    case Key.C: Copy(); break;
                    case Key.X: Cut(); break;
                    case Key.V: Paste(); break;
                    case Key.Z: if (shift) Redo(); else Undo(); break;
                    case Key.Y: Redo(); break;
                    default: return false;
                }
                break;
        }
        return true;
    }

    int Page(int dir)
    {
        int r = doc.Caret.Row;
        double goal = tops[r] + dir * (ActualHeight - Base);
        while (r + dir >= 0 && r + dir < doc.Lines.Count && (dir > 0 ? tops[r] < goal : tops[r] > goal)) r += dir;
        return r;
    }

    // ---- mouse ----

    int BoxAt(Point p)
    {
        int r = At(p).Row;
        return doc.Lines[r].Boxed && p.X >= Left - 8 && p.X < Left + BoxColumn - 8 && p.Y + doc.Scroll >= tops[r] && p.Y + doc.Scroll < tops[r + 1] ? r : -1;
    }

    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        Focus();
        CaptureMouse();
        var p = e.GetPosition(this);
        e.Handled = true;
        if (MaxScroll > 0 && p.X > ActualWidth - 20) { thumb = true; grab = p.Y - Thumb.Y; return; }
        dragRow = BoxAt(p);
        dragged = false;
        grab = p.Y;
        if (dragRow >= 0) return;
        selecting = true; // sizes hold still until the button is released
        var at = At(p);
        if (e.ClickCount == 2)
        {
            string t = doc.Lines[at.Row].Text;
            int a = at.Col, b = at.Col;
            while (a > 0 && t[a - 1] != ' ') a--;
            while (b < t.Length && t[b] != ' ') b++;
            doc.MoveTo(new Pos(at.Row, a));
            doc.MoveTo(new Pos(at.Row, b), true);
            Settle();
        }
        else if (e.ClickCount == 3) { doc.MoveTo(new Pos(at.Row, 0)); doc.MoveTo(new Pos(at.Row, doc.Lines[at.Row].Text.Length), true); Settle(); }
        else Go(at, (Keyboard.Modifiers & ModifierKeys.Shift) != 0);
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        var p = e.GetPosition(this);
        if (thumb)
        {
            double room = ActualHeight - Thumb.Height;
            doc.Scroll = target = Math.Max(0, Math.Min(MaxScroll, (p.Y - grab) / Math.Max(1, room) * MaxScroll));
            InvalidateVisual();
        }
        else if (dragRow >= 0)
        {
            if (!dragged && Math.Abs(p.Y - grab) < 8) return;
            dragged = true;
            Cursor = Cursors.SizeNS;
            int to = At(p).Row, dir = Math.Sign(to - dragRow);
            // Swap only once past the neighbour's middle, so lines do not flicker back and forth.
            double middle = to >= 0 ? (tops[to] + tops[to + 1]) / 2 - doc.Scroll : 0;
            if (dir == 0 || (dir > 0 ? p.Y < middle : p.Y > middle)) return;
            while (dragRow != to) { doc.MoveTo(new Pos(dragRow, 0)); doc.MoveLine(dragRow, dir); dragRow += dir; }
            big = dragRow;
            swell = 1;
            Edited("move");
        }
        else if (selecting) Go(At(p), true, "");
        else Cursor = BoxAt(p) >= 0 ? Cursors.Hand : p.X > ActualWidth - 20 ? Cursors.Arrow : Cursors.IBeam;
    }

    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        ReleaseMouseCapture();
        int row = dragRow;
        bool click = row >= 0 && !dragged, wasSelecting = selecting;
        thumb = selecting = false;
        dragRow = -1;
        if (click) Tick(row);
        else if (wasSelecting) Settle();
        InvalidateVisual();
    }

    protected override void OnMouseWheel(MouseWheelEventArgs e)
    {
        target = Math.Max(0, Math.Min(MaxScroll, target - e.Delta));
        Animate();
    }

    // ---- screen readers ----

    protected override AutomationPeer OnCreateAutomationPeer() { return new Peer(this); }

    class Peer : FrameworkElementAutomationPeer, IValueProvider
    {
        readonly Editor editor;
        public Peer(Editor e) : base(e) { editor = e; }
        protected override AutomationControlType GetAutomationControlTypeCore() { return AutomationControlType.Document; }
        protected override string GetNameCore() { return "Text"; }
        public override object GetPattern(PatternInterface p) { return p == PatternInterface.Value ? this : base.GetPattern(p); }
        public bool IsReadOnly { get { return true; } }
        public string Value { get { return editor.doc == null ? "" : editor.doc.Text; } }
        public void SetValue(string v) { throw new InvalidOperationException(); }
    }
}
