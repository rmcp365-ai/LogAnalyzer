using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

namespace LogAnalyzer.Controls
{
    // 시퀀스 템플릿 + 이벤트 룰 에디터
    //   좌측 Templates: 시퀀스 템플릿 CRUD (Steps, Source, MaxDurationMs, StepTimeoutsMs)
    //   우측 Rules: 이벤트 분류 룰 CRUD (패턴 매칭 → EventType 지정)
    public class SequenceTemplateDialog : Form
    {
        private readonly DListView _tmplLv, _ruleLv;
        private readonly List<string> _availableTypes;
        private readonly List<string> _allPayloadWords;

        // 스냅샷 (취소 시 복원 / 변경 감지)
        private List<SequenceTemplate> _snapDefaultTemplates;
        private List<SequenceTemplate> _snapCustomTemplates;
        private HashSet<string> _snapDisabledTemplates;
        private List<LogParser.CustomEventRule> _snapCustomRules;
        private HashSet<string> _snapDisabledRules;
        private string _initialHash;

        // 다이얼로그가 적용 버튼으로 닫혔고, 초기 상태 대비 변경이 실제로 있었을 때만 true
        public bool HasChanges
        {
            get { return DialogResult == DialogResult.OK && ComputeStateHash() != _initialHash; }
        }
        // 사용자 이벤트 룰이 바뀌었는지 (reclassify 필요 여부)
        public bool RulesChanged
        {
            get
            {
                if (DialogResult != DialogResult.OK) return false;
                if (_snapCustomRules.Count != LogParser.CustomEventRules.Count) return true;
                for (int i = 0; i < _snapCustomRules.Count; i++)
                {
                    var a = _snapCustomRules[i]; var b = LogParser.CustomEventRules[i];
                    if (a.Name != b.Name || a.Pattern != b.Pattern || a.IsError != b.IsError || a.IsRegex != b.IsRegex) return true;
                }
                if (!_snapDisabledRules.SetEquals(LogParser.DisabledEventRules)) return true;
                return false;
            }
        }

        private void SnapshotState()
        {
            _snapDefaultTemplates = LogParser.DefaultTemplates
                .Select(t => new SequenceTemplate { Name = t.Name, Steps = new List<string>(t.Steps), MaxDurationMs = t.MaxDurationMs, Scope = t.Scope, StepTimeoutsMs = t.StepTimeoutsMs != null ? new List<double>(t.StepTimeoutsMs) : new List<double>(), OkSampleCount = t.OkSampleCount }).ToList();
            _snapCustomTemplates = LogParser.CustomTemplates
                .Select(t => new SequenceTemplate { Name = t.Name, Steps = new List<string>(t.Steps), MaxDurationMs = t.MaxDurationMs, Scope = t.Scope, StepTimeoutsMs = t.StepTimeoutsMs != null ? new List<double>(t.StepTimeoutsMs) : new List<double>(), OkSampleCount = t.OkSampleCount }).ToList();
            _snapDisabledTemplates = new HashSet<string>(LogParser.DisabledTemplates);
            _snapCustomRules = LogParser.CustomEventRules
                .Select(r => new LogParser.CustomEventRule { Name = r.Name, Pattern = r.Pattern, IsError = r.IsError, IsRegex = r.IsRegex, IsDefault = r.IsDefault }).ToList();
            _snapDisabledRules = new HashSet<string>(LogParser.DisabledEventRules);
        }

        private void RestoreState()
        {
            if (_snapDefaultTemplates == null) return;
            LogParser.DefaultTemplates.Clear();
            LogParser.DefaultTemplates.AddRange(_snapDefaultTemplates
                .Select(t => new SequenceTemplate { Name = t.Name, Steps = new List<string>(t.Steps), MaxDurationMs = t.MaxDurationMs, Scope = t.Scope, StepTimeoutsMs = t.StepTimeoutsMs != null ? new List<double>(t.StepTimeoutsMs) : new List<double>(), OkSampleCount = t.OkSampleCount }));
            LogParser.CustomTemplates.Clear();
            LogParser.CustomTemplates.AddRange(_snapCustomTemplates
                .Select(t => new SequenceTemplate { Name = t.Name, Steps = new List<string>(t.Steps), MaxDurationMs = t.MaxDurationMs, Scope = t.Scope, StepTimeoutsMs = t.StepTimeoutsMs != null ? new List<double>(t.StepTimeoutsMs) : new List<double>(), OkSampleCount = t.OkSampleCount }));
            LogParser.DisabledTemplates = new HashSet<string>(_snapDisabledTemplates);
            LogParser.CustomEventRules.Clear();
            LogParser.CustomEventRules.AddRange(_snapCustomRules
                .Select(r => new LogParser.CustomEventRule { Name = r.Name, Pattern = r.Pattern, IsError = r.IsError, IsRegex = r.IsRegex, IsDefault = r.IsDefault }));
            LogParser.DisabledEventRules = new HashSet<string>(_snapDisabledRules);
            LogParser.BumpRulesVersion(); // 복원 후 룰 캐시 무효화
        }

        private string ComputeStateHash()
        {
            var sb = new System.Text.StringBuilder();
            foreach (var t in LogParser.DefaultTemplates) sb.Append("DT|").Append(t.Name).Append('|').Append(string.Join(",", t.Steps)).Append('|').Append(t.MaxDurationMs).Append('|').Append(t.Scope).Append('|').Append(string.Join(",", (t.StepTimeoutsMs ?? new List<double>()))).Append('|').Append(t.OkSampleCount).Append(';');
            foreach (var t in LogParser.CustomTemplates) sb.Append("CT|").Append(t.Name).Append('|').Append(string.Join(",", t.Steps)).Append('|').Append(t.MaxDurationMs).Append('|').Append(t.Scope).Append('|').Append(string.Join(",", (t.StepTimeoutsMs ?? new List<double>()))).Append('|').Append(t.OkSampleCount).Append(';');
            foreach (var d in LogParser.DisabledTemplates.OrderBy(x => x)) sb.Append("DiT|").Append(d).Append(';');
            foreach (var r in LogParser.CustomEventRules) sb.Append("R|").Append(r.Name).Append('|').Append(r.Pattern).Append('|').Append(r.IsError).Append('|').Append(r.IsRegex).Append(';');
            foreach (var d in LogParser.DisabledEventRules.OrderBy(x => x)) sb.Append("DiR|").Append(d).Append(';');
            return sb.ToString();
        }

        public SequenceTemplateDialog(List<string> availableTypes, List<string> allPayloadWords)
        {
            _availableTypes = availableTypes ?? new List<string>();
            _allPayloadWords = allPayloadWords ?? new List<string>();
            FormBorderStyle = FormBorderStyle.Sizable;
            StartPosition = FormStartPosition.CenterParent;
            MinimizeBox = false; ShowInTaskbar = false;
            Text = "템플릿";
            ClientSize = new Size(900, 820);
            MinimumSize = new Size(760, 680);
            BackColor = Theme.BgDark; ForeColor = Theme.Text;

            // ─── 0) 사용자 이벤트 룰 ───
            var lbl0 = new Label { Text = "0) 사용자 이벤트 룰",
                ForeColor = Theme.Yellow, Font = Theme.FBold, AutoSize = true,
                Location = new Point(16, 12), BackColor = Color.Transparent };
            var lbl0Hint = new Label { Text = "로그 페이로드를 특정 유형으로 분류하는 룰 · 체크박스로 활성/비활성 · 더블클릭으로 편집",
                ForeColor = Theme.TextMuted, Font = Theme.FSmall, AutoSize = true,
                Location = new Point(16, 32), BackColor = Color.Transparent };

            _ruleLv = new DListView
            {
                Location = new Point(16, 52),
                Size = new Size(868, 140),
                Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right,
                DrawCheckColumn = true, FullRowSelect = true, MultiSelect = false
            };
            _ruleLv.Columns.Add("적용", 56);
            _ruleLv.Columns.Add("#", 40);
            _ruleLv.Columns.Add("패턴", 540);
            _ruleLv.Columns.Add("에러", 60);
            _ruleLv.Resize += (s, e) => ResizeRuleCols();
            _ruleLv.DoubleClick += (s, e) => EditSelectedRule();
            _ruleLv.CheckColumnToggled += OnRuleChecked;
            ReloadRuleList();

            var btnAddRule = new MButton { Text = "룰 추가", Size = new Size(80, 26), Location = new Point(16, 200), IsFilled = true, AccentColor = Theme.Yellow };
            btnAddRule.Click += (s, e) => AddRule();
            var btnEditRule = new MButton { Text = "편집", Size = new Size(70, 26), Location = new Point(102, 200), ShowBorder = true, AccentColor = Theme.Blue };
            btnEditRule.Click += (s, e) => EditSelectedRule();
            var btnDelRule = new MButton { Text = "삭제", Size = new Size(70, 26), Location = new Point(178, 200), ShowBorder = true, AccentColor = Theme.Red };
            btnDelRule.Click += (s, e) => DelRule();

            // ─── 1) 시퀀스 룰 ───
            var lblTmpl = new Label { Text = "1) 시퀀스 룰", ForeColor = Theme.Accent, Font = Theme.FBold,
                AutoSize = true, Location = new Point(16, 236), BackColor = Color.Transparent };
            var lblTmplHint = new Label { Text = "순서가 있는 단계들을 묶어 사이클로 분석 · 체크박스로 활성/비활성 · 더블클릭으로 편집",
                ForeColor = Theme.TextMuted, Font = Theme.FSmall, AutoSize = true, Location = new Point(16, 256), BackColor = Color.Transparent };

            _tmplLv = new DListView
            {
                Location = new Point(16, 276),
                Size = new Size(868, 400),
                Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right,
                DrawCheckColumn = true, FullRowSelect = true, MultiSelect = false
            };
            _tmplLv.Columns.Add("적용", 56);
            _tmplLv.Columns.Add("#", 40);
            _tmplLv.Columns.Add("이름", 180);
            _tmplLv.Columns.Add("단계 (→ 구분)", 280);
            _tmplLv.Columns.Add("전체 타임아웃", 90);
            _tmplLv.Columns.Add("단계별 타임아웃", 140);
            _tmplLv.Columns.Add("성공 표본", 80);
            _tmplLv.Columns.Add("Scope", 100);
            _tmplLv.Resize += (s, e) => ResizeTmplCols();
            _tmplLv.DoubleClick += (s, e) => EditSelectedTemplate();
            _tmplLv.CheckColumnToggled += OnTmplChecked;
            ReloadTemplateList();

            var btnAddTmpl = new MButton { Text = "템플릿 추가", Size = new Size(96, 26), Location = new Point(16, 684), Anchor = AnchorStyles.Bottom | AnchorStyles.Left, IsFilled = true, AccentColor = Theme.Accent };
            btnAddTmpl.Click += (s, e) => AddTemplate();
            var btnEditTmpl = new MButton { Text = "편집", Size = new Size(70, 26), Location = new Point(118, 684), Anchor = AnchorStyles.Bottom | AnchorStyles.Left, ShowBorder = true, AccentColor = Theme.Blue };
            btnEditTmpl.Click += (s, e) => EditSelectedTemplate();
            var btnDelTmpl = new MButton { Text = "선택 삭제", Size = new Size(90, 26), Location = new Point(194, 684), Anchor = AnchorStyles.Bottom | AnchorStyles.Left, ShowBorder = true, AccentColor = Theme.Red };
            btnDelTmpl.Click += (s, e) => DelTemplate();

            // ─── 2) Unit 구분 설정 ───
            // ── 2) Unit 구분 설정 ──
            var lblUnit = new Label { Text = "2) Unit 구분 설정", ForeColor = Theme.Green, Font = Theme.FBold,
                AutoSize = true, Location = new Point(16, 720), BackColor = Color.Transparent, Anchor = AnchorStyles.Bottom | AnchorStyles.Left };
            var lblUnitHint = new Label { Text = "로그에서 Unit 이름을 감지할 때 사용할 prefix (예: Unit → Unit1, Unit2 / ooo → ooo1, ooo2)",
                ForeColor = Theme.TextMuted, Font = Theme.FSmall, AutoSize = true, Location = new Point(130, 723), BackColor = Color.Transparent, Anchor = AnchorStyles.Bottom | AnchorStyles.Left };
            var txtUnit = new DTextBox { Width = 200, Height = 24, Location = new Point(16, 744), Font = Theme.FMono, Anchor = AnchorStyles.Bottom | AnchorStyles.Left };
            txtUnit.Text = LogParser.UnitPattern ?? "Unit";
            var lblUnitDetected = new Label { Text = $"현재 감지된 유닛: {(LogParser.DetectedUnits.Count == 0 ? "(없음)" : string.Join(", ", LogParser.DetectedUnits.OrderBy(x => x)))}",
                ForeColor = Theme.TextDim, Font = Theme.FSmall, AutoSize = true, Location = new Point(224, 748), BackColor = Color.Transparent, Anchor = AnchorStyles.Bottom | AnchorStyles.Left };
            // 변경 감지 — 적용 시 저장
            txtUnit.LostFocus += (s, e) =>
            {
                string np = (txtUnit.Text ?? "").Trim();
                if (string.IsNullOrEmpty(np)) { txtUnit.Text = LogParser.UnitPattern ?? "Unit"; return; }
                if (np == LogParser.UnitPattern) return;
                LogParser.UnitPattern = np;
                try { Theme.SaveUserSettings(); } catch { }
            };

            var btnApply = new MButton { Text = "적용", Size = new Size(110, 30), Location = new Point(650, 776), Anchor = AnchorStyles.Bottom | AnchorStyles.Right, IsFilled = true, AccentColor = Theme.Green };
            btnApply.Click += (s, e) =>
            {
                // Unit prefix 저장 보장
                string np = (txtUnit.Text ?? "").Trim();
                if (!string.IsNullOrEmpty(np) && np != LogParser.UnitPattern)
                { LogParser.UnitPattern = np; }
                try { Theme.SaveUserSettings(); } catch { }
                DialogResult = DialogResult.OK;
                // 변경이 있을 때만 InsightView 캐시 무효화 (HasChanges 가 hash 비교)
                if (HasChanges)
                { try { Theme.RaiseOkStatsSettingsChanged(); } catch { } }
                Close();
            };
            var btnCancel = new MButton { Text = "취소", Size = new Size(110, 30), Location = new Point(770, 776), Anchor = AnchorStyles.Bottom | AnchorStyles.Right, ShowBorder = true, AccentColor = Theme.Red };
            btnCancel.Click += (s, e) => { RestoreState(); DialogResult = DialogResult.Cancel; Close(); };

            // Config 폴더 버튼을 상단 우측 위쪽으로 이동
            var btnCfgFolder = new MButton { Text = "📁 Config 폴더", Size = new Size(120, 26), Location = new Point(760, 10), Anchor = AnchorStyles.Top | AnchorStyles.Right, ShowBorder = true, AccentColor = Theme.Yellow };
            btnCfgFolder.Click += (s, e) => { try { System.Diagnostics.Process.Start("explorer.exe", IniFile.ConfigDir); } catch { } };

            // 폼 X 버튼 / Alt-F4 → 취소와 동일하게 복원
            FormClosing += (s, e) => { if (DialogResult != DialogResult.OK) RestoreState(); };

            Controls.AddRange(new Control[] {
                lbl0, lbl0Hint, _ruleLv, btnAddRule, btnEditRule, btnDelRule,
                lblTmpl, lblTmplHint, _tmplLv, btnAddTmpl, btnEditTmpl, btnDelTmpl,
                lblUnit, lblUnitHint, txtUnit, lblUnitDetected,
                btnCfgFolder, btnApply, btnCancel });

            ResizeRuleCols(); ResizeTmplCols();

            // 초기 상태 스냅샷 (취소 시 복원 / 변경 감지용)
            SnapshotState();
            _initialHash = ComputeStateHash();
        }

        private void ResizeRuleCols()
        {
            if (_ruleLv.Columns.Count < 4) return;
            // 적용(56) + #(40) + 패턴(stretch) + 에러(60)
            int fix = 56 + 40 + 60;
            int rem = _ruleLv.ClientSize.Width - fix - 4;
            if (rem > 100) _ruleLv.Columns[2].Width = rem;
        }

        private void ResizeTmplCols()
        {
            if (_tmplLv.Columns.Count < 8) return;
            // 적용(56) + #(40) + 이름(180) + 단계(stretch=col 3) + 전체TO(90) + 단계별TO(140) + 성공표본(80) + Scope(100)
            int fix = 56 + 40 + 180 + 90 + 140 + 80 + 100;
            int rem = _tmplLv.ClientSize.Width - fix - 4;
            if (rem > 120) _tmplLv.Columns[3].Width = rem;
        }

        // ─── 룰 ───
        private bool _ruleLoading;
        private void ReloadRuleList()
        {
            _ruleLoading = true;
            _ruleLv.Items.Clear();
            for (int i = 0; i < LogParser.CustomEventRules.Count; i++)
            { var r = LogParser.CustomEventRules[i];
                var it = new ListViewItem(""); // col 0: 적용 (DListView 체크)
                it.SubItems.Add((i + 1).ToString());
                it.SubItems.Add(r.Pattern);
                it.SubItems.Add(r.IsError ? "예" : "");
                it.Checked = !LogParser.DisabledEventRules.Contains(r.Name);
                it.ForeColor = r.IsError ? Theme.Orange : Theme.Text; it.Tag = i;
                _ruleLv.Items.Add(it); }
            _ruleLoading = false;
        }
        private void OnRuleChecked(ListViewItem it)
        {
            if (_ruleLoading || it == null || it.Tag == null) return;
            int idx = (int)it.Tag;
            if (idx < 0 || idx >= LogParser.CustomEventRules.Count) return;
            var r = LogParser.CustomEventRules[idx];
            if (it.Checked) LogParser.DisabledEventRules.Remove(r.Name);
            else LogParser.DisabledEventRules.Add(r.Name);
        }
        private void AddRule()
        { using (var dlg = new EventRuleEditDialog(null, _allPayloadWords))
            { if (dlg.ShowDialog(this) == DialogResult.OK)
                { LogParser.CustomEventRules.Add(dlg.Rule);
                    LogParser.DisabledEventRules.Remove(dlg.Rule.Name); // 등록되면 항상 활성
                    if (!_availableTypes.Contains(dlg.Rule.Name)) _availableTypes.Add(dlg.Rule.Name);
                    ReloadRuleList(); } } }
        private void EditSelectedRule()
        { if (_ruleLv.SelectedItems.Count == 0) return;
            int idx = (int)_ruleLv.SelectedItems[0].Tag;
            var old = LogParser.CustomEventRules[idx];
            using (var dlg = new EventRuleEditDialog(old, _allPayloadWords))
            { if (dlg.ShowDialog(this) == DialogResult.OK)
                { LogParser.DisabledEventRules.Remove(old.Name);
                    LogParser.DisabledEventRules.Remove(dlg.Rule.Name);
                    LogParser.CustomEventRules[idx] = dlg.Rule;
                    if (!_availableTypes.Contains(dlg.Rule.Name)) _availableTypes.Add(dlg.Rule.Name);
                    ReloadRuleList(); } } }
        private void DelRule()
        { if (_ruleLv.SelectedItems.Count == 0) return;
            if (MessageBox.Show(this, "선택 룰을 삭제하시겠습니까?", "확인", MessageBoxButtons.YesNo) != DialogResult.Yes) return;
            int idx = (int)_ruleLv.SelectedItems[0].Tag;
            LogParser.DisabledEventRules.Remove(LogParser.CustomEventRules[idx].Name);
            LogParser.CustomEventRules.RemoveAt(idx);
            ReloadRuleList(); }

        // ─── 페어 ───
        // ─── 템플릿 ───
        private bool _tmplLoading;
        private static string FmtStepTimeouts(List<double> list)
        {
            if (list == null || list.Count == 0) return "-";
            var sb = new System.Text.StringBuilder();
            for (int i = 0; i < list.Count; i++) { if (i > 0) sb.Append(','); sb.Append(list[i].ToString("F0")); }
            return sb.ToString();
        }
        private void ReloadTemplateList()
        {
            _tmplLoading = true; _tmplLv.Items.Clear();
            int idx0 = 0;
            // OkSampleCount 표시 헬퍼 — int.MaxValue/<=0 은 "∞"
            System.Func<int, string> fmtSample = (n) => (n <= 0 || n == int.MaxValue) ? "∞" : n.ToString();
            for (int i = 0; i < LogParser.DefaultTemplates.Count; i++)
            { var t = LogParser.DefaultTemplates[i];
                var it = new ListViewItem(""); // col 0: 적용
                it.SubItems.Add((++idx0).ToString());
                it.SubItems.Add(t.Name); it.SubItems.Add(string.Join(" → ", t.Steps));
                it.SubItems.Add($"{t.MaxDurationMs:F0}ms");
                it.SubItems.Add(FmtStepTimeouts(t.StepTimeoutsMs));
                it.SubItems.Add(fmtSample(t.OkSampleCount));
                it.SubItems.Add(t.Scope ?? "global");
                it.ForeColor = Theme.TextDim; it.Tag = "default:" + i;
                it.Checked = !LogParser.DisabledTemplates.Contains(t.Name);
                _tmplLv.Items.Add(it); }
            for (int i = 0; i < LogParser.CustomTemplates.Count; i++)
            { var t = LogParser.CustomTemplates[i];
                var it = new ListViewItem(""); // col 0: 적용
                it.SubItems.Add((++idx0).ToString());
                it.SubItems.Add(t.Name); it.SubItems.Add(string.Join(" → ", t.Steps));
                it.SubItems.Add($"{t.MaxDurationMs:F0}ms");
                it.SubItems.Add(FmtStepTimeouts(t.StepTimeoutsMs));
                it.SubItems.Add(fmtSample(t.OkSampleCount));
                it.SubItems.Add(t.Scope ?? "global");
                it.ForeColor = Theme.Text; it.Tag = "custom:" + i;
                it.Checked = !LogParser.DisabledTemplates.Contains(t.Name);
                _tmplLv.Items.Add(it); }
            _tmplLoading = false;
        }
        private void OnTmplChecked(ListViewItem it)
        { if (_tmplLoading || it == null) return;
            // SubItems[0]=적용, [1]=#, [2]=이름
            string name = it.SubItems[2].Text;
            if (it.Checked) LogParser.DisabledTemplates.Remove(name);
            else LogParser.DisabledTemplates.Add(name); }
        private void AddTemplate()
        { using (var dlg = new TemplateEditDialog(_availableTypes, null))
            { if (dlg.ShowDialog(this) == DialogResult.OK)
                { LogParser.CustomTemplates.Add(dlg.Template); ReloadTemplateList(); } } }
        private void EditSelectedTemplate()
        { if (_tmplLv.SelectedItems.Count == 0) return;
            var it = _tmplLv.SelectedItems[0]; string tag = it.Tag as string ?? "";
            if (tag.StartsWith("default:"))
            { int idx = int.Parse(tag.Substring(8)); var t = LogParser.DefaultTemplates[idx];
                using (var dlg = new TemplateEditDialog(_availableTypes, t))
                { if (dlg.ShowDialog(this) == DialogResult.OK)
                    { if (LogParser.DisabledTemplates.Remove(t.Name)) LogParser.DisabledTemplates.Add(dlg.Template.Name);
                        LogParser.DefaultTemplates[idx] = dlg.Template; ReloadTemplateList(); } } }
            else if (tag.StartsWith("custom:"))
            { int idx = int.Parse(tag.Substring(7)); var t = LogParser.CustomTemplates[idx];
                using (var dlg = new TemplateEditDialog(_availableTypes, t))
                { if (dlg.ShowDialog(this) == DialogResult.OK)
                    { if (LogParser.DisabledTemplates.Remove(t.Name)) LogParser.DisabledTemplates.Add(dlg.Template.Name);
                        LogParser.CustomTemplates[idx] = dlg.Template; ReloadTemplateList(); } } } }
        private void DelTemplate()
        { if (_tmplLv.SelectedItems.Count == 0) return;
            var it = _tmplLv.SelectedItems[0]; string tag = it.Tag as string ?? "";
            if (MessageBox.Show(this, "선택 템플릿을 삭제하시겠습니까?", "확인", MessageBoxButtons.YesNo) != DialogResult.Yes) return;
            if (tag.StartsWith("default:")) { int idx = int.Parse(tag.Substring(8));
                LogParser.DisabledTemplates.Remove(LogParser.DefaultTemplates[idx].Name);
                LogParser.DefaultTemplates.RemoveAt(idx); }
            else if (tag.StartsWith("custom:")) { int idx = int.Parse(tag.Substring(7));
                LogParser.DisabledTemplates.Remove(LogParser.CustomTemplates[idx].Name);
                LogParser.CustomTemplates.RemoveAt(idx); }
            ReloadTemplateList(); }
    }

    // ─── TemplateEditDialog ───
    // 재설계:
    //   - 단계는 룰 리스트에서 선택해서 추가 (타이핑 없음)
    //   - 단계별 타임아웃을 각 행 옆에 NumericUpDown 으로 인라인 입력 (한 번에 입력)
    //   - 이름 자동 생성: "Step1,Step2 사이클" (사용자가 수동 편집 전까지 갱신)
    public class TemplateEditDialog : Form
    {
        public SequenceTemplate Template;
        private readonly List<Panel> _stepRows = new List<Panel>();
        private readonly FlowLayoutPanel _flowSteps;
        private readonly DTextBox _txtName;
        private readonly DTextBox _txtTimeout;
        private readonly DTextBox _txtOkSample;
        private readonly MCheckBox _chkOkSampleAll;
        private readonly string _origScope;
        private bool _autoName = true;

        public TemplateEditDialog(List<string> types, SequenceTemplate init)
        {
            FormBorderStyle = FormBorderStyle.FixedDialog; StartPosition = FormStartPosition.CenterParent;
            MaximizeBox = false; MinimizeBox = false; Text = init != null ? "시퀀스 편집" : "시퀀스 추가";
            ClientSize = new Size(720, 600); BackColor = Theme.BgDark; ForeColor = Theme.Text;
            // 기존 Scope 값은 UI 비공개 유지 (하위 호환용)
            _origScope = init != null ? (init.Scope ?? "global") : "global";

            // ── 이름 ──
            var lblName = new Label { Text = "이름: (자동 생성됨 — 수동 편집 가능)", ForeColor = Theme.TextMuted, Font = Theme.FSmall, AutoSize = true, Location = new Point(20, 12), BackColor = Color.Transparent };
            _txtName = new DTextBox { Width = 680, Height = 24, Location = new Point(20, 30), Font = Theme.FMono, PlaceholderText = "자동 생성됨" };
            _txtName.TextChanged += (s, e) => { if (!_autoNameSuppress) _autoName = false; };

            // ── 룰 선택 + 추가 버튼 ──
            var lblPick = new Label { Text = "이벤트 룰에서 단계 선택 (더블클릭 또는 + 버튼)", ForeColor = Theme.Accent, Font = Theme.FSmallB, AutoSize = true, Location = new Point(20, 66), BackColor = Color.Transparent };
            var lvRules = new DListView { Location = new Point(20, 86), Size = new Size(280, 380), FullRowSelect = true, MultiSelect = false };
            lvRules.Columns.Add("룰 (이벤트 유형)", 276);
            foreach (var tp in types) { if (string.Equals(tp, "Other", StringComparison.OrdinalIgnoreCase)) continue; lvRules.Items.Add(tp); } // Other 차단
            lvRules.DoubleClick += (s, e) => { if (lvRules.SelectedItems.Count > 0) AddStep(lvRules.SelectedItems[0].Text); };

            var btnAdd = new MButton { Text = "→ 추가", Size = new Size(60, 26), Location = new Point(306, 180), IsFilled = true, AccentColor = Theme.Green };
            btnAdd.Click += (s, e) => { if (lvRules.SelectedItems.Count > 0) AddStep(lvRules.SelectedItems[0].Text); };
            var btnUp = new MButton { Text = "↑", Size = new Size(60, 26), Location = new Point(306, 230), ShowBorder = true, AccentColor = Theme.Blue };
            btnUp.Click += (s, e) => MoveSelectedStep(-1);
            var btnDn = new MButton { Text = "↓", Size = new Size(60, 26), Location = new Point(306, 260), ShowBorder = true, AccentColor = Theme.Blue };
            btnDn.Click += (s, e) => MoveSelectedStep(1);
            var btnDel = new MButton { Text = "✕ 삭제", Size = new Size(60, 26), Location = new Point(306, 310), ShowBorder = true, AccentColor = Theme.Red };
            btnDel.Click += (s, e) => RemoveSelectedStep();

            // ── 단계 행 리스트 ──
            var lblSteps = new Label { Text = "단계 순서 (단계 사이: 다음 단계까지의 타임아웃 ms, 0 = 미설정)", ForeColor = Theme.Accent, Font = Theme.FSmallB, AutoSize = true, Location = new Point(376, 66), BackColor = Color.Transparent };
            _flowSteps = new FlowLayoutPanel
            {
                Location = new Point(376, 86), Size = new Size(324, 380),
                BackColor = Theme.BgCard, BorderStyle = BorderStyle.FixedSingle,
                FlowDirection = FlowDirection.TopDown, WrapContents = false, AutoScroll = true
            };

            // ── 전체 타임아웃 ──
            var lblTimeout = new Label { Text = "전체 타임아웃 (ms):", ForeColor = Theme.TextMuted, Font = Theme.FSmall, AutoSize = true, Location = new Point(20, 480), BackColor = Color.Transparent };
            _txtTimeout = new DTextBox { Width = 120, Height = 24, Location = new Point(160, 476), Font = Theme.FMono, Text = "5000" };

            // ── OK 표본 개수 (인사이트 사이클 비교 통계용) ──
            //   체크박스 체크 시: 전체 계산 (∞), OkSampleCount = int.MaxValue
            //   체크 해제 시: 입력된 N (10 이상)
            var lblOkSample = new Label { Text = "OK 표본 개수:", ForeColor = Theme.TextMuted, Font = Theme.FSmall, AutoSize = true, Location = new Point(20, 514), BackColor = Color.Transparent };
            _txtOkSample = new DTextBox { Width = 80, Height = 24, Location = new Point(160, 510), Font = Theme.FMono, Text = "100" };
            _chkOkSampleAll = new MCheckBox { Label = "전체 계산 (∞)", Size = new Size(140, 24), Location = new Point(250, 510) };
            var lblOkSampleHint = new Label { Text = "(사이클 평균/편차 계산용 — 작을수록 빠름)",
                ForeColor = Theme.TextMuted, Font = Theme.FSmall, AutoSize = true, Location = new Point(400, 514), BackColor = Color.Transparent };
            // 체크박스 토글 — 전체 계산 시 입력 비활성화 + "∞" 표시
            Action syncOkSample = () => {
                if (_chkOkSampleAll.Checked) { _txtOkSample.Enabled = false; _txtOkSample.Text = "∞"; }
                else if (_txtOkSample.Text == "∞") { _txtOkSample.Enabled = true; _txtOkSample.Text = "100"; }
                else { _txtOkSample.Enabled = true; }
            };
            _chkOkSampleAll.CheckedChanged += (s, e) => syncOkSample();

            // ── 초기값 로드 ──
            if (init != null)
            {
                _autoName = false;
                _autoNameSuppress = true;
                _txtName.Text = init.Name;
                _autoNameSuppress = false;
                _txtTimeout.Text = init.MaxDurationMs.ToString("F0");
                // OK 표본 초기값
                if (init.OkSampleCount <= 0 || init.OkSampleCount == int.MaxValue)
                { _chkOkSampleAll.Checked = true; }
                else
                { _chkOkSampleAll.Checked = false; _txtOkSample.Text = init.OkSampleCount.ToString(); }
                // step + to row 교차 배치 일괄 로드
                LoadInitSteps(init.Steps, init.StepTimeoutsMs);
                RefreshStepUI();
            }
            syncOkSample();

            // ── 버튼 ──
            var btnOk = new MButton { Text = init != null ? "저장" : "추가", Size = new Size(100, 28), Location = new Point(480, 556), IsFilled = true, AccentColor = Theme.Green };
            btnOk.Click += (s, e) => OnSave();
            var btnCancel = new MButton { Text = "취소", Size = new Size(100, 28), Location = new Point(590, 556), ShowBorder = true };
            btnCancel.Click += (s, e) => { DialogResult = DialogResult.Cancel; Close(); };

            Controls.AddRange(new Control[] {
                lblName, _txtName,
                lblPick, lvRules, btnAdd, btnUp, btnDn, btnDel,
                lblSteps, _flowSteps,
                lblTimeout, _txtTimeout,
                lblOkSample, _txtOkSample, _chkOkSampleAll, lblOkSampleHint,
                btnOk, btnCancel
            });
        }

        private bool _autoNameSuppress = false;
        private int _selectedStepIdx = -1;

        // step row 와 to row 를 분리하여 교차 배치
        //   _stepRows[i]  = step 이름 행 (Panel, Tag=stepName)
        //   _toRows[i]    = step[i] → step[i+1] 사이 타임아웃 행 (Panel, Controls[0]=NumericUpDown)
        //   _toRows.Count == _stepRows.Count - 1 (단계 2개 미만이면 0)
        private readonly List<Panel> _toRows = new List<Panel>();

        private Panel BuildStepRow(string stepName)
        {
            var row = new Panel { Size = new Size(298, 30), BackColor = Theme.BgInput, Margin = new Padding(2, 2, 2, 0) };
            var lblNum = new Label { Text = "", ForeColor = Theme.TextMuted, Font = Theme.FSmall, AutoSize = false, Size = new Size(28, 30), Location = new Point(0, 0), TextAlign = ContentAlignment.MiddleCenter, BackColor = Color.Transparent };
            var lblName = new Label { Text = stepName, ForeColor = Theme.Text, Font = Theme.FMono, AutoSize = false, Size = new Size(266, 30), Location = new Point(28, 0), TextAlign = ContentAlignment.MiddleLeft, BackColor = Color.Transparent };
            row.Controls.AddRange(new Control[] { lblNum, lblName });
            row.Click += (s, e) => { _selectedStepIdx = _stepRows.IndexOf(row); HighlightSelected(); };
            lblName.Click += (s, e) => { _selectedStepIdx = _stepRows.IndexOf(row); HighlightSelected(); };
            row.Tag = stepName;
            return row;
        }

        private Panel BuildToRow(double stepTimeout)
        {
            // 단계 사이 행: 좌측 공백 + "→ TO(ms):" + NumericUpDown
            var row = new Panel { Size = new Size(298, 26), BackColor = Color.Transparent, Margin = new Padding(2, 0, 2, 0) };
            var lblTo = new Label { Text = "→ TO(ms):", ForeColor = Theme.Accent, Font = Theme.FSmall, AutoSize = false, Size = new Size(110, 26), Location = new Point(28, 0), TextAlign = ContentAlignment.MiddleLeft, BackColor = Color.Transparent };
            var numTo = new NumericUpDown { Width = 70, Height = 22, Location = new Point(140, 2), Minimum = 0, Maximum = 3600000, Increment = 100, Value = (decimal)stepTimeout, BackColor = Theme.BgCard, ForeColor = Theme.Text, Font = Theme.FMono, BorderStyle = BorderStyle.FixedSingle };
            // 0 = 미설정 힌트
            var lblHint = new Label { Text = "(0 = 미설정)", ForeColor = Theme.TextFaint, Font = Theme.FSmall, AutoSize = false, Size = new Size(80, 26), Location = new Point(214, 0), TextAlign = ContentAlignment.MiddleLeft, BackColor = Color.Transparent };
            row.Controls.AddRange(new Control[] { numTo, lblTo, lblHint });
            return row;
        }

        private void AddStep(string typeName)
        {
            if (string.IsNullOrWhiteSpace(typeName)) return;
            string nm = typeName.Trim();
            // Other 차단
            if (string.Equals(nm, "Other", StringComparison.OrdinalIgnoreCase))
            { Toast.Show("Other 는 단계로 사용할 수 없습니다", Theme.Orange); return; }
            // 동일 이벤트 룰 중복 차단
            foreach (var r in _stepRows)
            { if (string.Equals((string)r.Tag, nm, StringComparison.OrdinalIgnoreCase))
                { Toast.Show($"이미 추가된 단계: {nm}", Theme.Orange); return; } }
            AddStepRow(nm, 0);
            RebuildFlowLayout();
            RefreshStepUI();
            _flowSteps.ScrollControlIntoView(_stepRows[_stepRows.Count - 1]);
        }

        private void AddStepRow(string stepName, double stepTimeout)
        {
            // stepTimeout 은 "이 step 바로 전" to row 값으로 쓰이지 않고,
            //   init 시 기존 StepTimeoutsMs[i] = step[i] → step[i+1] TO 의미로 로드됨.
            //   여기서는 step row 만 추가. to row 는 RebuildFlowLayout 에서 기존 값 보존.
            if (_stepRows.Count >= 1)
            {
                // 이전 step 다음에 to row 추가 (새로 추가하는 step 과의 사이)
                _toRows.Add(BuildToRow(stepTimeout));
            }
            _stepRows.Add(BuildStepRow(stepName));
        }

        // init 용: step 과 그 앞/뒤 to 값을 한 번에 로드
        private void LoadInitSteps(List<string> steps, List<double> stepTimeouts)
        {
            _stepRows.Clear(); _toRows.Clear();
            for (int i = 0; i < steps.Count; i++)
            {
                _stepRows.Add(BuildStepRow(steps[i]));
                if (i < steps.Count - 1)
                {
                    double to = (stepTimeouts != null && i < stepTimeouts.Count) ? stepTimeouts[i] : 0;
                    _toRows.Add(BuildToRow(to));
                }
            }
            RebuildFlowLayout();
        }

        private void RebuildFlowLayout()
        {
            _flowSteps.SuspendLayout();
            _flowSteps.Controls.Clear();
            for (int i = 0; i < _stepRows.Count; i++)
            {
                _flowSteps.Controls.Add(_stepRows[i]);
                if (i < _toRows.Count) _flowSteps.Controls.Add(_toRows[i]);
            }
            _flowSteps.ResumeLayout(true);
        }

        private void HighlightSelected()
        {
            for (int i = 0; i < _stepRows.Count; i++)
                _stepRows[i].BackColor = (i == _selectedStepIdx) ? Theme.BgCardSel : Theme.BgInput;
        }

        private void RefreshStepUI()
        {
            // 번호 갱신 + 이름 자동 생성
            for (int i = 0; i < _stepRows.Count; i++)
                (_stepRows[i].Controls[0] as Label).Text = (i + 1).ToString();
            HighlightSelected();
            if (_autoName)
            {
                _autoNameSuppress = true;
                var names = new List<string>();
                foreach (var r in _stepRows) names.Add((string)r.Tag);
                _txtName.Text = names.Count == 0 ? "" : (string.Join(",", names) + " 사이클");
                _autoNameSuppress = false;
            }
        }

        private void MoveSelectedStep(int delta)
        {
            int i = _selectedStepIdx;
            if (i < 0 || i >= _stepRows.Count) return;
            int j = i + delta;
            if (j < 0 || j >= _stepRows.Count) return;
            // step 순서 swap — to row 는 위치 고정 (사이 간격 의미이므로 구조적으로 유지)
            var tmp = _stepRows[i]; _stepRows[i] = _stepRows[j]; _stepRows[j] = tmp;
            RebuildFlowLayout();
            _selectedStepIdx = j;
            RefreshStepUI();
        }

        private void RemoveSelectedStep()
        {
            int i = _selectedStepIdx;
            if (i < 0 || i >= _stepRows.Count) return;
            _stepRows.RemoveAt(i);
            // 제거된 step 과 인접한 to row 제거: i 번 step 제거 시, i 번 to row (step[i]→step[i+1]) 를 제거
            //   단, 마지막 step 을 제거할 땐 i-1 번 to row (step[i-1]→step[i]) 를 제거
            if (_toRows.Count > 0)
            {
                int toIdx = (i < _toRows.Count) ? i : _toRows.Count - 1;
                if (toIdx >= 0) _toRows.RemoveAt(toIdx);
            }
            RebuildFlowLayout();
            if (_selectedStepIdx >= _stepRows.Count) _selectedStepIdx = _stepRows.Count - 1;
            RefreshStepUI();
        }

        private void OnSave()
        {
            if (_stepRows.Count < 2) { Toast.Show("단계 2개 이상", Theme.Orange); return; }
            var steps = new List<string>();
            var stepTos = new List<double>();
            foreach (var r in _stepRows) steps.Add((string)r.Tag);
            // 중복 단계 검증 (대소문자 무시)
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var s in steps)
            { if (!seen.Add(s)) { Toast.Show($"중복 단계: {s}", Theme.Red); return; } }
            // _toRows[i] = step[i] → step[i+1] TO
            bool anyTo = false;
            for (int i = 0; i < _toRows.Count; i++)
            {
                var numTo = _toRows[i].Controls[0] as NumericUpDown;
                double v = (double)numTo.Value;
                stepTos.Add(v);
                if (v > 0) anyTo = true;
            }
            if (!anyTo) stepTos.Clear();
            int to = 5000; int.TryParse(_txtTimeout.Text, out to);
            if (anyTo)
            {
                double sum = 0; foreach (var v in stepTos) sum += v;
                if (sum > to) { Toast.Show($"단계 TO 합({sum:F0}ms) > 전체({to}ms)", Theme.Red); return; }
            }
            string nm = _txtName.Text.Trim();
            if (string.IsNullOrEmpty(nm)) nm = string.Join(",", steps) + " 사이클";
            // OK 표본 개수 — 체크박스 체크 시 int.MaxValue (전체 계산), 아니면 파싱
            int okSampleCount;
            if (_chkOkSampleAll.Checked) { okSampleCount = int.MaxValue; }
            else
            {
                if (!int.TryParse((_txtOkSample.Text ?? "").Trim(), out okSampleCount) || okSampleCount < 10) okSampleCount = 10;
                else if (okSampleCount > 100000) okSampleCount = 100000;
            }
            Template = new SequenceTemplate
            {
                Name = nm, Steps = steps, MaxDurationMs = to,
                Scope = _origScope, // UI 비공개, 기존 값 유지 (신규는 "global")
                StepTimeoutsMs = stepTos,
                OkSampleCount = okSampleCount
            };
            DialogResult = DialogResult.OK; Close();
        }
    }

    // ─── EventRuleEditDialog (패턴은 단어 검색으로 선택) ───
    public class EventRuleEditDialog : Form
    {
        public LogParser.CustomEventRule Rule;
        public EventRuleEditDialog(LogParser.CustomEventRule init, List<string> allWords)
        {
            FormBorderStyle = FormBorderStyle.FixedDialog; StartPosition = FormStartPosition.CenterParent;
            MaximizeBox = false; MinimizeBox = false; Text = init != null ? "룰 편집" : "룰 추가";
            ClientSize = new Size(520, 420); BackColor = Theme.BgDark; ForeColor = Theme.Text;

            // 이름/Source/Regex 필드 제거 — 패턴과 에러 체크박스만
            //   Name 은 내부 구조 호환 위해 Pattern 과 동일하게 자동 세팅
            var lblPat = new Label { Text = "페이로드 패턴 (와일드카드 *, 대소문자 무시):", ForeColor = Theme.TextMuted, Font = Theme.FSmall, AutoSize = true, Location = new Point(20, 14), BackColor = Color.Transparent };
            var txtPat = new DTextBox { Width = 460, Height = 24, Location = new Point(20, 34), Font = Theme.FMono, PlaceholderText = "예: Grab Trigger / *Error* / Cell_*" };

            var chkErr = new CheckBox { Text = "에러로 분류 (IsErr=true)", ForeColor = Theme.Orange, Font = Theme.FSmall, AutoSize = true, Location = new Point(20, 70), BackColor = Color.Transparent };

            var lblSearch = new Label { Text = "머지 로그 단어에서 검색:", ForeColor = Theme.Accent, Font = Theme.FSmallB, AutoSize = true, Location = new Point(20, 104), BackColor = Color.Transparent };
            var txtSearch = new DTextBox { Width = 300, Height = 24, Location = new Point(20, 124), Font = Theme.FMono, PlaceholderText = "단어 일부 입력 (자동 필터)" };
            var lblCount = new Label { Text = $"총 {allWords.Count}개", ForeColor = Theme.TextDim, Font = Theme.FSmall, AutoSize = true, Location = new Point(328, 130), BackColor = Color.Transparent };

            var lvWords = new DListView { Location = new Point(20, 154), Size = new Size(460, 200), FullRowSelect = true, MultiSelect = false };
            lvWords.Columns.Add("단어", 456);
            lvWords.DoubleClick += (s, e) =>
            {
                if (lvWords.SelectedItems.Count > 0)
                { txtPat.Text = lvWords.SelectedItems[0].Text; txtPat.Focus(); }
            };

            Action<string> reload = q =>
            {
                lvWords.BeginUpdate(); lvWords.Items.Clear();
                int added = 0;
                foreach (var w in allWords)
                {
                    if (!string.IsNullOrEmpty(q) && w.IndexOf(q, StringComparison.OrdinalIgnoreCase) < 0) continue;
                    lvWords.Items.Add(w); added++;
                    if (added >= 200) break;
                }
                lvWords.EndUpdate();
                lblCount.Text = $"{added} 표시 / 총 {allWords.Count}";
            };
            txtSearch.TextChanged += (s, e) => reload(txtSearch.Text.Trim());
            reload("");

            if (init != null) { txtPat.Text = init.Pattern; chkErr.Checked = init.IsError; }

            var btnOk = new MButton { Text = init != null ? "저장" : "추가", Size = new Size(100, 28), Location = new Point(280, 372), IsFilled = true, AccentColor = Theme.Green };
            btnOk.Click += (s, e) =>
            {
                string pt = txtPat.Text.Trim();
                if (pt.Length == 0) { Toast.Show("패턴을 입력하세요", Theme.Orange); return; }
                // Name = Pattern (내부 호환용). 중복 방지 위해 뒤에 인덱스 붙임 가능하지만 단순 유지
                Rule = new LogParser.CustomEventRule
                {
                    Name = pt, Pattern = pt, SourcePattern = null,
                    IsError = chkErr.Checked, IsRegex = false
                };
                DialogResult = DialogResult.OK; Close();
            };
            var btnCancel = new MButton { Text = "취소", Size = new Size(90, 28), Location = new Point(390, 372), ShowBorder = true };
            btnCancel.Click += (s, e) => { DialogResult = DialogResult.Cancel; Close(); };

            Controls.AddRange(new Control[] { lblPat, txtPat, chkErr, lblSearch, txtSearch, lblCount, lvWords, btnOk, btnCancel });
        }
    }
}
