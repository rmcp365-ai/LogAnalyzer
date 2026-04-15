using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace LogAnalyzer.Controls
{
    public class BPanel : Panel
    {
        public BPanel() { SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true); UpdateStyles(); }
        protected override CreateParams CreateParams { get { var cp = base.CreateParams; cp.ExStyle |= 0x02000000; return cp; } }
        protected override void OnScroll(ScrollEventArgs se) { base.OnScroll(se); Invalidate(); }
        protected override void OnMouseWheel(MouseEventArgs e) { base.OnMouseWheel(e); Invalidate(); }
    }

    // 체크박스 마크용 정적 Pen (LineCap.Round 속성 때문에 Theme.Pn 캐시로 대체 어려움)
    internal static class CheckPens
    {
        public static readonly Pen CheckMark = new Pen(Color.White, 2f)
        {
            StartCap = LineCap.Round,
            EndCap = LineCap.Round
        };
    }

    public class MButton : Control
    {
        private bool _h, _p;
        public Color BaseColor { get; set; } = Theme.BgCard;
        public Color HoverColor { get; set; } = Theme.BgCardHover;
        public Color TextColor { get; set; } = Theme.TextDim;
        public Color AccentColor { get; set; } = Theme.Accent;
        public bool ShowBorder { get; set; }
        public bool IsFilled { get; set; }
        public MButton() { SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.SupportsTransparentBackColor, true);
            BackColor = Color.Transparent; Size = new Size(80, 26); Font = Theme.FSmall; Cursor = Cursors.Hand; }
        protected override void OnEnabledChanged(EventArgs e) { base.OnEnabledChanged(e); Cursor = Enabled ? Cursors.Hand : Cursors.Default; Invalidate(); }
        protected override void OnMouseEnter(EventArgs e) { _h = true; Invalidate(); }
        protected override void OnMouseLeave(EventArgs e) { _h = false; _p = false; Invalidate(); }
        protected override void OnMouseDown(MouseEventArgs e) { _p = true; Invalidate(); }
        protected override void OnMouseUp(MouseEventArgs e) { _p = false; Invalidate(); }
        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics; g.SmoothingMode = SmoothingMode.AntiAlias;
            bool en = Enabled;
            Color bg = !en ? Theme.A(BaseColor, 80) : (IsFilled ? AccentColor : (_p ? Theme.BgDark : (_h ? HoverColor : BaseColor)));
            Color bd = !en ? Theme.A(Theme.Border, 30) : ((ShowBorder || IsFilled) ? Theme.A(AccentColor, _h ? 120 : 60) : Theme.A(Theme.Border, 50));
            using (var p = Theme.RRect(0, 0, Width - 1, Height - 1, 6)) { g.FillPath(Theme.Br(bg), p); g.DrawPath(Theme.Pn(bd), p); }
            Color tx = !en ? Theme.TextFaint : (IsFilled ? Theme.BgDark : (_h ? Theme.Text : TextColor));
            TextRenderer.DrawText(g, Text, Font, new Rectangle(0, 0, Width, Height),
                tx, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
        }
    }

    public class DListView : ListView
    {
        // true면 col 0에 모던 체크박스를 그리고 클릭 시 토글
        public bool DrawCheckColumn { get; set; } = false;
        // col 0 체크박스 클릭 후 발생 (CheckBoxes=false 상태에서도 ItemChecked 대용)
        public event Action<ListViewItem> CheckColumnToggled;

        public DListView() { SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint, true);
            OwnerDraw = true; View = View.Details; FullRowSelect = true; GridLines = false; BorderStyle = BorderStyle.None;
            BackColor = Theme.BgPanel; ForeColor = Theme.Text; HeaderStyle = ColumnHeaderStyle.Nonclickable; Font = Theme.FNorm;
            DrawColumnHeader += DC; DrawItem += DI; DrawSubItem += DS;
            MouseDown += DLV_MouseDown; }
        protected override CreateParams CreateParams { get { var cp = base.CreateParams; cp.ExStyle |= 0x02000000; return cp; } }

        // 하이라이트 대상 Id (-1이면 없음)
        public int HighlightEntryId { get; set; } = -1;
        // 다중 하이라이트 — entry id → 배경색
        public Dictionary<int, Color> HighlightEntries = null;

        // col 0 영역 클릭 시 Checked 토글 (DrawCheckColumn=true일 때만)
        private void DLV_MouseDown(object s, MouseEventArgs e)
        {
            if (!DrawCheckColumn || Columns.Count == 0) return;
            var hit = HitTest(e.Location);
            if (hit.Item == null) return;
            if (e.X <= Columns[0].Width)
            {
                hit.Item.Checked = !hit.Item.Checked;
                Invalidate(hit.Item.Bounds);
                if (CheckColumnToggled != null) CheckColumnToggled(hit.Item);
            }
        }

        private void DC(object s, DrawListViewColumnHeaderEventArgs e)
        { e.Graphics.FillRectangle(Theme.BrBgDark, e.Bounds);
            e.Graphics.DrawLine(Theme.Pn(Theme.A(Theme.Border, 40)), e.Bounds.Left, e.Bounds.Bottom - 1, e.Bounds.Right, e.Bounds.Bottom - 1);
            TextRenderer.DrawText(e.Graphics, e.Header.Text, Theme.FXSmall, new Rectangle(e.Bounds.X + 8, e.Bounds.Y, e.Bounds.Width - 16, e.Bounds.Height), Theme.TextFaint, TextFormatFlags.Left | TextFormatFlags.VerticalCenter); }

        private void DI(object s, DrawListViewItemEventArgs e)
        {
            var entry = e.Item.Tag as LogEntry;
            Color? multiBg = null;
            if (entry != null && HighlightEntries != null)
            { Color cc; if (HighlightEntries.TryGetValue(entry.Id, out cc)) multiBg = cc; }
            bool isHighlight = entry != null && entry.Id == HighlightEntryId;
            Color bg = multiBg.HasValue ? Color.FromArgb(90, multiBg.Value) :
                        isHighlight ? Theme.A(Theme.Yellow, 70) :
                        e.Item.Selected ? Theme.A(Theme.Accent, 18) :
                        (e.ItemIndex % 2 == 0 ? Theme.BgPanel : Theme.A(Theme.BgCard, 180));
            e.Graphics.FillRectangle(Theme.Br(bg), e.Bounds);
            if (e.Item.Selected) e.Graphics.FillRectangle(Theme.BrAccent, e.Bounds.X, e.Bounds.Y + 2, 2, e.Bounds.Height - 4);
            if (multiBg.HasValue)
            { e.Graphics.DrawRectangle(Theme.Pn(multiBg.Value, 2), e.Bounds.X, e.Bounds.Y, e.Bounds.Width - 1, e.Bounds.Height - 1);
                e.Graphics.FillRectangle(Theme.Br(multiBg.Value), e.Bounds.X, e.Bounds.Y, 5, e.Bounds.Height); }
            else if (isHighlight)
            { e.Graphics.FillRectangle(Theme.BrYellow, e.Bounds.X, e.Bounds.Y, 5, e.Bounds.Height);
                e.Graphics.DrawRectangle(Theme.Pn(Theme.Yellow), e.Bounds.X, e.Bounds.Y, e.Bounds.Width - 1, e.Bounds.Height - 1); }
            e.Graphics.DrawLine(Theme.Pn(Theme.A(Theme.Border, 12)), e.Bounds.Left, e.Bounds.Bottom - 1, e.Bounds.Right, e.Bounds.Bottom - 1);
        }

        private void DS(object s, DrawListViewSubItemEventArgs e)
        { if (e.ItemIndex < 0) return;

            // 커스텀 체크박스 (col 0)
            if (DrawCheckColumn && e.ColumnIndex == 0)
            {
                var g = e.Graphics;
                Theme.HQ(g);
                int size = 16;
                int cx = e.Bounds.X + (e.Bounds.Width - size) / 2;
                int cy = e.Bounds.Y + (e.Bounds.Height - size) / 2;
                var box = new Rectangle(cx, cy, size, size);
                bool ck = e.Item.Checked;
                // 배경
                g.FillRectangle(Theme.Br(ck ? Theme.Green : Theme.A(Theme.BgCard, 220)), box);
                // 테두리
                g.DrawRectangle(Theme.Pn(ck ? Theme.Green : Theme.A(Theme.Border, 160), 1.5f), box);
                // 체크 마크
                if (ck)
                { g.DrawLines(CheckPens.CheckMark, new Point[] {
                        new Point(box.X + 3, box.Y + 8),
                        new Point(box.X + 7, box.Y + 12),
                        new Point(box.X + 13, box.Y + 4) }); }
                return;
            }

            Color tc = Theme.TextDim; Font f = Theme.FNorm;
            var entry = e.Item.Tag as LogEntry; if (entry != null) { string hd = e.ColumnIndex >= 0 && e.ColumnIndex < ((ListView)s).Columns.Count ? ((ListView)s).Columns[e.ColumnIndex].Text : "";
                if (hd.Contains("시간") || e.ColumnIndex == 0) { tc = Theme.Accent; f = Theme.FMono; }
                else if (hd.Contains("소스")) tc = Theme.Src(entry.Source);
                else if (hd.Contains("유형")) tc = Theme.Ev(entry.EventType);
                else if (hd.Contains("에러")) tc = Theme.Red;
                else if (hd.Contains("라인")) { tc = Theme.Src(entry.Source); f = Theme.FMono; }
                else if (hd == "★") tc = Theme.Yellow; }
            TextRenderer.DrawText(e.Graphics, e.SubItem != null ? e.SubItem.Text : "", f, new Rectangle(e.Bounds.X + 8, e.Bounds.Y, e.Bounds.Width - 16, e.Bounds.Height), tc, TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis); }
    }

    public class DTextBox : TextBox
    {
        [System.Runtime.InteropServices.DllImport("user32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
        private static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wp, string lp);
        private string _ph = "";
        public string PlaceholderText { get { return _ph; } set { _ph = value ?? ""; if (IsHandleCreated) SendMessage(Handle, 0x1501, (IntPtr)1, _ph); } }
        public DTextBox() { BackColor = Theme.BgInput; ForeColor = Theme.Text; BorderStyle = BorderStyle.FixedSingle; Font = Theme.FNorm; }
        protected override void OnHandleCreated(EventArgs e) { base.OnHandleCreated(e); if (_ph.Length > 0) SendMessage(Handle, 0x1501, (IntPtr)1, _ph); }
    }

    // 템플릿 다이얼로그와 같은 디자인의 모던 체크박스 (16px 정사각, 초록 채움 + 흰 체크마크)
    public class MCheckBox : Control
    {
        private bool _checked = false;
        public bool Checked { get { return _checked; } set { if (_checked == value) return; _checked = value; Invalidate(); CheckedChanged?.Invoke(this, EventArgs.Empty); } }
        public string Label { get; set; } = "";
        public event EventHandler CheckedChanged;
        public MCheckBox()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.SupportsTransparentBackColor, true);
            BackColor = Color.Transparent; Font = Theme.FSmall; Cursor = Cursors.Hand;
        }
        protected override void OnClick(EventArgs e) { Checked = !Checked; base.OnClick(e); }
        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics; Theme.HQ(g);
            int size = 16;
            int cy = (Height - size) / 2;
            var box = new Rectangle(2, cy, size, size);
            g.FillRectangle(Theme.Br(_checked ? Theme.Green : Theme.A(Theme.BgCard, 220)), box);
            g.DrawRectangle(Theme.Pn(_checked ? Theme.Green : Theme.A(Theme.Border, 160), 1.5f), box);
            if (_checked)
            { g.DrawLines(CheckPens.CheckMark, new Point[] {
                    new Point(box.X + 3, box.Y + 8),
                    new Point(box.X + 7, box.Y + 12),
                    new Point(box.X + 13, box.Y + 4) }); }
            if (!string.IsNullOrEmpty(Label))
                TextRenderer.DrawText(g, Label, Font, new Rectangle(size + 6, 0, Width - size - 6, Height), Theme.TextDim, TextFormatFlags.Left | TextFormatFlags.VerticalCenter);
        }
    }

    // 2-옵션 세그먼트 토글 (라디오 버튼 그룹의 컴팩트 대체)
    public class MSegment : Control
    {
        public string LabelA = "A", LabelB = "B";
        private int _sel = 0; // 0=A, 1=B
        public int SelectedIndex { get { return _sel; } set { if (_sel != value) { _sel = value; Invalidate(); SelectionChanged?.Invoke(_sel); } } }
        public event Action<int> SelectionChanged;
        public MSegment() { SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.SupportsTransparentBackColor, true);
            BackColor = Color.Transparent; Font = Theme.FXSmall; Cursor = Cursors.Hand; Size = new Size(96, 22); }
        protected override void OnMouseDown(MouseEventArgs e)
        { base.OnMouseDown(e);
            int mid = Width / 2;
            int n = e.X < mid ? 0 : 1;
            if (_sel != n) { _sel = n; Invalidate(); SelectionChanged?.Invoke(_sel); } }
        protected override void OnPaint(PaintEventArgs pe)
        {
            var g = pe.Graphics; Theme.HQ(g);
            using (var bg = Theme.RRect(0, 0, Width - 1, Height - 1, 4))
            { g.FillPath(Theme.Br(Theme.A(Theme.BgCard, 120)), bg);
                g.DrawPath(Theme.Pn(Theme.A(Theme.Border, 70)), bg); }
            int half = Width / 2;
            // 선택 표시
            int selX = _sel == 0 ? 2 : half + 1;
            int selW = _sel == 0 ? half - 3 : Width - half - 3;
            using (var sel = Theme.RRect(selX, 2, selW, Height - 5, 3))
            { g.FillPath(Theme.Br(Theme.A(Theme.Accent, 50)), sel); }
            // 라벨
            var rA = new Rectangle(0, 0, half, Height);
            var rB = new Rectangle(half, 0, Width - half, Height);
            TextRenderer.DrawText(g, LabelA, Font, rA, _sel == 0 ? Theme.Accent : Theme.TextDim, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
            TextRenderer.DrawText(g, LabelB, Font, rB, _sel == 1 ? Theme.Accent : Theme.TextDim, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
        }
    }

    public class Toast : Form
    {
        private readonly Timer _t = new Timer(); private float _o; private bool _fi = true;
        public Toast(string msg, Color ac, int dur = 2500) { FormBorderStyle = FormBorderStyle.None; ShowInTaskbar = false; TopMost = true;
            StartPosition = FormStartPosition.Manual; Size = new Size(320, 44); Opacity = 0;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true);
            var wa = Screen.PrimaryScreen.WorkingArea; Location = new Point(wa.Right - Width - 16, wa.Bottom - Height - 16);
            _t.Interval = 16; _t.Tick += (s, e) => { if (_fi) { _o = Math.Min(1f, _o + 0.12f); Opacity = _o; if (_o >= 1f) { _fi = false; _t.Interval = dur; } }
                else { _t.Interval = 16; _o -= 0.1f; Opacity = Math.Max(0, _o); if (_o <= 0) { _t.Stop(); Close(); } } };
            Paint += (s, e) => { var g = e.Graphics; g.SmoothingMode = SmoothingMode.AntiAlias;
                using (var p = Theme.RRect(0, 0, Width - 1, Height - 1, 10)) { g.FillPath(Theme.BrBgElev, p); g.DrawPath(Theme.Pn(Theme.A(ac, 60)), p); }
                g.FillRectangle(Theme.Br(ac), 3, 8, 3, Height - 16);
                g.DrawString(msg, Theme.FNorm, Theme.BrText, 14, Height / 2 - 7); }; }
        protected override CreateParams CreateParams { get { var cp = base.CreateParams; cp.ExStyle |= 0x80; return cp; } }
        protected override void OnShown(EventArgs e) { base.OnShown(e); _t.Start(); }
        public static void Show(string msg, Color ac) { new Toast(msg, ac).Show(); }
    }

    // ═══ SIDEBAR ═══
    public class SidebarPanel : BPanel
    {
        public event Action<string> TabChanged;
        private string _act = "dashboard"; private int _hovIdx = -1;
        public int BookmarkCount { get; set; }
        public int TotalEvents { get; set; }
        public int ErrorCount { get; set; }
        public string ActiveTab { get { return _act; } set { _act = value; Invalidate(); } }

        private static readonly List<(string id, string icon, string label)> Tabs = new List<(string, string, string)>
        { ("dashboard","●","대시보드"), ("merged","☰","머지 로그"),
          ("insight","◇","인사이트"), ("gap","⏱","갭·비가동"),
          ("replay","▶","재생 시뮬레이션"), ("bookmarks","★","즐겨찾기"), ("export","↓","내보내기") };

        private const int HDR = 64, TAB_H = 32;

        public SidebarPanel() { Cursor = Cursors.Hand; }
        protected override void OnMouseMove(MouseEventArgs e) { base.OnMouseMove(e); int n = HitTab(e.Y); if (n != _hovIdx) { _hovIdx = n; Invalidate(); } }
        protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); _hovIdx = -1; Invalidate(); }
        protected override void OnMouseClick(MouseEventArgs e) { base.OnMouseClick(e); int i = HitTab(e.Y);
            if (i >= 0 && i < Tabs.Count) { _act = Tabs[i].id; TabChanged?.Invoke(_act); Invalidate(); } }
        private int HitTab(int y) { int sy = HDR + 8; for (int i = 0; i < Tabs.Count; i++) { if (y >= sy && y < sy + TAB_H) return i; sy += TAB_H; } return -1; }

        protected override void OnPaint(PaintEventArgs pe)
        {
            var g = pe.Graphics; Theme.HQ(g);
            g.FillRectangle(Theme.Br(Theme.SidebarBg), ClientRectangle);
            g.DrawLine(Theme.PnSub, Width - 1, 0, Width - 1, Height);

            g.FillEllipse(Theme.BrAccent, 14, 16, 8, 8);
            g.DrawString("LogAnalyzer", Theme.FBold, Theme.BrText, 28, 12);
            g.DrawString("Vision Inspection", Theme.FSmall, Theme.BrFaint, 14, 34);
            g.DrawLine(Theme.Pn(Theme.A(Theme.Border, 30)), 14, HDR - 2, Width - 14, HDR - 2);

            int y = HDR + 8;
            for (int i = 0; i < Tabs.Count; i++)
            {
                var t = Tabs[i]; bool act = t.id == _act, hov = i == _hovIdx;
                if (act) { using (var p = Theme.RRect(6, y, Width - 12, TAB_H, 8)) g.FillPath(Theme.Br(Theme.A(Theme.Accent, 14)), p);
                    using (var p = Theme.RRect(8, y + 6, 3, TAB_H - 12, 2)) g.FillPath(Theme.BrAccent, p); }
                else if (hov) { using (var p = Theme.RRect(6, y, Width - 12, TAB_H, 8)) g.FillPath(Theme.Br(Theme.A(Theme.Border, 20)), p); }

                Color tc = act ? Theme.Accent : (hov ? Theme.TextDim : Theme.TextMuted);
                g.DrawString(t.icon, Theme.FSmall, Theme.Br(tc), 18, y + 8);
                g.DrawString(t.label, act ? Theme.FBold : Theme.FSmall, Theme.Br(tc), 38, y + 8);

                // 즐겨찾기 탭에 카운트 표시
                if (t.id == "bookmarks" && BookmarkCount > 0)
                    g.DrawString(BookmarkCount.ToString(), Theme.FSmall, Theme.BrYellow, Width - 28, y + 8);

                if (hov) g.DrawString($"F{i + 1}", Theme.FSmall, Theme.BrFaint, Width - 32, y + 8);
                y += TAB_H;
            }

            // Footer stats — events / errors 두 줄
            y = Height - 60;
            g.DrawLine(Theme.Pn(Theme.A(Theme.Border, 20)), 14, y, Width - 14, y); y += 8;
            if (TotalEvents > 0) g.DrawString($"{TotalEvents:N0} events", Theme.FSmall, Theme.BrFaint, 14, y);
            y += 16;
            if (ErrorCount > 0) g.DrawString($"{ErrorCount:N0} errors", Theme.FSmall, Theme.Br(Theme.A(Theme.Red, 160)), 14, y);
        }
    }

    // ═══ 즐겨찾기 전용 패널 (별도 뷰) ═══
    public class BookmarkPanel : Panel
    {
        private readonly DListView _lv;
        private readonly MButton _clearBtn;
        public event Action<LogEntry, string> NavigateToEntry; // entry, targetTab
        public event Action<LogEntry> BookmarkToggled;

        public BookmarkPanel()
        {
            Dock = DockStyle.Fill; BackColor = Theme.BgDark;
            var top = new BPanel { Dock = DockStyle.Top, Height = 42, BackColor = Theme.BgPanel };
            top.Paint += (s, e) => { e.Graphics.DrawLine(Theme.PnSub, 0, 41, top.Width, 41);
                e.Graphics.DrawString("★ 즐겨찾기", Theme.FSub, Theme.BrYellow, 10, 10); };
            _clearBtn = new MButton { Text = "전체 해제", Size = new Size(70, 24), Location = new Point(140, 9),
                BaseColor = Theme.A(Theme.Red, 20), TextColor = Theme.Red };
            _clearBtn.Click += (s, e) => ClearAllRequested?.Invoke();
            top.Controls.Add(_clearBtn);

            _lv = new DListView { Dock = DockStyle.Fill, MultiSelect = true };
            _lv.Columns.Add("★", 28); _lv.Columns.Add("시간", 130); _lv.Columns.Add("소스", 120);
            _lv.Columns.Add("유형", 100); _lv.Columns.Add("내용", 600);
            _lv.DoubleClick += OnDblClick;
            _lv.MouseUp += OnLvMouseUp;
            _lv.Resize += (s, e) => {
                if (_lv.Columns.Count < 5) return;
                int fixW = 28 + 130 + 120 + 100;
                int av = _lv.ClientSize.Width - fixW;
                if (av > 100) _lv.Columns[4].Width = av;
            };
            Controls.Add(_lv); Controls.Add(top);
        }

        private void OnLvMouseUp(object s, MouseEventArgs e)
        {
            if (e.Button != MouseButtons.Right || _lv.SelectedItems.Count == 0) return;
            var sel = new List<LogEntry>();
            foreach (ListViewItem it in _lv.SelectedItems) { var en = it.Tag as LogEntry; if (en != null) sel.Add(en); }
            if (sel.Count == 0) return;
            var menu = ContextMenuHelper.BuildEntryMenu(sel,
                null,
                en => NavigateToEntry?.Invoke(en, "merged"),
                null, null,
                en => { en.IsBookmarked = !en.IsBookmarked; BookmarkToggled?.Invoke(en); });
            menu.Show(_lv, e.Location);
        }

        public event Action ClearAllRequested;

        public void LoadBookmarks(List<LogEntry> entries)
        {
            _lv.Items.Clear(); _lv.BeginUpdate();
            try { foreach (var e in entries) { if (!e.IsBookmarked) continue;
                var it = new ListViewItem("★"); it.SubItems.Add(e.TimeText); it.SubItems.Add(e.Source);
                it.SubItems.Add(e.EventType); it.SubItems.Add(e.Payload); it.Tag = e; _lv.Items.Add(it); } }
            finally { _lv.EndUpdate(); }
        }

        private void OnDblClick(object s, EventArgs e)
        {
            if (_lv.SelectedItems.Count == 0) return;
            var entry = _lv.SelectedItems[0].Tag as LogEntry;
            if (entry == null) return;

            // 이동할 탭 선택 컨텍스트 메뉴
            var menu = new ContextMenuStrip { BackColor = Theme.BgElevated, ForeColor = Theme.Text, Font = Theme.FNorm, ShowImageMargin = false };
            foreach (var pair in new[] { ("머지 로그", "merged"), ("재생 시뮬레이션", "replay") })
            {
                string tab = pair.Item2, label = pair.Item1;
                var mi = new ToolStripMenuItem(label) { ForeColor = Theme.Text };
                mi.Click += (s2, e2) => NavigateToEntry?.Invoke(entry, tab);
                menu.Items.Add(mi);
            }
            menu.Show(Cursor.Position);
        }
    }
}
