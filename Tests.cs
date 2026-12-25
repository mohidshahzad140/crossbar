using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows;
using System.Windows.Input;
using System.Windows.Threading;

/// Edits, saves and reopens files through the real window, in a throwaway folder. Run test.cmd.
static class Tests
{
    static int failed;
    static void Check(string name, bool ok) { Console.WriteLine((ok ? "ok    " : "FAIL  ") + name); if (!ok) failed++; }
    static byte[] Join(byte[] a, byte[] b) { return a.Concat(b).ToArray(); }
    static void Pump(int ms = 60)
    {
        var f = new DispatcherFrame();
        var t = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(ms) };
        t.Tick += delegate { t.Stop(); f.Continue = false; };
        t.Start();
        Dispatcher.PushFrame(f);
    }
    static void Type(MainWindow w, string s) { foreach (char c in s) if (c == '\n') w.Editor.Press(Key.Enter, false, false); else w.Editor.Type(c.ToString()); }

    [STAThread]
    static int Main()
    {
        string dir = Path.Combine(Path.GetTempPath(), "crossbar test " + Guid.NewGuid().ToString("N")), home = Path.Combine(dir, "lists");
        Directory.CreateDirectory(dir);
        string path = Path.Combine(dir, "my notes.txt");
        new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        // Sound: music must sit under the keys, and nothing may clip.
        var mix = new short[512];
        Func<double, int> peak = seconds => { int top = 0; for (int i = 0; i < seconds * 86; i++) { Sound.Render(mix); top = Math.Max(top, mix.Max(v => Math.Abs((int)v))); } return top; };
        Sound.Test("key");
        int key = peak(.3);
        Sound.TestMusic(.45);
        peak(8);
        int music = peak(8);
        Sound.TestMusic(0);
        peak(6);
        int after = peak(1);
        Console.WriteLine("      peak of 32767: key " + key + ", music " + music + ", after stop " + after);
        Check("sound levels", key > 3000 && key < 30000 && music > 300 && music < key && after < 20);
        Sound.Keys = false;
        var w = new MainWindow(home);
        w.Show();
        Pump();
        Check("first run makes three lists", string.Join(",", w.Docs.Select(d => d.Name)) == "Tonight,To watch,Thoughts");

        // ---- outside files keep their exact bytes ----
        var ansi = Encoding.Default;
        var cases = new[] {
            Tuple.Create("UTF-8", (Encoding)new UTF8Encoding(false), "caf\u00e9 \u4f60\u597d \U0001F600"),
            Tuple.Create("UTF-8 BOM", (Encoding)new UTF8Encoding(true), "caf\u00e9"),
            Tuple.Create("UTF-16 LE", (Encoding)new UnicodeEncoding(false, true), "caf\u00e9 \u4f60"),
            Tuple.Create("UTF-16 BE", (Encoding)new UnicodeEncoding(true, true), "caf\u00e9 \u4f60"),
            Tuple.Create("ANSI", ansi, ansi.GetString(new byte[] { 0x63, 0xE9, 0x20 })) };
        foreach (var c in cases)
            foreach (string eol in new[] { "\r\n", "\n", "\r" })
            {
                string text = c.Item3 + eol + "[ ] two" + eol + eol + "[x] four", name = c.Item1 + " / " + eol.Replace("\r", "CR").Replace("\n", "LF");
                File.WriteAllBytes(path, Join(c.Item2.GetPreamble(), c.Item2.GetBytes(text)));
                w.OpenFile(path);
                Check(name + " opens clean", w.Doc.Text == text && !w.Doc.Dirty && w.Doc.Lines.Count == 4);
                w.Editor.Press(Key.End, true, false);
                Type(w, "\nx");
                Check(name + " edit is noticed", w.Doc.Dirty);
                w.Save(w.Doc);
                Check(name + " saves exact bytes", !w.Doc.Dirty && File.ReadAllBytes(path).SequenceEqual(Join(c.Item2.GetPreamble(), c.Item2.GetBytes(text + eol + "[ ] x"))));
                w.Shortcut(Key.W, true, false, false);
            }
        string mixed = "a\r\nb\nc\rd\ne\n";
        File.WriteAllText(path, mixed);
        w.OpenFile(path);
        w.Editor.Press(Key.Home, true, false);
        Type(w, "X");
        w.Save(w.Doc);
        Check("mixed line endings survive an edit", File.ReadAllText(path) == "X" + mixed);
        w.Editor.MoveLine(1);
        Check("moving a line keeps endings in place", w.Doc.Text == "b\r\nXa\nc\rd\ne\n");
        w.Editor.Undo();
        w.Editor.Undo();
        Check("undo goes past a save", w.Doc.Text == mixed && w.Doc.Dirty);
        w.Editor.Redo();
        Check("redo", w.Doc.Text == "X" + mixed && !w.Doc.Dirty);
        w.Editor.SelectAll();
        Check("select all", w.Doc.Selected == "Xa\r\nb\r\nc\r\nd\r\ne\r\n");
        w.Editor.Press(Key.Delete, false, false);
        Check("delete selection", w.Doc.Text == "");
        w.Editor.Undo();
        Check("undo delete", w.Doc.Text == "X" + mixed);
        Check("replace all", w.Doc.ReplaceAll("B", "bee") == 1 && w.Doc.Text.Contains("bee"));
        w.Editor.Undo();
        w.Shortcut(Key.W, true, false, false);

        File.WriteAllBytes(path, new byte[] { 0x4D, 0x5A, 0, 0, 0xFF, 0xD8 });
        bool refused = false;
        try { TextFile.Read(path); } catch (IOException) { refused = true; }
        Check("binary file is refused", refused);
        Check("ANSI limits are noticed", !TextFile.CanEncode("\u4f60", Encoding.GetEncoding(1252)));

        string big = string.Concat(Enumerable.Range(1, 20000).Select(i => "line " + i + "\r\n"));
        File.WriteAllText(path, big);
        var clock = System.Diagnostics.Stopwatch.StartNew();
        w.OpenFile(path);
        w.Editor.Press(Key.End, true, false);
        Pump(1);
        long open = clock.ElapsedMilliseconds;
        clock.Restart();
        for (int i = 0; i < 20; i++) { w.Editor.Type("a"); w.Editor.UpdateLayout(); }
        Console.WriteLine("      20,000 lines: open " + open + " ms, " + clock.ElapsedMilliseconds / 20.0 + " ms per key");
        Check("20,000 lines stay whole", w.Doc.Text == big + new string('a', 20));
        w.Save(w.Doc);
        w.Shortcut(Key.W, true, false, false);

        // ---- editing ----
        w.Select(0, false);
        int trophies = 0;
        w.Editor.ListFinished += delegate { trophies++; };
        Type(w, "milk\neggs\nbread");
        Check("Enter keeps making tick boxes", w.Doc.Text == "[ ] milk\r\n[ ] eggs\r\n[ ] bread");
        w.Editor.Press(Key.Up, false, false);
        w.Editor.Press(Key.End, false, false);
        Check("up arrow moves a line", w.Doc.Caret.Row == 1 && w.Doc.Caret.Col == 4);
        w.Editor.Tick(0);
        w.Editor.Press(Key.Home, true, false);
        w.Editor.Press(Key.Enter, false, false);
        Check("new line above a ticked one is not ticked", w.Doc.Text.StartsWith("[ ] \r\n[x] milk"));
        w.Editor.Undo();
        w.Editor.Tick(1);
        Check("no trophy early", trophies == 0);
        w.Editor.Tick(2);
        w.Editor.Tick(2);
        w.Editor.Tick(2);
        Check("one trophy per finished list", trophies == 1);
        w.Editor.Press(Key.End, true, false);
        Type(w, "\n\U0001F600");
        w.Editor.Press(Key.Back, false, false);
        Check("backspace removes a whole emoji", w.Doc.Lines[3].Text == "");
        w.Editor.Press(Key.Back, false, false);
        Check("backspace joins lines", w.Doc.Lines.Count == 3 && w.Doc.Lines[2].Text == "bread");
        Type(w, " and a very long line that has to wrap around because the letters are so big on this screen");
        Pump();
        w.Editor.Press(Key.Up, false, false);
        Check("up arrow moves inside a wrapped line", w.Doc.Caret.Row == 2);
        w.Editor.Undo();
        Check("typing undoes in one step", w.Doc.Lines[2].Text == "bread");

        // ---- lists save themselves ----
        string file = Path.Combine(home, "Tonight.txt");
        Pump(1000);
        Check("autosave", File.ReadAllText(file) == "[x] milk\r\n[x] eggs\r\n[x] bread");
        Check("new list", w.SaveList(null, "Games", "game") == null && w.Doc.Name == "Games" && File.Exists(Path.Combine(home, "Games.txt")));
        Check("same name is refused", w.SaveList(null, "games", "game") != null);
        Check("bad name is refused", w.SaveList(null, "a/b", "game") != null && w.SaveList(null, "", "game") != null);
        Type(w, "Okami");
        Check("rename", w.SaveList(w.Doc, "PS2 games", "star") == null && !File.Exists(Path.Combine(home, "Games.txt")));
        w.SaveLists();
        Check("renamed list keeps its text", File.ReadAllText(Path.Combine(home, "PS2 games.txt")) == "[ ] Okami");
        w.Select(0, false);
        Type(w, "!");
        File.WriteAllText(file, "from another program");
        File.SetLastWriteTimeUtc(file, DateTime.UtcNow.AddMinutes(1));
        w.SaveLists();
        Check("outside change is kept as a copy", Directory.GetFiles(home, "Tonight (other version*").Any(f => File.ReadAllText(f) == "from another program") && File.ReadAllText(file).EndsWith("bread!"));

        Check("finds text in the current list", w.Doc.FindNext("EGGS") && w.Doc.Selected == "eggs");
        for (int i = 0; i < 12; i++) { w.Shortcut(Key.Right, false, false, true); Pump(5); }
        for (int i = 0; i < 4; i++) w.Shortcut(Key.OemPlus, true, false, false);
        w.Select(1, false);
        w.Close();
        Pump();

        w = new MainWindow(home);
        w.Show();
        Pump();
        Check("comes back to the same list and size", w.Doc.Name == "To watch" && Math.Abs(w.Editor.Zoom - 1.4) < .01);
        Check("comes back with all lists in order", string.Join(",", w.Docs.Select(d => d.Name)).StartsWith("Tonight,To watch,Thoughts,PS2 games"));
        Check("icon is remembered", w.Docs[3].Icon == "star");
        w.Close();
        Check("no temp files left", !Directory.GetFiles(dir, "*.tmp", SearchOption.AllDirectories).Any());
        Directory.Delete(dir, true);
        Console.WriteLine(failed == 0 ? "ALL PASSED" : failed + " FAILED");
        return failed;
    }
}
