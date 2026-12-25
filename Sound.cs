using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Threading;

/// Every sound is computed as it plays, so there are no audio files to load or keep in memory.
static class Sound
{
    const int Rate = 22050, Frames = 256, Buffers = 5; // the highest note is 2 kHz, so half rate loses nothing
    static readonly double[] sine = Wave();
    static double[] Wave() { var t = new double[4096]; for (int i = 0; i < t.Length; i++) t[i] = Math.Sin(i * 2 * Math.PI / t.Length); return t; }

    class Voice
    {
        public double Freq, Step = 1, Phase, Vol, Wet, Over;  // Over: how much third harmonic
        public int Wait, At, Attack, Hold, Len;
        public bool Pad;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct Header { public IntPtr Data; public int Length, Recorded; public IntPtr User; public int Flags, Loops; public IntPtr Next, Reserved; }
    [StructLayout(LayoutKind.Sequential, Pack = 2)]
    struct Format { public short Tag, Channels; public int Rate, Bytes; public short Align, Bits, Extra; }

    [DllImport("winmm.dll")] static extern int waveOutOpen(out IntPtr h, int device, ref Format f, IntPtr callback, IntPtr user, int flags);
    [DllImport("winmm.dll")] static extern int waveOutPrepareHeader(IntPtr h, IntPtr header, int size);
    [DllImport("winmm.dll")] static extern int waveOutUnprepareHeader(IntPtr h, IntPtr header, int size);
    [DllImport("winmm.dll")] static extern int waveOutWrite(IntPtr h, IntPtr header, int size);
    [DllImport("winmm.dll")] static extern int waveOutReset(IntPtr h);
    [DllImport("winmm.dll")] static extern int waveOutClose(IntPtr h);

    public static bool Keys = true;
    static readonly object gate = new object();
    static readonly List<Voice> voices = new List<Voice>();
    static readonly Random random = new Random();
    static double music, musicNow;
    static bool running;
    static int nextChord, chord;
    static readonly double[][] chords = {
        new[] { 110, 220, 277.2, 329.6, 493.9 }, new[] { 92.5, 185, 277.2, 329.6, 440 },
        new[] { 73.4, 220, 293.7, 370, 554.4 }, new[] { 82.4, 207.7, 246.9, 370, 493.9 } };

    /// 0 is off. Fades instead of cutting.
    public static double Music
    {
        get { return music; }
        set { lock (gate) { music = value; if (value > 0) Start(); } }
    }

    static void Add(double from, double to, double at, double len, double vol, double wet, double over = 0, double attack = .002)
    {
        int n = (int)(len * Rate);
        voices.Add(new Voice { Freq = from, Step = Math.Pow(to / from, 1.0 / n), Wait = (int)(at * Rate), Len = n, Attack = (int)(attack * Rate), Vol = vol, Wet = wet, Over = over });
    }

    public static void Play(string name)
    {
        if (!Keys || name == "") return;
        lock (gate)
        {
            if (voices.Count > 80) return;
            double p = 1 + (random.NextDouble() - .5) * .07;
            switch (name)
            {
                case "key": Add(2100 * p, 1450 * p, 0, .045, .16, .15); Add(620 * p, 380 * p, 0, .03, .12, 0, .1); break;
                case "erase": Add(1150, 720, 0, .06, .15, .1); Add(420, 260, 0, .035, .1, 0, .1); break;
                case "move": Add(1500, 1420, 0, .05, .11, .25); break;
                case "list": Add(880, 900, 0, .09, .11, .2); Add(1320, 1330, .045, .12, .1, .5); break;
                case "enter": Add(1175, 1175, 0, .12, .12, .2); Add(1760, 1760, .06, .2, .12, .5); break;
                case "done": for (int i = 0; i < 3; i++) Add(new[] { 784, 1175, 1568 }[i], new[] { 784, 1175, 1568 }[i], i * .07, .35, .1, .6); break;
                case "trophy": for (int i = 0; i < 5; i++) { double f = new[] { 587.3, 880, 1174.7, 1480, 1760 }[i]; Add(f, f, i * .09, .9, .09, .8); Add(f / 2, f / 2, i * .09, .7, .05, .6); } break;
            }
            Start();
        }
    }

    // Tests render by hand, without opening the speakers.
    internal static void Test(string name) { running = true; Play(name); running = false; }
    internal static void TestMusic(double level) { music = level; }

    static void Start()
    {
        if (running) return;
        running = true;
        new Thread(Run) { IsBackground = true, Priority = ThreadPriority.AboveNormal }.Start();
    }

    static void Run()
    {
        var f = new Format { Tag = 1, Channels = 2, Rate = Rate, Bytes = Rate * 4, Align = 4, Bits = 16 };
        int size = Marshal.SizeOf(typeof(Header)), bytes = Frames * 4, quiet = 0;
        IntPtr device;
        using (var ready = new AutoResetEvent(false))
        {
            if (waveOutOpen(out device, -1, ref f, ready.SafeWaitHandle.DangerousGetHandle(), IntPtr.Zero, 0x50000) != 0)
            {
                lock (gate) { voices.Clear(); running = false; } // no speakers: stay silent, try again next time
                return;
            }
            var heads = new IntPtr[Buffers];
            for (int i = 0; i < Buffers; i++)
            {
                heads[i] = Marshal.AllocHGlobal(size + bytes);
                Marshal.StructureToPtr(new Header { Data = heads[i] + size, Length = bytes }, heads[i], false);
                waveOutPrepareHeader(device, heads[i], size);
            }
            int flags = (int)Marshal.OffsetOf(typeof(Header), "Flags");
            var mix = new short[Frames * 2];
            bool more = true;
            while (more)
            {
                foreach (var h in heads)
                {
                    if ((Marshal.ReadInt32(h, flags) & 16) != 0) continue; // still queued
                    lock (gate)
                    {
                        Render(mix);
                        // Close the device after a few silent seconds so it never keeps the PC awake.
                        quiet = voices.Count == 0 && music == 0 && musicNow < .001 ? quiet + 1 : 0;
                        if (quiet > 4 * Rate / Frames) { more = running = false; break; }
                    }
                    Marshal.Copy(mix, 0, h + size, mix.Length);
                    if (waveOutWrite(device, h, size) != 0) { lock (gate) { more = running = false; voices.Clear(); } break; } // unplugged
                }
                if (more) ready.WaitOne(200);
            }
            waveOutReset(device);
            foreach (var h in heads) { waveOutUnprepareHeader(device, h, size); Marshal.FreeHGlobal(h); }
            waveOutClose(device);
        }
    }

    internal static void Render(short[] mix)
    {
        if (music > 0 && (nextChord -= Frames) <= 0)
        {
            nextChord = 9 * Rate;
            var notes = chords[chord++ % chords.Length];
            for (int i = 0; i < notes.Length; i++)
                foreach (double detune in new[] { .9977, 1.0023 })
                    voices.Add(new Voice { Freq = notes[i] * detune, Phase = random.NextDouble(), Vol = i == 0 ? .04 : .018, Over = .06, Wet = .7, Attack = 5 * Rate, Hold = 3 * Rate, Len = 14 * Rate, Pad = true });
            for (int i = 0; i < 2; i++)
            {
                double f = notes[2 + random.Next(3)] * 2;
                Add(f, f, 1 + i * 4 + random.NextDouble() * 3, 3.2, .022, .9, 0, .03);
                voices[voices.Count - 1].Pad = true;
            }
        }
        for (int n = 0; n < Frames; n++)
        {
            musicNow += (music - musicNow) * .00008;
            double dry = 0, wet = 0;
            for (int i = voices.Count - 1; i >= 0; i--)
            {
                var v = voices[i];
                if (v.Wait > 0) { v.Wait--; continue; }
                double env;
                if (v.At < v.Attack) env = (double)v.At / v.Attack;
                else if (v.Hold > 0) env = v.At < v.Attack + v.Hold ? 1 : (double)(v.Len - v.At) / (v.Len - v.Attack - v.Hold);
                else env = Math.Exp(-7.0 * (v.At - v.Attack) / (v.Len - v.Attack));
                int w = (int)(v.Phase * 4096);
                double s = (sine[w & 4095] + v.Over * sine[3 * w & 4095]) * env * v.Vol;
                if (v.Pad) s *= musicNow;
                dry += s;
                wet += s * v.Wet;
                v.Phase += v.Freq / Rate;
                if (v.Phase >= 1) v.Phase -= 1;
                v.Freq *= v.Step;
                if (++v.At >= v.Len) voices.RemoveAt(i);
            }
            double l = dry + roomL.Next(wet), r = dry + roomR.Next(wet);
            mix[n * 2] = (short)(Math.Tanh(l) * 32000);
            mix[n * 2 + 1] = (short)(Math.Tanh(r) * 32000);
        }
        if (music == 0 && musicNow < .001) { voices.RemoveAll(v => v.Pad); nextChord = 0; }
    }

    static readonly Room roomL = new Room(0), roomR = new Room(37);

    /// Small reverb: four echo lines and two diffusers.
    class Room
    {
        readonly float[][] comb, pass;
        readonly int[] ci = new int[4], pi = new int[2];
        readonly double[] damp = new double[4];
        public Room(int spread)
        {
            comb = Array.ConvertAll(new[] { 1237, 1381, 1607, 1787 }, n => new float[n + spread]);
            pass = Array.ConvertAll(new[] { 278, 113 }, n => new float[n + spread]);
        }
        public double Next(double x)
        {
            double y = 0;
            for (int i = 0; i < 4; i++)
            {
                double o = comb[i][ci[i]];
                y += o;
                damp[i] = o * .7 + damp[i] * .3;
                comb[i][ci[i]] = (float)(x + damp[i] * .84 + 1e-12);
                if (++ci[i] == comb[i].Length) ci[i] = 0;
            }
            y *= .35;
            for (int i = 0; i < 2; i++)
            {
                double o = pass[i][pi[i]], v = y + o * .5;
                pass[i][pi[i]] = (float)v;
                y = o - v * .5;
                if (++pi[i] == pass[i].Length) pi[i] = 0;
            }
            return y;
        }
    }
}
