using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Media;
using NotePath.Models;

namespace NotePath.Controls;

public sealed class TrebleStaffControl : FrameworkElement
{
    private readonly List<int> _activeNotes = new();
    private string _caption = "Сыграйте ноту или аккорд — она появится на нотном стане";

    // Диатонические ступени внутри октавы (C=0, D=1, E=2, F=3, G=4, A=5, B=6) и признак диеза
    private static readonly (int DiatonicStep, bool IsSharp)[] PitchClassMap =
    {
        (0, false), // C
        (0, true),  // C#
        (1, false), // D
        (1, true),  // D#
        (2, false), // E
        (3, false), // F
        (3, true),  // F#
        (4, false), // G
        (4, true),  // G#
        (5, false), // A
        (5, true),  // A#
        (6, false)  // B
    };

    public TrebleStaffControl()
    {
        Focusable = false;
        SnapsToDevicePixels = true;
        Height = 104;
    }

    public void SetNotes(IEnumerable<int> midiNotes, string? customCaption = null)
    {
        _activeNotes.Clear();
        var sorted = midiNotes.Distinct().OrderBy(n => n).Take(8).ToList();
        _activeNotes.AddRange(sorted);

        if (!string.IsNullOrWhiteSpace(customCaption))
        {
            _caption = customCaption;
        }
        else if (_activeNotes.Count > 0)
        {
            _caption = string.Join("  •  ", _activeNotes.Select(n => $"{MusicTheory.MidiToName(n)} ({MusicTheory.MidiToRuName(n)})"));
        }

        InvalidateVisual();
    }

    protected override void OnRender(DrawingContext dc)
    {
        base.OnRender(dc);
        double w = ActualWidth;
        double h = ActualHeight;
        if (w < 200 || h < 70) return;

        var dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;
        var font = new Typeface(new FontFamily("Segoe UI"), FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal);
        var boldFont = new Typeface(new FontFamily("Segoe UI"), FontStyles.Normal, FontWeights.Bold, FontStretches.Normal);

        // Фон карточки нотного стана
        dc.DrawRoundedRectangle(
            new SolidColorBrush(Color.FromRgb(20, 23, 32)),
            new Pen(new SolidColorBrush(Color.FromRgb(38, 44, 61)), 1),
            new Rect(0, 0, w, h),
            8, 8);

        double lineSpacing = 9.0; // Расстояние между соседними линейками
        double halfStep = lineSpacing * 0.5;
        double topLineY = 28.0; // 5-я верхняя линейка (F5)
        double bottomLineY = topLineY + 4 * lineSpacing; // 1-я нижняя линейка (E4)

        double staffLeft = 18.0;
        double staffRight = Math.Min(w - 290.0, 680.0);
        if (staffRight < staffLeft + 240.0) staffRight = w - 20.0;

        // 5 линеек нотного стана
        var linePen = new Pen(new SolidColorBrush(Color.FromRgb(82, 92, 114)), 1.1);
        for (int i = 0; i < 5; i++)
        {
            double y = topLineY + i * lineSpacing;
            dc.DrawLine(linePen, new Point(staffLeft, y), new Point(staffRight, y));
        }

        // Отрисовка векторного скрипичного ключа (ключ Соль, закручен вокруг 2-й линейки снизу G4)
        DrawTrebleClef(dc, staffLeft + 18.0, bottomLineY - lineSpacing, lineSpacing);

        // Определяем необходимость октавного сдвига 8vb для очень низких басовых/гитарных нот
        int octaveShift = 0;
        if (_activeNotes.Count > 0)
        {
            int lowest = _activeNotes[0];
            if (lowest < 48) octaveShift = 24;      // Ниже C3 -> поднимаем на 2 октавы для читаемости
            else if (lowest < 57) octaveShift = 12; // C3..G#3 -> поднимаем на 1 октаву с пометкой 8vb
        }

        if (octaveShift > 0)
        {
            string badge = octaveShift == 24 ? "15mb" : "8vb";
            var ft8 = new FormattedText(badge, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, boldFont, 9.5, new SolidColorBrush(Color.FromRgb(129, 140, 248)), dpi);
            dc.DrawText(ft8, new Point(staffLeft + 12.0, bottomLineY + 8.0));
        }

        // Отрисовка нот на стане
        if (_activeNotes.Count > 0)
        {
            double noteStartX = staffLeft + 68.0;
            double availableW = Math.Max(60.0, staffRight - noteStartX - 24.0);
            double stepX = _activeNotes.Count == 1
                ? 0.0
                : Math.Min(42.0, availableW / Math.Max(1, _activeNotes.Count - 1));

            var noteBrush = new SolidColorBrush(Color.FromRgb(241, 245, 249));
            var rootBrush = new SolidColorBrush(Color.FromRgb(129, 140, 248));
            var ledgerPen = new Pen(new SolidColorBrush(Color.FromRgb(148, 163, 184)), 1.3);
            var stemPen = new Pen(noteBrush, 1.5);

            for (int i = 0; i < _activeNotes.Count; i++)
            {
                int rawMidi = _activeNotes[i];
                int displayMidi = rawMidi + octaveShift;
                int stepFromE4 = GetDiatonicStepFromE4(displayMidi, out bool isSharp);
                stepFromE4 = Math.Clamp(stepFromE4, -4, 12);

                double cx = noteStartX + i * stepX;
                double cy = bottomLineY - stepFromE4 * halfStep;

                // Добавочные линейки снизу (C4 = -2, A3 = -4)
                for (int s = -2; s >= stepFromE4; s -= 2)
                {
                    double ly = bottomLineY - s * halfStep;
                    dc.DrawLine(ledgerPen, new Point(cx - 11, ly), new Point(cx + 11, ly));
                }

                // Добавочные линейки сверху (A5 = 10, C6 = 12)
                for (int s = 10; s <= stepFromE4; s += 2)
                {
                    double ly = bottomLineY - s * halfStep;
                    dc.DrawLine(ledgerPen, new Point(cx - 11, ly), new Point(cx + 11, ly));
                }

                // Знак диеза (#) слева от головки ноты
                if (isSharp)
                {
                    DrawSharpSign(dc, cx - 13.5, cy);
                }

                // Штиль ноты (вверх, если ниже B4 [step 4], вниз — если B4 или выше)
                if (stepFromE4 < 4)
                {
                    dc.DrawLine(stemPen, new Point(cx + 5.2, cy), new Point(cx + 5.2, cy - 24.0));
                }
                else
                {
                    dc.DrawLine(stemPen, new Point(cx - 5.2, cy), new Point(cx - 5.2, cy + 24.0));
                }

                // Головка ноты (слегка наклонённый овал)
                dc.PushTransform(new RotateTransform(-18.0, cx, cy));
                dc.DrawEllipse(i == 0 ? rootBrush : noteBrush, null, new Point(cx, cy), 5.8, 4.1);
                dc.Pop();

                // Подпись ноты под станом
                string shortName = MusicTheory.MidiToName(rawMidi, includeOctave: true);
                var ftNote = new FormattedText(shortName, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, boldFont, 10, new SolidColorBrush(Color.FromRgb(165, 180, 252)), dpi);
                dc.DrawText(ftNote, new Point(cx - ftNote.Width * 0.5, h - 18.0));
            }
        }

        // Правая справочная панель для запоминания нотного стана
        double infoX = staffRight + 22.0;
        if (w - infoX >= 220.0)
        {
            dc.DrawLine(
                new Pen(new SolidColorBrush(Color.FromRgb(38, 44, 61)), 1),
                new Point(infoX - 10.0, 12.0),
                new Point(infoX - 10.0, h - 12.0));

            var titleFt = new FormattedText("СКРИПИЧНЫЙ КЛЮЧ (СОЛЬ)", CultureInfo.InvariantCulture, FlowDirection.LeftToRight, boldFont, 10.5, new SolidColorBrush(Color.FromRgb(129, 140, 248)), dpi);
            dc.DrawText(titleFt, new Point(infoX, 12.0));

            var activeFt = new FormattedText(_caption, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, boldFont, 12, new SolidColorBrush(Color.FromRgb(241, 245, 249)), dpi);
            activeFt.MaxTextWidth = w - infoX - 14.0;
            activeFt.Trimming = TextTrimming.CharacterEllipsis;
            dc.DrawText(activeFt, new Point(infoX, 30.0));

            var linesHintFt = new FormattedText("Линейки (1–5): E4 – G4 – B4 – D5 – F5", CultureInfo.InvariantCulture, FlowDirection.LeftToRight, font, 10.5, new SolidColorBrush(Color.FromRgb(148, 163, 184)), dpi);
            dc.DrawText(linesHintFt, new Point(infoX, 56.0));

            var spacesHintFt = new FormattedText("Промежутки (1–4): F4 – A4 – C5 – E5 (FACE)", CultureInfo.InvariantCulture, FlowDirection.LeftToRight, font, 10.5, new SolidColorBrush(Color.FromRgb(148, 163, 184)), dpi);
            dc.DrawText(spacesHintFt, new Point(infoX, 74.0));
        }
    }

    private static int GetDiatonicStepFromE4(int midiNote, out bool isSharp)
    {
        int pc = ((midiNote % 12) + 12) % 12;
        int octave = (midiNote / 12) - 1;
        var (diatonicInOctave, sharp) = PitchClassMap[pc];
        isSharp = sharp;

        // C4 = 0, E4 = 2. Шаг относительно E4:
        int stepFromC4 = (octave - 4) * 7 + diatonicInOctave;
        return stepFromC4 - 2;
    }

    private static void DrawTrebleClef(DrawingContext dc, double centerX, double g4LineY, double spacing)
    {
        var clefPen = new Pen(new SolidColorBrush(Color.FromRgb(203, 213, 225)), 1.8)
        {
            StartLineCap = PenLineCap.Round,
            EndLineCap = PenLineCap.Round
        };

        var geo = new StreamGeometry();
        using (var ctx = geo.Open())
        {
            // Завиток вокруг 2-й линейки (G4)
            ctx.BeginFigure(new Point(centerX - 1.5, g4LineY + spacing * 0.15), false, false);
            ctx.BezierTo(
                new Point(centerX + 5.5, g4LineY - spacing * 0.65),
                new Point(centerX + 8.5, g4LineY + spacing * 0.95),
                new Point(centerX - 1.0, g4LineY + spacing * 1.15),
                true, false);

            ctx.BezierTo(
                new Point(centerX - 9.5, g4LineY + spacing * 1.25),
                new Point(centerX - 9.0, g4LineY - spacing * 1.15),
                new Point(centerX + 1.5, g4LineY - spacing * 2.35),
                true, false);

            // Верхняя петля и вертикальный стержень вниз через весь стан
            ctx.BezierTo(
                new Point(centerX + 6.5, g4LineY - spacing * 3.15),
                new Point(centerX + 1.0, g4LineY - spacing * 4.10),
                new Point(centerX - 1.2, g4LineY - spacing * 3.10),
                true, false);

            ctx.LineTo(new Point(centerX + 1.2, g4LineY + spacing * 2.15), true, false);

            // Нижний крючок
            ctx.BezierTo(
                new Point(centerX + 1.6, g4LineY + spacing * 2.75),
                new Point(centerX - 4.5, g4LineY + spacing * 2.85),
                new Point(centerX - 4.8, g4LineY + spacing * 2.15),
                true, false);
        }
        geo.Freeze();
        dc.DrawGeometry(null, clefPen, geo);
    }

    private static void DrawSharpSign(DrawingContext dc, double cx, double cy)
    {
        var pen = new Pen(new SolidColorBrush(Color.FromRgb(245, 158, 11)), 1.25);
        dc.DrawLine(pen, new Point(cx - 2.0, cy - 6.0), new Point(cx - 2.0, cy + 6.0));
        dc.DrawLine(pen, new Point(cx + 2.0, cy - 6.5), new Point(cx + 2.0, cy + 5.5));
        dc.DrawLine(pen, new Point(cx - 4.5, cy - 1.5), new Point(cx + 4.5, cy - 3.0));
        dc.DrawLine(pen, new Point(cx - 4.5, cy + 3.0), new Point(cx + 4.5, cy + 1.5));
    }
}