using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Pipes;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;
using System.Windows.Shell;
using System.Windows.Threading;
using Path = System.IO.Path;

[assembly: System.Reflection.AssemblyTitle("Crossbar")]
[assembly: System.Reflection.AssemblyProduct("Crossbar")]
[assembly: System.Reflection.AssemblyVersion("1.0.0.0")]

/// The drifting color and the slow wave behind the text.
class Backdrop : FrameworkElement
{
    // Seven pairs blend into each other, 6 seconds each. Each list starts at its own point.
    static readonly int[][] pairs = {
        new[] { 18, 84, 190, 70, 40, 170 }, new[] { 104, 38, 186, 190, 34, 140 }, new[] { 186, 26, 104, 214, 52, 44 }, new[] { 196, 44, 30, 212, 98, 8 },
        new[] { 170, 24, 96, 150, 30, 150 }, new[] { 84, 44, 186, 20, 104, 184 }, new[] { 8, 112, 126, 20, 130, 72 } };
    readonly LinearGradientBrush sky = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(1, 1) };
    readonly DispatcherTimer timer = new DispatcherTimer(DispatcherPriority.Render) { Interval = TimeSpan.FromMilliseconds(50) };
    readonly Pen edge = new Pen(new SolidColorBrush(Color.FromArgb(100, 255, 255, 255)), 1.4);
    readonly Brush veil = new SolidColorBrush(Color.FromArgb(22, 255, 255, 255));
    readonly System.Diagnostics.Stopwatch clock = System.Diagnostics.Stopwatch.StartNew();
    double spin;
    public double Goal;

    public Backdrop()
    {
        edge.Freeze();
        veil.Freeze();
        foreach (double at in new[] { 0, .5, 1 }) sky.GradientStops.Add(new GradientStop(Colors.Navy, at));
        timer.Tick += delegate { Step(); InvalidateVisual(); };
    }

    public bool Running { set { timer.IsEnabled = value; } }
    public bool Calm { set { timer.Interval = TimeSpan.FromMilliseconds(value ? 125 : 50); } }
    public Color Dark { get { return sky.GradientStops[0].Color; } }

    void Step()
    {
        spin += (Goal - spin) * .06;
        double p = ((clock.Elapsed.TotalSeconds / 6 + spin) % 7 + 7) % 7;
        int i = (int)p;
        double f = (1 - Math.Cos((p - i) * Math.PI)) / 2;
        Func<int, double, Color> mix = (from, k) =>
        {
            Func<int, byte> c = n => (byte)Math.Min(255, (pairs[i][from + n] + (pairs[(i + 1) % 7][from + n] - pairs[i][from + n]) * f) * k);
            return Color.FromRgb(c(0), c(1), c(2));
        };
        sky.GradientStops[0].Color = mix(0, .4);
        sky.GradientStops[1].Color = mix(0, 1);
        sky.GradientStops[2].Color = mix(3, 1.1);
    }

    protected override void OnRender(DrawingContext dc)
    {
        double w = ActualWidth, h = ActualHeight, s = SystemParameters.ClientAreaAnimation ? clock.Elapsed.TotalSeconds / 5.2 : 0;
        dc.DrawRectangle(sky, null, new Rect(0, 0, w, h));
        for (int n = 0; n < 3; n++)
        {
            Func<double, double> top = x => h * (.6 + n * .035) + Math.Sin(x / w * 4.2 + s + n * .7) * h * .11 + Math.Sin(x / w * 8 - s * 1.4 + n) * h * .03;
            Func<double, double> low = x => top(x) + h * (.1 + .09 * Math.Sin(x / w * 3 + s * .8 + n * 1.3));
            var line = new List<Point>();
            for (double x = 0; x <= w + 20; x += 20) line.Add(new Point(x, top(x)));
            var under = line.Select(q => new Point(q.X, low(q.X))).Reverse().ToList();
            Shape(dc, veil, null, line.Concat(under).ToList());
            Shape(dc, null, edge, line);
        }
    }

    static void Shape(DrawingContext dc, Brush fill, Pen pen, IList<Point> points)
    {
        var g = new StreamGeometry();
        using (var c = g.Open()) { c.BeginFigure(points[0], fill != null, fill != null); c.PolyLineTo(points, true, true); }
        g.Freeze();
        dc.DrawGeometry(fill, pen, g);
    }
}

static class Ui
{
    /// Line icons on a 24 grid, one stroke width.
    public static readonly Dictionary<string, string> Icons = new Dictionary<string, string> {
        { "check", "M4,12 L9,17 L20,5 M20,12 L20,20 L4,20 L4,4 L14,4" },
        { "tv", "M3,7 H21 V20 H3 Z M8,2.5 L12,7 L16,2.5" },
        { "note", "M4,20 L5.5,14.5 L16,4 L20,8 L9.5,18.5 Z M13.5,6.5 L17.5,10.5" },
        { "game", "M7,7 H17 C20,7 21.5,11 21.5,15 C21.5,18.5 18.5,19 16.5,15.5 H7.5 C5.5,19 2.5,18.5 2.5,15 C2.5,11 4,7 7,7 Z M8,9.5 V13 M6.2,11.2 H9.8 M15.8,11.2 H16.8" },
        { "cart", "M2.5,4 H5.5 L8,15 H18.5 L20.5,7.5 H6.3 M9.5,19.5 H9.6 M17,19.5 H17.1" },
        { "book", "M12,6 C10,4.5 6.5,4 3.5,4.5 V18.5 C6.5,18 10,18.5 12,20 C14,18.5 17.5,18 20.5,18.5 V4.5 C17.5,4 14,4.5 12,6 Z M12,6 V20" },
        { "heart", "M12,20 C5,15 3,12 3,8.8 C3,4 9.5,3 12,7.5 C14.5,3 21,4 21,8.8 C21,12 19,15 12,20 Z" },
        { "star", "M12,3 L14.7,8.9 L21,9.6 L16.3,13.9 L17.6,20.2 L12,17 L6.4,20.2 L7.7,13.9 L3,9.6 L9.3,8.9 Z" },
        { "music", "M9,18 V5 L20,3 V16 M9,18 A3,2.5 0 1 1 3,18 A3,2.5 0 1 1 9,18 M20,16 A3,2.5 0 1 1 14,16 A3,2.5 0 1 1 20,16" },
        { "work", "M3,8 H21 V20 H3 Z M8.5,8 V4 H15.5 V8 M3,13 H21" },
        { "home", "M3,11.5 L12,4 L21,11.5 M5.5,9.5 V20 H18.5 V9.5 M10,20 V14 H14 V20" },
        { "film", "M3,5 H21 V19 H3 Z M7.5,5 V19 M16.5,5 V19 M3,12 H7.5 M16.5,12 H21" },
        { "file", "M6,3 H14 L19,8 V21 H6 Z M14,3 V8 H19" },
        { "plus", "M12,5 V19 M5,12 H19" },
        { "settings", "M4,7 H13 M18,7 H20 M4,17 H6 M11,17 H20 M18,7 A2.5,2.5 0 1 1 13,7 A2.5,2.5 0 1 1 18,7 M11,17 A2.5,2.5 0 1 1 6,17 A2.5,2.5 0 1 1 11,17" } };

    public static readonly ResourceDictionary Styles = (ResourceDictionary)XamlReader.Parse(@"
<ResourceDictionary xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml'>
  <Style TargetType='Button'>
    <Setter Property='Foreground' Value='White'/><Setter Property='Background' Value='Transparent'/><Setter Property='BorderThickness' Value='0'/>
    <Setter Property='Padding' Value='12,8'/><Setter Property='HorizontalContentAlignment' Value='Left'/><Setter Property='FocusVisualStyle' Value='{x:Null}'/>
    <Setter Property='Template'><Setter.Value><ControlTemplate TargetType='Button'>
      <Border x:Name='b' Background='{TemplateBinding Background}' CornerRadius='8' BorderThickness='2' BorderBrush='Transparent'>
        <Border x:Name='h' CornerRadius='6' Padding='{TemplateBinding Padding}' Background='Transparent'>
          <ContentPresenter HorizontalAlignment='{TemplateBinding HorizontalContentAlignment}' VerticalAlignment='Center'/></Border></Border>
      <ControlTemplate.Triggers>
        <Trigger Property='IsMouseOver' Value='True'><Setter TargetName='h' Property='Background' Value='#22FFFFFF'/></Trigger>
        <Trigger Property='IsPressed' Value='True'><Setter TargetName='h' Property='Background' Value='#38FFFFFF'/></Trigger>
        <Trigger Property='IsKeyboardFocused' Value='True'><Setter TargetName='b' Property='BorderBrush' Value='#CCFFFFFF'/></Trigger>
      </ControlTemplate.Triggers></ControlTemplate></Setter.Value></Setter>
  </Style>
  <Style TargetType='TextBox'>
    <Setter Property='Foreground' Value='White'/><Setter Property='CaretBrush' Value='White'/><Setter Property='SelectionBrush' Value='White'/><Setter Property='FontSize' Value='20'/>
    <Setter Property='Template'><Setter.Value><ControlTemplate TargetType='TextBox'>
      <Border x:Name='b' Background='#1FFFFFFF' CornerRadius='8' BorderThickness='2' BorderBrush='#40FFFFFF' Padding='10,8'><ScrollViewer x:Name='PART_ContentHost'/></Border>
      <ControlTemplate.Triggers><Trigger Property='IsKeyboardFocused' Value='True'><Setter TargetName='b' Property='BorderBrush' Value='White'/></Trigger></ControlTemplate.Triggers>
    </ControlTemplate></Setter.Value></Setter>
  </Style>
</ResourceDictionary>");

    public static readonly Brush Dim = new SolidColorBrush(Color.FromArgb(200, 255, 255, 255));

    public static Path2 Icon(string name, double size, double stroke = 1.6)
    {
        return new Path2 { Data = Geometry.Parse(Icons.ContainsKey(name) ? Icons[name] : Icons["note"]), Width = size, Height = size, StrokeThickness = stroke };
    }

    public static TextBlock Text(string text, double size, Brush brush = null)
    {
        return new TextBlock { Text = text, FontSize = size, Foreground = brush ?? Brushes.White, TextTrimming = TextTrimming.CharacterEllipsis };
    }

    public static Button Button(object content, string name, Action click)
    {
        var b = new Button { Content = content };
        AutomationProperties.SetName(b, name);
        b.Click += delegate { click(); };
        return b;
    }

    /// Label on the left, value or key on the right.
    public static Button Row(string label, string value, double size, Action click)
    {
        var d = new DockPanel();
        var v = Text(value, size == 14 ? 13 : size, Dim);
        v.VerticalAlignment = VerticalAlignment.Center;
        v.Margin = new Thickness(24, 0, 0, 0);
        DockPanel.SetDock(v, Dock.Right);
        d.Children.Add(v);
        d.Children.Add(Text(label, size));
        var b = Button(d, label, click);
        b.HorizontalContentAlignment = HorizontalAlignment.Stretch;
        AutomationProperties.SetHelpText(b, value);
        return b;
    }
}

/// An icon that scales its 24 unit drawing, stroke included.
class Path2 : FrameworkElement
{
    public Geometry Data;
    public double StrokeThickness;
    protected override void OnRender(DrawingContext dc)
    {
        dc.PushTransform(new ScaleTransform(Width / 24, Height / 24));
        dc.DrawGeometry(null, new Pen(Brushes.White, StrokeThickness) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round }, Data);
        dc.Pop();
    }
}

/// A question that must be answered before going on. Returns the button's index; Esc is the last one.
class Ask : Window
{
    int answer;

    Ask(Window owner, Color tint, string title, string detail, string[] buttons)
    {
        Title = "Crossbar";
        if (owner != null && owner.IsVisible) Owner = owner;
        WindowStartupLocation = Owner == null ? WindowStartupLocation.CenterScreen : WindowStartupLocation.CenterOwner;
        WindowStyle = WindowStyle.None;
        ResizeMode = ResizeMode.NoResize;
        ShowInTaskbar = Owner == null;
        Width = 520;
        SizeToContent = SizeToContent.Height;
        Resources = Ui.Styles;
        Background = new SolidColorBrush(tint);
        FontFamily = MainWindow.UiFont;
        answer = buttons.Length - 1;
        var stack = new StackPanel { Margin = new Thickness(32, 28, 32, 24) };
        var head = Ui.Text(title, 24);
        head.TextWrapping = TextWrapping.Wrap;
        head.FontWeight = FontWeights.SemiBold;
        var body = Ui.Text(detail, 15, Ui.Dim);
        body.TextWrapping = TextWrapping.Wrap;
        body.Margin = new Thickness(0, 8, 0, 24);
        var row = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
        for (int i = 0; i < buttons.Length; i++)
        {
            int n = i;
            var b = Ui.Button(new TextBlock { Text = buttons[i], FontSize = 15 }, buttons[i], delegate { answer = n; Close(); });
            b.Padding = new Thickness(16, 8, 16, 8);
            b.Margin = new Thickness(8, 0, 0, 0);
            if (i == 0) { b.Background = Brushes.White; b.Foreground = new SolidColorBrush(Color.FromRgb(0x1A, 0x1D, 0x2B)); Loaded += delegate { b.Focus(); }; }
            row.Children.Add(b);
        }
        stack.Children.Add(head);
        stack.Children.Add(body);
        stack.Children.Add(row);
        Content = stack;
        KeyDown += (s, e) => { if (e.Key == Key.Escape) { answer = buttons.Length - 1; Close(); } };
        MouseLeftButtonDown += delegate { DragMove(); };
    }

    public static int Show(Window owner, Color tint, string title, string detail, params string[] buttons)
    {
        var a = new Ask(owner, tint, title, detail, buttons);
        a.ShowDialog();
        return a.answer;
    }
}

class MainWindow : Window
{
    public static readonly FontFamily UiFont = new FontFamily("Segoe UI Variable Text, Segoe UI Variable, Segoe UI");
    const string Filter = "Text files (*.txt)|*.txt|All files (*.*)|*.*";
    static readonly string[] fontNames = { "Solid", "Round", "Classic", "Loud" };
    static readonly double[] fontFit = { .82, .74, .88, .66 };

    public readonly string Home;
    public readonly List<Doc> Docs = new List<Doc>();
    public readonly Editor Editor = new Editor();
    int current; // -1 is Settings
    int font = 1, music = 1, bronze, silver, gold;
    string lastFind = "", problem;

    readonly Grid root = new Grid();
    readonly Backdrop backdrop = new Backdrop();
    readonly StackPanel nav = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Left };
    readonly TranslateTransform navShift = new TranslateTransform();
    readonly ScrollViewer settings = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Hidden, Focusable = false };
    readonly StackPanel keys = new StackPanel { Orientation = Orientation.Horizontal };
    readonly TextBlock state = Ui.Text("", 14, Ui.Dim), position = Ui.Text("", 14, Ui.Dim);
    readonly Border side = new Border { Width = 400, HorizontalAlignment = HorizontalAlignment.Right, Visibility = Visibility.Collapsed, Background = new SolidColorBrush(Color.FromArgb(214, 10, 12, 24)) };
    readonly Border toast = new Border { HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 60, 24, 0), Padding = new Thickness(20, 16, 28, 16), CornerRadius = new CornerRadius(12), Background = new SolidColorBrush(Color.FromArgb(230, 10, 12, 24)), Visibility = Visibility.Collapsed };
    readonly DispatcherTimer autosave = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(700) }, toastTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(4) };

    public MainWindow(string home)
    {
        Home = home;
        Title = "Crossbar";
        Width = 1120;
        Height = 760;
        MinWidth = 560;
        MinHeight = 420;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        Background = new SolidColorBrush(Color.FromRgb(18, 24, 60));
        Resources = Ui.Styles;
        FontFamily = UiFont;
        WindowChrome.SetWindowChrome(this, new WindowChrome { CaptionHeight = 44, ResizeBorderThickness = new Thickness(6), GlassFrameThickness = new Thickness(0, 0, 0, 1), CornerRadius = new CornerRadius(0) });

        var page = new Grid();
        foreach (var h in new[] { new GridLength(44), new GridLength(136), new GridLength(1, GridUnitType.Star), new GridLength(48) }) page.RowDefinitions.Add(new RowDefinition { Height = h });
        nav.RenderTransform = navShift;
        var navHost = new Canvas { ClipToBounds = true };
        navHost.Children.Add(nav);
        Put(page, navHost, 1);
        Put(page, Editor, 2);
        Put(page, settings, 2);
        Put(page, BottomBar(), 3);
        root.Children.Add(backdrop);
        root.Children.Add(page);
        root.Children.Add(side);
        root.Children.Add(toast);
        root.Children.Add(WindowButtons());
        Content = root;

        Editor.Changed += delegate { problem = null; autosave.Stop(); autosave.Start(); ShowState(); };
        Editor.Moved += ShowState;
        Editor.ListFinished += Trophy;
        Editor.MouseRightButtonUp += delegate { OpenOptions(); };
        autosave.Tick += delegate { autosave.Stop(); SaveLists(); ShowState(); };
        toastTimer.Tick += delegate { toastTimer.Stop(); toast.Visibility = Visibility.Collapsed; };
        PreviewKeyDown += Shortcut;
        SizeChanged += delegate { SlideNav(false); };
        StateChanged += delegate
        {
            bool min = WindowState == WindowState.Minimized;
            root.Margin = new Thickness(WindowState == WindowState.Maximized ? 7 : 0);
            backdrop.Running = !min;
            Sound.Music = min ? 0 : MusicLevel;
        };
        Activated += delegate { backdrop.Calm = false; Reload(); };
        Deactivated += delegate { backdrop.Calm = true; SaveLists(); };
        Loaded += delegate { backdrop.Running = true; Sound.Music = MusicLevel; Editor.Focus(); };

        LoadHome();
        Restyle();
        Select(Math.Max(0, Math.Min(current, Docs.Count - 1)), false);
    }

    static void Put(Grid g, UIElement e, int row) { Grid.SetRow(e, row); g.Children.Add(e); }
    double MusicLevel { get { return new[] { 0, .45, 1 }[music]; } }
    public Doc Doc { get { return current < 0 ? null : Docs[current]; } }

    // ---- fixed parts ----

    UIElement WindowButtons()
    {
        var p = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 6, 6, 0) };
        Action<string, string, Action> add = (name, data, click) =>
        {
            var b = Ui.Button(new Path2 { Data = Geometry.Parse(data), Width = 16, Height = 16, StrokeThickness = 1.8 }, name, click);
            b.Padding = new Thickness(12, 6, 12, 6);
            b.Focusable = false;
            WindowChrome.SetIsHitTestVisibleInChrome(b, true);
            p.Children.Add(b);
        };
        add("Minimize", "M4,12 H20", delegate { WindowState = WindowState.Minimized; });
        add("Maximize", "M5,5 H19 V19 H5 Z", delegate { WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized; });
        add("Close", "M5,5 L19,19 M19,5 L5,19", Close);
        return p;
    }

    UIElement BottomBar()
    {
        var d = new DockPanel { Margin = new Thickness(24, 0, 16, 0) };
        keys.Children.Add(KeyHint("Ctrl F", "Search", delegate { OpenSearch(); }));
        keys.Children.Add(KeyHint("F1", "Options", delegate { OpenOptions(); }));
        DockPanel.SetDock(keys, Dock.Right);
        position.Margin = new Thickness(24, 0, 16, 0);
        DockPanel.SetDock(position, Dock.Right);
        state.VerticalAlignment = position.VerticalAlignment = VerticalAlignment.Center;
        d.Children.Add(keys);
        d.Children.Add(position);
        d.Children.Add(state);
        return d;
    }

    static Button KeyHint(string key, string label, Action click)
    {
        var s = new StackPanel { Orientation = Orientation.Horizontal };
        s.Children.Add(new Border { BorderBrush = Ui.Dim, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(4), Padding = new Thickness(6, 0, 6, 1), Margin = new Thickness(0, 0, 8, 0), Child = Ui.Text(key, 12) });
        s.Children.Add(Ui.Text(label, 14));
        var b = Ui.Button(s, label, click);
        b.Padding = new Thickness(8, 4, 8, 4);
        b.Focusable = false;
        return b;
    }

    // ---- crossbar ----

    void BuildNav()
    {
        nav.Children.Clear();
        nav.Children.Add(NavItem("Settings", "settings", current == -1, delegate { Select(-1); }));
        for (int i = 0; i < Docs.Count; i++)
        {
            int n = i;
            nav.Children.Add(NavItem(Docs[i].Name, Docs[i].Library ? Docs[i].Icon : "file", current == i, delegate { Select(n); }));
        }
        nav.Children.Add(NavItem("New list", "plus", false, delegate { EditList(null); }));
        SlideNav(true);
    }

    Button NavItem(string label, string icon, bool on, Action click)
    {
        var s = new StackPanel();
        s.Children.Add(new Border { Height = 64, Child = Ui.Icon(icon, on ? 56 : 40, on ? 1.5 : 1.7) });
        var t = Ui.Text(label, on ? 18 : 16);
        t.FontFamily = Editor.Face.FontFamily;
        t.FontWeight = Editor.Face.Weight;
        t.HorizontalAlignment = HorizontalAlignment.Center;
        t.Margin = new Thickness(0, 8, 0, 0);
        s.Children.Add(t);
        var b = Ui.Button(s, label, click);
        b.Width = 136;
        b.Height = 128;
        b.Padding = new Thickness(4);
        b.HorizontalContentAlignment = HorizontalAlignment.Center;
        b.Focusable = false;
        b.Opacity = on ? 1 : .72;
        return b;
    }

    void SlideNav(bool smooth)
    {
        double left = Math.Round(ActualWidth * .07) - 40, item = 136, all = nav.Children.Count * item, room = ActualWidth - left - 24;
        // Slide only as far as needed to keep the open list and its neighbour on screen.
        double x = left - Math.Max(0, Math.Min(all - room, (current + 3) * item - room));
        navShift.BeginAnimation(TranslateTransform.XProperty, smooth && IsLoaded ? new DoubleAnimation(x, TimeSpan.FromMilliseconds(220)) { EasingFunction = new CubicEase() } : null);
        if (!smooth || !IsLoaded) navShift.X = x;
    }

    public void Select(int i, bool sound = true)
    {
        CloseSide();
        current = i;
        if (sound) Sound.Play("list");
        backdrop.Goal = (i + 1) * 2.33;
        Editor.Visibility = i < 0 ? Visibility.Collapsed : Visibility.Visible;
        settings.Visibility = i < 0 ? Visibility.Visible : Visibility.Collapsed;
        BuildNav();
        if (i < 0) BuildSettings(0);
        else { Editor.Doc = Docs[i]; Editor.Focus(); }
        Title = (i < 0 ? "Settings" : Docs[i].Name) + " - Crossbar";
        ShowState();
    }

    void ShowState()
    {
        var d = Doc;
        state.Text = problem ?? (d == null ? "Lists are kept in " + Home : d.Library ? (d.Dirty ? "Saving" : "Saved") : d.Path + (d.Dirty ? "  (not saved, press Ctrl+S)" : ""));
        position.Text = d == null ? "" : "Line " + (d.Caret.Row + 1) + ", column " + (d.Caret.Col + 1);
    }

    // ---- settings ----

    void Restyle()
    {
        FontFamily family = null;
        if (font == 3)
        {
            string file = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), @"Microsoft\Windows\Fonts\Harmond-ExtraBoldExpanded.otf");
            if (File.Exists(file)) family = Fonts.GetFontFamilies(new Uri(file)).FirstOrDefault();
        }
        if (family == null) family = new FontFamily(new[] { "Segoe UI Variable Display, Segoe UI Variable, Segoe UI", "Century Gothic, Segoe UI", "Gill Sans MT, Segoe UI", "Bodoni MT, Georgia" }[font]);
        Editor.Face = new Typeface(family, FontStyles.Normal, font == 0 ? FontWeights.SemiBold : font == 1 ? FontWeights.Bold : FontWeights.Normal, FontStretches.Normal);
        Editor.Fit = fontFit[font];
        if (current >= 0 && Editor.Doc != null) Editor.Restyle();
    }

    void BuildSettings(int focus)
    {
        var s = new StackPanel { MaxWidth = 720, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(Math.Round(Math.Max(ActualWidth, 560) * .07) - 14, 16, 24, 24) };
        s.Width = Math.Min(720, Math.Max(ActualWidth, 560) * .86);
        Action<string, string, Action> add = (label, value, act) =>
        {
            int n = s.Children.Count;
            var b = Ui.Row(label, value, 28, delegate { act(); Sound.Play("move"); SaveIndex(); BuildSettings(n); });
            foreach (TextBlock t in ((DockPanel)b.Content).Children) { t.FontFamily = Editor.Face.FontFamily; t.FontWeight = Editor.Face.Weight; }
            b.Height = 60;
            s.Children.Add(b);
        };
        add("Font", fontNames[font], delegate { font = (font + 1) % 4; Restyle(); BuildNav(); });
        add("Text size", Math.Round(Editor.Zoom * 100) + "%", delegate { Editor.Zoom = Editor.Zoom >= 1.55 ? .6 : Math.Round(Editor.Zoom + .2, 1); });
        add("Key sounds", Sound.Keys ? "On" : "Off", delegate { Sound.Keys = !Sound.Keys; });
        add("Music", new[] { "Off", "Quiet", "Louder" }[music], delegate { music = (music + 1) % 3; Sound.Music = MusicLevel; });
        var cups = new[] { bronze + " bronze", silver + " silver", gold + " gold" }.Where(t => t[0] != '0' || t[1] != ' ').ToArray();
        add("Trophies", cups.Length == 0 ? "Finish a list to win one" : string.Join(", ", cups), delegate { });
        settings.Content = s;
        Dispatcher.BeginInvoke(new Action(() => s.Children[focus].Focus()), DispatcherPriority.Loaded);
    }

    void Resize(double by)
    {
        Editor.Zoom = by == 0 ? 1 : Math.Max(.4, Math.Min(2, Math.Round(Editor.Zoom + by, 1)));
        if (current >= 0) Editor.Restyle(); else BuildSettings(1);
        SaveIndex();
    }

    // ---- side panel ----

    void OpenSide(string title, Action<StackPanel> fill, UIElement focus = null)
    {
        var s = new StackPanel { Margin = new Thickness(20, 60, 20, 20) };
        var head = Ui.Text(title, 24);
        head.FontWeight = FontWeights.SemiBold;
        head.Margin = new Thickness(14, 0, 0, 16);
        s.Children.Add(head);
        fill(s);
        side.Child = new ScrollViewer { Content = s, VerticalScrollBarVisibility = ScrollBarVisibility.Hidden, Focusable = false };
        KeyboardNavigation.SetDirectionalNavigation(side, KeyboardNavigationMode.Cycle);
        KeyboardNavigation.SetTabNavigation(side, KeyboardNavigationMode.Cycle);
        if (side.Visibility != Visibility.Visible)
        {
            side.Visibility = Visibility.Visible;
            keys.Visibility = position.Visibility = Visibility.Hidden; // the panel covers them
            var move = new TranslateTransform();
            side.RenderTransform = move;
            var ease = new CubicEase();
            move.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(32, 0, TimeSpan.FromMilliseconds(160)) { EasingFunction = ease });
            side.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(160)));
            Sound.Play("move");
        }
        Dispatcher.BeginInvoke(new Action(() => { if (focus != null) focus.Focus(); else s.MoveFocus(new TraversalRequest(FocusNavigationDirection.First)); }), DispatcherPriority.Loaded);
    }

    void CloseSide()
    {
        if (side.Visibility != Visibility.Visible) return;
        side.Visibility = Visibility.Collapsed;
        keys.Visibility = position.Visibility = Visibility.Visible;
        side.Child = null;
        if (current >= 0) Editor.Focus();
    }

    void OpenOptions()
    {
        var d = Doc;
        OpenSide(d == null ? "Options" : d.Name, s =>
        {
            Action<string, string, Action> add = (label, key, act) => s.Children.Add(Ui.Row(label, key, 16, delegate { CloseSide(); act(); }));
            Action gap = delegate { s.Children.Add(new Border { Height = 1, Background = new SolidColorBrush(Color.FromArgb(40, 255, 255, 255)), Margin = new Thickness(14, 8, 14, 8) }); };
            add("New list", "Ctrl N", delegate { EditList(null); });
            add("Open file", "Ctrl O", OpenDialog);
            if (d == null) return;
            if (d.Library)
            {
                add("Save a copy", "Ctrl Shift S", delegate { SaveAs(d); });
                add("Rename or change icon", "F2", delegate { EditList(d); });
                add("Delete list", "", delegate { DeleteList(d); });
            }
            else
            {
                add("Save", "Ctrl S", delegate { Save(d); });
                add("Save as", "Ctrl Shift S", delegate { SaveAs(d); });
                add("Close file", "Ctrl W", delegate { CloseFile(d); });
            }
            gap();
            add("Tick box on or off", "Ctrl T", Editor.ToggleBox);
            add("Move line up", "Alt Up", delegate { Editor.MoveLine(-1); });
            add("Move line down", "Alt Down", delegate { Editor.MoveLine(1); });
            gap();
            add("Undo", "Ctrl Z", Editor.Undo);
            add("Cut", "Ctrl X", Editor.Cut);
            add("Copy", "Ctrl C", delegate { Editor.Copy(); });
            add("Paste", "Ctrl V", Editor.Paste);
            add("Select all", "Ctrl A", Editor.SelectAll);
        });
    }

    static TextBox Field(StackPanel s, string label, string value)
    {
        var t = Ui.Text(label, 14, Ui.Dim);
        t.Margin = new Thickness(14, 0, 0, 4);
        var box = new TextBox { Text = value, Margin = new Thickness(0, 0, 0, 16) };
        AutomationProperties.SetName(box, label);
        box.GotKeyboardFocus += delegate { box.SelectAll(); };
        s.Children.Add(t);
        s.Children.Add(box);
        return box;
    }

    void OpenSearch()
    {
        string sel = Doc != null && Doc.HasSelection && Doc.Start.Row == Doc.End.Row ? Doc.Selected : lastFind;
        TextBox find = null;
        OpenSide("Search", s =>
        {
            find = Field(s, "Find in every list", sel);
            var with = Field(s, "Replace with", "");
            var results = new StackPanel();
            if (Doc != null)
            {
                s.Children.Add(Ui.Row("Find next", "F3", 16, delegate { FindNext(); }));
                s.Children.Add(Ui.Row("Replace all in " + Doc.Name, "", 16, delegate
                {
                    if (lastFind == "") return;
                    int n = Doc.ReplaceAll(lastFind, with.Text.Replace("\r", "").Replace("\n", ""));
                    if (n > 0) { Editor.Refresh(); autosave.Start(); }
                    problem = n == 0 ? "\"" + lastFind + "\" is not in " + Doc.Name : "Replaced " + n;
                    Show(results);
                    ShowState();
                }));
            }
            s.Children.Add(results);
            find.TextChanged += delegate { lastFind = find.Text; Show(results); };
            find.KeyDown += (o, e) => { if (e.Key == Key.Enter) { e.Handled = true; FindNext(); } };
            lastFind = sel;
            Show(results);
        }, null);
        Dispatcher.BeginInvoke(new Action(() => find.Focus()), DispatcherPriority.Input);
    }

    void Show(StackPanel results)
    {
        results.Children.Clear();
        if (lastFind == "") return;
        var hits = Docs.SelectMany(d => d.Lines.Select((l, r) => new { d, r, l.Text, c = l.Text.IndexOf(lastFind, StringComparison.CurrentCultureIgnoreCase) })).Where(h => h.c >= 0).Take(51).ToList();
        var count = Ui.Text(hits.Count == 0 ? "Nothing found" : hits.Count > 50 ? "First 50 lines" : hits.Count == 1 ? "1 line" : hits.Count + " lines", 14, Ui.Dim);
        count.Margin = new Thickness(14, 16, 0, 4);
        results.Children.Add(count);
        foreach (var h in hits.Take(50))
        {
            var row = new StackPanel();
            row.Children.Add(Ui.Text(h.Text.Substring(Math.Max(0, h.c - 20)).Trim(), 18));
            row.Children.Add(Ui.Text(h.d.Name, 13, Ui.Dim));
            results.Children.Add(Ui.Button(row, h.Text, delegate
            {
                if (h.r >= h.d.Lines.Count) return;
                h.d.MoveTo(h.d.Clamp(new Pos(h.r, h.c)));
                h.d.MoveTo(h.d.Clamp(new Pos(h.r, h.c + lastFind.Length)), true);
                Select(Docs.IndexOf(h.d));
            }));
        }
    }

    void FindNext()
    {
        if (Doc == null || lastFind == "") { OpenSearch(); return; }
        if (Doc.FindNext(lastFind)) { problem = null; Editor.Refresh(); }
        else problem = "\"" + lastFind + "\" is not in " + Doc.Name;
        ShowState();
    }

    void EditList(Doc d)
    {
        string icon = d == null ? "check" : d.Icon;
        TextBox name = null;
        OpenSide(d == null ? "New list" : "Edit list", s =>
        {
            name = Field(s, "Name", d == null ? "" : d.Name);
            var grid = new UniformGrid { Columns = 4, Margin = new Thickness(0, 0, 0, 16) };
            foreach (var key in Ui.Icons.Keys.Take(12))
            {
                string k = key;
                Button b = null;
                b = Ui.Button(Ui.Icon(k, 32), "Icon " + k, delegate
                {
                    icon = k;
                    foreach (Button other in grid.Children) other.Background = Brushes.Transparent;
                    b.Background = new SolidColorBrush(Color.FromArgb(60, 255, 255, 255));
                });
                if (k == icon) b.Background = new SolidColorBrush(Color.FromArgb(60, 255, 255, 255));
                b.HorizontalContentAlignment = HorizontalAlignment.Center;
                b.Height = 64;
                grid.Children.Add(b);
            }
            s.Children.Add(grid);
            Action done = delegate
            {
                string error = SaveList(d, name.Text.Trim(), icon);
                if (error == null) return;
                Ask.Show(this, backdrop.Dark, "Pick another name", error, "OK");
                name.Focus();
            };
            name.KeyDown += (o, e) => { if (e.Key == Key.Enter) { e.Handled = true; done(); } };
            var ok = Ui.Button(new TextBlock { Text = d == null ? "Create list" : "Save changes", FontSize = 16 }, d == null ? "Create list" : "Save changes", done);
            ok.Background = Brushes.White;
            ok.Foreground = new SolidColorBrush(Color.FromRgb(0x1A, 0x1D, 0x2B));
            ok.HorizontalContentAlignment = HorizontalAlignment.Center;
            s.Children.Add(ok);
        }, null);
        Dispatcher.BeginInvoke(new Action(() => name.Focus()), DispatcherPriority.Input);
    }

    /// Creates or renames a list. Returns what is wrong, or null.
    public string SaveList(Doc d, string name, string icon)
    {
        if (name == "" || name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 || name.EndsWith(".")) return "A name needs at least one letter and none of these: \\ / : * ? \" < > |";
        string path = Path.Combine(Home, name + ".txt");
        bool same = d != null && string.Equals(path, d.Path, StringComparison.OrdinalIgnoreCase);
        if (!same && File.Exists(path)) return "You already have a list called " + name + ".";
        try
        {
            if (d == null)
            {
                d = new Doc();
                d.Load("[ ] ");
                TextFile.Write(path, "[ ] ", d.Encoding);
                int at = Docs.FindLastIndex(x => x.Library) + 1;
                Docs.Insert(at, d);
                if (current >= at) current++;
            }
            else if (path != d.Path && File.Exists(d.Path)) File.Move(d.Path, path);
            d.Stamp = File.GetLastWriteTimeUtc(path);
        }
        catch (Exception ex) { return ex.Message; }
        d.Library = true;
        d.Name = name;
        d.Path = path;
        d.Icon = icon;
        Select(Docs.IndexOf(d));
        SaveIndex();
        return null;
    }

    void DeleteList(Doc d)
    {
        if (Ask.Show(this, backdrop.Dark, "Delete " + d.Name + "?", "It goes to the Recycle Bin, so you can still get it back from there.", "Delete list", "Keep it") != 0) return;
        try { if (File.Exists(d.Path)) Microsoft.VisualBasic.FileIO.FileSystem.DeleteFile(d.Path, Microsoft.VisualBasic.FileIO.UIOption.OnlyErrorDialogs, Microsoft.VisualBasic.FileIO.RecycleOption.SendToRecycleBin); }
        catch (Exception ex) { Tell("Could not delete " + d.Name, ex.Message); return; }
        Remove(d);
        SaveIndex();
    }

    void Remove(Doc d)
    {
        int i = Docs.IndexOf(d);
        Docs.RemoveAt(i);
        Select(Docs.Count == 0 ? -1 : Math.Min(i, Docs.Count - 1));
    }

    // ---- trophies ----

    void Trophy()
    {
        int n = Doc.DoneCount, tier = n < 5 ? 0 : n < 10 ? 1 : 2;
        if (tier == 0) bronze++; else if (tier == 1) silver++; else gold++;
        SaveIndex();
        Sound.Play("trophy");
        var metal = new[] { Color.FromRgb(0xD0, 0x8A, 0x55), Color.FromRgb(0xC9, 0xD2, 0xDC), Color.FromRgb(0xF0, 0xC2, 0x4B) }[tier];
        var cup = new System.Windows.Shapes.Path {
            Data = Geometry.Parse("M13,6 H35 V16 C35,25 30,29 26.5,30 V35 H32 V40 H16 V35 H21.5 V30 C18,29 13,25 13,16 Z M13,10 H8 C8,17 10,21 14.5,22 M35,10 H40 C40,17 38,21 33.5,22"),
            Fill = new SolidColorBrush(metal), Stroke = new SolidColorBrush(metal), StrokeThickness = 2.4, Width = 48, Height = 44 };
        cup.Fill = new GeometryFill(metal).Brush;
        var words = new StackPanel { Margin = new Thickness(16, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
        var head = Ui.Text(new[] { "Bronze", "Silver", "Gold" }[tier] + " trophy", 20);
        head.FontWeight = FontWeights.SemiBold;
        words.Children.Add(head);
        words.Children.Add(Ui.Text(Doc.Name + " finished, " + n + " of " + n, 15, Ui.Dim));
        var row = new StackPanel { Orientation = Orientation.Horizontal };
        row.Children.Add(cup);
        row.Children.Add(words);
        toast.Child = row;
        toast.Visibility = Visibility.Visible;
        var move = new TranslateTransform();
        toast.RenderTransform = move;
        move.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(40, 0, TimeSpan.FromMilliseconds(220)) { EasingFunction = new CubicEase() });
        toast.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(220)));
        toastTimer.Stop();
        toastTimer.Start();
    }

    /// Flat metal with one hard highlight.
    class GeometryFill
    {
        public readonly Brush Brush;
        public GeometryFill(Color c)
        {
            var light = Color.FromRgb((byte)Math.Min(255, c.R + 34), (byte)Math.Min(255, c.G + 34), (byte)Math.Min(255, c.B + 34));
            Brush = new LinearGradientBrush(new GradientStopCollection { new GradientStop(light, 0), new GradientStop(light, .42), new GradientStop(c, .42), new GradientStop(c, 1) }, new Point(0, 0), new Point(1, 0));
        }
    }

    // ---- files ----

    void Tell(string title, string detail) { Ask.Show(this, backdrop.Dark, title, detail, "OK"); }

    public void OpenFile(string name)
    {
        try
        {
            name = Path.GetFullPath(name);
            int open = Docs.FindIndex(x => string.Equals(x.Path, name, StringComparison.OrdinalIgnoreCase));
            if (open >= 0) { Select(open); return; }
            var d = new Doc { Name = Path.GetFileName(name), Path = name };
            if (File.Exists(name) || Directory.Exists(name))
            {
                var f = TextFile.Read(name);
                d.Encoding = f.Encoding;
                d.Load(f.Text);
                d.Stamp = File.GetLastWriteTimeUtc(name);
            }
            else
            {
                if (Ask.Show(this, backdrop.Dark, "Create " + d.Name + "?", name + " does not exist yet.", "Create file", "Cancel") != 0) return;
                d.Load("");
            }
            Docs.Add(d);
            Select(Docs.Count - 1);
        }
        catch (Exception ex) { Tell("Could not open " + Path.GetFileName(name), ex.Message); }
    }

    void OpenDialog()
    {
        var d = new Microsoft.Win32.OpenFileDialog { Filter = Filter };
        if (d.ShowDialog(this) == true) OpenFile(d.FileName);
    }

    public bool Save(Doc d) { return SaveTo(d, d.Path, true); }

    bool SaveAs(Doc d)
    {
        var s = new Microsoft.Win32.SaveFileDialog { Filter = Filter, DefaultExt = "txt", FileName = Path.GetFileName(d.Path) };
        if (!d.Library) s.InitialDirectory = Path.GetDirectoryName(d.Path);
        return s.ShowDialog(this) == true && SaveTo(d, s.FileName, !d.Library || string.Equals(s.FileName, d.Path, StringComparison.OrdinalIgnoreCase));
    }

    bool SaveTo(Doc d, string name, bool adopt)
    {
        string text = d.Text;
        var enc = d.Encoding;
        try
        {
            if (name == d.Path && File.Exists(name) && File.GetLastWriteTimeUtc(name) != d.Stamp &&
                Ask.Show(this, backdrop.Dark, d.Name + " changed somewhere else", "Another program saved this file after you opened it. Saving now replaces that version with yours.", "Save mine", "Cancel") != 0) return false;
            if (!TextFile.CanEncode(text, enc))
            {
                if (Ask.Show(this, backdrop.Dark, "Save as UTF-8?", "This file uses an older encoding (" + enc.EncodingName + ") that cannot store some of the characters you typed. UTF-8 keeps them all.", "Save as UTF-8", "Cancel") != 0) return false;
                enc = new UTF8Encoding(false);
            }
            TextFile.Write(name, text, enc);
        }
        catch (Exception ex) { Tell("Could not save " + Path.GetFileName(name), ex.Message + "\n\nYour text is still open here."); return false; }
        if (adopt)
        {
            d.Path = name;
            if (!d.Library) d.Name = Path.GetFileName(name);
            d.Encoding = enc;
            d.Stamp = File.GetLastWriteTimeUtc(name);
            d.MarkSaved(text);
            BuildNav();
        }
        Sound.Play("enter");
        ShowState();
        return true;
    }

    bool OkToClose(Doc d)
    {
        if (d.Library || !d.Dirty) return true;
        Select(Docs.IndexOf(d), false);
        int a = Ask.Show(this, backdrop.Dark, "Save changes to " + d.Name + "?", "Your changes are lost if you do not save them.", "Save", "Do not save", "Cancel");
        return a == 0 ? Save(d) : a == 1;
    }

    void CloseFile(Doc d) { if (!d.Library && OkToClose(d)) Remove(d); }

    /// Saves every changed list. Returns false if one could not be written.
    public bool SaveLists()
    {
        problem = null;
        foreach (var d in Docs.Where(x => x.Library && x.Dirty))
            try
            {
                // If the file changed outside Crossbar, keep that version next to ours.
                if (File.Exists(d.Path) && File.GetLastWriteTimeUtc(d.Path) != d.Stamp)
                    File.Copy(d.Path, Path.Combine(Home, d.Name + " (other version " + DateTime.Now.ToString("yyyy-MM-dd HH.mm.ss") + ").txt"), true);
                string text = d.Text;
                if (!TextFile.CanEncode(text, d.Encoding)) d.Encoding = new UTF8Encoding(false);
                TextFile.Write(d.Path, text, d.Encoding);
                d.Stamp = File.GetLastWriteTimeUtc(d.Path);
                d.MarkSaved(text);
            }
            catch (Exception ex) { problem = "Could not save " + d.Name + ": " + ex.Message; }
        return problem == null;
    }

    /// Picks up files that another program changed while Crossbar was in the background.
    void Reload()
    {
        foreach (var d in Docs.Where(x => !x.Dirty))
            try
            {
                if (!File.Exists(d.Path) || File.GetLastWriteTimeUtc(d.Path) == d.Stamp) continue;
                var stamp = File.GetLastWriteTimeUtc(d.Path);
                var f = TextFile.Read(d.Path);
                d.Encoding = f.Encoding;
                d.Load(f.Text);
                d.Stamp = stamp;
                if (d == Doc) Editor.Doc = d;
            }
            catch (Exception ex) { problem = "Could not reload " + d.Name + ": " + ex.Message; }
        ShowState();
    }

    string IndexPath { get { return Path.Combine(Home, "crossbar.ini"); } }

    void LoadHome()
    {
        bool first = !Directory.Exists(Home);
        Directory.CreateDirectory(Home);
        var icons = new List<string[]>();
        string last = "";
        if (first)
        {
            foreach (var n in new[] { "Tonight|check", "To watch|tv", "Thoughts|note" })
            {
                icons.Add(n.Split('|'));
                TextFile.Write(Path.Combine(Home, n.Split('|')[0] + ".txt"), n.StartsWith("Thoughts") ? "" : "[ ] ", new UTF8Encoding(false));
            }
        }
        else if (File.Exists(IndexPath))
            foreach (var line in File.ReadAllLines(IndexPath))
            {
                int eq = line.IndexOf('='), n;
                if (eq < 0) continue;
                string k = line.Substring(0, eq), v = line.Substring(eq + 1);
                double z;
                if (k == "list") icons.Add(new[] { v.Substring(v.IndexOf('|') + 1), v.Split('|')[0] });
                else if (k == "last") last = v;
                else if (k == "zoom") { if (double.TryParse(v, NumberStyles.Float, CultureInfo.InvariantCulture, out z)) Editor.Zoom = Math.Max(.4, Math.Min(2, z)); }
                else if (int.TryParse(v, out n))
                    switch (k)
                    {
                        case "font": font = Math.Abs(n) % 4; break;
                        case "music": music = Math.Abs(n) % 3; break;
                        case "keys": Sound.Keys = n != 0; break;
                        case "bronze": bronze = n; break;
                        case "silver": silver = n; break;
                        case "gold": gold = n; break;
                        case "width": Width = Math.Max(MinWidth, Math.Min(SystemParameters.WorkArea.Width, n)); break;
                        case "height": Height = Math.Max(MinHeight, Math.Min(SystemParameters.WorkArea.Height, n)); break;
                        case "max": if (n == 1) { WindowState = WindowState.Maximized; root.Margin = new Thickness(7); } break;
                    }
            }
        var found = Directory.GetFiles(Home, "*.txt").ToDictionary(p => Path.GetFileNameWithoutExtension(p), p => p, StringComparer.OrdinalIgnoreCase);
        foreach (var name in icons.Select(i => i[0]).Concat(found.Keys.OrderBy(k => k)).Distinct(StringComparer.OrdinalIgnoreCase).ToList())
        {
            string path;
            if (!found.TryGetValue(name, out path)) continue;
            var icon = icons.FirstOrDefault(i => string.Equals(i[0], name, StringComparison.OrdinalIgnoreCase));
            var d = new Doc { Name = Path.GetFileNameWithoutExtension(path), Path = path, Library = true, Icon = icon == null ? "note" : icon[1] };
            try { var f = TextFile.Read(path); d.Encoding = f.Encoding; d.Load(f.Text); d.Stamp = File.GetLastWriteTimeUtc(path); }
            catch (Exception ex) { problem = "Could not open " + d.Name + ": " + ex.Message; continue; }
            d.Rewarded = d.AllDone;
            d.MoveTo(new Pos(d.Lines.Count - 1, d.Lines[d.Lines.Count - 1].Text.Length));
            if (d.Name == last) current = Docs.Count;
            Docs.Add(d);
        }
        if (first) SaveIndex();
    }

    void SaveIndex()
    {
        try
        {
            var d = Doc;
            File.WriteAllLines(IndexPath, new[] {
                "font=" + font, "zoom=" + Editor.Zoom.ToString(CultureInfo.InvariantCulture), "music=" + music, "keys=" + (Sound.Keys ? 1 : 0),
                "bronze=" + bronze, "silver=" + silver, "gold=" + gold,
                "width=" + Math.Ceiling(WindowState == WindowState.Normal ? Width : RestoreBounds.Width), "height=" + Math.Ceiling(WindowState == WindowState.Normal ? Height : RestoreBounds.Height),
                "max=" + (WindowState == WindowState.Maximized ? 1 : 0), "last=" + (d != null && d.Library ? d.Name : "") }
                .Concat(Docs.Where(x => x.Library).Select(x => "list=" + x.Icon + "|" + x.Name)));
        }
        catch (SystemException) { } // preferences only, the lists themselves are separate files
    }

    /// Asks about everything unsaved. False means stay open.
    public bool ReadyToClose()
    {
        while (!SaveLists())
        {
            int a = Ask.Show(this, backdrop.Dark, "A list could not be saved", problem, "Try again", "Close anyway", "Cancel");
            if (a == 1) break;
            if (a == 2) return false;
        }
        SaveIndex();
        return Docs.ToList().All(OkToClose);
    }

    protected override void OnClosing(System.ComponentModel.CancelEventArgs e)
    {
        base.OnClosing(e);
        e.Cancel = !ReadyToClose();
    }

    // ---- keys ----

    void Shortcut(object sender, KeyEventArgs e)
    {
        var m = Keyboard.Modifiers;
        e.Handled = Shortcut(e.Key == Key.System ? e.SystemKey : e.Key, (m & ModifierKeys.Control) != 0, (m & ModifierKeys.Shift) != 0, (m & ModifierKeys.Alt) != 0);
    }

    public bool Shortcut(Key key, bool ctrl, bool shift, bool alt)
    {
        var d = Doc;
        if (alt && !ctrl)
        {
            if (key == Key.Left || key == Key.Right) Turn(key == Key.Right ? 1 : -1);
            else if ((key == Key.Up || key == Key.Down) && d != null && Editor.IsKeyboardFocused) Editor.MoveLine(key == Key.Up ? -1 : 1);
            else return false;
            return true;
        }
        if (alt) return false; // AltGr types characters
        if (key == Key.Escape && side.Visibility == Visibility.Visible) { CloseSide(); return true; }
        if (key == Key.F1) { if (side.Visibility == Visibility.Visible) CloseSide(); else OpenOptions(); return true; }
        if (key == Key.F3) { FindNext(); return true; }
        if (key == Key.F2 && d != null && d.Library) { EditList(d); return true; }
        if (d == null && side.Visibility != Visibility.Visible && (key == Key.Left || key == Key.Right)) { Turn(key == Key.Right ? 1 : -1); return true; }
        if (!ctrl) return false;
        switch (key)
        {
            case Key.N: EditList(null); return true;
            case Key.O: OpenDialog(); return true;
            case Key.S: if (d == null) return true; if (shift) SaveAs(d); else if (d.Library) { SaveLists(); ShowState(); } else Save(d); return true;
            case Key.W: if (d != null && !d.Library) CloseFile(d); return true;
            case Key.F: case Key.H: OpenSearch(); return true;
            case Key.T: if (d != null) Editor.ToggleBox(); return true;
            case Key.PageUp: Turn(-1); return true;
            case Key.PageDown: Turn(1); return true;
            case Key.Tab: Turn(shift ? -1 : 1); return true;
            case Key.OemPlus: case Key.Add: Resize(.1); return true;
            case Key.OemMinus: case Key.Subtract: Resize(-.1); return true;
            case Key.D0: case Key.NumPad0: Resize(0); return true;
        }
        return false;
    }

    void Turn(int by) { Select((current + 1 + by + Docs.Count + 1) % (Docs.Count + 1) - 1); }
}

static class Program
{
    [DllImport("user32.dll")] static extern bool AllowSetForegroundWindow(int pid);

    [STAThread]
    static void Main(string[] args)
    {
        // CROSSBAR_HOME lets tests run without touching the real lists.
        string home = Environment.GetEnvironmentVariable("CROSSBAR_HOME") ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "Crossbar");
        // Joining covers callers that forget to quote a path with spaces.
        string path = args.Length == 0 ? "" : Path.GetFullPath(string.Join(" ", args));
        string id = "Crossbar-" + Environment.UserName + "-" + home.ToLowerInvariant().Aggregate(17, (h, c) => unchecked(h * 31 + c)).ToString("x");
        bool first;
        using (new Mutex(true, id, out first))
        {
            if (!first)
            {
                // Already running: hand the file over, so two copies never write the same lists.
                try
                {
                    using (var pipe = new NamedPipeClientStream(".", id, PipeDirection.Out))
                    {
                        pipe.Connect(4000);
                        AllowSetForegroundWindow(-1);
                        using (var w = new StreamWriter(pipe)) w.Write(path);
                    }
                }
                catch (Exception) { MessageBox.Show("Crossbar is already running but not answering. Close it and try again.", "Crossbar"); }
                return;
            }
            var app = new Application { ShutdownMode = ShutdownMode.OnMainWindowClose };
            var window = new MainWindow(home);
            app.MainWindow = window;
            app.DispatcherUnhandledException += (s, e) =>
            {
                e.Handled = true;
                window.SaveLists();
                Ask.Show(window, Color.FromRgb(40, 20, 40), "Something went wrong", e.Exception.Message + "\n\nYour text is still open. Save it before you go on.", "OK");
            };
            app.SessionEnding += (s, e) => e.Cancel = !window.ReadyToClose();
            var server = new Thread(() =>
            {
                while (true)
                    try
                    {
                        using (var pipe = new NamedPipeServerStream(id, PipeDirection.In))
                        {
                            pipe.WaitForConnection();
                            string file = new StreamReader(pipe).ReadToEnd();
                            window.Dispatcher.BeginInvoke(new Action(() =>
                            {
                                if (window.WindowState == WindowState.Minimized) window.WindowState = WindowState.Normal;
                                window.Activate();
                                if (file != "" && window.OwnedWindows.Count == 0) window.OpenFile(file);
                            }));
                        }
                    }
                    catch (IOException) { Thread.Sleep(200); }
            }) { IsBackground = true };
            server.Start();
            window.Loaded += delegate { if (path != "") window.Dispatcher.BeginInvoke(new Action(() => window.OpenFile(path)), DispatcherPriority.Background); };
            app.Run(window);
        }
    }
}
