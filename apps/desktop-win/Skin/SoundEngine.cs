using System.Buffers.Binary;
using System.Runtime.InteropServices;
using MyCursorPet.Native;

namespace MyCursorPet.Skin;

/// <summary>
/// Ultra-lightweight native Win32 waveOut PCM audio engine (`winmm.dll`).
/// Zero NuGet/WPF dependencies, supports real-time volume scaling (0..1),
/// mute toggle, and overlapping low-latency playback for skin `.wav` cues.
/// </summary>
public sealed class SoundEngine : IDisposable
{
    private sealed record WavClip(Win32Interop.WAVEFORMATEX Format, byte[] PcmData, int DurationMs);

    private sealed class VoiceHandle(string cue)
    {
        public string Cue { get; } = cue;
        public volatile bool Cancelled;
    }

    private readonly Dictionary<string, WavClip> _clips = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, long> _lastPlayedMs = new(StringComparer.OrdinalIgnoreCase);
    private readonly List<VoiceHandle> _activeHandles = new(MaxConcurrentVoices);
    private readonly object _sync = new();
    private int _activeVoices;
    private const int MaxConcurrentVoices = 4;
    private bool _disposed;

    public bool Enabled { get; set; } = true;
    public double MasterVolume { get; set; } = 0.8;
    public double SkinVolumeScale { get; set; } = 1.0;

    public int LoadedClipCount
    {
        get
        {
            lock (_sync) return _clips.Count;
        }
    }

    public void LoadFromSkin(LoadedSkin skin)
    {
        lock (_sync)
        {
            _clips.Clear();
            _lastPlayedMs.Clear();
            SkinVolumeScale = Math.Clamp(skin.Manifest.VolumeScale, 0.0, 1.0);

            foreach (var (cue, wavBytes) in skin.ResolvedSoundBytes)
            {
                if (TryParseWavBytes(wavBytes, out var clip) && clip is not null)
                    _clips[cue] = clip;
            }
            skin.ResolvedSoundBytes.Clear();

            foreach (var (cue, path) in skin.ResolvedSoundPaths)
            {
                if (_clips.ContainsKey(cue) || !path.EndsWith(".wav", StringComparison.OrdinalIgnoreCase))
                    continue;
                if (TryParseWav(path, out var clip) && clip is not null)
                    _clips[cue] = clip;
            }
        }
    }

    public void Play(string? cue)
    {
        if (_disposed || !Enabled || string.IsNullOrWhiteSpace(cue))
            return;

        double gain = Math.Clamp(MasterVolume * SkinVolumeScale, 0.0, 1.0);
        if (gain <= 0.005)
            return;

        WavClip? clip;
        lock (_sync)
        {
            if (!_clips.TryGetValue(cue, out clip))
                return;
            // Same 60 ms spacing per cue as the web engine: a double event must not double the sound.
            long now = Environment.TickCount64;
            if (_lastPlayedMs.TryGetValue(cue, out long last) && now - last < 60)
                return;
            _lastPlayedMs[cue] = now;
        }

        if (Interlocked.Increment(ref _activeVoices) > MaxConcurrentVoices)
        {
            Interlocked.Decrement(ref _activeVoices);
            return;
        }

        byte[] scaled = ScalePcm(clip.PcmData, clip.Format.wBitsPerSample, gain);
        var fmt = clip.Format;
        int durationMs = clip.DurationMs;
        var voice = new VoiceHandle(cue);
        lock (_sync)
            _activeHandles.Add(voice);

        ThreadPool.QueueUserWorkItem(_ =>
        {
            try
            {
                PlayBufferBlocking(fmt, scaled, durationMs, voice);
            }
            catch
            {
                // Non-fatal if audio device unavailable (e.g. headless server)
            }
            finally
            {
                lock (_sync)
                    _activeHandles.Remove(voice);
                Interlocked.Decrement(ref _activeVoices);
            }
        });
    }

    /// <summary>Stops any active playback of a specific cue (e.g. sleep/purr/loading) cleanly within &lt;= 10 ms.</summary>
    public void StopCue(string? cue)
    {
        if (string.IsNullOrWhiteSpace(cue)) return;
        lock (_sync)
        {
            for (int i = 0; i < _activeHandles.Count; i++)
            {
                if (string.Equals(_activeHandles[i].Cue, cue, StringComparison.OrdinalIgnoreCase))
                    _activeHandles[i].Cancelled = true;
            }
        }
    }

    /// <summary>Stops all currently playing cues (used on pause, mute, or shutdown).</summary>
    public void StopAll()
    {
        lock (_sync)
        {
            for (int i = 0; i < _activeHandles.Count; i++)
                _activeHandles[i].Cancelled = true;
        }
    }

    private void PlayBufferBlocking(Win32Interop.WAVEFORMATEX format, byte[] pcmBytes, int durationMs, VoiceHandle voice)
    {
        if (voice.Cancelled || Volatile.Read(ref _disposed))
            return;

        var fmtCopy = format;
        uint res = Win32Interop.waveOutOpen(out IntPtr hWaveOut, Win32Interop.WAVE_MAPPER, ref fmtCopy, IntPtr.Zero, IntPtr.Zero, 0);
        if (res != 0 || hWaveOut == IntPtr.Zero)
            return;

        GCHandle dataPin = GCHandle.Alloc(pcmBytes, GCHandleType.Pinned);
        IntPtr hdrPtr = Marshal.AllocHGlobal(Marshal.SizeOf<Win32Interop.WAVEHDR>());
        try
        {
            var hdr = new Win32Interop.WAVEHDR
            {
                lpData = dataPin.AddrOfPinnedObject(),
                dwBufferLength = (uint)pcmBytes.Length,
                dwFlags = 0,
                dwLoops = 0
            };
            Marshal.StructureToPtr(hdr, hdrPtr, false);

            uint hdrSize = (uint)Marshal.SizeOf<Win32Interop.WAVEHDR>();
            if (Win32Interop.waveOutPrepareHeader(hWaveOut, hdrPtr, hdrSize) == 0)
            {
                try
                {
                    if (!voice.Cancelled && Win32Interop.waveOutWrite(hWaveOut, hdrPtr, hdrSize) == 0)
                    {
                        int waited = 0;
                        int maxWait = Math.Clamp(durationMs + 400, 150, 8000);
                        while (waited < maxWait && !voice.Cancelled && !Volatile.Read(ref _disposed))
                        {
                            var current = Marshal.PtrToStructure<Win32Interop.WAVEHDR>(hdrPtr);
                            if ((current.dwFlags & Win32Interop.WHDR_DONE) != 0)
                                break;
                            Thread.Sleep(10);
                            waited += 10;
                        }
                    }
                }
                finally
                {
                    Win32Interop.waveOutReset(hWaveOut);
                    Win32Interop.waveOutUnprepareHeader(hWaveOut, hdrPtr, hdrSize);
                }
            }
        }
        finally
        {
            Marshal.FreeHGlobal(hdrPtr);
            dataPin.Free();
            Win32Interop.waveOutClose(hWaveOut);
        }
    }

    private static byte[] ScalePcm(byte[] source, ushort bitsPerSample, double gain)
    {
        byte[] output = new byte[source.Length];
        if (Math.Abs(gain - 1.0) < 0.005)
        {
            Buffer.BlockCopy(source, 0, output, 0, source.Length);
            return output;
        }

        if (bitsPerSample == 16)
        {
            for (int i = 0; i + 1 < source.Length; i += 2)
            {
                short sample = BinaryPrimitives.ReadInt16LittleEndian(source.AsSpan(i, 2));
                int scaled = (int)Math.Round(sample * gain);
                scaled = Math.Clamp(scaled, short.MinValue, short.MaxValue);
                BinaryPrimitives.WriteInt16LittleEndian(output.AsSpan(i, 2), (short)scaled);
            }
        }
        else if (bitsPerSample == 8)
        {
            for (int i = 0; i < source.Length; i++)
            {
                int centered = source[i] - 128;
                int scaled = (int)Math.Round(centered * gain) + 128;
                output[i] = (byte)Math.Clamp(scaled, 0, 255);
            }
        }
        else
        {
            Buffer.BlockCopy(source, 0, output, 0, source.Length);
        }

        return output;
    }

    private static bool TryParseWav(string path, out WavClip? clip)
    {
        clip = null;
        try
        {
            return TryParseWavBytes(File.ReadAllBytes(path), out clip);
        }
        catch
        {
            return false;
        }
    }

    private static bool TryParseWavBytes(byte[] bytes, out WavClip? clip)
    {
        clip = null;
        try
        {
            if (bytes.Length < 44) return false;
            if (bytes[0] != 'R' || bytes[1] != 'I' || bytes[2] != 'F' || bytes[3] != 'F') return false;
            if (bytes[8] != 'W' || bytes[9] != 'A' || bytes[10] != 'V' || bytes[11] != 'E') return false;

            Win32Interop.WAVEFORMATEX? fmt = null;
            byte[]? data = null;

            int offset = 12;
            while (offset + 8 <= bytes.Length)
            {
                string chunkId = System.Text.Encoding.ASCII.GetString(bytes, offset, 4);
                int chunkSize = BinaryPrimitives.ReadInt32LittleEndian(bytes.AsSpan(offset + 4, 4));
                offset += 8;
                if (chunkSize < 0 || offset + chunkSize > bytes.Length)
                    break;

                if (chunkId == "fmt " && chunkSize >= 16)
                {
                    ushort tag = BinaryPrimitives.ReadUInt16LittleEndian(bytes.AsSpan(offset, 2));
                    if (tag != Win32Interop.WAVE_FORMAT_PCM)
                        return false;

                    fmt = new Win32Interop.WAVEFORMATEX
                    {
                        wFormatTag = tag,
                        nChannels = BinaryPrimitives.ReadUInt16LittleEndian(bytes.AsSpan(offset + 2, 2)),
                        nSamplesPerSec = BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(offset + 4, 4)),
                        nAvgBytesPerSec = BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(offset + 8, 4)),
                        nBlockAlign = BinaryPrimitives.ReadUInt16LittleEndian(bytes.AsSpan(offset + 12, 2)),
                        wBitsPerSample = BinaryPrimitives.ReadUInt16LittleEndian(bytes.AsSpan(offset + 14, 2)),
                        cbSize = 0
                    };
                }
                else if (chunkId == "data")
                {
                    data = new byte[chunkSize];
                    Buffer.BlockCopy(bytes, offset, data, 0, chunkSize);
                }

                offset += chunkSize + (chunkSize & 1); // RIFF word-alignment
            }

            if (fmt is null || data is null || fmt.Value.nAvgBytesPerSec == 0)
                return false;

            int durationMs = Math.Max(50, (int)Math.Ceiling((double)data.Length / fmt.Value.nAvgBytesPerSec * 1000.0));
            clip = new WavClip(fmt.Value, data, durationMs);
            return true;
        }
        catch
        {
            return false;
        }
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        StopAll();
        lock (_sync)
        {
            _clips.Clear();
        }
    }
}
