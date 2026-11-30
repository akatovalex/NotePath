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
        public double PhaseDetuneUp;
        public double PhaseDetuneDown;
        public double AgeSeconds;
        public double Velocity;
        public InstrumentTimbre Timbre;
        public bool IsReleased;
        public double ReleaseAge;
        public bool IsMetronome;
        public bool IsActive = true;

        // Линия задержки для физического моделирования струны (Karplus-Strong)
        public double[]? DelayLine;
        public int DelayIndex;
        public double DampingFactor;
        public double PrevFiltered;
        public double BodyResonanceState;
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
                wFormatTag = 1,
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

        double freq = MusicTheory.MidiToFrequency(midiNote);
        bool isPlucked = timbre is InstrumentTimbre.AcousticGuitar or InstrumentTimbre.NylonGuitar;

        double[]? delayLine = null;
        double damping = 0.996;
        if (isPlucked)
        {
            int len = Math.Clamp((int)Math.Round(SampleRate / freq), 16, 2048);
            delayLine = BuildKarplusStrongExcitation(len, timbre == InstrumentTimbre.NylonGuitar);
            double pitchNorm = Math.Clamp((midiNote - 40) / 44.0, 0.0, 1.0);
            damping = timbre == InstrumentTimbre.NylonGuitar
                ? 0.9968 - pitchNorm * 0.0022
                : 0.9978 - pitchNorm * 0.0018;
        }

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
                Frequency = freq,
                Velocity = Math.Clamp(velocity, 0.1, 1.0),
                Timbre = timbre,
                IsReleased = isPlucked,
                DelayLine = delayLine,
                DampingFactor = damping
            });
        }
    }

    private static double[] BuildKarplusStrongExcitation(int length, bool isNylon)
    {
        var buf = new double[length];
        var rng = Random.Shared;

        // Имитация щипка в точке ~1/5 длины струны + фильтрация жёсткости медиатора/пальца
        int pickPos = Math.Max(2, length / 5);
        double lp = 0.0;
        double smoothAlpha = isNylon ? 0.28 : 0.56;

        for (int i = 0; i < length; i++)
        {
            double white = rng.NextDouble() * 2.0 - 1.0;
            double triangle = i < pickPos
                ? (double)i / pickPos
                : 1.0 - (double)(i - pickPos) / Math.Max(1, length - pickPos);
            double raw = white * 0.65 + (triangle * 2.0 - 1.0) * 0.35;
            lp += smoothAlpha * (raw - lp);
            buf[i] = lp;
        }

        // Убираем постоянную составляющую (DC offset)
        double mean = 0.0;
        for (int i = 0; i < length; i++) mean += buf[i];
        mean /= length;
        for (int i = 0; i < length; i++) buf[i] -= mean;

        return buf;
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

        bool isGuitar = timbre is InstrumentTimbre.AcousticGuitar
            or InstrumentTimbre.NylonGuitar
            or InstrumentTimbre.CleanElectricGuitar;

        try
        {
            if (asChord)
            {
                int strumDelay = isGuitar ? 34 : 12;
                for (int i = 0; i < midiNotes.Length; i++)
                {
                    ct.ThrowIfCancellationRequested();
                    NoteOn(midiNotes[i], timbre, 0.80);
                    if (strumDelay > 0 && i < midiNotes.Length - 1)
                    {
                        await Task.Delay(strumDelay, ct);
                    }
                }
                await Task.Delay(950, ct);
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

                double shaped = Math.Tanh(mix * vol * 0.58);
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

        if (v.IsMetronome)
        {
            v.Phase += twoPi * v.Frequency * dt;
            double env = Math.Exp(-v.AgeSeconds * 95.0);
            if (v.AgeSeconds > 0.06)
            {
                v.IsActive = false;
                return 0.0;
            }
            return Math.Sin(v.Phase) * env * v.Velocity;
        }

        // Физическая модель щипковой струны Karplus-Strong (Акустическая и Классическая гитара)
        if (v.DelayLine != null)
        {
            var line = v.DelayLine;
            int idx = v.DelayIndex;
            int nextIdx = (idx + 1) % line.Length;

            double current = line[idx];
            double next = line[nextIdx];

            // Низкочастотное демпфирование потерь на верхнем порожке и в воздухе
            double blend = v.Timbre == InstrumentTimbre.NylonGuitar ? 0.58 : 0.48;
            double avg = current * (1.0 - blend) + next * blend;
            double filtered = (avg * 0.85 + v.PrevFiltered * 0.15) * v.DampingFactor;
            v.PrevFiltered = filtered;
            line[idx] = filtered;
            v.DelayIndex = nextIdx;

            // Лёгкий резонанс корпуса гитары (~110-180 Гц)
            v.BodyResonanceState += 0.032 * (current - v.BodyResonanceState);
            double output = current * 0.88 + v.BodyResonanceState * 0.42;

            if (v.AgeSeconds > 4.2 || (v.AgeSeconds > 0.35 && Math.Abs(output) < 0.0006))
            {
                v.IsActive = false;
            }

            return output * v.Velocity * 1.45;
        }

        v.Phase += twoPi * v.Frequency * dt;
        if (v.Phase > twoPi * 1024.0) v.Phase -= twoPi * 1024.0;

        double attack;
        double decay;
        double wave;
        double releaseRate = 18.0;

        switch (v.Timbre)
        {
            case InstrumentTimbre.UprightPiano:
            {
                // Кабинетное пианино: мягкая войлочная атака, тёплый унисон
                v.PhaseDetuneUp += twoPi * (v.Frequency * 1.0011) * dt;
                v.PhaseDetuneDown += twoPi * (v.Frequency * 0.9989) * dt;
                if (v.PhaseDetuneUp > twoPi * 1024.0) v.PhaseDetuneUp -= twoPi * 1024.0;
                if (v.PhaseDetuneDown > twoPi * 1024.0) v.PhaseDetuneDown -= twoPi * 1024.0;

                attack = Math.Min(1.0, v.AgeSeconds / 0.008);
                double pitchDecay = 1.25 + Math.Clamp((v.Frequency - 130.0) / 480.0, 0.0, 1.9);
                decay = Math.Exp(-v.AgeSeconds * pitchDecay);

                double unison = (Math.Sin(v.Phase) + 0.55 * Math.Sin(v.PhaseDetuneUp) + 0.55 * Math.Sin(v.PhaseDetuneDown)) * 0.48;
                double h2 = Math.Sin(v.Phase * 2.001) * 0.26 * Math.Exp(-v.AgeSeconds * 2.8);
                double h3 = Math.Sin(v.Phase * 3.003) * 0.11 * Math.Exp(-v.AgeSeconds * 6.0);
                double feltThump = Math.Exp(-v.AgeSeconds * 110.0) * 0.14 * Math.Sin(v.Phase * 0.5);
                wave = unison + h2 + h3 + feltThump;
                break;
            }

            case InstrumentTimbre.ElectricPiano:
            {
                attack = Math.Min(1.0, v.AgeSeconds / 0.005);
                decay = Math.Exp(-v.AgeSeconds * 1.35);
                double tineBell = Math.Exp(-v.AgeSeconds * 16.0) * 0.30 * Math.Sin(v.Phase * 7.0);
                double h2 = Math.Sin(v.Phase * 2.0) * 0.24 * Math.Exp(-v.AgeSeconds * 2.5);
                double tremolo = 1.0 - 0.08 * (0.5 + 0.5 * Math.Sin(twoPi * 4.4 * v.AgeSeconds));
                wave = (Math.Sin(v.Phase) * 0.85 + h2 + tineBell) * tremolo;
                break;
            }

            case InstrumentTimbre.CleanElectricGuitar:
            {
                // Магнитный звукосниматель: плотная середина, плавный сустейн
                attack = Math.Min(1.0, v.AgeSeconds / 0.004);
                decay = Math.Exp(-v.AgeSeconds * 1.15);
                double pickClick = Math.Exp(-v.AgeSeconds * 160.0) * 0.22 * Math.Sin(v.Phase * 5.2);
                double h2 = Math.Sin(v.Phase * 2.0) * 0.38 * Math.Exp(-v.AgeSeconds * 2.2);
                double h3 = Math.Sin(v.Phase * 3.0) * 0.18 * Math.Exp(-v.AgeSeconds * 4.0);
                double h4 = Math.Sin(v.Phase * 4.0) * 0.07 * Math.Exp(-v.AgeSeconds * 7.0);
                wave = Math.Sin(v.Phase) * 0.72 + h2 + h3 + h4 + pickClick;
                releaseRate = 22.0;
                break;
            }

            case InstrumentTimbre.WarmSynthPad:
            {
                // Аналоговый синт-пэд: медленная атака, широкий унисон и плавное затухание
                v.PhaseDetuneUp += twoPi * (v.Frequency * 1.0032) * dt;
                v.PhaseDetuneDown += twoPi * (v.Frequency * 0.9968) * dt;
                if (v.PhaseDetuneUp > twoPi * 1024.0) v.PhaseDetuneUp -= twoPi * 1024.0;
                if (v.PhaseDetuneDown > twoPi * 1024.0) v.PhaseDetuneDown -= twoPi * 1024.0;

                attack = Math.Min(1.0, v.AgeSeconds / 0.095);
                decay = Math.Exp(-v.AgeSeconds * 0.45);
                double s1 = Math.Sin(v.Phase) + 0.22 * Math.Sin(v.Phase * 2.0) + 0.08 * Math.Sin(v.Phase * 3.0);
                double s2 = Math.Sin(v.PhaseDetuneUp) + 0.18 * Math.Sin(v.PhaseDetuneUp * 2.0);
                double s3 = Math.Sin(v.PhaseDetuneDown) + 0.18 * Math.Sin(v.PhaseDetuneDown * 2.0);
                wave = (s1 + s2 + s3) * 0.34;
                releaseRate = 4.5;
                break;
            }

            case InstrumentTimbre.HammondOrgan:
            {
                // Электроорган (регистры 16' + 8' + 5 1/3' + 4' + 2 2/3')
                attack = Math.Min(1.0, v.AgeSeconds / 0.003);
                decay = Math.Exp(-v.AgeSeconds * 0.25);
                double keyClick = Math.Exp(-v.AgeSeconds * 220.0) * 0.20 * Math.Sin(v.Phase * 6.0);
                double rotary = 1.0 - 0.06 * (0.5 + 0.5 * Math.Sin(twoPi * 6.2 * v.AgeSeconds));
                wave = (Math.Sin(v.Phase * 0.5) * 0.35
                      + Math.Sin(v.Phase) * 0.55
                      + Math.Sin(v.Phase * 1.5) * 0.28
                      + Math.Sin(v.Phase * 2.0) * 0.40
                      + Math.Sin(v.Phase * 3.0) * 0.20
                      + keyClick) * rotary * 0.72;
                releaseRate = 28.0;
                break;
            }

            default: // GrandPiano — концертный рояль с 3-струнным унисоном, негармоничностью и ударом молоточка
            {
                v.PhaseDetuneUp += twoPi * (v.Frequency * 1.0007) * dt;
                v.PhaseDetuneDown += twoPi * (v.Frequency * 0.9993) * dt;
                if (v.PhaseDetuneUp > twoPi * 1024.0) v.PhaseDetuneUp -= twoPi * 1024.0;
                if (v.PhaseDetuneDown > twoPi * 1024.0) v.PhaseDetuneDown -= twoPi * 1024.0;

                attack = Math.Min(1.0, v.AgeSeconds / 0.0035);
                double pitchDecay = 0.95 + Math.Clamp((v.Frequency - 110.0) / 520.0, 0.0, 1.7);
                // Двухфазное затухание струны рояля (быстрый спад атаки + долгий резонанс деки)
                double promptDecay = Math.Exp(-v.AgeSeconds * (pitchDecay * 2.1)) * 0.45;
                double sustainDecay = Math.Exp(-v.AgeSeconds * (pitchDecay * 0.72)) * 0.55;
                decay = promptDecay + sustainDecay;

                double fundamental = (Math.Sin(v.Phase) + 0.65 * Math.Sin(v.PhaseDetuneUp) + 0.65 * Math.Sin(v.PhaseDetuneDown)) * 0.44;
                double h2 = Math.Sin(v.Phase * 2.0012) * 0.34 * Math.Exp(-v.AgeSeconds * 2.0);
                double h3 = Math.Sin(v.Phase * 3.0036) * 0.20 * Math.Exp(-v.AgeSeconds * 3.8);
                double h4 = Math.Sin(v.Phase * 4.0075) * 0.12 * Math.Exp(-v.AgeSeconds * 6.2);
                double h5 = Math.Sin(v.Phase * 5.0130) * 0.06 * Math.Exp(-v.AgeSeconds * 9.5);
                double hammer = Math.Exp(-v.AgeSeconds * 135.0) * 0.18 * Math.Sin(v.Phase * 2.5);

                wave = fundamental + h2 + h3 + h4 + h5 + hammer;
                break;
            }
        }

        double envTotal = attack * decay;
        if (v.IsReleased)
        {
            v.ReleaseAge += dt;
            double relEnv = Math.Exp(-v.ReleaseAge * releaseRate);
            envTotal *= relEnv;
            if (envTotal < 0.0005)
            {
                v.IsActive = false;
            }
        }
        else if (envTotal < 0.0008 || v.AgeSeconds > 6.5)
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