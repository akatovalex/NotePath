using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using NotePath.Models;

namespace NotePath.Services;

public sealed class AudioEngine : IDisposable
{
    private const int SampleRate = 44100;
    private const int Channels = 2;
    private const int BufferFrames = 512;
    private const int BufferCount = 4;
    private const int MaxVoices = 32;
    private const uint CALLBACK_EVENT = 0x00050000;
    private const uint WAVE_MAPPER = 0xFFFFFFFF;
    private const uint WHDR_DONE = 0x00000001;

    private sealed class SynthVoice
    {
        public int MidiNote;
        public double Frequency;
        public double Phase;
        public double AgeSeconds;
        public double Velocity;
        public InstrumentTimbre Timbre;
        public bool IsReleased;
        public double ReleaseAge;
        public bool IsMetronome;
        public bool IsActive = true;
    }

    private sealed class AudioBufferSlot
    {
        public short[] Samples = Array.Empty<short>();
        public GCHandle SamplesHandle;
        public WaveHdr Header;
        public GCHandle HeaderHandle;
        public bool IsPrepared;
        public bool IsSubmitted;
    }

    private readonly object _voiceLock = new();
    private readonly List<SynthVoice> _voices = new(MaxVoices);
    private readonly AudioBufferSlot[] _buffers = new AudioBufferSlot[BufferCount];
    private readonly AutoResetEvent _bufferEvent = new(false);

    private IntPtr _waveOutHandle = IntPtr.Zero;
    private Thread? _renderThread;
    private volatile bool _running;
    private volatile bool _disposed;
    private double _masterVolume = 0.72;

    public double MasterVolume
    {
        get => _masterVolume;
        set => _masterVolume = Math.Clamp(value, 0.0, 1.0);
    }

    public bool IsAvailable { get; private set; }

    public AudioEngine()
    {
        InitializeWaveOut();
    }

    private void InitializeWaveOut()
    {
        try
        {
            var format = new WaveFormatEx
            {
                wFormatTag = 1, // PCM
                nChannels = Channels,
                nSamplesPerSec = SampleRate,
                wBitsPerSample = 16,
                nBlockAlign = (ushort)(Channels * 2),
                nAvgBytesPerSec = SampleRate * Channels * 2,
                cbSize = 0
            };

            uint res = waveOutOpen(
                out _waveOutHandle,
                WAVE_MAPPER,
                ref format,
                _bufferEvent.SafeWaitHandle.DangerousGetHandle(),
                IntPtr.Zero,
                CALLBACK_EVENT);

            if (res != 0 || _waveOutHandle == IntPtr.Zero)
            {
                IsAvailable = false;
                return;
            }

            int byteLength = BufferFrames * Channels * sizeof(short);
            uint hdrSize = (uint)Marshal.SizeOf<WaveHdr>();

            for (int i = 0; i < BufferCount; i++)
            {
                var slot = new AudioBufferSlot
                {
                    Samples = new short[BufferFrames * Channels]
                };
                slot.SamplesHandle = GCHandle.Alloc(slot.Samples, GCHandleType.Pinned);
                slot.Header = new WaveHdr
                {
                    lpData = slot.SamplesHandle.AddrOfPinnedObject(),
                    dwBufferLength = (uint)byteLength,
                    dwFlags = 0
                };
                slot.HeaderHandle = GCHandle.Alloc(slot.Header, GCHandleType.Pinned);

                uint prep = waveOutPrepareHeader(
                    _waveOutHandle,
                    slot.HeaderHandle.AddrOfPinnedObject(),
                    hdrSize);

                if (prep == 0)
                {
                    slot.IsPrepared = true;
                    slot.IsSubmitted = false;
                }

                _buffers[i] = slot;
            }

            IsAvailable = true;
            _running = true;
            _renderThread = new Thread(RenderLoop)
            {
                IsBackground = true,
                Priority = ThreadPriority.AboveNormal,
                Name = "NotePathAudioEngine"
            };
            _renderThread.Start();
        }
        catch
        {
            IsAvailable = false;
        }
    }

    public void NoteOn(int midiNote, InstrumentTimbre timbre = InstrumentTimbre.GrandPiano, double velocity = 0.85)
    {
        if (!IsAvailable || _disposed) return;

        lock (_voiceLock)
        {
            foreach (var v in _voices)
            {
                if (!v.IsMetronome && v.MidiNote == midiNote && !v.IsReleased)
                {
                    v.IsReleased = true;
                    v.ReleaseAge = 0;
                }
            }

            if (_voices.Count >= MaxVoices)
            {
                _voices.RemoveAt(0);
            }

            _voices.Add(new SynthVoice
            {
                MidiNote = midiNote,
                Frequency = MusicTheory.MidiToFrequency(midiNote),
                Velocity = Math.Clamp(velocity, 0.1, 1.0),
                Timbre = timbre,
                IsReleased = timbre == InstrumentTimbre.AcousticGuitar
            });
        }
    }

    public void NoteOff(int midiNote)
    {
        if (!IsAvailable || _disposed) return;

        lock (_voiceLock)
        {
            foreach (var v in _voices)
            {
                if (!v.IsMetronome && v.MidiNote == midiNote && !v.IsReleased)
                {
                    v.IsReleased = true;
                    v.ReleaseAge = 0;
                }
            }
        }
    }

    public void PlayMetronomeClick(bool accent)
    {
        if (!IsAvailable || _disposed) return;

        lock (_voiceLock)
        {
            if (_voices.Count >= MaxVoices)
            {
                _voices.RemoveAt(0);
            }

            _voices.Add(new SynthVoice
            {
                MidiNote = accent ? 88 : 76,
                Frequency = accent ? 1320.0 : 880.0,
                Velocity = accent ? 0.85 : 0.55,
                IsMetronome = true,
                IsReleased = true
            });
        }
    }

    public async Task PlaySequenceAsync(
        int[] midiNotes,
        bool asChord,
        InstrumentTimbre timbre,
        CancellationToken ct = default)
    {
        if (!IsAvailable || _disposed || midiNotes.Length == 0) return;

        try
        {
            if (asChord)
            {
                int strumDelay = timbre == InstrumentTimbre.AcousticGuitar ? 32 : 12;
                for (int i = 0; i < midiNotes.Length; i++)
                {
                    ct.ThrowIfCancellationRequested();
                    NoteOn(midiNotes[i], timbre, 0.78);
                    if (strumDelay > 0 && i < midiNotes.Length - 1)
                    {
                        await Task.Delay(strumDelay, ct);
                    }
                }
                await Task.Delay(900, ct);
                foreach (var n in midiNotes)
                {
                    NoteOff(n);
                }
            }
            else
            {
                foreach (var n in midiNotes)
                {
                    ct.ThrowIfCancellationRequested();
                    NoteOn(n, timbre, 0.85);
                    await Task.Delay(440, ct);
                    NoteOff(n);
                    await Task.Delay(70, ct);
                }
            }
        }
        catch (OperationCanceledException)
        {
            StopAll();
        }
    }

    public void StopAll()
    {
        lock (_voiceLock)
        {
            foreach (var v in _voices)
            {
                v.IsReleased = true;
            }
        }
    }

    private void RenderLoop()
    {
        int flagsOffset = (int)Marshal.OffsetOf<WaveHdr>(nameof(WaveHdr.dwFlags));
        uint hdrSize = (uint)Marshal.SizeOf<WaveHdr>();

        while (_running)
        {
            bool wroteAny = false;
            for (int i = 0; i < BufferCount; i++)
            {
                var slot = _buffers[i];
                if (slot == null || !slot.IsPrepared) continue;

                IntPtr hdrPtr = slot.HeaderHandle.AddrOfPinnedObject();
                uint flags = (uint)Marshal.ReadInt32(hdrPtr, flagsOffset);
                if (!slot.IsSubmitted || (flags & WHDR_DONE) != 0)
                {
                    FillBuffer(slot.Samples);
                    uint writeRes = waveOutWrite(_waveOutHandle, hdrPtr, hdrSize);
                    if (writeRes == 0)
                    {
                        slot.IsSubmitted = true;
                        wroteAny = true;
                    }
                }
            }

            if (!wroteAny)
            {
                _bufferEvent.WaitOne(20);
            }
        }
    }

    private void FillBuffer(short[] buffer)
    {
        const double dt = 1.0 / SampleRate;
        const double twoPi = Math.PI * 2.0;
        double vol = _masterVolume;

        lock (_voiceLock)
        {
            for (int frame = 0; frame < BufferFrames; frame++)
            {
                double mix = 0.0;

                for (int i = _voices.Count - 1; i >= 0; i--)
                {
                    var v = _voices[i];
                    double sample = RenderVoiceSample(v, dt, twoPi);
                    mix += sample;

                    if (!v.IsActive)
                    {
                        _voices.RemoveAt(i);
                    }
                }

                double shaped = Math.Tanh(mix * vol * 0.55);
                short pcm = (short)Math.Clamp(shaped * 32767.0, short.MinValue, short.MaxValue);

                int idx = frame * 2;
                buffer[idx] = pcm;
                buffer[idx + 1] = pcm;
            }
        }
    }

    private static double RenderVoiceSample(SynthVoice v, double dt, double twoPi)
    {
        v.AgeSeconds += dt;
        v.Phase += twoPi * v.Frequency * dt;
        if (v.Phase > twoPi * 1024.0)
        {
            v.Phase -= twoPi * 1024.0;
        }

        if (v.IsMetronome)
        {
            double env = Math.Exp(-v.AgeSeconds * 95.0);
            if (v.AgeSeconds > 0.06)
            {
                v.IsActive = false;
                return 0.0;
            }
            return Math.Sin(v.Phase) * env * v.Velocity;
        }

        double attack;
        double decay;
        double wave;

        switch (v.Timbre)
        {
            case InstrumentTimbre.ElectricPiano:
            {
                attack = Math.Min(1.0, v.AgeSeconds / 0.006);
                decay = Math.Exp(-v.AgeSeconds * 1.45);
                double bell = Math.Exp(-v.AgeSeconds * 14.0) * 0.28 * Math.Sin(v.Phase * 4.0);
                double tremolo = 1.0 - 0.07 * (0.5 + 0.5 * Math.Sin(twoPi * 4.5 * v.AgeSeconds));
                wave = (Math.Sin(v.Phase) * 0.85 + Math.Sin(v.Phase * 2.0) * 0.22 + bell) * tremolo;
                break;
            }

            case InstrumentTimbre.AcousticGuitar:
            {
                attack = Math.Min(1.0, v.AgeSeconds / 0.0025);
                double pitchFactor = Math.Clamp(v.Frequency / 220.0, 0.6, 2.5);
                decay = Math.Exp(-v.AgeSeconds * (1.35 + pitchFactor * 0.45));
                double h2Decay = Math.Exp(-v.AgeSeconds * 3.8);
                double h3Decay = Math.Exp(-v.AgeSeconds * 6.5);
                double h4Decay = Math.Exp(-v.AgeSeconds * 10.0);
                wave = Math.Sin(v.Phase) * 0.68
                     + Math.Sin(v.Phase * 2.0) * 0.36 * h2Decay
                     + Math.Sin(v.Phase * 3.0) * 0.22 * h3Decay
                     + Math.Sin(v.Phase * 4.0) * 0.14 * h4Decay
                     + Math.Sin(v.Phase * 5.0) * 0.08 * h4Decay;
                break;
            }

            default:
            {
                attack = Math.Min(1.0, v.AgeSeconds / 0.004);
                double pitchDecay = 1.15 + Math.Clamp((v.Frequency - 130.0) / 500.0, 0.0, 1.8);
                decay = Math.Exp(-v.AgeSeconds * pitchDecay);
                double brightness = Math.Exp(-v.AgeSeconds * 5.5);
                wave = Math.Sin(v.Phase) * 0.76
                     + Math.Sin(v.Phase * 2.0) * 0.32 * Math.Exp(-v.AgeSeconds * 2.2)
                     + Math.Sin(v.Phase * 3.0) * 0.16 * brightness
                     + Math.Sin(v.Phase * 4.0) * 0.09 * brightness
                     + Math.Sin(v.Phase * 5.0) * 0.05 * Math.Exp(-v.AgeSeconds * 9.0);
                break;
            }
        }

        double envTotal = attack * decay;
        if (v.IsReleased && v.Timbre != InstrumentTimbre.AcousticGuitar)
        {
            v.ReleaseAge += dt;
            double relEnv = Math.Exp(-v.ReleaseAge * 18.0);
            envTotal *= relEnv;
            if (v.ReleaseAge > 0.28 || envTotal < 0.0005)
            {
                v.IsActive = false;
            }
        }
        else if (envTotal < 0.0008 || v.AgeSeconds > 5.5)
        {
            v.IsActive = false;
        }

        return wave * envTotal * v.Velocity;
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _running = false;
        _bufferEvent.Set();

        if (_renderThread != null && _renderThread.IsAlive)
        {
            _renderThread.Join(500);
        }

        if (_waveOutHandle != IntPtr.Zero)
        {
            try
            {
                waveOutReset(_waveOutHandle);
                uint hdrSize = (uint)Marshal.SizeOf<WaveHdr>();
                for (int i = 0; i < _buffers.Length; i++)
                {
                    var slot = _buffers[i];
                    if (slot == null) continue;
                    if (slot.IsPrepared && slot.HeaderHandle.IsAllocated)
                    {
                        waveOutUnprepareHeader(_waveOutHandle, slot.HeaderHandle.AddrOfPinnedObject(), hdrSize);
                        slot.IsPrepared = false;
                    }
                    if (slot.HeaderHandle.IsAllocated) slot.HeaderHandle.Free();
                    if (slot.SamplesHandle.IsAllocated) slot.SamplesHandle.Free();
                }
                waveOutClose(_waveOutHandle);
            }
            catch
            {
            }
            _waveOutHandle = IntPtr.Zero;
        }

        _bufferEvent.Dispose();
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct WaveFormatEx
    {
        public ushort wFormatTag;
        public ushort nChannels;
        public uint nSamplesPerSec;
        public uint nAvgBytesPerSec;
        public ushort nBlockAlign;
        public ushort wBitsPerSample;
        public ushort cbSize;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct WaveHdr
    {
        public IntPtr lpData;
        public uint dwBufferLength;
        public uint dwBytesRecorded;
        public IntPtr dwUser;
        public uint dwFlags;
        public uint dwLoops;
        public IntPtr lpNext;
        public IntPtr reserved;
    }

    [DllImport("winmm.dll")]
    private static extern uint waveOutOpen(
        out IntPtr hWaveOut,
        uint uDeviceID,
        ref WaveFormatEx lpFormat,
        IntPtr dwCallback,
        IntPtr dwInstance,
        uint fdwOpen);

    [DllImport("winmm.dll")]
    private static extern uint waveOutPrepareHeader(IntPtr hWaveOut, IntPtr lpWaveOutHdr, uint uSize);

    [DllImport("winmm.dll")]
    private static extern uint waveOutWrite(IntPtr hWaveOut, IntPtr lpWaveOutHdr, uint uSize);

    [DllImport("winmm.dll")]
    private static extern uint waveOutUnprepareHeader(IntPtr hWaveOut, IntPtr lpWaveOutHdr, uint uSize);

    [DllImport("winmm.dll")]
    private static extern uint waveOutReset(IntPtr hWaveOut);

    [DllImport("winmm.dll")]
    private static extern uint waveOutClose(IntPtr hWaveOut);
}