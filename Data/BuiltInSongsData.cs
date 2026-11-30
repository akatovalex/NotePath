using System.Collections.Generic;
using NotePath.Models;

namespace NotePath.Data;

public static class BuiltInSongsData
{
    public static List<SongDefinition> CreateBuiltInSongs()
    {
        return new List<SongDefinition>
        {
            CreateGrasshopperSong(),
            CreateDogWaltzSong(),
            CreateImperialMarchMelodySong(),
            CreateImperialMarchHardSong(),
            CreateKinoPackOfCigarettesSong()
        };
    }

    private static GuitarPosition G(int humanString, int fret) => new(6 - humanString, fret);

    private static SongNoteStep Step(
        string noteName,
        string lyric,
        int durationMs,
        int pauseMs,
        int? humanString = null,
        int? fret = null,
        int baseFret = 1)
    {
        MusicTheory.TryParseNoteNameToMidi(noteName, out int midi);
        if (humanString.HasValue && fret.HasValue)
        {
            return new SongNoteStep(midi, lyric, 6 - humanString.Value, fret.Value, durationMs, pauseMs);
        }

        var autoPos = MusicTheory.FindBestGuitarPosition(midi, baseFret);
        return new SongNoteStep(midi, lyric, autoPos.StringIndex, autoPos.Fret, durationMs, pauseMs);
    }

    private static SongNoteStep Chord(
        string chordName,
        string[] noteNames,
        string lyric,
        int durationMs,
        int pauseMs,
        params GuitarPosition[] guitarPositions)
    {
        var midis = new List<int>(noteNames.Length);
        foreach (string n in noteNames)
        {
            if (MusicTheory.TryParseNoteNameToMidi(n, out int m))
            {
                midis.Add(m);
            }
        }
        return new SongNoteStep(midis, lyric, guitarPositions, chordName, durationMs, pauseMs);
    }

    // =========================================================================
    // 1. В ТРАВЕ СИДЕЛ КУЗНЕЧИК (исправленная мелодия без аккордов, 62 ноты)
    // =========================================================================
    private static SongDefinition CreateGrasshopperSong()
    {
        return new SongDefinition
        {
            Id = "grasshopper",
            Title = "В траве сидел кузнечик",
            Subtitle = "В. Шаинский • Ля минор (мелодия)",
            RecommendedGuitarBaseFret = 1,
            Steps = new List<SongNoteStep>
            {
                // 1. В тра-ве си-дел куз-не-чик (8 нот)
                new(69, "В",       5, 5, 220, 45),
                new(64, "тра-",    4, 5, 220, 45),
                new(69, "-ве",     5, 5, 220, 45),
                new(64, "си-",     4, 5, 220, 45),
                new(69, "-дел",    5, 5, 220, 45),
                new(68, "куз-",    5, 4, 220, 45),
                new(68, "-не-",    5, 4, 220, 45),
                new(68, "-чик",    5, 4, 420, 290),

                // 2. В тра-ве си-дел куз-не-чик (8 нот)
                new(68, "В",       5, 4, 220, 45),
                new(64, "тра-",    4, 5, 220, 45),
                new(68, "-ве",     5, 4, 220, 45),
                new(64, "си-",     4, 5, 220, 45),
                new(68, "-дел",    5, 4, 220, 45),
                new(69, "куз-",    5, 5, 220, 45),
                new(69, "-не-",    5, 5, 220, 45),
                new(69, "-чик",    5, 5, 420, 290),

                // 3. Сов-сем как о-гу-ре-чик (7 нот)
                new(69, "Сов-",    5, 5, 220, 45),
                new(64, "-сем",    4, 5, 220, 45),
                new(69, "как",     5, 5, 220, 45),
                new(64, "о-",      4, 5, 220, 45),
                new(69, "-гу-",    5, 5, 220, 45),
                new(68, "-ре-",    5, 4, 220, 45),
                new(68, "-чик",    5, 4, 420, 290),

                // 4. Зе-лё-нень-кий он был! (6 нот)
                new(68, "Зе-",     5, 4, 220, 45),
                new(64, "-лё-",    4, 5, 220, 45),
                new(68, "-нень-",  5, 4, 220, 45),
                new(64, "-кий",    4, 5, 220, 45),
                new(68, "он",      5, 4, 220, 45),
                new(69, "был!",    5, 5, 520, 380),

                // 5. Припев: Пред-ставь-те се-бе, пред-ставь-те се-бе, (10 нот)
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

                // 6. Сов-сем как о-гу-ре-чик! (7 нот)
                new(72, "Сов-",    5, 8, 220, 45),
                new(71, "-сем",    5, 7, 220, 45),
                new(69, "как",     5, 5, 220, 45),
                new(68, "о-",      5, 4, 220, 45),
                new(69, "-гу-",    5, 5, 220, 45),
                new(71, "-ре-",    5, 7, 220, 45),
                new(71, "-чик!",   5, 7, 440, 300),

                // 7. Пред-ставь-те се-бе, пред-ставь-те се-бе, (10 нот)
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

                // 8. Зе-лё-нень-кий он был! (6 нот)
                new(72, "Зе-",     5, 8, 220, 45),
                new(71, "-лё-",    5, 7, 220, 45),
                new(69, "-нень-",  5, 5, 220, 45),
                new(68, "-кий",    5, 4, 220, 45),
                new(69, "он",      5, 5, 240, 50),
                new(69, "был!",    5, 5, 620, 0)
            }
        };
    }

    // =========================================================================
    // 2. СОБАЧИЙ ВАЛЬС (45 нот)
    // =========================================================================
    private static SongDefinition CreateDogWaltzSong()
    {
        return new SongDefinition
        {
            Id = "dog_waltz",
            Title = "Собачий вальс",
            Subtitle = "Популярная миниатюра • До мажор",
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
        };
    }

    // =========================================================================
    // 3. ИМПЕРСКИЙ МАРШ (ПОЛНЫЙ) — из Imperial March (melody).json
    // =========================================================================
    private static SongDefinition CreateImperialMarchMelodySong()
    {
        return new SongDefinition
        {
            Id = "imperial_march_full",
            Title = "Имперский марш (полный)",
            Subtitle = "Джон Уильямс • Соль минор",
            RecommendedGuitarBaseFret = 1,
            Steps = new List<SongNoteStep>
            {
                Step("G3",  "Бум",   340, 80, 3, 0),
                Step("G3",  "бум",   340, 80, 3, 0),
                Step("G3",  "бум",   340, 80, 3, 0),
                Step("G3",  "та-",   250, 40, 3, 0),
                Step("G3",  "-дам",  130, 40, 3, 0),
                Step("G3",  "бум",   340, 80, 3, 0),
                Step("G3",  "бум",   340, 80, 3, 0),
                Step("G3",  "бум",   340, 80, 3, 0),
                Step("G3",  "та-",   250, 40, 3, 0),
                Step("G3",  "-дам!", 130, 220, 3, 0),

                Step("G4",  "Та-",   360, 60, 1, 3),
                Step("G4",  "-та-",  360, 60, 1, 3),
                Step("G4",  "-там",  360, 80, 1, 3),
                Step("Eb4", "та-",   260, 40, 2, 4),
                Step("Bb4", "-дам",  140, 30, 1, 6),
                Step("G4",  "там,",  360, 60, 1, 3),
                Step("Eb4", "та-",   260, 40, 2, 4),
                Step("Bb4", "-дам",  140, 30, 1, 6),
                Step("G4",  "там!",  480, 320, 1, 3),

                Step("D5",  "Та-",   360, 60, 1, 10),
                Step("D5",  "-та-",  360, 60, 1, 10),
                Step("D5",  "-там",  360, 80, 1, 10),
                Step("Eb5", "та-",   260, 40, 1, 11),
                Step("Bb4", "-дам",  140, 30, 1, 6),
                Step("F#4", "там,",  360, 60, 2, 7),
                Step("Eb4", "та-",   260, 40, 2, 4),
                Step("Bb4", "-дам",  140, 30, 1, 6),
                Step("G4",  "там!",  480, 320, 1, 3),

                Step("G5",  "Та-",   360, 60),
                Step("G4",  "-та-",  260, 40, 1, 3),
                Step("G4",  "-там,", 140, 40, 1, 3),
                Step("G5",  "та-",   360, 60),
                Step("F#5", "-та-",  260, 40),
                Step("F5",  "-там,", 140, 40),
                Step("E5",  "ти-",   120, 30, 1, 12),
                Step("Eb5", "-ри-",  120, 30, 1, 11),
                Step("E5",  "-там!", 220, 180, 1, 12),

                Step("Ab4", "та-",   220, 40, 1, 4),
                Step("C#5", "-там,", 360, 60, 1, 9),
                Step("C5",  "та-",   260, 40, 1, 8),
                Step("B4",  "-дам,", 140, 40, 1, 7),
                Step("Bb4", "ти-",   120, 30, 1, 6),
                Step("A4",  "-ри-",  120, 30, 1, 5),
                Step("Bb4", "-там!", 220, 180, 1, 6),

                Step("Eb4", "та-",   220, 40, 2, 4),
                Step("F#4", "-там,", 360, 60, 2, 7),
                Step("Eb4", "та-",   260, 40, 2, 4),
                Step("F#4", "-дам,", 140, 30, 2, 7),
                Step("Bb4", "там,",  360, 60, 1, 6),
                Step("G4",  "та-",   260, 40, 1, 3),
                Step("Bb4", "-дам",  140, 30, 1, 6),
                Step("D5",  "там!",  480, 320, 1, 10),

                Step("G5",  "Та-",   360, 60),
                Step("G4",  "-та-",  260, 40, 1, 3),
                Step("G4",  "-там,", 140, 40, 1, 3),
                Step("G5",  "та-",   360, 60),
                Step("F#5", "-та-",  260, 40),
                Step("F5",  "-там,", 140, 40),
                Step("E5",  "ти-",   120, 30, 1, 12),
                Step("Eb5", "-ри-",  120, 30, 1, 11),
                Step("E5",  "-там!", 220, 180, 1, 12),

                Step("Ab4", "та-",   220, 40, 1, 4),
                Step("C#5", "-там,", 360, 60, 1, 9),
                Step("C5",  "та-",   260, 40, 1, 8),
                Step("B4",  "-дам,", 140, 40, 1, 7),
                Step("Bb4", "ти-",   120, 30, 1, 6),
                Step("A4",  "-ри-",  120, 30, 1, 5),
                Step("Bb4", "-там!", 220, 180, 1, 6),

                Step("Eb4", "та-",   220, 40, 2, 4),
                Step("F#4", "-там,", 360, 60, 2, 7),
                Step("Eb4", "та-",   260, 40, 2, 4),
                Step("Bb4", "-дам,", 140, 30, 1, 6),
                Step("G4",  "там,",  360, 60, 1, 3),
                Step("Eb4", "та-",   260, 40, 2, 4),
                Step("Bb4", "-дам",  140, 30, 1, 6),
                Step("G4",  "там!",  520, 340, 1, 3),

                Step("Bb4", "Та-а-", 520, 80, 1, 6),
                Step("G4",  "-там,", 360, 60, 1, 3),
                Step("Eb4", "та-",   360, 60, 2, 4),
                Step("D4",  "-дам...", 580, 280, 2, 3),

                Step("C5",  "Та-а-", 520, 80, 1, 8),
                Step("Ab4", "-там,", 360, 60, 1, 4),
                Step("F4",  "та-",   360, 60, 1, 1),
                Step("E4",  "-дам...", 580, 280, 1, 0),

                Step("D5",  "Та-а-", 500, 70, 1, 10),
                Step("Bb4", "-там,", 360, 60, 1, 6),
                Step("G4",  "та-",   360, 60, 1, 3),
                Step("F#4", "-дам,", 480, 180, 2, 7),

                Step("G4",  "та-",   300, 50, 1, 3),
                Step("A4",  "-та-",  300, 50, 1, 5),
                Step("Bb4", "-та-",  300, 50, 1, 6),
                Step("C5",  "-там,", 300, 60, 1, 8),
                Step("C#5", "та-",   300, 50, 1, 9),
                Step("D5",  "-дам!", 520, 320, 1, 10),

                Step("G4",  "Та-",   360, 60, 1, 3),
                Step("G4",  "-та-",  360, 60, 1, 3),
                Step("G4",  "-там",  360, 80, 1, 3),
                Step("Eb4", "та-",   260, 40, 2, 4),
                Step("Bb4", "-дам",  140, 30, 1, 6),
                Step("G4",  "там,",  360, 60, 1, 3),
                Step("Eb4", "та-",   260, 40, 2, 4),
                Step("Bb4", "-дам",  140, 30, 1, 6),
                Step("G4",  "там!",  480, 320, 1, 3),

                Step("D5",  "Та-",   360, 60, 1, 10),
                Step("D5",  "-та-",  360, 60, 1, 10),
                Step("D5",  "-там",  360, 80, 1, 10),
                Step("Eb5", "та-",   260, 40, 1, 11),
                Step("Bb4", "-дам",  140, 30, 1, 6),
                Step("F#4", "там,",  360, 60, 2, 7),
                Step("Eb4", "та-",   260, 40, 2, 4),
                Step("Bb4", "-дам",  140, 30, 1, 6),
                Step("G4",  "там!",  480, 320, 1, 3),

                Step("G5",  "Та-",   360, 60),
                Step("G4",  "-та-",  260, 40, 1, 3),
                Step("G4",  "-там,", 140, 40, 1, 3),
                Step("G5",  "та-",   360, 60),
                Step("F#5", "-та-",  260, 40),
                Step("F5",  "-там,", 140, 40),
                Step("E5",  "ти-",   120, 30, 1, 12),
                Step("Eb5", "-ри-",  120, 30, 1, 11),
                Step("E5",  "-там!", 220, 180, 1, 12),

                Step("Ab4", "та-",   220, 40, 1, 4),
                Step("C#5", "-там,", 360, 60, 1, 9),
                Step("C5",  "та-",   260, 40, 1, 8),
                Step("B4",  "-дам,", 140, 40, 1, 7),
                Step("Bb4", "ти-",   120, 30, 1, 6),
                Step("A4",  "-ри-",  120, 30, 1, 5),
                Step("Bb4", "-там!", 220, 180, 1, 6),

                Step("Eb4", "та-",   220, 40, 2, 4),
                Step("F#4", "-там,", 360, 60, 2, 7),
                Step("Eb4", "та-",   260, 40, 2, 4),
                Step("Bb4", "-дам,", 140, 30, 1, 6),
                Step("G4",  "там,",  360, 60, 1, 3),
                Step("Eb4", "та-",   260, 40, 2, 4),
                Step("Bb4", "-дам",  140, 30, 1, 6),
                Step("G4",  "там!",  520, 340, 1, 3),

                Step("G4",  "Та-",   340, 60, 1, 3),
                Step("Eb4", "та-",   250, 40, 2, 4),
                Step("Bb4", "-дам",  130, 30, 1, 6),
                Step("G4",  "там,",  340, 60, 1, 3),
                Step("Eb4", "та-",   250, 40, 2, 4),
                Step("Bb4", "-дам",  130, 30, 1, 6),
                Step("G4",  "та-",   220, 40, 1, 3),
                Step("G4",  "-та-",  130, 30, 1, 3),
                Step("G4",  "-там,", 130, 40, 1, 3),
                Step("G4",  "там,",  340, 60, 1, 3),
                Step("G4",  "там,",  340, 80, 1, 3),
                Step("G4",  "ТАМ!",  760, 0,  1, 3)
            }
        };
    }

    // =========================================================================
    // 4. ИМПЕРСКИЙ МАРШ (АККОРДЫ + МЕЛОДИЯ) — из Imperial March (hard).json
    // =========================================================================
    private static SongDefinition CreateImperialMarchHardSong()
    {
        var g5 = new[] { "G2", "D3", "G3" };
        var g5Pos = new[] { G(6, 3), G(5, 5), G(4, 5) };

        var gmFull = new[] { "G2", "D3", "G3", "Bb3", "D4", "G4" };
        var gmFullPos = new[] { G(6, 3), G(5, 5), G(4, 5), G(3, 3), G(2, 3), G(1, 3) };

        var gmUpper = new[] { "G3", "Bb3", "D4", "G4" };
        var gmUpperPos = new[] { G(4, 5), G(3, 3), G(2, 3), G(1, 3) };

        var ebChord = new[] { "Eb3", "Bb3", "Eb4" };
        var ebPos = new[] { G(4, 1), G(3, 3), G(2, 4) };

        var dmHigh = new[] { "D4", "F4", "A4", "D5" };
        var dmHighPos = new[] { G(4, 12), G(3, 10), G(2, 10), G(1, 10) };

        var d7Chord = new[] { "D3", "A3", "C4", "F#4" };
        var d7Pos = new[] { G(4, 0), G(3, 2), G(2, 1), G(1, 2) };

        var edimChord = new[] { "G4", "Bb4", "E5" };
        var edimPos = new[] { G(3, 12), G(2, 11), G(1, 12) };

        var aHigh = new[] { "C#4", "E4", "A4", "C#5" };
        var aHighPos = new[] { G(4, 11), G(3, 9), G(2, 10), G(1, 9) };

        var amHigh = new[] { "A3", "E4", "A4", "C5" };
        var amHighPos = new[] { G(4, 7), G(3, 9), G(2, 10), G(1, 8) };

        var eHigh = new[] { "B3", "E4", "G#4", "B4" };
        var eHighPos = new[] { G(4, 9), G(3, 9), G(2, 9), G(1, 7) };

        var bbmChord = new[] { "Bb3", "F4", "Bb4" };
        var bbmPos = new[] { G(3, 3), G(2, 6), G(1, 6) };

        var gmMid = new[] { "G3", "D4", "G4", "Bb4" };
        var gmMidPos = new[] { G(4, 5), G(3, 7), G(2, 8), G(1, 6) };

        return new SongDefinition
        {
            Id = "imperial_march_chords",
            Title = "Имперский марш (Аккорды + Мелодия)",
            Subtitle = "Джон Уильямс • Соль минор • Усложнённый QTE",
            RecommendedGuitarBaseFret = 0,
            Steps = new List<SongNoteStep>
            {
                Chord("G5", g5, "Бум",   340, 80, g5Pos),
                Chord("G5", g5, "бум",   340, 80, g5Pos),
                Chord("G5", g5, "бум",   340, 80, g5Pos),
                Step("G3", "та-",  250, 40, 3, 0, 0),
                Step("G3", "-дам", 130, 40, 3, 0, 0),
                Chord("G5", g5, "бум",   340, 80, g5Pos),
                Chord("G5", g5, "бум",   340, 80, g5Pos),
                Chord("G5", g5, "бум",   340, 80, g5Pos),
                Step("G3", "та-",  250, 40, 3, 0, 0),
                Chord("G5", g5, "-дам!", 130, 220, g5Pos),

                Chord("Gm", gmFull,  "Та-",  360, 60, gmFullPos),
                Chord("Gm", gmUpper, "-та-", 360, 60, gmUpperPos),
                Chord("Gm", gmUpper, "-там", 360, 80, gmUpperPos),
                Chord("Eb", ebChord, "та-",  260, 40, ebPos),
                Step("Bb4", "-дам", 140, 30, 1, 6, 0),
                Chord("Gm", gmFull,  "там,", 360, 60, gmFullPos),
                Chord("Eb", ebChord, "та-",  260, 40, ebPos),
                Step("Bb4", "-дам", 140, 30, 1, 6, 0),
                Chord("Gm", gmFull,  "там!", 480, 320, gmFullPos),

                Chord("Dm", dmHigh, "Та-",  360, 60, dmHighPos),
                Chord("Dm", new[] { "F4", "A4", "D5" }, "-та-", 360, 60, G(3, 10), G(2, 10), G(1, 10)),
                Chord("Dm", dmHigh, "-там", 360, 80, dmHighPos),
                Chord("Eb", new[] { "G4", "Bb4", "Eb5" }, "та-", 260, 40, G(3, 12), G(2, 11), G(1, 11)),
                Step("Bb4", "-дам", 140, 30, 1, 6, 0),
                Chord("D7", d7Chord, "там,", 360, 60, d7Pos),
                Chord("Eb", ebChord, "та-",  260, 40, ebPos),
                Step("Bb4", "-дам", 140, 30, 1, 6, 0),
                Chord("Gm", gmFull,  "там!", 480, 320, gmFullPos),

                Step("G5", "Та-", 360, 60, baseFret: 0),
                Chord("Gm", gmUpper, "-та-", 260, 40, gmUpperPos),
                Step("G4", "-там,", 140, 40, 1, 3, 0),
                Step("G5",  "та-",   360, 60, baseFret: 0),
                Step("F#5", "-та-",  260, 40, baseFret: 0),
                Step("F5",  "-там,", 140, 40, baseFret: 0),
                Chord("Edim", edimChord, "ти-", 120, 30, edimPos),
                Step("Eb5", "-ри-", 120, 30, 1, 11, 0),
                Chord("Edim", edimChord, "-там!", 220, 180, edimPos),

                Step("Ab4", "та-", 220, 40, 1, 4, 0),
                Chord("A",  aHigh,  "-там,", 360, 60, aHighPos),
                Chord("Am", amHigh, "та-",   260, 40, amHighPos),
                Chord("E",  eHigh,  "-дам,", 140, 40, eHighPos),
                Step("Bb4", "ти-",  120, 30, 1, 6, 0),
                Step("A4",  "-ри-", 120, 30, 1, 5, 0),
                Chord("Bbm", bbmChord, "-там!", 220, 180, bbmPos),

                Step("Eb4", "та-", 220, 40, 2, 4, 0),
                Chord("D7", d7Chord, "-там,", 360, 60, d7Pos),
                Step("Eb4", "та-",   260, 40, 2, 4, 0),
                Step("F#4", "-дам,", 140, 30, 2, 7, 0),
                Chord("Gm", gmMid, "там,", 360, 60, gmMidPos),
                Step("G4",  "та-",  260, 40, 1, 3, 0),
                Step("Bb4", "-дам", 140, 30, 1, 6, 0),
                Chord("Dm", dmHigh, "там!", 480, 320, dmHighPos),

                Step("G5", "Та-", 360, 60, baseFret: 0),
                Chord("Gm", gmUpper, "-та-", 260, 40, gmUpperPos),
                Step("G4", "-там,", 140, 40, 1, 3, 0),
                Step("G5",  "та-",   360, 60, baseFret: 0),
                Step("F#5", "-та-",  260, 40, baseFret: 0),
                Step("F5",  "-там,", 140, 40, baseFret: 0),
                Chord("Edim", edimChord, "ти-", 120, 30, edimPos),
                Step("Eb5", "-ри-", 120, 30, 1, 11, 0),
                Chord("Edim", edimChord, "-там!", 220, 180, edimPos),

                Step("Ab4", "та-", 220, 40, 1, 4, 0),
                Chord("A",  aHigh,  "-там,", 360, 60, aHighPos),
                Chord("Am", amHigh, "та-",   260, 40, amHighPos),
                Chord("E",  eHigh,  "-дам,", 140, 40, eHighPos),
                Step("Bb4", "ти-",  120, 30, 1, 6, 0),
                Step("A4",  "-ри-", 120, 30, 1, 5, 0),
                Chord("Bbm", bbmChord, "-там!", 220, 180, bbmPos),

                Step("Eb4", "та-", 220, 40, 2, 4, 0),
                Chord("D7", d7Chord, "-там,", 360, 60, d7Pos),
                Chord("Eb", ebChord, "та-",   260, 40, ebPos),
                Step("Bb4", "-дам,", 140, 30, 1, 6, 0),
                Chord("Gm", gmFull,  "там,",  360, 60, gmFullPos),
                Chord("Eb", ebChord, "та-",   260, 40, ebPos),
                Step("Bb4", "-дам",  140, 30, 1, 6, 0),
                Chord("Gm", gmFull,  "там!",  520, 340, gmFullPos),

                Chord("Gm", gmMid,  "Та-а-", 520, 80, gmMidPos),
                Chord("Gm", gmFull, "-там,", 360, 60, gmFullPos),
                Chord("Cm", new[] { "C3", "G3", "C4", "Eb4" }, "та-", 360, 60, G(5, 3), G(4, 5), G(3, 5), G(2, 4)),
                Chord("Dm", new[] { "D3", "A3", "D4" }, "-дам...", 580, 280, G(4, 0), G(3, 2), G(2, 3)),

                Chord("Fm", new[] { "F3", "C4", "F4", "Ab4", "C5" }, "Та-а-", 520, 80, G(5, 8), G(4, 10), G(3, 10), G(2, 9), G(1, 8)),
                Chord("Fm", new[] { "F2", "C3", "F3", "Ab3", "C4", "Ab4" }, "-там,", 360, 60, G(6, 1), G(5, 3), G(4, 3), G(3, 1), G(2, 1), G(1, 4)),
                Chord("Fm", new[] { "F2", "C3", "F3", "Ab3", "C4", "F4" }, "та-", 360, 60, G(6, 1), G(5, 3), G(4, 3), G(3, 1), G(2, 1), G(1, 1)),
                Chord("C",  new[] { "C3", "E3", "G3", "C4", "E4" }, "-дам...", 580, 280, G(5, 3), G(4, 2), G(3, 0), G(2, 1), G(1, 0)),

                Chord("Gm", new[] { "D4", "G4", "Bb4", "D5" }, "Та-а-", 500, 70, G(4, 12), G(3, 12), G(2, 11), G(1, 10)),
                Chord("Gm", gmMid,  "-там,", 360, 60, gmMidPos),
                Chord("Gm", gmFull, "та-",   360, 60, gmFullPos),
                Chord("D7", d7Chord, "-дам,", 480, 180, d7Pos),

                Step("G4",  "та-",   300, 50, 1, 3, 0),
                Step("A4",  "-та-",  300, 50, 1, 5, 0),
                Step("Bb4", "-та-",  300, 50, 1, 6, 0),
                Step("C5",  "-там,", 300, 60, 1, 8, 0),
                Step("C#5", "та-",   300, 50, 1, 9, 0),
                Chord("D", new[] { "D4", "F#4", "A4", "D5" }, "-дам!", 520, 320, G(4, 12), G(3, 11), G(2, 10), G(1, 10)),

                Chord("Gm", gmFull,  "Та-",  360, 60, gmFullPos),
                Chord("Gm", gmUpper, "-та-", 360, 60, gmUpperPos),
                Chord("Gm", gmUpper, "-там", 360, 80, gmUpperPos),
                Chord("Eb", ebChord, "та-",  260, 40, ebPos),
                Step("Bb4", "-дам", 140, 30, 1, 6, 0),
                Chord("Gm", gmFull,  "там,", 360, 60, gmFullPos),
                Chord("Eb", ebChord, "та-",  260, 40, ebPos),
                Step("Bb4", "-дам", 140, 30, 1, 6, 0),
                Chord("Gm", gmFull,  "там!", 480, 320, gmFullPos),

                Chord("Dm", dmHigh, "Та-",  360, 60, dmHighPos),
                Chord("Dm", new[] { "F4", "A4", "D5" }, "-та-", 360, 60, G(3, 10), G(2, 10), G(1, 10)),
                Chord("Dm", dmHigh, "-там", 360, 80, dmHighPos),
                Chord("Eb", new[] { "G4", "Bb4", "Eb5" }, "та-", 260, 40, G(3, 12), G(2, 11), G(1, 11)),
                Step("Bb4", "-дам", 140, 30, 1, 6, 0),
                Chord("D7", d7Chord, "там,", 360, 60, d7Pos),
                Chord("Eb", ebChord, "та-",  260, 40, ebPos),
                Step("Bb4", "-дам", 140, 30, 1, 6, 0),
                Chord("Gm", gmFull,  "там!", 480, 320, gmFullPos),

                Step("G5", "Та-", 360, 60, baseFret: 0),
                Chord("Gm", gmUpper, "-та-", 260, 40, gmUpperPos),
                Step("G4", "-там,", 140, 40, 1, 3, 0),
                Step("G5",  "та-",   360, 60, baseFret: 0),
                Step("F#5", "-та-",  260, 40, baseFret: 0),
                Step("F5",  "-там,", 140, 40, baseFret: 0),
                Chord("Edim", edimChord, "ти-", 120, 30, edimPos),
                Step("Eb5", "-ри-", 120, 30, 1, 11, 0),
                Chord("Edim", edimChord, "-там!", 220, 180, edimPos),

                Step("Ab4", "та-", 220, 40, 1, 4, 0),
                Chord("A",  aHigh,  "-там,", 360, 60, aHighPos),
                Chord("Am", amHigh, "та-",   260, 40, amHighPos),
                Chord("E",  eHigh,  "-дам,", 140, 40, eHighPos),
                Step("Bb4", "ти-",  120, 30, 1, 6, 0),
                Step("A4",  "-ри-", 120, 30, 1, 5, 0),
                Chord("Bbm", bbmChord, "-там!", 220, 180, bbmPos),

                Step("Eb4", "та-", 220, 40, 2, 4, 0),
                Chord("D7", d7Chord, "-там,", 360, 60, d7Pos),
                Chord("Eb", ebChord, "та-",   260, 40, ebPos),
                Step("Bb4", "-дам,", 140, 30, 1, 6, 0),
                Chord("Gm", gmFull,  "там,",  360, 60, gmFullPos),
                Chord("Eb", ebChord, "та-",   260, 40, ebPos),
                Step("Bb4", "-дам",  140, 30, 1, 6, 0),
                Chord("Gm", gmFull,  "там!",  520, 340, gmFullPos),

                Chord("Gm", gmFull,  "Та-",  340, 60, gmFullPos),
                Chord("Eb", ebChord, "та-",  250, 40, ebPos),
                Step("Bb4", "-дам", 130, 30, 1, 6, 0),
                Chord("Gm", gmFull,  "там,", 340, 60, gmFullPos),
                Chord("Eb", ebChord, "та-",  250, 40, ebPos),
                Step("Bb4", "-дам", 130, 30, 1, 6, 0),
                Chord("Gm", gmUpper, "та-",  220, 40, gmUpperPos),
                Step("G4", "-та-",  130, 30, 1, 3, 0),
                Step("G4", "-там,", 130, 40, 1, 3, 0),
                Chord("Gm", gmFull, "там,", 340, 60, gmFullPos),
                Chord("Gm", gmFull, "там,", 340, 80, gmFullPos),
                Chord("Gm", gmFull, "ТАМ!", 760, 0,  gmFullPos)
            }
        };
    }

    // =========================================================================
    // 5. КИНО — ПАЧКА СИГАРЕТ — из КИНО - Пачка сигарет.json
    // =========================================================================
    private static SongDefinition CreateKinoPackOfCigarettesSong()
    {
        var amOpen = new[] { "A2", "E3", "A3", "C4", "E4" };
        var amOpenPos = new[] { G(5, 0), G(4, 2), G(3, 2), G(2, 1), G(1, 0) };

        var cOpen = new[] { "C3", "E3", "G3", "C4", "E4" };
        var cOpenPos = new[] { G(5, 3), G(4, 2), G(3, 0), G(2, 1), G(1, 0) };

        var cHighG = new[] { "C3", "E3", "G3", "C4", "G4" };
        var cHighGPos = new[] { G(5, 3), G(4, 2), G(3, 0), G(2, 1), G(1, 3) };

        var dOpen = new[] { "D3", "A3", "D4", "F#4" };
        var dOpenPos = new[] { G(4, 0), G(3, 2), G(2, 3), G(1, 2) };

        var emOpen = new[] { "E2", "B2", "E3", "G3", "B3", "E4" };
        var emOpenPos = new[] { G(6, 0), G(5, 2), G(4, 2), G(3, 0), G(2, 0), G(1, 0) };

        var amChorus = new[] { "A3", "C4", "E4", "E5" };
        var amChorusPos = new[] { G(4, 7), G(3, 5), G(2, 5), G(1, 12) };

        var cChorus = new[] { "C3", "G3", "C4", "E4", "C5" };
        var cChorusPos = new[] { G(5, 3), G(4, 5), G(3, 5), G(2, 5), G(1, 8) };

        return new SongDefinition
        {
            Id = "kino_pachka_sigaret",
            Title = "Кино — Пачка сигарет",
            Subtitle = "Виктор Цой • Ми минор (Am–C–D–Em)",
            RecommendedGuitarBaseFret = 0,
            Steps = new List<SongNoteStep>
            {
                // Вступление
                Chord("Am", amOpen, "Am", 360, 50, amOpenPos),
                Step("A4", "~", 220, 40, 1, 5, 0),
                Step("C5", "~", 220, 40, 1, 8, 0),
                Step("B4", "~", 220, 40, 1, 7, 0),
                Step("A4", "~", 260, 60, 1, 5, 0),

                Chord("C", cOpen, "C", 360, 50, cOpenPos),
                Step("C5", "~", 220, 40, 1, 8, 0),
                Step("E5", "~", 220, 40, 1, 12, 0),
                Step("D5", "~", 220, 40, 1, 10, 0),
                Step("C5", "~", 260, 60, 1, 8, 0),

                Chord("D", dOpen, "D", 360, 50, dOpenPos),
                Step("A4", "~", 220, 40, 1, 5, 0),
                Step("D5", "~", 220, 40, 1, 10, 0),
                Step("C5", "~", 220, 40, 1, 8, 0),
                Step("B4", "~", 260, 60, 1, 7, 0),

                Chord("Em", emOpen, "Em", 420, 60, emOpenPos),
                Step("G4", "~", 240, 40, 1, 3, 0),
                Step("B4", "~", 240, 40, 1, 7, 0),
                Step("G4", "~", 240, 40, 1, 3, 0),
                Chord("Em", emOpen, "!", 440, 280, emOpenPos),

                // Куплет 1
                Chord("Am", amOpen, "Я", 260, 40, amOpenPos),
                Step("A4", "си-",  240, 40, 1, 5, 0),
                Step("C5", "-жу",  260, 40, 1, 8, 0),
                Step("B4", "и",    220, 40, 1, 7, 0),
                Step("A4", "смот-", 240, 40, 1, 5, 0),
                Step("G4", "-рю",  260, 50, 1, 3, 0),
                Chord("C", cHighG, "в чу-", 260, 40, cHighGPos),
                Step("C5", "-жо-", 260, 40, 1, 8, 0),
                Step("B4", "-е",   220, 40, 1, 7, 0),
                Step("A4", "не-",  240, 40, 1, 5, 0),
                Step("G4", "-бо",  260, 50, 1, 3, 0),
                Chord("D", dOpen, "из", 240, 40, dOpenPos),
                Step("A4",  "чу-",  240, 40, 1, 5, 0),
                Step("A4",  "-жо-", 240, 40, 1, 5, 0),
                Step("G4",  "-го",  220, 40, 1, 3, 0),
                Step("F#4", "ок-",  240, 40, 1, 2, 0),
                Chord("Em", emOpen, "-на,", 520, 240, emOpenPos),

                Chord("Am", amOpen, "И", 240, 40, amOpenPos),
                Step("A4", "не",   240, 40, 1, 5, 0),
                Step("C5", "ви-",  260, 40, 1, 8, 0),
                Step("B4", "-жу",  220, 40, 1, 7, 0),
                Step("A4", "ни",   220, 40, 1, 5, 0),
                Step("G4", "од-",  240, 40, 1, 3, 0),
                Chord("C", cHighG, "-ной", 260, 40, cHighGPos),
                Step("C5", "зна-", 260, 40, 1, 8, 0),
                Step("B4", "-ко-", 240, 40, 1, 7, 0),
                Step("A4", "-мой", 260, 50, 1, 5, 0),
                Chord("D",  dOpen,  "звез-", 340, 50, dOpenPos),
                Chord("Em", emOpen, "-ды.",  560, 260, emOpenPos),

                Chord("Am", amOpen, "Я", 240, 40, amOpenPos),
                Step("A4", "хо-",  240, 40, 1, 5, 0),
                Step("C5", "-дил", 260, 40, 1, 8, 0),
                Step("B4", "по",   220, 40, 1, 7, 0),
                Step("A4", "всем", 240, 40, 1, 5, 0),
                Step("G4", "до-",  240, 40, 1, 3, 0),
                Chord("C", cHighG, "-ро-", 260, 40, cHighGPos),
                Step("C5", "-гам", 260, 40, 1, 8, 0),
                Step("B4", "и",    220, 40, 1, 7, 0),
                Step("A4", "ту-",  240, 40, 1, 5, 0),
                Step("G4", "-да,", 280, 60, 1, 3, 0),
                Chord("D", dOpen, "и", 240, 40, dOpenPos),
                Step("A4", "сю-", 280, 40, 1, 5, 0),
                Chord("Em", new[] { "E2", "B2", "E3", "G3", "B3", "G4" }, "-да,", 520, 240, G(6, 0), G(5, 2), G(4, 2), G(3, 0), G(2, 0), G(1, 3)),

                Chord("Am", amOpen, "О-", 220, 40, amOpenPos),
                Step("A4", "-бер-", 240, 40, 1, 5, 0),
                Step("C5", "-нул-", 260, 40, 1, 8, 0),
                Step("B4", "-ся",   220, 40, 1, 7, 0),
                Step("A4", "и",     220, 40, 1, 5, 0),
                Step("G4", "не",    240, 40, 1, 3, 0),
                Chord("C", cHighG, "смог", 260, 40, cHighGPos),
                Step("C5", "раз-",  240, 40, 1, 8, 0),
                Step("B4", "-гля-", 240, 40, 1, 7, 0),
                Step("A4", "-деть", 260, 50, 1, 5, 0),
                Chord("D",  dOpen,  "сле-", 340, 50, dOpenPos),
                Chord("Em", emOpen, "-ды.", 600, 320, emOpenPos),

                // Припев 1
                Step("B4", "Но", 220, 40, 1, 7, 0),
                Chord("Am", amChorus, "ес-", 260, 40, amChorusPos),
                Step("E5", "-ли",   240, 40, 1, 12, 0),
                Step("E5", "есть",  260, 40, 1, 12, 0),
                Step("D5", "в кар-", 240, 40, 1, 10, 0),
                Step("C5", "-ма-",  240, 40, 1, 8, 0),
                Step("B4", "-не",   240, 50, 1, 7, 0),
                Chord("C", cChorus, "пач-", 280, 40, cChorusPos),
                Step("C5", "-ка",  240, 40, 1, 8, 0),
                Step("B4", "си-",  240, 40, 1, 7, 0),
                Step("A4", "-га-", 240, 40, 1, 5, 0),
                Chord("D",  new[] { "D3", "A3", "D4", "F#4", "A4" }, "-рет,", 420, 60, G(5, 5), G(4, 7), G(3, 7), G(2, 7), G(1, 5)),
                Chord("Em", emOpen, "Em", 460, 220, emOpenPos),

                Step("B4", "Зна-", 240, 40, 1, 7, 0),
                Chord("Am", amChorus, "-чит,", 260, 40, amChorusPos),
                Step("E5", "всё",   240, 40, 1, 12, 0),
                Step("E5", "не",    220, 40, 1, 12, 0),
                Step("D5", "так",   240, 40, 1, 10, 0),
                Step("C5", "уж",    240, 40, 1, 8, 0),
                Step("B4", "пло-",  240, 40, 1, 7, 0),
                Chord("C", cChorus, "-хо", 260, 40, cChorusPos),
                Step("C5", "на",     220, 40, 1, 8, 0),
                Step("B4", "се-",    220, 40, 1, 7, 0),
                Step("A4", "-год-",  240, 40, 1, 5, 0),
                Step("G4", "-няш-",  220, 40, 1, 3, 0),
                Chord("D",  dOpen,  "день,", 420, 60, dOpenPos),
                Chord("Em", emOpen, "Em",    460, 220, emOpenPos),

                Step("B4", "И", 220, 40, 1, 7, 0),
                Chord("Am", amChorus, "би-", 260, 40, amChorusPos),
                Step("E5", "-лет",  260, 40, 1, 12, 0),
                Step("E5", "на",    220, 40, 1, 12, 0),
                Step("D5", "са-",   240, 40, 1, 10, 0),
                Step("C5", "-мо-",  240, 40, 1, 8, 0),
                Step("B4", "-лёт",  260, 50, 1, 7, 0),
                Chord("C", cChorus, "с се-", 240, 40, cChorusPos),
                Step("C5", "-реб-", 240, 40, 1, 8, 0),
                Step("B4", "-рис-", 240, 40, 1, 7, 0),
                Step("A4", "-тым",  240, 40, 1, 5, 0),
                Step("G4", "кры-",  240, 40, 1, 3, 0),
                Chord("D",  dOpen,  "-лом,", 420, 60, dOpenPos),
                Chord("Em", emOpen, "Em",    460, 220, emOpenPos),

                Step("B4", "Что,", 240, 40, 1, 7, 0),
                Chord("Am", amChorus, "взле-", 240, 40, amChorusPos),
                Step("E5", "-та-",   260, 40, 1, 12, 0),
                Step("E5", "-я,",    240, 40, 1, 12, 0),
                Step("D5", "ос-",    220, 40, 1, 10, 0),
                Step("C5", "-тав-",  240, 40, 1, 8, 0),
                Step("B4", "-ля-ет", 260, 50, 1, 7, 0),
                Chord("C", cChorus, "зем-", 260, 40, cChorusPos),
                Step("B4", "-ле",   240, 40, 1, 7, 0),
                Step("A4", "лишь",  260, 50, 1, 5, 0),
                Chord("D",  dOpen,  "тень.", 420, 60, dOpenPos),
                Chord("Em", emOpen, "Em",    620, 320, emOpenPos),

                // Проигрыш
                Chord("Am", amOpen, "Am", 360, 50, amOpenPos),
                Step("C5", "~", 240, 40, 1, 8, 0),
                Step("B4", "~", 240, 40, 1, 7, 0),
                Chord("C", cOpen, "C", 360, 50, cOpenPos),
                Step("E5", "~", 240, 40, 1, 12, 0),
                Step("D5", "~", 240, 40, 1, 10, 0),
                Chord("D",  dOpen,  "D",  380, 50, dOpenPos),
                Chord("Em", emOpen, "Em", 540, 280, emOpenPos),

                // Куплет 2
                Chord("Am", amOpen, "И", 240, 40, amOpenPos),
                Step("A4", "ник-", 240, 40, 1, 5, 0),
                Step("C5", "-то",  260, 40, 1, 8, 0),
                Step("B4", "не",   220, 40, 1, 7, 0),
                Step("A4", "хо-",  240, 40, 1, 5, 0),
                Step("G4", "-тел", 260, 50, 1, 3, 0),
                Chord("C", cHighG, "быть", 260, 40, cHighGPos),
                Step("C5", "ви-",  240, 40, 1, 8, 0),
                Step("B4", "-но-", 240, 40, 1, 7, 0),
                Step("A4", "-ва-", 240, 40, 1, 5, 0),
                Step("G4", "-тым", 260, 50, 1, 3, 0),
                Chord("D", dOpen, "без", 240, 40, dOpenPos),
                Step("A4", "ви-", 260, 40, 1, 5, 0),
                Chord("Em", emOpen, "-на,", 520, 240, emOpenPos),

                Chord("Am", amOpen, "И", 240, 40, amOpenPos),
                Step("A4", "ник-", 240, 40, 1, 5, 0),
                Step("C5", "-то",  260, 40, 1, 8, 0),
                Step("B4", "не",   220, 40, 1, 7, 0),
                Step("A4", "хо-",  240, 40, 1, 5, 0),
                Step("G4", "-тел", 260, 50, 1, 3, 0),
                Chord("C", cHighG, "ру-", 240, 40, cHighGPos),
                Step("C5", "-ка-", 240, 40, 1, 8, 0),
                Step("B4", "-ми",  240, 40, 1, 7, 0),
                Step("A4", "жар",  260, 50, 1, 5, 0),
                Chord("D", dOpen, "заг-", 240, 40, dOpenPos),
                Step("A4", "-ре-", 240, 40, 1, 5, 0),
                Chord("Em", emOpen, "-бать,", 520, 240, emOpenPos),

                Chord("Am", amOpen, "А", 240, 40, amOpenPos),
                Step("A4", "без",  240, 40, 1, 5, 0),
                Step("C5", "му-",  260, 40, 1, 8, 0),
                Step("B4", "-зы-", 220, 40, 1, 7, 0),
                Step("A4", "-ки",  240, 40, 1, 5, 0),
                Step("G4", "на",   240, 40, 1, 3, 0),
                Chord("C", cHighG, "ми-", 260, 40, cHighGPos),
                Step("C5", "-ру",   260, 40, 1, 8, 0),
                Step("B4", "смерть", 260, 40, 1, 7, 0),
                Step("A4", "не",    240, 40, 1, 5, 0),
                Chord("D",  dOpen,  "крас-", 340, 50, dOpenPos),
                Chord("Em", emOpen, "-на,",  520, 240, emOpenPos),

                Chord("Am", amOpen, "А", 240, 40, amOpenPos),
                Step("A4", "без",  240, 40, 1, 5, 0),
                Step("C5", "му-",  260, 40, 1, 8, 0),
                Step("B4", "-зы-", 220, 40, 1, 7, 0),
                Step("A4", "-ки",  240, 40, 1, 5, 0),
                Step("G4", "не",   240, 40, 1, 3, 0),
                Chord("C", cHighG, "хо-", 260, 40, cHighGPos),
                Step("C5", "-чет-", 240, 40, 1, 8, 0),
                Step("B4", "-ся",   240, 40, 1, 7, 0),
                Step("A4", "про-",  240, 40, 1, 5, 0),
                Chord("D",  dOpen,  "-па-",  340, 50, dOpenPos),
                Chord("Em", emOpen, "-дать.", 600, 320, emOpenPos),

                // Припев 2 и финал
                Step("B4", "Но", 220, 40, 1, 7, 0),
                Chord("Am", amChorus, "ес-", 260, 40, amChorusPos),
                Step("E5", "-ли",   240, 40, 1, 12, 0),
                Step("E5", "есть",  260, 40, 1, 12, 0),
                Step("D5", "в кар-", 240, 40, 1, 10, 0),
                Step("C5", "-ма-",  240, 40, 1, 8, 0),
                Step("B4", "-не",   240, 50, 1, 7, 0),
                Chord("C", cChorus, "пач-", 280, 40, cChorusPos),
                Step("C5", "-ка",  240, 40, 1, 8, 0),
                Step("B4", "си-",  240, 40, 1, 7, 0),
                Step("A4", "-га-", 240, 40, 1, 5, 0),
                Chord("D",  new[] { "D3", "A3", "D4", "F#4", "A4" }, "-рет,", 420, 60, G(5, 5), G(4, 7), G(3, 7), G(2, 7), G(1, 5)),
                Chord("Em", emOpen, "Em", 460, 220, emOpenPos),

                Step("B4", "Зна-", 240, 40, 1, 7, 0),
                Chord("Am", amChorus, "-чит,", 260, 40, amChorusPos),
                Step("E5", "всё",   240, 40, 1, 12, 0),
                Step("E5", "не",    220, 40, 1, 12, 0),
                Step("D5", "так",   240, 40, 1, 10, 0),
                Step("C5", "уж",    240, 40, 1, 8, 0),
                Step("B4", "пло-",  240, 40, 1, 7, 0),
                Chord("C", cChorus, "-хо", 260, 40, cChorusPos),
                Step("C5", "на",     220, 40, 1, 8, 0),
                Step("B4", "се-",    220, 40, 1, 7, 0),
                Step("A4", "-год-",  240, 40, 1, 5, 0),
                Step("G4", "-няш-",  220, 40, 1, 3, 0),
                Chord("D",  dOpen,  "день,", 420, 60, dOpenPos),
                Chord("Em", emOpen, "Em",    460, 220, emOpenPos),

                Step("B4", "И", 220, 40, 1, 7, 0),
                Chord("Am", amChorus, "би-", 260, 40, amChorusPos),
                Step("E5", "-лет",  260, 40, 1, 12, 0),
                Step("E5", "на",    220, 40, 1, 12, 0),
                Step("D5", "са-",   240, 40, 1, 10, 0),
                Step("C5", "-мо-",  240, 40, 1, 8, 0),
                Step("B4", "-лёт",  260, 50, 1, 7, 0),
                Chord("C", cChorus, "с се-", 240, 40, cChorusPos),
                Step("C5", "-реб-", 240, 40, 1, 8, 0),
                Step("B4", "-рис-", 240, 40, 1, 7, 0),
                Step("A4", "-тым",  240, 40, 1, 5, 0),
                Step("G4", "кры-",  240, 40, 1, 3, 0),
                Chord("D",  dOpen,  "-лом,", 420, 60, dOpenPos),
                Chord("Em", emOpen, "Em",    460, 220, emOpenPos),

                Step("B4", "Что,", 240, 40, 1, 7, 0),
                Chord("Am", amChorus, "взле-", 240, 40, amChorusPos),
                Step("E5", "-та-",   260, 40, 1, 12, 0),
                Step("E5", "-я,",    240, 40, 1, 12, 0),
                Step("D5", "ос-",    220, 40, 1, 10, 0),
                Step("C5", "-тав-",  240, 40, 1, 8, 0),
                Step("B4", "-ля-ет", 260, 50, 1, 7, 0),
                Chord("C", cChorus, "зем-", 260, 40, cChorusPos),
                Step("B4", "-ле",   240, 40, 1, 7, 0),
                Step("A4", "лишь",  260, 50, 1, 5, 0),
                Chord("D",  dOpen,  "тень.", 420, 60, dOpenPos),
                Chord("Em", emOpen, "Em",    620, 320, emOpenPos),

                // Аутро
                Chord("Am", amOpen, "Am", 380, 60, amOpenPos),
                Chord("C",  cOpen,  "C",  380, 60, cOpenPos),
                Chord("D",  dOpen,  "D",  380, 60, dOpenPos),
                Chord("Em", emOpen, "Em", 440, 180, emOpenPos),
                Chord("Am", amOpen, "Am", 380, 60, amOpenPos),
                Chord("C",  cOpen,  "C",  380, 60, cOpenPos),
                Chord("D",  dOpen,  "D",  420, 80, dOpenPos),
                Chord("Em", emOpen, "Em!", 880, 0, emOpenPos)
            }
        };
    }
}