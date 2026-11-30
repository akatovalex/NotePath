using System;
using System.Collections.Generic;
using System.Globalization;
using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;

namespace NotePath.Controls;

public sealed class SongQteTrackControl : FrameworkElement
{
    public sealed class QteVisualItem
    {
        public IReadOnlyList<int> MidiNotes { get; init; } = Array.Empty<int>();
        public string NoteLabel { get; init; } = string.Empty;
        public string SubNotesLabel { get; init; } = string.Empty;
        public string Lyric { get; init; } = string.Empty;
        public string KeyHint { get; init; } = string.Empty;
        public int TargetCount { get; init; } = 1;
        public bool HasPauseAfter { get; init; }
    }

    private const double CardWidth = 96.0;
    private const double CardSpacing = 108.0;
    private const double HitZoneCenterX = 142.0;

    private readonly List<QteVisualItem> _items = new();
    private readonly DispatcherTimer _animTimer = new();

    private int _currentIndex;
    private int _currentMatchedCount;
    private bool _showKeyHints = true;
    private double _slideOffsetPx;
    private double _flashIntensity;
    private bool _lastFlashWasHit = true;

    public bool ShowKeyHints
    {
        get => _showKeyHints;
        set
        {
            if (_showKeyHints != value)
            {
                _showKeyHints = value;
                InvalidateVisual();
            }
        }
    }

    public SongQteTrackControl()
    {
        Focusable = false;
        SnapsToDevicePixels = true;
        Height = 104;

        _animTimer.Interval = TimeSpan.FromMilliseconds(16);
        _animTimer.Tick += OnAnimationTick;
    }

    public void SetSequence(IEnumerable<QteVisualItem> items, int currentIndex = 0)
    {
        _items.Clear();
        _items.AddRange(items);
        _currentIndex = Math.Clamp(currentIndex, 0, _items.Count);
        _currentMatchedCount = 0;
        _slideOffsetPx = 0.0;
        _flashIntensity = 0.0;
        _animTimer.Stop();
        InvalidateVisual();
    }

    public void UpdatePartialProgress(int matchedCount)
    {
        _currentMatchedCount = Math.Max(0, matchedCount);
        _lastFlashWasHit = true;
        _flashIntensity = 0.55;
        if (!_animTimer.IsEnabled) _animTimer.Start();
        InvalidateVisual();
    }

    public void AdvanceWithHit(int newIndex)
    {
        _currentIndex = Math.Clamp(newIndex, 0, _items.Count);
        _currentMatchedCount = 0;
        _slideOffsetPx = CardSpacing;
        _lastFlashWasHit = true;
        _flashIntensity = 1.0;
        if (!_animTimer.IsEnabled) _animTimer.Start();
        InvalidateVisual();
    }

    public void TriggerMissFlash()
    {
        _lastFlashWasHit = false;
        _flashIntensity = 1.0;
        if (!_animTimer.IsEnabled) _animTimer.Start();
        InvalidateVisual();
    }

    private void OnAnimationTick(object? sender, EventArgs e)
    {
        bool active = false;

        if (_slideOffsetPx > 0.4)
        {
            _slideOffsetPx *= 0.68;
            if (_slideOffsetPx < 0.4) _slideOffsetPx = 0.0;
            active = true;
        }

        if (_flashIntensity > 0.02)
        {
            _flashIntensity *= 0.82;
            if (_flashIntensity < 0.02) _flashIntensity = 0.0;
            active = true;
        }

        if (!active)
        {
            _animTimer.Stop();
        }

        InvalidateVisual();
    }

    protected override void OnRender(DrawingContext dc)
    {
        base.OnRender(dc);
        double w = ActualWidth;
        double h = ActualHeight;
        if (w < 160 || h < 60) return;

        var dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;
        var font = new Typeface(new FontFamily("Segoe UI"), FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal);
        var boldFont = new Typeface(new FontFamily("Segoe UI"), FontStyles.Normal, FontWeights.Bold, FontStretches.Normal);

        dc.DrawRoundedRectangle(
            new SolidColorBrush(Color.FromRgb(16, 19, 27)),
            new Pen(new SolidColorBrush(Color.FromRgb(38, 44, 61)), 1),
            new Rect(0, 0, w, h),
            8, 8);

        dc.DrawLine(
            new Pen(new SolidColorBrush(Color.FromRgb(32, 38, 54)), 1.5),
            new Point(14, h * 0.5),
            new Point(w - 14, h * 0.5));

        Color zoneColor = _flashIntensity > 0.01
            ? (_lastFlashWasHit ? Color.FromRgb(16, 185, 129) : Color.FromRgb(239, 68, 68))
            : Color.FromRgb(99, 102, 241);

        byte zoneAlpha = (byte)(24 + _flashIntensity * 55);
        byte borderAlpha = (byte)(130 + _flashIntensity * 125);

        var hitZoneRect = new Rect(HitZoneCenterX - CardWidth * 0.5 - 4, 5, CardWidth + 8, h - 10);
        dc.DrawRoundedRectangle(
            new SolidColorBrush(Color.FromArgb(zoneAlpha, zoneColor.R, zoneColor.G, zoneColor.B)),
            new Pen(new SolidColorBrush(Color.FromArgb(borderAlpha, zoneColor.R, zoneColor.G, zoneColor.B)), 1.8),
            hitZoneRect,
            8, 8);

        var qteLabel = new FormattedText("ИГРАЙ", CultureInfo.InvariantCulture, FlowDirection.LeftToRight, boldFont, 8.5,
            new SolidColorBrush(Color.FromRgb(165, 180, 252)), dpi);
        dc.DrawText(qteLabel, new Point(HitZoneCenterX - qteLabel.Width * 0.5, 7));

        if (_items.Count == 0) return;

        int minIdx = Math.Max(0, _currentIndex - 1);
        int maxIdx = Math.Min(_items.Count - 1, _currentIndex + (int)Math.Ceiling((w - HitZoneCenterX) / CardSpacing) + 1);
        var pausePen = new Pen(new SolidColorBrush(Color.FromArgb(140, 245, 158, 11)), 1.4)
        {
            DashStyle = DashStyles.Dash
        };

        for (int i = minIdx; i <= maxIdx; i++)
        {
            double deltaSteps = i - _currentIndex;
            double cx = HitZoneCenterX + deltaSteps * CardSpacing + _slideOffsetPx;
            if (cx < -CardWidth || cx > w + CardWidth) continue;

            bool isPast = i < _currentIndex;
            bool isCurrent = i == _currentIndex;
            double opacity = isPast ? 0.32 : 1.0;

            var item = _items[i];
            bool isMulti = item.TargetCount > 1;
            double cardH = _showKeyHints ? 76.0 : 60.0;
            double cardTop = (h - cardH) * 0.5 + 4.0;
            var cardRect = new Rect(cx - CardWidth * 0.5, cardTop, CardWidth, cardH);

            Brush cardBg = isCurrent
                ? new SolidColorBrush(Color.FromArgb((byte)(255 * opacity), 37, 43, 66))
                : new SolidColorBrush(Color.FromArgb((byte)(255 * opacity), 24, 28, 39));

            Pen cardBorder = isCurrent
                ? new Pen(new SolidColorBrush(isMulti ? Color.FromRgb(245, 158, 11) : Color.FromRgb(129, 140, 248)), 1.6)
                : new Pen(new SolidColorBrush(Color.FromArgb((byte)(255 * opacity), 46, 54, 74)), 1.0);

            dc.DrawRoundedRectangle(cardBg, cardBorder, cardRect, 6, 6);

            if (item.HasPauseAfter)
            {
                double pauseX = cx + CardSpacing * 0.5;
                dc.DrawLine(pausePen, new Point(pauseX, cardTop + 4), new Point(pauseX, cardRect.Bottom - 4));
            }

            // Верхняя строка: слог + индикатор прогресса многоклавишного аккорда (например, 2/5)
            string topText = item.Lyric;
            if (isMulti)
            {
                string countTag = isCurrent ? $"{_currentMatchedCount}/{item.TargetCount}" : $"{item.TargetCount} нот";
                topText = string.IsNullOrEmpty(topText) ? countTag : $"{topText} ({countTag})";
            }

            if (!string.IsNullOrEmpty(topText))
            {
                var lyricBrush = new SolidColorBrush(Color.FromArgb((byte)(255 * opacity), 148, 163, 184));
                var ftLyric = new FormattedText(topText, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, font, 9.5, lyricBrush, dpi);
                ftLyric.MaxTextWidth = CardWidth - 8;
                ftLyric.Trimming = TextTrimming.CharacterEllipsis;
                dc.DrawText(ftLyric, new Point(cx - ftLyric.Width * 0.5, cardTop + 3));
            }

            // Основная метка (название ноты или аккорда)
            var noteBrush = isCurrent
                ? Brushes.White
                : new SolidColorBrush(Color.FromArgb((byte)(255 * opacity), 226, 232, 240));
            double mainFontSize = item.NoteLabel.Length > 6 ? 11.5 : 13.5;
            var ftNote = new FormattedText(item.NoteLabel, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, boldFont, mainFontSize, noteBrush, dpi);
            ftNote.MaxTextWidth = CardWidth - 6;
            ftNote.Trimming = TextTrimming.CharacterEllipsis;
            double noteY = string.IsNullOrEmpty(topText) ? cardTop + 7 : cardTop + 16;
            dc.DrawText(ftNote, new Point(cx - ftNote.Width * 0.5, noteY));

            // Состав нот аккорда (для шагов из 2..6 нот)
            if (isMulti && !string.IsNullOrEmpty(item.SubNotesLabel))
            {
                var subBrush = new SolidColorBrush(Color.FromArgb((byte)(255 * opacity), 165, 180, 252));
                var ftSub = new FormattedText(item.SubNotesLabel, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, font, 8.8, subBrush, dpi);
                ftSub.MaxTextWidth = CardWidth - 6;
                ftSub.Trimming = TextTrimming.CharacterEllipsis;
                dc.DrawText(ftSub, new Point(cx - ftSub.Width * 0.5, noteY + 16));
            }

            // Бейдж подсказки клавиш ПК
            if (_showKeyHints && !string.IsNullOrEmpty(item.KeyHint))
            {
                double hintFontSize = item.KeyHint.Length > 10 ? 8.8 : 9.8;
                var ftKey = new FormattedText(item.KeyHint, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, boldFont, hintFontSize,
                    new SolidColorBrush(Color.FromArgb((byte)(255 * opacity), 253, 224, 71)), dpi);
                ftKey.MaxTextWidth = CardWidth - 10;
                ftKey.Trimming = TextTrimming.CharacterEllipsis;

                double pillW = Math.Min(CardWidth - 6, Math.Max(28, ftKey.Width + 10));
                double pillH = 17.0;
                double pillY = cardRect.Bottom - pillH - 4.0;

                dc.DrawRoundedRectangle(
                    new SolidColorBrush(Color.FromArgb((byte)(230 * opacity), 15, 18, 26)),
                    new Pen(new SolidColorBrush(Color.FromArgb((byte)(160 * opacity), 245, 158, 11)), 0.9),
                    new Rect(cx - pillW * 0.5, pillY, pillW, pillH),
                    4, 4);

                dc.DrawText(ftKey, new Point(cx - ftKey.Width * 0.5, pillY + (pillH - ftKey.Height) * 0.5));
            }
        }
    }
}