using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows.Forms;

/// Opens, edits, saves and reopens files through the real window. Run test.cmd.
static class Tests
{
    static int failed;
    static void Check(string name, bool ok) { Console.WriteLine((ok ? "ok    " : "FAIL  ") + name); if (!ok) failed++; }
    static byte[] Join(byte[] a, byte[] b) { return a.Concat(b).ToArray(); }

    [STAThread]
    static int Main()
    {
        Application.EnableVisualStyles();
        string dir = Path.Combine(Path.GetTempPath(), "retro notepad test " + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        string path = Path.Combine(dir, "my notes.txt");
        var ansi = Encoding.Default;
        var cases = new[] {
            Tuple.Create("UTF-8", (Encoding)new UTF8Encoding(false), "caf\u00e9 \u4f60\u597d \U0001F600"),
            Tuple.Create("UTF-8 BOM", (Encoding)new UTF8Encoding(true), "caf\u00e9"),
            Tuple.Create("UTF-16 LE", (Encoding)new UnicodeEncoding(false, true), "caf\u00e9 \u4f60"),
            Tuple.Create("UTF-16 BE", (Encoding)new UnicodeEncoding(true, true), "caf\u00e9 \u4f60"),
            Tuple.Create("ANSI", ansi, ansi.GetString(new byte[] { 0x63, 0xE9, 0x20 })),
        };
        using (var form = new MainForm())
        {
            form.Show();
            foreach (var c in cases)
                foreach (string eol in new[] { "\r\n", "\n", "\r" })
                {
                    string text = c.Item3 + eol + "two" + eol + eol + "four";
                    string name = c.Item1 + " / " + eol.Replace("\r", "CR").Replace("\n", "LF");
                    File.WriteAllBytes(path, Join(c.Item2.GetPreamble(), c.Item2.GetBytes(text)));
                    form.OpenFile(path);
                    Check(name + " opens clean", form.Box.Text == text && !form.Dirty);
                    Check(name + " shows 4 lines", form.Box.GetLineFromCharIndex(text.Length) == 3);
                    form.SetWrap(true);
                    Check(name + " wrap keeps text", !form.Dirty && form.Position(text.Length) == "Ln 4, Col 5");
                    form.SetWrap(false);
                    Check(name + " unwrap keeps text", !form.Dirty && form.Position(text.Length) == "Ln 4, Col 5");
                    form.Box.Select(form.Box.TextLength, 0);
                    form.Box.Send(0x102, 13, 0); // press Enter
                    form.Box.Send(0x102, 'x', 0);
                    Check(name + " edit is noticed", form.Dirty);
                    form.Save();
                    Check(name + " saves exact bytes", !form.Dirty && File.ReadAllBytes(path).SequenceEqual(Join(c.Item2.GetPreamble(), c.Item2.GetBytes(text + eol + "x"))));
                }

            string mixed = "a\r\nb\nc\rd\ne\n";
            File.WriteAllText(path, mixed);
            form.OpenFile(path);
            form.Box.Select(0, 0);
            form.Box.Paste("X");
            form.Save();
            Check("mixed line endings survive an edit", File.ReadAllText(path) == "X" + mixed);
            form.Box.Undo();
            Check("undo after save", form.Box.Text == mixed && form.Dirty);

            var finder = new FindForm(form);
            string before = form.Box.Text;
            finder.ReplaceAll("B", "bee");
            Check("replace all ignores case", form.Box.Text == before.Replace("b", "bee"));
            form.Box.Undo();
            Check("replace all can be undone", form.Box.Text == before);

            byte[] binary = { 0x4D, 0x5A, 0, 0, 0xFF, 0xD8 };
            File.WriteAllBytes(path, binary);
            bool refused = false;
            try { TextFile.Read(path); } catch (IOException) { refused = true; }
            Check("binary file is refused", refused);
            Check("ANSI limits are noticed", !TextFile.CanEncode("\u4f60", Encoding.GetEncoding(1252)));

            string big = string.Concat(Enumerable.Repeat("0123456789\r\n", 20000));
            File.WriteAllText(path, big);
            form.OpenFile(path);
            Check("240 KB file is not cut short", form.Box.Text == big);
            Check("no temp files left", Directory.GetFiles(dir).Length == 1);
        }
        Directory.Delete(dir, true);
        Console.WriteLine(failed == 0 ? "ALL PASSED" : failed + " FAILED");
        return failed;
    }
}
