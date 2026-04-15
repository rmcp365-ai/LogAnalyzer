using System;using System.Collections.Generic;using System.Diagnostics;using System.Drawing;using System.IO;using System.Linq;using System.Threading.Tasks;using System.Windows.Forms;
using LogAnalyzer.Controls;using LogAnalyzer.Views;
namespace LogAnalyzer
{
    public partial class MainForm : Form
    {
        private SidebarPanel _sidebar; private MButton _btnFolder, _btnFile, _btnClear, _btnReset, _btnSrcFilter;
        private DashboardView _vDash; private MergedLogView _vMerged; private InsightView _vInsight;
        private GapView _vGap; private ReplayView _vReplay;
        private BookmarkPanel _vBookmarks; private ExportView _vExport;
        private MButton _btnOffset, _btnTemplates;
        private LogAnalyzer.Controls.MSegment _segUnit;
        // Unit 필터 UI (2단 상단바)
        private MButton _btnUnitAll, _btnUnitByUnit;
        private LogAnalyzer.Controls.BPanel _unitBarHost;
        private Label _lblUnitStatus;
        // 글로벌 시간 범위 (모든 뷰 공용)
        private DTextBox _txtGlobalFrom, _txtGlobalTo;
        private MButton _btnGlobalFromPick, _btnGlobalToPick, _btnGlobalApply, _btnGlobalReset;
        private TimeSpan? _globalFromTime, _globalToTime;
        private Dictionary<string, int> _sourceOffsets = new Dictionary<string, int>();
        private readonly Dictionary<string, Control> _views = new Dictionary<string, Control>();
        private string _activeView = "dashboard";
        private LogEntry[] _allEntries = new LogEntry[0], _filteredEntries = new LogEntry[0];
        // 뷰 전달용 List 래퍼 — 배열→List 변환을 필터 변경 시 1회만 수행 (탭 전환마다 복사 방지)
        private List<LogEntry> _filteredList = new List<LogEntry>();
        private List<LogEntry> _allList = new List<LogEntry>();
        // 소스 캐시 — 로드 시 1회 계산하여 ApplyFilters/OnSrcFilter/UpdateSrcBtn 재계산 제거
        private int _sourceCount;
        private List<string> _sourceListCache = new List<string>();
        private Dictionary<string, int> _sourceCountCache = new Dictionary<string, int>(StringComparer.Ordinal);
        private List<string> _eventTypeListCache = new List<string>();
        private AnalysisResult _analysis = new AnalysisResult();
        private HashSet<string> _enabledSources = new HashSet<string>();
        private List<string> _loadedPaths = new List<string>();
        private bool _isLoading; private string _statusText = "", _searchText = "";
        private readonly Timer _debounce = new Timer();
        private int _dataVer; private readonly Dictionary<string, int> _viewVer = new Dictionary<string, int>();
        private static readonly string[] TabOrder = { "dashboard", "merged", "insight", "gap", "replay", "bookmarks", "export" };
        protected override CreateParams CreateParams { get { var cp = base.CreateParams; cp.ExStyle |= 0x02000000; return cp; } }
        private FileSystemWatcher _cfgWatcher;
        private readonly Timer _cfgReloadDebounce = new Timer();
        public MainForm()
        {
            // UI 설정 로드 (Theme.UseAutoUnit / ShowEventTypeColumn 등) — 컨트롤 생성 전
            Theme.LoadUserSettings();
            InitializeComponent(); Setup(); SetupViews(); SetupEvents();
        // 전역 Unit 필터 변경 → ApplyFilters 재실행
            LogParser.UnitFilterChanged += () =>
            {
                if (IsHandleCreated)
                    BeginInvoke((Action)(() => { RebuildUnitBarMain(); ApplyFilters(); }));
            };
            // 창 크기/위치/상태 복원 — 화면 영역 안에 있을 때만 적용
            try
            {
                if (Theme.WinW > 100 && Theme.WinH > 100)
                {
                    var sb = Screen.FromPoint(new Point(Theme.WinX, Theme.WinY)).WorkingArea;
                    if (Theme.WinX >= sb.Left - 10 && Theme.WinX < sb.Right - 100 &&
                        Theme.WinY >= sb.Top - 10 && Theme.WinY < sb.Bottom - 100)
                    {
                        StartPosition = FormStartPosition.Manual;
                        Location = new Point(Theme.WinX, Theme.WinY);
                        Size = new Size(Theme.WinW, Theme.WinH);
                    }
                }
                if (Theme.WinState == 1) WindowState = FormWindowState.Maximized;
            }
            catch { }
            // Closing 시 현재 창 상태 저장
            FormClosing += (s, e) =>
            {
                try
                {
                    if (WindowState == FormWindowState.Normal)
                    { Theme.WinX = Location.X; Theme.WinY = Location.Y; Theme.WinW = Size.Width; Theme.WinH = Size.Height; Theme.WinState = 0; }
                    else if (WindowState == FormWindowState.Maximized)
                    { Theme.WinX = RestoreBounds.X; Theme.WinY = RestoreBounds.Y; Theme.WinW = RestoreBounds.Width; Theme.WinH = RestoreBounds.Height; Theme.WinState = 1; }
                    Theme.SaveUserSettings();
                }
                catch { }
            };
            _debounce.Interval = 80; _debounce.Tick += (s, e) => { _debounce.Stop(); ApplyFilters(); };
            // Config 폴더 INI 변경 감지 → 500ms debounce 후 자동 reload
            _cfgReloadDebounce.Interval = 500;
            _cfgReloadDebounce.Tick += (s, e) => { _cfgReloadDebounce.Stop(); ReloadConfigFromIni(); };
            try
            {
                // Application 초기화 후 한 번 더 INI 파일 존재 보장
                //   (static LogParser() 시점에 ConfigDir 이 비정상이었을 수 있음)
                if (!File.Exists(IniFile.EventRulesPath))
                    LogParser.SaveEventRulesToIni(IniFile.EventRulesPath);
                if (!File.Exists(IniFile.SequencesPath))
                    LogParser.SaveSequencesToIni(IniFile.SequencesPath);
            }
            catch { }
            try
            {
                _cfgWatcher = new FileSystemWatcher(IniFile.ConfigDir, "*.ini")
                { NotifyFilter = NotifyFilters.LastWrite | NotifyFilters.FileName | NotifyFilters.Size, EnableRaisingEvents = true };
                FileSystemEventHandler h = (s, e) => { try { BeginInvoke((Action)(() => { _cfgReloadDebounce.Stop(); _cfgReloadDebounce.Start(); })); } catch { } };
                _cfgWatcher.Changed += h; _cfgWatcher.Created += h; _cfgWatcher.Deleted += h;
                _cfgWatcher.Renamed += (s, e) => h(s, e);
            }
            catch { }
            _statusText = "준비 완료 | Ctrl+O: 폴더 | Ctrl+F: 검색 | F1~F8: 탭 | Ctrl+R: 초기화"; ShowView("dashboard"); }

        // Config INI 재로드 + 기존 entries 재분류 + ApplyFilters
        private void ReloadConfigFromIni()
        {
            try
            {
                if (File.Exists(IniFile.EventRulesPath)) LogParser.LoadEventRulesFromIni(IniFile.EventRulesPath);
                if (File.Exists(IniFile.SequencesPath)) LogParser.LoadSequencesFromIni(IniFile.SequencesPath);
                // user_settings.ini 도 reload (창 크기는 적용 안 함, 토글만)
                if (File.Exists(IniFile.UserSettingsPath)) Theme.LoadUserSettings();
                if (_allEntries.Length > 0)
                {
                    LogParser.ReclassifyEntries(_allEntries, true);
                    ApplyFilters();
                }
                Toast.Show("Config 자동 reload — 룰/핸드셰이크/시퀀스 적용", Theme.Accent);
            }
            catch (Exception ex) { Toast.Show("Config reload 실패: " + ex.Message, Theme.Red); }
        }
        protected override void OnHandleCreated(EventArgs e) { base.OnHandleCreated(e); ShellDragDropHelper.EnableDragDrop(Handle); }
        protected override void WndProc(ref Message m) { if (ShellDragDropHelper.IsDropMessage(m)) { HandleDrop(ShellDragDropHelper.HandleDropFiles(m)); return; } base.WndProc(ref m); }
        private void HandleDrop(List<string> paths) { if (_isLoading || paths.Count == 0) return;
            var files = new List<string>(); foreach (string p in paths) { if (File.Exists(p)) { string ext = Path.GetExtension(p).ToLowerInvariant(); if (ext == ".txt" || ext == ".log" || ext == ".csv") files.Add(p); } else if (Directory.Exists(p)) files.AddRange(EnumFiles(p)); }
            if (files.Count > 0) LoadAsync(files); }
        private void Setup()
        { _sidebar = new SidebarPanel { Dock = DockStyle.Fill }; _sidebar.TabChanged += id => ShowView(id); pnlSidebar.Controls.Add(_sidebar);
            _btnClear = new MButton { Text = "✕", Size = new Size(24, 24), Location = new Point(234, 12), BaseColor = Theme.A(Theme.Red, 20), TextColor = Theme.Red }; _btnClear.Click += (s, e) => txtSearch.Text = "";
            _btnFolder = new MButton { Text = "폴더", Size = new Size(48, 24), Location = new Point(266, 12), ShowBorder = true }; _btnFolder.Click += OnOpenFolder;
            _btnFile = new MButton { Text = "파일", Size = new Size(48, 24), Location = new Point(320, 12), ShowBorder = true, AccentColor = Theme.Blue }; _btnFile.Click += OnOpenFiles;
            _btnReset = new MButton { Text = "초기화", Size = new Size(52, 24), Location = new Point(374, 12), BaseColor = Theme.A(Theme.Orange, 20), TextColor = Theme.Orange }; _btnReset.Click += OnReset;
            _btnSrcFilter = new MButton { Text = "소스 필터 ▾", Size = new Size(88, 24), Location = new Point(432, 12), TextColor = Theme.Accent, ShowBorder = true }; _btnSrcFilter.Click += OnSrcFilter;

            // 글로벌 시간 범위 (요청: 시작 입력 위치 560, 정렬감 유지)
            var lblFrom = new Label { Text = "시작", ForeColor = Theme.TextMuted, Font = Theme.FSmall, AutoSize = true, Location = new Point(530, 16), BackColor = Color.Transparent };
            _txtGlobalFrom = new DTextBox { Width = 76, Location = new Point(560, 13), Height = 22, Font = Theme.FMono, PlaceholderText = "HH:mm:ss" };
            _btnGlobalFromPick = new MButton { Text = "⏰", Size = new Size(22, 22), Location = new Point(638, 13) };
            _btnGlobalFromPick.Click += (s, e) => PickGlobalTime(_txtGlobalFrom, "시작 시간");
            var lblTo = new Label { Text = "끝", ForeColor = Theme.TextMuted, Font = Theme.FSmall, AutoSize = true, Location = new Point(666, 16), BackColor = Color.Transparent };
            _txtGlobalTo = new DTextBox { Width = 76, Location = new Point(684, 13), Height = 22, Font = Theme.FMono, PlaceholderText = "HH:mm:ss" };
            _btnGlobalToPick = new MButton { Text = "⏰", Size = new Size(22, 22), Location = new Point(762, 13) };
            _btnGlobalToPick.Click += (s, e) => PickGlobalTime(_txtGlobalTo, "끝 시간");
            _btnGlobalApply = new MButton { Text = "적용", Size = new Size(36, 22), Location = new Point(788, 13), ShowBorder = true, AccentColor = Theme.Accent };
            _btnGlobalApply.Click += (s, e) => ApplyGlobalTimeRange();
            _btnGlobalReset = new MButton { Text = "전체", Size = new Size(36, 22), Location = new Point(828, 13), TextColor = Theme.Orange };
            _btnGlobalReset.Click += (s, e) => ResetGlobalTimeRange();

            pnlTopBar.Controls.AddRange(new Control[] { _btnClear, _btnFolder, _btnFile, _btnReset, _btnSrcFilter,
                lblFrom, _txtGlobalFrom, _btnGlobalFromPick, lblTo, _txtGlobalTo, _btnGlobalToPick, _btnGlobalApply, _btnGlobalReset });

            // 시간 보정 / 템플릿 버튼 (총 카운트 배지 왼쪽 영역, 우측 정렬)
            _btnOffset = new MButton { Text = "⏱ 시간 보정", Size = new Size(86, 24), ShowBorder = true, AccentColor = Theme.Yellow, Anchor = AnchorStyles.Top | AnchorStyles.Right };
            _btnOffset.Click += OnOffset;
            _btnTemplates = new MButton { Text = "⚙ 템플릿", Size = new Size(72, 24), ShowBorder = true, AccentColor = Theme.Purple, Anchor = AnchorStyles.Top | AnchorStyles.Right };
            _btnTemplates.Click += OnTemplates;

            // 시간 단위 토글 (ms / 자동)
            _segUnit = new LogAnalyzer.Controls.MSegment { LabelA = "ms", LabelB = "자동", Size = new Size(76, 22), SelectedIndex = Theme.UseAutoUnit ? 1 : 0, Anchor = AnchorStyles.Top | AnchorStyles.Right };
            _segUnit.SelectionChanged += idx => { Theme.SetUnitMode(idx == 1); Theme.SaveUserSettings(); InvalidateAllViews(); };
            pnlTopBar.Controls.Add(_btnOffset); pnlTopBar.Controls.Add(_btnTemplates); pnlTopBar.Controls.Add(_segUnit);

            // 2단 Unit 필터 바 (y=48~79)
            _btnUnitAll = new MButton { Text = "전체보기", Size = new Size(78, 22), Location = new Point(12, 52), ShowBorder = true, IsFilled = !LogParser.UnitMode, AccentColor = Theme.Accent };
            _btnUnitByUnit = new MButton { Text = "유닛별 보기", Size = new Size(92, 22), Location = new Point(94, 52), ShowBorder = true, IsFilled = LogParser.UnitMode, AccentColor = Theme.Accent };
            _btnUnitAll.Click += (s, e) =>
            {
                if (!LogParser.UnitMode) return;
                LogParser.UnitMode = false;
                _btnUnitAll.IsFilled = true; _btnUnitByUnit.IsFilled = false; _btnUnitAll.Invalidate(); _btnUnitByUnit.Invalidate();
                RebuildUnitBarMain(); LogParser.RaiseUnitFilterChanged();
            };
            _btnUnitByUnit.Click += (s, e) =>
            {
                if (LogParser.UnitMode) return;
                LogParser.UnitMode = true;
                if (LogParser.UnitOn.Count == 0) foreach (var u in LogParser.DetectedUnits) LogParser.UnitOn.Add(u);
                _btnUnitAll.IsFilled = false; _btnUnitByUnit.IsFilled = true; _btnUnitAll.Invalidate(); _btnUnitByUnit.Invalidate();
                RebuildUnitBarMain(); LogParser.RaiseUnitFilterChanged();
            };
            // Unit 버튼 바 (좌→우 동적 생성)
            _unitBarHost = new LogAnalyzer.Controls.BPanel
            {
                Location = new Point(196, 48), Size = new Size(1200, 30), BackColor = Color.Transparent,
                Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right, AutoScroll = false
            };
            // 상태 배지 (현재 필터 요약)
            _lblUnitStatus = new Label { Text = "", ForeColor = Theme.TextDim, Font = Theme.FSmall, AutoSize = true, Location = new Point(196, 56), BackColor = Color.Transparent };
            pnlTopBar.Controls.Add(_btnUnitAll); pnlTopBar.Controls.Add(_btnUnitByUnit); pnlTopBar.Controls.Add(_unitBarHost); pnlTopBar.Controls.Add(_lblUnitStatus);

            RepositionRightButtons();
            pnlTopBar.Paint += PaintTopBar; SetDB(pnlStatusBar); SetDB(pnlTopBar); pnlStatusBar.Paint += PaintStatusBar;
            txtSearch.TextChanged += (s, e) => { _searchText = txtSearch.Text; _debounce.Stop(); _debounce.Start(); };
            txtSearch.KeyDown += (s, e) => { if (e.KeyCode == Keys.Escape) { txtSearch.Text = ""; e.SuppressKeyPress = true; } };
            SetCue(txtSearch, "검색 (Ctrl+F)"); }
        private void SetupViews()
        { _vDash = new DashboardView { Dock = DockStyle.Fill, Visible = true };
            _vMerged = new MergedLogView { Dock = DockStyle.Fill, Visible = false };
            _vInsight = new InsightView { Dock = DockStyle.Fill, Visible = false };
            _vGap = new GapView { Dock = DockStyle.Fill, Visible = false };
            _vReplay = new ReplayView { Dock = DockStyle.Fill, Visible = false };
            _vBookmarks = new BookmarkPanel { Dock = DockStyle.Fill, Visible = false };
            _vExport = new ExportView { Dock = DockStyle.Fill, Visible = false };
            _views["dashboard"] = _vDash; _views["merged"] = _vMerged; _views["insight"] = _vInsight;
            _views["gap"] = _vGap; _views["replay"] = _vReplay;
            _views["bookmarks"] = _vBookmarks; _views["export"] = _vExport;
            foreach (var v in _views.Values) pnlContent.Controls.Add(v);
            foreach (var k in _views.Keys) _viewVer[k] = -1; }
        private void SetupEvents()
        { KeyDown += OnKeyDown;
            _vDash.NavInsight += () => { ShowView("insight"); _sidebar.ActiveTab = "insight"; };
            _vDash.NavMergedWithFilter += txt => { _vMerged.SetFilter(txt); ShowView("merged"); _sidebar.ActiveTab = "merged"; };
            _vDash.NavInsightWithCycle += eid => { ShowView("insight"); _sidebar.ActiveTab = "insight"; _vInsight.SelectFailureByEntryId(eid); };
            _vMerged.BookmarkToggled += e => { RecountBookmarks(); UpdateBookmarks(); UpdateSidebar(); };
            _vMerged.FilterByText += txt => { if (_vMerged != null) _vMerged.SetFilter(txt); };
            _vMerged.SetGlobalTimeRange += (from, to) => {
                _globalFromTime = from; _globalToTime = to;
                _txtGlobalFrom.Text = $"{(int)from.TotalHours:D2}:{from.Minutes:D2}:{from.Seconds:D2}";
                _txtGlobalTo.Text = $"{(int)to.TotalHours:D2}:{to.Minutes:D2}:{to.Seconds:D2}";
                ApplyFilters(); Toast.Show("선택 범위로 글로벌 시간 설정", Theme.Accent);
            };
            _vReplay.NavigateToMerged += entryId => { ShowView("merged"); _sidebar.ActiveTab = "merged"; _vMerged.ScrollToEntry(entryId); };
            _vReplay.NavigateToMergedMulti += ids => { ShowView("merged"); _sidebar.ActiveTab = "merged"; _vMerged.ScrollToEntries(ids); };
            _vInsight.NavigateToEntry += (tab, entryId) => { ShowView(tab); _sidebar.ActiveTab = tab;
                if (tab == "merged") _vMerged.ScrollToEntry(entryId); };
            _vInsight.NavigateToEntries += (tab, ids) => { ShowView(tab); _sidebar.ActiveTab = tab;
                if (tab == "merged") _vMerged.ScrollToEntries(ids); };
            _vBookmarks.NavigateToEntry += (entry, tab) => { ShowView(tab); _sidebar.ActiveTab = tab;
                if (tab == "merged") _vMerged.ScrollToEntry(entry.Id); };
            _vBookmarks.BookmarkToggled += en => { RecountBookmarks(); UpdateBookmarks(); UpdateSidebar(); };
            _vGap.NavigateToMerged += en => { ShowView("merged"); _sidebar.ActiveTab = "merged"; _vMerged.ScrollToEntry(en.Id); };
            _vGap.FilterByText += txt => _vMerged.SetFilter(txt);
            _vGap.SetGlobalTimeRange += (from, to) => {
                _globalFromTime = from; _globalToTime = to;
                _txtGlobalFrom.Text = $"{(int)from.TotalHours:D2}:{from.Minutes:D2}:{from.Seconds:D2}";
                _txtGlobalTo.Text = $"{(int)to.TotalHours:D2}:{to.Minutes:D2}:{to.Seconds:D2}";
                ApplyFilters(); Toast.Show("선택 범위로 글로벌 시간 설정", Theme.Accent);
            };
            _vGap.BookmarkToggled += en => { RecountBookmarks(); UpdateBookmarks(); UpdateSidebar(); };
            _vInsight.FilterByText += txt => _vMerged.SetFilter(txt);
            _vBookmarks.ClearAllRequested += () => { for (int i = 0; i < _allEntries.Length; i++) _allEntries[i].IsBookmarked = false;
                _bookmarkCount = 0;
                UpdateBookmarks(); UpdateSidebar(); Toast.Show("즐겨찾기 전체 해제", Theme.Orange); };
            // 초기 Unit 필터 UI 상태 반영 (빈 상태 라벨)
            RebuildUnitBarMain();
        }
        protected override void OnResize(EventArgs e) { base.OnResize(e); pnlTopBar.Invalidate(); pnlStatusBar.Invalidate(); RepositionRightButtons(); }

        private void RepositionRightButtons()
        {
            if (_btnOffset == null || _btnTemplates == null) return;
            int rightEdge = pnlTopBar.Width - 256;
            _btnTemplates.Location = new Point(rightEdge - 76, 12);
            _btnOffset.Location = new Point(rightEdge - 76 - 92, 12);
            if (_segUnit != null) _segUnit.Location = new Point(_btnOffset.Left - _segUnit.Width - 8, 13);
        }

        // Unit 필터 바 재구성 (2단 상단바) — 전역 LogParser.UnitOn 기반
        // 유닛별 모드에서도 선택 요약 배지 표시 ("Unit1+2", "Unit1~4 중 3개")
        private void RebuildUnitBarMain()
        {
            if (_unitBarHost == null || _lblUnitStatus == null) return;
            _unitBarHost.Controls.Clear();
            if (!LogParser.UnitMode)
            {
                _unitBarHost.Visible = false;
                _lblUnitStatus.Text = "필터: 전체";
                _lblUnitStatus.ForeColor = Theme.TextDim;
                _lblUnitStatus.Location = new Point(196, 56);
                _lblUnitStatus.Visible = true;
                return;
            }
            _unitBarHost.Visible = true;
            var units = new List<string>(LogParser.DetectedUnits);
            units.Sort(StringComparer.OrdinalIgnoreCase);
            if (units.Count == 0)
            {
                var lbl = new Label { Text = "감지된 Unit 없음 (user_settings.ini [Unit] Pattern 확인)", ForeColor = Theme.TextDim, Font = Theme.FSmall, AutoSize = true, Location = new Point(0, 6), BackColor = Color.Transparent };
                _unitBarHost.Controls.Add(lbl);
                _lblUnitStatus.Visible = false;
                return;
            }
            int x = 0;
            foreach (var unit in units)
            {
                string captured = unit;
                var btn = new MButton
                {
                    Text = unit, Size = new Size(72, 22), Location = new Point(x, 4),
                    ShowBorder = true, IsFilled = LogParser.UnitOn.Contains(unit), AccentColor = Theme.Green
                };
                btn.Click += (s, e) =>
                {
                    if (LogParser.UnitOn.Contains(captured)) LogParser.UnitOn.Remove(captured);
                    else LogParser.UnitOn.Add(captured);
                    btn.IsFilled = LogParser.UnitOn.Contains(captured); btn.Invalidate();
                    LogParser.RaiseUnitFilterChanged();
                };
                _unitBarHost.Controls.Add(btn);
                x += btn.Width + 6;
            }
            // 선택 요약 배지 — 버튼 바 우측에 배치
            int onCount = 0;
            var onSelected = new List<string>();
            foreach (var u in units) if (LogParser.UnitOn.Contains(u)) { onCount++; onSelected.Add(u); }
            string summary;
            Color summaryColor;
            if (onCount == 0) { summary = "필터: 유닛 0개 (Unit 로그 숨김)"; summaryColor = Theme.Orange; }
            else if (onCount == units.Count) { summary = $"필터: 전체 유닛 ({onCount}개)"; summaryColor = Theme.TextDim; }
            else if (onCount <= 3) { summary = "필터: " + string.Join("+", onSelected); summaryColor = Theme.Green; }
            else { summary = $"필터: {onSelected[0]}~{onSelected[onSelected.Count - 1]} 중 {onCount}개"; summaryColor = Theme.Green; }
            _lblUnitStatus.Text = summary;
            _lblUnitStatus.ForeColor = summaryColor;
            // x = 마지막 버튼의 오른쪽 끝 (_unitBarHost 내부 좌표) → 전역 좌표로 변환: 196 + x + 12
            _lblUnitStatus.Location = new Point(196 + x + 12, 56);
            _lblUnitStatus.Visible = true;
        }
        private void InvalidateAllViews()
        {
            foreach (var kv in _views) { try { kv.Value.Invalidate(true); } catch { } }
        }
        private void ShowView(string key)
        { if (!_views.ContainsKey(key)) return;
            if (_activeView == "merged" && key != "merged") _vMerged.ClearHighlight();
            _activeView = key; pnlContent.SuspendLayout();
            foreach (var kv in _views) kv.Value.Visible = kv.Key == key; pnlContent.ResumeLayout(true);
            int ver; if (!_viewVer.TryGetValue(key, out ver) || ver < _dataVer) { RefreshView(key); _viewVer[key] = _dataVer; } }
        private void OnReset(object s, EventArgs e)
        { if (_isLoading) return; _allEntries = new LogEntry[0]; _filteredEntries = new LogEntry[0];
            _filteredList = new List<LogEntry>(); _allList = new List<LogEntry>();
            _bookmarkCount = 0;
            _sourceCount = 0; _sourceListCache.Clear(); _sourceCountCache.Clear(); _eventTypeListCache.Clear();
            _analysis = new AnalysisResult(); _enabledSources.Clear(); _loadedPaths.Clear();
            _searchText = ""; txtSearch.Text = ""; lblTimeRange.Text = "";
            _globalFromTime = null; _globalToTime = null;
            if (_txtGlobalFrom != null) _txtGlobalFrom.Text = "";
            if (_txtGlobalTo != null) _txtGlobalTo.Text = "";
            _sourceOffsets.Clear();
            Theme.ResetSrcColors();
            if (_vInsight != null) _vInsight.ClearCompare();
            _dataVer++; foreach (var k in _viewVer.Keys.ToList()) _viewVer[k] = -1;
            Text = "LogAnalyzer"; UpdateSidebar();
            _btnSrcFilter.Text = "소스 필터 ▾"; _btnSrcFilter.Invalidate();
            _statusText = "초기화 완료"; pnlStatusBar.Invalidate(); pnlTopBar.Invalidate();
            // 모든 뷰에 빈 데이터 로드 (크래시 방지)
            _vDash.LoadData(new List<LogEntry>(), _analysis);
            _vMerged.LoadData(new List<LogEntry>());
            _vBookmarks.LoadBookmarks(new List<LogEntry>());
            ShowView("dashboard"); _sidebar.ActiveTab = "dashboard"; Toast.Show("초기화 완료", Theme.Orange); }
        private void OnSrcFilter(object s, EventArgs e)
        { if (_allEntries.Length == 0) return;
            var menu = new ContextMenuStrip { BackColor = Theme.BgElevated, ForeColor = Theme.Text, Font = Theme.FNorm, ShowImageMargin = false };
            menu.Renderer = new ToolStripProfessionalRenderer(new DarkColorTable());
            // 항목 클릭으로 닫히지 않게 — AppClickedItem 사유 취소
            menu.Closing += (cs, ce) => { if (ce.CloseReason == ToolStripDropDownCloseReason.ItemClicked) ce.Cancel = true; };
            int totalSrc = _sourceCount;
            // 항목을 다시 그리는 헬퍼 — 체크 토글 후 라벨/색 갱신
            Action<ToolStripMenuItem, string, int> refreshItem = (it, src, cnt) => {
                bool en = _enabledSources.Contains(src);
                it.Text = en ? $"✔ {src} ({cnt:N0})" : $"    {src} ({cnt:N0})";
                it.ForeColor = en ? Theme.Src(src) : Theme.TextFaint;
                it.Font = en ? Theme.FBold : Theme.FNorm;
            };
            var allItem = new ToolStripMenuItem($"전체 선택/해제 ({totalSrc})") { ForeColor = Theme.Accent, Font = Theme.FBold };
            // 항목 전체 참조 리스트 (allItem 클릭 시 일괄 갱신)
            var srcItems = new List<(ToolStripMenuItem item, string src, int cnt)>();
            allItem.Click += (s2, e2) => {
                bool all = _enabledSources.Count == totalSrc;
                _enabledSources.Clear();
                if (!all) for (int i = 0; i < _allEntries.Length; i++) _enabledSources.Add(_allEntries[i].Source);
                UpdateSrcBtn();
                // 디바운스 — 연속 토글 시 마지막만 실행
                _debounce.Stop(); _debounce.Start();
                // 모든 항목 라벨 갱신
                foreach (var tup in srcItems) refreshItem(tup.item, tup.src, tup.cnt);
            };
            menu.Items.Add(allItem); menu.Items.Add(new ToolStripSeparator());
            foreach (string src in _sourceListCache.OrderBy(x => x))
            { string cap = src; int cnt; _sourceCountCache.TryGetValue(cap, out cnt);
                var item = new ToolStripMenuItem();
                refreshItem(item, cap, cnt);
                item.Click += (s2, e2) => {
                    if (_enabledSources.Contains(cap)) _enabledSources.Remove(cap);
                    else _enabledSources.Add(cap);
                    UpdateSrcBtn();
                    // 디바운스
                    _debounce.Stop(); _debounce.Start();
                    refreshItem(item, cap, cnt);
                };
                srcItems.Add((item, cap, cnt));
                menu.Items.Add(item); }
            menu.Show(_btnSrcFilter, new Point(0, _btnSrcFilter.Height)); }
        private void UpdateSrcBtn() { int t = _sourceCount;
            _btnSrcFilter.Text = _enabledSources.Count == t ? $"소스 전체({t}) ▾" : $"소스 {_enabledSources.Count}/{t} ▾"; _btnSrcFilter.Invalidate(); }
        private void OnKeyDown(object s, KeyEventArgs e)
        { if (e.Control && !e.Shift && e.KeyCode == Keys.O) { e.SuppressKeyPress = true; OnOpenFolder(this, EventArgs.Empty); return; }
            if (e.Control && e.Shift && e.KeyCode == Keys.O) { e.SuppressKeyPress = true; OnOpenFiles(this, EventArgs.Empty); return; }
            if (e.Control && e.KeyCode == Keys.F) { e.SuppressKeyPress = true; txtSearch.Focus(); txtSearch.SelectAll(); return; }
            if (e.Control && e.KeyCode == Keys.R) { e.SuppressKeyPress = true; OnReset(this, EventArgs.Empty); return; }
            if (e.KeyCode == Keys.Escape && txtSearch.Text.Length > 0) { txtSearch.Text = ""; e.SuppressKeyPress = true; return; }
            if (e.KeyCode >= Keys.F1 && e.KeyCode <= Keys.F9) { int idx = e.KeyCode - Keys.F1;
                if (idx < TabOrder.Length) { e.SuppressKeyPress = true; ShowView(TabOrder[idx]); _sidebar.ActiveTab = TabOrder[idx]; } } }
        private void PaintTopBar(object s, PaintEventArgs pe)
        { var g = pe.Graphics; Theme.Fast(g);
            g.DrawLine(Theme.PnSub, 0, pnlTopBar.Height - 1, pnlTopBar.Width, pnlTopBar.Height - 1);
            // 1단/2단 구분선 (y=47)
            g.DrawLine(Theme.PnSub, 0, 47, pnlTopBar.Width, 47);
            int rx = pnlTopBar.Width - 14; DBadge(g, ref rx, "evt/m", _analysis.EventsPerMin.ToString("F1"), Theme.Green);
            DBadge(g, ref rx, "에러", _analysis.ErrorCount.ToString("N0"), Theme.Red); DBadge(g, ref rx, "총", _analysis.TotalEvents.ToString("N0"), Theme.Accent); }
        private void DBadge(Graphics g, ref int rx, string l, string v, Color c)
        { int bw = 70; rx -= bw + 6; using (var p = Theme.RRect(rx, 8, bw, 32, 8)) { g.FillPath(Theme.Br(Theme.A(c, 12)), p); g.DrawPath(Theme.Pn(Theme.A(c, 30)), p); }
            g.DrawString(l, Theme.FSmall, Theme.BrMuted, rx + 6, 10); g.DrawString(v, Theme.FBold, Theme.Br(c), rx + 6, 22); }
        private void PaintStatusBar(object s, PaintEventArgs pe)
        {
            var g = pe.Graphics; g.FillRectangle(Theme.BrBgPanel, pnlStatusBar.ClientRectangle);
            g.DrawLine(Theme.PnSub, 0, 0, pnlStatusBar.Width, 0);
            g.DrawString(_statusText, Theme.FSmall, Theme.BrFaint, 12, 6);

            // 현재 필터 상태 영역 (중앙)
            int sx = 340;
            if (_allEntries.Length > 0)
            {
                // 총/표시 건수
                string cnt = $"표시 {_filteredEntries.Length:N0} / 전체 {_allEntries.Length:N0}";
                g.DrawString(cnt, Theme.FSmall, Theme.BrDim, sx, 6); sx += TextRenderer.MeasureText(cnt, Theme.FSmall).Width + 14;

                // 시간 범위
                if (_globalFromTime.HasValue || _globalToTime.HasValue)
                {
                    string f = _globalFromTime.HasValue ? $"{(int)_globalFromTime.Value.TotalHours:D2}:{_globalFromTime.Value.Minutes:D2}:{_globalFromTime.Value.Seconds:D2}" : "─";
                    string t = _globalToTime.HasValue ? $"{(int)_globalToTime.Value.TotalHours:D2}:{_globalToTime.Value.Minutes:D2}:{_globalToTime.Value.Seconds:D2}" : "─";
                    string tr = $"⏱ {f}~{t}";
                    g.DrawString(tr, Theme.FSmall, Theme.BrAccent, sx, 6); sx += TextRenderer.MeasureText(tr, Theme.FSmall).Width + 14;
                }
                // 검색어
                if (!string.IsNullOrEmpty(_searchText))
                { string q = $"🔍 \"{_searchText}\""; g.DrawString(q, Theme.FSmall, Theme.BrAccent, sx, 6); sx += TextRenderer.MeasureText(q, Theme.FSmall).Width + 14; }
                // 소스 필터
                int totalSrc = _sourceCount;
                if (_enabledSources.Count != totalSrc)
                { string src = $"소스 {_enabledSources.Count}/{totalSrc}"; g.DrawString(src, Theme.FSmall, Theme.BrOrange, sx, 6); sx += TextRenderer.MeasureText(src, Theme.FSmall).Width + 14; }
                // 시간 보정
                bool hasOffset = false; foreach (var kv in _sourceOffsets) if (kv.Value != 0) { hasOffset = true; break; }
                if (hasOffset) { string off = "⏱보정 적용"; g.DrawString(off, Theme.FSmall, Theme.BrOrange, sx, 6); }
            }
            g.DrawString(DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"), Theme.FSmall, Theme.BrFaint, pnlStatusBar.Width - 126, 6);
        }
        private void OnOpenFolder(object s, EventArgs e) { if (_isLoading) return; using (var d = new FolderBrowserDialog()) { if (d.ShowDialog() != DialogResult.OK) return; var f = EnumFiles(d.SelectedPath); if (f.Count == 0) { MessageBox.Show("로그 파일 없음"); return; } LoadAsync(f); } }
        private void OnOpenFiles(object s, EventArgs e) { if (_isLoading) return; using (var d = new OpenFileDialog { Filter = "로그|*.txt;*.log;*.csv|모든|*.*", Multiselect = true }) { if (d.ShowDialog() != DialogResult.OK) return; LoadAsync(d.FileNames.ToList()); } }
        private List<string> EnumFiles(string root) { var r = new List<string>(); var q = new Queue<string>(); q.Enqueue(root);
            while (q.Count > 0) { string dir = q.Dequeue(); try { foreach (string f in Directory.GetFiles(dir)) { string ext = Path.GetExtension(f).ToLowerInvariant(); if (ext == ".txt" || ext == ".log" || ext == ".csv") r.Add(f); } foreach (string d in Directory.GetDirectories(dir)) q.Enqueue(d); } catch { } } return r; }
        private async void LoadAsync(List<string> files)
        { if (_isLoading) return; _isLoading = true; Cursor = Cursors.WaitCursor; SetStatus($"로딩... {files.Count}개");
            ShowLoadingOverlay($"로그 로드 중... ({files.Count}개 파일)");
            try { var sw = Stopwatch.StartNew(); var list = await Task.Run(() => LogParser.ParseFiles(files)); _allEntries = list.ToArray(); sw.Stop();
                UpdateLoadingOverlay($"분석 중... ({_allEntries.Length:N0}건)");
                RecountBookmarks();
                _loadedPaths = files; _enabledSources.Clear(); for (int i = 0; i < _allEntries.Length; i++) _enabledSources.Add(_allEntries[i].Source);
                RebuildSourceCache();
                UpdateSrcBtn();
                RebuildUnitBarMain(); // 새 파싱 결과의 DetectedUnits 반영
                if (_allEntries.Length > 0)
                { var minT = _allEntries[0].Time; var maxT = _allEntries[_allEntries.Length - 1].Time;
                    _txtGlobalFrom.Text = $"{(int)minT.TotalHours:D2}:{minT.Minutes:D2}:{minT.Seconds:D2}";
                    _txtGlobalTo.Text = $"{(int)maxT.TotalHours:D2}:{maxT.Minutes:D2}:{maxT.Seconds:D2}";
                    _globalFromTime = null; _globalToTime = null; }
                ApplyFilters(); _vExport.LoadFilePaths(_loadedPaths);
                Text = $"LogAnalyzer — {files.Count}개 ({_allEntries.Length:N0}건)";
                SetStatus($"완료: {_allEntries.Length:N0}건 / {sw.ElapsedMilliseconds}ms"); Toast.Show($"{_allEntries.Length:N0}건 ({sw.ElapsedMilliseconds}ms)", Theme.Green); }
            catch (Exception ex) { MessageBox.Show(ex.Message); SetStatus("실패"); }
            finally { _isLoading = false; Cursor = Cursors.Default; HideLoadingOverlay(); } }

        // ─── 로딩 오버레이 ───
        private Panel _loadingOverlay; private Label _loadingLabel;
        private void EnsureLoadingOverlay()
        {
            if (_loadingOverlay != null) return;
            _loadingOverlay = new Panel { BackColor = Color.FromArgb(220, 12, 13, 20), Visible = false, Dock = DockStyle.Fill };
            var card = new Panel { BackColor = Theme.BgElevated, Size = new Size(360, 120), Anchor = AnchorStyles.None };
            _loadingLabel = new Label { Text = "로그 로드 중...", ForeColor = Theme.Accent, Font = Theme.FSub, AutoSize = false, Size = new Size(340, 30), Location = new Point(10, 28), TextAlign = ContentAlignment.MiddleCenter, BackColor = Color.Transparent };
            var hint = new Label { Text = "잠시만 기다려 주세요", ForeColor = Theme.TextDim, Font = Theme.FSmall, AutoSize = false, Size = new Size(340, 20), Location = new Point(10, 64), TextAlign = ContentAlignment.MiddleCenter, BackColor = Color.Transparent };
            var progress = new ProgressBar { Style = ProgressBarStyle.Marquee, MarqueeAnimationSpeed = 30, Size = new Size(320, 8), Location = new Point(20, 92) };
            card.Controls.AddRange(new Control[] { _loadingLabel, hint, progress });
            _loadingOverlay.Controls.Add(card);
            _loadingOverlay.Resize += (s, e) => { card.Location = new Point((_loadingOverlay.Width - card.Width) / 2, (_loadingOverlay.Height - card.Height) / 2); };
            pnlContent.Controls.Add(_loadingOverlay);
            _loadingOverlay.BringToFront();
        }
        private void ShowLoadingOverlay(string msg)
        { EnsureLoadingOverlay();
            _loadingLabel.Text = msg;
            _loadingOverlay.Visible = true; _loadingOverlay.BringToFront();
            _loadingOverlay.Refresh(); }
        private void UpdateLoadingOverlay(string msg)
        { if (_loadingOverlay != null && _loadingOverlay.Visible) { _loadingLabel.Text = msg; _loadingLabel.Refresh(); } }
        private void HideLoadingOverlay()
        { if (_loadingOverlay != null) _loadingOverlay.Visible = false; }
        private void ApplyFilters()
        {
            bool hasTimeFilter = _globalFromTime.HasValue || _globalToTime.HasValue;
            bool hasUnitFilter = LogParser.UnitMode && LogParser.DetectedUnits.Count > 0;
            // 최적화: 전체 선택+빈 검색+시간필터 없음+Unit필터 없음이면 복사 생략
            if (!hasTimeFilter && !hasUnitFilter && string.IsNullOrWhiteSpace(_searchText) && _enabledSources.Count == _sourceCount)
            { _filteredEntries = _allEntries; }
            else
            { string sl = string.IsNullOrWhiteSpace(_searchText) ? null : _searchText.ToLowerInvariant();
                int n = _allEntries.Length;
                // 시간 이진탐색으로 시작/끝 인덱스만 잡음 — _allEntries 는 시간 정렬됨
                int lo = 0, hi = n;
                if (_globalFromTime.HasValue)
                { var fT = _globalFromTime.Value; int l = 0, r = n;
                    while (l < r) { int mid = (l + r) >> 1; if (_allEntries[mid].Time < fT) l = mid + 1; else r = mid; }
                    lo = l; }
                if (_globalToTime.HasValue)
                { var tT = _globalToTime.Value; int l = 0, r = n;
                    while (l < r) { int mid = (l + r) >> 1; if (_allEntries[mid].Time <= tT) l = mid + 1; else r = mid; }
                    hi = l; }
                if (lo < 0) lo = 0; if (hi > n) hi = n; if (lo > hi) lo = hi;
                int span = hi - lo;
                var buf = new LogEntry[span]; int cnt = 0;
                for (int i = lo; i < hi; i++) { var e = _allEntries[i]; if (!_enabledSources.Contains(e.Source)) continue;
                    if (sl != null && e.PayloadLower.IndexOf(sl, StringComparison.Ordinal) < 0 && e.TimeText.IndexOf(_searchText, StringComparison.Ordinal) < 0 && e.SourceLower.IndexOf(sl, StringComparison.Ordinal) < 0 && e.EventTypeLower.IndexOf(sl, StringComparison.Ordinal) < 0) continue;
                    if (hasUnitFilter && !LogParser.UnitPasses(e)) continue;
                    buf[cnt++] = e; }
                _filteredEntries = new LogEntry[cnt]; Array.Copy(buf, _filteredEntries, cnt); }
            // List 래퍼 동기화
            SyncListCaches();
            _analysis = LogParser.Analyze(_filteredEntries, _filteredEntries.Length);
            lblTimeRange.Text = _filteredEntries.Length > 0 ? $"{_filteredEntries[0].TimeText} ~ {_filteredEntries[_filteredEntries.Length - 1].TimeText}" : "";
            _dataVer++; foreach (var k in _viewVer.Keys.ToList()) _viewVer[k] = -1;
            UpdateSidebar(); pnlTopBar.Invalidate(); pnlStatusBar.Invalidate();
            RefreshView(_activeView); _viewVer[_activeView] = _dataVer; }
        private void SyncListCaches()
        {
            // 배열 → List 래퍼 (새 List 할당이지만 내부 배열은 그대로 참조, 각 엔트리 복사는 없음)
            _filteredList = new List<LogEntry>(_filteredEntries);
            _allList = new List<LogEntry>(_allEntries);
        }

        private void RebuildSourceCache()
        {
            var srcSet = new HashSet<string>(StringComparer.Ordinal);
            var evtSet = new HashSet<string>(StringComparer.Ordinal);
            _sourceListCache.Clear();
            _sourceCountCache.Clear();
            _eventTypeListCache.Clear();
            for (int i = 0; i < _allEntries.Length; i++)
            { var e = _allEntries[i];
                if (srcSet.Add(e.Source)) _sourceListCache.Add(e.Source);
                if (evtSet.Add(e.EventType)) _eventTypeListCache.Add(e.EventType);
                int c; _sourceCountCache.TryGetValue(e.Source, out c); _sourceCountCache[e.Source] = c + 1; }
            _sourceCount = srcSet.Count;
            _eventTypeListCache.Sort(StringComparer.Ordinal);
        }

        private int _bookmarkCount = 0;
        private void RecountBookmarks() { int bm = 0; for (int i = 0; i < _allEntries.Length; i++) if (_allEntries[i].IsBookmarked) bm++; _bookmarkCount = bm; }
        private void UpdateSidebar() {
            _sidebar.BookmarkCount = _bookmarkCount; _sidebar.TotalEvents = _analysis.TotalEvents; _sidebar.ErrorCount = _analysis.ErrorCount;
            _sidebar.Invalidate(); _sidebar.Update(); }
        private void UpdateBookmarks() { _vBookmarks.LoadBookmarks(_allList); }
        private void RefreshView(string key) { switch (key) {
            case "dashboard": _vDash.LoadData(_filteredList, _analysis); break;
            case "merged": _vMerged.LoadData(_filteredList); break;
            case "insight": _vInsight.LoadData(_filteredList, _analysis); break;
            case "gap": _vGap.LoadData(_filteredList); break;
            case "replay": _vReplay.LoadData(_filteredList); break;
            case "bookmarks": _vBookmarks.LoadBookmarks(_allList); break;
            case "export": _vExport.LoadData(_filteredList); _vExport.LoadAnalysis(_analysis); break; } }

        private void PickGlobalTime(DTextBox target, string title)
        {
            if (_allEntries.Length == 0) { Toast.Show("로그를 먼저 로드하세요", Theme.Orange); return; }
            TimeSpan minT = _allEntries[0].Time, maxT = _allEntries[_allEntries.Length - 1].Time;
            int h = minT.Hours, m = minT.Minutes, s = minT.Seconds;
            TimeSpan curTs; if (TryParseTS(target.Text, out curTs)) { h = curTs.Hours; m = curTs.Minutes; s = curTs.Seconds; }
            using (var dlg = new TimePickerDialog(title, h, m, s, minT, maxT))
            { if (dlg.ShowDialog(this) == DialogResult.OK) { target.Text = dlg.TimeText; AutoAdjustGlobalRange(target); } }
        }

        private void AutoAdjustGlobalRange(DTextBox source)
        {
            TimeSpan from, to; bool hf = TryParseTS(_txtGlobalFrom.Text, out from), ht = TryParseTS(_txtGlobalTo.Text, out to);
            TimeSpan minT = _allEntries.Length > 0 ? _allEntries[0].Time : TimeSpan.Zero;
            TimeSpan maxT = _allEntries.Length > 0 ? _allEntries[_allEntries.Length - 1].Time : TimeSpan.FromHours(24);
            if (source == _txtGlobalFrom && hf)
            { if (!ht || to <= from) { var t = from.Add(TimeSpan.FromMinutes(30)); if (t > maxT) t = maxT; _txtGlobalTo.Text = $"{(int)t.TotalHours:D2}:{t.Minutes:D2}:{t.Seconds:D2}"; } }
            else if (source == _txtGlobalTo && ht)
            { if (!hf || from >= to) { var t = to.Subtract(TimeSpan.FromMinutes(30)); if (t < minT) t = minT; _txtGlobalFrom.Text = $"{(int)t.TotalHours:D2}:{t.Minutes:D2}:{t.Seconds:D2}"; } }
        }

        private void ApplyGlobalTimeRange()
        {
            TimeSpan from, to; bool hf = TryParseTS(_txtGlobalFrom.Text, out from), ht = TryParseTS(_txtGlobalTo.Text, out to);
            if (!hf && !ht) { Toast.Show("HH:mm:ss 형식으로 입력하세요", Theme.Orange); return; }
            // 입력 범위가 전체 범위와 같고, 현재도 전체 범위 상태면 리턴
            if (_allEntries.Length > 0)
            {
                TimeSpan minT = _allEntries[0].Time;
                TimeSpan maxT = _allEntries[_allEntries.Length - 1].Time;
                bool reqFull = (!hf || from <= minT) && (!ht || to >= maxT);
                bool curFull = !_globalFromTime.HasValue && !_globalToTime.HasValue;
                if (reqFull && curFull) { Toast.Show("이미 전체 시간 범위", Theme.TextMuted); return; }
            }
            _globalFromTime = hf ? (TimeSpan?)from : null;
            _globalToTime = ht ? (TimeSpan?)to : null;
            ApplyFilters(); Toast.Show($"시간 범위 적용", Theme.Accent);
        }

        private void ResetGlobalTimeRange()
        {
            // 이미 전체 범위면 아무 작업도 하지 않음
            if (!_globalFromTime.HasValue && !_globalToTime.HasValue) return;
            _globalFromTime = null; _globalToTime = null;
            if (_allEntries.Length > 0)
            {
                var minT = _allEntries[0].Time; var maxT = _allEntries[_allEntries.Length - 1].Time;
                _txtGlobalFrom.Text = $"{(int)minT.TotalHours:D2}:{minT.Minutes:D2}:{minT.Seconds:D2}";
                _txtGlobalTo.Text = $"{(int)maxT.TotalHours:D2}:{maxT.Minutes:D2}:{maxT.Seconds:D2}";
            }
            else { _txtGlobalFrom.Text = ""; _txtGlobalTo.Text = ""; }
            ApplyFilters(); Toast.Show("시간 범위 전체 복원", Theme.Green);
        }

        private bool TryParseTS(string s, out TimeSpan ts)
        { ts = TimeSpan.Zero; if (string.IsNullOrWhiteSpace(s)) return false;
            var p = s.Trim().Split(':'); if (p.Length < 2) return false; int h, m, sec = 0;
            if (!int.TryParse(p[0], out h) || !int.TryParse(p[1], out m)) return false;
            if (p.Length >= 3) int.TryParse(p[2].Split('.')[0], out sec); ts = new TimeSpan(h, m, sec); return true; }

        private void OnOffset(object s, EventArgs e)
        {
            if (_allEntries.Length == 0) { Toast.Show("로그를 먼저 로드하세요", Theme.Orange); return; }
            var sources = _sourceListCache.OrderBy(x => x).ToList();
            using (var dlg = new SourceOffsetDialog(sources, _sourceOffsets, new List<LogEntry>(_allEntries)))
            { if (dlg.ShowDialog(this) == DialogResult.OK) { _sourceOffsets = dlg.Result;
                ApplyOffsets(); ApplyFilters(); Toast.Show("시간 보정 적용", Theme.Yellow); } }
        }

        private void OnTemplates(object s, EventArgs e)
        {
            // 사용 가능 이벤트 = 현재 EventType + 사용자 룰 이름
            var availableTypes = _eventTypeListCache.Count > 0
                ? new List<string>(_eventTypeListCache)
                : new List<string>();
            foreach (var r in LogParser.CustomEventRules)
                if (!string.IsNullOrEmpty(r.Name) && !availableTypes.Contains(r.Name)) availableTypes.Add(r.Name);

            // 머지 로그의 모든 페이로드에서 단어 추출 (패턴 검색용)
            var words = ExtractWordsFromEntries();

            using (var dlg = new SequenceTemplateDialog(availableTypes, words))
            {
                dlg.ShowDialog(this);
                // 변경 없음 → 재분석/재분류 모두 생략
                if (!dlg.HasChanges) return;
                // 변경 사항을 INI 로 즉시 영속화 (Config 폴더)
                try
                {
                    LogParser.SaveEventRulesToIni(IniFile.EventRulesPath);
                    LogParser.SaveSequencesToIni(IniFile.SequencesPath);
                }
                catch { }
                // 룰 변경 시 → 기존 LogEntry 재분류
                if (dlg.RulesChanged && _allEntries.Length > 0)
                {
                    LogParser.BumpRulesVersion(); // 룰 캐시 무효화
                    LogParser.ReclassifyEntries(_allEntries, true);
                    Toast.Show("이벤트 룰 적용 — 재분류 완료", Theme.Yellow);
                }
                // 분석 재실행
                if (_allEntries.Length > 0) { ApplyFilters(); Toast.Show("템플릿 적용 완료", Theme.Purple); }
            }
        }

        // 머지 로그 페이로드에서 고유 단어(n-gram 포함) 추출 — 패턴 선택용
        // 2자 이상, 공백/구두점으로 분리, 빈도 높은 순, 최대 5000개
        private List<string> ExtractWordsFromEntries()
        {
            var freq = new Dictionary<string, int>(4096);
            char[] sep = { ' ', '\t', ',', ';', '|', '(', ')', '[', ']', '{', '}', '<', '>', '=', '"', '\'', '/', '\\', '\r', '\n' };
            int limit = Math.Min(_allEntries.Length, 200000); // 대용량 방지 상한
            for (int i = 0; i < limit; i++)
            {
                var p = _allEntries[i].Payload; if (string.IsNullOrEmpty(p)) continue;
                var parts = p.Split(sep, StringSplitOptions.RemoveEmptyEntries);
                for (int k = 0; k < parts.Length; k++)
                { var w = parts[k]; if (w.Length < 2 || w.Length > 40) continue;
                    int v; if (freq.TryGetValue(w, out v)) freq[w] = v + 1; else freq[w] = 1; }
                // 2-gram (연속 단어 쌍) — 핸드셰이크/상태명 포착
                for (int k = 0; k + 1 < parts.Length && k < 40; k++)
                { if (parts[k].Length < 2 || parts[k + 1].Length < 2) continue;
                    string bi = parts[k] + " " + parts[k + 1];
                    if (bi.Length > 60) continue;
                    int v; if (freq.TryGetValue(bi, out v)) freq[bi] = v + 1; else freq[bi] = 1; }
            }
            // 빈도 2회 이상 + 빈도 내림차순
            return freq.Where(kv => kv.Value >= 2).OrderByDescending(kv => kv.Value).Select(kv => kv.Key).Take(5000).ToList();
        }

        private void ApplyOffsets()
        {
            // 원본 시간으로 리셋 후 오프셋 재적용
            for (int i = 0; i < _allEntries.Length; i++)
            { var e = _allEntries[i];
                int off; if (_sourceOffsets.TryGetValue(e.Source, out off) && off != 0)
                    e.Time = e.OriginalTime.Add(TimeSpan.FromMilliseconds(off));
                else
                    e.Time = e.OriginalTime;
                e.TimeText = $"{(int)e.Time.TotalHours:D2}:{e.Time.Minutes:D2}:{e.Time.Seconds:D2}.{e.Time.Milliseconds:D3}";
                e.HourIndex = (int)e.Time.TotalHours; if (e.HourIndex < 0) e.HourIndex = 0; if (e.HourIndex >= 24) e.HourIndex = 23;
            }
            // 시간 재정렬
            Array.Sort(_allEntries, (a, b) => a.Time.CompareTo(b.Time));
        }
        private void SetStatus(string t) { _statusText = t; pnlStatusBar.Invalidate(); }
        private static void SetDB(Control c) { typeof(Control).GetProperty("DoubleBuffered", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)?.SetValue(c, true, null); }
        [System.Runtime.InteropServices.DllImport("user32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
        private static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wp, string lp);
        private static void SetCue(TextBox tb, string t) { SendMessage(tb.Handle, 0x1501, (IntPtr)1, t); }
    }
    internal class DarkColorTable : ProfessionalColorTable
    { public override Color MenuBorder { get { return Theme.Border; } }
        public override Color MenuItemBorder { get { return Theme.A(Theme.Accent, 60); } }
        public override Color MenuItemSelected { get { return Theme.BgCardHover; } }
        public override Color ToolStripDropDownBackground { get { return Theme.BgElevated; } }
        public override Color MenuItemSelectedGradientBegin { get { return Theme.A(Theme.Accent, 25); } }
        public override Color MenuItemSelectedGradientEnd { get { return Theme.A(Theme.Accent, 25); } }
        public override Color MenuItemPressedGradientBegin { get { return Theme.A(Theme.Accent, 40); } }
        public override Color MenuItemPressedGradientEnd { get { return Theme.A(Theme.Accent, 40); } }
        public override Color ImageMarginGradientBegin { get { return Theme.BgElevated; } }
        public override Color ImageMarginGradientMiddle { get { return Theme.BgElevated; } }
        public override Color ImageMarginGradientEnd { get { return Theme.BgElevated; } }
        public override Color SeparatorDark { get { return Theme.Border; } }
        public override Color SeparatorLight { get { return Theme.BgElevated; } } }
}
