using System;using System.Collections.Generic;using System.Drawing;using System.IO;using System.IO.Compression;using System.Linq;using System.Text;using System.Windows.Forms;
namespace LogAnalyzer.Views
{
    public class GapView : Panel
    { private readonly LogAnalyzer.Controls.DListView _lv; private readonly TrackBar _slider; private readonly Label _threshLbl, _totalLbl;
        private readonly Timer _debTimer;
        private List<LogEntry> _entries = new List<LogEntry>(); private List<GapInfo> _gaps = new List<GapInfo>(); private double _threshMs = 1000;
        public event Action<LogEntry> NavigateToMerged;
        public event Action<string> FilterByText;
        public event Action<TimeSpan, TimeSpan> SetGlobalTimeRange;
        public event Action<LogEntry> BookmarkToggled;
        public GapView()
        { BackColor = Theme.BgDark; Dock = DockStyle.Fill;
            var top = new LogAnalyzer.Controls.BPanel { Dock = DockStyle.Top, Height = 62, BackColor = Theme.BgPanel };
            top.Paint += (s, e) => { e.Graphics.DrawLine(Theme.PnSub, 0, 61, top.Width, 61); e.Graphics.DrawString("갭/비가동 분석", Theme.FSub, Theme.BrText, 12, 6); };
            var sl = new Label { Text = "임계값:", ForeColor = Theme.TextMuted, Font = Theme.FSmall, AutoSize = true, Location = new Point(12, 36), BackColor = Color.Transparent };
            _slider = new TrackBar { Minimum = 100, Maximum = 60000, Value = 1000, TickFrequency = 5000, Width = 140, Location = new Point(54, 30), Height = 26, BackColor = Theme.BgPanel };
            _debTimer = new Timer { Interval = 50 };
            _debTimer.Tick += (s, e) => { _debTimer.Stop(); Recalc(); };
            EventHandler onSliderChange = (s, e) => { _threshMs = _slider.Value; _threshLbl.Text = $"{(_threshMs / 1000):F1}s"; _debTimer.Stop(); _debTimer.Start(); };
            _slider.Scroll += (s, e) => onSliderChange(s, e);
            _slider.ValueChanged += onSliderChange;
            _slider.KeyUp += (s, e) => onSliderChange(s, e);
            _threshLbl = new Label { Text = "1.0s", ForeColor = Theme.Accent, Font = Theme.FSmall, AutoSize = true, Location = new Point(200, 36), BackColor = Color.Transparent };
            _totalLbl = new Label { Text = "", ForeColor = Theme.Orange, Font = Theme.FSmall, AutoSize = true, Location = new Point(12, 6), BackColor = Color.Transparent };
            top.Controls.AddRange(new Control[] { sl, _slider, _threshLbl, _totalLbl });
            _lv = new LogAnalyzer.Controls.DListView { Dock = DockStyle.Fill, MultiSelect = true };
            _lv.Columns.Add("#", 44); _lv.Columns.Add("구간 시작", 88); _lv.Columns.Add("구간 끝", 88);
            _lv.Columns.Add("소요", 70); _lv.Columns.Add("이전 이벤트", 220); _lv.Columns.Add("이후 이벤트", 220);
            _lv.Resize += (s, e) => {
                int fw = 44 + 88 + 88 + 70;
                int av = (_lv.ClientSize.Width - fw) / 2;
                if (av > 100) { _lv.Columns[4].Width = av; _lv.Columns[5].Width = av; }
                else { _lv.Columns[4].Width = 100; _lv.Columns[5].Width = 100; } };
            _lv.MouseUp += OnLvMouseUp;
            _lv.DoubleClick += (s, e) => { if (_lv.SelectedItems.Count > 0) { var en = _lv.SelectedItems[0].Tag as LogEntry; if (en != null) NavigateToMerged?.Invoke(en); } };
            // 총계 라벨 — 우측에서 20px 더 안쪽으로 + 잘림 방지
            top.Resize += (s, e) => { _totalLbl.Location = new Point(Math.Max(100, top.Width - _totalLbl.PreferredWidth - 32), 6); };
            Theme.UnitModeChanged += () => { if (this.IsHandleCreated && !this.IsDisposed) this.BeginInvoke((Action)Recalc); };
            Controls.Add(_lv); Controls.Add(top); }

        private void OnLvMouseUp(object s, MouseEventArgs e)
        {
            if (e.Button != MouseButtons.Right || _lv.SelectedItems.Count == 0) return;
            var sel = new List<LogEntry>();
            foreach (ListViewItem it in _lv.SelectedItems) { var en = it.Tag as LogEntry; if (en != null) sel.Add(en); }
            if (sel.Count == 0) return;
            var menu = LogAnalyzer.Controls.ContextMenuHelper.BuildEntryMenu(sel,
                null,
                en => NavigateToMerged?.Invoke(en),
                txt => FilterByText?.Invoke(txt),
                (f, t) => SetGlobalTimeRange?.Invoke(f, t),
                en => { en.IsBookmarked = !en.IsBookmarked; BookmarkToggled?.Invoke(en); _lv.Invalidate(); });
            menu.Show(_lv, e.Location);
        }
        public void LoadData(List<LogEntry> entries) { _entries = entries ?? new List<LogEntry>(); Recalc(); }
        public void ScrollToEntry(int entryId) { for (int i = 0; i < _lv.Items.Count; i++) { var t = _lv.Items[i].Tag as LogEntry; if (t != null && t.Id == entryId) { _lv.EnsureVisible(i); _lv.Items[i].Selected = true; break; } } }
        private void Recalc()
        { _gaps.Clear(); for (int i = 1; i < _entries.Count; i++) { double d = (_entries[i].Time - _entries[i - 1].Time).TotalMilliseconds; if (d >= _threshMs) _gaps.Add(new GapInfo { Before = _entries[i - 1], After = _entries[i], DeltaMs = d }); }
            _gaps.Sort((a, b) => b.DeltaMs.CompareTo(a.DeltaMs)); double total = 0; for (int i = 0; i < _gaps.Count; i++) total += _gaps[i].DeltaMs;
            string summaryText = _gaps.Count == 0 ? "총 0건" :
                $"총 {Theme.FmtDur(total)} · {_gaps.Count}건 · 최대 {Theme.FmtDur(_gaps[0].DeltaMs)} @{_gaps[0].Before.TimeText}";
            _totalLbl.Text = summaryText;
            var top = _totalLbl.Parent; if (top != null) _totalLbl.Location = new Point(Math.Max(100, top.Width - _totalLbl.PreferredWidth - 32), 6);
            _lv.Items.Clear(); _lv.BeginUpdate();
            try { for (int i = 0; i < Math.Min(_gaps.Count, 200); i++) { var gap = _gaps[i];
                var it = new ListViewItem((i + 1).ToString()); it.SubItems.Add(gap.Before.TimeText); it.SubItems.Add(gap.After.TimeText);
                it.SubItems.Add(Theme.FmtDur(gap.DeltaMs));
                it.SubItems.Add(gap.Before.Payload); it.SubItems.Add(gap.After.Payload); it.Tag = gap.Before; _lv.Items.Add(it); } } finally { _lv.EndUpdate(); } } }
    public class ExportView : Panel
    { private readonly LogAnalyzer.Controls.MButton _csvBtn, _jsonBtn, _txtBtn, _pkgBtn; private readonly TextBox _prev; private readonly LogAnalyzer.Controls.DListView _bmList;
        private List<LogEntry> _entries = new List<LogEntry>(); private List<string> _filePaths = new List<string>();
        private AnalysisResult _analysis;
        public ExportView()
        { BackColor = Theme.BgDark; Dock = DockStyle.Fill;
            var top = new LogAnalyzer.Controls.BPanel { Dock = DockStyle.Top, Height = 72, BackColor = Theme.BgPanel };
            top.Paint += (s, e) => { e.Graphics.DrawLine(Theme.PnSub, 0, 71, top.Width, 71); e.Graphics.DrawString("내보내기", Theme.FSub, Theme.BrText, 12, 8); };
            _csvBtn = new LogAnalyzer.Controls.MButton { Text = "CSV", Location = new Point(12, 36), Size = new Size(72, 26), IsFilled = true, AccentColor = Theme.Accent }; _csvBtn.Click += (s, e) => Export("csv");
            _jsonBtn = new LogAnalyzer.Controls.MButton { Text = "JSON", Location = new Point(92, 36), Size = new Size(72, 26), IsFilled = true, AccentColor = Theme.Blue }; _jsonBtn.Click += (s, e) => Export("json");
            _txtBtn = new LogAnalyzer.Controls.MButton { Text = "리포트", Location = new Point(172, 36), Size = new Size(72, 26), IsFilled = true, AccentColor = Theme.Green }; _txtBtn.Click += (s, e) => Export("txt");
            _pkgBtn = new LogAnalyzer.Controls.MButton { Text = "📦 증거 패키지", Location = new Point(260, 36), Size = new Size(120, 26), IsFilled = true, AccentColor = Theme.Orange }; _pkgBtn.Click += (s, e) => ExportPackage();
            top.Controls.AddRange(new Control[] { _csvBtn, _jsonBtn, _txtBtn, _pkgBtn });
            var split = new SplitContainer { Dock = DockStyle.Fill, Orientation = Orientation.Horizontal, SplitterDistance = 260, BackColor = Theme.BgDark };
            _prev = new TextBox { Dock = DockStyle.Fill, Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Vertical, BackColor = Theme.BgCard, ForeColor = Theme.TextDim, Font = Theme.FMono, BorderStyle = BorderStyle.None };
            _bmList = new LogAnalyzer.Controls.DListView { Dock = DockStyle.Fill }; _bmList.Columns.Add("★", 26); _bmList.Columns.Add("시간", 130); _bmList.Columns.Add("소스", 120); _bmList.Columns.Add("유형", 100); _bmList.Columns.Add("내용", 600);
            _bmList.Resize += (s, e) => { int fw = 26 + 130 + 120 + 100; int av = _bmList.ClientSize.Width - fw; if (av > 100) _bmList.Columns[4].Width = av; };
            split.Panel1.Controls.Add(_prev); split.Panel2.Controls.Add(_bmList); Controls.Add(split); Controls.Add(top); }
        public void LoadData(List<LogEntry> entries) { _entries = entries ?? new List<LogEntry>(); UpdPrev(); UpdBm(); }
        public void LoadAnalysis(AnalysisResult a) { _analysis = a; }
        public void LoadFilePaths(List<string> paths) { _filePaths = paths ?? new List<string>(); UpdPrev(); }
        private void UpdPrev() { var sb = new StringBuilder(); sb.AppendLine("LogAnalyzer 리포트\n");
            if (_entries.Count > 0) { sb.AppendLine($"범위: {_entries[0].TimeText} ~ {_entries[_entries.Count - 1].TimeText}"); sb.AppendLine($"총: {_entries.Count:N0}건"); }
            if (_filePaths.Count > 0) { sb.AppendLine($"\n파일 ({_filePaths.Count}개):"); foreach (string fp in _filePaths) { try { var fi = new FileInfo(fp); sb.AppendLine($"  {fi.Name} ({fi.Length / 1024.0:F1}KB)"); } catch { } } }
            _prev.Text = sb.ToString(); }
        private void UpdBm() { _bmList.Items.Clear(); _bmList.BeginUpdate(); try { for (int i = 0; i < _entries.Count; i++) { if (!_entries[i].IsBookmarked) continue;
            var it = new ListViewItem("★"); it.SubItems.Add(_entries[i].TimeText); it.SubItems.Add(_entries[i].Source); it.SubItems.Add(_entries[i].EventType); it.SubItems.Add(_entries[i].Payload); it.Tag = _entries[i]; _bmList.Items.Add(it); } } finally { _bmList.EndUpdate(); } }
        private void Export(string fmt) { using (var dlg = new SaveFileDialog { Filter = fmt == "csv" ? "CSV|*.csv" : fmt == "json" ? "JSON|*.json" : "Text|*.txt", FileName = $"logs.{fmt}" })
            { if (dlg.ShowDialog() != DialogResult.OK) return;
                if (fmt == "csv") { using (var w = new StreamWriter(dlg.FileName, false, Encoding.UTF8)) { w.WriteLine("Time,Source,EventType,Payload,Line");
                    for (int i = 0; i < _entries.Count; i++) { var e = _entries[i]; w.WriteLine($"{e.TimeText},{e.Source},{e.EventType},\"{e.Payload.Replace("\"", "\"\"")}\",{e.LineNumber}"); } } }
                else if (fmt == "json") { var sb = new StringBuilder(); sb.AppendLine("[");
                    for (int i = 0; i < _entries.Count; i++) { var e = _entries[i]; string cm = i < _entries.Count - 1 ? "," : "";
                        sb.AppendLine($"  {{\"time\":\"{e.TimeText}\",\"source\":\"{e.Source}\",\"type\":\"{e.EventType}\",\"payload\":\"{e.Payload.Replace("\\", "\\\\").Replace("\"", "\\\"")}\"}}{cm}"); }
                    sb.AppendLine("]"); File.WriteAllText(dlg.FileName, sb.ToString(), Encoding.UTF8); }
                else File.WriteAllText(dlg.FileName, _prev.Text, Encoding.UTF8);
                LogAnalyzer.Controls.Toast.Show($"{fmt.ToUpper()} 저장", Theme.Green); } }

        private void ExportPackage()
        {
            if (_entries.Count == 0) { LogAnalyzer.Controls.Toast.Show("로그를 먼저 로드하세요", Theme.Orange); return; }
            using (var wiz = new EvidencePackageWizard(_entries, _analysis, _filePaths)) { wiz.ShowDialog(this); }
        }
    }

    // 증거 패키지 마법사
    public class EvidencePackageWizard : Form
    {
        private readonly List<LogEntry> _entries; private readonly AnalysisResult _analysis; private readonly List<string> _filePaths;
        private readonly LogAnalyzer.Controls.DTextBox _txtFrom, _txtTo;
        private readonly CheckBox _chkSummary, _chkLog, _chkAnomaly, _chkBookmark, _chkStats;
        private readonly RadioButton _rbInternal, _rbCustomer;
        public EvidencePackageWizard(List<LogEntry> entries, AnalysisResult analysis, List<string> filePaths)
        {
            _entries = entries; _analysis = analysis ?? new AnalysisResult(); _filePaths = filePaths ?? new List<string>();
            FormBorderStyle = FormBorderStyle.FixedDialog; StartPosition = FormStartPosition.CenterParent;
            MaximizeBox = false; MinimizeBox = false; ShowInTaskbar = false;
            Text = "증거 패키지 내보내기 마법사"; Size = new Size(520, 520); BackColor = Theme.BgDark; ForeColor = Theme.Text;

            int y = 12;
            var lblStep1 = new Label { Text = "1) 시간 범위 선택", ForeColor = Theme.Accent, Font = Theme.FBold, AutoSize = true, Location = new Point(16, y), BackColor = Color.Transparent }; y += 24;
            var lblFrom = new Label { Text = "시작:", ForeColor = Theme.TextMuted, Font = Theme.FSmall, AutoSize = true, Location = new Point(20, y + 4), BackColor = Color.Transparent };
            _txtFrom = new LogAnalyzer.Controls.DTextBox { Width = 100, Location = new Point(60, y), Height = 22, Font = Theme.FMono, Text = entries.Count > 0 ? entries[0].TimeText : "" };
            var lblTo = new Label { Text = "끝:", ForeColor = Theme.TextMuted, Font = Theme.FSmall, AutoSize = true, Location = new Point(180, y + 4), BackColor = Color.Transparent };
            _txtTo = new LogAnalyzer.Controls.DTextBox { Width = 100, Location = new Point(210, y), Height = 22, Font = Theme.FMono, Text = entries.Count > 0 ? entries[entries.Count - 1].TimeText : "" };
            var btnAll = new LogAnalyzer.Controls.MButton { Text = "전체", Size = new Size(50, 22), Location = new Point(320, y), ShowBorder = true };
            btnAll.Click += (s, e) => { _txtFrom.Text = entries.Count > 0 ? entries[0].TimeText : ""; _txtTo.Text = entries.Count > 0 ? entries[entries.Count - 1].TimeText : ""; };
            y += 36;

            var lblStep2 = new Label { Text = "2) 포함 항목 선택", ForeColor = Theme.Accent, Font = Theme.FBold, AutoSize = true, Location = new Point(16, y), BackColor = Color.Transparent }; y += 22;
            _chkSummary = MakeCheck("summary.txt — 자동 요약 (의심 원인 + 근거)", 20, y, true); y += 22;
            _chkLog = MakeCheck("filtered_log.csv — 선택 범위 로그", 20, y, true); y += 22;
            _chkAnomaly = MakeCheck("anomalies.json — 이상 탐지 결과", 20, y, true); y += 22;
            _chkBookmark = MakeCheck("bookmarks.csv — 즐겨찾기 항목", 20, y, true); y += 22;
            _chkStats = MakeCheck("stats.txt — 소스/에러/갭 통계", 20, y, true); y += 32;

            var lblStep3 = new Label { Text = "3) 템플릿 선택", ForeColor = Theme.Accent, Font = Theme.FBold, AutoSize = true, Location = new Point(16, y), BackColor = Color.Transparent }; y += 22;
            _rbInternal = new RadioButton { Text = "내부 버전 (전체 로그 + 상세 정보)", ForeColor = Theme.Text, Font = Theme.FNorm, AutoSize = true, Location = new Point(20, y), Checked = true, BackColor = Color.Transparent }; y += 22;
            _rbCustomer = new RadioButton { Text = "고객사 버전 (요약 + 핵심 증거만)", ForeColor = Theme.Text, Font = Theme.FNorm, AutoSize = true, Location = new Point(20, y), BackColor = Color.Transparent }; y += 36;

            var btnExport = new LogAnalyzer.Controls.MButton { Text = "패키지 생성", Size = new Size(140, 32), Location = new Point(180, 432), IsFilled = true, AccentColor = Theme.Green };
            btnExport.Click += (s, e) => GeneratePackage();
            var btnCancel = new LogAnalyzer.Controls.MButton { Text = "취소", Size = new Size(80, 32), Location = new Point(330, 432), ShowBorder = true };
            btnCancel.Click += (s, e) => { DialogResult = DialogResult.Cancel; Close(); };

            Controls.AddRange(new Control[] { lblStep1, lblFrom, _txtFrom, lblTo, _txtTo, btnAll, lblStep2, _chkSummary, _chkLog, _chkAnomaly, _chkBookmark, _chkStats, lblStep3, _rbInternal, _rbCustomer, btnExport, btnCancel });
        }

        private CheckBox MakeCheck(string text, int x, int y, bool ch) { return new CheckBox { Text = text, ForeColor = Theme.Text, Font = Theme.FNorm, AutoSize = true, Location = new Point(x, y), Checked = ch, BackColor = Color.Transparent }; }

        private void GeneratePackage()
        {
            TimeSpan from, to;
            if (!TP(_txtFrom.Text, out from) || !TP(_txtTo.Text, out to)) { MessageBox.Show("시간 형식 오류 (HH:mm:ss)"); return; }
            var subset = _entries.Where(e => e.Time >= from && e.Time <= to).ToList();
            if (subset.Count == 0) { MessageBox.Show("선택 범위에 로그 없음"); return; }

            using (var dlg = new SaveFileDialog { Filter = "ZIP|*.zip", FileName = $"evidence_{DateTime.Now:yyyyMMdd_HHmmss}.zip" })
            {
                if (dlg.ShowDialog() != DialogResult.OK) return;
                string tempDir = Path.Combine(Path.GetTempPath(), "loganalyzer_pkg_" + Guid.NewGuid().ToString("N").Substring(0, 8));
                Directory.CreateDirectory(tempDir);
                try
                {
                    bool isCustomer = _rbCustomer.Checked;
                    if (_chkSummary.Checked) WriteSummary(Path.Combine(tempDir, "summary.txt"), subset, from, to, isCustomer);
                    if (_chkLog.Checked && !isCustomer) WriteCsv(Path.Combine(tempDir, "filtered_log.csv"), subset);
                    if (_chkAnomaly.Checked) WriteAnomaliesJson(Path.Combine(tempDir, "anomalies.json"), subset);
                    if (_chkBookmark.Checked) WriteBookmarks(Path.Combine(tempDir, "bookmarks.csv"));
                    if (_chkStats.Checked) WriteStats(Path.Combine(tempDir, "stats.txt"), subset);

                    if (File.Exists(dlg.FileName)) File.Delete(dlg.FileName);
                    System.IO.Compression.ZipFile.CreateFromDirectory(tempDir, dlg.FileName);
                    LogAnalyzer.Controls.Toast.Show($"패키지 생성 완료 ({subset.Count:N0}건)", Theme.Green);
                    DialogResult = DialogResult.OK; Close();
                }
                catch (Exception ex) { MessageBox.Show("패키지 생성 실패: " + ex.Message); }
                finally { try { Directory.Delete(tempDir, true); } catch { } }
            }
        }

        private bool TP(string s, out TimeSpan ts) { ts = TimeSpan.Zero; if (string.IsNullOrWhiteSpace(s)) return false;
            var p = s.Split(':'); if (p.Length < 2) return false; int h, m, sec = 0;
            if (!int.TryParse(p[0], out h) || !int.TryParse(p[1], out m)) return false;
            if (p.Length >= 3) int.TryParse(p[2].Split('.')[0], out sec); ts = new TimeSpan(h, m, sec); return true; }

        private void WriteSummary(string path, List<LogEntry> subset, TimeSpan from, TimeSpan to, bool isCustomer)
        {
            var sb = new StringBuilder();
            sb.AppendLine("============================================");
            sb.AppendLine("  LogAnalyzer 증거 패키지");
            sb.AppendLine($"  생성: {DateTime.Now:yyyy-MM-dd HH:mm:ss}");
            sb.AppendLine($"  버전: {(isCustomer ? "고객사" : "내부")}");
            sb.AppendLine("============================================\n");
            sb.AppendLine($"문제 시간대: {from:hh\\:mm\\:ss} ~ {to:hh\\:mm\\:ss}");
            sb.AppendLine($"총 로그: {subset.Count:N0}건");
            int errs = subset.Count(e => LogParser.IsErr(e.EventType));
            sb.AppendLine($"에러: {errs}건 ({(subset.Count > 0 ? errs * 100.0 / subset.Count : 0):F1}%)");
            sb.AppendLine();
            sb.AppendLine("─── 의심 원인 ───");
            if (_analysis.Causes.Count > 0)
            { foreach (var c in _analysis.Causes.Take(3)) { sb.AppendLine($"\n[{c.Confidence}] {c.Title}");
                foreach (var ev in c.Evidence) sb.AppendLine($"  · {ev}"); } }
            else sb.AppendLine("(원인 후보 없음)");
            sb.AppendLine();
            sb.AppendLine("─── 관련 소스 / 컴포넌트 ───");
            var srcGroup = subset.GroupBy(e => e.Source).OrderByDescending(g => g.Count()).Take(5);
            foreach (var g in srcGroup) sb.AppendLine($"  {g.Key}: {g.Count():N0}건");
            sb.AppendLine();
            sb.AppendLine("─── 주요 근거 ───");
            if (_analysis.Bursts.Count > 0) sb.AppendLine($"  · 에러 버스트 {_analysis.Bursts.Count}건 감지");
            if (_analysis.Gaps.Count > 0) sb.AppendLine($"  · 비가동 갭 {_analysis.Gaps.Count}건 (최대 {_analysis.Gaps[0].DeltaMs / 1000:F1}초)");
            File.WriteAllText(path, sb.ToString(), Encoding.UTF8);
        }

        private void WriteCsv(string path, List<LogEntry> subset)
        { using (var w = new StreamWriter(path, false, Encoding.UTF8)) { w.WriteLine("Time,Source,EventType,Payload,Line");
            for (int i = 0; i < subset.Count; i++) { var e = subset[i]; w.WriteLine($"{e.TimeText},{e.Source},{e.EventType},\"{e.Payload.Replace("\"", "\"\"")}\",{e.LineNumber}"); } } }

        private void WriteAnomaliesJson(string path, List<LogEntry> subset)
        { var sb = new StringBuilder(); sb.AppendLine("{");
            sb.AppendLine("  \"anomalies\": [");
            for (int i = 0; i < _analysis.Anomalies.Count; i++) { var a = _analysis.Anomalies[i]; string cm = i < _analysis.Anomalies.Count - 1 ? "," : "";
                sb.AppendLine($"    {{\"type\":\"{a.Type}\",\"severity\":\"{a.Severity}\",\"time\":\"{a.TimeText}\",\"description\":\"{a.Description.Replace("\"", "\\\"")}\"}}{cm}"); }
            sb.AppendLine("  ],"); sb.AppendLine("  \"causes\": [");
            for (int i = 0; i < _analysis.Causes.Count; i++) { var c = _analysis.Causes[i]; string cm = i < _analysis.Causes.Count - 1 ? "," : "";
                sb.AppendLine($"    {{\"title\":\"{c.Title.Replace("\"", "\\\"")}\",\"confidence\":\"{c.Confidence}\"}}{cm}"); }
            sb.AppendLine("  ]"); sb.AppendLine("}");
            File.WriteAllText(path, sb.ToString(), Encoding.UTF8); }

        private void WriteBookmarks(string path)
        { var bm = _entries.Where(e => e.IsBookmarked).ToList();
            using (var w = new StreamWriter(path, false, Encoding.UTF8)) { w.WriteLine("Time,Source,EventType,Payload");
            foreach (var e in bm) w.WriteLine($"{e.TimeText},{e.Source},{e.EventType},\"{e.Payload.Replace("\"", "\"\"")}\""); } }

        private void WriteStats(string path, List<LogEntry> subset)
        { var sb = new StringBuilder(); sb.AppendLine("─── 통계 ───\n");
            sb.AppendLine("[소스별]"); foreach (var g in subset.GroupBy(e => e.Source).OrderByDescending(g => g.Count())) sb.AppendLine($"  {g.Key}: {g.Count():N0}");
            sb.AppendLine("\n[유형별]"); foreach (var g in subset.GroupBy(e => e.EventType).OrderByDescending(g => g.Count())) sb.AppendLine($"  {g.Key}: {g.Count():N0}");
            sb.AppendLine("\n[Top 10 갭]"); foreach (var g in _analysis.Gaps.Take(10)) sb.AppendLine($"  {g.Before.TimeText} → {g.After.TimeText}: {g.DeltaMs / 1000:F1}s");
            File.WriteAllText(path, sb.ToString(), Encoding.UTF8); }
    }
}
