using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;

// Unified polyphonic audio engine:
// - Non-blocking multi-voice winmm waveOut mixer + species voices
// - Thread-safe state synchronization + CALLBACK_EVENT zero-CPU playback wait + safe unprepare guard
sealed class Effects : IDisposable
{
    [StructLayout(LayoutKind.Sequential, Pack = 2)]
    struct WaveFormat { public ushort tag, channels; public uint rate, bytes; public ushort align, bits, extra; }

    [StructLayout(LayoutKind.Sequential)]
    struct WaveHdr { public IntPtr data; public uint length, recorded; public IntPtr user; public uint flags, loops; public IntPtr next, reserved; }

    const int CALLBACK_EVENT = 0x00050000;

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

    readonly Dictionary<string, Clip> clips = new Dictionary<string, Clip>();
    readonly Dictionary<string, DateTime> lastStarted = new Dictionary<string, DateTime>();
    readonly object gate = new object();
    readonly ManualResetEvent hardStopSignal = new ManualResetEvent(false);
    readonly ManualResetEvent contStopSignal = new ManualResetEvent(false);
    readonly bool silent;
    volatile bool disposed;
    int playingVoices;
    int stopGeneration;
    bool continuousPlaying;
    string previous = "", playing = "";
    double lastPat = -1, lastVoice = -1, lastSleep = -10, sleepStart;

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
                playing = "";
                continuousPlaying = false;
                hardStopSignal.Set();
                contStopSignal.Set();
            }
            else
            {
                hardStopSignal.Reset();
            }
        }
    }

    public void Play(string name)
    {
        int vol;
        int gen;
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
            if (playingVoices >= 6) return;
            lastStarted[name] = now;
            playingVoices++;
            playing = name;
            hardStopSignal.Reset();
            if (isStoppable) { continuousPlaying = true; contStopSignal.Reset(); }
            gen = stopGeneration;
        }
        ThreadPool.QueueUserWorkItem(delegate
        {
            try { PlayWaveOut(clip, vol, gen, isStoppable); }
            catch (Exception) { }
            finally
            {
                lock (gate) { playingVoices = Math.Max(0, playingVoices - 1); }
            }
        });
    }

    void PlayWaveOut(Clip clip, int vol, int gen, bool stoppable)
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
                    if (disposed || (stoppable && Volatile.Read(ref stopGeneration) != gen)) break;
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
            playing = "";
            previous = "";
            continuousPlaying = false;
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
