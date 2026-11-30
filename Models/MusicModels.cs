using System;
using System.Collections.Generic;
using System.Linq;
using NotePath.Data;

namespace NotePath.Models;

public enum InstrumentTimbre
{
    SteinwayGrand = 0,
    GrandPiano = 1,
    UprightPiano = 2,
    ElectricPiano = 3,
    AcousticGuitar = 4,
    NylonGuitar = 5,
    CleanElectricGuitar = 6,
    BassGuitar = 7,
    DrumKit = 8,
    WarmSynthPad = 9,
    HammondOrgan = 10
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

public sealed class SongNoteStep
{
    public IReadOnlyList<int> MidiNotes { get; init; }
    public IReadOnlyList<GuitarPosition> GuitarPositions { get; init; }
    public string ChordLabel { get; init; } = string.Empty;
    public string Lyric { get; init; } = string.Empty;
    public int DurationMs { get; init; } = 300;
    public int PauseAfterMs { get; init; } = 50;

    public int PrimaryMidiNote => MidiNotes.Count > 0 ? MidiNotes[0] : 60;
    public GuitarPosition PrimaryGuitarPos => GuitarPositions.Count > 0 ? GuitarPositions[0] : new GuitarPosition(5, 0);
    public bool IsChord => MidiNotes.Count > 1 || GuitarPositions.Count > 1;

    /// <summary>Конструктор для одиночной ноты.</summary>
    public SongNoteStep(
        int midiNote,
        string lyric,
        int guitarStringIndex,
        int guitarFret,
        int durationMs = 280,
        int pauseAfterMs = 50)
    {
        MidiNotes = new[] { midiNote };
        GuitarPositions = new[] { new GuitarPosition(guitarStringIndex, guitarFret) };
        Lyric = lyric;
        DurationMs = Math.Clamp(durationMs, 60, 5000);
        PauseAfterMs = Math.Clamp(pauseAfterMs, 0, 5000);
    }

    /// <summary>Конструктор для аккорда / усложнённого QTE (от 1 до 6 одновременных нот/струн).</summary>
    public SongNoteStep(
        IEnumerable<int> midiNotes,
        string lyric,
        IEnumerable<GuitarPosition> guitarPositions,
        string? chordLabel = null,
        int durationMs = 480,
        int pauseAfterMs = 90)
    {
        var distinctMidi = midiNotes
            .Where(n => n is >= 21 and <= 108)
            .Distinct()
            .OrderBy(n => n)
            .Take(6)
            .ToArray();

        if (distinctMidi.Length == 0)
        {
            distinctMidi = new[] { 60 };
        }

        var distinctGuitar = guitarPositions
            .Where(p => p.StringIndex is >= 0 and <= 5 && p.Fret is >= 0 and <= 12)
            .GroupBy(p => p.StringIndex)
            .Select(g => g.First())
            .OrderBy(p => p.StringIndex)
            .Take(6)
            .ToArray();

        if (distinctGuitar.Length == 0)
        {
            distinctGuitar = MusicTheory.MapChordToGuitarPositions(distinctMidi, preferredBaseFret: 0);
        }

        MidiNotes = distinctMidi;
        GuitarPositions = distinctGuitar;
        Lyric = lyric;
        ChordLabel = !string.IsNullOrWhiteSpace(chordLabel)
            ? chordLabel.Trim()
            : (distinctMidi.Length > 1 ? MusicTheory.RecognizeChord(distinctMidi) : string.Empty);
        DurationMs = Math.Clamp(durationMs, 60, 5000);
        PauseAfterMs = Math.Clamp(pauseAfterMs, 0, 5000);
    }
}

public sealed class SongDefinition
{
    public string Id { get; init; } = string.Empty;
    public string Title { get; init; } = string.Empty;
    public string Subtitle { get; init; } = string.Empty;
    public int RecommendedGuitarBaseFret { get; init; }
    public bool IsCustom { get; init; }
    public List<SongNoteStep> Steps { get; init; } = new();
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
    public InstrumentTimbre AudioTimbre { get; init; } = InstrumentTimbre.SteinwayGrand;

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
    public InstrumentTimbre DemoTimbre { get; init; } = InstrumentTimbre.SteinwayGrand;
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
        (InstrumentTimbre.SteinwayGrand, "Живой концертный рояль"),
        (InstrumentTimbre.GrandPiano, "Студийный рояль"),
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

    /// <summary>Клавиши одиночного щипка струн с 6-й (index 0) по 1-ю (index 5).</summary>
    public static readonly string[] GuitarPluckKeyNames = { "Num0", "Num1", "Num2", "Num9", "Num8", "Num7" };

    /// <summary>
    /// Раскладка ладов левой руки [StringIndex 0..5, FretOffset 0..6]:
    /// 1-я струна (5): M..Z (1–7), 2-я (4): J..A (1–7), 3-я (3): U..Q (1–7),
    /// 4-я (2): 7..1 (1–7), 5-я (1): F5..F1 (1–5), 6-я (0): открытая.
    /// </summary>
    public static readonly string[,] GuitarKeyboardGridLabels =
    {
        { "",   "",   "",   "",   "",   "",   ""  }, // 6-я (E2)
        { "F5", "F4", "F3", "F2", "F1", "",   ""  }, // 5-я (A2)
        { "7",  "6",  "5",  "4",  "3",  "2",  "1" }, // 4-я (D3)
        { "U",  "Y",  "T",  "R",  "E",  "W",  "Q" }, // 3-я (G3)
        { "J",  "H",  "G",  "F",  "D",  "S",  "A" }, // 2-я (B3)
        { "M",  "N",  "B",  "V",  "C",  "X",  "Z" }  // 1-я (E4)
    };

    public static readonly List<SongDefinition> BuiltInSongs = new()
    {
        new SongDefinition
        {
            Id = "grasshopper",
            Title = "В траве сидел кузнечик",
            Subtitle = "В. Шаинский • Ля минор (60 нот)",
            RecommendedGuitarBaseFret = 1,
            Steps = new List<SongNoteStep>
            {
                new(69, "В",       5, 5, 220, 45),
                new(64, "тра-",    4, 5, 220, 45),
                new(69, "-ве",     5, 5, 220, 45),
                new(64, "си-",     4, 5, 220, 45),
                new(69, "-дел",    5, 5, 220, 45),
                new(68, "куз-",    5, 4, 220, 45),
                new(68, "-не-чик", 5, 4, 420, 290),

                new(68, "В",       5, 4, 220, 45),
                new(64, "тра-",    4, 5, 220, 45),
                new(68, "-ве",     5, 4, 220, 45),
                new(64, "си-",     4, 5, 220, 45),
                new(68, "-дел",    5, 4, 220, 45),
                new(69, "куз-",    5, 5, 220, 45),
                new(69, "-не-чик", 5, 5, 420, 290),

                new(69, "Сов-",    5, 5, 220, 45),
                new(64, "-сем",    4, 5, 220, 45),
                new(69, "как",     5, 5, 220, 45),
                new(64, "о-",      4, 5, 220, 45),
                new(69, "-гу-",    5, 5, 220, 45),
                new(68, "-ре-",    5, 4, 220, 45),
                new(68, "-чик",    5, 4, 420, 290),

                new(68, "Зе-",     5, 4, 220, 45),
                new(64, "-лё-",    4, 5, 220, 45),
                new(68, "-нень-",  5, 4, 220, 45),
                new(64, "-кий",    4, 5, 220, 45),
                new(68, "он",      5, 4, 220, 45),
                new(69, "был!",    5, 5, 520, 380),

                new(69, "Пред-",   5, 5, 220, 45),
                new(71, "-ставь-", 5, 7, 220, 45),
                new(71, "-те",     5, 7, 220, 45),
                new(71, "се-",     5, 7, 220, 45),
                new(71, "-бе,",    5, 7, 360, 220),
                new(71, "пред-",   5, 7, 220, 45),
                new(72, "-ставь-", 5, 8, 220, 45),
                new(72, "-те",     5, 8, 220, 45),
                new(72, "се-",     5, 8, 220, 45),
                new(72, "-бе,",    5, 8, 360, 220),

                new(72, "Сов-",    5, 8, 220, 45),
                new(71, "-сем",    5, 7, 220, 45),
                new(69, "как",     5, 5, 220, 45),
                new(68, "о-",      5, 4, 220, 45),
                new(69, "-гу-",    5, 5, 220, 45),
                new(71, "-ре-",    5, 7, 220, 45),
                new(71, "-чик!",   5, 7, 440, 300),

                new(69, "Пред-",   5, 5, 220, 45),
                new(71, "-ставь-", 5, 7, 220, 45),
                new(71, "-те",     5, 7, 220, 45),
                new(71, "се-",     5, 7, 220, 45),
                new(71, "-бе,",    5, 7, 360, 220),
                new(71, "пред-",   5, 7, 220, 45),
                new(72, "-ставь-", 5, 8, 220, 45),
                new(72, "-те",     5, 8, 220, 45),
                new(72, "се-",     5, 8, 220, 45),
                new(72, "-бе,",    5, 8, 360, 220),

                new(72, "Зе-",     5, 8, 220, 45),
                new(71, "-лё-",    5, 7, 220, 45),
                new(69, "-нень-",  5, 5, 220, 45),
                new(68, "-кий",    5, 4, 220, 45),
                new(69, "он",      5, 5, 240, 50),
                new(69, "был!",    5, 5, 620, 0)
            }
        },
        new SongDefinition
        {
            Id = "dog_waltz",
            Title = "Собачий вальс",
            Subtitle = "Популярная миниатюра • До мажор (47 нот)",
            RecommendedGuitarBaseFret = 1,
            Steps = new List<SongNoteStep>
            {
                new(69, "Та-",  5, 5, 190, 35),
                new(67, "-да-", 5, 3, 190, 35),
                new(60, "-там", 2, 5, 230, 45),
                new(60, "там!", 2, 5, 340, 260),

                new(69, "Та-",  5, 5, 190, 35),
                new(67, "-да-", 5, 3, 190, 35),
                new(60, "-там", 2, 5, 230, 45),
                new(60, "там!", 2, 5, 340, 260),

                new(69, "Та-",  5, 5, 180, 30),
                new(67, "-да-", 5, 3, 180, 30),
                new(60, "-там", 2, 5, 210, 40),
                new(69, "та-",  5, 5, 180, 30),
                new(67, "-да-", 5, 3, 180, 30),
                new(60, "-там", 2, 5, 210, 40),
                new(69, "та-",  5, 5, 180, 30),
                new(67, "-да-", 5, 3, 180, 30),
                new(62, "-там", 2, 7, 230, 45),
                new(62, "там!", 2, 7, 360, 280),

                new(69, "Та-",  5, 5, 190, 35),
                new(67, "-да-", 5, 3, 190, 35),
                new(62, "-там", 2, 7, 230, 45),
                new(62, "там!", 2, 7, 340, 260),

                new(69, "Та-",  5, 5, 190, 35),
                new(67, "-да-", 5, 3, 190, 35),
                new(62, "-там", 2, 7, 230, 45),
                new(62, "там!", 2, 7, 340, 260),

                new(69, "Та-",  5, 5, 180, 30),
                new(67, "-да-", 5, 3, 180, 30),
                new(62, "-там", 2, 7, 210, 40),
                new(69, "та-",  5, 5, 180, 30),
                new(67, "-да-", 5, 3, 180, 30),
                new(62, "-там", 2, 7, 210, 40),
                new(69, "та-",  5, 5, 180, 30),
                new(67, "-да-", 5, 3, 180, 30),
                new(60, "-там", 2, 5, 230, 45),
                new(60, "там!", 2, 5, 380, 300),

                new(72, "Вальс", 5, 8, 260, 45),
                new(72, "вниз",  5, 8, 220, 40),
                new(71, "по",    5, 7, 220, 40),
                new(69, "гам-",  5, 5, 220, 40),
                new(67, "-ме",   5, 3, 220, 40),
                new(65, "пря-",  4, 6, 220, 40),
                new(64, "-мо",   4, 5, 220, 40),
                new(62, "в",     2, 7, 240, 45),
                new(60, "До!",   2, 5, 620, 0)
            }
        },
        new SongDefinition
        {
            Id = "chord_etude_am_f_c_g",
            Title = "Аккордовый этюд: Am – F – C – G",
            Subtitle = "Усложнённый QTE • Аккорды до 6 струн",
            RecommendedGuitarBaseFret = 0,
            Steps = new List<SongNoteStep>
            {
                // Am (5 струн)
                new(
                    new[] { 45, 52, 57, 60, 64 },
                    "Такт 1",
                    new[] { new GuitarPosition(1,0), new GuitarPosition(2,2), new GuitarPosition(3,2), new GuitarPosition(4,1), new GuitarPosition(5,0) },
                    "Am", 560, 220),
                // F (6 струн, баррэ на 1-м ладу)
                new(
                    new[] { 41, 48, 53, 57, 60, 65 },
                    "Такт 2",
                    new[] { new GuitarPosition(0,1), new GuitarPosition(1,3), new GuitarPosition(2,3), new GuitarPosition(3,2), new GuitarPosition(4,1), new GuitarPosition(5,1) },
                    "F", 560, 220),
                // C (5 струн)
                new(
                    new[] { 48, 52, 55, 60, 64 },
                    "Такт 3",
                    new[] { new GuitarPosition(1,3), new GuitarPosition(2,2), new GuitarPosition(3,0), new GuitarPosition(4,1), new GuitarPosition(5,0) },
                    "C", 560, 220),
                // G (6 струн)
                new(
                    new[] { 43, 47, 50, 55, 59, 67 },
                    "Такт 4",
                    new[] { new GuitarPosition(0,3), new GuitarPosition(1,2), new GuitarPosition(2,0), new GuitarPosition(3,0), new GuitarPosition(4,0), new GuitarPosition(5,3) },
                    "G", 560, 280),
                // Финальный Em (6 струн)
                new(
                    new[] { 40, 47, 52, 55, 59, 64 },
                    "Финал",
                    new[] { new GuitarPosition(0,0), new GuitarPosition(1,2), new GuitarPosition(2,2), new GuitarPosition(3,0), new GuitarPosition(4,0), new GuitarPosition(5,0) },
                    "Em", 780, 0)
            }
        }
    };

    public static GuitarPosition FindBestGuitarPosition(int midiNote, int preferredBaseFret = 1)
    {
        int minZoneFret = preferredBaseFret + 1;
        int maxZoneFret = preferredBaseFret + 7;

        GuitarPosition? bestInZone = null;
        GuitarPosition? bestOverall = null;

        for (int s = 5; s >= 0; s--)
        {
            int fret = midiNote - GuitarOpenStrings[s];
            if (fret is < 0 or > 12) continue;

            var candidate = new GuitarPosition(s, fret);
            bestOverall ??= candidate;

            if (fret >= minZoneFret && fret <= maxZoneFret)
            {
                bestInZone ??= candidate;
            }
        }

        return bestInZone ?? bestOverall ?? new GuitarPosition(5, 0);
    }

    /// <summary>Распределяет аккорд (1..6 нот) по разным струнам гитары от басов к верхним струнам.</summary>
    public static GuitarPosition[] MapChordToGuitarPositions(IReadOnlyList<int> sortedMidiNotes, int preferredBaseFret = 0)
    {
        var usedStrings = new HashSet<int>();
        var result = new List<GuitarPosition>(sortedMidiNotes.Count);

        foreach (int midi in sortedMidiNotes.OrderBy(n => n).Take(6))
        {
            GuitarPosition? bestInZone = null;
            GuitarPosition? bestAny = null;

            for (int s = 0; s < 6; s++)
            {
                if (usedStrings.Contains(s)) continue;
                int fret = midi - GuitarOpenStrings[s];
                if (fret is < 0 or > 12) continue;

                var pos = new GuitarPosition(s, fret);
                bestAny ??= pos;
                if (fret == 0 || (fret >= preferredBaseFret + 1 && fret <= preferredBaseFret + 7))
                {
                    bestInZone ??= pos;
                }
            }

            var chosen = bestInZone ?? bestAny;
            if (chosen != null)
            {
                usedStrings.Add(chosen.StringIndex);
                result.Add(chosen);
            }
        }

        if (result.Count == 0 && sortedMidiNotes.Count > 0)
        {
            result.Add(FindBestGuitarPosition(sortedMidiNotes[0], preferredBaseFret));
        }

        return result.OrderBy(p => p.StringIndex).ToArray();
    }

    public static bool TryParseNoteNameToMidi(string raw, out int midiNote)
    {
        midiNote = 60;
        if (string.IsNullOrWhiteSpace(raw)) return false;

        string s = raw.Trim();
        if (int.TryParse(s, out int numeric))
        {
            if (numeric is >= 21 and <= 108)
            {
                midiNote = numeric;
                return true;
            }
            return false;
        }

        char letter = char.ToUpperInvariant(s[0]);
        int basePc = letter switch
        {
            'C' => 0,
            'D' => 2,
            'E' => 4,
            'F' => 5,
            'G' => 7,
            'A' => 9,
            'B' or 'H' => 11,
            _ => -1
        };
        if (basePc < 0) return false;

        int idx = 1;
        int accidental = 0;
        if (idx < s.Length)
        {
            if (s[idx] == '#') { accidental = 1; idx++; }
            else if (s[idx] == 'b' || s[idx] == 'B') { accidental = -1; idx++; }
        }

        int octave = 4;
        if (idx < s.Length && !int.TryParse(s[idx..], out octave))
        {
            return false;
        }

        int computed = (octave + 1) * 12 + basePc + accidental;
        if (computed is < 21 or > 108) return false;

        midiNote = computed;
        return true;
    }

    private static readonly (string Suffix, int[] Intervals, bool AllowOmittedFifth)[] ChordTemplates =
    {
        ("", new[] { 0, 4, 7 }, false),
        ("m", new[] { 0, 3, 7 }, false),
        ("5", new[] { 0, 7 }, false),
        ("sus4", new[] { 0, 5, 7 }, false),
        ("sus2", new[] { 0, 2, 7 }, false),
        ("dim", new[] { 0, 3, 6 }, false),
        ("aug", new[] { 0, 4, 8 }, false),
        ("7", new[] { 0, 4, 7, 10 }, true),
        ("maj7", new[] { 0, 4, 7, 11 }, true),
        ("m7", new[] { 0, 3, 7, 10 }, true),
        ("m(maj7)", new[] { 0, 3, 7, 11 }, false),
        ("m7b5", new[] { 0, 3, 6, 10 }, false),
        ("dim7", new[] { 0, 3, 6, 9 }, false),
        ("7sus4", new[] { 0, 5, 7, 10 }, false),
        ("6", new[] { 0, 4, 7, 9 }, false),
        ("m6", new[] { 0, 3, 7, 9 }, false),
        ("add9", new[] { 0, 2, 4, 7 }, false),
        ("m(add9)", new[] { 0, 2, 3, 7 }, false),
        ("6/9", new[] { 0, 2, 4, 7, 9 }, true),
        ("9", new[] { 0, 2, 4, 7, 10 }, true),
        ("maj9", new[] { 0, 2, 4, 7, 11 }, true),
        ("m9", new[] { 0, 2, 3, 7, 10 }, true),
        ("11", new[] { 0, 2, 4, 5, 7, 10 }, true),
        ("m11", new[] { 0, 2, 3, 5, 7, 10 }, true),
        ("13", new[] { 0, 2, 4, 7, 9, 10 }, true)
    };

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

    public static string RecognizeChord(IEnumerable<int> midiNotes)
    {
        var ordered = midiNotes.OrderBy(n => n).ToList();
        if (ordered.Count == 0) return "—";

        int bassPc = ((ordered[0] % 12) + 12) % 12;
        var pitchClasses = ordered.Select(n => ((n % 12) + 12) % 12).Distinct().ToList();

        if (pitchClasses.Count == 1)
        {
            return $"{NoteNamesSharp[bassPc]} (унисон)";
        }

        var candidateRoots = new List<int> { bassPc };
        foreach (int pc in pitchClasses)
        {
            if (pc != bassPc) candidateRoots.Add(pc);
        }

        string? bestName = null;
        int bestScore = int.MinValue;

        foreach (int rootPc in candidateRoots)
        {
            var intervals = new HashSet<int>(pitchClasses.Select(pc => (pc - rootPc + 12) % 12));

            foreach (var (suffix, template, allowOmittedFifth) in ChordTemplates)
            {
                bool exactMatch = intervals.SetEquals(template);
                bool noFifthMatch = false;

                if (!exactMatch && allowOmittedFifth && template.Contains(7) && !intervals.Contains(7))
                {
                    var withoutFifth = new HashSet<int>(template.Where(iv => iv != 7));
                    noFifthMatch = intervals.SetEquals(withoutFifth);
                }

                if (!exactMatch && !noFifthMatch) continue;

                int score = 100 - template.Length * 2;
                if (exactMatch) score += 25;
                if (rootPc == bassPc) score += 40;
                if (suffix is "" or "m" or "7" or "m7" or "maj7" or "sus2" or "sus4") score += 10;

                if (score > bestScore)
                {
                    bestScore = score;
                    string rootName = NoteNamesSharp[rootPc];
                    bestName = rootPc == bassPc
                        ? $"{rootName}{suffix}"
                        : $"{rootName}{suffix}/{NoteNamesSharp[bassPc]}";
                }
            }
        }

        if (bestName != null)
        {
            return bestName;
        }

        var noteList = pitchClasses.Select(pc => NoteNamesSharp[pc]);
        return $"Созвучие ({string.Join("–", noteList)})";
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