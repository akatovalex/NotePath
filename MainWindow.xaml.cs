using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;
using NotePath.Controls;
using NotePath.Data;
using NotePath.Models;
using NotePath.Services;

namespace NotePath;

public partial class MainWindow : Window
{
    private readonly AudioEngine _audio = new();
    private readonly AppSettings _settings = SettingsService.Load();
    private readonly DispatcherTimer _metronomeTimer = new();
    private readonly DispatcherTimer _pianoKeyWatchdog = new();
    private readonly HashSet<Key> _heldKeys = new();
    private readonly Dictionary<Key, int> _heldPianoNotes = new();

    private readonly Dictionary<Key, int> _keyToOffset = new()
    {
        [Key.Z] = 0, [Key.S] = 1, [Key.X] = 2, [Key.D] = 3, [Key.C] = 4,
        [Key.V] = 5, [Key.G] = 6, [Key.B] = 7, [Key.H] = 8, [Key.N] = 9,
        [Key.J] = 10, [Key.M] = 11,
        [Key.Q] = 12, [Key.D2] = 13, [Key.W] = 14, [Key.D3] = 15, [Key.E] = 16,
        [Key.R] = 17, [Key.D5] = 18, [Key.T] = 19, [Key.D6] = 20, [Key.Y] = 21,
        [Key.D7] = 22, [Key.U] = 23, [Key.I] = 24
    };

    private readonly Dictionary<Key, (int StringIndex, int FretOffset)> _guitarFretKeyMap = new()
    {
        [Key.M] = (5, 0), [Key.N] = (5, 1), [Key.B] = (5, 2), [Key.V] = (5, 3),
        [Key.C] = (5, 4), [Key.X] = (5, 5), [Key.Z] = (5, 6),

        [Key.J] = (4, 0), [Key.H] = (4, 1), [Key.G] = (4, 2), [Key.F] = (4, 3),
        [Key.D] = (4, 4), [Key.S] = (4, 5), [Key.A] = (4, 6),

        [Key.U] = (3, 0), [Key.Y] = (3, 1), [Key.T] = (3, 2), [Key.R] = (3, 3),
        [Key.E] = (3, 4), [Key.W] = (3, 5), [Key.Q] = (3, 6),

        [Key.D7] = (2, 0), [Key.D6] = (2, 1), [Key.D5] = (2, 2), [Key.D4] = (2, 3),
        [Key.D3] = (2, 4), [Key.D2] = (2, 5), [Key.D1] = (2, 6),

        [Key.F5] = (1, 0), [Key.F4] = (1, 1), [Key.F3] = (1, 2), [Key.F2] = (1, 3),
        [Key.F1] = (1, 4)
    };

    private readonly Dictionary<Key, int> _guitarPluckKeyMap = new()
    {
        [Key.NumPad0] = 0, [Key.RightAlt] = 0, [Key.Insert] = 0,
        [Key.NumPad1] = 1, [Key.OemPeriod] = 1, [Key.Decimal] = 1, [Key.End] = 1,
        [Key.NumPad2] = 2, [Key.OemQuestion] = 2, [Key.Divide] = 2,
        [Key.NumPad9] = 3, [Key.OemCloseBrackets] = 3, [Key.PageUp] = 3,
        [Key.NumPad8] = 4, [Key.OemOpenBrackets] = 4,
        [Key.NumPad7] = 5, [Key.P] = 5, [Key.Home] = 5
    };

    private readonly HashSet<int>[] _heldFretOffsets =
    {
        new(), new(), new(), new(), new(), new()
    };

    private int _activeTab;
    private int _bpm = 96;
    private int _metronomeBeat;
    private bool _metronomeRunning;
    private double _currentUiScale = 1.0;
    private CancellationTokenSource? _playbackCts;

    private LessonDefinition? _currentLesson;
    private int _currentExerciseIndex;
    private int _mistakesInLesson;
    private bool _exerciseLocked;
    private readonly List<int> _recordedPianoSequence = new();
    private readonly HashSet<int> _recordedPianoChord = new();

    private readonly List<(ChordDiagramPreset Preset, Button Btn)> _guitarChordButtons = new();
    private ChordDiagramPreset? _selectedGuitarChord;
    private bool _isManualChordMode;
    private int _guitarBaseFret;

    // Состояние QTE-режима обучения песням (поддержка 1..6 одновременных нот/струн)
    private readonly List<SongDefinition> _availableSongs = new();
    private SongDefinition? _activeSong;
    private int _songStepIndex;
    private int _songCorrectHits;
    private int _songMistakes;
    private bool _songCompleted;
    private bool _syncingSongCombos;
    private readonly HashSet<int> _songMatchedPianoNotes = new();
    private readonly HashSet<int> _songMatchedGuitarStrings = new();

    public MainWindow()
    {
        InitializeComponent();

        _audio.MasterVolume = _settings.MasterVolume;
        SliderVolume.Value = _settings.MasterVolume;

        SourceInitialized += OnWindowSourceInitialized;
        LocationChanged += OnWindowLocationChanged;
        Deactivated += OnWindowDeactivated;
        Closing += OnWindowClosing;
        PreviewKeyDown += OnWindowKeyDown;
        PreviewKeyUp += OnWindowKeyUp;

        _metronomeTimer.Tick += OnMetronomeTick;
        UpdateMetronomeInterval();

        _pianoKeyWatchdog.Interval = TimeSpan.FromMilliseconds(30);
        _pianoKeyWatchdog.Tick += OnPianoKeyWatchdogTick;

        InitializeInstruments();
        InitializeCourseFilters();
        SwitchTab(_settings.LastActiveTab);
        RefreshCourseView();
    }

    private void OnWindowSourceInitialized(object? sender, EventArgs e)
    {
        WindowPlacementHelper.RestorePhysicalPlacement(this, _settings);
        ApplyResolutionScaleIfNeeded();
    }

    private void OnWindowLocationChanged(object? sender, EventArgs e)
    {
        ApplyResolutionScaleIfNeeded();
    }

    private void OnWindowDeactivated(object? sender, EventArgs e)
    {
        ReleaseAllHeldInputs();
    }

    private void OnPianoKeyWatchdogTick(object? sender, EventArgs e)
    {
        if (_heldPianoNotes.Count == 0)
        {
            _pianoKeyWatchdog.Stop();
            return;
        }

        foreach (var kv in _heldPianoNotes.ToList())
        {
            if (!Keyboard.IsKeyDown(kv.Key))
            {
                _heldPianoNotes.Remove(kv.Key);
                _heldKeys.Remove(kv.Key);
                FreePiano.SetExternalNoteState(kv.Value, false);
                LessonPiano.SetExternalNoteState(kv.Value, false);
                _audio.NoteOff(kv.Value);
            }
        }

        if (_heldPianoNotes.Count == 0)
        {
            _pianoKeyWatchdog.Stop();
        }
    }

    private void ReleaseAllHeldInputs()
    {
        _pianoKeyWatchdog.Stop();
        _heldKeys.Clear();
        _heldPianoNotes.Clear();
        FreePiano.ReleaseAllNotes();
        LessonPiano.ReleaseAllNotes();
        _audio.StopAll();

        bool hadHeldFrets = false;
        for (int s = 0; s < 6; s++)
        {
            if (_heldFretOffsets[s].Count > 0)
            {
                _heldFretOffsets[s].Clear();
                hadHeldFrets = true;
            }
        }
        if (hadHeldFrets && _isManualChordMode && _activeSong == null)
        {
            UpdateManualGuitarVisualization();
        }
    }

    private void ApplyResolutionScaleIfNeeded()
    {
        double targetScale = WindowPlacementHelper.GetResolutionTextScale(this);
        if (Math.Abs(targetScale - _currentUiScale) < 0.001) return;

        _currentUiScale = targetScale;
        RootScaleTransform.ScaleX = targetScale;
        RootScaleTransform.ScaleY = targetScale;
        MainWindowChrome.CaptionHeight = 44.0 * targetScale;
    }

    private void OnWindowClosing(object? sender, System.ComponentModel.CancelEventArgs e)
    {
        _metronomeTimer.Stop();
        _metronomeTimer.Tick -= OnMetronomeTick;
        _pianoKeyWatchdog.Stop();
        _pianoKeyWatchdog.Tick -= OnPianoKeyWatchdogTick;
        LocationChanged -= OnWindowLocationChanged;
        Deactivated -= OnWindowDeactivated;
        _playbackCts?.Cancel();
        _playbackCts?.Dispose();

        FreePiano.NotePressed -= OnFreePianoNotePressed;
        FreePiano.NoteReleased -= OnFreePianoNoteReleased;
        LessonPiano.NotePressed -= OnLessonPianoNotePressed;
        LessonPiano.NoteReleased -= OnLessonPianoNoteReleased;
        FreeGuitar.PositionClicked -= OnFreeGuitarClicked;
        LessonGuitar.PositionClicked -= OnLessonGuitarClicked;

        WindowPlacementHelper.CapturePhysicalPlacement(this, _settings);
        _settings.LastActiveTab = _activeTab;
        SettingsService.Save(_settings);

        _audio.Dispose();
    }

    // =========================================================================
    // ИНИЦИАЛИЗАЦИЯ ИНСТРУМЕНТОВ, ПЕСЕН И КНОПОК АККОРДОВ
    // =========================================================================
    private void InitializeInstruments()
    {
        ChkAutoShiftPiano.IsChecked = _settings.AutoShiftWindow;
        ChkAutoShiftGuitar.IsChecked = _settings.AutoShiftWindow;

        foreach (var item in MusicTheory.AllTimbres)
        {
            ComboPianoTimbre.Items.Add(item.DisplayName);
            ComboGuitarTimbre.Items.Add(item.DisplayName);
        }

        int pianoIdx = Array.FindIndex(MusicTheory.AllTimbres, t => t.Timbre == _settings.PreferredTimbre);
        ComboPianoTimbre.SelectedIndex = pianoIdx >= 0 ? pianoIdx : 0;

        int guitarIdx = Array.FindIndex(MusicTheory.AllTimbres, t => t.Timbre == _settings.PreferredGuitarTimbre);
        ComboGuitarTimbre.SelectedIndex = guitarIdx >= 0 ? guitarIdx : 4;

        FreePiano.ShowNoteLabels = _settings.ShowNoteLabels;
        FreePiano.ShowKeyboardHints = _settings.ShowKeyboardHints;
        FreePiano.SetOctaveRange(_settings.PianoBaseOctave, 3);
        LessonPiano.SetOctaveRange(3, 3);
        LessonPiano.ShowKeyboardHints = true;
        UpdateKeyboardHintMaps();

        FreePiano.NotePressed += OnFreePianoNotePressed;
        FreePiano.NoteReleased += OnFreePianoNoteReleased;
        LessonPiano.NotePressed += OnLessonPianoNotePressed;
        LessonPiano.NoteReleased += OnLessonPianoNoteReleased;

        FreeGuitar.ShowKeyboardZone = true;
        FreeGuitar.BaseFret = _guitarBaseFret;
        FreeGuitar.PositionClicked += OnFreeGuitarClicked;
        LessonGuitar.PositionClicked += OnLessonGuitarClicked;
        LessonGuitar.IsExerciseSelectMode = true;

        foreach (var note in MusicTheory.NoteNamesSharp)
        {
            ComboPianoScaleRoot.Items.Add(note);
        }
        ComboPianoScaleRoot.SelectedIndex = 0;

        ComboPianoScaleType.Items.Add("Нет подсветки");
        foreach (var scale in MusicTheory.ScaleIntervals.Keys)
        {
            ComboPianoScaleType.Items.Add(scale);
        }
        ComboPianoScaleType.SelectedIndex = 0;

        ReloadSongDropdowns();
        BuildGuitarChordButtonRows();
    }

    // =========================================================================
    // QTE-РЕЖИМ ОБУЧЕНИЯ ПЕСНЯМ (ДО 6 ОДНОВРЕМЕННЫХ НОТ/СТРУН)
    // =========================================================================
    private void ReloadSongDropdowns(string? selectSongId = null)
    {
        _availableSongs.Clear();
        _availableSongs.AddRange(SongLoaderService.LoadAllAvailableSongs());

        _syncingSongCombos = true;
        ComboPianoSong.Items.Clear();
        ComboGuitarSong.Items.Clear();

        ComboPianoSong.Items.Add("Свободная игра");
        ComboGuitarSong.Items.Add("Свободная игра");

        int selectedComboIndex = 0;
        for (int i = 0; i < _availableSongs.Count; i++)
        {
            var s = _availableSongs[i];
            string label = s.IsCustom ? $"{s.Title} [JSON]" : s.Title;
            ComboPianoSong.Items.Add(label);
            ComboGuitarSong.Items.Add(label);

            if (selectSongId != null && string.Equals(s.Id, selectSongId, StringComparison.OrdinalIgnoreCase))
            {
                selectedComboIndex = i + 1;
            }
        }

        ComboPianoSong.SelectedIndex = selectedComboIndex;
        ComboGuitarSong.SelectedIndex = selectedComboIndex;
        _syncingSongCombos = false;

        if (selectedComboIndex > 0)
        {
            StartSong(_availableSongs[selectedComboIndex - 1]);
        }
    }

    private void OnLoadCustomSongClick(object sender, RoutedEventArgs e)
    {
        var dlg = new Microsoft.Win32.OpenFileDialog
        {
            Title = "Выберите файл песни NotePath (.json)",
            Filter = "Файлы песен NotePath (*.json)|*.json|Все файлы (*.*)|*.*",
            CheckFileExists = true
        };

        if (dlg.ShowDialog(this) != true) return;

        if (!SongLoaderService.ImportSongFile(dlg.FileName, out var importedSong, out string err) || importedSong == null)
        {
            MessageBox.Show(
                $"Не удалось загрузить файл песни:\n\n{err}",
                "NotePath — Ошибка формата песни",
                MessageBoxButton.OK,
                MessageBoxImage.Warning);
            return;
        }

        ReloadSongDropdowns(selectSongId: importedSong.Id);
    }

    private void OnPianoSongChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_syncingSongCombos) return;
        SelectSongByComboIndex(ComboPianoSong.SelectedIndex);
    }

    private void OnGuitarSongChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_syncingSongCombos) return;
        SelectSongByComboIndex(ComboGuitarSong.SelectedIndex);
    }

    private void SelectSongByComboIndex(int index)
    {
        _syncingSongCombos = true;
        ComboPianoSong.SelectedIndex = index;
        ComboGuitarSong.SelectedIndex = index;
        _syncingSongCombos = false;

        if (index <= 0 || index - 1 >= _availableSongs.Count)
        {
            StopSongMode();
            return;
        }

        StartSong(_availableSongs[index - 1]);
    }

    private void StartSong(SongDefinition song)
    {
        _playbackCts?.Cancel();
        _activeSong = song;
        _songStepIndex = 0;
        _songCorrectHits = 0;
        _songMistakes = 0;
        _songCompleted = false;
        _songMatchedPianoNotes.Clear();
        _songMatchedGuitarStrings.Clear();

        _guitarBaseFret = Math.Clamp(song.RecommendedGuitarBaseFret, 0, 5);
        FreeGuitar.BaseFret = _guitarBaseFret;
        TxtBaseFretLabel.Text = $"{_guitarBaseFret + 1}–{_guitarBaseFret + 7}";

        _selectedGuitarChord = null;
        _isManualChordMode = false;
        UpdateChordButtonsHighlight(null);
        UpdateManualModeBadgeVisual();

        PanelPianoSongTrainer.Visibility = Visibility.Visible;
        PanelPianoFreeInfo.Visibility = Visibility.Collapsed;
        PanelPianoSongResult.Visibility = Visibility.Collapsed;

        PanelGuitarSongTrainer.Visibility = Visibility.Visible;
        PanelGuitarChordGrid.Visibility = Visibility.Collapsed;
        PanelGuitarSongResult.Visibility = Visibility.Collapsed;

        TxtPianoSongTitle.Text = $"{song.Title} ({song.Subtitle})";
        TxtGuitarSongTitle.Text = $"{song.Title} ({song.Subtitle})";

        RebuildSongQteTracks();
        HighlightCurrentSongStep();
    }

    private void StopSongMode()
    {
        _playbackCts?.Cancel();
        _activeSong = null;
        _songCompleted = false;
        _songMatchedPianoNotes.Clear();
        _songMatchedGuitarStrings.Clear();

        PanelPianoSongTrainer.Visibility = Visibility.Collapsed;
        PanelPianoFreeInfo.Visibility = Visibility.Visible;
        PanelPianoSongResult.Visibility = Visibility.Collapsed;

        PanelGuitarSongTrainer.Visibility = Visibility.Collapsed;
        PanelGuitarChordGrid.Visibility = Visibility.Visible;
        PanelGuitarSongResult.Visibility = Visibility.Collapsed;

        FreePiano.SetTargetNotes(null);
        FreeGuitar.ClearAll();

        _syncingSongCombos = true;
        ComboPianoSong.SelectedIndex = 0;
        ComboGuitarSong.SelectedIndex = 0;
        _syncingSongCombos = false;
    }

    private void RebuildSongQteTracks()
    {
        if (_activeSong == null) return;

        var pianoItems = new List<SongQteTrackControl.QteVisualItem>(_activeSong.Steps.Count);
        var guitarItems = new List<SongQteTrackControl.QteVisualItem>(_activeSong.Steps.Count);

        foreach (var step in _activeSong.Steps)
        {
            bool hasPause = step.PauseAfterMs >= 180;
            bool isMultiMidi = step.MidiNotes.Count > 1;
            bool isMultiGuitar = step.GuitarPositions.Count > 1;

            string primaryTitle = !string.IsNullOrWhiteSpace(step.ChordLabel)
                ? step.ChordLabel
                : isMultiMidi
                    ? MusicTheory.RecognizeChord(step.MidiNotes)
                    : MusicTheory.MidiToName(step.PrimaryMidiNote, includeOctave: true);

            string subNotes = isMultiMidi
                ? string.Join(" ", step.MidiNotes.Select(n => MusicTheory.MidiToName(n, false)))
                : string.Empty;

            pianoItems.Add(new SongQteTrackControl.QteVisualItem
            {
                MidiNotes = step.MidiNotes,
                NoteLabel = primaryTitle,
                SubNotesLabel = subNotes,
                Lyric = step.Lyric,
                KeyHint = GetPianoKeyHintsForStep(step.MidiNotes),
                TargetCount = step.MidiNotes.Count,
                HasPauseAfter = hasPause
            });

            string guitarSubNotes = isMultiGuitar
                ? string.Join(" ", step.GuitarPositions.Select(p => MusicTheory.MidiToName(p.MidiNote, false)))
                : string.Empty;

            guitarItems.Add(new SongQteTrackControl.QteVisualItem
            {
                MidiNotes = step.MidiNotes,
                NoteLabel = primaryTitle,
                SubNotesLabel = guitarSubNotes,
                Lyric = step.Lyric,
                KeyHint = GetGuitarKeyHintsForStep(step.GuitarPositions),
                TargetCount = step.GuitarPositions.Count,
                HasPauseAfter = hasPause
            });
        }

        PianoQteTrack.ShowKeyHints = ChkPianoKeyHints.IsChecked == true;
        GuitarQteTrack.ShowKeyHints = ChkGuitarKeyHints.IsChecked == true;

        PianoQteTrack.SetSequence(pianoItems, _songStepIndex);
        GuitarQteTrack.SetSequence(guitarItems, _songStepIndex);
        UpdateSongStatsText();
    }

    private string GetPianoKeyHintsForStep(IReadOnlyList<int> midiNotes)
    {
        int baseMidi = (_settings.PianoBaseOctave + 1) * 12;
        var labels = new List<string>(midiNotes.Count);

        foreach (int midi in midiNotes)
        {
            int offset = midi - baseMidi;
            string? found = null;
            foreach (var kv in _keyToOffset)
            {
                if (kv.Value == offset)
                {
                    found = kv.Key.ToString().Replace("D", string.Empty);
                    break;
                }
            }
            labels.Add(found ?? $"o{(midi / 12) - 1}");
        }

        return string.Join("+", labels);
    }

    private string GetGuitarKeyHintsForStep(IReadOnlyList<GuitarPosition> positions)
    {
        if (positions.Count == 1)
        {
            var pos = positions[0];
            string pluckKey = MusicTheory.GuitarPluckKeyNames[pos.StringIndex];
            if (pos.Fret == 0) return $"0 + {pluckKey}";

            int offset = pos.Fret - (_guitarBaseFret + 1);
            if (offset >= 0 && offset < 7)
            {
                string fretKey = MusicTheory.GuitarKeyboardGridLabels[pos.StringIndex, offset];
                if (!string.IsNullOrEmpty(fretKey))
                {
                    return $"{fretKey} + {pluckKey}";
                }
            }
            return $"Лад {pos.Fret} + {pluckKey}";
        }

        // Для аккорда (2..6 струн) показываем зажимаемые клавиши ладов + «Бой»
        var fretKeys = new List<string>();
        bool outOfZone = false;

        foreach (var pos in positions.OrderBy(p => p.StringIndex))
        {
            if (pos.Fret == 0) continue;
            int offset = pos.Fret - (_guitarBaseFret + 1);
            if (offset >= 0 && offset < 7)
            {
                string fk = MusicTheory.GuitarKeyboardGridLabels[pos.StringIndex, offset];
                if (!string.IsNullOrEmpty(fk))
                {
                    fretKeys.Add(fk);
                }
                else
                {
                    outOfZone = true;
                }
            }
            else
            {
                outOfZone = true;
            }
        }

        if (outOfZone)
        {
            return "Сдвиг ладов + Бой";
        }

        return fretKeys.Count == 0
            ? "Открытые + Бой"
            : $"{string.Join("+", fretKeys)} + Бой";
    }

    private void HighlightCurrentSongStep()
    {

        if (_activeSong == null) return;

        if (_songStepIndex >= _activeSong.Steps.Count)
        {
            FinishSong();
            return;
        }
        
        var step = _activeSong.Steps[_songStepIndex];
        if (TryAutoShiftWindowForStep(step))
        {
            RebuildSongQteTracks();
        }


        _songMatchedPianoNotes.Clear();
        _songMatchedGuitarStrings.Clear();

        FreePiano.SetTargetNotes(step.MidiNotes);
        FreeGuitar.SetHighlightedShape(step.GuitarPositions);

        if (step.IsChord)
        {
            string chordName = !string.IsNullOrWhiteSpace(step.ChordLabel)
                ? step.ChordLabel
                : MusicTheory.RecognizeChord(step.MidiNotes);
            string notesStr = string.Join(" – ", step.MidiNotes.Select(n => MusicTheory.MidiToName(n, false)));
            TxtRecognizedChord.Text = $"{chordName} ({step.GuitarPositions.Count} стр.)";
            GlobalTrebleStaff.SetNotes(
                step.MidiNotes,
                $"Песня «{_activeSong.Title}» [{_songStepIndex + 1}/{_activeSong.Steps.Count}]: {chordName} ({notesStr})");
        }
        else
        {
            string noteName = $"{MusicTheory.MidiToName(step.PrimaryMidiNote)} ({MusicTheory.MidiToRuName(step.PrimaryMidiNote)})";
            TxtRecognizedChord.Text = $"{noteName} • Стр.{6 - step.PrimaryGuitarPos.StringIndex}, лад {step.PrimaryGuitarPos.Fret}";
            GlobalTrebleStaff.SetNotes(
                step.MidiNotes,
                $"Песня «{_activeSong.Title}» [{_songStepIndex + 1}/{_activeSong.Steps.Count}]: {step.Lyric} — {noteName}");
        }

        UpdateSongStatsText();
    }

    private void EvaluateSongInput(int playedMidi, GuitarPosition? playedGuitarPos)
    {
        if (_activeSong == null || _songCompleted || _songStepIndex >= _activeSong.Steps.Count) return;

        var target = _activeSong.Steps[_songStepIndex];

        // 1. Ввод с гитарного грифа или щипка
        if (playedGuitarPos != null)
        {
            var matchedPos = target.GuitarPositions.FirstOrDefault(p =>
                p.StringIndex == playedGuitarPos.StringIndex && p.Fret == playedGuitarPos.Fret);

            if (matchedPos != null)
            {
                _songMatchedGuitarStrings.Add(matchedPos.StringIndex);
                if (_songMatchedGuitarStrings.Count >= target.GuitarPositions.Count)
                {
                    CompleteCurrentSongStep();
                }
                else
                {
                    GuitarQteTrack.UpdatePartialProgress(_songMatchedGuitarStrings.Count);
                }
            }
            else
            {
                RegisterSongMiss();
            }
            return;
        }

        // 2. Ввод с пианино (одиночная нота или аккорд до 6 клавиш)
        if (target.MidiNotes.Contains(playedMidi))
        {
            _songMatchedPianoNotes.Add(playedMidi);
            if (_songMatchedPianoNotes.Count >= target.MidiNotes.Count)
            {
                CompleteCurrentSongStep();
            }
            else
            {
                PianoQteTrack.UpdatePartialProgress(_songMatchedPianoNotes.Count);
            }
        }
        else
        {
            RegisterSongMiss();
        }
    }

    private void EvaluateSongGuitarStrum(bool downstroke)
    {
        if (_activeSong == null || _songCompleted || _songStepIndex >= _activeSong.Steps.Count) return;

        var target = _activeSong.Steps[_songStepIndex];
        var targetByString = target.GuitarPositions.ToDictionary(p => p.StringIndex, p => p.Fret);

        // Проверяем зажатые лады: на целевых струнах должен стоять нужный лад (0 если не зажата),
        // а на нецелевых струнах не должно быть лишних зажатий.
        bool allMatch = true;
        for (int s = 0; s < 6; s++)
        {
            bool hasHeldFret = _heldFretOffsets[s].Count > 0;
            int currentFret = hasHeldFret
                ? Math.Min(12, _guitarBaseFret + _heldFretOffsets[s].Max() + 1)
                : 0;

            if (targetByString.TryGetValue(s, out int expectedFret))
            {
                if (currentFret != expectedFret)
                {
                    allMatch = false;
                    break;
                }
            }
            else if (hasHeldFret)
            {
                allMatch = false;
                break;
            }
        }

        if (allMatch)
        {
            var strumStrings = target.GuitarPositions
                .Select(p => (p.StringIndex, p.MidiNote))
                .ToList();
            TriggerGuitarStrum(strumStrings, downstroke);
            CompleteCurrentSongStep();
        }
        else
        {
            // Озвучиваем то, что реально зажал пользователь, чтобы он услышал диссонанс
            var currentStrings = GetManualStringStates()
                .Select(x => (x.StringIndex, x.MidiNote))
                .ToList();
            TriggerGuitarStrum(currentStrings, downstroke);
            RegisterSongMiss();
        }
    }

    private void CompleteCurrentSongStep()
    {
        _songCorrectHits++;
        _songStepIndex++;
        _songMatchedPianoNotes.Clear();
        _songMatchedGuitarStrings.Clear();
        PianoQteTrack.AdvanceWithHit(_songStepIndex);
        GuitarQteTrack.AdvanceWithHit(_songStepIndex);
        HighlightCurrentSongStep();
    }

    private void RegisterSongMiss()
    {
        _songMistakes++;
        PianoQteTrack.TriggerMissFlash();
        GuitarQteTrack.TriggerMissFlash();
        UpdateSongStatsText();
    }

    private void UpdateSongStatsText()
    {
        if (_activeSong == null) return;
        int totalSteps = _activeSong.Steps.Count;
        int totalAttempts = _songCorrectHits + _songMistakes;
        double accuracy = totalAttempts == 0 ? 100.0 : (double)_songCorrectHits / totalAttempts * 100.0;

        int displayStep = Math.Min(_songStepIndex + 1, totalSteps);
        string text = $"Шаг: {displayStep} / {totalSteps}   •   Попаданий: {_songCorrectHits}   •   Ошибок: {_songMistakes}   •   Точность: {accuracy:F1}%";
        TxtPianoSongStats.Text = text;
        TxtGuitarSongStats.Text = text;
    }

    private void FinishSong()
    {
        if (_activeSong == null) return;
        _songCompleted = true;
        FreePiano.SetTargetNotes(null);
        FreeGuitar.ClearAll();

        int totalSteps = _activeSong.Steps.Count;
        int totalAttempts = _songCorrectHits + _songMistakes;
        double accuracy = totalAttempts == 0 ? 100.0 : (double)_songCorrectHits / totalAttempts * 100.0;

        string grade = accuracy >= 95.0 ? "Безупречно!" : accuracy >= 80.0 ? "Отличный результат!" : "Хорошая тренировка!";
        string details = $"Попаданий: {_songCorrectHits} из {totalSteps}   •   Ошибок: {_songMistakes}   •   Точность: {accuracy:F1}%";

        TxtPianoSongResultTitle.Text = $"{grade} «{_activeSong.Title}»";
        TxtPianoSongResultDetails.Text = details;
        PanelPianoSongResult.Visibility = Visibility.Visible;

        TxtGuitarSongResultTitle.Text = $"{grade} «{_activeSong.Title}»";
        TxtGuitarSongResultDetails.Text = details;
        PanelGuitarSongResult.Visibility = Visibility.Visible;

        UpdateSongStatsText();
    }

    private void OnSongKeyHintsChanged(object sender, RoutedEventArgs e)
    {
        if (sender is not CheckBox cb) return;

        bool show = cb.IsChecked == true;
        if (ChkPianoKeyHints != null && ChkPianoKeyHints.IsChecked != show)
            ChkPianoKeyHints.IsChecked = show;
        if (ChkGuitarKeyHints != null && ChkGuitarKeyHints.IsChecked != show)
            ChkGuitarKeyHints.IsChecked = show;
        if (PianoQteTrack != null)
            PianoQteTrack.ShowKeyHints = show;
        if (GuitarQteTrack != null)
            GuitarQteTrack.ShowKeyHints = show;
    }

    private void OnPlaySongDemoClick(object sender, RoutedEventArgs e)
    {
        if (_activeSong == null) return;

        bool isGuitar = _activeTab == 2;
        var timbre = isGuitar ? GetSelectedGuitarTimbre() : GetSelectedPianoTimbre();

        _playbackCts?.Cancel();
        _playbackCts?.Dispose();
        _playbackCts = new CancellationTokenSource();

        var song = _activeSong;
        _ = _audio.PlaySongAsync(
            song,
            timbre,
            useGuitarStrings: isGuitar,
            onStepStarted: idx => Dispatcher.BeginInvoke(() =>
            {
                if (idx >= 0 && idx < song.Steps.Count)
                {
                    var st = song.Steps[idx];
                    string label = st.IsChord
                        ? st.ChordLabel
                        : $"{st.Lyric} — {MusicTheory.MidiToName(st.PrimaryMidiNote)}";
                    GlobalTrebleStaff.SetNotes(
                        st.MidiNotes,
                        $"Прослушивание [{idx + 1}/{song.Steps.Count}]: {label}");
                    if (isGuitar)
                    {
                        foreach (var gp in st.GuitarPositions) FreeGuitar.FlashString(gp.StringIndex);
                    }
                }
            }),
            ct: _playbackCts.Token);
    }

    private void OnRestartSongClick(object sender, RoutedEventArgs e)
    {
        if (_activeSong != null)
        {
            StartSong(_activeSong);
        }
    }

    private void OnExitSongClick(object sender, RoutedEventArgs e)
    {
        StopSongMode();
    }

    // =========================================================================
    // КНОПКИ АККОРДОВ И РУЧНОЕ ЗАЖАТИЕ ГИТАРЫ
    // =========================================================================
    private void BuildGuitarChordButtonRows()
    {
        PanelMajorChordButtons.Children.Clear();
        PanelMinorChordButtons.Children.Clear();
        PanelComplexChordsRow1.Children.Clear();
        PanelComplexChordsRow2.Children.Clear();
        _guitarChordButtons.Clear();

        var complexList = MusicTheory.GuitarChordPresets
            .Where(c => c.Category == "Сложные")
            .ToList();
        int complexSplit = (complexList.Count + 1) / 2;
        int complexIndex = 0;

        foreach (var chord in MusicTheory.GuitarChordPresets)
        {
            var btn = new Button
            {
                Content = chord.Name,
                Style = (Style)FindResource("DarkButton"),
                Padding = new Thickness(9, 4, 9, 4),
                Margin = new Thickness(0, 0, 5, 0),
                FontSize = 11.5,
                MinWidth = chord.Category == "Сложные" ? 46 : 36
            };

            var capturedChord = chord;
            btn.Click += (_, _) => ApplyGuitarChordSelection(capturedChord, playStrum: true);
            _guitarChordButtons.Add((chord, btn));

            if (chord.Category == "Мажорные")
            {
                PanelMajorChordButtons.Children.Add(btn);
            }
            else if (chord.Category == "Минорные")
            {
                PanelMinorChordButtons.Children.Add(btn);
            }
            else
            {
                if (complexIndex < complexSplit)
                    PanelComplexChordsRow1.Children.Add(btn);
                else
                    PanelComplexChordsRow2.Children.Add(btn);
                complexIndex++;
            }
        }

        var initial = MusicTheory.GuitarChordPresets.FirstOrDefault(c => c.Name == "Em");
        if (initial != null)
        {
            ApplyGuitarChordSelection(initial, playStrum: false);
        }
    }

    private void ApplyGuitarChordSelection(ChordDiagramPreset chord, bool playStrum)
    {
        _selectedGuitarChord = chord;
        _isManualChordMode = false;
        for (int s = 0; s < 6; s++) _heldFretOffsets[s].Clear();

        FreeGuitar.SetHighlightedShape(chord.GuitarShape, chord.MutedStrings);
        TxtRecognizedChord.Text = chord.Name;
        UpdateManualModeBadgeVisual();

        string notesText = string.Join(" – ", chord.MidiNotes.Select(n => MusicTheory.MidiToName(n, false)));
        GlobalTrebleStaff.SetNotes(chord.MidiNotes, $"Аккорд {chord.Name}: {notesText}");

        UpdateChordButtonsHighlight(chord);

        if (playStrum)
        {
            StrumPresetChord(chord, downstroke: true);
        }
    }

    private void EnterManualChordMode()
    {
        if (_activeSong != null) return;
        _selectedGuitarChord = null;
        _isManualChordMode = true;
        UpdateChordButtonsHighlight(null);
        UpdateManualModeBadgeVisual();
        UpdateManualGuitarVisualization();
    }

    private void UpdateChordButtonsHighlight(ChordDiagramPreset? activeChord)
    {
        foreach (var (preset, btn) in _guitarChordButtons)
        {
            bool isSelected = activeChord != null && ReferenceEquals(preset, activeChord);
            btn.Background = isSelected
                ? new SolidColorBrush(Color.FromRgb(99, 102, 241))
                : new SolidColorBrush(Color.FromRgb(29, 33, 46));
            btn.BorderBrush = isSelected
                ? new SolidColorBrush(Color.FromRgb(129, 140, 248))
                : new SolidColorBrush(Color.FromRgb(42, 48, 66));
            btn.Foreground = isSelected
                ? Brushes.White
                : new SolidColorBrush(Color.FromRgb(241, 245, 249));
        }
    }

    private void UpdateManualModeBadgeVisual()
    {
        if (_isManualChordMode)
        {
            BtnManualChordMode.Background = new SolidColorBrush(Color.FromRgb(99, 102, 241));
            BtnManualChordMode.BorderBrush = new SolidColorBrush(Color.FromRgb(129, 140, 248));
            BtnManualChordMode.Foreground = Brushes.White;
        }
        else
        {
            BtnManualChordMode.Background = new SolidColorBrush(Color.FromRgb(29, 33, 46));
            BtnManualChordMode.BorderBrush = new SolidColorBrush(Color.FromRgb(42, 48, 66));
            BtnManualChordMode.Foreground = new SolidColorBrush(Color.FromRgb(148, 163, 184));
        }
    }

    private int GetActiveFretForString(int stringIndex)
    {
        if (_heldFretOffsets[stringIndex].Count == 0)
        {
            return _guitarBaseFret;
        }
        int highestOffset = _heldFretOffsets[stringIndex].Max();
        return Math.Min(12, _guitarBaseFret + highestOffset + 1);
    }

    private List<(int StringIndex, int Fret, bool IsPressed, int MidiNote)> GetManualStringStates()
    {
        var list = new List<(int StringIndex, int Fret, bool IsPressed, int MidiNote)>(6);
        for (int s = 0; s < 6; s++)
        {
            bool isPressed = _heldFretOffsets[s].Count > 0;
            int fret = GetActiveFretForString(s);
            int midi = MusicTheory.GuitarOpenStrings[s] + fret;
            list.Add((s, fret, isPressed, midi));
        }
        return list;
    }

    private void UpdateManualGuitarVisualization()
    {
        var states = GetManualStringStates();
        FreeGuitar.SetManualGripState(states.Select(x => (x.StringIndex, x.Fret, x.IsPressed)));

        var midiNotes = states.Select(x => x.MidiNote).ToList();
        string chordName = MusicTheory.RecognizeChord(midiNotes);
        TxtRecognizedChord.Text = chordName;

        string notesText = string.Join(" – ", states.Select(x => MusicTheory.MidiToName(x.MidiNote, false)));
        GlobalTrebleStaff.SetNotes(midiNotes, $"Ручное зажатие: {chordName} ({notesText})");
    }

    private void StrumPresetChord(ChordDiagramPreset chord, bool downstroke)
    {
        var muted = new HashSet<int>(chord.MutedStrings);
        var stringNotes = new List<(int StringIndex, int MidiNote)>();

        foreach (var pos in chord.GuitarShape)
        {
            if (!muted.Contains(pos.StringIndex))
            {
                stringNotes.Add((pos.StringIndex, pos.MidiNote));
            }
        }

        if (stringNotes.Count == 0)
        {
            for (int i = 0; i < chord.MidiNotes.Length; i++)
            {
                stringNotes.Add((Math.Min(5, i), chord.MidiNotes[i]));
            }
        }

        TriggerGuitarStrum(stringNotes, downstroke);
    }

    private void TriggerGuitarStrum(IReadOnlyList<(int StringIndex, int MidiNote)> strings, bool downstroke)
    {
        if (strings.Count == 0) return;

        _playbackCts?.Cancel();
        _playbackCts?.Dispose();
        _playbackCts = new CancellationTokenSource();

        var timbre = GetSelectedGuitarTimbre();
        _ = _audio.StrumGuitarAsync(
            strings,
            downstroke,
            timbre,
            delayMs: 20,
            onStringPlucked: strIdx => Dispatcher.BeginInvoke(() => FreeGuitar.FlashString(strIdx)),
            ct: _playbackCts.Token);
    }

    private void PluckSingleGuitarString(int stringIndex)
    {
        var timbre = GetSelectedGuitarTimbre();
        int fret;

        if (_activeSong != null)
        {
            fret = _heldFretOffsets[stringIndex].Count > 0
                ? Math.Min(12, _guitarBaseFret + _heldFretOffsets[stringIndex].Max() + 1)
                : 0;
        }
        else if (_selectedGuitarChord != null)
        {
            var shapePos = _selectedGuitarChord.GuitarShape.FirstOrDefault(p => p.StringIndex == stringIndex);
            fret = shapePos != null ? shapePos.Fret : _guitarBaseFret;
        }
        else
        {
            if (!_isManualChordMode)
            {
                EnterManualChordMode();
            }
            fret = GetActiveFretForString(stringIndex);
        }

        int midi = MusicTheory.GuitarOpenStrings[stringIndex] + fret;
        _audio.NoteOn(midi, timbre, 0.88, guitarStringIndex: stringIndex);
        FreeGuitar.FlashString(stringIndex);

        if (_activeSong != null)
        {
            EvaluateSongInput(midi, new GuitarPosition(stringIndex, fret));
            return;
        }

        if (timbre == InstrumentTimbre.DrumKit)
        {
            string drum = MusicTheory.GetDrumName(midi);
            TxtGuitarLiveInfo.Text = $"Струна {6 - stringIndex} — {drum}";
            GlobalTrebleStaff.SetNotes(new[] { midi }, $"Ударные: {drum}");
        }
        else
        {
            TxtGuitarLiveInfo.Text = $"Щипок: струна {6 - stringIndex} ({MusicTheory.GuitarStringNames[stringIndex]}), лад {fret} — нота {MusicTheory.MidiToName(midi)} ({MusicTheory.MidiToRuName(midi)})";
            if (_selectedGuitarChord == null)
            {
                var allNotes = GetManualStringStates().Select(x => x.MidiNote).ToList();
                string chordName = MusicTheory.RecognizeChord(allNotes);
                TxtRecognizedChord.Text = chordName;
                GlobalTrebleStaff.SetNotes(allNotes, $"Ручное зажатие: {chordName} | Щипок: {MusicTheory.MidiToName(midi)}");
            }
        }
    }

    private InstrumentTimbre GetSelectedPianoTimbre()
    {
        int idx = ComboPianoTimbre.SelectedIndex;
        return idx >= 0 && idx < MusicTheory.AllTimbres.Length
            ? MusicTheory.AllTimbres[idx].Timbre
            : InstrumentTimbre.SteinwayGrand;
    }

    private InstrumentTimbre GetSelectedGuitarTimbre()
    {
        int idx = ComboGuitarTimbre.SelectedIndex;
        return idx >= 0 && idx < MusicTheory.AllTimbres.Length
            ? MusicTheory.AllTimbres[idx].Timbre
            : InstrumentTimbre.AcousticGuitar;
    }

    private void InitializeCourseFilters()
    {
        ComboModuleFilter.Items.Add("Все модули (120 уроков)");
        foreach (var mod in CurriculumRegistry.Modules)
        {
            ComboModuleFilter.Items.Add($"Модуль {mod.Id}: {mod.Title}");
        }
        ComboModuleFilter.SelectedIndex = 0;
    }

    private void SwitchTab(int tabIndex)
    {
        ReleaseAllHeldInputs();
        _activeTab = Math.Clamp(tabIndex, 0, 2);
        ViewLessonRunner.Visibility = Visibility.Collapsed;
        ViewCourse.Visibility = _activeTab == 0 ? Visibility.Visible : Visibility.Collapsed;
        ViewPiano.Visibility = _activeTab == 1 ? Visibility.Visible : Visibility.Collapsed;
        ViewGuitar.Visibility = _activeTab == 2 ? Visibility.Visible : Visibility.Collapsed;

        HighlightTabButton(BtnTabCourse, _activeTab == 0);
        HighlightTabButton(BtnTabPiano, _activeTab == 1);
        HighlightTabButton(BtnTabGuitar, _activeTab == 2);

        if (_activeSong != null)
        {
            HighlightCurrentSongStep();
        }
    }

    private static void HighlightTabButton(Button btn, bool active)
    {
        btn.Background = active
            ? new SolidColorBrush(Color.FromRgb(35, 41, 60))
            : Brushes.Transparent;
        btn.Foreground = active
            ? new SolidColorBrush(Color.FromRgb(241, 245, 249))
            : new SolidColorBrush(Color.FromRgb(148, 163, 184));
    }

    // =========================================================================
    // КУРС (120 УРОКОВ)
    // =========================================================================
    private void RefreshCourseView()
    {
        TxtXp.Text = $"{_settings.TotalXp} XP";
        TxtStreak.Text = $"{_settings.CurrentStreakDays} дн.";
        TxtProgressSummary.Text = $"Пройдено: {_settings.CompletedLessonIds.Count} / {CurriculumRegistry.TotalLessons}";

        var nextLesson = CurriculumRegistry.GetNextRecommendedLesson(_settings.CompletedLessonIds);
        BtnContinueLesson.Content = $"Урок {nextLesson.Id}: {nextLesson.Title}";

        CourseModulesPanel.Children.Clear();
        int filterIdx = ComboModuleFilter.SelectedIndex;

        foreach (var mod in CurriculumRegistry.Modules)
        {
            if (filterIdx > 0 && mod.Id != filterIdx) continue;

            int doneInMod = mod.Lessons.Count(l => _settings.CompletedLessonIds.Contains(l.Id));
            var accentColor = (Color)ColorConverter.ConvertFromString(mod.AccentHex);

            var modCard = new Border
            {
                Background = new SolidColorBrush(Color.FromRgb(22, 25, 34)),
                BorderBrush = new SolidColorBrush(Color.FromRgb(38, 44, 61)),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(10),
                Padding = new Thickness(16),
                Margin = new Thickness(0, 0, 0, 14)
            };

            var stack = new StackPanel();

            var headerGrid = new Grid { Margin = new Thickness(0, 0, 0, 10) };
            headerGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            headerGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var titleStack = new StackPanel();
            titleStack.Children.Add(new TextBlock
            {
                Text = $"МОДУЛЬ {mod.Id} — {mod.Title.ToUpperInvariant()}",
                FontSize = 12,
                FontWeight = FontWeights.Bold,
                Foreground = new SolidColorBrush(accentColor)
            });
            titleStack.Children.Add(new TextBlock
            {
                Text = mod.Description,
                FontSize = 12.5,
                Foreground = new SolidColorBrush(Color.FromRgb(148, 163, 184)),
                Margin = new Thickness(0, 3, 0, 0)
            });
            headerGrid.Children.Add(titleStack);

            var badge = new TextBlock
            {
                Text = $"{doneInMod} / {mod.Lessons.Count}",
                FontSize = 12,
                FontWeight = FontWeights.SemiBold,
                Foreground = new SolidColorBrush(Color.FromRgb(203, 213, 225)),
                VerticalAlignment = VerticalAlignment.Center
            };
            Grid.SetColumn(badge, 1);
            headerGrid.Children.Add(badge);
            stack.Children.Add(headerGrid);

            var lessonsWrap = new WrapPanel();
            foreach (var lesson in mod.Lessons)
            {
                bool completed = _settings.CompletedLessonIds.Contains(lesson.Id);
                bool isNext = lesson.Id == nextLesson.Id;

                var btn = BuildLessonTile(lesson, completed, isNext, accentColor);
                lessonsWrap.Children.Add(btn);
            }

            stack.Children.Add(lessonsWrap);
            modCard.Child = stack;
            CourseModulesPanel.Children.Add(modCard);
        }
    }

    private Button BuildLessonTile(LessonDefinition lesson, bool completed, bool isNext, Color accent)
    {
        var borderColor = isNext
            ? accent
            : completed
                ? Color.FromRgb(16, 185, 129)
                : Color.FromRgb(42, 48, 66);

        var content = new StackPanel { Width = 215 };

        var topRow = new Grid();
        topRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        topRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        topRow.Children.Add(new TextBlock
        {
            Text = $"Урок {lesson.Id}",
            FontSize = 11,
            FontWeight = FontWeights.Bold,
            Foreground = new SolidColorBrush(isNext ? accent : Color.FromRgb(148, 163, 184))
        });

        var statusIcon = new Path
        {
            Width = 13,
            Height = 13,
            Stretch = Stretch.Uniform,
            StrokeThickness = 1.8
        };
        if (completed)
        {
            statusIcon.Data = Geometry.Parse("M 2,8 L 6,12 L 14,3");
            statusIcon.Stroke = new SolidColorBrush(Color.FromRgb(16, 185, 129));
        }
        else if (isNext)
        {
            statusIcon.Data = Geometry.Parse("M 4,2 L 12,8 L 4,14 Z");
            statusIcon.Fill = new SolidColorBrush(accent);
        }
        else
        {
            statusIcon.Data = Geometry.Parse("M 4,2 L 12,8 L 4,14 Z");
            statusIcon.Fill = new SolidColorBrush(Color.FromRgb(90, 102, 124));
        }
        Grid.SetColumn(statusIcon, 1);
        topRow.Children.Add(statusIcon);
        content.Children.Add(topRow);

        content.Children.Add(new TextBlock
        {
            Text = lesson.Title,
            FontSize = 12.5,
            FontWeight = FontWeights.SemiBold,
            Foreground = new SolidColorBrush(Color.FromRgb(241, 245, 249)),
            TextTrimming = TextTrimming.CharacterEllipsis,
            Margin = new Thickness(0, 4, 0, 2)
        });

        content.Children.Add(new TextBlock
        {
            Text = lesson.Subtitle,
            FontSize = 11,
            Foreground = new SolidColorBrush(Color.FromRgb(120, 132, 152)),
            TextTrimming = TextTrimming.CharacterEllipsis
        });

        var btn = new Button
        {
            Content = content,
            Style = (Style)FindResource("DarkButton"),
            BorderBrush = new SolidColorBrush(borderColor),
            BorderThickness = new Thickness(isNext ? 1.8 : 1),
            Padding = new Thickness(10, 8, 10, 8),
            Margin = new Thickness(0, 0, 8, 8),
            IsEnabled = true,
            Tag = lesson
        };
        btn.Click += (_, _) => OpenLesson(lesson);
        return btn;
    }

    // =========================================================================
    // ДВИЖОК ПРОХОЖДЕНИЯ УРОКА
    // =========================================================================
    private void OpenLesson(LessonDefinition lesson)
    {
        ReleaseAllHeldInputs();
        _currentLesson = lesson;
        _currentExerciseIndex = 0;
        _mistakesInLesson = 0;
        _exerciseLocked = false;

        ViewCourse.Visibility = Visibility.Collapsed;
        ViewPiano.Visibility = Visibility.Collapsed;
        ViewGuitar.Visibility = Visibility.Collapsed;
        ViewLessonRunner.Visibility = Visibility.Visible;

        TxtLessonHeader.Text = $"Урок {lesson.Id}. {lesson.Title}";
        TxtTheoryTitle.Text = lesson.Title;
        TxtTheoryBody.Text = lesson.TheoryMarkdown;
        TxtLessonStepCounter.Text = "Теория";
        LessonProgressBar.Value = 10;

        BtnPlayLessonDemo.Visibility = lesson.DemoMidiNotes.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        PanelLessonTheory.Visibility = Visibility.Visible;
        PanelLessonExercise.Visibility = Visibility.Collapsed;
        PanelFeedback.Visibility = Visibility.Collapsed;

        if (lesson.DemoMidiNotes.Length > 0)
        {
            GlobalTrebleStaff.SetNotes(lesson.DemoMidiNotes);
        }
    }

    private void LoadCurrentExercise()
    {
        if (_currentLesson == null) return;
        if (_currentExerciseIndex >= _currentLesson.Exercises.Count)
        {
            CompleteCurrentLesson();
            return;
        }

        ReleaseAllHeldInputs();
        var ex = _currentLesson.Exercises[_currentExerciseIndex];
        _exerciseLocked = false;
        _recordedPianoSequence.Clear();
        _recordedPianoChord.Clear();
        LessonPiano.ClearAllHighlights();
        LessonGuitar.ClearAll();

        PanelLessonTheory.Visibility = Visibility.Collapsed;
        PanelLessonExercise.Visibility = Visibility.Visible;
        PanelFeedback.Visibility = Visibility.Collapsed;

        int total = _currentLesson.Exercises.Count;
        TxtLessonStepCounter.Text = $"Задание {_currentExerciseIndex + 1} из {total}";
        LessonProgressBar.Value = 15 + ((double)_currentExerciseIndex / total) * 85;

        TxtExercisePrompt.Text = ex.Prompt;
        TxtExerciseHint.Text = string.IsNullOrWhiteSpace(ex.Hint) ? string.Empty : $"Подсказка: {ex.Hint}";

        PanelExerciseAudioRow.Visibility = Visibility.Collapsed;
        PanelQuizOptions.Visibility = Visibility.Collapsed;
        PanelExercisePiano.Visibility = Visibility.Collapsed;
        PanelExerciseGuitar.Visibility = Visibility.Collapsed;

        switch (ex.Type)
        {
            case ExerciseType.Quiz:
                TxtExerciseTypeBadge.Text = "ТЕОРИЯ И ПОНИМАНИЕ";
                BuildQuizButtons(ex);
                break;

            case ExerciseType.EarRecognize:
                TxtExerciseTypeBadge.Text = "СЛУХОВОЙ ТРЕНАЖЁР";
                PanelExerciseAudioRow.Visibility = Visibility.Visible;
                BuildQuizButtons(ex);
                PlayAudioSafe(ex.TargetMidiNotes, ex.PlayAsChord, ex.AudioTimbre);
                break;

            case ExerciseType.PlayPianoNotes:
                TxtExerciseTypeBadge.Text = "ПРАКТИКА НА ПИАНИНО (ПОСЛЕДОВАТЕЛЬНОСТЬ)";
                PanelExercisePiano.Visibility = Visibility.Visible;
                LessonPiano.SetTargetNotes(ex.TargetMidiNotes);
                TxtPianoExerciseStatus.Text = $"Сыграйте {ex.TargetMidiNotes.Length} нот подряд. Сыграно: 0";
                break;

            case ExerciseType.PlayPianoChord:
                TxtExerciseTypeBadge.Text = "ПРАКТИКА НА ПИАНИНО (АККОРД)";
                PanelExercisePiano.Visibility = Visibility.Visible;
                LessonPiano.SetTargetNotes(ex.TargetMidiNotes);
                TxtPianoExerciseStatus.Text = "Нажмите все ноты аккорда (по очереди или одновременно) и нажмите «Проверить».";
                break;

            case ExerciseType.GuitarFretboard:
                TxtExerciseTypeBadge.Text = "ПРАКТИКА НА ГИТАРНОМ ГРИФЕ";
                PanelExerciseGuitar.Visibility = Visibility.Visible;
                TxtGuitarExerciseStatus.Text = $"Отметьте на грифе {ex.TargetGuitarPositions.Length} точек и нажмите «Проверить».";
                break;
        }
    }

    private void BuildQuizButtons(LessonExercise ex)
    {
        PanelQuizOptions.Children.Clear();
        PanelQuizOptions.Visibility = Visibility.Visible;

        for (int i = 0; i < ex.Options.Length; i++)
        {
            int optionIdx = i;
            var btn = new Button
            {
                Content = ex.Options[i],
                Style = (Style)FindResource("DarkButton"),
                HorizontalContentAlignment = HorizontalAlignment.Left,
                Padding = new Thickness(14, 10, 14, 10),
                Margin = new Thickness(0, 0, 0, 8)
            };
            btn.Click += (_, _) => EvaluateQuizAnswer(optionIdx);
            PanelQuizOptions.Children.Add(btn);
        }
    }

    private void EvaluateQuizAnswer(int selectedIndex)
    {
        if (_exerciseLocked || _currentLesson == null) return;
        var ex = _currentLesson.Exercises[_currentExerciseIndex];
        bool ok = selectedIndex == ex.CorrectOptionIndex;
        ShowExerciseFeedback(ok, ex.Explanation);
    }

    private void OnCheckExerciseClick(object sender, RoutedEventArgs e)
    {
        if (_exerciseLocked || _currentLesson == null) return;
        var ex = _currentLesson.Exercises[_currentExerciseIndex];
        bool ok = false;

        if (ex.Type == ExerciseType.PlayPianoNotes)
        {
            ok = _recordedPianoSequence.Count == ex.TargetMidiNotes.Length &&
                 _recordedPianoSequence.Zip(ex.TargetMidiNotes, (a, b) => a % 12 == b % 12).All(x => x);
        }
        else if (ex.Type == ExerciseType.PlayPianoChord)
        {
            ok = MusicTheory.SamePitchClasses(_recordedPianoChord, ex.TargetMidiNotes);
        }
        else if (ex.Type == ExerciseType.GuitarFretboard)
        {
            var selected = new HashSet<(int, int)>(LessonGuitar.SelectedPositions.Select(p => (p.StringIndex, p.Fret)));
            var target = new HashSet<(int, int)>(ex.TargetGuitarPositions.Select(p => (p.StringIndex, p.Fret)));
            ok = selected.SetEquals(target);
        }

        ShowExerciseFeedback(ok, ex.Explanation);
    }

    private void ShowExerciseFeedback(bool isCorrect, string explanation)
    {
        if (isCorrect)
        {
            _exerciseLocked = true;
            PanelFeedback.Background = new SolidColorBrush(Color.FromRgb(16, 40, 34));
            PanelFeedback.BorderBrush = new SolidColorBrush(Color.FromRgb(16, 185, 129));
            TxtFeedbackTitle.Text = "Верно!";
            TxtFeedbackTitle.Foreground = new SolidColorBrush(Color.FromRgb(52, 211, 153));
            TxtFeedbackBody.Text = explanation;
            BtnNextExercise.Visibility = Visibility.Visible;
            BtnNextExercise.Content = _currentLesson != null && _currentExerciseIndex == _currentLesson.Exercises.Count - 1
                ? "Завершить урок"
                : "Далее";
        }
        else
        {
            _mistakesInLesson++;
            PanelFeedback.Background = new SolidColorBrush(Color.FromRgb(45, 22, 26));
            PanelFeedback.BorderBrush = new SolidColorBrush(Color.FromRgb(239, 68, 68));
            TxtFeedbackTitle.Text = "Попробуйте ещё раз";
            TxtFeedbackTitle.Foreground = new SolidColorBrush(Color.FromRgb(248, 113, 113));
            TxtFeedbackBody.Text = "Сверьтесь с подсказкой выше и повторите попытку.";
            BtnNextExercise.Visibility = Visibility.Collapsed;
        }

        PanelFeedback.Visibility = Visibility.Visible;
    }

    private void CompleteCurrentLesson()
    {
        if (_currentLesson == null) return;
        int stars = _mistakesInLesson == 0 ? 3 : _mistakesInLesson <= 2 ? 2 : 1;
        SettingsService.RegisterLessonCompletion(_settings, _currentLesson.Id, _currentLesson.XpReward, stars);

        _currentLesson = null;
        SwitchTab(0);
        RefreshCourseView();
    }

    // =========================================================================
    // ОБРАБОТЧИКИ ПИАНИНО, ГИТАРЫ И КЛАВИАТУРЫ ПК
    // =========================================================================
    private void OnFreePianoNotePressed(int midi)
    {
        var timbre = GetSelectedPianoTimbre();
        _audio.NoteOn(midi, timbre);

        if (_activeSong != null)
        {
            EvaluateSongInput(midi, null);
            return;
        }

        if (timbre == InstrumentTimbre.DrumKit)
        {
            string drum = MusicTheory.GetDrumName(midi);
            TxtPianoLiveInfo.Text = $"Ударные: {drum} — клавиша {MusicTheory.MidiToName(midi)}";
            GlobalTrebleStaff.SetNotes(new[] { midi }, $"Ударные: {drum}");
        }
        else
        {
            TxtPianoLiveInfo.Text = $"Нота: {MusicTheory.MidiToName(midi)} ({MusicTheory.MidiToRuName(midi)}) — {MusicTheory.MidiToFrequency(midi):F1} Гц";
            GlobalTrebleStaff.SetNotes(new[] { midi });
        }
    }

    private void OnFreePianoNoteReleased(int midi) => _audio.NoteOff(midi);

    private void OnLessonPianoNotePressed(int midi)
    {
        _audio.NoteOn(midi, GetSelectedPianoTimbre());
        GlobalTrebleStaff.SetNotes(new[] { midi });
        if (_exerciseLocked || _currentLesson == null) return;

        var ex = _currentLesson.Exercises[_currentExerciseIndex];
        if (ex.Type == ExerciseType.PlayPianoNotes)
        {
            _recordedPianoSequence.Add(midi);
            string list = string.Join(" – ", _recordedPianoSequence.Select(n => MusicTheory.MidiToName(n, false)));
            TxtPianoExerciseStatus.Text = $"Сыграно ({_recordedPianoSequence.Count}/{ex.TargetMidiNotes.Length}): {list}";
            GlobalTrebleStaff.SetNotes(_recordedPianoSequence);
        }
        else if (ex.Type == ExerciseType.PlayPianoChord)
        {
            _recordedPianoChord.Add(midi);
            string list = string.Join(" + ", _recordedPianoChord.OrderBy(n => n).Select(n => MusicTheory.MidiToName(n, false)));
            TxtPianoExerciseStatus.Text = $"Набранные ноты: {list}";
            GlobalTrebleStaff.SetNotes(_recordedPianoChord);
        }
    }

    private void OnLessonPianoNoteReleased(int midi) => _audio.NoteOff(midi);

    private void OnFreeGuitarClicked(GuitarPosition pos)
    {
        int midi = pos.MidiNote;
        var timbre = GetSelectedGuitarTimbre();
        _audio.NoteOn(midi, timbre, 0.85, guitarStringIndex: pos.StringIndex);

        if (_activeSong != null)
        {
            EvaluateSongInput(midi, pos);
            return;
        }

        if (timbre == InstrumentTimbre.DrumKit)
        {
            string drum = MusicTheory.GetDrumName(midi);
            TxtGuitarLiveInfo.Text = $"Струна {6 - pos.StringIndex}, лад {pos.Fret} — {drum}";
            GlobalTrebleStaff.SetNotes(new[] { midi }, $"Ударные: {drum}");
        }
        else
        {
            TxtGuitarLiveInfo.Text = $"Струна {6 - pos.StringIndex}, лад {pos.Fret} — нота {MusicTheory.MidiToName(midi)} ({MusicTheory.MidiToRuName(midi)})";
            if (_selectedGuitarChord == null && !_isManualChordMode)
            {
                TxtRecognizedChord.Text = $"{MusicTheory.MidiToName(midi)} (лад {pos.Fret})";
                GlobalTrebleStaff.SetNotes(new[] { midi });
            }
            else if (_isManualChordMode)
            {
                var notes = GetManualStringStates().Select(x => x.MidiNote).ToList();
                GlobalTrebleStaff.SetNotes(notes);
            }
            else
            {
                GlobalTrebleStaff.SetNotes(new[] { midi });
            }
        }
    }

    private void OnLessonGuitarClicked(GuitarPosition pos)
    {
        _audio.NoteOn(pos.MidiNote, GetSelectedGuitarTimbre(), 0.85, guitarStringIndex: pos.StringIndex);
        GlobalTrebleStaff.SetNotes(LessonGuitar.SelectedPositions.Select(p => p.MidiNote));
        if (_currentLesson == null) return;
        var ex = _currentLesson.Exercises[_currentExerciseIndex];
        TxtGuitarExerciseStatus.Text = $"Выбрано точек: {LessonGuitar.SelectedPositions.Count} из {ex.TargetGuitarPositions.Length}";
    }

    private static Key ResolvePhysicalKey(KeyEventArgs e)
    {
        if (e.Key == Key.System) return e.SystemKey;
        if (e.Key == Key.ImeProcessed && e.ImeProcessedKey != Key.None) return e.ImeProcessedKey;
        return e.Key;
    }

    private void OnWindowKeyDown(object sender, KeyEventArgs e)
    {
        Key actualKey = ResolvePhysicalKey(e);

        // 1. Управление гитарой на вкладке «Гитара»
        if (ViewGuitar.Visibility == Visibility.Visible)
        {
            if (actualKey is Key.OemPlus or Key.Add)
            {
                e.Handled = true;
                ShiftGuitarBaseFret(1);
                return;
            }
            if (actualKey is Key.OemMinus or Key.Subtract)
            {
                e.Handled = true;
                ShiftGuitarBaseFret(-1);
                return;
            }

            if (actualKey == Key.Space)
            {
                e.Handled = true;
                if (!e.IsRepeat && _heldKeys.Add(actualKey))
                {
                    if (_activeSong != null && !_songCompleted && _songStepIndex < _activeSong.Steps.Count)
                    {
                        var st = _activeSong.Steps[_songStepIndex];
                        if (st.IsChord)
                            EvaluateSongGuitarStrum(downstroke: true);
                        else
                            PluckSingleGuitarString(st.PrimaryGuitarPos.StringIndex);
                    }
                    else
                    {
                        PlayCurrentGuitarTarget(downstroke: true);
                    }
                }
                return;
            }

            if (actualKey is Key.Down or Key.Up)
            {
                e.Handled = true;
                if (!e.IsRepeat && _heldKeys.Add(actualKey))
                {
                    bool down = actualKey == Key.Down;
                    if (_activeSong != null && !_songCompleted && _songStepIndex < _activeSong.Steps.Count)
                    {
                        EvaluateSongGuitarStrum(down);
                    }
                    else
                    {
                        PlayCurrentGuitarTarget(down);
                    }
                }
                return;
            }

            if (_guitarFretKeyMap.TryGetValue(actualKey, out var cell))
            {
                e.Handled = true;
                if (e.IsRepeat || !_heldKeys.Add(actualKey)) return;

                _heldFretOffsets[cell.StringIndex].Add(cell.FretOffset);
                if (_activeSong == null)
                {
                    EnterManualChordMode();
                }
                return;
            }

            if (_guitarPluckKeyMap.TryGetValue(actualKey, out int stringIdx))
            {
                e.Handled = true;
                if (e.IsRepeat || !_heldKeys.Add(actualKey)) return;

                PluckSingleGuitarString(stringIdx);
                return;
            }
        }

        // 2. Управление пианино с клавиатуры (без залипания подсветки)
        bool pianoVisible = ViewPiano.Visibility == Visibility.Visible ||
                         (ViewLessonRunner.Visibility == Visibility.Visible && PanelExercisePiano.Visibility == Visibility.Visible);
        if (!pianoVisible) return;

        if (ViewPiano.Visibility == Visibility.Visible)
        {
            if (actualKey is Key.OemPlus or Key.Add)
            {
                e.Handled = true;
                ShiftPianoOctave(1);
                return;
            }
            if (actualKey is Key.OemMinus or Key.Subtract)
            {
                e.Handled = true;
                ShiftPianoOctave(-1);
                return;
            }
        }

        if (!_keyToOffset.TryGetValue(actualKey, out int offset)) return;

        e.Handled = true;
        if (e.IsRepeat || _heldPianoNotes.ContainsKey(actualKey)) return;

        _heldKeys.Add(actualKey);
        int baseMidi = (_activeTab == 1 ? _settings.PianoBaseOctave : 3) * 12 + 12;
        int midi = baseMidi + offset;
        _heldPianoNotes[actualKey] = midi;
        _pianoKeyWatchdog.Start();

        if (ViewLessonRunner.Visibility == Visibility.Visible)
        {
            LessonPiano.SetExternalNoteState(midi, true);
            OnLessonPianoNotePressed(midi);
        }
        else
        {
            FreePiano.SetExternalNoteState(midi, true);
            OnFreePianoNotePressed(midi);
        }
    }

    private void OnWindowKeyUp(object sender, KeyEventArgs e)
    {
        Key actualKey = ResolvePhysicalKey(e);
        _heldKeys.Remove(actualKey);

        if (_guitarFretKeyMap.TryGetValue(actualKey, out var cell))
        {
            e.Handled = true;
            _heldFretOffsets[cell.StringIndex].Remove(cell.FretOffset);
            if (_isManualChordMode && _activeSong == null)
            {
                UpdateManualGuitarVisualization();
            }
            return;
        }

        if (_heldPianoNotes.Remove(actualKey, out int heldMidi))
        {
            e.Handled = true;
            FreePiano.SetExternalNoteState(heldMidi, false);
            LessonPiano.SetExternalNoteState(heldMidi, false);
            _audio.NoteOff(heldMidi);
        }
        else if (_keyToOffset.TryGetValue(actualKey, out int offset))
        {
            int baseMidi = (_activeTab == 1 ? _settings.PianoBaseOctave : 3) * 12 + 12;
            int midi = baseMidi + offset;
            FreePiano.SetExternalNoteState(midi, false);
            LessonPiano.SetExternalNoteState(midi, false);
            _audio.NoteOff(midi);
        }
    }

    private void PlayCurrentGuitarTarget(bool downstroke)
    {
        if (_selectedGuitarChord != null)
        {
            StrumPresetChord(_selectedGuitarChord, downstroke);
            return;
        }

        if (_isManualChordMode)
        {
            var states = GetManualStringStates();
            var list = states.Select(x => (x.StringIndex, x.MidiNote)).ToList();
            TriggerGuitarStrum(list, downstroke);
            return;
        }

        var clicked = FreeGuitar.LastClickedPosition;
        if (clicked != null)
        {
            int midi = clicked.MidiNote;
            _audio.NoteOn(midi, GetSelectedGuitarTimbre(), 0.88, guitarStringIndex: clicked.StringIndex);
            FreeGuitar.FlashString(clicked.StringIndex);
            GlobalTrebleStaff.SetNotes(new[] { midi });
        }
        else
        {
            var states = GetManualStringStates();
            TriggerGuitarStrum(states.Select(x => (x.StringIndex, x.MidiNote)).ToList(), downstroke);
        }
    }

    private void UpdateKeyboardHintMaps()
    {
        var freeMap = new Dictionary<int, string>();
        var lessonMap = new Dictionary<int, string>();
        int freeBase = (_settings.PianoBaseOctave + 1) * 12;
        int lessonBase = 48;

        foreach (var kv in _keyToOffset)
        {
            string label = kv.Key.ToString().Replace("D", string.Empty);
            freeMap[freeBase + kv.Value] = label;
            lessonMap[lessonBase + kv.Value] = label;
        }
        FreePiano.SetKeyboardHints(freeMap);
        LessonPiano.SetKeyboardHints(lessonMap);
        TxtOctaveLabel.Text = $"C{_settings.PianoBaseOctave}–C{_settings.PianoBaseOctave + 3}";
    }

    // =========================================================================
    // ВСПОМОГАТЕЛЬНЫЕ КНОПКИ, МЕТРОНОМ И АУДИО
    // =========================================================================
    private void PlayAudioSafe(int[] notes, bool asChord, InstrumentTimbre timbre)
    {
        if (notes.Length > 0)
        {
            GlobalTrebleStaff.SetNotes(notes);
        }
        _playbackCts?.Cancel();
        _playbackCts?.Dispose();
        _playbackCts = new CancellationTokenSource();
        _ = _audio.PlaySequenceAsync(notes, asChord, timbre, _playbackCts.Token);
    }

    private void UpdateMetronomeInterval()
    {
        _metronomeTimer.Interval = TimeSpan.FromMilliseconds(60000.0 / _bpm);
        TxtBpm.Text = $"{_bpm} BPM";
    }

    private void OnMetronomeTick(object? sender, EventArgs e)
    {
        bool accent = _metronomeBeat % 4 == 0;
        _audio.PlayMetronomeClick(accent);
        _metronomeBeat = (_metronomeBeat + 1) % 4;
    }

    private void OnMetronomeToggleClick(object sender, RoutedEventArgs e)
    {
        _metronomeRunning = !_metronomeRunning;
        if (_metronomeRunning)
        {
            _metronomeBeat = 0;
            _metronomeTimer.Start();
            MetronomeIcon.Stroke = new SolidColorBrush(Color.FromRgb(99, 102, 241));
            TxtBpm.Foreground = new SolidColorBrush(Color.FromRgb(241, 245, 249));
        }
        else
        {
            _metronomeTimer.Stop();
            MetronomeIcon.Stroke = new SolidColorBrush(Color.FromRgb(148, 163, 184));
            TxtBpm.Foreground = new SolidColorBrush(Color.FromRgb(148, 163, 184));
        }
    }

    private void OnBpmDownClick(object sender, RoutedEventArgs e) { _bpm = Math.Max(40, _bpm - 8); UpdateMetronomeInterval(); }
    private void OnBpmUpClick(object sender, RoutedEventArgs e) { _bpm = Math.Min(220, _bpm + 8); UpdateMetronomeInterval(); }

    private void OnVolumeChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_settings == null) return;
        _audio.MasterVolume = e.NewValue;
        _settings.MasterVolume = e.NewValue;
    }

    private void OnTabCourseClick(object sender, RoutedEventArgs e) => SwitchTab(0);
    private void OnTabPianoClick(object sender, RoutedEventArgs e) => SwitchTab(1);
    private void OnTabGuitarClick(object sender, RoutedEventArgs e) => SwitchTab(2);
    private void OnMinimizeClick(object sender, RoutedEventArgs e) => WindowState = WindowState.Minimized;
    private void OnCloseClick(object sender, RoutedEventArgs e) => Close();
    private void OnModuleFilterChanged(object sender, SelectionChangedEventArgs e) => RefreshCourseView();

    private void OnContinueNextLessonClick(object sender, RoutedEventArgs e) =>
        OpenLesson(CurriculumRegistry.GetNextRecommendedLesson(_settings.CompletedLessonIds));

    private void OnExitLessonClick(object sender, RoutedEventArgs e)
    {
        _playbackCts?.Cancel();
        _currentLesson = null;
        SwitchTab(0);
    }

    private void OnPlayLessonDemoClick(object sender, RoutedEventArgs e)
    {
        if (_currentLesson != null)
            PlayAudioSafe(_currentLesson.DemoMidiNotes, _currentLesson.DemoAsChord, _currentLesson.DemoTimbre);
    }

    private void OnStartPracticeClick(object sender, RoutedEventArgs e) => LoadCurrentExercise();

    private void OnReplayExerciseAudioClick(object sender, RoutedEventArgs e)
    {
        if (_currentLesson == null) return;
        var ex = _currentLesson.Exercises[_currentExerciseIndex];
        PlayAudioSafe(ex.TargetMidiNotes, ex.PlayAsChord, ex.AudioTimbre);
    }

    private void OnResetExerciseInputClick(object sender, RoutedEventArgs e)
    {
        _recordedPianoSequence.Clear();
        _recordedPianoChord.Clear();
        LessonGuitar.ClearSelection();
        TxtPianoExerciseStatus.Text = "Ввод сброшен. Сыграйте заново.";
        TxtGuitarExerciseStatus.Text = "Точки очищены.";
    }

    private void OnNextExerciseClick(object sender, RoutedEventArgs e)
    {
        _currentExerciseIndex++;
        LoadCurrentExercise();
    }

    private void OnPianoTimbreChanged(object sender, SelectionChangedEventArgs e)
    {
        if (ComboPianoTimbre.SelectedIndex >= 0)
            _settings.PreferredTimbre = GetSelectedPianoTimbre();
    }

    private void OnGuitarTimbreChanged(object sender, SelectionChangedEventArgs e)
    {
        if (ComboGuitarTimbre.SelectedIndex >= 0)
            _settings.PreferredGuitarTimbre = GetSelectedGuitarTimbre();
    }

 private void OnOctaveDownClick(object sender, RoutedEventArgs e) => ShiftPianoOctave(-1);
 private void OnOctaveUpClick(object sender, RoutedEventArgs e) => ShiftPianoOctave(1);

    private void OnPianoScaleChanged(object sender, SelectionChangedEventArgs e)
    {
        if (ComboPianoScaleType.SelectedIndex <= 0 || ComboPianoScaleRoot.SelectedIndex < 0)
        {
            FreePiano.SetHighlightedNotes(null);
            return;
        }

        string scaleName = ComboPianoScaleType.SelectedItem?.ToString() ?? string.Empty;
        if (!MusicTheory.ScaleIntervals.TryGetValue(scaleName, out var intervals)) return;

        int rootPc = ComboPianoScaleRoot.SelectedIndex;
        var highlighted = new List<int>();
        for (int oct = 1; oct <= 7; oct++)
        {
            int rootMidi = (oct + 1) * 12 + rootPc;
            foreach (int iv in intervals) highlighted.Add(rootMidi + iv);
        }
        FreePiano.SetHighlightedNotes(highlighted, rootPc);
    }

    private void OnClearPianoHighlightClick(object sender, RoutedEventArgs e)
    {
        ComboPianoScaleType.SelectedIndex = 0;
        FreePiano.ClearAllHighlights();
    }

    private void ShiftGuitarBaseFret(int delta)
    {
        _guitarBaseFret = Math.Clamp(_guitarBaseFret + delta, 0, 5);
        FreeGuitar.BaseFret = _guitarBaseFret;
        TxtBaseFretLabel.Text = $"{_guitarBaseFret + 1}–{_guitarBaseFret + 7}";
        if (_activeSong != null) RebuildSongQteTracks();
        else if (_isManualChordMode) UpdateManualGuitarVisualization();
    }

    private void OnBaseFretDownClick(object sender, RoutedEventArgs e) => ShiftGuitarBaseFret(-1);
    private void OnBaseFretUpClick(object sender, RoutedEventArgs e) => ShiftGuitarBaseFret(1);

    private void OnActivateManualChordModeClick(object sender, RoutedEventArgs e)
    {
        if (_activeSong != null) StopSongMode();
        EnterManualChordMode();
    }

    private void OnStrumSelectedChordClick(object sender, RoutedEventArgs e)
    {
        if (_activeSong != null && !_songCompleted && _songStepIndex < _activeSong.Steps.Count)
        {
            var st = _activeSong.Steps[_songStepIndex];
            if (st.IsChord)
                EvaluateSongGuitarStrum(downstroke: true);
            else
                PluckSingleGuitarString(st.PrimaryGuitarPos.StringIndex);
            return;
        }
        PlayCurrentGuitarTarget(downstroke: true);
    }

    private void OnClearGuitarBoardClick(object sender, RoutedEventArgs e)
    {
        if (_activeSong != null)
        {
            StopSongMode();
        }
        _selectedGuitarChord = null;
        _isManualChordMode = false;
        for (int s = 0; s < 6; s++) _heldFretOffsets[s].Clear();
        FreeGuitar.ClearAll();
        UpdateChordButtonsHighlight(null);
        UpdateManualModeBadgeVisual();
        TxtRecognizedChord.Text = "—";
        TxtGuitarLiveInfo.Text = "Гриф очищен. Нажмите клавиши ладов или выберите аккорд.";
    }

    private void OnAutoShiftChanged(object sender, RoutedEventArgs e)
 {
     if (_settings == null || sender is not CheckBox cb) return;

     bool enabled = cb.IsChecked == true;
     _settings.AutoShiftWindow = enabled;

     if (ChkAutoShiftPiano != null && ChkAutoShiftPiano.IsChecked != enabled)
         ChkAutoShiftPiano.IsChecked = enabled;
     if (ChkAutoShiftGuitar != null && ChkAutoShiftGuitar.IsChecked != enabled)
         ChkAutoShiftGuitar.IsChecked = enabled;

     if (enabled && _activeSong != null && !_songCompleted && _songStepIndex < _activeSong.Steps.Count)
     {
         if (TryAutoShiftWindowForStep(_activeSong.Steps[_songStepIndex]))
         {
             RebuildSongQteTracks();
         }
     }
 }

 private bool TryAutoShiftWindowForStep(SongNoteStep step)
 {
     if (!_settings.AutoShiftWindow) return false;
     bool changed = false;

     // 1. Автосдвиг октавы пианино: если не все ноты шага помещаются в текущее окно [baseMidi .. baseMidi + 24],
     // ищем ближайшее окно октавы, куда помещаются ВСЕ ноты данного шага.
     int currBaseMidi = (_settings.PianoBaseOctave + 1) * 12;
     bool pianoFitsCurrent = step.MidiNotes.All(m => m >= currBaseMidi && m <= currBaseMidi + 24);
     if (!pianoFitsCurrent)
     {
         int bestOct = -1;
         int bestDist = int.MaxValue;
         for (int oct = 1; oct <= 5; oct++)
         {
             int candMin = (oct + 1) * 12;
             int candMax = candMin + 24;
             if (step.MidiNotes.All(m => m >= candMin && m <= candMax))
             {
                 int dist = Math.Abs(oct - _settings.PianoBaseOctave);
                 if (dist < bestDist)
                 {
                     bestDist = dist;
                     bestOct = oct;
                 }
             }
         }

         if (bestOct >= 1 && bestOct != _settings.PianoBaseOctave)
         {
             _settings.PianoBaseOctave = bestOct;
             FreePiano.SetOctaveRange(bestOct, 3);
             UpdateKeyboardHintMaps();
             changed = true;
         }
     }

     // 2. Автосдвиг гитарного грифа (на 5-й лад / возврат): сдвигаем только если текущее окно не вмещает шаг,
     // а в новое окно помещаются ВСЕ клавиши данного шага.
     if (!AllGuitarPositionsFitInWindow(step.GuitarPositions, _guitarBaseFret))
     {
         bool needsHigher = step.GuitarPositions.Any(p => p.Fret > 0 && p.Fret > _guitarBaseFret + 7);
         int[] candidates = needsHigher
             ? new[] { 5, 4, 3, 2, 1, 0 }
             : new[] { 0, 1, 2, 3, 4, 5 };

         foreach (int candBase in candidates)
         {
             if (candBase == _guitarBaseFret) continue;
             if (AllGuitarPositionsFitInWindow(step.GuitarPositions, candBase))
             {
                 _guitarBaseFret = candBase;
                 FreeGuitar.BaseFret = _guitarBaseFret;
                 TxtBaseFretLabel.Text = $"{_guitarBaseFret + 1}–{_guitarBaseFret + 7}";
                 changed = true;
                 break;
             }
         }
     }

     return changed;
 }

 private static bool AllGuitarPositionsFitInWindow(IReadOnlyList<GuitarPosition> positions, int baseFret)
 {
     foreach (var pos in positions)
     {
         if (pos.Fret == 0) continue; // Открытая струна доступна в любой позиции
         int offset = pos.Fret - (baseFret + 1);
         if (offset < 0 || offset >= 7) return false;
         if (string.IsNullOrEmpty(MusicTheory.GuitarKeyboardGridLabels[pos.StringIndex, offset]))
         {
             return false;
         }
     }
     return true;
 }
 
 private void ShiftPianoOctave(int delta)
 {
     int next = Math.Clamp(_settings.PianoBaseOctave + delta, 1, 5);
     if (next == _settings.PianoBaseOctave) return;

     _settings.PianoBaseOctave = next;
     FreePiano.SetOctaveRange(_settings.PianoBaseOctave, 3);
     UpdateKeyboardHintMaps();
     if (_activeSong != null) RebuildSongQteTracks();
 }


}