using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Windows;
using System.Windows.Interop;
using NotePath.Models;

namespace NotePath.Services;

public sealed class AppSettings
{
    public bool HasWindowPlacement { get; set; }
    public int WindowLeftPx { get; set; }
    public int WindowTopPx { get; set; }
    public int WindowWidthPx { get; set; } = 1280;
    public int WindowHeightPx { get; set; } = 780;
    public int LastActiveTab { get; set; }
    public double MasterVolume { get; set; } = 0.72;
    public InstrumentTimbre PreferredTimbre { get; set; } = InstrumentTimbre.GrandPiano;
    public InstrumentTimbre PreferredGuitarTimbre { get; set; } = InstrumentTimbre.AcousticGuitar;
    public bool ShowNoteLabels { get; set; } = true;
    public bool ShowKeyboardHints { get; set; } = true;
    public int PianoBaseOctave { get; set; } = 3;

    // Прогресс курса
    public int TotalXp { get; set; }
    public int CurrentStreakDays { get; set; }
    public string LastPracticeDateIso { get; set; } = string.Empty;
    public HashSet<int> CompletedLessonIds { get; set; } = new();
    public Dictionary<int, int> LessonStars { get; set; } = new();
    public HashSet<int> FavoriteLessonIds { get; set; } = new();
}

public static class SettingsService
{
    private const long MaxJsonSizeBytes = 2 * 1024 * 1024; // 2 MB

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        MaxDepth = 16,
        PropertyNameCaseInsensitive = true
    };

    private static string SettingsDirectory =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "NotePath");

    private static string SettingsFilePath => Path.Combine(SettingsDirectory, "settings.json");

    public static AppSettings Load()
    {
        try
        {
            if (!File.Exists(SettingsFilePath))
            {
                return new AppSettings();
            }

            var info = new FileInfo(SettingsFilePath);
            if (info.Length <= 0 || info.Length > MaxJsonSizeBytes)
            {
                return new AppSettings();
            }

            string json = File.ReadAllText(SettingsFilePath);
            var loaded = JsonSerializer.Deserialize<AppSettings>(json, JsonOptions) ?? new AppSettings();

            loaded.MasterVolume = Math.Clamp(loaded.MasterVolume, 0.0, 1.0);
            loaded.PianoBaseOctave = Math.Clamp(loaded.PianoBaseOctave, 1, 5);
            loaded.CompletedLessonIds ??= new HashSet<int>();
            loaded.LessonStars ??= new Dictionary<int, int>();
            loaded.FavoriteLessonIds ??= new HashSet<int>();
            return loaded;
        }
        catch
        {
            return new AppSettings();
        }
    }

    public static void Save(AppSettings settings)
    {
        try
        {
            Directory.CreateDirectory(SettingsDirectory);
            string tempPath = Path.Combine(SettingsDirectory, $"settings.{Guid.NewGuid():N}.tmp");
            string json = JsonSerializer.Serialize(settings, JsonOptions);

            File.WriteAllText(tempPath, json);
            File.Move(tempPath, SettingsFilePath, overwrite: true);
        }
        catch
        {
        }
    }

    public static void RegisterLessonCompletion(AppSettings settings, int lessonId, int xpEarned, int stars)
    {
        bool firstTime = settings.CompletedLessonIds.Add(lessonId);
        settings.TotalXp += firstTime ? xpEarned : Math.Max(5, xpEarned / 3);

        if (!settings.LessonStars.TryGetValue(lessonId, out int existing) || stars > existing)
        {
            settings.LessonStars[lessonId] = Math.Clamp(stars, 1, 3);
        }

        string today = DateTime.Now.ToString("yyyy-MM-dd");
        if (settings.LastPracticeDateIso != today)
        {
            if (DateTime.TryParse(settings.LastPracticeDateIso, out DateTime prev) &&
                (DateTime.Now.Date - prev.Date).Days == 1)
            {
                settings.CurrentStreakDays = Math.Max(1, settings.CurrentStreakDays + 1);
            }
            else
            {
                settings.CurrentStreakDays = 1;
            }
            settings.LastPracticeDateIso = today;
        }

        Save(settings);
    }
}

public static class WindowPlacementHelper
{
    private const uint MONITOR_DEFAULTTONULL = 0;
    private const uint MONITOR_DEFAULTTOPRIMARY = 1;
    private const uint MONITOR_DEFAULTTONEAREST = 2;
    private const uint SWP_NOZORDER = 0x0004;
    private const uint SWP_NOACTIVATE = 0x0010;

    /// <summary>
    /// Возвращает коэффициент масштаба интерфейса:
    /// Full HD (1920x1080 и ниже) = 1.0 (без изменений),
    /// 2K / QHD (от 2300x1300) = 1.18,
    /// 4K UHD (от 3400x1900) = 1.28.
    /// </summary>
    public static double GetResolutionTextScale(Window window)
    {
        IntPtr hwnd = new WindowInteropHelper(window).Handle;
        IntPtr hMon = hwnd != IntPtr.Zero
            ? MonitorFromWindow(hwnd, MONITOR_DEFAULTTONEAREST)
            : MonitorFromPoint(new POINT { X = 0, Y = 0 }, MONITOR_DEFAULTTOPRIMARY);

        var mi = new MONITORINFO { cbSize = Marshal.SizeOf<MONITORINFO>() };
        if (hMon != IntPtr.Zero && GetMonitorInfo(hMon, ref mi))
        {
            int physW = mi.rcMonitor.Right - mi.rcMonitor.Left;
            int physH = mi.rcMonitor.Bottom - mi.rcMonitor.Top;

            if (physW >= 3400 || physH >= 1900) return 1.28;
            if (physW >= 2300 || physH >= 1300) return 1.18;
        }

        return 1.0;
    }

    public static void RestorePhysicalPlacement(Window window, AppSettings settings)
    {
        IntPtr hwnd = new WindowInteropHelper(window).Handle;
        if (hwnd == IntPtr.Zero) return;

        int width = Math.Clamp(settings.WindowWidthPx, 960, 3200);
        int height = Math.Clamp(settings.WindowHeightPx, 620, 2000);

        if (settings.HasWindowPlacement)
        {
            var centerPt = new POINT
            {
                X = settings.WindowLeftPx + width / 2,
                Y = settings.WindowTopPx + height / 2
            };

            IntPtr hMon = MonitorFromPoint(centerPt, MONITOR_DEFAULTTONULL);
            if (hMon != IntPtr.Zero)
            {
                var mi = new MONITORINFO { cbSize = Marshal.SizeOf<MONITORINFO>() };
                if (GetMonitorInfo(hMon, ref mi))
                {
                    var work = mi.rcWork;
                    int maxW = work.Right - work.Left;
                    int maxH = work.Bottom - work.Top;
                    width = Math.Min(width, maxW);
                    height = Math.Min(height, maxH);

                    int left = Math.Clamp(settings.WindowLeftPx, work.Left, work.Right - width);
                    int top = Math.Clamp(settings.WindowTopPx, work.Top, work.Bottom - height);

                    SetWindowPos(hwnd, IntPtr.Zero, left, top, width, height, SWP_NOZORDER | SWP_NOACTIVATE);
                    return;
                }
            }
        }

        // Первый запуск или отключённый монитор — широкое центрированное окно в рабочей области
        IntPtr primary = MonitorFromPoint(new POINT { X = 0, Y = 0 }, MONITOR_DEFAULTTOPRIMARY);
        var pmi = new MONITORINFO { cbSize = Marshal.SizeOf<MONITORINFO>() };
        if (primary != IntPtr.Zero && GetMonitorInfo(primary, ref pmi))
        {
            var work = pmi.rcWork;
            int maxW = work.Right - work.Left;
            int maxH = work.Bottom - work.Top;

            double scale = GetResolutionTextScale(window);
            int targetW = (int)Math.Round(1280 * scale);
            int targetH = (int)Math.Round(780 * scale);

            width = Math.Min(targetW, maxW - 40);
            height = Math.Min(targetH, maxH - 40);

            int left = work.Left + (maxW - width) / 2;
            int top = work.Top + (maxH - height) / 2;
            SetWindowPos(hwnd, IntPtr.Zero, left, top, width, height, SWP_NOZORDER | SWP_NOACTIVATE);
        }
    }

    public static void CapturePhysicalPlacement(Window window, AppSettings settings)
    {
        if (window.WindowState != WindowState.Normal) return;

        IntPtr hwnd = new WindowInteropHelper(window).Handle;
        if (hwnd == IntPtr.Zero) return;

        if (GetWindowRect(hwnd, out RECT rect))
        {
            int w = rect.Right - rect.Left;
            int h = rect.Bottom - rect.Top;
            if (w >= 600 && h >= 400)
            {
                settings.HasWindowPlacement = true;
                settings.WindowLeftPx = rect.Left;
                settings.WindowTopPx = rect.Top;
                settings.WindowWidthPx = w;
                settings.WindowHeightPx = h;
            }
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct POINT
    {
        public int X;
        public int Y;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct RECT
    {
        public int Left;
        public int Top;
        public int Right;
        public int Bottom;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MONITORINFO
    {
        public int cbSize;
        public RECT rcMonitor;
        public RECT rcWork;
        public uint dwFlags;
    }

    [DllImport("user32.dll")]
    private static extern IntPtr MonitorFromPoint(POINT pt, uint dwFlags);

    [DllImport("user32.dll")]
    private static extern IntPtr MonitorFromWindow(IntPtr hwnd, uint dwFlags);

    [DllImport("user32.dll", CharSet = CharSet.Auto)]
    private static extern bool GetMonitorInfo(IntPtr hMonitor, ref MONITORINFO lpmi);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool GetWindowRect(IntPtr hWnd, out RECT lpRect);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool SetWindowPos(
        IntPtr hWnd,
        IntPtr hWndInsertAfter,
        int X,
        int Y,
        int cx,
        int cy,
        uint uFlags);
}