using System;
using System.Collections.Generic;
using System.Linq;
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
    private const int MaxVoices = 36;
    private const uint CALLBACK_EVENT = 0x00050000;
    private const uint WAVE_MAPPER = 0xFFFFFFFF;
    private const uint WHDR_DONE = 0x00000001;

    private sealed class StringWaveguide
    {
        public readonly double[] Buffer;
        public readonly int IntDelay;
        public readonly double FracDelay;
        public readonly double LoopGain;
        public readonly double BrightnessBlend;
        public readonly double DispersionCoeff;
        public int WriteIndex;
        public double PrevOut;
        public double AllpassState;

        public StringWaveguide(
            double frequency,
            double tauSeconds,
            double brightnessBlend,
            double[] excitation,
            double dispersionCoeff = 0.0)
        {
            double exactPeriod = Math.Clamp(SampleRate / frequency, 16.0, 2040.0);
            IntDelay = (int)Math.Floor(exactPeriod);
            FracDelay = exactPeriod - IntDelay;
            Buffer = new double[IntDelay + 2];

            LoopGain = Math.Exp(-1.0 / (frequency * tauSeconds));
            BrightnessBlend = brightnessBlend;
            DispersionCoeff = dispersionCoeff;

            int copyLen = Math.Min(Buffer.Length, excitation.Length);
            Array.Copy(excitation, Buffer, copyLen);
        }

        public double Tick(double dampingMultiplier)
        {
            int len = Buffer.Length;
            int idxA = WriteIndex - IntDelay;
            if (idxA < 0) idxA += len;
            int idxB = idxA - 1;
            if (idxB < 0) idxB += len;

            double delayed = Buffer[idxA] * (1.0 - FracDelay) + Buffer[idxB] * FracDelay;

            if (DispersionCoeff > 0.0001)
            {
                double ap = DispersionCoeff * (delayed - AllpassState) + PrevOut;
                AllpassState = ap;
                delayed = delayed * 0.72 + ap * 0.28;
            }

            double filtered = delayed * (1.0 - BrightnessBlend) + PrevOut * BrightnessBlend;
            PrevOut = filtered;

            double nextSample = filtered * LoopGain * dampingMultiplier;
            Buffer[WriteIndex] = nextSample;

            WriteIndex++;
            if (WriteIndex >= len) WriteIndex = 0;

            return delayed;
        }
    }

    private sealed class SynthVoice
    {
        public int MidiNote;
        public int GuitarStringIndex = -1;
        public double Frequency;
        public double Phase;
        public double PhaseDetuneUp;
        public double PhaseDetuneDown;
        public double AgeSeconds;
        public double Velocity;
        public double Pan;
        public InstrumentTimbre Timbre;
        public bool IsReleased;
        public double ReleaseAge;
        public bool IsMetronome;
        public bool IsDrum;
        public int DrumPiece;
        public double NoiseState;
        public double NoiseHpState;
        public bool IsActive = true;

        public StringWaveguide[]? Strings;
        public bool IgnoreNoteOff;
        public double BodyFilterLow;
        public double BodyFilterMid;
        public double BodyFilterHigh;
        public double HammerImpulse;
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

    public void NoteOn(
        int midiNote,
        InstrumentTimbre timbre = InstrumentTimbre.SteinwayGrand,
        double velocity = 0.85,
        int guitarStringIndex = -1)
    {
        if (!IsAvailable || _disposed) return;

        double vel = Math.Clamp(velocity, 0.1, 1.0);

        if (timbre == InstrumentTimbre.DrumKit)
        {
            lock (_voiceLock)
            {
                if (_voices.Count >= MaxVoices) _voices.RemoveAt(0);
                _voices.Add(new SynthVoice
                {
                    MidiNote = midiNote,
                    Velocity = vel,
                    Timbre = timbre,
                    IsDrum = true,
                    DrumPiece = ((midiNote % 12) + 12) % 12,
                    IgnoreNoteOff = true
                });
            }
            return;
        }

        int effectiveMidi = timbre == InstrumentTimbre.BassGuitar && guitarStringIndex < 0 && midiNote >= 48
            ? Math.Max(28, midiNote - 12)
            : midiNote;

        double freq = MusicTheory.MidiToFrequency(effectiveMidi);
        double pitchNorm = Math.Clamp((effectiveMidi - 28) / 56.0, 0.0, 1.0);

        double pan = timbre is InstrumentTimbre.SteinwayGrand or InstrumentTimbre.GrandPiano or InstrumentTimbre.UprightPiano
            ? Math.Clamp((effectiveMidi - 60) / 48.0, -0.34, 0.34)
            : 0.0;

        StringWaveguide[]? waveguides = null;
        bool ignoreNoteOff = false;
        double hammerImpulse = 0.0;

        if (timbre is InstrumentTimbre.AcousticGuitar or InstrumentTimbre.NylonGuitar or InstrumentTimbre.BassGuitar)
        {
            bool isNylon = timbre == InstrumentTimbre.NylonGuitar;
            bool isBass = timbre == InstrumentTimbre.BassGuitar;
            int periodLen = Math.Clamp((int)Math.Ceiling(SampleRate / freq) + 2, 18, 2200);
            var exc = BuildPluckedExcitation(periodLen, isNylon, isBass, vel);

            double tau = isBass
                ? 3.1 - pitchNorm * 0.7
                : isNylon
                    ? 2.65 - pitchNorm * 0.75
                    : 3.60 - pitchNorm * 0.95;
            double blend = isBass ? 0.42 : isNylon ? 0.34 : 0.18;

            waveguides = new[] { new StringWaveguide(freq, tau, blend, exc) };
            ignoreNoteOff = !isBass || guitarStringIndex >= 0;
        }
        else if (timbre == InstrumentTimbre.SteinwayGrand)
        {
            int periodLen = Math.Clamp((int)Math.Ceiling(SampleRate / freq) + 2, 18, 2048);
            double tau = 5.4 - pitchNorm * 2.5;
            double blend = 0.18 + pitchNorm * 0.14;
            double dispersion = 0.05 + pitchNorm * 0.18;

            var excL = BuildSteinwayHammerExcitation(periodLen, vel, 1);
            var excC = BuildSteinwayHammerExcitation(periodLen, vel, 2);
            var excR = BuildSteinwayHammerExcitation(periodLen, vel, 3);

            waveguides = new[]
            {
                new StringWaveguide(freq * 0.99958, tau * 0.99, blend * 1.03, excL, dispersion),
                new StringWaveguide(freq,           tau * 1.05, blend * 0.92, excC, dispersion * 0.9),
                new StringWaveguide(freq * 1.00046, tau * 0.97, blend * 1.05, excR, dispersion * 1.1)
            };
            hammerImpulse = 0.32 * vel;
        }
        else if (timbre is InstrumentTimbre.GrandPiano or InstrumentTimbre.UprightPiano)
        {
            bool isGrand = timbre == InstrumentTimbre.GrandPiano;
            int periodLen = Math.Clamp((int)Math.Ceiling(SampleRate / freq) + 2, 18, 2048);

            double tau = isGrand
                ? 4.6 - pitchNorm * 2.1
                : 3.4 - pitchNorm * 1.6;
            double blend = isGrand
                ? 0.22 + pitchNorm * 0.14
                : 0.32 + pitchNorm * 0.16;

            var exc1 = BuildPianoHammerExcitation(periodLen, isGrand, vel, seedOffset: 1);
            var exc2 = BuildPianoHammerExcitation(periodLen, isGrand, vel, seedOffset: 2);

            if (isGrand)
            {
                var exc3 = BuildPianoHammerExcitation(periodLen, true, vel, seedOffset: 3);
                waveguides = new[]
                {
                    new StringWaveguide(freq * 0.99968, tau, blend, exc1),
                    new StringWaveguide(freq, tau * 1.03, blend * 0.94, exc2),
                    new StringWaveguide(freq * 1.00038, tau * 0.98, blend * 1.04, exc3)
                };
                hammerImpulse = 0.22 * vel;
            }
            else
            {
                waveguides = new[]
                {
                    new StringWaveguide(freq * 0.99935, tau, blend, exc1),
                    new StringWaveguide(freq * 1.00072, tau * 0.97, blend * 1.05, exc2)
                };
                hammerImpulse = 0.28 * vel;
            }
        }

        lock (_voiceLock)
        {
            foreach (var v in _voices)
            {
                if (v.IsMetronome || v.IsDrum) continue;

                if (guitarStringIndex >= 0 && v.GuitarStringIndex == guitarStringIndex && !v.IsReleased)
                {
                    v.IgnoreNoteOff = false;
                    v.IsReleased = true;
                    v.ReleaseAge = 0;
                }
                else if (guitarStringIndex < 0 && v.MidiNote == midiNote && !v.IsReleased)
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
                GuitarStringIndex = guitarStringIndex,
                Frequency = freq,
                Velocity = vel,
                Pan = pan,
                Timbre = timbre,
                Strings = waveguides,
                IgnoreNoteOff = ignoreNoteOff,
                HammerImpulse = hammerImpulse
            });
        }
    }

    public async Task StrumGuitarAsync(
        IReadOnlyList<(int StringIndex, int MidiNote)> strings,
        bool downstroke,
        InstrumentTimbre timbre,
        int delayMs = 20,
        Action<int>? onStringPlucked = null,
        CancellationToken ct = default)
    {
        if (!IsAvailable || _disposed || strings.Count == 0) return;

        var ordered = downstroke
            ? strings.OrderBy(s => s.StringIndex).ToList()
            : strings.OrderByDescending(s => s.StringIndex).ToList();

        try
        {
            for (int i = 0; i < ordered.Count; i++)
            {
                ct.ThrowIfCancellationRequested();
                var (strIdx, midi) = ordered[i];
                double vel = downstroke
                    ? 0.86 - i * 0.02
                    : 0.84 - i * 0.015;
                NoteOn(midi, timbre, vel, guitarStringIndex: strIdx);
                onStringPlucked?.Invoke(strIdx);

                if (delayMs > 0 && i < ordered.Count - 1)
                {
                    await Task.Delay(delayMs, ct);
                }
            }
        }
        catch (OperationCanceledException)
        {
        }
    }

    private static double[] BuildPluckedExcitation(int length, bool isNylon, bool isBass, double velocity)
    {
        var buf = new double[length];
        var rng = Random.Shared;

        int pickPos = Math.Max(2, length / (isBass ? 4 : 5));
        double lp = 0.0;
        double smoothAlpha = isBass
            ? Math.Clamp(0.18 + velocity * 0.12, 0.16, 0.36)
            : isNylon
                ? Math.Clamp(0.24 + velocity * 0.14, 0.2, 0.45)
                : Math.Clamp(0.46 + velocity * 0.24, 0.4, 0.78);

        for (int i = 0; i < length; i++)
        {
            double white = rng.NextDouble() * 2.0 - 1.0;
            double triangle = i < pickPos
                ? (double)i / pickPos
                : 1.0 - (double)(i - pickPos) / Math.Max(1, length - pickPos);
            double sineWeight = isBass ? 0.35 * Math.Sin(2.0 * Math.PI * i / length) : 0.0;
            double raw = white * 0.54 + (triangle * 2.0 - 1.0) * 0.46 + sineWeight;
            lp += smoothAlpha * (raw - lp);
            buf[i] = lp;
        }

        RemoveDcOffset(buf);
        return buf;
    }

    private static double[] BuildSteinwayHammerExcitation(int length, double velocity, int stringIdx)
    {
        var buf = new double[length];
        var rng = Random.Shared;

        int strikePoint = Math.Max(2, (int)(length / 7.5));
        double lp1 = 0.0;
        double lp2 = 0.0;
        double feltAlpha = Math.Clamp(0.36 + velocity * 0.34, 0.32, 0.74);
        double phaseOffset = stringIdx * 0.62;

        for (int i = 0; i < length; i++)
        {
            double env = i < strikePoint
                ? Math.Sin(Math.PI * 0.5 * i / strikePoint)
                : Math.Exp(-(double)(i - strikePoint) / Math.Max(2.0, length * 0.42));

            double t = (double)i / length;
            double harmonics = Math.Sin(2.0 * Math.PI * t + phaseOffset) * 0.62
                             + Math.Sin(4.0 * Math.PI * t + phaseOffset * 1.4) * 0.30
                             + Math.Sin(6.0 * Math.PI * t + phaseOffset * 2.1) * 0.14
                             + (rng.NextDouble() * 2.0 - 1.0) * 0.28;

            double raw = harmonics * env;
            lp1 += feltAlpha * (raw - lp1);
            lp2 += (feltAlpha * 0.88) * (lp1 - lp2);
            buf[i] = lp2;
        }

        RemoveDcOffset(buf);
        return buf;
    }

    private static double[] BuildPianoHammerExcitation(int length, bool isGrand, double velocity, int seedOffset)
    {
        var buf = new double[length];
        var rng = Random.Shared;

        int strikePoint = Math.Max(2, length / 7);
        double lp = 0.0;
        double feltBrightness = isGrand
            ? Math.Clamp(0.32 + velocity * 0.30, 0.28, 0.68)
            : Math.Clamp(0.22 + velocity * 0.22, 0.20, 0.48);

        double phaseShift = seedOffset * 0.45;
        for (int i = 0; i < length; i++)
        {
            double env = i < strikePoint
                ? Math.Sin(Math.PI * 0.5 * i / strikePoint)
                : Math.Exp(-(double)(i - strikePoint) / Math.Max(2.0, length * 0.35));

            double harmonicSeed = Math.Sin(2.0 * Math.PI * i / length + phaseShift) * 0.55
                                + Math.Sin(4.0 * Math.PI * i / length + phaseShift * 1.7) * 0.25
                                + (rng.NextDouble() * 2.0 - 1.0) * 0.35;

            double raw = harmonicSeed * env;
            lp += feltBrightness * (raw - lp);
            buf[i] = lp;
        }

        RemoveDcOffset(buf);
        return buf;
    }

    private static void RemoveDcOffset(double[] buf)
    {
        double mean = 0.0;
        for (int i = 0; i < buf.Length; i++) mean += buf[i];
        mean /= buf.Length;
        for (int i = 0; i < buf.Length; i++) buf[i] -= mean;
    }

    public void NoteOff(int midiNote)
    {
        if (!IsAvailable || _disposed) return;

        lock (_voiceLock)
        {
            foreach (var v in _voices)
            {
                if (!v.IsMetronome && !v.IsDrum && !v.IgnoreNoteOff && v.MidiNote == midiNote && !v.IsReleased)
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
            or InstrumentTimbre.CleanElectricGuitar
            or InstrumentTimbre.BassGuitar;

        try
        {
            if (asChord)
            {
                int strumDelay = isGuitar ? 22 : 14;
                for (int i = 0; i < midiNotes.Length; i++)
                {
                    ct.ThrowIfCancellationRequested();
                    NoteOn(midiNotes[i], timbre, 0.82);
                    if (strumDelay > 0 && i < midiNotes.Length - 1)
                    {
                        await Task.Delay(strumDelay, ct);
                    }
                }
                await Task.Delay(1800, ct);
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

    public async Task PlaySongAsync(
        SongDefinition song,
        InstrumentTimbre timbre,
        bool useGuitarStrings,
        Action<int>? onStepStarted = null,
        CancellationToken ct = default)
    {
        if (!IsAvailable || _disposed || song.Steps.Count == 0) return;

        try
        {
            for (int i = 0; i < song.Steps.Count; i++)
            {
                ct.ThrowIfCancellationRequested();
                var step = song.Steps[i];
                onStepStarted?.Invoke(i);

                if (useGuitarStrings && step.GuitarPositions.Count > 0)
                {
                    var ordered = step.GuitarPositions.OrderBy(p => p.StringIndex).ToList();
                    int strumDelay = ordered.Count > 1 ? 22 : 0;
                    for (int s = 0; s < ordered.Count; s++)
                    {
                        ct.ThrowIfCancellationRequested();
                        var gp = ordered[s];
                        NoteOn(gp.MidiNote, timbre, 0.85, guitarStringIndex: gp.StringIndex);
                        if (strumDelay > 0 && s < ordered.Count - 1)
                        {
                            await Task.Delay(strumDelay, ct);
                        }
                    }
                }
                else
                {
                    foreach (int midi in step.MidiNotes)
                    {
                        NoteOn(midi, timbre, 0.84, guitarStringIndex: -1);
                    }
                }

                await Task.Delay(step.DurationMs, ct);
                foreach (int midi in step.MidiNotes)
                {
                    NoteOff(midi);
                }

                if (step.PauseAfterMs > 0)
                {
                    await Task.Delay(step.PauseAfterMs, ct);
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
                if (!v.IgnoreNoteOff)
                {
                    v.IsReleased = true;
                }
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
                double mixL = 0.0;
                double mixR = 0.0;

                for (int i = _voices.Count - 1; i >= 0; i--)
                {
                    var v = _voices[i];
                    RenderVoiceSampleStereo(v, dt, twoPi, out double sL, out double sR);
                    mixL += sL;
                    mixR += sR;

                    if (!v.IsActive)
                    {
                        _voices.RemoveAt(i);
                    }
                }

                double shapedL = Math.Tanh(mixL * vol * 0.62);
                double shapedR = Math.Tanh(mixR * vol * 0.62);

                int idx = frame * 2;
                buffer[idx] = (short)Math.Clamp(shapedL * 32767.0, short.MinValue, short.MaxValue);
                buffer[idx + 1] = (short)Math.Clamp(shapedR * 32767.0, short.MinValue, short.MaxValue);
            }
        }
    }

    private static void RenderVoiceSampleStereo(SynthVoice v, double dt, double twoPi, out double outL, out double outR)
    {
        v.AgeSeconds += dt;

        if (v.IsMetronome)
        {
            v.Phase += twoPi * v.Frequency * dt;
            double env = Math.Exp(-v.AgeSeconds * 95.0);
            if (v.AgeSeconds > 0.06)
            {
                v.IsActive = false;
                outL = outR = 0.0;
                return;
            }
            double s = Math.Sin(v.Phase) * env * v.Velocity;
            outL = outR = s;
            return;
        }

        if (v.IsDrum)
        {
            double s = RenderDrumSample(v, dt, twoPi);
            outL = outR = s;
            return;
        }

        if (v.Timbre == InstrumentTimbre.SteinwayGrand && v.Strings != null)
        {
            double damperMul = 1.0;
            double releaseEnv = 1.0;

            if (v.IsReleased)
            {
                v.ReleaseAge += dt;
                damperMul = 0.9958;
                releaseEnv = Math.Exp(-v.ReleaseAge * 11.5);
            }

            double sLeftStr = v.Strings[0].Tick(damperMul);
            double sCenterStr = v.Strings[1].Tick(damperMul);
            double sRightStr = v.Strings[2].Tick(damperMul);

            double monoSum = (sLeftStr + sCenterStr + sRightStr) * 0.577;

            v.BodyFilterLow += 0.019 * (monoSum - v.BodyFilterLow);
            v.BodyFilterMid += 0.042 * (monoSum - v.BodyFilterMid);
            v.BodyFilterHigh += 0.098 * (monoSum - v.BodyFilterHigh);

            double soundboard = v.BodyFilterLow * 0.44
                              + (v.BodyFilterMid - v.BodyFilterLow) * 0.30
                              + (v.BodyFilterHigh - v.BodyFilterMid) * 0.18;

            v.Phase += twoPi * (v.Frequency * 2.0018) * dt;
            if (v.Phase > twoPi * 1024.0) v.Phase -= twoPi * 1024.0;
            double duplexShimmer = Math.Sin(v.Phase) * 0.045 * Math.Exp(-v.AgeSeconds * 1.35) * v.Velocity;

            double hammerKnock = 0.0;
            if (v.HammerImpulse > 0.0005 && v.AgeSeconds < 0.035)
            {
                double knockFreq = 115.0 + Math.Clamp(v.Frequency * 0.22, 0.0, 140.0);
                hammerKnock = v.HammerImpulse * Math.Exp(-v.AgeSeconds * 145.0) * Math.Sin(twoPi * knockFreq * v.AgeSeconds);
            }

            double baseL = (sLeftStr * 0.48 + sCenterStr * 0.34 + sRightStr * 0.18) * 0.92 + soundboard + duplexShimmer + hammerKnock;
            double baseR = (sRightStr * 0.48 + sCenterStr * 0.34 + sLeftStr * 0.18) * 0.92 + soundboard - duplexShimmer * 0.6 + hammerKnock;

            double panL = Math.Clamp(1.0 - v.Pan, 0.55, 1.35);
            double panR = Math.Clamp(1.0 + v.Pan, 0.55, 1.35);

            outL = baseL * panL * releaseEnv * 1.62 * v.Velocity;
            outR = baseR * panR * releaseEnv * 1.62 * v.Velocity;

            if ((v.IsReleased && releaseEnv < 0.0006) ||
                v.AgeSeconds > 8.0 ||
                (v.AgeSeconds > 0.6 && Math.Abs(outL) + Math.Abs(outR) < 0.0006))
            {
                v.IsActive = false;
            }
            return;
        }

        if (v.Strings != null)
        {
            double damperMul = 1.0;
            double releaseEnv = 1.0;

            if (v.IsReleased && !v.IgnoreNoteOff)
            {
                v.ReleaseAge += dt;
                damperMul = 0.9965;
                releaseEnv = Math.Exp(-v.ReleaseAge * 13.5);
            }

            double sum = 0.0;
            for (int s = 0; s < v.Strings.Length; s++)
            {
                sum += v.Strings[s].Tick(damperMul);
            }
            sum /= Math.Sqrt(v.Strings.Length);

            double output;
            if (v.Timbre == InstrumentTimbre.BassGuitar)
            {
                v.BodyFilterLow += 0.018 * (sum - v.BodyFilterLow);
                double subFund = Math.Sin(v.Phase) * 0.32 * Math.Exp(-v.AgeSeconds * 1.4);
                v.Phase += twoPi * v.Frequency * dt;
                output = (sum * 0.85 + v.BodyFilterLow * 0.75 + subFund) * releaseEnv * 1.75;
            }
            else if (v.Timbre is InstrumentTimbre.AcousticGuitar or InstrumentTimbre.NylonGuitar)
            {
                v.BodyFilterLow += 0.024 * (sum - v.BodyFilterLow);
                v.BodyFilterMid += 0.075 * (sum - v.BodyFilterMid);
                double body = v.BodyFilterLow * 0.45 + (v.BodyFilterMid - v.BodyFilterLow) * 0.25;
                output = (sum * 0.92 + body) * 1.65;
            }
            else
            {
                v.BodyFilterLow += 0.028 * (sum - v.BodyFilterLow);
                v.BodyFilterMid += 0.090 * (sum - v.BodyFilterMid);
                double soundboard = v.BodyFilterLow * 0.38 + (v.BodyFilterMid - v.BodyFilterLow) * 0.22;

                double hammerThump = 0.0;
                if (v.HammerImpulse > 0.0005 && v.AgeSeconds < 0.03)
                {
                    hammerThump = v.HammerImpulse * Math.Exp(-v.AgeSeconds * 160.0) * Math.Sin(twoPi * 145.0 * v.AgeSeconds);
                }

                output = (sum * 0.95 + soundboard + hammerThump) * releaseEnv * 1.55;
            }

            if ((v.IsReleased && !v.IgnoreNoteOff && releaseEnv < 0.0006) ||
                v.AgeSeconds > 7.5 ||
                (v.AgeSeconds > 0.5 && Math.Abs(output) < 0.0004))
            {
                v.IsActive = false;
            }

            double finalSample = output * v.Velocity;
            outL = finalSample * Math.Clamp(1.0 - v.Pan, 0.6, 1.3);
            outR = finalSample * Math.Clamp(1.0 + v.Pan, 0.6, 1.3);
            return;
        }

        v.Phase += twoPi * v.Frequency * dt;
        if (v.Phase > twoPi * 1024.0) v.Phase -= twoPi * 1024.0;

        double attack;
        double decay;
        double wave;
        double releaseRate = 18.0;
        double minActiveAge = 0.12;

        switch (v.Timbre)
        {
            case InstrumentTimbre.ElectricPiano:
            {
                attack = Math.Min(1.0, v.AgeSeconds / 0.005);
                decay = Math.Exp(-v.AgeSeconds * 1.15);
                double tineBell = Math.Exp(-v.AgeSeconds * 15.0) * 0.30 * Math.Sin(v.Phase * 7.0);
                double h2 = Math.Sin(v.Phase * 2.0) * 0.25 * Math.Exp(-v.AgeSeconds * 2.2);
                double tremolo = 1.0 - 0.08 * (0.5 + 0.5 * Math.Sin(twoPi * 4.4 * v.AgeSeconds));
                wave = (Math.Sin(v.Phase) * 0.85 + h2 + tineBell) * tremolo;
                break;
            }

            case InstrumentTimbre.CleanElectricGuitar:
            {
                attack = Math.Min(1.0, v.AgeSeconds / 0.004);
                decay = Math.Exp(-v.AgeSeconds * 0.72);
                double pickClick = Math.Exp(-v.AgeSeconds * 150.0) * 0.22 * Math.Sin(v.Phase * 5.2);
                double h2 = Math.Sin(v.Phase * 2.0) * 0.40 * Math.Exp(-v.AgeSeconds * 1.6);
                double h3 = Math.Sin(v.Phase * 3.0) * 0.20 * Math.Exp(-v.AgeSeconds * 3.0);
                double h4 = Math.Sin(v.Phase * 4.0) * 0.08 * Math.Exp(-v.AgeSeconds * 5.2);
                wave = Math.Sin(v.Phase) * 0.74 + h2 + h3 + h4 + pickClick;
                releaseRate = 16.0;
                break;
            }

            case InstrumentTimbre.WarmSynthPad:
            {
                v.PhaseDetuneUp += twoPi * (v.Frequency * 1.0038) * dt;
                v.PhaseDetuneDown += twoPi * (v.Frequency * 0.9962) * dt;
                if (v.PhaseDetuneUp > twoPi * 1024.0) v.PhaseDetuneUp -= twoPi * 1024.0;
                if (v.PhaseDetuneDown > twoPi * 1024.0) v.PhaseDetuneDown -= twoPi * 1024.0;

                minActiveAge = 0.35;
                attack = Math.Min(1.0, v.AgeSeconds / 0.11);
                decay = Math.Exp(-v.AgeSeconds * 0.28);

                double s1 = Math.Sin(v.Phase) + 0.30 * Math.Sin(v.Phase * 2.0) + 0.12 * Math.Sin(v.Phase * 3.0);
                double s2 = Math.Sin(v.PhaseDetuneUp) + 0.24 * Math.Sin(v.PhaseDetuneUp * 2.0);
                double s3 = Math.Sin(v.PhaseDetuneDown) + 0.24 * Math.Sin(v.PhaseDetuneDown * 2.0);
                double sub = Math.Sin(v.Phase * 0.5) * 0.28;
                double raw = (s1 + s2 + s3) * 0.34 + sub;

                v.BodyFilterLow += 0.14 * (raw - v.BodyFilterLow);
                wave = v.BodyFilterLow * 1.25;
                releaseRate = 4.2;
                break;
            }

            default:
            {
                attack = Math.Min(1.0, v.AgeSeconds / 0.003);
                decay = Math.Exp(-v.AgeSeconds * 0.20);
                double keyClick = Math.Exp(-v.AgeSeconds * 220.0) * 0.20 * Math.Sin(v.Phase * 6.0);
                double rotary = 1.0 - 0.06 * (0.5 + 0.5 * Math.Sin(twoPi * 6.2 * v.AgeSeconds));
                wave = (Math.Sin(v.Phase * 0.5) * 0.35
                      + Math.Sin(v.Phase) * 0.55
                      + Math.Sin(v.Phase * 1.5) * 0.28
                      + Math.Sin(v.Phase * 2.0) * 0.40
                      + Math.Sin(v.Phase * 3.0) * 0.20
                      + keyClick) * rotary * 0.78;
                releaseRate = 24.0;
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
        else if ((v.AgeSeconds > minActiveAge && envTotal < 0.0008) || v.AgeSeconds > 7.5)
        {
            v.IsActive = false;
        }

        outL = outR = wave * envTotal * v.Velocity;
    }

    private static double RenderDrumSample(SynthVoice v, double dt, double twoPi)
    {
        double t = v.AgeSeconds;
        double white = Random.Shared.NextDouble() * 2.0 - 1.0;

        v.NoiseHpState += 0.55 * (white - v.NoiseHpState);
        double hpNoise = white - v.NoiseHpState;

        switch (v.DrumPiece)
        {
            case 0:
            {
                if (t > 0.38) { v.IsActive = false; return 0.0; }
                double freq = 46.0 + 115.0 * Math.Exp(-t * 48.0);
                v.Phase += twoPi * freq * dt;
                double body = Math.Sin(v.Phase) * Math.Exp(-t * 11.5);
                double click = Math.Exp(-t * 260.0) * 0.45 * white;
                return (body * 1.25 + click) * v.Velocity;
            }

            case 1:
            {
                if (t > 0.12) { v.IsActive = false; return 0.0; }
                v.Phase += twoPi * 415.0 * dt;
                double tone = Math.Sin(v.Phase) + 0.65 * Math.Sin(v.Phase * 2.75);
                return tone * Math.Exp(-t * 68.0) * v.Velocity;
            }

            case 2:
            {
                if (t > 0.32) { v.IsActive = false; return 0.0; }
                double freq = 182.0 + 55.0 * Math.Exp(-t * 60.0);
                v.Phase += twoPi * freq * dt;
                double shell = (Math.Sin(v.Phase) * 0.65 + Math.Sin(v.Phase * 1.81) * 0.35) * Math.Exp(-t * 22.0);
                v.NoiseState += 0.35 * (white - v.NoiseState);
                double wires = v.NoiseState * Math.Exp(-t * 16.5);
                return (shell * 0.85 + wires * 0.95) * v.Velocity;
            }

            case 3:
            {
                if (t > 0.34) { v.IsActive = false; return 0.0; }
                double burst = 0.0;
                if (t < 0.042)
                {
                    double local = (t % 0.011) / 0.011;
                    burst = Math.Exp(-local * 5.0);
                }
                double tail = Math.Exp(-Math.Max(0.0, t - 0.03) * 15.0) * 0.65;
                v.NoiseState += 0.32 * (hpNoise - v.NoiseState);
                return v.NoiseState * (burst + tail) * 1.25 * v.Velocity;
            }

            case 4:
            case 5:
            case 7:
            {
                if (t > 0.42) { v.IsActive = false; return 0.0; }
                double baseFreq = v.DrumPiece == 4 ? 74.0 : v.DrumPiece == 5 ? 108.0 : 148.0;
                double freq = baseFreq + 42.0 * Math.Exp(-t * 34.0);
                v.Phase += twoPi * freq * dt;
                double skin = Math.Sin(v.Phase) + 0.25 * Math.Sin(v.Phase * 1.58);
                return skin * Math.Exp(-t * 10.5) * 1.15 * v.Velocity;
            }

            case 6:
            case 8:
            {
                double maxT = v.DrumPiece == 6 ? 0.085 : 0.12;
                double rate = v.DrumPiece == 6 ? 68.0 : 48.0;
                if (t > maxT) { v.IsActive = false; return 0.0; }
                v.Phase += twoPi * 540.0 * dt;
                double metal = Math.Sin(v.Phase * 1.48) * Math.Sin(v.Phase * 2.13) * 0.45 + hpNoise * 0.75;
                return metal * Math.Exp(-t * rate) * v.Velocity;
            }

            case 10:
            {
                if (t > 0.46) { v.IsActive = false; return 0.0; }
                v.Phase += twoPi * 540.0 * dt;
                double metal = Math.Sin(v.Phase * 1.48) * Math.Sin(v.Phase * 2.13) * 0.42 + hpNoise * 0.78;
                return metal * Math.Exp(-t * 9.5) * 0.9 * v.Velocity;
            }

            case 9:
            {
                if (t > 1.45) { v.IsActive = false; return 0.0; }
                v.Phase += twoPi * 410.0 * dt;
                double shimmer = Math.Sin(v.Phase * 1.73) * Math.Sin(v.Phase * 2.91) * 0.38 + hpNoise * 0.85;
                return shimmer * Math.Exp(-t * 3.1) * 0.95 * v.Velocity;
            }

            default:
            {
                if (t > 0.95) { v.IsActive = false; return 0.0; }
                v.Phase += twoPi * 620.0 * dt;
                double ping = Math.Sin(v.Phase * 4.5) * Math.Exp(-t * 18.0) * 0.45;
                double wash = (Math.Sin(v.Phase * 1.62) * 0.30 + hpNoise * 0.65) * Math.Exp(-t * 4.8);
                return (ping + wash) * 0.95 * v.Velocity;
            }
        }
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