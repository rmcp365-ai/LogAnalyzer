using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;
namespace LogAnalyzer.Views
{
    public class MergedLogView : Panel
    {
        private readonly LogAnalyzer.Controls.DListView _lv;
        private readonly LogAnalyzer.Controls.BPanel _detail, _multiPanel;
        private readonly Label _countLbl, _diffLbl;
        private readonly LogAnalyzer.Controls.DTextBox _filter;
        private List<LogEntry> _all = new List<LogEntry>(), _filtered = new List<LogEntry>();
        private LogEntry _selected; private int _selectedIdx = -1; private string _filterText = "";
        // VirtualMode Shift 범위 선택 (SelectedIndices 가 불완전할 때 대체)
        private int _rangeFirst = -1, _rangeLast = -1;
        // 필터 디바운스 (150ms)
        private readonly Timer _filterDebounce = new Timer { Interval = 150 };
        public event Action<LogEntry> BookmarkToggled;
        // Unit 필터 UI 는 MainForm 상단바 2단으로 이동 — 로컬 필드 없음
        public MergedLogView()
        {
            BackColor = Theme.BgDark; Dock = DockStyle.Fill;
            var top = new LogAnalyzer.Controls.BPanel { Dock = DockStyle.Top, Height = 40, BackColor = Theme.BgPanel };
            top.Paint += (s, e) => { e.Graphics.DrawLine(Theme.PnSub, 0, 39, top.Width, 39); e.Graphics.DrawString("머지 로그", Theme.FSub, Theme.BrText, 12, 10); };
            _countLbl = new Label { Text = "0건", ForeColor = Theme.TextMuted, Font = Theme.FSmall, AutoSize = true, Location = new Point(100, 14), BackColor = Color.Transparent };
            _diffLbl = new Label { Text = "", ForeColor = Theme.TextDim, Font = Theme.FSmall, AutoSize = true, Location = new Point(180, 14), BackColor = Color.Transparent };

            // Unit 필터 UI 는 MainForm 상단바 2단으로 이동 — 여기선 기본 텍스트 필터만
            _filter = new LogAnalyzer.Controls.DTextBox { Width = 330, Location = new Point(260, 9), Height = 22, PlaceholderText = "내부 필터 (검색)", Anchor = AnchorStyles.Top | AnchorStyles.Right };
            _filter.TextChanged += (s, e) => { _filterText = _filter.Text; _filterDebounce.Stop(); _filterDebounce.Start(); };
            top.Controls.AddRange(new Control[] { _countLbl, _diffLbl, _filter });
            top.Resize += (s, e) => { _filter.Location = new Point(Math.Max(260, top.Width - _filter.Width - 12), 9); };

            _multiPanel = new LogAnalyzer.Controls.BPanel { Dock = DockStyle.Right, Width = 260, BackColor = Theme.BgPanel, Visible = false, AutoScroll = true };
            _multiPanel.Paint += PaintMulti;
            _lv = new LogAnalyzer.Controls.DListView { Dock = DockStyle.Fill };
            // 컬럼 재배치 — #, 시간, 소스, 유형, U(유닛 번호), 내용, 에러, ★, 라인
            _lv.Columns.Add("#", 80);
            _lv.Columns.Add("시간", 130);
            _lv.Columns.Add("소스", 120);
            _lv.Columns.Add("유형", Theme.ShowEventTypeColumn ? 100 : 0);
            _lv.Columns.Add("U", 32);
            _lv.Columns.Add("내용", 560);
            _lv.Columns.Add("에러", 44);
            _lv.Columns.Add("★", 36);
            _lv.Columns.Add("라인", 80);
            _lv.MultiSelect = true; _lv.VirtualMode = true; _lv.VirtualListSize = 0;
            _lv.RetrieveVirtualItem += OnRetr; _lv.SelectedIndexChanged += OnSel; _lv.DoubleClick += OnDbl;
            _lv.VirtualItemsSelectionRangeChanged += OnRangeSel;
            _lv.MouseUp += OnLvMouseUp;
            _lv.Resize += (s, e) => AutoResize();
            _detail = new LogAnalyzer.Controls.BPanel { Dock = DockStyle.Bottom, Height = 52, BackColor = Theme.BgPanel, Visible = false };
            _detail.Paint += PaintDetail;
            Controls.Add(_lv); Controls.Add(_multiPanel); Controls.Add(_detail); Controls.Add(top);
            _filterDebounce.Tick += (s, e) => { _filterDebounce.Stop(); ApplyFilter(); };
        }

        private void AutoResize()
        {
            if (_lv.Columns.Count < 6) return;
            // 내용(5) 외의 모든 컬럼 실제 Width 합산 → 유형 숨김 시 진짜 더 넓어짐
            int fixW = 0;
            for (int i = 0; i < _lv.Columns.Count; i++) if (i != 5) fixW += _lv.Columns[i].Width;
            int avail = _lv.ClientSize.Width - fixW - 4; // 스크롤바 여유
            if (avail > 200) _lv.Columns[5].Width = avail;
        }
        public void LoadData(List<LogEntry> entries)
        { _all = entries ?? new List<LogEntry>();
            ApplyFilter();
            AutoResize(); }
        public void ScrollToEntry(int entryId)
        { for (int i = 0; i < _filtered.Count; i++) if (_filtered[i].Id == entryId)
            { _lv.HighlightEntryId = entryId; _lv.HighlightEntries = null; _lv.EnsureVisible(i); _lv.SelectedIndices.Clear(); _lv.SelectedIndices.Add(i); _lv.Invalidate(); break; } }

        // 다중 엔트리 강조 + 선택. ids 의 첫 항목=노랑, 마지막=빨강, 중간=초록
        public void ScrollToEntries(List<int> ids)
        {
            if (ids == null || ids.Count == 0) return;
            var dict = new Dictionary<int, Color>();
            for (int k = 0; k < ids.Count; k++)
            { Color c;
                if (k == 0) c = Theme.Yellow;
                else if (k == ids.Count - 1) c = Theme.Red;
                else c = Theme.Green;
                dict[ids[k]] = c; }
            _lv.HighlightEntries = dict;
            _lv.HighlightEntryId = -1;
            // 첫 ID로 스크롤 + 다중 선택 채움 → multiPanel 자동 활성화
            _lv.SelectedIndices.Clear();
            int firstIdx = -1;
            var idSet = new HashSet<int>(ids);
            for (int i = 0; i < _filtered.Count; i++)
            { if (idSet.Contains(_filtered[i].Id))
                { _lv.SelectedIndices.Add(i);
                    if (firstIdx < 0) firstIdx = i; } }
            if (firstIdx >= 0) _lv.EnsureVisible(firstIdx);
            _lv.Invalidate();
            UpdateSelectionPanel();
        }
        public void ClearHighlight() { _lv.HighlightEntryId = -1; _lv.Invalidate(); }
        private void ApplyFilter()
        {
            // Unit 필터는 MainForm.ApplyFilters 에서 이미 적용됨 — 여기선 텍스트 필터만
            IEnumerable<LogEntry> src = _all;
            if (string.IsNullOrWhiteSpace(_filterText)) _filtered = (src as List<LogEntry>) ?? src.ToList();
            else
            {
                string low = _filterText.ToLowerInvariant();
                var r = new List<LogEntry>();
                foreach (var e in src)
                    if (e.PayloadLower.IndexOf(low, StringComparison.Ordinal) >= 0 || e.TimeText.IndexOf(_filterText, StringComparison.Ordinal) >= 0 ||
                        e.SourceLower.IndexOf(low, StringComparison.Ordinal) >= 0 || e.EventTypeLower.IndexOf(low, StringComparison.Ordinal) >= 0) r.Add(e);
                _filtered = r;
            }
            _selected = null; _selectedIdx = -1; _detail.Visible = false; _multiPanel.Visible = false; _diffLbl.Text = ""; _lv.HighlightEntryId = -1; _lv.HighlightEntries = null;
            _lv.BeginUpdate();
            try { _lv.VirtualListSize = _filtered.Count; } catch { _lv.VirtualListSize = 0; }
            _lv.EndUpdate();
            _countLbl.Text = $"{_filtered.Count:N0}건";
        }

        // 컬럼 순서: 0=#, 1=시간, 2=소스, 3=유형, 4=U(유닛 번호), 5=내용, 6=에러, 7=★, 8=라인
        private void OnRetr(object s, RetrieveVirtualItemEventArgs e)
        { if (e.ItemIndex < 0 || e.ItemIndex >= _filtered.Count) { e.Item = new ListViewItem(""); return; }
            var en = _filtered[e.ItemIndex];
            var it2 = new ListViewItem((e.ItemIndex + 1).ToString("N0"));
            it2.SubItems.Add(en.TimeText);
            it2.SubItems.Add(en.Source);
            it2.SubItems.Add(en.EventType);
            it2.SubItems.Add(ExtractUnitNumber(en.Unit));
            it2.SubItems.Add(en.Payload);
            it2.SubItems.Add(LogParser.IsErr(en.EventType) ? "!" : "");
            it2.SubItems.Add(en.IsBookmarked ? "★" : "");
            it2.SubItems.Add(en.LineNumber.ToString());
            it2.Tag = en; e.Item = it2; }

        // "Unit3" → "3", "ooo12" → "12", "" → "-"
        //   en.Unit 은 prefix+숫자 형식 (LogParser.ExtractUnit 반환값) — 끝 숫자만 추출
        private static string ExtractUnitNumber(string unit)
        {
            if (string.IsNullOrEmpty(unit)) return "-";
            int i = unit.Length - 1;
            while (i >= 0 && unit[i] >= '0' && unit[i] <= '9') i--;
            int start = i + 1;
            return start < unit.Length ? unit.Substring(start) : "-";
        }
        private void OnSel(object s, EventArgs e)
        {
            // 일반 단일/Ctrl 다중 선택 — 범위 모드 해제
            if (_lv.SelectedIndices.Count < 2) { _rangeFirst = _rangeLast = -1; }
            UpdateSelectionPanel();
        }

        // VirtualMode에서 Shift+클릭 범위 선택은 이 이벤트로 감지
        private void OnRangeSel(object s, ListViewVirtualItemsSelectionRangeChangedEventArgs e)
        {
            if (!e.IsSelected) { _rangeFirst = _rangeLast = -1; UpdateSelectionPanel(); return; }
            _rangeFirst = e.StartIndex; _rangeLast = e.EndIndex;
            UpdateSelectionPanel(e.StartIndex, e.EndIndex);
        }

        // rangeStart/rangeEnd가 주어지면 해당 범위를 강제로 "선택"으로 간주
        // 그 외엔 _lv.SelectedIndices 사용
        private void UpdateSelectionPanel(int rangeStart = -1, int rangeEnd = -1)
        {
            int count; int first, last;
            if (rangeStart >= 0 && rangeEnd >= rangeStart)
            { first = rangeStart; last = rangeEnd; count = last - first + 1; }
            else
            { var idx = _lv.SelectedIndices;
                count = idx.Count;
                if (count == 0) { first = last = -1; }
                else { first = idx[0]; last = idx[count - 1]; } }

            if (count >= 2 && first >= 0 && first < _filtered.Count && last >= 0 && last < _filtered.Count)
            {
                _diffLbl.Text = $"선택 {count}건  #{first + 1:N0}~#{last + 1:N0}";
                if (!_multiPanel.Visible) { _multiPanel.Visible = true; AutoResize(); }
                _multiPanel.Invalidate();
            }
            else
            { _diffLbl.Text = "";
                if (_multiPanel.Visible) { _multiPanel.Visible = false; AutoResize(); } }

            if (first >= 0 && first < _filtered.Count)
            { _selected = _filtered[first]; _selectedIdx = first; _detail.Visible = true; _detail.Invalidate(); }
            else
            { _selected = null; _selectedIdx = -1; _detail.Visible = false; }
        }
        private void OnDbl(object s, EventArgs e)
        { if (_selected == null) return;
            _selected.IsBookmarked = !_selected.IsBookmarked;
            // 해당 행만 즉시 재요청 (RetrieveVirtualItem 다시 호출 → ★ 갱신)
            int idx = _selectedIdx;
            if (idx >= 0 && idx < _filtered.Count)
            { try { _lv.RedrawItems(idx, idx, false); } catch { _lv.Invalidate(); } }
            else _lv.Invalidate();
            _lv.Update();
            BookmarkToggled?.Invoke(_selected); }

        public event Action<string> FilterByText; // 필터 텍스트 설정
        public event Action<TimeSpan, TimeSpan> SetGlobalTimeRange;

        private void OnLvMouseUp(object s, MouseEventArgs e)
        {
            if (e.Button != MouseButtons.Right) return;
            // 선택 집합 — 범위 모드(Shift) 우선, 없으면 SelectedIndices
            var sel = new List<LogEntry>();
            if (_rangeFirst >= 0 && _rangeLast >= _rangeFirst)
            { int limit = Math.Min(_rangeLast, _filtered.Count - 1);
                for (int i = _rangeFirst; i <= limit; i++) sel.Add(_filtered[i]); }
            else
            { var idx = _lv.SelectedIndices;
                if (idx.Count == 0) return;
                for (int i = 0; i < idx.Count; i++) { int ii = idx[i]; if (ii >= 0 && ii < _filtered.Count) sel.Add(_filtered[ii]); } }
            if (sel.Count == 0) return;

            var menu = new ContextMenuStrip { BackColor = Theme.BgElevated, ForeColor = Theme.Text, Font = Theme.FNorm, ShowImageMargin = false };
            menu.Renderer = new ToolStripProfessionalRenderer(new LogAnalyzer.DarkColorTable());

            var hdr = new ToolStripMenuItem($"선택 {sel.Count:N0}건") { Enabled = false, ForeColor = Theme.Accent, Font = Theme.FBold };
            menu.Items.Add(hdr); menu.Items.Add(new ToolStripSeparator());

            // 필터링 (기본 색상)
            var first = sel[0];
            var srcItem = new ToolStripMenuItem($"같은 Source만 보기  ({first.Source})");
            srcItem.Click += (s2, e2) => { FilterByText?.Invoke(first.Source); };
            menu.Items.Add(srcItem);
            var etItem = new ToolStripMenuItem($"같은 EventType만 보기  ({first.EventType})");
            etItem.Click += (s2, e2) => { FilterByText?.Invoke(first.EventType); };
            menu.Items.Add(etItem);

            if (sel.Count >= 2)
            {
                var rangeItem = new ToolStripMenuItem("선택 시간 범위를 글로벌 시간으로 설정");
                rangeItem.Click += (s2, e2) => { SetGlobalTimeRange?.Invoke(sel[0].Time, sel[sel.Count - 1].Time); };
                menu.Items.Add(rangeItem);
            }

            menu.Items.Add(new ToolStripSeparator());
            var bmItem = new ToolStripMenuItem("★ 북마크 토글");
            bmItem.Click += (s2, e2) => { foreach (var en in sel) en.IsBookmarked = !en.IsBookmarked; if (sel.Count > 0) BookmarkToggled?.Invoke(sel[0]); _lv.Invalidate(); };
            menu.Items.Add(bmItem);

            menu.Show(_lv, e.Location);
        }

        // 외부(MainForm)에서 필터 텍스트를 설정하도록 노출
        public void SetFilter(string text) { _filter.Text = text; }
        private void PaintDetail(object s, PaintEventArgs pe)
        { var g = pe.Graphics; Theme.Fast(g); g.FillRectangle(Theme.BrBgPanel, _detail.ClientRectangle);
            g.DrawLine(Theme.Pn(Theme.A(Theme.Accent, 40)), 0, 0, _detail.Width, 0); if (_selected == null) return;
            int px = 12, py = 5; Theme.Badge(g, px, py, _selected.TimeText, Theme.Accent, Theme.FMono);
            int tw = TextRenderer.MeasureText(_selected.TimeText, Theme.FMono).Width + 12;
            Theme.Badge(g, px + tw, py, _selected.Source, Theme.Src(_selected.Source));
            int sw = TextRenderer.MeasureText(_selected.Source, Theme.FSmall).Width + 12;
            Theme.Badge(g, px + tw + sw, py, _selected.EventType, Theme.Ev(_selected.EventType));
            string p = _selected.Payload; if (p.Length > 120) p = p.Substring(0, 120) + "...";
            g.DrawString(p, Theme.FMono, Theme.BrDim, 12, py + 22);
            string idxLbl = _selectedIdx >= 0 ? $"#{_selectedIdx + 1:N0} · Line {_selected.LineNumber}" : $"Line {_selected.LineNumber}";
            int ilw = TextRenderer.MeasureText(idxLbl, Theme.FSmall).Width + 6;
            g.DrawString(idxLbl, Theme.FSmall, Theme.BrFaint, _detail.Width - ilw, 5); }
        private void PaintMulti(object s, PaintEventArgs pe)
        { var g = pe.Graphics; Theme.Fast(g); g.FillRectangle(Theme.BrBgPanel, _multiPanel.ClientRectangle);
            g.DrawLine(Theme.Pn(Theme.A(Theme.Accent, 30)), 0, 0, 0, _multiPanel.Height);

            // 선택 집합 + 인덱스 추적
            var sel = new List<LogEntry>();
            int firstIdx = -1, lastIdx = -1;
            if (_rangeFirst >= 0 && _rangeLast >= _rangeFirst)
            { int e1 = Math.Min(_rangeLast, _filtered.Count - 1);
                int limit = Math.Min(e1, _rangeFirst + 9999);
                firstIdx = _rangeFirst; lastIdx = limit;
                for (int i = _rangeFirst; i <= limit; i++) sel.Add(_filtered[i]); }
            else
            { var idx = _lv.SelectedIndices; if (idx.Count < 2) return;
                for (int i = 0; i < idx.Count && i < 10000; i++) { int ii = idx[i]; if (ii >= 0 && ii < _filtered.Count) { sel.Add(_filtered[ii]); if (firstIdx < 0) firstIdx = ii; lastIdx = ii; } } }
            if (sel.Count < 2) return;

            int y = 8, w = _multiPanel.Width - 20;
            g.DrawString("선택 항목 분석", Theme.FBold, Theme.BrAccent, 10, y); y += 22;
            double totalMs = (sel[sel.Count - 1].Time - sel[0].Time).TotalMilliseconds;
            g.DrawString($"선택: {sel.Count}건  #{firstIdx + 1:N0}~#{lastIdx + 1:N0}" + (_rangeFirst >= 0 ? "  (범위)" : "  (개별)"), Theme.FNorm, Theme.BrText, 10, y); y += 16;
            g.DrawString($"{sel[0].TimeText}~{sel[sel.Count - 1].TimeText}", Theme.FSmall, Theme.BrAccent, 10, y); y += 14;
            string dur = Theme.FmtDur(totalMs);
            g.DrawString($"소요: {dur}", Theme.FBold, Theme.BrYellow, 10, y); y += 22;
            g.DrawString("소스 분포", Theme.FSmallB, Theme.BrMuted, 10, y); y += 14;
            var srcG = sel.GroupBy(e2 => e2.Source).OrderByDescending(g2 => g2.Count()).ToList(); int maxS = srcG.Count > 0 ? srcG[0].Count() : 1;
            foreach (var sg in srcG) { g.DrawString($"{sg.Key}: {sg.Count()}", Theme.FSmall, Theme.Br(Theme.Src(sg.Key)), 10, y);
                Theme.Progress(g, 10, y + 13, w, 3, (float)sg.Count() / maxS, Theme.Src(sg.Key)); y += 18; } y += 6;
            g.DrawString("유형 분포", Theme.FSmallB, Theme.BrMuted, 10, y); y += 14;
            foreach (var tg in sel.GroupBy(e2 => e2.EventType).OrderByDescending(g2 => g2.Count())) { g.DrawString($"{tg.Key}: {tg.Count()}", Theme.FSmall, Theme.Br(Theme.Ev(tg.Key)), 10, y); y += 14; } y += 6;
            if (sel.Count >= 2) { g.DrawString("이벤트 간격", Theme.FSmallB, Theme.BrMuted, 10, y); y += 14;
                var deltas = new List<double>(); for (int i = 1; i < sel.Count; i++) deltas.Add((sel[i].Time - sel[i - 1].Time).TotalMilliseconds);
                g.DrawString($"평균: {Theme.FmtDur(deltas.Average())}", Theme.FSmall, Theme.BrAccent, 10, y); y += 13;
                g.DrawString($"최소: {Theme.FmtDur(deltas.Min())}", Theme.FSmall, Theme.BrGreen, 10, y); y += 13;
                g.DrawString($"최대: {Theme.FmtDur(deltas.Max())}", Theme.FSmall, Theme.BrRed, 10, y); y += 16; }

            // 선택 인덱스 리스트 — 어느 인덱스가 어떤 source/type 인지
            g.DrawString("선택 인덱스", Theme.FSmallB, Theme.BrMuted, 10, y); y += 14;
            // SelectedIndices 모드일 때는 실제 인덱스를 다시 추적
            int show = Math.Min(sel.Count, 200);
            if (_rangeFirst >= 0 && _rangeLast >= _rangeFirst)
            { for (int i = 0; i < show; i++)
                { int realIdx = _rangeFirst + i;
                    var en = sel[i];
                    string line = $"#{realIdx + 1:N0}  {en.Source} · {en.EventType}";
                    if (line.Length > 36) line = line.Substring(0, 36) + "...";
                    g.DrawString(line, Theme.FSmall, Theme.Br(Theme.Src(en.Source)), 10, y); y += 13; } }
            else
            { var sidx = _lv.SelectedIndices;
                for (int k = 0; k < sidx.Count && k < show; k++)
                { int realIdx = sidx[k]; if (realIdx < 0 || realIdx >= _filtered.Count) continue;
                    var en = _filtered[realIdx];
                    string line = $"#{realIdx + 1:N0}  {en.Source} · {en.EventType}";
                    if (line.Length > 36) line = line.Substring(0, 36) + "...";
                    g.DrawString(line, Theme.FSmall, Theme.Br(Theme.Src(en.Source)), 10, y); y += 13; } }
            if (sel.Count > show) { g.DrawString($"+{sel.Count - show:N0}건 더", Theme.FSmall, Theme.BrFaint, 10, y); y += 13; }

            _multiPanel.AutoScrollMinSize = new Size(0, y + 20); }
    }
}
