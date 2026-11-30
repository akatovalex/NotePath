using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using NotePath.Models;

namespace NotePath.Controls;

public sealed class GuitarFretboardControl : FrameworkElement
{
    private const int StringCount = 6;
    private const int FretCount = 12;
    private const double LeftMargin = 54.0;
    private const double RightMargin = 16.0;
    private const double TopMargin = 24.0;
    private const double BottomMargin = 26.0;

    private readonly HashSet<(int StringIdx, int Fret)> _selectedPositions = new();
    private readonly HashSet<(int StringIdx, int Fret)> _highlightedPositions = new();
    private readonly HashSet<(int StringIdx, int Fret)> _openActivePositions = new();
    private readonly HashSet<(int StringIdx, int Fret)> _dragVisitedPositions = new();
    private readonly HashSet<int> _mutedStrings = new();
    private readonly HashSet<int> _flashingStrings = new();
    private readonly DispatcherTimer _flashTimer = new();

    private (int StringIdx, int Fret)? _lastClicked;
    private (int StringIdx, int Fret)? _lastSlidPosition;
    private bool _isExerciseSelectMode;
    private bool _showKeyboardZone;
    private int _baseFret;

    public event Action<GuitarPosition>? PositionClicked;

    public bool IsExerciseSelectMode
    {
        get => _isExerciseSelectMode;
        set
        {
            if (_isExerciseSelectMode != value)
            {
                _isExerciseSelectMode = value;
                InvalidateVisual();
            }
        }
    }

    public bool ShowKeyboardZone
    {
        get => _showKeyboardZone;
        set
        {
            if (_showKeyboardZone != value)
            {
                _showKeyboardZone = value;
                InvalidateVisual();
            }
        }
    }

    public int BaseFret
    {
        get => _baseFret;
        set
        {
            int clamped = Math.Clamp(value, 0, 8);
            if (_baseFret != clamped)
            {
                _baseFret = clamped;
                InvalidateVisual();
            }
        }
    }

    public IReadOnlyCollection<GuitarPosition> SelectedPositions =>
        _selectedPositions.Select(p => new GuitarPosition(p.StringIdx, p.Fret)).ToList();

    public GuitarPosition? LastClickedPosition =>
        _lastClicked.HasValue ? new GuitarPosition(_lastClicked.Value.StringIdx, _lastClicked.Value.Fret) : null;

    public GuitarFretboardControl()
    {
        Focusable = false;
        Cursor = Cursors.Hand;
        SnapsToDevicePixels = true;
        MinHeight = 195;

        _flashTimer.Interval = TimeSpan.FromMilliseconds(140);
        _flashTimer.Tick += (_, _) =>
        {
            _flashingStrings.Clear();
            _flashTimer.Stop();
            InvalidateVisual();
        };
    }

    public void FlashString(int stringIndex)
    {
        if (stringIndex is < 0 or >= StringCount) return;
        _flashingStrings.Add(stringIndex);
        _flashTimer.Stop();
        _flashTimer.Start();
        InvalidateVisual();
    }

    public void SetHighlightedShape(IEnumerable<GuitarPosition>? positions, IEnumerable<int>? mutedStrings = null)
    {
        _highlightedPositions.Clear();
        _openActivePositions.Clear();
        _mutedStrings.Clear();

        if (positions != null)
        {
            foreach (var p in positions)
            {
                if (p.StringIndex is >= 0 and < StringCount && p.Fret is >= 0 and <= FretCount)
                {
                    _highlightedPositions.Add((p.StringIndex, p.Fret));
                }
            }
        }

        if (mutedStrings != null)
        {
            foreach (var s in mutedStrings)
            {
                if (s is >= 0 and < StringCount) _mutedStrings.Add(s);
            }
        }

        InvalidateVisual();
    }

    /// <summary>
    /// Отображает текущее ручное зажатие с клавиатуры: зажатые лады (индиго) и активные открытые струны (изумрудные).
    /// </summary>
    public void SetManualGripState(IEnumerable<(int StringIndex, int Fret, bool IsPressed)> activeStrings)
    {
        _highlightedPositions.Clear();
        _openActivePositions.Clear();
        _mutedStrings.Clear();
        _lastClicked = null;

        foreach (var (s, f, isPressed) in activeStrings)
        {
            if (s is < 0 or >= StringCount || f is < 0 or > FretCount) continue;
            if (isPressed)
                _highlightedPositions.Add((s, f));
            else
                _openActivePositions.Add((s, f));
        }

        InvalidateVisual();
    }

    public void ClearSelection()
    {
        _selectedPositions.Clear();
        _lastClicked = null;
        InvalidateVisual();
    }

    public void ClearAll()
    {
        _selectedPositions.Clear();
        _highlightedPositions.Clear();
        _openActivePositions.Clear();
        _mutedStrings.Clear();
        _lastClicked = null;
        InvalidateVisual();
    }

    private double GetStringY(int stringIndex, double boardHeight)
    {
        int visualRow = (StringCount - 1) - stringIndex;
        double step = boardHeight / (StringCount - 1);
        return TopMargin + visualRow * step;
    }

    private double GetFretX(int fret, double boardWidth)
    {
        double fretW = boardWidth / FretCount;
        return LeftMargin + fret * fretW;
    }

    protected override void OnRender(DrawingContext dc)
    {
        base.OnRender(dc);
        double w = ActualWidth;
        double h = ActualHeight;
        if (w < 120 || h < 80) return;

        double boardW = w - LeftMargin - RightMargin;
        double boardH = h - TopMargin - BottomMargin;
        double fretW = boardW / FretCount;

        var dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;
        var font = new Typeface(new FontFamily("Segoe UI"), FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal);
        var boldFont = new Typeface(new FontFamily("Segoe UI"), FontStyles.Normal, FontWeights.Bold, FontStretches.Normal);

        dc.DrawRoundedRectangle(
            new SolidColorBrush(Color.FromRgb(22, 24, 31)),
            new Pen(new SolidColorBrush(Color.FromRgb(44, 49, 62)), 1),
            new Rect(0, 0, w, h),
            8, 8);

        dc.DrawRoundedRectangle(
            new SolidColorBrush(Color.FromRgb(30, 27, 32)),
            null,
            new Rect(LeftMargin, TopMargin - 8, boardW, boardH + 16),
            4, 4);

        // Подсветка активной 4-ладовой зоны клавиатуры (BaseFret + 1 .. BaseFret + 4)
        if (_showKeyboardZone)
        {
            double zoneLeft = LeftMargin + _baseFret * fretW;
            double zoneWidth = Math.Min(4 * fretW, LeftMargin + boardW - zoneLeft);
            dc.DrawRoundedRectangle(
                new SolidColorBrush(Color.FromArgb(24, 99, 102, 241)),
                new Pen(new SolidColorBrush(Color.FromArgb(95, 129, 140, 248)), 1.2),
                new Rect(zoneLeft + 1, TopMargin - 7, Math.Max(4, zoneWidth - 2), boardH + 14),
                4, 4);
        }

        var inlayBrush = new SolidColorBrush(Color.FromRgb(64, 68, 82));
        int[] singleDots = { 3, 5, 7, 9 };
        foreach (int f in singleDots)
        {
            double cx = LeftMargin + (f - 0.5) * fretW;
            double cy = TopMargin + boardH * 0.5;
            dc.DrawEllipse(inlayBrush, null, new Point(cx, cy), 4.5, 4.5);
        }

        double x12 = LeftMargin + 11.5 * fretW;
        dc.DrawEllipse(inlayBrush, null, new Point(x12, TopMargin + boardH * 0.30), 4.5, 4.5);
        dc.DrawEllipse(inlayBrush, null, new Point(x12, TopMargin + boardH * 0.70), 4.5, 4.5);

        var fretPen = new Pen(new SolidColorBrush(Color.FromRgb(92, 98, 114)), 1.3);
        var nutPen = new Pen(new SolidColorBrush(Color.FromRgb(226, 232, 240)), 3.5);
        for (int f = 0; f <= FretCount; f++)
        {
            double x = GetFretX(f, boardW);
            dc.DrawLine(f == 0 ? nutPen : fretPen, new Point(x, TopMargin - 8), new Point(x, TopMargin + boardH + 8));

            if (f > 0)
            {
                bool inZone = _showKeyboardZone && f >= _baseFret + 1 && f <= _baseFret + 4;
                var numBrush = inZone
                    ? new SolidColorBrush(Color.FromRgb(165, 180, 252))
                    : (f is 3 or 5 or 7 or 9 or 12)
                        ? new SolidColorBrush(Color.FromRgb(180, 188, 204))
                        : new SolidColorBrush(Color.FromRgb(105, 112, 128));
                var ft = new FormattedText(f.ToString(CultureInfo.InvariantCulture), CultureInfo.InvariantCulture, FlowDirection.LeftToRight, font, 10, numBrush, dpi);
                dc.DrawText(ft, new Point(x - fretW * 0.5 - ft.Width * 0.5, TopMargin + boardH + 10));
            }
        }

        // Отрисовка струн
        for (int s = 0; s < StringCount; s++)
        {
            double y = GetStringY(s, boardH);
            bool isFlashing = _flashingStrings.Contains(s);
            double thickness = (2.6 - s * 0.32) + (isFlashing ? 1.1 : 0.0);
            var stringColor = isFlashing
                ? Color.FromRgb(251, 191, 36)
                : s < 3
                    ? Color.FromRgb(178, 152, 116)
                    : Color.FromRgb(198, 206, 220);
            dc.DrawLine(new Pen(new SolidColorBrush(stringColor), thickness), new Point(LeftMargin, y), new Point(LeftMargin + boardW, y));

            string name = MusicTheory.GuitarStringNames[s];
            var ft = new FormattedText(name, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, font, 10.5, new SolidColorBrush(Color.FromRgb(148, 163, 184)), dpi);
            dc.DrawText(ft, new Point(8, y - ft.Height * 0.5));

            if (_mutedStrings.Contains(s))
            {
                double cx = LeftMargin - 14;
                var xPen = new Pen(new SolidColorBrush(Color.FromRgb(239, 68, 68)), 1.8);
                dc.DrawLine(xPen, new Point(cx - 4, y - 4), new Point(cx + 4, y + 4));
                dc.DrawLine(xPen, new Point(cx + 4, y - 4), new Point(cx - 4, y + 4));
            }
        }

        // Подсказки клавиш сетки 6x4 (1..6 / Q..Y / A..H / Z..N) в активной зоне
        if (_showKeyboardZone)
        {
            var hintBrush = new SolidColorBrush(Color.FromArgb(145, 165, 180, 252));
            for (int s = 0; s < StringCount; s++)
            {
                double y = GetStringY(s, boardH);
                for (int r = 0; r < 4; r++)
                {
                    int fret = _baseFret + r + 1;
                    if (fret > FretCount) continue;
                    if (_highlightedPositions.Contains((s, fret)) || _openActivePositions.Contains((s, fret))) continue;

                    double x = LeftMargin + (fret - 0.5) * fretW;
                    string keyLabel = MusicTheory.GuitarKeyboardGridLabels[s, r];
                    var ft = new FormattedText(keyLabel, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, font, 9, hintBrush, dpi);
                    dc.DrawText(ft, new Point(x - ft.Width * 0.5, y - ft.Height * 0.5));
                }
            }
        }

        // Открытые активные струны в ручном режиме (изумрудные кружки)
        foreach (var (s, f) in _openActivePositions)
        {
            if (_highlightedPositions.Contains((s, f))) continue;
            DrawMarker(dc, s, f, boardW, boardH, fretW, Color.FromRgb(16, 185, 129), boldFont, dpi);
        }

        // Зажатые лады / точки аккорда (индиго)
        foreach (var (s, f) in _highlightedPositions)
        {
            if (_selectedPositions.Contains((s, f))) continue;
            DrawMarker(dc, s, f, boardW, boardH, fretW, Color.FromRgb(99, 102, 241), boldFont, dpi);
        }

        foreach (var (s, f) in _selectedPositions)
        {
            DrawMarker(dc, s, f, boardW, boardH, fretW, Color.FromRgb(99, 102, 241), boldFont, dpi);
        }

        if (!_isExerciseSelectMode && _lastClicked.HasValue &&
            !_selectedPositions.Contains(_lastClicked.Value) &&
            !_highlightedPositions.Contains(_lastClicked.Value) &&
            !_openActivePositions.Contains(_lastClicked.Value))
        {
            var (s, f) = _lastClicked.Value;
            DrawMarker(dc, s, f, boardW, boardH, fretW, Color.FromRgb(249, 115, 22), boldFont, dpi);
        }
    }

    private void DrawMarker(
        DrawingContext dc,
        int stringIdx,
        int fret,
        double boardW,
        double boardH,
        double fretW,
        Color color,
        Typeface font,
        double dpi)
    {
        double y = GetStringY(stringIdx, boardH);
        double x = fret == 0 ? LeftMargin - 14 : LeftMargin + (fret - 0.5) * fretW;

        int midi = MusicTheory.GuitarOpenStrings[stringIdx] + fret;
        string noteName = MusicTheory.MidiToName(midi, includeOctave: false);

        dc.DrawEllipse(
            new SolidColorBrush(color),
            new Pen(new SolidColorBrush(Color.FromRgb(244, 246, 250)), 1.5),
            new Point(x, y),
            10.5, 10.5);

        var ft = new FormattedText(noteName, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, font, 9.5, Brushes.White, dpi);
        dc.DrawText(ft, new Point(x - ft.Width * 0.5, y - ft.Height * 0.5));
    }

    private (int StringIdx, int Fret)? HitTestPosition(Point pt)
    {
        double boardW = ActualWidth - LeftMargin - RightMargin;
        double boardH = ActualHeight - TopMargin - BottomMargin;
        if (boardW <= 10 || boardH <= 10) return null;

        int bestString = 0;
        double bestDist = double.MaxValue;
        for (int s = 0; s < StringCount; s++)
        {
            double dist = Math.Abs(pt.Y - GetStringY(s, boardH));
            if (dist < bestDist)
            {
                bestDist = dist;
                bestString = s;
            }
        }
        if (bestDist > 26) return null;

        int fret;
        if (pt.X < LeftMargin)
        {
            fret = 0;
        }
        else
        {
            double fretW = boardW / FretCount;
            fret = (int)Math.Floor((pt.X - LeftMargin) / fretW) + 1;
            fret = Math.Clamp(fret, 1, FretCount);
        }

        return (bestString, fret);
    }

    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonDown(e);
        CaptureMouse();
        _dragVisitedPositions.Clear();

        var hit = HitTestPosition(e.GetPosition(this));
        if (!hit.HasValue) return;

        var key = hit.Value;
        _lastSlidPosition = key;
        _dragVisitedPositions.Add(key);

        if (_isExerciseSelectMode)
        {
            if (!_selectedPositions.Add(key))
            {
                _selectedPositions.Remove(key);
            }
        }
        else
        {
            _lastClicked = key;
            FlashString(key.StringIdx);
        }

        InvalidateVisual();
        PositionClicked?.Invoke(new GuitarPosition(key.StringIdx, key.Fret));
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (!IsMouseCaptured || e.LeftButton != MouseButtonState.Pressed) return;

        var hit = HitTestPosition(e.GetPosition(this));
        if (!hit.HasValue || hit.Value == _lastSlidPosition) return;

        var key = hit.Value;
        _lastSlidPosition = key;

        if (_isExerciseSelectMode)
        {
            if (_dragVisitedPositions.Add(key))
            {
                _selectedPositions.Add(key);
                InvalidateVisual();
                PositionClicked?.Invoke(new GuitarPosition(key.StringIdx, key.Fret));
            }
        }
        else
        {
            _lastClicked = key;
            FlashString(key.StringIdx);
            InvalidateVisual();
            PositionClicked?.Invoke(new GuitarPosition(key.StringIdx, key.Fret));
        }
    }

    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonUp(e);
        _lastSlidPosition = null;
        _dragVisitedPositions.Clear();
        if (IsMouseCaptured) ReleaseMouseCapture();
    }

    protected override void OnLostMouseCapture(MouseEventArgs e)
    {
        base.OnLostMouseCapture(e);
        _lastSlidPosition = null;
        _dragVisitedPositions.Clear();
    }
}