using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;

// Unified polyphonic audio engine:
// - Non-blocking multi-voice winmm waveOut mixer + species voices
// - Zero-KB RAM-synthesized PCM16 ASMR surface/footstep contact cues across 5 species weight groups
// - Thread-safe state synchronization + CALLBACK_EVENT zero-CPU playback wait + safe unprepare guard
sealed class Effects : IDisposable
{
    [StructLayout(LayoutKind.Sequential, Pack = 2)]
    struct WaveFormat { public ushort tag, channels; public uint rate, bytes; public ushort align, bits, extra; }

    [StructLayout(LayoutKind.Sequential)]
    struct WaveHdr { public IntPtr data; public uint length, recorded; public IntPtr user; public uint flags, loops; public IntPtr next, reserved; }

    const int CALLBACK_EVENT = 0x00050000;
    const uint SurfaceSampleRate = 24000u;
    const int MaxTotalVoices = 6;
    const int MaxVoicesForSurface = 4; // Always reserve >= 2 priority channels for click / voice / purr

    [DllImport("winmm.dll")] static extern int waveOutOpen(out IntPtr h, int device, ref WaveFormat f, IntPtr cb, IntPtr inst, int flags);
    [DllImport("winmm.dll")] static extern int waveOutPrepareHeader(IntPtr h, IntPtr hdr, int size);
    [DllImport("winmm.dll")] static extern int waveOutUnprepareHeader(IntPtr h, IntPtr hdr, int size);
    [DllImport("winmm.dll")] static extern int waveOutWrite(IntPtr h, IntPtr hdr, int size);
    [DllImport("winmm.dll")] static extern int waveOutReset(IntPtr h);
    [DllImport("winmm.dll")] static extern int waveOutClose(IntPtr h);

    sealed class Clip
    {
        public WaveFormat Format;
        public short[] Samples;
    }

    public static readonly string[] Names =
    {
        "meow", "chirp", "pat", "tap", "both", "rub", "drop", "roll", "fall", "purr", "sleep",
        "voice-bunny", "voice-dog", "voice-bear", "voice-fox"
    };

    public static readonly string[] SurfaceClipNames =
    {
        "step-cat-a", "step-cat-b",
        "step-light-a", "step-light-b",
        "step-heavy-a", "step-heavy-b",
        "step-crab-a", "step-crab-b",
        "step-waddle-a", "step-waddle-b"
    };

    readonly Dictionary<string, Clip> clips = new Dictionary<string, Clip>();
    readonly Dictionary<string, DateTime> lastStarted = new Dictionary<string, DateTime>();
    readonly object gate = new object();
    readonly ManualResetEvent hardStopSignal = new ManualResetEvent(false);
    readonly ManualResetEvent contStopSignal = new ManualResetEvent(false);
    readonly bool silent;
    volatile bool disposed;
    int playingVoices;
    int stopGeneration;
    int hardStopGeneration;
    bool continuousPlaying;
    string previous = "", playing = "";
    double lastPat = -1, lastVoice = -1, lastSleep = -10, sleepStart;
    double surfaceStepAccum;
    double lastSurfaceNow = -1.0;
    bool surfaceWasMoving;
    bool surfaceRightFoot;

    public int Volume { get; private set; }
    public readonly HashSet<string> Tested = new HashSet<string>();

    public Effects(bool testing)
    {
        silent = testing;
        LoadAllClips();
    }

    void LoadAllClips()
    {
        var asm = typeof(Effects).Assembly;
        for (int i = 0; i < Names.Length; i++)
        {
            string name = Names[i];
            using (var stream = asm.GetManifestResourceStream(name + ".wav"))
            {
                if (stream == null) throw new InvalidDataException("Missing embedded WAV: " + name);
                using (var r = new BinaryReader(stream))
                {
                    if (stream.Length < 44) throw new InvalidDataException("Truncated WAV: " + name);
                    r.ReadBytes(12);
                    var clip = new Clip();
                    while (stream.Position + 8 <= stream.Length && clip.Samples == null)
                    {
                        string id = new string(r.ReadChars(4));
                        int size = r.ReadInt32();
                        if (size < 0 || stream.Position + size > stream.Length) break;
                        if (id == "fmt ")
                        {
                            clip.Format = new WaveFormat
                            {
                                tag = r.ReadUInt16(),
                                channels = r.ReadUInt16(),
                                rate = r.ReadUInt32(),
                                bytes = r.ReadUInt32(),
                                align = r.ReadUInt16(),
                                bits = r.ReadUInt16()
                            };
                            if (size > 16) r.ReadBytes(size - 16);
                        }
                        else if (id == "data")
                        {
                            byte[] raw = r.ReadBytes(size);
                            clip.Samples = new short[raw.Length / 2];
                            Buffer.BlockCopy(raw, 0, clip.Samples, 0, clip.Samples.Length * 2);
                        }
                        else
                        {
                            r.ReadBytes(size);
                            if ((size & 1) != 0 && stream.Position < stream.Length) r.ReadByte();
                        }
                    }
                    if (clip.Samples == null || clip.Samples.Length < 100 || clip.Format.bits != 16)
                        throw new InvalidDataException("Expected PCM16 WAV: " + name);
                    clips[name] = clip;
                }
            }
        }
        SynthesizeSurfaceClips();
    }

#if PETCORE
    // The macOS app plays the clips itself.
    public short[] Samples(string name, out int rate, out int channels)
    {
        Clip clip;
        rate = channels = 0;
        if (!clips.TryGetValue(name, out clip)) return null;
        rate = (int)clip.Format.rate;
        channels = clip.Format.channels;
        return clip.Samples;
    }
#endif

    static WaveFormat CreateSurfaceFormat()
    {
        return new WaveFormat
        {
            tag = 1,
            channels = 1,
            rate = SurfaceSampleRate,
            bytes = SurfaceSampleRate * 2u,
            align = 2,
            bits = 16,
            extra = 0
        };
    }

    static double NextNoise(ref uint state)
    {
        state ^= state << 13;
        state ^= state >> 17;
        state ^= state << 5;
        return ((int)(state & 0x00FFFFFFu) / 8388607.5) - 1.0;
    }

    // Applies smooth raised-cosine fade-in/out, strips DC bias while preserving exact zero endpoints,
    // and normalizes to a gentle peak so 26% master scaling yields warm ASMR background presence.
    static short[] FinalizeSurfaceSamples(double[] raw, int attackSamples, int releaseSamples, double targetPeak)
    {
        int n = raw.Length;
        double[] win = new double[n];
        win[0] = 0.0;
        win[n - 1] = 0.0;
        int atk = Math.Max(8, Math.Min(n / 3, attackSamples));
        int rel = Math.Max(16, Math.Min(n / 2, releaseSamples));
        for (int i = 1; i < n - 1; i++)
        {
            double wIn = i < atk ? 0.5 * (1.0 - Math.Cos(Math.PI * i / atk)) : 1.0;
            int fromEnd = (n - 1) - i;
            double wOut = fromEnd < rel ? 0.5 * (1.0 - Math.Cos(Math.PI * fromEnd / rel)) : 1.0;
            win[i] = wIn < wOut ? wIn : wOut;
        }

        double sumY = 0.0;
        double sumWin = 0.0;
        for (int i = 1; i < n - 1; i++)
        {
            raw[i] *= win[i];
            sumY += raw[i];
            sumWin += win[i];
        }
        double dc = sumWin > 1e-6 ? (sumY / sumWin) : 0.0;
        double maxAbs = 0.0;
        for (int i = 1; i < n - 1; i++)
        {
            raw[i] -= dc * win[i];
            double a = Math.Abs(raw[i]);
            if (a > maxAbs) maxAbs = a;
        }

        double gain = maxAbs > 1e-8 ? (targetPeak / maxAbs) : 0.0;
        short[] pcm = new short[n];
        pcm[0] = 0;
        pcm[n - 1] = 0;
        for (int i = 1; i < n - 1; i++)
        {
            int v = (int)Math.Round(raw[i] * gain);
            if (v > 30000) v = 30000;
            else if (v < -30000) v = -30000;
            pcm[i] = (short)v;
        }
        return pcm;
    }

    static Clip BuildCatPadClip(double durationMs, double pitch, uint seed)
    {
        int n = (int)Math.Round(SurfaceSampleRate * (durationMs / 1000.0));
        double[] buf = new double[n];
        double dt = 1.0 / SurfaceSampleRate;
        double phase = 0.0;
        double lpFast = 0.0, lpSlow = 0.0;
        for (int i = 0; i < n; i++)
        {
            double t = i * dt;
            // Soft fleshy paw-pad cushion sweep (~320 -> 170 Hz) + gentle fur brush whisper
            double freq = (170.0 + 150.0 * Math.Exp(-t / 0.015)) * pitch;
            phase += 2.0 * Math.PI * freq * dt;
            double pad = Math.Sin(phase) * Math.Exp(-t / 0.017)
                       + 0.14 * Math.Sin(2.0 * phase) * Math.Exp(-t / 0.011);

            double nz = NextNoise(ref seed);
            lpFast += 0.22 * (nz - lpFast);
            lpSlow += 0.07 * (lpFast - lpSlow);
            double softBrush = (lpFast - lpSlow) * Math.Exp(-t / 0.013);

            buf[i] = pad + 0.22 * softBrush;
        }
        return new Clip
        {
            Format = CreateSurfaceFormat(),
            Samples = FinalizeSurfaceSamples(buf, 68, 260, 10800.0)
        };
    }

    static Clip BuildLightPlushClip(double durationMs, double pitch, uint seed)
    {
        int n = (int)Math.Round(SurfaceSampleRate * (durationMs / 1000.0));
        double[] buf = new double[n];
        double dt = 1.0 / SurfaceSampleRate;
        double ph1 = 0.0, ph2 = 0.0;
        double lpFast = 0.0, lpSlow = 0.0;
        for (int i = 0; i < n; i++)
        {
            double t = i * dt;
            // Delicate cozy plush/woodblock pat for tiny paws (Chiikawa, Snowball, Gidget, Norman, Frostbun)
            double f1 = (405.0 + 235.0 * Math.Exp(-t / 0.008)) * pitch;
            double f2 = f1 * 1.47;
            ph1 += 2.0 * Math.PI * f1 * dt;
            ph2 += 2.0 * Math.PI * f2 * dt;
            double body = Math.Sin(ph1) * Math.Exp(-t / 0.0105)
                        + 0.19 * Math.Sin(ph2) * Math.Exp(-t / 0.0062);

            double nz = NextNoise(ref seed);
            lpFast += 0.30 * (nz - lpFast);
            lpSlow += 0.11 * (lpFast - lpSlow);
            double puff = (lpFast - lpSlow) * Math.Exp(-t / 0.0075);

            buf[i] = body + 0.13 * puff;
        }
        return new Clip
        {
            Format = CreateSurfaceFormat(),
            Samples = FinalizeSurfaceSamples(buf, 52, 220, 9600.0)
        };
    }

    static Clip BuildHeavyWarmClip(double durationMs, double pitch, uint seed)
    {
        int n = (int)Math.Round(SurfaceSampleRate * (durationMs / 1000.0));
        double[] buf = new double[n];
        double dt = 1.0 / SurfaceSampleRate;
        double phase = 0.0;
        double lp = 0.0;
        for (int i = 0; i < n; i++)
        {
            double t = i * dt;
            // Warm grounded cushioned thud (Capybara, Duke, GoldenDog, Bouldor, Solalion, Prismbara)
            double freq = (94.0 + 124.0 * Math.Exp(-t / 0.021)) * pitch;
            phase += 2.0 * Math.PI * freq * dt;
            double thud = Math.Sin(phase) * Math.Exp(-t / 0.026)
                        + 0.28 * Math.Sin(1.5 * phase) * Math.Exp(-t / 0.019)
                        + 0.14 * Math.Sin(2.0 * phase) * Math.Exp(-t / 0.014);

            double nz = NextNoise(ref seed);
            lp += 0.11 * (nz - lp);
            double mat = lp * Math.Exp(-t / 0.020);

            buf[i] = thud + 0.18 * mat;
        }
        return new Clip
        {
            Format = CreateSurfaceFormat(),
            Samples = FinalizeSurfaceSamples(buf, 84, 360, 12400.0)
        };
    }

    static Clip BuildCrabShellClip(double durationMs, double pitch, double secondTapSec, uint seed)
    {
        int n = (int)Math.Round(SurfaceSampleRate * (durationMs / 1000.0));
        double[] buf = new double[n];
        double dt = 1.0 / SurfaceSampleRate;
        double ph1 = 0.0, ph2 = 0.0;
        double lpFast = 0.0, lpSlow = 0.0;
        for (int i = 0; i < n; i++)
        {
            double t = i * dt;
            // Ultra-fine nimble shell tip double micro-click (CoralCrab)
            double f1 = (780.0 + 410.0 * Math.Exp(-t / 0.0040)) * pitch;
            ph1 += 2.0 * Math.PI * f1 * dt;
            double tap1 = Math.Sin(ph1) * Math.Exp(-t / 0.0052);

            double tap2 = 0.0;
            if (t > secondTapSec)
            {
                double t2 = t - secondTapSec;
                double env2In = t2 < 0.0016 ? 0.5 * (1.0 - Math.Cos(Math.PI * t2 / 0.0016)) : 1.0;
                double f2 = (865.0 + 370.0 * Math.Exp(-t2 / 0.0034)) * pitch;
                ph2 += 2.0 * Math.PI * f2 * dt;
                tap2 = 0.42 * env2In * Math.Sin(ph2) * Math.Exp(-t2 / 0.0046);
            }

            double nz = NextNoise(ref seed);
            lpFast += 0.42 * (nz - lpFast);
            lpSlow += 0.18 * (lpFast - lpSlow);
            double sand = (lpFast - lpSlow) * Math.Exp(-t / 0.0055);

            buf[i] = tap1 + tap2 + 0.16 * sand;
        }
        return new Clip
        {
            Format = CreateSurfaceFormat(),
            Samples = FinalizeSurfaceSamples(buf, 44, 200, 8800.0)
        };
    }

    static Clip BuildWebbedWaddleClip(double durationMs, double pitch, uint seed)
    {
        int n = (int)Math.Round(SurfaceSampleRate * (durationMs / 1000.0));
        double[] buf = new double[n];
        double dt = 1.0 / SurfaceSampleRate;
        double phHeel = 0.0, phWeb = 0.0;
        double lpFast = 0.0, lpSlow = 0.0;
        for (int i = 0; i < n; i++)
        {
            double t = i * dt;
            // Soft heel-to-webbed-sole gentle pat ("waddle" for Penguin & Tideguin)
            double fHeel = (165.0 + 115.0 * Math.Exp(-t / 0.012)) * pitch;
            phHeel += 2.0 * Math.PI * fHeel * dt;
            double heel = 0.68 * Math.Sin(phHeel) * Math.Exp(-t / 0.015);

            double uFlap = t / 0.0085;
            if (uFlap > 1.0) uFlap = 1.0;
            double flapRise = uFlap * uFlap * (3.0 - 2.0 * uFlap);
            double flapTail = Math.Exp(-Math.Max(0.0, t - 0.0085) / 0.0145);
            double flapEnv = flapRise * flapTail;
            double fWeb = (245.0 + 175.0 * Math.Exp(-Math.Max(0.0, t - 0.006) / 0.011)) * pitch;
            phWeb += 2.0 * Math.PI * fWeb * dt;
            double webBody = 0.56 * Math.Sin(phWeb) * flapEnv;

            double nz = NextNoise(ref seed);
            lpFast += 0.28 * (nz - lpFast);
            lpSlow += 0.10 * (lpFast - lpSlow);
            double webPat = 0.30 * (lpFast - lpSlow) * flapEnv;

            buf[i] = heel + webBody + webPat;
        }
        return new Clip
        {
            Format = CreateSurfaceFormat(),
            Samples = FinalizeSurfaceSamples(buf, 64, 280, 10400.0)
        };
    }

    void SynthesizeSurfaceClips()
    {
        // 5 pairs (A = left foot, B = right foot with ~5% natural pitch offset), all 45..85 ms, 0 KB disk asset footprint
        clips["step-cat-a"]    = BuildCatPadClip(60.0, 1.000, 0x13579BDFu);
        clips["step-cat-b"]    = BuildCatPadClip(57.0, 1.050, 0x2468ACE1u);
        clips["step-light-a"]  = BuildLightPlushClip(48.0, 1.000, 0x369CF258u);
        clips["step-light-b"]  = BuildLightPlushClip(46.0, 1.052, 0x48BF37A5u);
        clips["step-heavy-a"]  = BuildHeavyWarmClip(80.0, 1.000, 0x5AD17C29u);
        clips["step-heavy-b"]  = BuildHeavyWarmClip(83.0, 0.952, 0x6CF3B18Du);
        clips["step-crab-a"]   = BuildCrabShellClip(47.0, 1.000, 0.0145, 0x7E15E6F3u);
        clips["step-crab-b"]   = BuildCrabShellClip(45.0, 1.053, 0.0138, 0x8F372B47u);
        clips["step-waddle-a"] = BuildWebbedWaddleClip(68.0, 1.000, 0x9A596FB1u);
        clips["step-waddle-b"] = BuildWebbedWaddleClip(65.0, 1.050, 0xAC7B841Fu);
    }

    public static string SurfaceGroupForCoat(int coat)
    {
        if (coat == Characters.CoralCrab)
            return "crab";
        if (coat == Characters.Penguin || coat == Characters.Tideguin)
            return "waddle";
        if (coat == Characters.Capybara || coat == Characters.Prismbara ||
            coat == Characters.Duke || coat == Characters.GoldenDog ||
            coat == Characters.Bouldor || coat == Characters.Solalion)
            return "heavy";
        if ((coat >= Characters.Chiikawa && coat <= Characters.Furuhonya) ||
            coat == Characters.Snowball || coat == Characters.Gidget ||
            coat == Characters.Norman || coat == Characters.Frostbun)
            return "light";
        return "cat";
    }

    static string ResolveSurfaceClipName(string group, bool variantB)
    {
        switch (group)
        {
            case "light":  return variantB ? "step-light-b"  : "step-light-a";
            case "heavy":  return variantB ? "step-heavy-b"  : "step-heavy-a";
            case "crab":   return variantB ? "step-crab-b"   : "step-crab-a";
            case "waddle": return variantB ? "step-waddle-b" : "step-waddle-a";
            default:       return variantB ? "step-cat-b"    : "step-cat-a";
        }
    }

    static bool IsSurfaceClipName(string name)
    {
        return !string.IsNullOrEmpty(name) && name.StartsWith("step-", StringComparison.Ordinal);
    }

    public void SetVolume(int level)
    {
        lock (gate)
        {
            if (disposed) return;
            Volume = Math.Max(0, Math.Min(100, level));
            if (Volume == 0)
            {
                stopGeneration++;
                hardStopGeneration++;
                playing = "";
                continuousPlaying = false;
                surfaceWasMoving = false;
                surfaceStepAccum = 0.0;
                hardStopSignal.Set();
                contStopSignal.Set();
            }
            else
            {
                hardStopSignal.Reset();
            }
        }
    }

    void PlaySurface(string name)
    {
        int effVol;
        int gen;
        int hardGen;
        Clip clip;
        lock (gate)
        {
            if (disposed) return;
            int vol = Volume;
            if (vol <= 0 || !clips.TryGetValue(name, out clip)) return;
            // Multi-channel safety: yield whenever >= 4 of 6 waveOut channels are active
            if (playingVoices >= MaxVoicesForSurface) return;
            if (silent)
            {
                Tested.Add(name);
                return;
            }
            effVol = Math.Max(1, (int)Math.Round(vol * 0.26));
            playingVoices++;
            hardStopSignal.Reset();
            gen = stopGeneration;
            hardGen = hardStopGeneration;
        }
        ThreadPool.QueueUserWorkItem(delegate
        {
            try { PlayWaveOut(clip, effVol, gen, hardGen, false); }
            catch (Exception) { }
            finally
            {
                lock (gate) { playingVoices = Math.Max(0, playingVoices - 1); }
            }
        });
    }

    public void Play(string name)
    {
        if (IsSurfaceClipName(name))
        {
            PlaySurface(name);
            return;
        }
        int vol;
        int gen;
        int hardGen;
        Clip clip;
        bool isStoppable = name == "sleep" || name == "purr" || name == "roll";
        lock (gate)
        {
            if (disposed) return;
            vol = Volume;
            if (vol <= 0 || !clips.TryGetValue(name, out clip)) return;
            if (silent)
            {
                Tested.Add(name);
                return;
            }
            DateTime now = DateTime.UtcNow;
            DateTime prevAt;
            if (name != "pat" && name != "tap" && name != "both" && lastStarted.TryGetValue(name, out prevAt) && (now - prevAt).TotalSeconds < 0.35)
                return;
            if (playingVoices >= MaxTotalVoices) return;
            lastStarted[name] = now;
            playingVoices++;
            playing = name;
            hardStopSignal.Reset();
            if (isStoppable) { continuousPlaying = true; contStopSignal.Reset(); }
            gen = stopGeneration;
            hardGen = hardStopGeneration;
        }
        ThreadPool.QueueUserWorkItem(delegate
        {
            try { PlayWaveOut(clip, vol, gen, hardGen, isStoppable); }
            catch (Exception) { }
            finally
            {
                lock (gate) { playingVoices = Math.Max(0, playingVoices - 1); }
            }
        });
    }

    void PlayWaveOut(Clip clip, int vol, int gen, int hardGen, bool stoppable)
    {
        short[] scaled = new short[clip.Samples.Length];
        for (int i = 0; i < scaled.Length; i++)
            scaled[i] = (short)((clip.Samples[i] * vol) / 100);

        using (var doneEvt = new AutoResetEvent(false))
        {
            WaveFormat f = clip.Format;
            IntPtr h;
            if (waveOutOpen(out h, -1, ref f, doneEvt.SafeWaitHandle.DangerousGetHandle(), IntPtr.Zero, CALLBACK_EVENT) != 0)
                return;

            GCHandle pin = GCHandle.Alloc(scaled, GCHandleType.Pinned);
            int hdrSize = Marshal.SizeOf(typeof(WaveHdr));
            IntPtr hdrPtr = Marshal.AllocHGlobal(hdrSize);
            bool prepared = false;
            try
            {
                var hdr = new WaveHdr
                {
                    data = pin.AddrOfPinnedObject(),
                    length = (uint)(scaled.Length * 2)
                };
                Marshal.StructureToPtr(hdr, hdrPtr, false);
                if (waveOutPrepareHeader(h, hdrPtr, hdrSize) != 0) return;
                prepared = true;
                doneEvt.Reset();
                if (waveOutWrite(h, hdrPtr, hdrSize) != 0) return;

                int maxMs = Math.Max(500, (int)(((double)scaled.Length / Math.Max(1, f.channels * f.rate) + 1.5) * 1000.0));
                DateTime deadline = DateTime.UtcNow.AddMilliseconds(maxMs);
                WaitHandle[] handles = stoppable
                    ? new WaitHandle[] { doneEvt, hardStopSignal, contStopSignal }
                    : new WaitHandle[] { doneEvt, hardStopSignal };
                while (DateTime.UtcNow < deadline)
                {
                    if (disposed || Volatile.Read(ref hardStopGeneration) != hardGen || (stoppable && Volatile.Read(ref stopGeneration) != gen)) break;
                    WaveHdr cur = (WaveHdr)Marshal.PtrToStructure(hdrPtr, typeof(WaveHdr));
                    if ((cur.flags & 1) != 0) break;
                    int rem = Math.Max(20, (int)(deadline - DateTime.UtcNow).TotalMilliseconds);
                    int idx = WaitHandle.WaitAny(handles, Math.Min(250, rem));
                    if (idx == 1) break; // hardStopSignal (Mute / Stop / Dispose) ALWAYS exits immediately -> 0% busy-spin!
                    if (idx == 2 && stoppable) break; // contStopSignal for continuous loops only!
                }
            }
            finally
            {
                waveOutReset(h);
                if (prepared)
                {
                    for (int retry = 0; retry < 10; retry++)
                    {
                        if (waveOutUnprepareHeader(h, hdrPtr, hdrSize) != 33) break;
                        Thread.Sleep(5);
                    }
                }
                waveOutClose(h);
                pin.Free();
                Marshal.FreeHGlobal(hdrPtr);
            }
        }
    }

    public void StepSurface(int coat, string state, double screenSpeed, double dt, double now, bool enabled)
    {
        string clipToPlay = null;
        lock (gate)
        {
            bool moving = enabled && !disposed && Volume > 0 &&
                          (state == "walk" || state == "run") && screenSpeed > 22.0;
            if (!moving)
            {
                surfaceWasMoving = false;
                surfaceStepAccum = 0.0;
                lastSurfaceNow = now;
                return;
            }

            double stepDt = dt;
            if (stepDt <= 0.0 && lastSurfaceNow >= 0.0 && now > lastSurfaceNow)
                stepDt = now - lastSurfaceNow;
            if (stepDt < 0.0) stepDt = 0.0;
            else if (stepDt > 0.25) stepDt = 0.25;
            lastSurfaceNow = now;

            double interval;
            if (state == "run")
            {
                double u = (screenSpeed - 220.0) / 380.0;
                if (u < 0.0) u = 0.0;
                else if (u > 1.0) u = 1.0;
                interval = 0.21 - 0.05 * u; // 0.16..0.21s per running step
            }
            else
            {
                double u = (screenSpeed - 22.0) / 210.0;
                if (u < 0.0) u = 0.0;
                else if (u > 1.0) u = 1.0;
                interval = 0.33 - 0.06 * u; // 0.27..0.33s per walking step
            }

            if (!surfaceWasMoving)
            {
                surfaceWasMoving = true;
                surfaceStepAccum = interval * 0.62;
            }

            surfaceStepAccum += stepDt;
            if (surfaceStepAccum >= interval)
            {
                surfaceStepAccum -= interval;
                if (surfaceStepAccum >= interval) surfaceStepAccum = 0.0;
                bool useB = surfaceRightFoot;
                surfaceRightFoot = !useB;
                clipToPlay = ResolveSurfaceClipName(SurfaceGroupForCoat(coat), useB);
            }
        }

        if (clipToPlay != null)
            PlaySurface(clipToPlay);
    }

    public void Step(string state, double now, string voiceCue, int hit, bool voice)
    {
        string prevCopy;
        string playCopy;
        bool contCopy;
        bool stateChanged;
        lock (gate)
        {
            prevCopy = previous;
            playCopy = playing;
            contCopy = continuousPlaying;
            stateChanged = state != previous;
            if (stateChanged) previous = state;
        }

        if (stateChanged)
        {
            if (contCopy || playCopy == "sleep" || playCopy == "purr" || playCopy == "roll")
                StopContinuous();
            if (prevCopy == "stretch" && state != "spinFall")
                Play("drop");
            switch (state)
            {
                case "stretch": Play("rub"); break;
                case "spinFall": Play("fall"); break;
                case "roll": Play("roll"); break;
                case "purr360":
                case "pet": Play("purr"); break;
                case "sleep":
                    sleepStart = now;
                    lastSleep = now - 4;
                    break;
                case "meow":
                    voice = true;
                    break;
            }
        }
        if (state == "sleep" && now - lastSleep > 3.5 && now - sleepStart < 14)
        {
            lastSleep = now;
            Play("sleep");
        }
        if (hit > 0 && now - lastPat > .105)
        {
            lastPat = now;
            Play(hit == 3 ? "both" : hit == 2 ? "tap" : "pat");
        }
        if (voice && now - lastVoice > .52)
        {
            lastVoice = now;
            Play(string.IsNullOrEmpty(voiceCue) ? "meow" : voiceCue);
        }
    }

    public void RunSurfaceSelfTest()
    {
        // 1. Verify all 10 RAM-synthesized PCM16 clips exist, 24000 Hz mono 16-bit, 45..85 ms, non-zero, zero endpoints, zero DC pop, A != B
        int minSamples = (int)Math.Floor(SurfaceSampleRate * 0.044);
        int maxSamples = (int)Math.Ceiling(SurfaceSampleRate * 0.086);
        for (int i = 0; i < SurfaceClipNames.Length; i++)
        {
            string name = SurfaceClipNames[i];
            Clip clip;
            if (!clips.TryGetValue(name, out clip) || clip == null || clip.Samples == null)
                throw new InvalidDataException("Missing synthesized surface PCM clip: " + name);
            if (clip.Format.tag != 1 || clip.Format.channels != 1 || clip.Format.rate != SurfaceSampleRate ||
                clip.Format.bits != 16 || clip.Format.align != 2 || clip.Format.bytes != SurfaceSampleRate * 2u)
                throw new InvalidDataException("Invalid PCM16 format header on surface clip: " + name);
            short[] s = clip.Samples;
            if (s.Length < minSamples || s.Length > maxSamples)
                throw new InvalidDataException("Surface clip length out of 45..85ms contract for " + name + ": samples=" + s.Length);
            if (s[0] != 0 || s[s.Length - 1] != 0)
                throw new InvalidDataException("Surface clip non-zero endpoint (click hazard) on " + name + ": first=" + s[0] + ", last=" + s[s.Length - 1]);
            if (Math.Abs((int)s[1]) > 160 || Math.Abs((int)s[s.Length - 2]) > 160)
                throw new InvalidDataException("Surface clip abrupt boundary slope on " + name + ": s[1]=" + s[1] + ", s[N-2]=" + s[s.Length - 2]);

            int maxAbs = 0;
            long sum = 0;
            for (int k = 0; k < s.Length; k++)
            {
                int v = (int)s[k];
                int a = v < 0 ? -v : v;
                if (a > maxAbs) maxAbs = a;
                sum += v;
            }
            if (maxAbs < 2000 || maxAbs > 26000)
                throw new InvalidDataException("Surface clip peak out of gentle ASMR range on " + name + ": peak=" + maxAbs);
            double mean = Math.Abs((double)sum / s.Length);
            if (mean > 2.0)
                throw new InvalidDataException("Surface clip excessive DC offset on " + name + ": mean=" + mean);
        }
        for (int pair = 0; pair < SurfaceClipNames.Length; pair += 2)
        {
            short[] sa = clips[SurfaceClipNames[pair]].Samples;
            short[] sb = clips[SurfaceClipNames[pair + 1]].Samples;
            bool diff = sa.Length != sb.Length;
            int lim = Math.Min(sa.Length, sb.Length);
            for (int k = 0; k < lim && !diff; k++)
                if (sa[k] != sb[k]) diff = true;
            if (!diff)
                throw new InvalidDataException("Surface clip A/B variants are identical for " + SurfaceClipNames[pair]);
        }

        // 2. Verify SurfaceGroupForCoat covers all 5 species weight groups across the 42-character roster
        if (SurfaceGroupForCoat(Characters.PawBlack) != "cat" ||
            SurfaceGroupForCoat(Characters.PawSiamese) != "cat" ||
            SurfaceGroupForCoat(Characters.Chiikawa) != "light" ||
            SurfaceGroupForCoat(Characters.Furuhonya) != "light" ||
            SurfaceGroupForCoat(Characters.Snowball) != "light" ||
            SurfaceGroupForCoat(Characters.Gidget) != "light" ||
            SurfaceGroupForCoat(Characters.Norman) != "light" ||
            SurfaceGroupForCoat(Characters.Frostbun) != "light" ||
            SurfaceGroupForCoat(Characters.Capybara) != "heavy" ||
            SurfaceGroupForCoat(Characters.Prismbara) != "heavy" ||
            SurfaceGroupForCoat(Characters.Duke) != "heavy" ||
            SurfaceGroupForCoat(Characters.GoldenDog) != "heavy" ||
            SurfaceGroupForCoat(Characters.Bouldor) != "heavy" ||
            SurfaceGroupForCoat(Characters.Solalion) != "heavy" ||
            SurfaceGroupForCoat(Characters.CoralCrab) != "crab" ||
            SurfaceGroupForCoat(Characters.Penguin) != "waddle" ||
            SurfaceGroupForCoat(Characters.Tideguin) != "waddle")
            throw new InvalidDataException("SurfaceGroupForCoat species mapping mismatch");

        for (int cid = -1; cid <= Characters.Count; cid++)
        {
            string grp = SurfaceGroupForCoat(cid);
            if (grp != "cat" && grp != "light" && grp != "heavy" && grp != "crab" && grp != "waddle")
                throw new InvalidDataException("Unknown surface group '" + grp + "' for coat " + cid);
        }

        // 3. Verify playback gating (Volume==0, enabled==false, idle/sleep, speed<=22, >=4 active voices) & Tested recording in silent mode
        if (!silent)
        {
            using (var sandbox = new Effects(true))
                sandbox.RunSurfaceSelfTest();
            return;
        }

        int savedVol = Volume;
        var savedTested = new HashSet<string>(Tested);
        try
        {
            Tested.Clear();
            SetVolume(0);
            double t = 10.0;
            for (int f = 0; f < 25; f++)
            {
                t += 0.032;
                StepSurface(Characters.PawBlack, "walk", 140.0, 0.032, t, true);
            }
            if (Tested.Count != 0)
                throw new InvalidDataException("StepSurface emitted sound while Volume == 0");

            SetVolume(60);
            for (int f = 0; f < 25; f++)
            {
                t += 0.032;
                StepSurface(Characters.PawBlack, "walk", 140.0, 0.032, t, false);
                StepSurface(Characters.PawBlack, "idle", 140.0, 0.032, t, true);
                StepSurface(Characters.PawBlack, "sit", 140.0, 0.032, t, true);
                StepSurface(Characters.PawBlack, "sleep", 140.0, 0.032, t, true);
                StepSurface(Characters.PawBlack, "walk", 21.5, 0.032, t, true);
            }
            if (Tested.Count != 0)
                throw new InvalidDataException("StepSurface violated enabled/state/speed<=22 gating");

            // Verify multi-channel reservation: playingVoices >= 4 must skip footsteps
            lock (gate) { playingVoices = 4; }
            try
            {
                for (int f = 0; f < 25; f++)
                {
                    t += 0.032;
                    StepSurface(Characters.PawBlack, "run", 360.0, 0.032, t, true);
                }
                if (Tested.Count != 0)
                    throw new InvalidDataException("StepSurface failed to reserve >=2 priority channels when playingVoices >= 4");
            }
            finally
            {
                lock (gate) { playingVoices = 0; }
            }

            // Verify natural cadence (run faster than walk) and strict A -> B alternation
            int walkFires = 0, runFires = 0;
            bool sawFirstAOnly = false;
            StepSurface(Characters.PawBlack, "idle", 0.0, 0.02, t, true);
            lock (gate) { surfaceRightFoot = false; }
            for (int f = 0; f < 100; f++) // 2.0s walk @ 120 px/s -> ~6..8 steps
            {
                int before = Tested.Count;
                t += 0.02;
                StepSurface(Characters.PawBlack, "walk", 120.0, 0.02, t, true);
                if (before == 0 && Tested.Count == 1 && Tested.Contains("step-cat-a") && !Tested.Contains("step-cat-b"))
                    sawFirstAOnly = true;
                if (Tested.Count > before)
                {
                    walkFires++;
                    Tested.Clear();
                }
            }
            StepSurface(Characters.PawBlack, "idle", 0.0, 0.02, t, true);
            for (int f = 0; f < 100; f++) // 2.0s run @ 380 px/s -> ~10..13 steps
            {
                t += 0.02;
                StepSurface(Characters.PawBlack, "run", 380.0, 0.02, t, true);
                if (Tested.Count > 0)
                {
                    runFires++;
                    Tested.Clear();
                }
            }
            if (!sawFirstAOnly || walkFires < 5 || walkFires > 9 || runFires <= walkFires || runFires < 9 || runFires > 15)
                throw new InvalidDataException("StepSurface cadence/alternation out of natural range (walk=" + walkFires + ", run=" + runFires + ")");

            // Exercise all 5 groups in walk & run so all 10 A/B clips fire and record in Tested
            int[] repCoats =
            {
                Characters.PawBlack,
                Characters.Chiikawa,
                Characters.Capybara,
                Characters.CoralCrab,
                Characters.Penguin
            };
            for (int ci = 0; ci < repCoats.Length; ci++)
            {
                StepSurface(repCoats[ci], "idle", 0.0, 0.02, t, true);
                for (int f = 0; f < 40; f++)
                {
                    t += 0.025;
                    StepSurface(repCoats[ci], (ci & 1) == 0 ? "walk" : "run", (ci & 1) == 0 ? 120.0 : 380.0, 0.025, t, true);
                }
            }
            for (int i = 0; i < SurfaceClipNames.Length; i++)
            {
                if (!Tested.Contains(SurfaceClipNames[i]))
                    throw new InvalidDataException("StepSurface did not exercise surface clip: " + SurfaceClipNames[i]);
            }
        }
        finally
        {
            Tested.Clear();
            foreach (string item in savedTested)
                Tested.Add(item);
            // Also retain the 10 verified surface clip names in Tested on silent test instances
            for (int i = 0; i < SurfaceClipNames.Length; i++)
                Tested.Add(SurfaceClipNames[i]);
            lock (gate)
            {
                surfaceWasMoving = false;
                surfaceStepAccum = 0.0;
                surfaceRightFoot = false;
                lastSurfaceNow = -1.0;
            }
            SetVolume(savedVol);
        }
    }

    void StopContinuous()
    {
        lock (gate)
        {
            if (disposed) return;
            stopGeneration++;
            playing = "";
            continuousPlaying = false;
            contStopSignal.Set();
        }
    }

    public void Stop()
    {
        lock (gate)
        {
            if (disposed) return;
            stopGeneration++;
            hardStopGeneration++;
            playing = "";
            previous = "";
            continuousPlaying = false;
            surfaceWasMoving = false;
            surfaceStepAccum = 0.0;
            hardStopSignal.Set();
            contStopSignal.Set();
        }
    }

    public void Dispose()
    {
        lock (gate)
        {
            if (disposed) return;
            disposed = true;
            stopGeneration++;
            hardStopGeneration++;
            playing = "";
            previous = "";
            continuousPlaying = false;
            hardStopSignal.Set();
            contStopSignal.Set();
        }
        bool allStopped = false;
        for (int i = 0; i < 40; i++)
        {
            lock (gate) { if (playingVoices <= 0) { allStopped = true; break; } }
            Thread.Sleep(10);
        }
        if (allStopped)
        {
            try { hardStopSignal.Dispose(); } catch (Exception) { }
            try { contStopSignal.Dispose(); } catch (Exception) { }
        }
    }
}
