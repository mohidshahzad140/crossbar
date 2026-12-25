using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

/// Reads and writes text files without changing encoding, BOM or line endings.
class TextFile
{
    public string Text;
    public Encoding Encoding;

    public static TextFile Read(string path)
    {
        // shortcut: whole file in memory, raise the limit if the editor ever streams
        if (new FileInfo(path).Length > 5000000) throw new IOException("This file is over 5 MB, which is too big for Crossbar.");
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
            throw new IOException("This is not a plain text file. Opening it here could damage it, so it was left alone.");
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

/// One line. Never changed in place, so undo can keep old ones.
class Line
{
    public readonly string Text, Eol;
    public readonly bool Boxed, Done;
    public Layout Cache;

    public Line(string text, bool boxed, bool done, string eol) { Text = text; Boxed = boxed; Done = done; Eol = eol; }
    public string Prefix { get { return !Boxed ? "" : Done ? "[x] " : "[ ] "; } }
    public Line WithEol(string eol) { return eol == Eol ? this : new Line(Text, Boxed, Done, eol); }

    /// "[ ] milk" is a tick box in the file and on screen.
    public static Line Parse(string raw, string eol)
    {
        bool open = raw.StartsWith("[ ] ", StringComparison.Ordinal), done = raw.StartsWith("[x] ", StringComparison.Ordinal);
        return new Line(open || done ? raw.Substring(4) : raw, open || done, done, eol);
    }
}

struct Pos
{
    public int Row, Col;
    public Pos(int row, int col) { Row = row; Col = col; }
    public static bool operator <(Pos a, Pos b) { return a.Row < b.Row || a.Row == b.Row && a.Col < b.Col; }
    public static bool operator >(Pos a, Pos b) { return b < a; }
}

/// A list or note with its undo history.
class Doc
{
    class Change { public int At; public Line[] Old, New; public Pos Before, After; public bool Typing; public DateTime When; }

    public string Name, Path, Icon = "note";
    public bool Library;             // one of the user's own lists: saves itself
    public Encoding Encoding = new UTF8Encoding(false);
    public List<Line> Lines = new List<Line>();
    public Pos Caret, Anchor;
    public double Scroll;
    public DateTime Stamp;           // the file's time when last read or written
    public bool Rewarded;
    string saved = "";
    int version, checkedVersion = -1;
    bool dirty;
    readonly List<Change> undo = new List<Change>(), redo = new List<Change>();

    public string Text { get { var sb = new StringBuilder(); foreach (var l in Lines) sb.Append(l.Prefix).Append(l.Text).Append(l.Eol); return sb.ToString(); } }
    public bool Dirty { get { if (checkedVersion != version) { dirty = Text != saved; checkedVersion = version; } return dirty; } }
    public int Version { get { return version; } }
    public string Eol { get { return Lines[0].Eol != "" ? Lines[0].Eol : "\r\n"; } }
    public bool HasSelection { get { return Caret.Row != Anchor.Row || Caret.Col != Anchor.Col; } }
    public Pos Start { get { return Caret < Anchor ? Caret : Anchor; } }
    public Pos End { get { return Caret < Anchor ? Anchor : Caret; } }

    public void Load(string text)
    {
        Lines = Split(text);
        undo.Clear();
        redo.Clear();
        MarkSaved(text);
        MoveTo(Clamp(Caret));
    }

    public void MarkSaved(string text) { saved = text; version++; }

    static List<Line> Split(string text)
    {
        var lines = new List<Line>();
        int from = 0;
        for (int i; (i = text.IndexOfAny(new[] { '\r', '\n' }, from)) >= 0;)
        {
            int n = text[i] == '\r' && i + 1 < text.Length && text[i + 1] == '\n' ? 2 : 1;
            lines.Add(Line.Parse(text.Substring(from, i - from), text.Substring(i, n)));
            from = i + n;
        }
        lines.Add(Line.Parse(text.Substring(from), ""));
        return lines;
    }

    public Pos Clamp(Pos p)
    {
        int r = Math.Max(0, Math.Min(Lines.Count - 1, p.Row));
        return new Pos(r, Math.Max(0, Math.Min(Lines[r].Text.Length, p.Col)));
    }

    public void MoveTo(Pos p, bool select = false) { Caret = p; if (!select) Anchor = p; }

    void Apply(int at, int count, Line[] add, Pos after, bool typing = false)
    {
        var c = new Change { At = at, Old = Lines.GetRange(at, count).ToArray(), New = add, Before = Caret, After = after, Typing = typing, When = DateTime.UtcNow };
        var last = undo.LastOrDefault();
        // A quick run of letters on one line undoes as one step.
        if (typing && last != null && last.Typing && last.At == at && last.New.Length == 1 && last.After.Col == Caret.Col && (c.When - last.When).TotalSeconds < 1)
        { last.New = add; last.After = after; last.When = c.When; }
        else undo.Add(c);
        if (undo.Count > 1000) undo.RemoveAt(0);
        redo.Clear();
        Lines.RemoveRange(at, count);
        Lines.InsertRange(at, add);
        version++;
        MoveTo(after);
    }

    public bool Undo() { return Step(undo, redo, true); }
    public bool Redo() { return Step(redo, undo, false); }

    bool Step(List<Change> from, List<Change> to, bool back)
    {
        if (from.Count == 0) return false;
        var c = from[from.Count - 1];
        from.RemoveAt(from.Count - 1);
        c.Typing = false;
        to.Add(c);
        Lines.RemoveRange(c.At, (back ? c.New : c.Old).Length);
        Lines.InsertRange(c.At, back ? c.Old : c.New);
        version++;
        MoveTo(Clamp(back ? c.Before : c.After));
        return true;
    }

    /// Replaces the selection. Every kind of typing, pasting and deleting ends up here.
    public void Insert(string text, bool typing = false)
    {
        Pos a = Start, b = End;
        Line first = Lines[a.Row], last = Lines[b.Row];
        string head = first.Text.Substring(0, a.Col), tail = last.Text.Substring(b.Col);
        string[] parts = text.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');
        var add = new List<Line>();
        for (int i = 0; i < parts.Length; i++)
        {
            bool isLast = i == parts.Length - 1;
            string eol = isLast ? last.Eol : first.Eol != "" ? first.Eol : Eol;
            var p = parts.Length > 1 && (i > 0 || head == "") ? Line.Parse(parts[i], "") : new Line(parts[i], false, false, "");
            bool boxed = p.Boxed || first.Boxed, done = p.Boxed ? p.Done : i == 0 && first.Done;
            if (text == "\n" && a.Col == 0) done = isLast && last.Done; // a new line above a ticked one
            add.Add(new Line((i == 0 ? head : "") + p.Text + (isLast ? tail : ""), boxed, done, eol));
        }
        int col = add[add.Count - 1].Text.Length - tail.Length;
        Apply(a.Row, b.Row - a.Row + 1, add.ToArray(), new Pos(a.Row + add.Count - 1, col), typing && !HasSelection);
    }

    public string Selected
    {
        get
        {
            Pos a = Start, b = End;
            if (a.Row == b.Row) return Lines[a.Row].Text.Substring(a.Col, b.Col - a.Col);
            var sb = new StringBuilder();
            for (int r = a.Row; r <= b.Row; r++)
            {
                var l = Lines[r];
                if (r > a.Row || a.Col == 0) sb.Append(l.Prefix);
                sb.Append(r == a.Row ? l.Text.Substring(a.Col) : r == b.Row ? l.Text.Substring(0, b.Col) : l.Text);
                if (r < b.Row) sb.Append("\r\n");
            }
            return sb.ToString();
        }
    }

    public void SetLine(int row, bool boxed, bool done)
    {
        var l = Lines[row];
        Apply(row, 1, new[] { new Line(l.Text, boxed, boxed && done, l.Eol) }, Caret);
    }

    /// Moves a line one step. Line endings stay where they are.
    public bool MoveLine(int row, int by)
    {
        int to = row + by;
        if (to < 0 || to >= Lines.Count) return false;
        int top = Math.Min(row, to);
        Line a = Lines[top], b = Lines[top + 1];
        Apply(top, 2, new[] { b.WithEol(a.Eol), a.WithEol(b.Eol) }, new Pos(to, Math.Min(Caret.Col, Lines[row].Text.Length)));
        return true;
    }

    public int ReplaceAll(string find, string put)
    {
        int count = 0;
        var add = Lines.Select(l =>
        {
            var sb = new StringBuilder();
            int from = 0;
            for (int i; (i = l.Text.IndexOf(find, from, StringComparison.CurrentCultureIgnoreCase)) >= 0; from = i + find.Length, count++) sb.Append(l.Text, from, i - from).Append(put);
            return from == 0 ? l : new Line(sb.Append(l.Text, from, l.Text.Length - from).ToString(), l.Boxed, l.Done, l.Eol);
        }).ToArray();
        if (count > 0) { Apply(0, Lines.Count, add, Caret); MoveTo(Clamp(Caret)); }
        return count;
    }

    public bool FindNext(string what)
    {
        for (int i = 0; i <= Lines.Count; i++)
        {
            int r = (End.Row + i) % Lines.Count, from = i == 0 ? End.Col : 0;
            int c = Lines[r].Text.IndexOf(what, from, StringComparison.CurrentCultureIgnoreCase);
            if (c < 0) continue;
            Anchor = new Pos(r, c);
            Caret = new Pos(r, c + what.Length);
            return true;
        }
        return false;
    }

    public bool AllDone { get { var b = Lines.Where(l => l.Boxed && l.Text.Trim() != "").ToList(); return b.Count > 0 && b.All(l => l.Done); } }
    public int DoneCount { get { return Lines.Count(l => l.Done && l.Text.Trim() != ""); } }
}
