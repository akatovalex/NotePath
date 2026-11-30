using System;
using System.Collections.Generic;
using System.Linq;

namespace NotePath.Models;

public enum InstrumentTimbre
{
    GrandPiano = 0,
    UprightPiano = 1,
    ElectricPiano = 2,
    AcousticGuitar = 3,
    NylonGuitar = 4,
    CleanElectricGuitar = 5,
    BassGuitar = 6,
    DrumKit = 7,
    WarmSynthPad = 8,
    HammondOrgan = 9
}

public enum LessonTrack
{
    Theory,
    Piano,
    Guitar,
    EarTraining
}

public enum ExerciseType
{
    Quiz,
    PlayPianoNotes,
    PlayPianoChord,
    EarRecognize,
    GuitarFretboard
}

public sealed class GuitarPosition
{
    /// <summary>Номер струны: 0 = 6-я (нижняя E2), 5 = 1-я (верхняя E4).</summary>
    public int StringIndex { get; init; }
    /// <summary>Лад: 0 = открытая струна, 1..12 = прижатый лад.</summary>
    public int Fret { get; init; }

    public GuitarPosition(int stringIndex, int fret)
    {
        StringIndex = stringIndex;
        Fret = fret;
    }

    public int MidiNote => MusicTheory.GuitarOpenStrings[StringIndex] + Fret;
}

public sealed class LessonExercise
{
    public ExerciseType Type { get; init; }
    public string Prompt { get; init; } = string.Empty;
    public string Hint { get; init; } = string.Empty;
    public string Explanation { get; init; } = string.Empty;

    public string[] Options { get; init; } = Array.Empty<string>();
    public int CorrectOptionIndex { get; init; }

    public int[] TargetMidiNotes { get; init; } = Array.Empty<int>();
    public bool PlayAsChord { get; init; }
    public InstrumentTimbre AudioTimbre { get; init; } = InstrumentTimbre.GrandPiano;

    public GuitarPosition[] TargetGuitarPositions { get; init; } = Array.Empty<GuitarPosition>();
}

public sealed class LessonDefinition
{
    public int Id { get; init; }
    public int ModuleId { get; init; }
    public string Title { get; init; } = string.Empty;
    public string Subtitle { get; init; } = string.Empty;
    public LessonTrack Track { get; init; }
    public int XpReward { get; init; } = 25;
    public string TheoryMarkdown { get; init; } = string.Empty;
    public int[] DemoMidiNotes { get; init; } = Array.Empty<int>();
    public bool DemoAsChord { get; init; }
    public InstrumentTimbre DemoTimbre { get; init; } = InstrumentTimbre.GrandPiano;
    public GuitarPosition[] DemoGuitarShape { get; init; } = Array.Empty<GuitarPosition>();
    public List<LessonExercise> Exercises { get; init; } = new();
}

public sealed class ModuleDefinition
{
    public int Id { get; init; }
    public string Title { get; init; } = string.Empty;
    public string Description { get; init; } = string.Empty;
    public string AccentHex { get; init; } = "#6366F1";
    public List<LessonDefinition> Lessons { get; init; } = new();
}

public sealed class ChordDiagramPreset
{
    public string Name { get; init; } = string.Empty;
    public string Category { get; init; } = string.Empty;
    public int[] MidiNotes { get; init; } = Array.Empty<int>();
    public GuitarPosition[] GuitarShape { get; init; } = Array.Empty<GuitarPosition>();
    public int[] MutedStrings { get; init; } = Array.Empty<int>();
}

public static class MusicTheory
{
    public static readonly string[] NoteNamesSharp =
        { "C", "C#", "D", "D#", "E", "F", "F#", "G", "G#", "A", "A#", "B" };

    public static readonly string[] NoteNamesRu =
        { "До", "До#", "Ре", "Ре#", "Ми", "Фа", "Фа#", "Соль", "Соль#", "Ля", "Ля#", "Си" };

    public static readonly (InstrumentTimbre Timbre, string DisplayName)[] AllTimbres =
    {
        (InstrumentTimbre.GrandPiano, "Концертный рояль"),
        (InstrumentTimbre.UprightPiano, "Кабинетное пианино"),
        (InstrumentTimbre.ElectricPiano, "Электропиано (Rhodes)"),
        (InstrumentTimbre.AcousticGuitar, "Акустическая гитара (сталь)"),
        (InstrumentTimbre.NylonGuitar, "Классическая гитара (нейлон)"),
        (InstrumentTimbre.CleanElectricGuitar, "Электрогитара Clean"),
        (InstrumentTimbre.BassGuitar, "Бас-гитара (Finger Bass)"),
        (InstrumentTimbre.DrumKit, "Ударные (Drum Kit)"),
        (InstrumentTimbre.WarmSynthPad, "Аналоговый синт-пэд"),
        (InstrumentTimbre.HammondOrgan, "Электроорган (Tonewheel)")
    };

    /// <summary>Стандартный строй гитары: 6-я (E2=40), 5-я (A2=45), 4-я (D3=50), 3-я (G3=55), 2-я (B3=59), 1-я (E4=64).</summary>
    public static readonly int[] GuitarOpenStrings = { 40, 45, 50, 55, 59, 64 };
    public static readonly string[] GuitarStringNames = { "E2", "A2", "D3", "G3", "B3", "E4" };

    public static double MidiToFrequency(int midiNote)
    {
        return 440.0 * Math.Pow(2.0, (midiNote - 69) / 12.0);
    }

    public static string MidiToName(int midiNote, bool includeOctave = true)
    {
        int pc = ((midiNote % 12) + 12) % 12;
        int octave = (midiNote / 12) - 1;
        return includeOctave ? $"{NoteNamesSharp[pc]}{octave}" : NoteNamesSharp[pc];
    }

    public static string MidiToRuName(int midiNote)
    {
        int pc = ((midiNote % 12) + 12) % 12;
        return NoteNamesRu[pc];
    }

    public static string GetDrumName(int midiNote)
    {
        int pc = ((midiNote % 12) + 12) % 12;
        return pc switch
        {
            0 => "Бочка (Kick)",
            1 => "Римшот (Rimshot)",
            2 => "Рабочий барабан (Snare)",
            3 => "Хлопок (Hand Clap)",
            4 => "Низкий том (Floor Tom)",
            5 => "Средний том (Mid Tom)",
            6 => "Закрытый хай-хэт (Closed Hi-Hat)",
            7 => "Высокий том (High Tom)",
            8 => "Педальный хэт (Pedal Hi-Hat)",
            9 => "Крэш-тарелка (Crash Cymbal)",
            10 => "Открытый хай-хэт (Open Hi-Hat)",
            _ => "Райд-тарелка (Ride Cymbal)"
        };
    }

    public static bool IsBlackKey(int midiNote)
    {
        int pc = ((midiNote % 12) + 12) % 12;
        return pc is 1 or 3 or 6 or 8 or 10;
    }

    public static int[] BuildScale(int rootMidi, int[] intervals)
    {
        var result = new int[intervals.Length];
        for (int i = 0; i < intervals.Length; i++)
        {
            result[i] = rootMidi + intervals[i];
        }
        return result;
    }

    public static readonly Dictionary<string, int[]> ScaleIntervals = new()
    {
        ["Мажор (Ионийский)"] = new[] { 0, 2, 4, 5, 7, 9, 11, 12 },
        ["Натуральный минор (Эолийский)"] = new[] { 0, 2, 3, 5, 7, 8, 10, 12 },
        ["Гармонический минор"] = new[] { 0, 2, 3, 5, 7, 8, 11, 12 },
        ["Минорная пентатоника"] = new[] { 0, 3, 5, 7, 10, 12 },
        ["Мажорная пентатоника"] = new[] { 0, 2, 4, 7, 9, 12 },
        ["Блюзовая гамма"] = new[] { 0, 3, 5, 6, 7, 10, 12 },
        ["Дорийский лад"] = new[] { 0, 2, 3, 5, 7, 9, 10, 12 },
        ["Фригийский лад"] = new[] { 0, 1, 3, 5, 7, 8, 10, 12 },
        ["Лидийский лад"] = new[] { 0, 2, 4, 6, 7, 9, 11, 12 },
        ["Миксолидийский лад"] = new[] { 0, 2, 4, 5, 7, 9, 10, 12 }
    };

    public static readonly List<ChordDiagramPreset> GuitarChordPresets = new()
    {
        // --- МАЖОРНЫЕ ---
        new ChordDiagramPreset
        {
            Name = "C", Category = "Мажорные",
            MidiNotes = new[] { 48, 52, 55, 60, 64 },
            MutedStrings = new[] { 0 },
            GuitarShape = new[] { new GuitarPosition(1,3), new GuitarPosition(2,2), new GuitarPosition(3,0), new GuitarPosition(4,1), new GuitarPosition(5,0) }
        },
        new ChordDiagramPreset
        {
            Name = "D", Category = "Мажорные",
            MidiNotes = new[] { 50, 57, 62, 66 },
            MutedStrings = new[] { 0, 1 },
            GuitarShape = new[] { new GuitarPosition(2,0), new GuitarPosition(3,2), new GuitarPosition(4,3), new GuitarPosition(5,2) }
        },
        new ChordDiagramPreset
        {
            Name = "E", Category = "Мажорные",
            MidiNotes = new[] { 40, 47, 52, 56, 59, 64 },
            GuitarShape = new[] { new GuitarPosition(0,0), new GuitarPosition(1,2), new GuitarPosition(2,2), new GuitarPosition(3,1), new GuitarPosition(4,0), new GuitarPosition(5,0) }
        },
        new ChordDiagramPreset
        {
            Name = "F", Category = "Мажорные",
            MidiNotes = new[] { 41, 48, 53, 57, 60, 65 },
            GuitarShape = new[] { new GuitarPosition(0,1), new GuitarPosition(1,3), new GuitarPosition(2,3), new GuitarPosition(3,2), new GuitarPosition(4,1), new GuitarPosition(5,1) }
        },
        new ChordDiagramPreset
        {
            Name = "G", Category = "Мажорные",
            MidiNotes = new[] { 43, 47, 50, 55, 59, 67 },
            GuitarShape = new[] { new GuitarPosition(0,3), new GuitarPosition(1,2), new GuitarPosition(2,0), new GuitarPosition(3,0), new GuitarPosition(4,0), new GuitarPosition(5,3) }
        },
        new ChordDiagramPreset
        {
            Name = "A", Category = "Мажорные",
            MidiNotes = new[] { 45, 52, 57, 61, 64 },
            MutedStrings = new[] { 0 },
            GuitarShape = new[] { new GuitarPosition(1,0), new GuitarPosition(2,2), new GuitarPosition(3,2), new GuitarPosition(4,2), new GuitarPosition(5,0) }
        },
        new ChordDiagramPreset
        {
            Name = "B", Category = "Мажорные",
            MidiNotes = new[] { 47, 54, 59, 63, 66 },
            MutedStrings = new[] { 0 },
            GuitarShape = new[] { new GuitarPosition(1,2), new GuitarPosition(2,4), new GuitarPosition(3,4), new GuitarPosition(4,4), new GuitarPosition(5,2) }
        },

        // --- МИНОРНЫЕ ---
        new ChordDiagramPreset
        {
            Name = "Cm", Category = "Минорные",
            MidiNotes = new[] { 48, 55, 60, 63, 67 },
            MutedStrings = new[] { 0 },
            GuitarShape = new[] { new GuitarPosition(1,3), new GuitarPosition(2,5), new GuitarPosition(3,5), new GuitarPosition(4,4), new GuitarPosition(5,3) }
        },
        new ChordDiagramPreset
        {
            Name = "Dm", Category = "Минорные",
            MidiNotes = new[] { 50, 57, 62, 65 },
            MutedStrings = new[] { 0, 1 },
            GuitarShape = new[] { new GuitarPosition(2,0), new GuitarPosition(3,2), new GuitarPosition(4,3), new GuitarPosition(5,1) }
        },
        new ChordDiagramPreset
        {
            Name = "Em", Category = "Минорные",
            MidiNotes = new[] { 40, 47, 52, 55, 59, 64 },
            GuitarShape = new[] { new GuitarPosition(0,0), new GuitarPosition(1,2), new GuitarPosition(2,2), new GuitarPosition(3,0), new GuitarPosition(4,0), new GuitarPosition(5,0) }
        },
        new ChordDiagramPreset
        {
            Name = "Fm", Category = "Минорные",
            MidiNotes = new[] { 41, 48, 53, 56, 60, 65 },
            GuitarShape = new[] { new GuitarPosition(0,1), new GuitarPosition(1,3), new GuitarPosition(2,3), new GuitarPosition(3,1), new GuitarPosition(4,1), new GuitarPosition(5,1) }
        },
        new ChordDiagramPreset
        {
            Name = "Gm", Category = "Минорные",
            MidiNotes = new[] { 43, 50, 55, 58, 62, 67 },
            GuitarShape = new[] { new GuitarPosition(0,3), new GuitarPosition(1,5), new GuitarPosition(2,5), new GuitarPosition(3,3), new GuitarPosition(4,3), new GuitarPosition(5,3) }
        },
        new ChordDiagramPreset
        {
            Name = "Am", Category = "Минорные",
            MidiNotes = new[] { 45, 52, 57, 60, 64 },
            MutedStrings = new[] { 0 },
            GuitarShape = new[] { new GuitarPosition(1,0), new GuitarPosition(2,2), new GuitarPosition(3,2), new GuitarPosition(4,1), new GuitarPosition(5,0) }
        },
        new ChordDiagramPreset
        {
            Name = "Bm", Category = "Минорные",
            MidiNotes = new[] { 47, 54, 59, 62, 66 },
            MutedStrings = new[] { 0 },
            GuitarShape = new[] { new GuitarPosition(1,2), new GuitarPosition(2,4), new GuitarPosition(3,4), new GuitarPosition(4,3), new GuitarPosition(5,2) }
        },

        // --- СЛОЖНЫЕ И ДЖАЗОВЫЕ ---
        new ChordDiagramPreset
        {
            Name = "C7", Category = "Сложные",
            MidiNotes = new[] { 48, 52, 58, 60, 64 },
            MutedStrings = new[] { 0 },
            GuitarShape = new[] { new GuitarPosition(1,3), new GuitarPosition(2,2), new GuitarPosition(3,3), new GuitarPosition(4,1), new GuitarPosition(5,0) }
        },
        new ChordDiagramPreset
        {
            Name = "D7", Category = "Сложные",
            MidiNotes = new[] { 50, 57, 60, 66 },
            MutedStrings = new[] { 0, 1 },
            GuitarShape = new[] { new GuitarPosition(2,0), new GuitarPosition(3,2), new GuitarPosition(4,1), new GuitarPosition(5,2) }
        },
        new ChordDiagramPreset
        {
            Name = "E7", Category = "Сложные",
            MidiNotes = new[] { 40, 47, 50, 56, 59, 64 },
            GuitarShape = new[] { new GuitarPosition(0,0), new GuitarPosition(1,2), new GuitarPosition(2,0), new GuitarPosition(3,1), new GuitarPosition(4,0), new GuitarPosition(5,0) }
        },
        new ChordDiagramPreset
        {
            Name = "G7", Category = "Сложные",
            MidiNotes = new[] { 43, 47, 50, 55, 59, 65 },
            GuitarShape = new[] { new GuitarPosition(0,3), new GuitarPosition(1,2), new GuitarPosition(2,0), new GuitarPosition(3,0), new GuitarPosition(4,0), new GuitarPosition(5,1) }
        },
        new ChordDiagramPreset
        {
            Name = "A7", Category = "Сложные",
            MidiNotes = new[] { 45, 52, 55, 61, 64 },
            MutedStrings = new[] { 0 },
            GuitarShape = new[] { new GuitarPosition(1,0), new GuitarPosition(2,2), new GuitarPosition(3,0), new GuitarPosition(4,2), new GuitarPosition(5,0) }
        },
        new ChordDiagramPreset
        {
            Name = "B7", Category = "Сложные",
            MidiNotes = new[] { 47, 51, 57, 59, 66 },
            MutedStrings = new[] { 0 },
            GuitarShape = new[] { new GuitarPosition(1,2), new GuitarPosition(2,1), new GuitarPosition(3,2), new GuitarPosition(4,0), new GuitarPosition(5,2) }
        },
        new ChordDiagramPreset
        {
            Name = "Am7", Category = "Сложные",
            MidiNotes = new[] { 45, 52, 55, 60, 64 },
            MutedStrings = new[] { 0 },
            GuitarShape = new[] { new GuitarPosition(1,0), new GuitarPosition(2,2), new GuitarPosition(3,0), new GuitarPosition(4,1), new GuitarPosition(5,0) }
        },
        new ChordDiagramPreset
        {
            Name = "Em7", Category = "Сложные",
            MidiNotes = new[] { 40, 47, 50, 55, 62, 64 },
            GuitarShape = new[] { new GuitarPosition(0,0), new GuitarPosition(1,2), new GuitarPosition(2,0), new GuitarPosition(3,0), new GuitarPosition(4,3), new GuitarPosition(5,0) }
        },
        new ChordDiagramPreset
        {
            Name = "Dm7", Category = "Сложные",
            MidiNotes = new[] { 50, 57, 60, 65 },
            MutedStrings = new[] { 0, 1 },
            GuitarShape = new[] { new GuitarPosition(2,0), new GuitarPosition(3,2), new GuitarPosition(4,1), new GuitarPosition(5,1) }
        },
        new ChordDiagramPreset
        {
            Name = "Cmaj7", Category = "Сложные",
            MidiNotes = new[] { 48, 52, 55, 59, 64 },
            MutedStrings = new[] { 0 },
            GuitarShape = new[] { new GuitarPosition(1,3), new GuitarPosition(2,2), new GuitarPosition(3,0), new GuitarPosition(4,0), new GuitarPosition(5,0) }
        },
        new ChordDiagramPreset
        {
            Name = "Fmaj7", Category = "Сложные",
            MidiNotes = new[] { 53, 57, 60, 64 },
            MutedStrings = new[] { 0, 1 },
            GuitarShape = new[] { new GuitarPosition(2,3), new GuitarPosition(3,2), new GuitarPosition(4,1), new GuitarPosition(5,0) }
        },
        new ChordDiagramPreset
        {
            Name = "Gmaj7", Category = "Сложные",
            MidiNotes = new[] { 43, 47, 50, 55, 59, 66 },
            GuitarShape = new[] { new GuitarPosition(0,3), new GuitarPosition(1,2), new GuitarPosition(2,0), new GuitarPosition(3,0), new GuitarPosition(4,0), new GuitarPosition(5,2) }
        },
        new ChordDiagramPreset
        {
            Name = "Amaj7", Category = "Сложные",
            MidiNotes = new[] { 45, 52, 56, 61, 64 },
            MutedStrings = new[] { 0 },
            GuitarShape = new[] { new GuitarPosition(1,0), new GuitarPosition(2,2), new GuitarPosition(3,1), new GuitarPosition(4,2), new GuitarPosition(5,0) }
        },
        new ChordDiagramPreset
        {
            Name = "Dsus2", Category = "Сложные",
            MidiNotes = new[] { 50, 57, 62, 64 },
            MutedStrings = new[] { 0, 1 },
            GuitarShape = new[] { new GuitarPosition(2,0), new GuitarPosition(3,2), new GuitarPosition(4,3), new GuitarPosition(5,0) }
        },
        new ChordDiagramPreset
        {
            Name = "Dsus4", Category = "Сложные",
            MidiNotes = new[] { 50, 57, 62, 67 },
            MutedStrings = new[] { 0, 1 },
            GuitarShape = new[] { new GuitarPosition(2,0), new GuitarPosition(3,2), new GuitarPosition(4,3), new GuitarPosition(5,3) }
        },
        new ChordDiagramPreset
        {
            Name = "Asus2", Category = "Сложные",
            MidiNotes = new[] { 45, 52, 57, 59, 64 },
            MutedStrings = new[] { 0 },
            GuitarShape = new[] { new GuitarPosition(1,0), new GuitarPosition(2,2), new GuitarPosition(3,2), new GuitarPosition(4,0), new GuitarPosition(5,0) }
        },
        new ChordDiagramPreset
        {
            Name = "Asus4", Category = "Сложные",
            MidiNotes = new[] { 45, 52, 57, 62, 64 },
            MutedStrings = new[] { 0 },
            GuitarShape = new[] { new GuitarPosition(1,0), new GuitarPosition(2,2), new GuitarPosition(3,2), new GuitarPosition(4,3), new GuitarPosition(5,0) }
        },
        new ChordDiagramPreset
        {
            Name = "Cadd9", Category = "Сложные",
            MidiNotes = new[] { 48, 52, 55, 62, 64 },
            MutedStrings = new[] { 0 },
            GuitarShape = new[] { new GuitarPosition(1,3), new GuitarPosition(2,2), new GuitarPosition(3,0), new GuitarPosition(4,3), new GuitarPosition(5,0) }
        },
        new ChordDiagramPreset
        {
            Name = "Bdim", Category = "Сложные",
            MidiNotes = new[] { 47, 53, 59, 62 },
            MutedStrings = new[] { 0, 5 },
            GuitarShape = new[] { new GuitarPosition(1,2), new GuitarPosition(2,3), new GuitarPosition(3,4), new GuitarPosition(4,3) }
        }
    };

    public static bool SamePitchClasses(IEnumerable<int> played, IEnumerable<int> expected)
    {
        var a = new HashSet<int>(played.Select(n => ((n % 12) + 12) % 12));
        var b = new HashSet<int>(expected.Select(n => ((n % 12) + 12) % 12));
        return a.SetEquals(b);
    }
}