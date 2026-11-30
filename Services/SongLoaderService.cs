using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using NotePath.Models;

namespace NotePath.Services;

public static class SongLoaderService
{
    private const long MaxSongFileBytes = 512 * 1024; // 512 KB
    private const int MaxSongsPerFolder = 64;
    private const int MaxStepsPerSong = 1000;
    private const int MaxSimultaneousNotes = 6;

    private static readonly JsonDocumentOptions DocOptions = new()
    {
        AllowTrailingCommas = true,
        CommentHandling = JsonCommentHandling.Skip,
        MaxDepth = 16
    };

    public static string UserSongsDirectory =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "NotePath", "songs");

    public static string LocalAppSongsDirectory =>
        Path.Combine(AppContext.BaseDirectory, "songs");

    public static List<SongDefinition> LoadAllAvailableSongs()
    {
        var result = new List<SongDefinition>(MusicTheory.BuiltInSongs);
        var seenIds = new HashSet<string>(result.Select(s => s.Id), StringComparer.OrdinalIgnoreCase);

        LoadFromFolder(LocalAppSongsDirectory, result, seenIds);
        LoadFromFolder(UserSongsDirectory, result, seenIds);

        return result;
    }

    private static void LoadFromFolder(string folder, List<SongDefinition> target, HashSet<string> seenIds)
    {
        try
        {
            if (!Directory.Exists(folder)) return;

            foreach (string file in Directory.EnumerateFiles(folder, "*.json").Take(MaxSongsPerFolder))
            {
                if (TryParseSongFile(file, out var song, out _) && song != null)
                {
                    if (seenIds.Add(song.Id))
                    {
                        target.Add(song);
                    }
                    else
                    {
                        int idx = target.FindIndex(s => string.Equals(s.Id, song.Id, StringComparison.OrdinalIgnoreCase));
                        if (idx >= 0 && target[idx].IsCustom)
                        {
                            target[idx] = song;
                        }
                    }
                }
            }
        }
        catch
        {
        }
    }

    public static bool ImportSongFile(string sourcePath, out SongDefinition? song, out string errorMessage)
    {
        song = null;
        errorMessage = string.Empty;

        if (!TryParseSongFile(sourcePath, out song, out errorMessage) || song == null)
        {
            return false;
        }

        try
        {
            Directory.CreateDirectory(UserSongsDirectory);
            string safeBaseName = SanitizeFileName(song.Id);
            string destPath = Path.Combine(UserSongsDirectory, $"{safeBaseName}.json");
            string tempPath = Path.Combine(UserSongsDirectory, $"{safeBaseName}.{Guid.NewGuid():N}.tmp");

            string rawJson = File.ReadAllText(sourcePath);
            File.WriteAllText(tempPath, rawJson);
            File.Move(tempPath, destPath, overwrite: true);
        }
        catch
        {
        }

        return true;
    }

    public static bool TryParseSongFile(string filePath, out SongDefinition? song, out string errorMessage)
    {
        song = null;
        errorMessage = string.Empty;

        try
        {
            if (string.IsNullOrWhiteSpace(filePath) || filePath.StartsWith(@"\\", StringComparison.Ordinal))
            {
                errorMessage = "Недопустимый или сетевой путь к файлу.";
                return false;
            }

            if (!File.Exists(filePath))
            {
                errorMessage = "Файл не найден.";
                return false;
            }

            var info = new FileInfo(filePath);
            if (info.Length <= 0 || info.Length > MaxSongFileBytes)
            {
                errorMessage = "Размер файла должен быть от 1 байта до 512 КБ.";
                return false;
            }

            string json = File.ReadAllText(filePath);
            using var doc = JsonDocument.Parse(json, DocOptions);
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
            {
                errorMessage = "Корневой элемент JSON должен быть объектом.";
                return false;
            }

            string title = GetString(root, "title") ?? Path.GetFileNameWithoutExtension(filePath);
            if (string.IsNullOrWhiteSpace(title))
            {
                errorMessage = "Не указано название песни (поле \"title\").";
                return false;
            }
            title = title.Trim();

            string id = GetString(root, "id")?.Trim() ?? $"custom_{SanitizeFileName(title)}";
            int baseFret = Math.Clamp(GetInt(root, "guitarBaseFret") ?? 0, 0, 5);

            if (!root.TryGetProperty("notes", out var notesEl) || notesEl.ValueKind != JsonValueKind.Array)
            {
                errorMessage = "Отсутствует массив шагов \"notes\".";
                return false;
            }

            var steps = new List<SongNoteStep>();
            int index = 0;
            foreach (var item in notesEl.EnumerateArray())
            {
                if (steps.Count >= MaxStepsPerSong) break;
                index++;

                if (!TryParseNoteStep(item, baseFret, out var step, out string stepErr) || step == null)
                {
                    errorMessage = $"Ошибка в шаге #{index}: {stepErr}";
                    return false;
                }

                steps.Add(step);
            }

            if (steps.Count == 0)
            {
                errorMessage = "Массив \"notes\" не содержит ни одного шага.";
                return false;
            }

            string author = GetString(root, "subtitle") ?? GetString(root, "author") ?? "Пользовательская песня";
            song = new SongDefinition
            {
                Id = id,
                Title = title,
                Subtitle = $"{author.Trim()} • {steps.Count} шаг.",
                RecommendedGuitarBaseFret = baseFret,
                IsCustom = true,
                Steps = steps
            };
            return true;
        }
        catch (JsonException jex)
        {
            errorMessage = $"Синтаксическая ошибка JSON: {jex.Message}";
            return false;
        }
        catch (Exception ex)
        {
            errorMessage = ex.Message;
            return false;
        }
    }

    private static bool TryParseNoteStep(
        JsonElement item,
        int baseFret,
        out SongNoteStep? step,
        out string error)
    {
        step = null;
        error = string.Empty;

        // 1. Сокращённый формат одиночной ноты: строка ("A4") или MIDI-число (69)
        if (item.ValueKind == JsonValueKind.String || item.ValueKind == JsonValueKind.Number)
        {
            if (!TryParseSingleMidiValue(item, out int midi))
            {
                error = "некорректная нота или MIDI-код (допустимо 21..108).";
                return false;
            }
            var pos = MusicTheory.FindBestGuitarPosition(midi, baseFret);
            step = new SongNoteStep(midi, string.Empty, pos.StringIndex, pos.Fret);
            return true;
        }

        // 2. Сокращённый аккордовый формат: массив нот ["C4", "E4", "G4"] (до 6 нот)
        if (item.ValueKind == JsonValueKind.Array)
        {
            if (!TryParseMidiArray(item, out var midiList, out error))
            {
                return false;
            }
            var gPositions = MusicTheory.MapChordToGuitarPositions(midiList, baseFret);
            step = new SongNoteStep(midiList, string.Empty, gPositions);
            return true;
        }

        if (item.ValueKind != JsonValueKind.Object)
        {
            error = "ожидался объект, массив нот, строка или число.";
            return false;
        }

        // 3. Объектный формат (одиночная нота или аккорд до 6 нот)
        var parsedNotes = new List<int>();

        if (item.TryGetProperty("notes", out var notesArrProp) && notesArrProp.ValueKind == JsonValueKind.Array)
        {
            if (!TryParseMidiArray(notesArrProp, out parsedNotes, out error))
            {
                return false;
            }
        }
        else if (item.TryGetProperty("note", out var noteProp))
        {
            if (noteProp.ValueKind == JsonValueKind.Array)
            {
                if (!TryParseMidiArray(noteProp, out parsedNotes, out error)) return false;
            }
            else if (TryParseSingleMidiValue(noteProp, out int singleMidi))
            {
                parsedNotes.Add(singleMidi);
            }
            else
            {
                error = "некорректное значение поля \"note\".";
                return false;
            }
        }
        else if (item.TryGetProperty("midi", out var midiProp))
        {
            if (midiProp.ValueKind == JsonValueKind.Array)
            {
                if (!TryParseMidiArray(midiProp, out parsedNotes, out error)) return false;
            }
            else if (TryParseSingleMidiValue(midiProp, out int singleMidi))
            {
                parsedNotes.Add(singleMidi);
            }
            else
            {
                error = "некорректное значение поля \"midi\".";
                return false;
            }
        }

        if (parsedNotes.Count == 0)
        {
            error = "не указаны ноты (\"note\", \"notes\" или \"midi\").";
            return false;
        }

        string lyric = GetString(item, "lyric") ?? string.Empty;
        if (lyric.Length > 24) lyric = lyric[..24];

        string? chordLabel = GetString(item, "chord");
        if (chordLabel != null && chordLabel.Length > 18) chordLabel = chordLabel[..18];

        int durationMs = GetInt(item, "durationMs") ?? GetInt(item, "duration") ?? (parsedNotes.Count > 1 ? 480 : 280);
        int pauseMs = GetInt(item, "pauseMs") ?? GetInt(item, "pause") ?? (parsedNotes.Count > 1 ? 90 : 50);

        // Разбор гитарной аппликатуры (массив "guitar": [{"string": 1..6, "fret": 0..12}, ...] или одиночные "string"/"fret")
        var guitarPositions = new List<GuitarPosition>();
        if (item.TryGetProperty("guitar", out var guitarArrProp) && guitarArrProp.ValueKind == JsonValueKind.Array)
        {
            var usedStrings = new HashSet<int>();
            foreach (var gItem in guitarArrProp.EnumerateArray())
            {
                if (guitarPositions.Count >= MaxSimultaneousNotes) break;
                if (gItem.ValueKind != JsonValueKind.Object)
                {
                    error = "каждый элемент в \"guitar\" должен быть объектом {\"string\": 1..6, \"fret\": 0..12}.";
                    return false;
                }

                int? strHuman = GetInt(gItem, "string");
                int? fretVal = GetInt(gItem, "fret");
                if (!strHuman.HasValue || strHuman.Value is < 1 or > 6 || !fretVal.HasValue || fretVal.Value is < 0 or > 12)
                {
                    error = "в \"guitar\" допустимы \"string\": 1..6 и \"fret\": 0..12.";
                    return false;
                }

                int strIdx = 6 - strHuman.Value;
                if (!usedStrings.Add(strIdx))
                {
                    error = $"струна {strHuman.Value} указана дважды в одном шаге.";
                    return false;
                }

                guitarPositions.Add(new GuitarPosition(strIdx, fretVal.Value));
            }
        }
        else
        {
            int? humanString = GetInt(item, "string");
            int? fret = GetInt(item, "fret");
            if (humanString.HasValue && humanString.Value is >= 1 and <= 6 &&
                fret.HasValue && fret.Value is >= 0 and <= 12)
            {
                guitarPositions.Add(new GuitarPosition(6 - humanString.Value, fret.Value));
            }
            else
            {
                guitarPositions.AddRange(MusicTheory.MapChordToGuitarPositions(parsedNotes, baseFret));
            }
        }

        if (parsedNotes.Count == 1 && guitarPositions.Count == 1 && string.IsNullOrWhiteSpace(chordLabel))
        {
            var gp = guitarPositions[0];
            step = new SongNoteStep(parsedNotes[0], lyric, gp.StringIndex, gp.Fret, durationMs, pauseMs);
        }
        else
        {
            step = new SongNoteStep(parsedNotes, lyric, guitarPositions, chordLabel, durationMs, pauseMs);
        }

        return true;
    }

    private static bool TryParseMidiArray(JsonElement arrayEl, out List<int> notes, out string error)
    {
        notes = new List<int>();
        error = string.Empty;

        foreach (var el in arrayEl.EnumerateArray())
        {
            if (notes.Count >= MaxSimultaneousNotes)
            {
                error = $"в одном шаге QTE допускается не более {MaxSimultaneousNotes} одновременных нот.";
                return false;
            }

            if (!TryParseSingleMidiValue(el, out int midi))
            {
                error = "элемент массива нот должен быть названием ноты (\"C4\", \"F#4\") или числом 21..108.";
                return false;
            }

            if (!notes.Contains(midi))
            {
                notes.Add(midi);
            }
        }

        if (notes.Count == 0)
        {
            error = "массив нот в шаге пуст.";
            return false;
        }

        return true;
    }

    private static bool TryParseSingleMidiValue(JsonElement el, out int midi)
    {
        midi = 60;
        if (el.ValueKind == JsonValueKind.String)
        {
            return MusicTheory.TryParseNoteNameToMidi(el.GetString() ?? string.Empty, out midi);
        }
        if (el.ValueKind == JsonValueKind.Number && el.TryGetInt32(out int num) && num is >= 21 and <= 108)
        {
            midi = num;
            return true;
        }
        return false;
    }

    private static string? GetString(JsonElement obj, string propName)
    {
        if (obj.TryGetProperty(propName, out var prop) && prop.ValueKind == JsonValueKind.String)
        {
            return prop.GetString();
        }
        return null;
    }

    private static int? GetInt(JsonElement obj, string propName)
    {
        if (obj.TryGetProperty(propName, out var prop) && prop.ValueKind == JsonValueKind.Number && prop.TryGetInt32(out int val))
        {
            return val;
        }
        return null;
    }

    private static string SanitizeFileName(string name)
    {
        var invalid = Path.GetInvalidFileNameChars();
        var cleaned = new string(name.Select(ch => invalid.Contains(ch) ? '_' : ch).ToArray()).Trim();
        return string.IsNullOrWhiteSpace(cleaned) ? "custom_song" : cleaned;
    }
}