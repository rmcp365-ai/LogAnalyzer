using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

namespace LogAnalyzer.Controls
{
    public class SourceOffsetDialog : Form
    {
        private readonly Dictionary<string, int> _offsets;
        private readonly DListView _lv;
        private readonly List<LogEntry> _entries;
        public Dictionary<string, int> Result { get { return _offsets; } }

        public SourceOffsetDialog(List<string> sources, Dictionary<string, int> existing, List<LogEntry> entries = null)
        {
            _entries = entries;
            _offsets = new Dictionary<string, int>();
            foreach (var s in sources) { int v; _offsets[s] = (existing != null && existing.TryGetValue(s, out v)) ? v : 0; }

            FormBorderStyle = FormBorderStyle.FixedDialog; StartPosition = FormStartPosition.CenterParent;
            MaximizeBox = false; MinimizeBox = false; ShowInTaskbar = false;
            Text = "Source Time Offset 보정"; Size = new Size(560, 500); BackColor = Theme.BgDark; ForeColor = Theme.Text;

            var lblTitle = new Label { Text = "각 소스의 시간 오프셋 (ms)", ForeColor = Theme.Accent, Font = Theme.FBold,
                AutoSize = true, Location = new Point(16, 12), BackColor = Color.Transparent };
            var lblHint = new Label { Text = "양수: 미래로 이동 / 음수: 과거로 이동 / 더블클릭하여 편집",
                ForeColor = Theme.TextMuted, Font = Theme.FSmall, AutoSize = true, Location = new Point(16, 32), BackColor = Color.Transparent };

            _lv = new DListView { Location = new Point(16, 56), Size = new Size(520, 280) };
            _lv.Columns.Add("소스", 240); _lv.Columns.Add("Offset (ms)", 120); _lv.Columns.Add("환산", 140);
            foreach (var s in sources) { var it = new ListViewItem(s); it.SubItems.Add(_offsets[s].ToString()); it.SubItems.Add(FmtMs(_offsets[s])); _lv.Items.Add(it); }
            _lv.DoubleClick += (sender, e) => { if (_lv.SelectedItems.Count == 0) return; var it = _lv.SelectedItems[0]; EditOffset(it); };
            Controls.Add(_lv);

            var resetBtn = new MButton { Text = "모두 0으로", Size = new Size(90, 26), Location = new Point(16, 348), ShowBorder = true, AccentColor = Theme.Orange };
            resetBtn.Click += (sender, e) => { foreach (ListViewItem it in _lv.Items) { _offsets[it.Text] = 0; it.SubItems[1].Text = "0"; it.SubItems[2].Text = "0ms"; } };

            var autoBtn = new MButton { Text = "🔍 자동 추천", Size = new Size(110, 26), Location = new Point(112, 348), IsFilled = true, AccentColor = Theme.Blue };
            autoBtn.Click += (sender, e) => AutoRecommend();
            var lblAuto = new Label { Text = "기준 소스의 Received/Trigger 이벤트 패턴 기반",
                ForeColor = Theme.TextFaint, Font = Theme.FSmall, AutoSize = true, Location = new Point(230, 353), BackColor = Color.Transparent };

            var okBtn = new MButton { Text = "적용", Size = new Size(100, 32), Location = new Point(320, 420), IsFilled = true, AccentColor = Theme.Accent };
            okBtn.Click += (sender, e) => { DialogResult = DialogResult.OK; Close(); };
            var cancelBtn = new MButton { Text = "취소", Size = new Size(100, 32), Location = new Point(430, 420), ShowBorder = true };
            cancelBtn.Click += (sender, e) => { DialogResult = DialogResult.Cancel; Close(); };

            Controls.AddRange(new Control[] { lblTitle, lblHint, resetBtn, autoBtn, lblAuto, okBtn, cancelBtn });
        }

        private void AutoRecommend()
        {
            if (_entries == null || _entries.Count == 0) { Toast.Show("로그 데이터 없음", Theme.Orange); return; }
            // 기준: 첫 번째 소스. 각 소스별로 "같은 이벤트 타입"이 비슷한 시점에 나오는 패턴을 찾아
            // 평균 시간 차이를 오프셋으로 추천
            var sources = _entries.Select(e => e.Source).Distinct().ToList();
            if (sources.Count < 2) { Toast.Show("2개 이상의 소스 필요", Theme.Orange); return; }

            string baseSrc = sources[0];
            // 기준 소스의 이벤트 시간 리스트 (타입별)
            var baseByType = _entries.Where(e => e.Source == baseSrc).GroupBy(e => e.EventType)
                .ToDictionary(g => g.Key, g => g.Select(x => x.OriginalTime).ToList());

            int updated = 0;
            foreach (var src in sources)
            {
                if (src == baseSrc) { _offsets[src] = 0; continue; }
                var srcByType = _entries.Where(e => e.Source == src).GroupBy(e => e.EventType)
                    .ToDictionary(g => g.Key, g => g.Select(x => x.OriginalTime).ToList());

                // 공통 이벤트 타입 중 개수가 비슷한 것만 사용
                var diffs = new List<double>();
                foreach (var kv in srcByType)
                {
                    if (!baseByType.ContainsKey(kv.Key)) continue;
                    var bList = baseByType[kv.Key]; var sList = kv.Value;
                    int n = Math.Min(bList.Count, sList.Count);
                    if (n < 3) continue; // 샘플 부족
                    if (Math.Abs(bList.Count - sList.Count) > n * 0.3) continue; // 개수 차이 너무 큼
                    for (int i = 0; i < n; i++) diffs.Add((bList[i] - sList[i]).TotalMilliseconds);
                }
                if (diffs.Count >= 3)
                {
                    diffs.Sort();
                    // 중앙값 사용 (이상치 제거)
                    double median = diffs[diffs.Count / 2];
                    _offsets[src] = (int)median;
                    updated++;
                }
            }

            // UI 업데이트
            foreach (ListViewItem it in _lv.Items)
            { int v = _offsets[it.Text]; it.SubItems[1].Text = v.ToString(); it.SubItems[2].Text = FmtMs(v); }

            if (updated > 0) Toast.Show($"{updated}개 소스 자동 추천 적용 (기준: {baseSrc})", Theme.Blue);
            else Toast.Show("추천 가능한 패턴 없음", Theme.Orange);
        }

        private void EditOffset(ListViewItem it)
        {
            using (var dlg = new Form { FormBorderStyle = FormBorderStyle.FixedDialog, StartPosition = FormStartPosition.CenterParent,
                Size = new Size(280, 160), Text = $"{it.Text} 오프셋", BackColor = Theme.BgDark, MaximizeBox = false, MinimizeBox = false })
            {
                var lbl = new Label { Text = "Offset (ms):", ForeColor = Theme.TextMuted, Font = Theme.FSmall, AutoSize = true, Location = new Point(20, 20) };
                var txt = new DTextBox { Width = 120, Height = 24, Location = new Point(20, 40), Text = _offsets[it.Text].ToString(), Font = Theme.FMono };
                var ok = new MButton { Text = "OK", Size = new Size(80, 26), Location = new Point(60, 78), IsFilled = true, AccentColor = Theme.Accent };
                Action doOk = () => { int v; if (int.TryParse(txt.Text, out v)) { _offsets[it.Text] = v; it.SubItems[1].Text = v.ToString(); it.SubItems[2].Text = FmtMs(v); } dlg.DialogResult = DialogResult.OK; dlg.Close(); };
                ok.Click += (s, e) => doOk();
                var cl = new MButton { Text = "취소", Size = new Size(80, 26), Location = new Point(150, 78), ShowBorder = true };
                cl.Click += (s, e) => { dlg.DialogResult = DialogResult.Cancel; dlg.Close(); };
                txt.KeyDown += (s, e) => { if (e.KeyCode == Keys.Enter) { doOk(); e.SuppressKeyPress = true; } };
                dlg.Controls.AddRange(new Control[] { lbl, txt, ok, cl });
                dlg.ShowDialog(this);
            }
        }

        private string FmtMs(int ms)
        { if (ms == 0) return "0ms"; double s = Math.Abs(ms) / 1000.0; string sign = ms < 0 ? "-" : "+";
            if (s >= 60) return $"{sign}{s / 60:F1}min"; if (s >= 1) return $"{sign}{s:F1}s"; return $"{sign}{Math.Abs(ms)}ms"; }
    }
}
