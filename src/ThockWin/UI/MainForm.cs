using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using ThockWin.Core;
using ThockWin.Core.Audio;

namespace ThockWin.UI
{
    public sealed class MainForm : Form
    {
        private readonly AppCore _core;
        private bool _startMinimized;
        private readonly string _startupCommand;   // "" | "show" | "set:<id>" | "toggle"
        private NotifyIcon _tray;
        private ContextMenuStrip _trayMenu;
        private System.Windows.Forms.Timer _tick;
        private System.Windows.Forms.Timer _cmdTimer;
        private System.Windows.Forms.Timer _mediaTimer;

        // Header
        private Label _statusLabel;
        private Button _toggleButton;
        private Button _pauseButton;
        private Label _lastKeyLabel;

        // Tabs
        private Panel _tabHost, _tabBar, _currentTab;
        private readonly List<Button> _tabButtons = new List<Button>();
        private Panel _tabKeyboard, _tabMouse, _tabSound, _tabRegistry, _tabAbout;
        private Panel _kbList, _mouseList, _regList;
        private readonly List<Control> _kbCards = new List<Control>();
        private readonly List<Control> _mouseCards = new List<Control>();
        private TextBox _kbSearch;
        private readonly List<(Button openBtn, Button impBtn, Panel panel)> _packControls = new List<(Button, Button, Panel)>();
        private Panel _regTop;
        private Button _installAllBtn, _uninstallAllBtn;
        private bool _devicesLoaded;

        // Sound tab
        private DarkSlider _master, _kbVol, _mouseVol, _pitch, _spread;
        private Label _masterVal, _kbVolVal, _mouseVolVal, _pitchVal, _spreadVal;
        private DarkCheckBox _chkMouse, _chkSoft, _chkMods, _chkRapid, _chkMusic, _chkMic, _chkSpatial, _chkAutoStart, _chkHeadphones;
        private DarkSelect _cmbBuffer, _cmbIdle, _cmbDevice;
        private Panel _soundPanel;
        private LinkLabel _verLink, _regLink;
        private Label _aboutUpdate;

        // Registry
        private SoundpackRegistry _registry;
        private RegistryManifest _manifest;
        private Label _regStatus;
        private readonly Dictionary<string, Button> _installButtons = new Dictionary<string, Button>();
        private readonly HashSet<string> _installing = new HashSet<string>();

        // About
        private Label _aboutDiag;

        private bool _loadingUi;
        private bool _exiting;
        private float _scale = 1f;
        // Guard against the minimize→tray handler firing on spurious Resize/Minimized events
        // (DPI relayout, Show() on a still-minimized form, etc.) which would hide the window
        // before the user ever sees it. Set true once the form has actually been shown.
        private bool _everShown;
        private DateTime _lastShowTime = DateTime.MinValue;
        private PipeServer _pipe;
        private GlobalHotkey _hotkey;

        public MainForm(bool startMinimized, string startupCommand = "")
        {
            Log.Info($"MainForm ctor: startMinimized={startMinimized}");
            _startMinimized = startMinimized;
            _startupCommand = startupCommand ?? "";
            // All coordinates below are designed at 96 DPI. GDI+ already renders point-sized
            // fonts at the real monitor DPI, so instead of relying on WinForms' auto-scale
            // (which makes AutoScaleDimensions equal to Current and a no-op here), we scale
            // control bounds ourselves by DeviceDpi / 96 right after building the UI.
            AutoScaleMode = AutoScaleMode.None;
            Text = "Thock for Windows";
            Width = 980;
            Height = 680;
            MinimumSize = new Size(820, 560);
            BackColor = Theme.Bg;
            ForeColor = Theme.Text;
            Font = Theme.Font;
            Icon = LoadIcon();
            DoubleBuffered = true;

            _core = new AppCore();
            BuildUi();
            BuildTray();
            LoadSettingsIntoUi();
            RefreshPackLists();
            UpdateStatus();
            _core.ApplySettingsToEngine();

            // Scale the whole tree by the monitor DPI once, then force the layout so every
            // docked panel gets its final size before the first fill pass.
            float dpiScale = DeviceDpi / 96f;
            if (dpiScale <= 0) dpiScale = 1f;
            _scale = dpiScale;
            if (Math.Abs(dpiScale - 1f) > 0.01f)
            {
                SuspendLayout();
                Scale(new SizeF(dpiScale, dpiScale));
                MinimumSize = new Size((int)(820 * dpiScale), (int)(560 * dpiScale));
                ResumeLayout(false);
            }
            PerformLayout();
            ResizeControls();
            StartPosition = FormStartPosition.CenterScreen;
            ApplySavedWindowBounds();   // only switches to Manual + saved Location when the rect is on a screen

            NativeTheme.EnableDark(this);
            HandleCreated += (s, e) => NativeTheme.EnableDark(this);

            _core.StateChanged += () => SafeUi(() => { RefreshPackLists(); LoadSettingsIntoUi(); UpdateStatus(); });
            _core.KeyPlayed += (name, down) => SafeUi(() => { _lastKeyLabel.Text = (down ? "▼ " : "▲ ") + name; });

            // One-time first-run setup: on a fresh %APPDATA%\ThockWin install Alpaca + Orochi V2
            // so the app produces sound (and the Library tab has content) immediately.
            Shown += (s, e) =>
            {
                if (_core.Settings.FirstRunDone) return;
                Task.Run(() =>
                {
                    bool changed = _core.TryFirstRunSetup();
                    if (changed) SafeUi(() => { RefreshPackLists(); UpdateStatus(); _ = LoadRegistryAsync(); });
                });
            };

            Load += (s, e) =>
            {
                InitRuntime();
                Log.Info($"UI Load: startMinimized={_startMinimized} visible={Visible} windowState={WindowState}");
                // For a normal (non-minimized) launch, make sure the window is actually shown.
                // Some DPI/relayout sequences can leave the form created-but-hidden; force Show()
                // so the user always sees the window on a plain double-click launch.
                if (!_startMinimized && !Visible)
                {
                    ShowInTaskbar = true;
                    Show();
                    WindowState = FormWindowState.Normal;
                    Activate();
                    Log.Info($"UI Load: forced Show() -> visible={Visible}");
                }
            };
            FormClosing += OnFormClosing;
            Resize += (s, e) =>
            {
                // Only minimise-to-tray when the user actually minimises an already-shown window.
                // Spurious Minimized events (DPI relayout, Show() of a still-minimized form) must
                // not hide the window before the user ever sees it.
                if (!_showingFromTray && _everShown && WindowState == FormWindowState.Minimized) HideToTray();
                ResizeControls();
            };
            Shown += (s, e) => { _everShown = true; _lastShowTime = DateTime.Now; };
            Move += (s, e) => SaveWindowBounds();

            _tick = new System.Windows.Forms.Timer { Interval = 1000 };
            int tickCount = 0;
            _tick.Tick += (s, e) =>
            {
                UpdateStatus();
                // Release the audio device after the idle timeout (Thock's idleTimeoutSeconds)
                try { _core.Engine.StopIfIdle(_core.Settings.IdleTimeoutSeconds); } catch (Exception) { }
                // Re-arm the low-level hooks once a minute in case Windows dropped them (sleep/resume)
                if (++tickCount % 60 == 0) { try { _core.Hook.HealthCheck(); } catch (Exception) { } }
            };
            _tick.Start();

            _mediaTimer = new System.Windows.Forms.Timer { Interval = 1500 };
            _mediaTimer.Tick += (s, e) =>
            {
                // Keep auto-mute fresh even when no keys are pressed
                _core.Engine.AutoMuted = _core.Paused || _core.GetEffectiveAutoMute() != null;
            };
            _mediaTimer.Start();

            _cmdTimer = new System.Windows.Forms.Timer { Interval = 500 };
            _cmdTimer.Tick += (s, e) => PollCommandFiles();
            _cmdTimer.Start();
        }

        private static Icon LoadIcon()
        {
            try
            {
                var asm = typeof(MainForm).Assembly;
                using var st = asm.GetManifestResourceStream("ThockWin.Resources.thock.ico");
                if (st != null) return new Icon(st);
            }
            catch (Exception) { }
            try
            {
                string exe = Process.GetCurrentProcess().MainModule?.FileName;
                if (exe != null) return Icon.ExtractAssociatedIcon(exe);
            }
            catch (Exception) { }
            return SystemIcons.Application;
        }

        // ------------------------------------------------------------------
        // Layout
        // ------------------------------------------------------------------

        private void BuildUi()
        {
            // Dock order matters in WinForms: the Fill controls are added first and the
            // docked Top panels after them, so the header is laid out above the tabs.
            // TabControl is not used: Windows always paints its header strip with the light
            // system color, so tabs are a custom dark button bar + plain content panels.
            _tabHost = new Panel { Dock = DockStyle.Fill, BackColor = Theme.Bg };
            Controls.Add(_tabHost);

            var tabBar = new Panel { Dock = DockStyle.Top, Height = 42, BackColor = Theme.Bg };
            _tabBar = tabBar;
            Controls.Add(tabBar);

            _tabKeyboard = NewTab("Клавиатура");
            _tabMouse = NewTab("Мышь");
            _tabSound = NewTab("Звук");
            _tabRegistry = NewTab("Библиотека");
            _tabAbout = NewTab("О программе");
            var tabs = new[] { _tabKeyboard, _tabMouse, _tabSound, _tabRegistry, _tabAbout };
            var labels = new[] { "Клавиатура", "Мышь", "Звук", "Библиотека", "О программе" };
            for (int i = 0; i < tabs.Length; i++)
            {
                var page = tabs[i];
                page.Visible = i == 0;
                _tabHost.Controls.Add(page);
                var btn = new Button
                {
                    Text = labels[i], FlatStyle = FlatStyle.Flat, Font = Theme.FontTab, Cursor = Cursors.Hand,
                    Size = new Size(132, 38), Location = new Point(8 + i * 136, 1), BackColor = Theme.Bg, ForeColor = Theme.Muted,
                    TabStop = false, Tag = page,
                };
                btn.FlatAppearance.BorderSize = 0;
                btn.FlatAppearance.MouseOverBackColor = Theme.Panel;
                btn.Click += (s, e) => SelectTab((Panel)((Button)s).Tag);
                btn.Paint += (s, e) =>
                {
                    bool sel = _currentTab == (Panel)((Button)s).Tag;
                    using (var bg = new SolidBrush(sel ? Theme.Panel : Theme.Bg)) e.Graphics.FillRectangle(bg, btn.ClientRectangle);
                    if (sel)
                    {
                        using var accent = new SolidBrush(Theme.Accent);
                        e.Graphics.FillRectangle(accent, 6, btn.Height - 4, btn.Width - 12, 3);
                    }
                    TextRenderer.DrawText(e.Graphics, btn.Text, Theme.FontTab, btn.ClientRectangle, sel ? Theme.Text : Theme.Muted,
                        TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
                };
                tabBar.Controls.Add(btn);
                _tabButtons.Add(btn);
            }
            _currentTab = _tabKeyboard;
            StyleTabButtons();

            var header = new Panel { Dock = DockStyle.Top, Height = 82, BackColor = Theme.Panel };
            Controls.Add(header);

            var title = new Label { Text = "THOCK", Font = Theme.FontTitle, ForeColor = Theme.Text, AutoSize = true, Location = new Point(20, 12) };
            header.Controls.Add(title);
            var subtitle = new Label { Text = "for Windows", Font = Theme.Font, ForeColor = Theme.Accent, AutoSize = true, Location = new Point(104, 19) };
            header.Controls.Add(subtitle);
            _statusLabel = new Label { Text = "…", Font = Theme.Font, ForeColor = Theme.Muted, AutoEllipsis = true, Size = new Size(560, 22), Location = new Point(22, 48) };
            header.Controls.Add(_statusLabel);

            // Right-hand controls live in their own docked panel so they never overlap the status text.
            var right = new Panel { Dock = DockStyle.Right, Width = 366, BackColor = Theme.Panel };
            header.Controls.Add(right);

            _toggleButton = new Button { Text = "Пауза звука", Size = new Size(158, 32), Location = new Point(12, 12) };
            Theme.StyleButton(_toggleButton, true);
            _toggleButton.Click += (s, e) => { _core.ToggleEnabled(); UpdateStatus(); };
            right.Controls.Add(_toggleButton);

            _pauseButton = new Button { Text = "Клавиатура чистится", Size = new Size(174, 32), Location = new Point(180, 12) };
            Theme.StyleButton(_pauseButton);
            _pauseButton.Click += (s, e) =>
            {
                _core.SetPaused(!_core.Paused);
                UpdateStatus();
            };
            right.Controls.Add(_pauseButton);

            _lastKeyLabel = new Label { Text = "", Font = Theme.FontBold, ForeColor = Theme.Accent, Size = new Size(344, 22), TextAlign = ContentAlignment.MiddleRight, Location = new Point(10, 50) };
            right.Controls.Add(_lastKeyLabel);

            BuildPackTab(_tabKeyboard, true);
            BuildPackTab(_tabMouse, false);
            BuildSoundTab();
            BuildRegistryTab();
            BuildAboutTab();
            SelectTab(_tabKeyboard);
        }

        private void SelectTab(Panel page)
        {
            if (page == null) return;
            _currentTab = page;
            foreach (Control c in _tabHost.Controls) c.Visible = ReferenceEquals(c, page);
            StyleTabButtons();
            if (ReferenceEquals(page, _tabSound)) LoadAudioDevices();
            if (ReferenceEquals(page, _tabRegistry) && _manifest == null && _regStatus != null && _regStatus.Text.StartsWith("Реестр "))
            {
                _ = LoadRegistryAsync();
            }
        }

        private void StyleTabButtons()
        {
            foreach (var b in _tabButtons)
            {
                bool sel = ReferenceEquals(b.Tag, _currentTab);
                b.BackColor = sel ? Theme.Panel : Theme.Bg;
                b.ForeColor = sel ? Theme.Text : Theme.Muted;
                b.Invalidate();
            }
        }

        private void ResizeControls()
        {
            if (_packControls == null) return;
            float sc = _scale;
            foreach (var c in _packControls)
            {
                var (openBtn, impBtn, panel) = c;
                if (panel == null || panel.IsDisposed) continue;
                if (panel.ClientSize.Width <= 0) continue;
                openBtn.Location = new Point(Math.Max((int)(10 * sc), panel.ClientSize.Width - openBtn.Width - (int)(14 * sc)), (int)(14 * sc));
                impBtn.Location = new Point(Math.Max((int)(10 * sc), openBtn.Left - impBtn.Width - (int)(8 * sc)), (int)(14 * sc));
            }
            if (_regStatus != null && _regTop != null)
            {
                _regStatus.Width = Math.Max(100, _regTop.ClientSize.Width - _regStatus.Left - (int)(16 * sc));
            }
        }

        private static Panel NewTab(string text)
        {
            return new Panel { Dock = DockStyle.Fill, BackColor = Theme.Bg, ForeColor = Theme.Text, Padding = new Padding(0), Visible = false };
        }

        private void BuildPackTab(Panel tab, bool keyboard)
        {
            var list = new DarkPanel { Dock = DockStyle.Fill, AutoScroll = true, Padding = new Padding(12) };
            tab.Controls.Add(list);
            if (keyboard) _kbList = list; else _mouseList = list;

            var top = new Panel { Dock = DockStyle.Top, Height = 58, BackColor = Theme.Bg };
            tab.Controls.Add(top);

            var search = new TextBox { Width = 230, PlaceholderText = keyboard ? "Поиск по клавиатурным пакам…" : "Поиск по мышиным пакам…" };
            var searchHost = Theme.MakeSearchBox(search, 260);
            searchHost.Location = new Point(16, 14);
            top.Controls.Add(searchHost);
            if (keyboard) _kbSearch = search;

            var info = new Label
            {
                Text = keyboard ? "Свои паки:  %APPDATA%\\ThockWin\\Soundpacks\\…" : "Отдельные паки для кликов мыши (ключи left / right).",
                ForeColor = Theme.Muted, AutoSize = false, AutoEllipsis = true, Size = new Size(360, 22), Location = new Point(290, 20)
            };
            top.Controls.Add(info);

            // Right-aligned buttons: placed from the right edge on resize.
            var openBtn = new Button { Text = "Открыть папку", Size = new Size(118, 30) };
            Theme.StyleButton(openBtn);
            openBtn.Click += (s, e) => OpenSoundpacksFolder();
            var impBtn = new Button { Text = "Импорт папки/zip", Size = new Size(140, 30) };
            Theme.StyleButton(impBtn);
            impBtn.Click += (s, e) => ImportDialog();
            top.Controls.Add(openBtn);
            top.Controls.Add(impBtn);
            _packControls.Add((openBtn, impBtn, top));
            top.Resize += (s, e) => ResizeControls();
            tab.Resize += (s, e) => ResizeControls();

            search.TextChanged += (s, e) => RefreshPackLists();
        }

        private void BuildSoundTab()
        {
            var panel = new DarkPanel { Dock = DockStyle.Fill, AutoScroll = true, Padding = new Padding(24) };
            _soundPanel = panel;
            _tabSound.Controls.Add(panel);
            int y = 20;

            _master = AddSlider(panel, "Общая громкость", ref y, 0, 100, out _masterVal);
            _kbVol = AddSlider(panel, "Громкость клавиатуры", ref y, 0, 100, out _kbVolVal);
            _mouseVol = AddSlider(panel, "Громкость мыши", ref y, 0, 100, out _mouseVolVal);
            _pitch = AddSlider(panel, "Вариация высоты (полутонов)", ref y, 0, 4, out _pitchVal);
            _spread = AddSlider(panel, "Ширина пространства (градусов)", ref y, 15, 60, out _spreadVal);

            _master.Scroll += (s, e) => { if (_loadingUi) return; _core.Settings.MasterVolume = _master.Value / 100f; _masterVal.Text = _master.Value + "%"; ApplySettings(); };
            _kbVol.Scroll += (s, e) => { if (_loadingUi) return; _core.Settings.KeyboardVolume = _kbVol.Value / 100f; _kbVolVal.Text = _kbVol.Value + "%"; ApplySettings(); };
            _mouseVol.Scroll += (s, e) => { if (_loadingUi) return; _core.Settings.MouseVolume = _mouseVol.Value / 100f; _mouseVolVal.Text = _mouseVol.Value + "%"; ApplySettings(); };
            _pitch.Scroll += (s, e) => { if (_loadingUi) return; _core.Settings.PitchVariation = _pitch.Value / 2f; _pitchVal.Text = (_pitch.Value / 2f).ToString("0.0") + " st"; ApplySettings(); };
            _spread.Scroll += (s, e) => { if (_loadingUi) return; _core.Settings.SpatialWidth = _spread.Value; _spreadVal.Text = _spread.Value + "°"; ApplySettings(); };

            // Checkboxes in two columns so the whole tab fits without scrolling at the default window size.
            y += 6;
            int yL = y, yR = y;
            const int colL = 24, colR = 472, colW = 440;
            _chkMouse = AddCheck(panel, "Звуки кликов мыши", ref yL, v => { _core.Settings.MouseSoundEnabled = v; ApplySettings(); }, colL, colW);
            _chkSoft = AddCheck(panel, "Смягчать громкие пики (Soften Loud Peaks)", ref yL, v => { _core.Settings.SoftClippingEnabled = v; ApplySettings(); }, colL, colW);
            _chkMods = AddCheck(panel, "Не озвучивать модификаторы (Shift/Ctrl/Alt/Win)", ref yL, v => { _core.Settings.DisableModifierKeys = v; ApplySettings(); }, colL, colW);
            _chkRapid = AddCheck(panel, "Игнорировать слишком быстрые повторы (< 10 мс)", ref yL, v => { _core.Settings.IgnoreRapidKeyEvents = v; ApplySettings(); }, colL, colW);
            _chkMusic = AddCheck(panel, "Автопауза, когда играет музыка/звук в другом приложении", ref yR, v => { _core.Settings.AutoMuteOnMusic = v; ApplySettings(); }, colR, colW);
            _chkMic = AddCheck(panel, "Автопауза, когда используется микрофон", ref yR, v => { _core.Settings.AutoMuteOnMicrophone = v; ApplySettings(); }, colR, colW);
            _chkSpatial = AddCheck(panel, "Пространственный звук: звук клавиши с её места на клавиатуре", ref yR, v => { _core.Settings.SpatialAudioEnabled = v; ApplySettings(); }, colR, colW);
            _chkHeadphones = AddCheck(panel, "Режим наушников: ITD + тень головы (HRTF)", ref yR, v => { _core.Settings.HeadphoneMode = v; ApplySettings(); }, colR, colW);
            y = Math.Max(yL, yR) + 4;

            // Device row
            var dl = new Label { Text = "Аудиоустройство:", ForeColor = Theme.Muted, AutoSize = true, Location = new Point(24, y + 10) };
            panel.Controls.Add(dl);
            _cmbDevice = new DarkSelect { Location = new Point(220, y + 6), Width = 300 };
            _cmbDevice.SelectedIndexChanged += (s, e) =>
            {
                if (_loadingUi || _cmbDevice.SelectedIndex < 0) return;
                // index 0 = "Windows по умолчанию" -> -1; then WaveOut devices from 0
                _core.Settings.AudioDeviceNumber = _cmbDevice.SelectedIndex - 1;
                ApplySettings();
            };
            panel.Controls.Add(_cmbDevice);
            y += 38;

            var bl = new Label { Text = "Задержка аудиовыхода:", ForeColor = Theme.Muted, AutoSize = true, Location = new Point(24, y + 10) };
            panel.Controls.Add(bl);
            _cmbBuffer = new DarkSelect { Location = new Point(220, y + 6), Width = 160 };
            _cmbBuffer.AddRange(new object[] { "20 мс (минимум)", "40 мс (по умолчанию)", "80 мс", "120 мс" });
            _cmbBuffer.SelectedIndexChanged += (s, e) =>
            {
                if (_loadingUi || _cmbBuffer.SelectedIndex < 0) return;
                int[] v = { 20, 40, 80, 120 };
                _core.Settings.AudioBufferMs = v[_cmbBuffer.SelectedIndex];
                ApplySettings();
            };
            panel.Controls.Add(_cmbBuffer);

            var il = new Label { Text = "Отпускать устройство после паузы:", ForeColor = Theme.Muted, AutoSize = true, Location = new Point(410, y + 10) };
            panel.Controls.Add(il);
            _cmbIdle = new DarkSelect { Location = new Point(636, y + 6), Width = 130 };
            _cmbIdle.AddRange(new object[] { "никогда", "5 с", "10 с (как Thock)", "30 с", "60 с" });
            _cmbIdle.SelectedIndexChanged += (s, e) =>
            {
                if (_loadingUi || _cmbIdle.SelectedIndex < 0) return;
                int[] v = { 0, 5, 10, 30, 60 };
                _core.Settings.IdleTimeoutSeconds = v[_cmbIdle.SelectedIndex];
                ApplySettings();
            };
            panel.Controls.Add(_cmbIdle);
            y += 42;

            _chkAutoStart = AddCheck(panel, "Запускать при входе в Windows (тихо, в трей)", ref y, v =>
            {
                _core.Settings.AutoStart = v;
                AutoStartManager.Set(v);
                ApplySettings();
            });

            var testBtn = new Button { Text = "Проверить звук «пробел»", Size = new Size(190, 32), Location = new Point(24, y + 6) };
            Theme.StyleButton(testBtn, true);
            testBtn.Click += (s, e) =>
            {
                // Trigger a real sound through the engine even if the hook is not receiving input
                if (_core.KeyboardPack == null) return;
                _core.Engine.PlayForEvent("space", true);
                _core.Engine.PlayForEvent("space", false);
            };
            panel.Controls.Add(testBtn);

            // Settings backup buttons on the same row, right side
            var exportBtn = new Button { Text = "Экспорт настроек", Size = new Size(160, 32), Location = new Point(230, y + 6) };
            Theme.StyleButton(exportBtn);
            exportBtn.Click += (s, e) => ExportSettingsDialog();
            panel.Controls.Add(exportBtn);
            var importBtn = new Button { Text = "Импорт настроек", Size = new Size(160, 32), Location = new Point(398, y + 6) };
            Theme.StyleButton(importBtn);
            importBtn.Click += (s, e) => ImportSettingsDialog();
            panel.Controls.Add(importBtn);
            var resetBtn = new Button { Text = "Сбросить настройки", Size = new Size(170, 32), Location = new Point(566, y + 6) };
            Theme.StyleButton(resetBtn);
            resetBtn.Click += (s, e) => ResetSettingsDialog();
            panel.Controls.Add(resetBtn);
        }

        private DarkSlider AddSlider(Panel parent, string label, ref int y, int min, int max, out Label valueLabel)
        {
            var l = new Label { Text = label, ForeColor = Theme.Text, AutoSize = true, Location = new Point(24, y + 4), Width = 220 };
            parent.Controls.Add(l);
            var tb = new DarkSlider { Minimum = min, Maximum = max, Location = new Point(230, y), Width = 380, Height = 28 };
            parent.Controls.Add(tb);
            var vl = new Label { Text = "", ForeColor = Theme.Muted, AutoSize = true, Location = new Point(620, y + 4), Width = 80 };
            parent.Controls.Add(vl);
            valueLabel = vl;
            y += 36;
            return tb;
        }

        private DarkCheckBox AddCheck(Panel parent, string label, ref int y, Action<bool> onChange, int x = 24, int width = 700)
        {
            var cb = new DarkCheckBox { Text = label, Location = new Point(x, y), Size = new Size(width, 24) };
            cb.CheckedChanged += (s, e) => { if (_loadingUi) return; onChange(cb.Checked); };
            parent.Controls.Add(cb);
            y += 30;
            return cb;
        }

        private void LoadAudioDevices()
        {
            if (_devicesLoaded) return;
            _devicesLoaded = true;
            var names = new List<string> { "Windows по умолчанию" };
            try
            {
                int count = NAudio.Wave.WaveOut.DeviceCount;
                for (int i = 0; i < count; i++)
                {
                    try { names.Add(NAudio.Wave.WaveOut.GetCapabilities(i).ProductName); }
                    catch (Exception) { names.Add("Устройство " + i); }
                }
            }
            catch (Exception) { }
            _loadingUi = true;
            try
            {
                _cmbDevice.Clear();
                _cmbDevice.AddRange(names.Cast<object>().ToArray());
                int idx = Math.Clamp(_core.Settings.AudioDeviceNumber + 1, 0, Math.Max(0, names.Count - 1));
                _cmbDevice.SelectedIndex = idx;
            }
            finally { _loadingUi = false; }
        }

        private void ExportSettingsDialog()
        {
            using var dlg = new SaveFileDialog { Title = "Экспорт настроек Thock", Filter = "JSON|*.json", FileName = "thock-settings.json" };
            if (dlg.ShowDialog(this) != DialogResult.OK) return;
            try
            {
                _core.Settings.ExportTo(dlg.FileName);
                MessageBox.Show(this, "Настройки сохранены:\n" + dlg.FileName, "Thock", MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, "Не удалось сохранить: " + ex.Message, "Thock", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }

        private void ImportSettingsDialog()
        {
            using var dlg = new OpenFileDialog { Title = "Импорт настроек Thock", Filter = "JSON|*.json|Все файлы|*.*" };
            if (dlg.ShowDialog(this) != DialogResult.OK) return;
            var imported = Settings.ImportFrom(dlg.FileName, out string err);
            if (imported == null)
            {
                MessageBox.Show(this, "Не удалось прочитать файл: " + err, "Thock", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            _core.Settings.CopyValuesFrom(imported);
            _core.Settings.Save();
            _core.ApplySettingsToEngine();
            AutoStartManager.Set(_core.Settings.AutoStart);
            _core.ReloadLibrary(selectDefaults: true);
            LoadSettingsIntoUi();
            RefreshPackLists();
            UpdateStatus();
            MessageBox.Show(this, "Настройки импортированы.", "Thock", MessageBoxButtons.OK, MessageBoxIcon.Information);
        }

        private void ResetSettingsDialog()
        {
            if (MessageBox.Show(this, "Сбросить все настройки к значениям по умолчанию?\r\nПаки останутся установленными.", "Thock",
                    MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
            _core.Settings.ResetToDefaults();
            _core.Settings.Save();
            _core.ApplySettingsToEngine();
            AutoStartManager.Set(_core.Settings.AutoStart);
            LoadSettingsIntoUi();
            UpdateStatus();
        }

        private void BuildRegistryTab()
        {
            _regList = new DarkPanel { Dock = DockStyle.Fill, AutoScroll = true, Padding = new Padding(12) };
            _tabRegistry.Controls.Add(_regList);

            var top = new Panel { Dock = DockStyle.Top, Height = 58, BackColor = Theme.Bg };
            _regTop = top;
            _tabRegistry.Controls.Add(top);
            var refresh = new Button { Text = "Обновить список", Size = new Size(140, 30), Location = new Point(16, 14) };
            Theme.StyleButton(refresh);
            refresh.Click += async (s, e) => await LoadRegistryAsync();
            top.Controls.Add(refresh);
            _installAllBtn = new Button { Text = "Установить все", Size = new Size(130, 30), Location = new Point(164, 14) };
            Theme.StyleButton(_installAllBtn);
            _installAllBtn.Click += async (s, e) => await InstallAllFromRegistry();
            top.Controls.Add(_installAllBtn);
            _uninstallAllBtn = new Button { Text = "Удалить все", Size = new Size(114, 30), Location = new Point(302, 14) };
            Theme.StyleButton(_uninstallAllBtn);
            _uninstallAllBtn.Click += (s, e) => UninstallAllFromRegistry();
            top.Controls.Add(_uninstallAllBtn);
            _regStatus = new Label { Text = "Реестр kamillobinski/thock-soundpacks (как в Thock для macOS)", ForeColor = Theme.Muted, AutoSize = false, AutoEllipsis = true, Size = new Size(560, 22), Location = new Point(430, 20) };
            top.Controls.Add(_regStatus);
            top.Resize += (s, e) => ResizeControls();
            _tabRegistry.Resize += (s, e) => ResizeControls();
        }

        private async Task InstallAllFromRegistry()
        {
            if (_manifest == null) { await LoadRegistryAsync(); if (_manifest == null) return; }
            if (_installing.Count > 0) return;
            var entries = _manifest.Keyboard.Concat(_manifest.Mouse).ToList();
            int done = 0, total = entries.Count;
            foreach (var e in entries)
            {
                if (_core.Library.GetById(e.Id) != null) { done++; continue; }
                try
                {
                    _regStatus.Text = $"Установка {done + 1}/{total}: {e.Metadata.Name}…";
                    await _registry.InstallAsync(e);
                }
                catch (Exception ex) { Log.Error("install-all " + e.Metadata.Name, ex); }
                done++;
            }
            _core.ReloadLibrary(selectDefaults: true);
            RefreshPackLists();
            UpdateStatus();
            UpdateRegistryStatus();
            RenderRegistry();
        }

        private void UninstallAllFromRegistry()
        {
            if (_manifest == null) return;
            if (MessageBox.Show(this, "Удалить все паки, установленные из реестра?\r\nСвои паки в папке Soundpacks останутся.", "Thock",
                    MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
            var ids = _manifest.Keyboard.Concat(_manifest.Mouse).Select(e => e.Id).ToList();
            int removed = 0;
            foreach (var id in ids) { if (SoundpackRegistry.Uninstall(id)) removed++; }
            _core.ReloadLibrary(selectDefaults: true);
            RefreshPackLists();
            UpdateStatus();
            UpdateRegistryStatus();
            RenderRegistry();
        }

        private void UpdateRegistryStatus()
        {
            if (_manifest == null || _regStatus == null) return;
            int total = _manifest.Keyboard.Count + _manifest.Mouse.Count;
            int installed = _manifest.Keyboard.Concat(_manifest.Mouse).Count(e => _core.Library.GetById(e.Id) != null);
            string offline = "";
            if (_registry != null && _registry.IsOfflineCopy)
                offline = "  ·  офлайн-копия" + (_registry.CacheSavedAt.HasValue ? " от " + _registry.CacheSavedAt.Value.ToString("dd.MM.yyyy HH:mm") : "");
            _regStatus.Text = $"Реестр v{_manifest.Version}: {_manifest.Keyboard.Count} клавиатурных, {_manifest.Mouse.Count} мышиных паков · установлено {installed} из {total}{offline}";
        }

        public const string AppVersion = "1.1.0";
        public const string ReleasesApi = "https://api.github.com/repos/kamillobinski/thock/releases/latest";

        private void BuildAboutTab()
        {
            var panel = new DarkPanel { Dock = DockStyle.Fill, AutoScroll = true, Padding = new Padding(24) };
            _tabAbout.Controls.Add(panel);

            var bottom = new Panel { Dock = DockStyle.Bottom, Height = 150, BackColor = Theme.Bg };
            panel.Controls.Add(bottom);

            // A read-only multiline TextBox always paints a white native scrollbar; a plain Label
            // inside the dark AutoScroll panel scrolls with the themed (dark) panel scrollbar instead.
            var aboutText = new Label
            {
                AutoSize = true, BackColor = Theme.Bg, ForeColor = Theme.Text, Font = Theme.Font,
                Location = new Point(24, 24), MaximumSize = new Size(860, 0),
                Text =
"Thock for Windows " + AppVersion + " — механические звуки клавиатуры и мыши.\r\n" +
"Порт формата саундпаков Thock для macOS.\r\n\r\n" +
"Совместимость саундпаков с Thock для macOS (thockapp.com):\r\n" +
"  • Папка:  %APPDATA%\\ThockWin\\Soundpacks\\<любая папка>\\config.json + аудиофайлы рядом\r\n" +
"  • Формат config.json: id, metadata { name, brand, author, category, supportsKeyUp },\r\n" +
"    license { type, url }, sounds { \"<клавиша>\": { down: [...], up: [...] } }\r\n" +
"  • Имена клавиш: default, буквы/цифры, space, tab, enter, del (backspace), esc, capsLock,\r\n" +
"    shiftLeft/shiftRight, ctrlLeft, optionLeft/optionRight, command, arrLeft/Right/Up/Down,\r\n" +
"    home/end/pgUp/pgDn, f1–f12, знаки. Нет клавиши — берётся default.\r\n" +
"  • Мышь: category = \"mouse\", ключи left / right с down / up.\r\n" +
"  • Если supportsKeyUp = false, звук при отпускании не играет.\r\n\r\n" +
"Горячая клавиша «Клавиатура чистится»: Ctrl+Alt+M (глобально).\r\n" +
"Команды (CLI): ThockWin.exe --help\r\n" +
"  --list, --set-soundpack, --next, --prev, --toggle, --registry, --install, --import, --test, --render, --log\r\n\r\n" +
"Реестр паков и исходники оригинала:\r\n"
            };
            panel.Controls.Add(aboutText);
            // ClientSizeChanged (not Resize) also fires when the vertical scrollbar appears, so the
            // label shrinks with it and never triggers a horizontal scrollbar.
            Action relayout = () =>
            {
                int w = Math.Max(300, panel.ClientSize.Width - 120);
                aboutText.MaximumSize = new Size(w, 0);
                aboutText.MinimumSize = new Size(w, 0);
                aboutText.Width = w;
            };
            panel.ClientSizeChanged += (s, e) => relayout();
            panel.Layout += (s, e) => relayout();

            _verLink = new LinkLabel
            {
                Text = "Thock для macOS (thockapp.com)", AutoSize = true, LinkColor = Theme.Accent, ActiveLinkColor = Color.FromArgb(150, 175, 255),
                VisitedLinkColor = Theme.Accent, LinkBehavior = LinkBehavior.HoverUnderline, Location = new Point(0, 44), Font = Theme.Font,
            };
            _verLink.LinkClicked += (s, e) => OpenUrl("https://thockapp.com");
            bottom.Controls.Add(_verLink);

            _regLink = new LinkLabel
            {
                Text = "kamillobinski/thock-soundpacks — реестр паков", AutoSize = true, LinkColor = Theme.Accent, ActiveLinkColor = Color.FromArgb(150, 175, 255),
                VisitedLinkColor = Theme.Accent, LinkBehavior = LinkBehavior.HoverUnderline, Location = new Point(0, 66), Font = Theme.Font,
            };
            _regLink.LinkClicked += (s, e) => OpenUrl("https://github.com/kamillobinski/thock-soundpacks");
            bottom.Controls.Add(_regLink);

            var diag = new Button { Text = "Диагностика", Size = new Size(130, 30), Location = new Point(0, 96) };
            Theme.StyleButton(diag);
            diag.Click += async (s, e) =>
            {
                _aboutDiag.Text = "Проверка…";
                var txt = await Task.Run(() =>
                {
                    var sb = new System.Text.StringBuilder();
                    sb.AppendLine("Версия: " + AppVersion + "  ·  папка паков: " + SoundpackLibrary.SoundpacksRoot);
                    sb.AppendLine("Клавиатура: " + (_core.KeyboardPack?.Name ?? "—") + "  (звуков: " + _core.Engine.LoadedSoundCount + ")  ·  мышь: " + (_core.MousePack?.Name ?? "—") + "  ·  хук: " + (_core.Hook.HookInstalled ? "да" : "нет"));
                    sb.AppendLine("Лог: " + Log.FilePath);
                    return sb.ToString();
                });
                _aboutDiag.Text = txt;
            };
            bottom.Controls.Add(diag);

            var check = new Button { Text = "Проверить обновления", Size = new Size(190, 30), Location = new Point(138, 96) };
            Theme.StyleButton(check);
            check.Click += async (s, e) => await CheckForUpdates(check);
            bottom.Controls.Add(check);

            _aboutUpdate = new Label { Location = new Point(340, 102), Size = new Size(560, 22), ForeColor = Theme.Muted, AutoSize = false, AutoEllipsis = true, Text = "" };
            bottom.Controls.Add(_aboutUpdate);

            _aboutDiag = new Label { Location = new Point(0, 130), Size = new Size(880, 22), ForeColor = Theme.Muted, AutoSize = false, AutoEllipsis = true };
            bottom.Controls.Add(_aboutDiag);
        }

        private void OpenUrl(string url)
        {
            try { Process.Start(new ProcessStartInfo(url) { UseShellExecute = true }); } catch (Exception) { }
        }

        private async Task CheckForUpdates(Button btn)
        {
            btn.Enabled = false;
            _aboutUpdate.ForeColor = Theme.Muted;
            _aboutUpdate.Text = "Проверка…";
            try
            {
                using var http = new System.Net.Http.HttpClient { Timeout = TimeSpan.FromSeconds(15) };
                http.DefaultRequestHeaders.UserAgent.ParseAdd("ThockWin/" + AppVersion);
                string json = await http.GetStringAsync(ReleasesApi);
                string latest = "";
                try
                {
                    using var doc = System.Text.Json.JsonDocument.Parse(json);
                    if (doc.RootElement.TryGetProperty("tag_name", out var t)) latest = (t.GetString() ?? "").TrimStart('v');
                }
                catch (Exception) { }
                if (string.IsNullOrEmpty(latest)) { _aboutUpdate.Text = "Не удалось разобрать ответ GitHub."; return; }
                var cur = new Version(AppVersion);
                var rel = Version.TryParse(latest, out var rv) ? rv : null;
                if (rel != null && rel > cur)
                {
                    _aboutUpdate.ForeColor = Theme.Green;
                    _aboutUpdate.Text = $"Доступна версия macOS-оригинала {latest} (у вас порт {AppVersion}) — сравните изменения.";
                    _aboutUpdate.Tag = "https://github.com/kamillobinski/thock/releases";
                }
                else
                {
                    _aboutUpdate.ForeColor = Theme.Muted;
                    _aboutUpdate.Text = $"Установлена версия {AppVersion}; у оригинала на macOS последний релиз {latest}.";
                    _aboutUpdate.Tag = null;
                }
            }
            catch (Exception ex)
            {
                _aboutUpdate.ForeColor = Theme.Muted;
                _aboutUpdate.Text = "Нет связи с GitHub: " + ex.Message;
                Log.Error("update check", ex);
            }
            finally { btn.Enabled = true; }
        }

        // ------------------------------------------------------------------
        // Window bounds persistence
        // ------------------------------------------------------------------

        private void ApplySavedWindowBounds()
        {
            try
            {
                var s = _core.Settings;
                int w = s.WindowWidth, h = s.WindowHeight;
                int minW = (int)(820 * _scale), minH = (int)(560 * _scale);
                // Pick the working area the saved position sits in (the window may have been saved
                // on a different, larger monitor); fall back to the biggest one.
                int maxW = 0, maxH = 0, waW = 0, waH = 0;
                bool inWorkingArea = false;
                foreach (var scr in Screen.AllScreens)
                {
                    maxW = Math.Max(maxW, scr.Bounds.Width);
                    maxH = Math.Max(maxH, scr.Bounds.Height);
                    if (s.WindowX != -1 && s.WindowY != -1 && scr.WorkingArea.Contains(new Point(s.WindowX, s.WindowY)))
                    {
                        waW = scr.WorkingArea.Width;
                        waH = scr.WorkingArea.Height;
                        inWorkingArea = true;
                    }
                }
                if (!inWorkingArea)
                {
                    foreach (var scr in Screen.AllScreens)
                    {
                        waW = Math.Max(waW, scr.WorkingArea.Width);
                        waH = Math.Max(waH, scr.WorkingArea.Height);
                    }
                }
                if (w >= minW && h >= minH)
                {
                    w = Math.Min(w, Math.Max(minW, waW));
                    h = Math.Min(h, Math.Max(minH, waH));
                    Size = new Size(w, h);
                }
                if (s.WindowX != -1 && s.WindowY != -1)
                {
                    // Only restore when the saved rect is at least partly on an existing screen.
                    var rect = new Rectangle(s.WindowX, s.WindowY, Width, Height);
                    bool visible = false;
                    foreach (var scr in Screen.AllScreens)
                        if (scr.WorkingArea.IntersectsWith(rect)) { visible = true; break; }
                    if (visible)
                    {
                        StartPosition = FormStartPosition.Manual;
                        Location = new Point(s.WindowX, s.WindowY);
                    }
                }
            }
            catch (Exception) { }
        }

        private void SaveWindowBounds()
        {
            try
            {
                if (WindowState != FormWindowState.Normal) return;   // don't save maximized/minimized rects
                // Guard: never persist bogus off-screen positions (e.g. while the form is still being created).
                if (Left < -20000 || Top < -20000) return;
                var s = _core.Settings;
                s.WindowX = Left; s.WindowY = Top; s.WindowWidth = Width; s.WindowHeight = Height;
            }
            catch (Exception) { }
        }

        // ------------------------------------------------------------------
        // Tray
        // ------------------------------------------------------------------

        private void BuildTray()
        {
            _trayMenu = new ContextMenuStrip();
            _trayMenu.Opening += (s, e) => RebuildTrayMenu();
            _tray = new NotifyIcon { Icon = Icon, Text = "Thock for Windows", Visible = true, ContextMenuStrip = _trayMenu };
            _tray.DoubleClick += (s, e) => ShowFromTray();
        }

        private void RebuildTrayMenu()
        {
            _trayMenu.Items.Clear();
            var toggle = new ToolStripMenuItem(_core.Settings.Enabled ? "Выключить звук" : "Включить звук");
            toggle.Click += (s, e) => { _core.ToggleEnabled(); UpdateStatus(); };
            _trayMenu.Items.Add(toggle);
            _trayMenu.Items.Add(new ToolStripSeparator());

            var kbMenu = new ToolStripMenuItem("Саундпак клавиатуры");
            foreach (var p in _core.Library.GetForCategory("keyboard").OrderBy(p => p.Name))
            {
                var item = new ToolStripMenuItem(p.Name) { Checked = _core.KeyboardPack?.Id == p.Id };
                var pack = p;
                item.Click += (s, e) => { _core.SelectKeyboardPack(pack); RefreshPackLists(); };
                kbMenu.DropDownItems.Add(item);
            }
            _trayMenu.Items.Add(kbMenu);

            var mouseMenu = new ToolStripMenuItem("Саундпак мыши");
            foreach (var p in _core.Library.GetForCategory("mouse").OrderBy(p => p.Name))
            {
                var item = new ToolStripMenuItem(p.Name) { Checked = _core.MousePack?.Id == p.Id };
                var pack = p;
                item.Click += (s, e) => { _core.SelectMousePack(pack); RefreshPackLists(); };
                mouseMenu.DropDownItems.Add(item);
            }
            _trayMenu.Items.Add(mouseMenu);

            var next = new ToolStripMenuItem("Следующий саундпак");
            next.Click += (s, e) => { var p = _core.CycleKeyboard(+1); if (p != null) _tray.ShowBalloonTip(1500, "Thock", p.Name, ToolTipIcon.None); RefreshPackLists(); };
            _trayMenu.Items.Add(next);

            _trayMenu.Items.Add(new ToolStripSeparator());
            var open = new ToolStripMenuItem("Настройки…");
            open.Click += (s, e) => ShowFromTray();
            _trayMenu.Items.Add(open);
            var folder = new ToolStripMenuItem("Открыть папку саундпаков");
            folder.Click += (s, e) => OpenSoundpacksFolder();
            _trayMenu.Items.Add(folder);
            var quit = new ToolStripMenuItem("Выход");
            quit.Click += (s, e) => { _exiting = true; Close(); };
            _trayMenu.Items.Add(quit);
        }

        private bool _runtimeStarted;
        private bool _showingFromTray;

        /// <summary>Starts hooks, pipe server and timers. Safe to call once, with or without a visible window.</summary>
        private void InitRuntime()
        {
            if (_runtimeStarted) return;
            _runtimeStarted = true;
            _core.StartHook();
            _core.StartMediaWatcher();
            StartPipeServer();
            StartGlobalHotkey();
            UpdateStatus();
            PollCommandFiles();
        }

        private void StartGlobalHotkey()
        {
            _hotkey = new GlobalHotkey();
            bool ok = _hotkey.Register(Handle, GlobalHotkey.DefaultModifiers, GlobalHotkey.DefaultVk);
            Log.Info("global hotkey Ctrl+Alt+M: " + (ok ? "registered" : "not registered (already in use?)"));
        }

        protected override void WndProc(ref Message m)
        {
            if (_hotkey != null && _hotkey.IsHotkeyMessage(ref m))
            {
                _core.SetPaused(!_core.Paused);
                UpdateStatus();
                return;
            }
            base.WndProc(ref m);
        }

        /// <summary>
        /// Launched with --background: never show the window at all (no flash, no tray balloon).
        /// The app lives in the tray and the message loop keeps the input hooks alive.
        /// </summary>
        protected override void SetVisibleCore(bool value)
        {
            if (_startMinimized && !_runtimeStarted)
            {
                // Create the handle without showing the form so InitRuntime can run.
                CreateHandle();
                if (!IsHandleCreated) return;
                base.SetVisibleCore(false);
                BeginInvoke(new Action(() =>
                {
                    InitRuntime();
                    ShowInTaskbar = false;
                    if (!string.IsNullOrEmpty(_startupCommand)) HandlePipeCommand(PipeServer.Parse(_startupCommand).ToArray());
                }));
                return;
            }
            base.SetVisibleCore(value);
        }

        private void HideToTray()
        {
            SaveWindowBounds();
            Hide();
            ShowInTaskbar = false;
        }

        private void ShowFromTray()
        {
            _startMinimized = false;
            _showingFromTray = true;
            try
            {
                // Set normal state BEFORE Show(): showing a still-minimized form fires Resize
                // and the minimize-to-tray handler would hide it again immediately.
                if (WindowState != FormWindowState.Normal) WindowState = FormWindowState.Normal;
                ShowInTaskbar = true;
                Show();
                WindowState = FormWindowState.Normal;
                Activate();
                BringToFront();
            }
            finally { _showingFromTray = false; }
        }

        private void OnFormClosing(object sender, FormClosingEventArgs e)
        {
            if (!_exiting && e.CloseReason == CloseReason.UserClosing)
            {
                // Closing the window hides to tray (app keeps playing). Use tray → Выход to quit.
                e.Cancel = true;
                HideToTray();
                return;
            }
            _tick.Stop(); _cmdTimer.Stop(); _mediaTimer.Stop();
            _tray.Visible = false;
            try { _pipe?.Dispose(); } catch (Exception) { }
            try { _hotkey?.Dispose(); } catch (Exception) { }
            SaveWindowBounds();
            _core.Dispose();
            _core.Settings.Save();
        }

        // ------------------------------------------------------------------
        // Packs list
        // ------------------------------------------------------------------

        private void RefreshPackLists()
        {
            FillPackList(_kbList, "keyboard", _kbSearch?.Text);
            FillPackList(_mouseList, "mouse", null);
        }

        private void FillPackList(Panel panel, string category, string filter)
        {
            panel.SuspendLayout();
            panel.Controls.Clear();
            var packs = _core.Library.GetForCategory(category)
                .Where(p => string.IsNullOrWhiteSpace(filter) || (p.Name + " " + p.Brand + " " + p.Author).IndexOf(filter.Trim(), StringComparison.OrdinalIgnoreCase) >= 0)
                .OrderBy(p => p.Name, StringComparer.OrdinalIgnoreCase)
                .ToList();
            if (packs.Count == 0)
            {
                var empty = new Label
                {
                    Text = category == "keyboard"
                        ? "Нет установленных паков клавиатуры.\r\nОткройте вкладку «Библиотека» и установите любой пак из реестра Thock,\r\nили перетащите/импортируйте свою папку с config.json."
                        : "Нет установленных мышиных паков. Установите Razer Orochi V2 / Mamba Elite во вкладке «Библиотека».",
                    ForeColor = Theme.Muted, AutoSize = true, Location = new Point(16, 16)
                };
                panel.Controls.Add(empty);
                panel.ResumeLayout();
                return;
            }
            int y = (int)(8 * _scale);
            foreach (var p in packs)
            {
                bool selected = category == "keyboard" ? _core.KeyboardPack?.Id == p.Id : _core.MousePack?.Id == p.Id;
                var card = MakePackCard(p, selected, category == "keyboard");
                if (Math.Abs(_scale - 1f) > 0.01f) card.Scale(new SizeF(_scale, _scale));
                card.Location = new Point((int)(10 * _scale), y);
                card.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
                card.Width = Math.Max((int)(200 * _scale), panel.ClientSize.Width - (int)(40 * _scale));
                panel.Controls.Add(card);
                y += card.Height + (int)(8 * _scale);
            }
            panel.ResumeLayout();
        }

        private Control MakePackCard(Soundpack p, bool selected, bool keyboard)
        {
            var card = new Panel
            {
                Height = 68,
                BackColor = selected ? Theme.CardSelected : Theme.Card,
                Cursor = Cursors.Hand,
                Padding = new Padding(14, 8, 14, 8),
            };
            var name = new Label { Text = p.Name, Font = Theme.FontBold, ForeColor = Theme.Text, AutoSize = true, Location = new Point(14, 10) };
            card.Controls.Add(name);
            var sub = new Label
            {
                Text = $"{p.Brand} · by {p.Author}  ·  клавиш: {p.Config?.Sounds.Count ?? 0}" + (p.SupportsKeyUp ? "  ·  key-up ✓" : "") + (string.IsNullOrEmpty(p.LicenseType) ? "" : "  ·  " + p.LicenseType),
                ForeColor = Theme.Muted, AutoSize = true, Location = new Point(14, 34)
            };
            card.Controls.Add(sub);
            var badge = new Label { Text = selected ? "выбран" : "", ForeColor = Theme.Green, Font = Theme.FontBold, AutoSize = true, Anchor = AnchorStyles.Top | AnchorStyles.Right, TextAlign = ContentAlignment.TopRight };
            badge.Location = new Point(card.Width - 90, 12);
            card.Controls.Add(badge);
            card.Resize += (s, e) => { badge.Location = new Point(card.Width - badge.Width - 14, 12); };

            Action select = () =>
            {
                if (keyboard) _core.SelectKeyboardPack(p); else _core.SelectMousePack(p);
            };
            card.Click += (s, e) => select();
            foreach (Control c in card.Controls) c.Click += (s, e) => select();
            card.MouseEnter += (s, e) => { if (!(keyboard ? _core.KeyboardPack?.Id == p.Id : _core.MousePack?.Id == p.Id)) card.BackColor = Theme.CardHover; };
            card.MouseLeave += (s, e) => { if (!(keyboard ? _core.KeyboardPack?.Id == p.Id : _core.MousePack?.Id == p.Id)) card.BackColor = Theme.Card; };
            foreach (Control c in card.Controls)
            {
                c.MouseEnter += (s, e) => { if (!(keyboard ? _core.KeyboardPack?.Id == p.Id : _core.MousePack?.Id == p.Id)) card.BackColor = Theme.CardHover; };
                c.MouseLeave += (s, e) => { if (!(keyboard ? _core.KeyboardPack?.Id == p.Id : _core.MousePack?.Id == p.Id)) card.BackColor = Theme.Card; };
            }
            return card;
        }

        private void LoadSettingsIntoUi()
        {
            _loadingUi = true;
            var s = _core.Settings;
            _master.Value = Math.Clamp((int)Math.Round(s.MasterVolume * 100), 0, 100); _masterVal.Text = _master.Value + "%";
            _kbVol.Value = Math.Clamp((int)Math.Round(s.KeyboardVolume * 100), 0, 100); _kbVolVal.Text = _kbVol.Value + "%";
            _mouseVol.Value = Math.Clamp((int)Math.Round(s.MouseVolume * 100), 0, 100); _mouseVolVal.Text = _mouseVol.Value + "%";
            _pitch.Value = Math.Clamp((int)Math.Round(s.PitchVariation * 2), 0, 4); _pitchVal.Text = (s.PitchVariation).ToString("0.0") + " st";
            _spread.Value = Math.Clamp((int)Math.Round(s.SpatialWidth <= 0 ? 40 : s.SpatialWidth), 15, 60); _spreadVal.Text = _spread.Value + "°";
            _chkMouse.Checked = s.MouseSoundEnabled;
            _chkSoft.Checked = s.SoftClippingEnabled;
            _chkMods.Checked = s.DisableModifierKeys;
            _chkRapid.Checked = s.IgnoreRapidKeyEvents;
            _chkMusic.Checked = s.AutoMuteOnMusic;
            _chkMic.Checked = s.AutoMuteOnMicrophone;
            _chkSpatial.Checked = s.SpatialAudioEnabled;
            _chkHeadphones.Checked = s.HeadphoneMode;
            _chkAutoStart.Checked = AutoStartManager.IsEnabled();
            int[] v = { 20, 40, 80, 120 };
            _cmbBuffer.SelectedIndex = Array.IndexOf(v, s.AudioBufferMs);
            if (_cmbBuffer.SelectedIndex < 0) _cmbBuffer.SelectedIndex = 1;
            int[] iv = { 0, 5, 10, 30, 60 };
            _cmbIdle.SelectedIndex = Array.IndexOf(iv, s.IdleTimeoutSeconds);
            if (_cmbIdle.SelectedIndex < 0) _cmbIdle.SelectedIndex = 2;
            _loadingUi = false;
        }

        private void ApplySettings()
        {
            _core.ApplySettingsToEngine();
            _core.Settings.Save();
        }

        private void UpdateStatus()
        {
            var s = _core.Settings;
            string state;
            if (_core.Paused) state = "Пауза (режим чистки клавиатуры)";
            else if (!s.Enabled) state = "Звук выключен";
            else
            {
                string auto = _core.GetEffectiveAutoMute();
                state = auto != null ? (auto == "music" ? "Автопауза: играет звук" : "Автопауза: микрофон") : "Работает";
            }
            string kb = _core.KeyboardPack?.Name ?? "—";
            string ms = _core.MousePack?.Name ?? "—";
            _statusLabel.Text = $"{state}  ·  Клавиатура: {kb}  ·  Мышь: {(s.MouseSoundEnabled ? ms : "выкл")}";
            _toggleButton.Text = s.Enabled ? "Пауза звука" : "Включить звук";
            _toggleButton.BackColor = s.Enabled ? Theme.Card : Theme.Accent;
            _pauseButton.Text = _core.Paused ? "Выйти из чистки" : "Клавиатура чистится";
            _pauseButton.BackColor = _core.Paused ? Theme.Accent : Theme.Card;
            _tray.Text = "Thock — " + kb;
        }

        // ------------------------------------------------------------------
        // Registry tab
        // ------------------------------------------------------------------

        private async Task LoadRegistryAsync()
        {
            _regStatus.Text = "Загрузка реестра…";
            try
            {
                _registry ??= new SoundpackRegistry();
                _manifest = await _registry.FetchAsync();
                UpdateRegistryStatus();
                RenderRegistry();
            }
            catch (Exception ex)
            {
                _regStatus.Text = "Не удалось загрузить реестр: " + ex.Message;
            }
        }

        private void RenderRegistry()
        {
            if (_manifest == null) return;
            _regList.SuspendLayout();
            _regList.Controls.Clear();
            _installButtons.Clear();
            var lib = _core.Library;
            int y = (int)(8 * _scale);
            y = RenderRegistryGroup("Клавиатура", _manifest.Keyboard, lib, y);
            y = RenderRegistryGroup("Мышь", _manifest.Mouse, lib, y);
            _regList.ResumeLayout();
        }

        private int RenderRegistryGroup(string title, List<RegistryEntry> entries, SoundpackLibrary lib, int y)
        {
            float sc = _scale;
            var header = new Label { Text = title.ToUpperInvariant(), Font = Theme.FontBold, ForeColor = Theme.Accent, AutoSize = true, Location = new Point((int)(14 * sc), y) };
            _regList.Controls.Add(header);
            y += (int)(28 * sc);
            foreach (var e in entries)
            {
                var installedPack = lib.GetById(e.Id);
                bool installed = installedPack != null;
                var card = new Panel { Height = 56, BackColor = Theme.Card, Width = 900 };
                var name = new Label { Text = e.Metadata.Name, Font = Theme.FontBold, ForeColor = Theme.Text, AutoSize = true, Location = new Point(14, 8) };
                card.Controls.Add(name);
                double mb = e.Download.Size / 1024.0 / 1024.0;
                var sub = new Label { Text = $"{e.Metadata.Brand} · by {e.Metadata.Author} · {mb:0.0} МБ · {e.License.Type}" + (e.Metadata.SupportsKeyUp ? " · key-up ✓" : ""), ForeColor = Theme.Muted, AutoSize = true, Location = new Point(14, 30) };
                card.Controls.Add(sub);
                var btn = new Button { Text = installed ? "Удалить" : "Установить", Size = new Size(110, 28) };
                Theme.StyleButton(btn, !installed);
                btn.Location = new Point(card.Width - 124, 14);
                btn.Anchor = AnchorStyles.Top | AnchorStyles.Right;
                btn.Click += async (s, ev) => await OnRegistryButton(e, btn);
                card.Controls.Add(btn);
                if (Math.Abs(sc - 1f) > 0.01f) card.Scale(new SizeF(sc, sc));
                card.Location = new Point((int)(10 * sc), y);
                card.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
                card.Width = Math.Max((int)(200 * sc), _regList.ClientSize.Width - (int)(40 * sc));
                _installButtons[e.Id] = btn;
                _regList.Controls.Add(card);
                y += card.Height + (int)(8 * sc);
            }
            return y + (int)(8 * sc);
        }

        private async Task OnRegistryButton(RegistryEntry e, Button btn)
        {
            var lib = _core.Library;
            var installed = lib.GetById(e.Id);
            if (installed != null)
            {
                if (_installing.Contains(e.Id)) return;
                SoundpackRegistry.Uninstall(e.Id);
                _core.ReloadLibrary(selectDefaults: true);
                SafeUi(() => { RefreshPackLists(); UpdateStatus(); });
                RenderRegistry();
                return;
            }
            if (_installing.Contains(e.Id)) return;
            _installing.Add(e.Id);
            btn.Text = "…";
            btn.Enabled = false;
            try
            {
                var p = await _registry.InstallAsync(e, new Progress<int>(pct => SafeUi(() => btn.Text = pct + "%")));
                _core.ReloadLibrary(selectDefaults: true);
                // Auto-select first pack of category (as Thock does)
                if (e.Category == "mouse" && _core.MousePack == null) _core.SelectMousePack(p);
                if (e.Category == "keyboard" && _core.KeyboardPack == null) _core.SelectKeyboardPack(p);
                SafeUi(() => { RefreshPackLists(); UpdateStatus(); RenderRegistry(); });
            }
            catch (Exception ex)
            {
                SafeUi(() => { btn.Text = "Ошибка"; MessageBox.Show(this, "Не удалось установить: " + ex.Message, "Thock", MessageBoxButtons.OK, MessageBoxIcon.Warning); });
            }
            finally
            {
                _installing.Remove(e.Id);
                SafeUi(() => { btn.Enabled = true; if (btn.Text == "…" || btn.Text.EndsWith("%")) RenderRegistry(); });
            }
        }

        // ------------------------------------------------------------------
        // Misc
        // ------------------------------------------------------------------

        private void OpenSoundpacksFolder()
        {
            string root = SoundpackLibrary.EnsureRoot();
            try { Process.Start(new ProcessStartInfo("explorer.exe", "\"" + root + "\"") { UseShellExecute = true }); } catch (Exception) { }
        }

        private void ImportDialog()
        {
            using var dlg = new OpenFileDialog
            {
                Title = "Импорт саундпака: выберите zip или config.json (или отмена и укажите папку через «Открыть папку»)",
                Filter = "Саундпак (*.zip;config.json)|*.zip;config.json|Все файлы|*.*",
            };
            if (dlg.ShowDialog(this) == DialogResult.OK)
            {
                try
                {
                    var p = SoundpackRegistry.Import(dlg.FileName);
                    _core.ReloadLibrary(selectDefaults: true);
                    _core.SelectKeyboardPack(p);
                    RefreshPackLists();
                    UpdateStatus();
                }
                catch (Exception ex)
                {
                    MessageBox.Show(this, ex.Message, "Импорт не удался", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                }
            }
        }

        private void StartPipeServer()
        {
            try
            {
                _pipe = new PipeServer();
                _pipe.OnCommand = args =>
                {
                    if (args.Length == 0) return;
                    SafeUi(() => HandlePipeCommand(args));
                };
                _pipe.Start();
            }
            catch (Exception) { }
        }

        private void HandlePipeCommand(string[] args)
        {
            string cmd = args[0].ToLowerInvariant();
            if (cmd == "set-soundpack" && args.Length >= 2)
            {
                var p = _core.Library.GetById(args[1]);
                if (p != null)
                {
                    if (p.Category == "mouse") _core.SelectMousePack(p); else _core.SelectKeyboardPack(p);
                    RefreshPackLists(); UpdateStatus();
                }
            }
            else if (cmd == "set-enabled" && args.Length >= 2)
            {
                string v = args[1].ToLowerInvariant();
                if (v == "true" || v == "1" || v == "yes" || v == "on") { _core.SetEnabled(true); UpdateStatus(); }
                else if (v == "false" || v == "0" || v == "no" || v == "off") { _core.SetEnabled(false); UpdateStatus(); }
            }
            else if (cmd == "reload") { _core.ReloadLibrary(selectDefaults: true); RefreshPackLists(); UpdateStatus(); }
        }

        private void PollCommandFiles()
        {
            try
            {
                string dir = Path.Combine(Settings.Dir, "cmd");
                if (!Directory.Exists(dir)) return;
                foreach (var f in Directory.GetFiles(dir, "*.txt"))
                {
                    string cmd = File.ReadAllText(f).Trim();
                    try { File.Delete(f); } catch (Exception) { }
                    if (cmd.StartsWith("set:"))
                    {
                        var p = _core.Library.GetById(cmd.Substring(4));
                        if (p != null)
                        {
                            if (p.Category == "mouse") _core.SelectMousePack(p); else _core.SelectKeyboardPack(p);
                            RefreshPackLists(); UpdateStatus();
                        }
                    }
                    else if (cmd == "toggle") { _core.ToggleEnabled(); UpdateStatus(); }
                    else if (cmd.StartsWith("enabled:")) { _core.SetEnabled(cmd == "enabled:1"); UpdateStatus(); }
                    else if (cmd == "reload") { _core.ReloadLibrary(selectDefaults: true); RefreshPackLists(); UpdateStatus(); }
                    else if (cmd == "show") { ShowFromTray(); }
                    else if (cmd == "noop") { /* second --background launch while running: stay silent */ }
                }
            }
            catch (Exception) { }
        }

        private void SafeUi(Action a)
        {
            try
            {
                if (IsDisposed) return;
                if (InvokeRequired) BeginInvoke(a); else a();
            }
            catch (Exception) { }
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            RefreshPackLists();
            _ = LoadRegistryAsync();
        }
    }
}
