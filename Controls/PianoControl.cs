using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using NotePath.Models;

namespace NotePath.Controls;

public sealed class PianoControl : FrameworkElement
{
    private sealed class KeyVisual
    {
        public int MidiNote;
        public bool IsBlack;
        public Rect Bounds;
    }

    private readonly List<KeyVisual> _keys = new();
    private readonly HashSet<int> _pressedNotes = new();
    private readonly HashSet<int> _highlightedNotes = new();
    private readonly HashSet<int> _targetNotes = new();
    private readonly Dictionary<int, string> _keyboardHints = new();

    private int _startMidi = 48; // C3
    private int _endMidi = 84;   // C6
    private int? _mouseCapturedNote;
    private bool _showNoteLabels = true;
    private bool _showKeyboardHints = true;

    public event Action<int>? NotePressed;
    public event Action<int>? NoteReleased;

    public int StartMidi
    {
        get => _startMidi;
        set
        {
            int clamped = Math.Clamp(value, 24, 72);
            if (_startMidi != clamped)
            {
                _startMidi = clamped;
                RebuildLayout();
                InvalidateVisual();
            }
        }
    }

    public int EndMidi
    {
        get => _endMidi;
        set
        {
            int clamped = Math.Clamp(value, 48, 108);
            if (_endMidi != clamped)
            {
                _endMidi = clamped;
                RebuildLayout();
                InvalidateVisual();
            }
        }
    }

    public bool ShowNoteLabels
    {
        get => _showNoteLabels;
        set
        {
            if (_showNoteLabels != value)
            {
                _showNoteLabels = value;
                InvalidateVisual();
            }
        }
    }

    public bool ShowKeyboardHints
    {
        get => _showKeyboardHints;
        set
        {
            if (_showKeyboardHints != value)
            {
                _showKeyboardHints = value;
                InvalidateVisual();
            }
        }
    }

    public PianoControl()
    {
        Focusable = false;
        Cursor = Cursors.Hand;
        SnapsToDevicePixels = true;
        MinHeight = 148;
    }

    public void SetOctaveRange(int baseOctave, int octaveCount = 3)
    {
        int start = (Math.Clamp(baseOctave, 1, 5) + 1) * 12; // C of baseOctave
        int end = start + Math.Clamp(octaveCount, 2, 4) * 12;
        _startMidi = start;
        _endMidi = Math.Min(108, end);
        RebuildLayout();
        InvalidateVisual();
    }

    public void SetKeyboardHints(IReadOnlyDictionary<int, string> hints)
    {
        _keyboardHints.Clear();
        foreach (var kv in hints)
        {
            _keyboardHints[kv.Key] = kv.Value;
        }
        InvalidateVisual();
    }

    public void SetExternalNoteState(int midiNote, bool isPressed)
    {
        bool changed = isPressed ? _pressedNotes.Add(midiNote) : _pressedNotes.Remove(midiNote);
        if (changed)
        {
            InvalidateVisual();
        }
    }

    public void SetHighlightedNotes(IEnumerable<int>? midiNotes)
    {
        _highlightedNotes.Clear();
        if (midiNotes != null)
        {
            foreach (var n in midiNotes) _highlightedNotes.Add(n);
        }
        InvalidateVisual();
    }

    public void SetTargetNotes(IEnumerable<int>? midiNotes)
    {
        _targetNotes.Clear();
        if (midiNotes != null)
        {
            foreach (var n in midiNotes) _targetNotes.Add(n);
        }
        InvalidateVisual();
    }

    public void ClearAllHighlights()
    {
        _highlightedNotes.Clear();
        _targetNotes.Clear();
        InvalidateVisual();
    }

    public void ReleaseAllNotes()
    {
        if (_pressedNotes.Count == 0 && _mouseCapturedNote == null) return;
        foreach (var note in _pressedNotes.ToList())
        {
            NoteReleased?.Invoke(note);
        }
        _pressedNotes.Clear();
        _mouseCapturedNote = null;
        InvalidateVisual();
    }

    protected override void OnRenderSizeChanged(SizeChangedInfo sizeInfo)
    {
        base.OnRenderSizeChanged(sizeInfo);
        RebuildLayout();
        InvalidateVisual();
    }

    private void RebuildLayout()
    {
        _keys.Clear();
        double width = ActualWidth;
        double height = ActualHeight;
        if (width <= 10 || height <= 10 || _endMidi <= _startMidi) return;

        int whiteCount = 0;
        for (int n = _startMidi; n <= _endMidi; n++)
        {
            if (!MusicTheory.IsBlackKey(n)) whiteCount++;
        }
        if (whiteCount == 0) return;

        double whiteW = width / whiteCount;
        double blackW = whiteW * 0.62;
        double blackH = height * 0.61;

        var whiteKeys = new List<KeyVisual>(whiteCount);
        var blackKeys = new List<KeyVisual>();

        int whiteIdx = 0;
        for (int n = _startMidi; n <= _endMidi; n++)
        {
            if (!MusicTheory.IsBlackKey(n))
            {
                whiteKeys.Add(new KeyVisual
                {
                    MidiNote = n,
                    IsBlack = false,
                    Bounds = new Rect(whiteIdx * whiteW, 0, whiteW, height)
                });
                whiteIdx++;
            }
            else
            {
                double x = whiteIdx * whiteW - blackW * 0.5;
                blackKeys.Add(new KeyVisual
                {
                    MidiNote = n,
                    IsBlack = true,
                    Bounds = new Rect(x, 0, blackW, blackH)
                });
            }
        }

        _keys.AddRange(whiteKeys);
        _keys.AddRange(blackKeys);
    }

    protected override void OnRender(DrawingContext dc)
    {
        base.OnRender(dc);
        if (_keys.Count == 0) RebuildLayout();
        if (_keys.Count == 0) return;

        var dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;
        var typeface = new Typeface(new FontFamily("Segoe UI"), FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal);
        var hintTypeface = new Typeface(new FontFamily("Segoe UI"), FontStyles.Normal, FontWeights.Bold, FontStretches.Normal);

        // Фон корпуса
        dc.DrawRoundedRectangle(
            new SolidColorBrush(Color.FromRgb(18, 20, 26)),
            new Pen(new SolidColorBrush(Color.FromRgb(42, 46, 58)), 1),
            new Rect(0, 0, ActualWidth, ActualHeight),
            8, 8);

        var whiteBorderPen = new Pen(new SolidColorBrush(Color.FromRgb(30, 34, 44)), 1.0);
        var blackBorderPen = new Pen(new SolidColorBrush(Color.FromRgb(10, 12, 16)), 1.0);

        // 1. Белые клавиши
        foreach (var k in _keys)
        {
            if (k.IsBlack) continue;

            bool isPressed = _pressedNotes.Contains(k.MidiNote);
            bool isTarget = _targetNotes.Contains(k.MidiNote);
            bool isHighlight = _highlightedNotes.Contains(k.MidiNote);

            Brush fill;
            if (isPressed)
                fill = new SolidColorBrush(Color.FromRgb(129, 140, 248)); // Indigo-400
            else if (isTarget)
                fill = new SolidColorBrush(Color.FromRgb(199, 210, 254)); // Indigo-200
            else if (isHighlight)
                fill = new SolidColorBrush(Color.FromRgb(167, 243, 208)); // Emerald-200
            else
                fill = new SolidColorBrush(Color.FromRgb(238, 241, 246));

            var rect = new Rect(k.Bounds.X + 0.5, k.Bounds.Y + 1, Math.Max(2, k.Bounds.Width - 1), Math.Max(4, k.Bounds.Height - 2));
            dc.DrawRoundedRectangle(fill, whiteBorderPen, rect, 3, 3);

            // Индикатор целевой/выделенной ноты
            if (isTarget || isHighlight)
            {
                var dotBrush = isTarget
                    ? new SolidColorBrush(Color.FromRgb(79, 70, 229))
                    : new SolidColorBrush(Color.FromRgb(16, 185, 129));
                dc.DrawEllipse(dotBrush, null, new Point(rect.X + rect.Width / 2, rect.Bottom - 34), 4, 4);
            }

            if (_showNoteLabels && rect.Width >= 18)
            {
                string label = MusicTheory.MidiToName(k.MidiNote, includeOctave: k.MidiNote % 12 == 0);
                var labelBrush = isPressed
                    ? Brushes.White
                    : new SolidColorBrush(Color.FromRgb(55, 65, 81));
                var ft = new FormattedText(label, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, typeface, 10.5, labelBrush, dpi);
                dc.DrawText(ft, new Point(rect.X + (rect.Width - ft.Width) / 2, rect.Bottom - 18));
            }

            if (_showKeyboardHints && _keyboardHints.TryGetValue(k.MidiNote, out string? hint) && rect.Width >= 20)
            {
                var ft = new FormattedText(
                    hint,
                    CultureInfo.InvariantCulture,
                    FlowDirection.LeftToRight,
                    hintTypeface,
                    9.5,
                    new SolidColorBrush(Color.FromRgb(100, 116, 139)),
                    dpi);
                dc.DrawText(ft, new Point(rect.X + (rect.Width - ft.Width) / 2, rect.Bottom - 52));
            }
        }

        // 2. Чёрные клавиши поверх белых
        foreach (var k in _keys)
        {
            if (!k.IsBlack) continue;

            bool isPressed = _pressedNotes.Contains(k.MidiNote);
            bool isTarget = _targetNotes.Contains(k.MidiNote);
            bool isHighlight = _highlightedNotes.Contains(k.MidiNote);

            Brush fill;
            if (isPressed)
                fill = new SolidColorBrush(Color.FromRgb(99, 102, 241));
            else if (isTarget)
                fill = new SolidColorBrush(Color.FromRgb(67, 56, 202));
            else if (isHighlight)
                fill = new SolidColorBrush(Color.FromRgb(5, 150, 105));
            else
                fill = new SolidColorBrush(Color.FromRgb(28, 31, 40));

            var rect = new Rect(k.Bounds.X, k.Bounds.Y + 1, k.Bounds.Width, k.Bounds.Height);
            dc.DrawRoundedRectangle(fill, blackBorderPen, rect, 3, 3);

            if (_showKeyboardHints && _keyboardHints.TryGetValue(k.MidiNote, out string? hint) && rect.Width >= 14)
            {
                var ft = new FormattedText(
                    hint,
                    CultureInfo.InvariantCulture,
                    FlowDirection.LeftToRight,
                    hintTypeface,
                    9,
                    new SolidColorBrush(Color.FromRgb(203, 213, 225)),
                    dpi);
                dc.DrawText(ft, new Point(rect.X + (rect.Width - ft.Width) / 2, rect.Bottom - 18));
            }
        }
    }

    private int? HitTestNote(Point pt)
    {
        // Сначала проверяем чёрные клавиши (они сверху)
        for (int i = _keys.Count - 1; i >= 0; i--)
        {
            var k = _keys[i];
            if (k.IsBlack && k.Bounds.Contains(pt)) return k.MidiNote;
        }
        for (int i = 0; i < _keys.Count; i++)
        {
            var k = _keys[i];
            if (!k.IsBlack && k.Bounds.Contains(pt)) return k.MidiNote;
        }
        return null;
    }

    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonDown(e);
        CaptureMouse();
        int? note = HitTestNote(e.GetPosition(this));
        if (note.HasValue)
        {
            _mouseCapturedNote = note.Value;
            if (_pressedNotes.Add(note.Value))
            {
                InvalidateVisual();
                NotePressed?.Invoke(note.Value);
            }
        }
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (!IsMouseCaptured || e.LeftButton != MouseButtonState.Pressed) return;

        int? note = HitTestNote(e.GetPosition(this));
        if (note != _mouseCapturedNote)
        {
            if (_mouseCapturedNote.HasValue)
            {
                int prev = _mouseCapturedNote.Value;
                _pressedNotes.Remove(prev);
                NoteReleased?.Invoke(prev);
            }

            _mouseCapturedNote = note;
            if (note.HasValue)
            {
                _pressedNotes.Add(note.Value);
                NotePressed?.Invoke(note.Value);
            }

            InvalidateVisual();
        }
    }

    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonUp(e);
        ReleaseMouseKey();
        if (IsMouseCaptured) ReleaseMouseCapture();
    }

    protected override void OnLostMouseCapture(MouseEventArgs e)
    {
        base.OnLostMouseCapture(e);
        ReleaseMouseKey();
    }

    private void ReleaseMouseKey()
    {
        if (_mouseCapturedNote.HasValue)
        {
            int prev = _mouseCapturedNote.Value;
            _mouseCapturedNote = null;
            if (_pressedNotes.Remove(prev))
            {
                InvalidateVisual();
                NoteReleased?.Invoke(prev);
            }
        }
    }
}