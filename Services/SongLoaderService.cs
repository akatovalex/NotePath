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
            // Даже если не удалось скопировать в кэш, песня всё равно загружена в текущую сессию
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
            int baseFret = Math.Clamp(GetInt(root, "guitarBaseFret") ?? 1, 0, 5);

            if (!root.TryGetProperty("notes", out var notesEl) || notesEl.ValueKind != JsonValueKind.Array)
            {
                errorMessage = "Отсутствует массив нот \"notes\".";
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
                    errorMessage = $"Ошибка в ноте #{index}: {stepErr}";
                    return false;
                }

                steps.Add(step);
            }

            if (steps.Count == 0)
            {
                errorMessage = "Массив \"notes\" не содержит ни одной ноты.";
                return false;
            }

            string author = GetString(root, "subtitle") ?? GetString(root, "author") ?? "Пользовательская песня";
            song = new SongDefinition
            {
                Id = id,
                Title = title,
                Subtitle = $"{author.Trim()} • {steps.Count} нот",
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

        // Короткий формат: элемент массива — строка ("A4", "F#4") или число (69)
        if (item.ValueKind == JsonValueKind.String)
        {
            string? noteStr = item.GetString();
            if (!MusicTheory.TryParseNoteNameToMidi(noteStr ?? string.Empty, out int midi))
            {
                error = $"неизвестная нота \"{noteStr}\".";
                return false;
            }
            var pos = MusicTheory.FindBestGuitarPosition(midi, baseFret);
            step = new SongNoteStep(midi, string.Empty, pos.StringIndex, pos.Fret);
            return true;
        }

        if (item.ValueKind == JsonValueKind.Number && item.TryGetInt32(out int rawMidi))
        {
            if (rawMidi is < 21 or > 108)
            {
                error = $"MIDI-нота {rawMidi} вне диапазона 21..108.";
                return false;
            }
            var pos = MusicTheory.FindBestGuitarPosition(rawMidi, baseFret);
            step = new SongNoteStep(rawMidi, string.Empty, pos.StringIndex, pos.Fret);
            return true;
        }

        if (item.ValueKind != JsonValueKind.Object)
        {
            error = "ожидался объект, строка или число.";
            return false;
        }

        int midiNote = 0;
        bool hasMidi = false;

        if (item.TryGetProperty("note", out var noteProp))
        {
            if (noteProp.ValueKind == JsonValueKind.String &&
                MusicTheory.TryParseNoteNameToMidi(noteProp.GetString() ?? string.Empty, out midiNote))
            {
                hasMidi = true;
            }
            else if (noteProp.ValueKind == JsonValueKind.Number && noteProp.TryGetInt32(out midiNote) && midiNote is >= 21 and <= 108)
            {
                hasMidi = true;
            }
        }
        else if (item.TryGetProperty("midi", out var midiProp) &&
                 midiProp.ValueKind == JsonValueKind.Number &&
                 midiProp.TryGetInt32(out midiNote) &&
                 midiNote is >= 21 and <= 108)
        {
            hasMidi = true;
        }

        if (!hasMidi)
        {
            error = "некорректное или отсутствующее поле \"note\" / \"midi\".";
            return false;
        }

        string lyric = GetString(item, "lyric") ?? string.Empty;
        if (lyric.Length > 24) lyric = lyric[..24];

        int durationMs = GetInt(item, "durationMs") ?? GetInt(item, "duration") ?? 280;
        int pauseMs = GetInt(item, "pauseMs") ?? GetInt(item, "pause") ?? 50;

        int? humanString = GetInt(item, "string");
        int? fret = GetInt(item, "fret");

        GuitarPosition gPos;
        if (humanString.HasValue && humanString.Value is >= 1 and <= 6 &&
            fret.HasValue && fret.Value is >= 0 and <= 12)
        {
            gPos = new GuitarPosition(6 - humanString.Value, fret.Value);
        }
        else
        {
            gPos = MusicTheory.FindBestGuitarPosition(midiNote, baseFret);
        }

        step = new SongNoteStep(midiNote, lyric, gPos.StringIndex, gPos.Fret, durationMs, pauseMs);
        return true;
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