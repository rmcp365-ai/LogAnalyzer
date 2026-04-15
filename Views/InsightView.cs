using System;using System.Collections.Generic;using System.Drawing;using System.Linq;using System.Windows.Forms;
namespace LogAnalyzer.Views
{
    public class InsightView : Panel
    {
        private readonly TableLayoutPanel _grid;
        private readonly LogAnalyzer.Controls.BPanel _pSeq;
        private AnalysisResult _a; private List<LogEntry> _e;
        public event Action<string, int> NavigateToEntry;
        public event Action<string, List<int>> NavigateToEntries;
        public event Action<string> FilterByText;

        // ── 히트 영역 ──
        private List<(int y, int h, int sumIdx, int failIdx)> _seqSumHits = new List<(int, int, int, int)>();

        // ── hover 상태 ──
        private int _hovSum = -1, _hovIssue = -1;

        // ── 사이클 비교 패널 (3번째 패널, 60% 폭) ──
        private readonly Panel _pCmp;            // 컨테이너
        private Label _cmpLblTarget;             // 성공 패널 헤더 우측: 비교 대상
        private Label _cmpLblCurrent;            // 실패 패널 헤더 우측: 현재 실패 사이클 (#12 · 09:19:17.494)
        private Label _cmpLblSeqName;            // cmpTop 우측: 현재 시퀀스 이름
        private Label _cmpLblSeqMeta;            // cmpTop 우측: 시퀀스 메타 (scope · 전체 TO · 단계별 TO)
        private readonly LogAnalyzer.Controls.BPanel _cmpLeft, _cmpRight;
        private struct CmpTarget { public int Index; } // Index = SeqSummaries[i]
        private List<CmpTarget> _cmpTargets = new List<CmpTarget>();
        private int _cmpTmplIdx = -1, _cmpFailIdx = -1, _cmpOkIdx = -1;
        private int _cmpOkIdxManual = -1; // 수동 기준점
        private int _cmpAutoOkIdx = -1;   // 자동 대표 OK (템플릿당 1회 계산, 같은 템플릿 내 실패 변경 시 유지)
        private int _cmpAutoOkCacheTmplIdx = -1; // 어떤 템플릿에 대해 auto 를 계산했는지
        // 성공 패턴 모드 — 전체: 여러 OK 사이클 합집합, 단일: 특정 1개 사이클
        private enum OkPatternMode { Auto, Manual }
        private OkPatternMode _cmpOkMode = OkPatternMode.Auto;
        private LogAnalyzer.Controls.MButton _rbOkAll, _rbOkSingle;
        // 배경 UI 토글 — 에러 배경 / 일치 배경
        private bool _bgErrOn = false;      // 에러/Timeout초과 빨강 배경 (기본 OFF)
        private bool _bgMatchOn = true;     // 성공 vs 실패 완전 일치 시 보라 배경 (기본 ON)
        // 공유 시간 스케일 — A/B 중 가장 긴 사이클 기준
        private double _cmpGlobalMaxMs = 0;
        // Seq 실패 리스트 최대 표시 개수 (토글: 100 → 200 → 500 순환)
        private int _maxRowsSeq = 100;
        private static int CycleMaxRows(int cur) { return cur == 100 ? 200 : cur == 200 ? 500 : 100; }
        private static string FmtMaxRows(int v) { return v.ToString(); }
        private readonly ToolTip _cmpTip = new ToolTip { AutoPopDelay = 8000, InitialDelay = 120, ShowAlways = true };
        private int _cmpHoverRowHash = 0;
        private bool _cmpSyncingScroll;   // A/B 스크롤 동기화 재귀 방지
        // 호버 매칭 하이라이트 — 마우스가 위치한 행의 Key 와 같은 key 를 가진 상대측 행을 함께 강조
        private string _cmpHoverKey;
        // _okStats 캐시 — 템플릿 변경 시에만 재계산
        //   같은 템플릿에서 fail 만 바뀔 때는 캐시 재사용 (성능)
        private int _okStatsCacheTmplIdx = -1;
        // 성공 기준 키 집합 (여러 OK 사이클 통합 — "정상 패턴")
        // Phase 5: 다중 실패 공통 분석
        // 사이클 비교 행 — A(성공)/B(실패) 각각의 이벤트 1개
        private struct CmpRow { public string Type; public string Payload; public int EntryId; public bool IsStep; public double OffsetMs; public int StepIdx; public bool PayloadMatch; public bool IsError; public bool OverTimeout; public int Ry; public string MatchKey; public int OtherRowIdx; public int MsColor; }
        // Ry           : CmpSyncRowY 에서 A/B 전역 동기화로 계산된 패널 기준 y 좌표
        // Key          : 사이클 내 key (스텝: "Type[|Src]#n", 그 외: "Type[|Src]@payload#n")
        // PayloadMatch : 성공 vs 실패 의 같은 key 끼리 존재 → 완전 일치 (보라 배경)
        private int _cmpTotalH = 400;
        private List<CmpRow> _cmpRowsA = new List<CmpRow>(), _cmpRowsB = new List<CmpRow>();
        private List<(Rectangle r, int entryId)> _cmpHitsA = new List<(Rectangle, int)>(), _cmpHitsB = new List<(Rectangle, int)>();
        private Dictionary<int, int> _cmpIdToIdx = new Dictionary<int, int>();
        private List<int> _cmpFirstStepIdx = new List<int>();

        public InsightView()
        {
            Dock = DockStyle.Fill; BackColor = Theme.BgDark;
            // OK 표본 설정 변경 → _okStats 캐시 무효화 + 현재 보고 있는 비교 재빌드
            Theme.OkStatsSettingsChanged += OnOkStatsSettingsChanged;
            var top = new LogAnalyzer.Controls.BPanel { Dock = DockStyle.Top, Height = 36, BackColor = Theme.BgPanel };
            top.Paint += (s, e) => { e.Graphics.DrawLine(Theme.PnSub, 0, 35, top.Width, 35); e.Graphics.DrawString("인사이트 | 시퀀스 · 사이클 비교", Theme.FSub, Theme.BrText, 12, 8); };

            _grid = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1, BackColor = Theme.BgDark, CellBorderStyle = TableLayoutPanelCellBorderStyle.None, Padding = new Padding(0), Margin = new Padding(0) };
            _grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 33.333f)); // 1:2
            _grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 66.667f));
            _grid.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));

            _pSeq = MakePanel(); _pSeq.Paint += PaintSeq; _pSeq.MouseMove += SeqMM; _pSeq.MouseDoubleClick += SeqDbl; _pSeq.MouseUp += SeqRight; _pSeq.MouseClick += SeqClick; _pSeq.MouseLeave += (s, e) => { _hovSum = -1; _hovIssue = -1; _pSeq.Cursor = Cursors.Default; _pSeq.Invalidate(); };

            // ── 사이클 비교 패널 빌드 ──
            _pCmp = new Panel { Dock = DockStyle.Fill, BackColor = Theme.BgDark };
            var cmpTop = new LogAnalyzer.Controls.BPanel { Dock = DockStyle.Top, Height = 52, BackColor = Theme.BgPanel };
            cmpTop.Paint += (s, e) =>
            {
                var g = e.Graphics; Theme.HQ(g);
                g.DrawLine(Theme.PnSub, 0, 51, cmpTop.Width, 51);
                // ── 그룹 캡션 ──
                g.DrawString("성공 패턴", Theme.FXSmall, Theme.BrFaint, 10, 2);
                g.DrawString("배경 UI 토글", Theme.FXSmall, Theme.BrFaint, 210, 2);
            };
            // ─ 현재 선택 라벨 (각 패널 헤더 내부에 우측 정렬로 배치됨)
            _cmpLblTarget = new Label
            {
                Text = "대상: (미선택)",
                ForeColor = Theme.Accent, Font = Theme.FSmallB,
                BackColor = Color.Transparent
            };
            _cmpLblCurrent = new Label
            {
                Text = "",
                ForeColor = Theme.Accent, Font = Theme.FSmallB,
                BackColor = Color.Transparent
            };

            // ─ 그룹 1: 성공 패턴 모드 (라디오 에뮬레이션)
            _rbOkAll = new LogAnalyzer.Controls.MButton
            { Text = "대표 패턴", Size = new Size(96, 22), Location = new Point(10, 18), Font = Theme.FXSmall,
                IsFilled = true, AccentColor = Theme.Green };
            _rbOkSingle = new LogAnalyzer.Controls.MButton
            { Text = "수동 선택", Size = new Size(96, 22), Location = new Point(110, 18), Font = Theme.FXSmall,
                IsFilled = false, AccentColor = Theme.Purple };
            var cmpToolTip = new System.Windows.Forms.ToolTip
            { AutoPopDelay = 30000, InitialDelay = 400, ReshowDelay = 200, ShowAlways = true };
            cmpToolTip.SetToolTip(_rbOkAll,
                "대표 성공 패턴\r\n" +
                "  · 평균 지속시간에 가장 가까운 OK 사이클 1개를 자동 선정\r\n" +
                "  · 실제 사이클의 모든 이벤트가 그대로 표시됨\r\n" +
                "\r\n색 구분:\r\n" +
                "  · 보라 (일치) = 실패측에도 같은 EventType+Payload 존재\r\n" +
                "  · 초록 (스텝) = 템플릿 Steps 에 해당\r\n" +
                "  · 빨강 (에러) = IsError 룰 매칭\r\n" +
                "  · 회색 (기본) = 위 조건 해당 없음");
            cmpToolTip.SetToolTip(_rbOkSingle,
                "수동 패턴\r\n" +
                "  · 클릭하면 전체 OK 사이클 목록이 별도 창에 표시됨\r\n" +
                "  · 원하는 사이클을 선택하면 해당 사이클의 이벤트가 좌측에 표시\r\n" +
                "  · 보라(일치) / 초록(스텝) / 빨강(에러) 은 그대로 적용");
            _rbOkAll.Click += (s, e) => {
                if (_cmpOkMode == OkPatternMode.Auto) return;
                _cmpOkMode = OkPatternMode.Auto; _rbOkAll.IsFilled = true; _rbOkSingle.IsFilled = false;
                _rbOkSingle.Text = "수동 선택";
                _rbOkAll.Invalidate(); _rbOkSingle.Invalidate(); CmpRebuild();
            };
            _rbOkSingle.Click += (s, e) => {
                if (!_rbOkSingle.Enabled) return;
                _cmpOkMode = OkPatternMode.Manual;
                _rbOkAll.IsFilled = false; _rbOkSingle.IsFilled = true;
                _rbOkAll.Invalidate(); _rbOkSingle.Invalidate();
                CmpShowOkPicker(_rbOkSingle);
            };
            // ─ 그룹 2: 배경 토글 버튼 ─
            var btnBgErr = new LogAnalyzer.Controls.MButton
            { Text = "에러 배경 켜기", Size = new Size(100, 22), Location = new Point(220, 18), Font = Theme.FXSmall, IsFilled = false, AccentColor = Theme.Red };
            var btnBgMatch = new LogAnalyzer.Controls.MButton
            { Text = "일치 배경 끄기", Size = new Size(100, 22), Location = new Point(324, 18), Font = Theme.FXSmall, IsFilled = true, AccentColor = Theme.Purple };
            btnBgErr.Click += (s, e) => {
                _bgErrOn = !_bgErrOn; btnBgErr.IsFilled = _bgErrOn;
                btnBgErr.Text = _bgErrOn ? "에러 배경 끄기" : "에러 배경 켜기";
                btnBgErr.Invalidate(); CmpRedraw();
            };
            btnBgMatch.Click += (s, e) => {
                _bgMatchOn = !_bgMatchOn; btnBgMatch.IsFilled = _bgMatchOn;
                btnBgMatch.Text = _bgMatchOn ? "일치 배경 끄기" : "일치 배경 켜기";
                btnBgMatch.Invalidate(); CmpRedraw();
            };
            // 시퀀스 이름 + 메타 라벨 (cmpTop 우측 상단, 두 줄 구성)
            //   1줄: 이름 (FSmallB, Text 색)
            //   2줄: scope · 전체 TO · 단계별 TO (FXSmall, TextDim)
            //   리사이즈 시 우측 끝에서 12px 안쪽 자동 정렬
            _cmpLblSeqName = new Label
            {
                Text = "", ForeColor = Theme.Text, Font = Theme.FSmallB,
                AutoSize = false, BackColor = Color.Transparent,
                TextAlign = ContentAlignment.MiddleRight,
                AutoEllipsis = true,
                Anchor = AnchorStyles.Top | AnchorStyles.Right,
                Size = new Size(440, 18),
                Location = new Point(cmpTop.Width - 452, 4)
            };
            _cmpLblSeqMeta = new Label
            {
                Text = "", ForeColor = Theme.TextDim, Font = Theme.FXSmall,
                AutoSize = false, BackColor = Color.Transparent,
                TextAlign = ContentAlignment.MiddleRight,
                AutoEllipsis = true,
                Anchor = AnchorStyles.Top | AnchorStyles.Right,
                Size = new Size(440, 16),
                Location = new Point(cmpTop.Width - 452, 24)
            };
            cmpTop.Resize += (s, e) => {
                if (_cmpLblSeqName != null) _cmpLblSeqName.Location = new Point(cmpTop.Width - _cmpLblSeqName.Width - 12, 4);
                if (_cmpLblSeqMeta != null) _cmpLblSeqMeta.Location = new Point(cmpTop.Width - _cmpLblSeqMeta.Width - 12, 24);
            };
            cmpTop.Controls.AddRange(new Control[] { _rbOkAll, _rbOkSingle, btnBgErr, btnBgMatch, _cmpLblSeqName, _cmpLblSeqMeta });

            // ── 범례 (하단 고정 패널) ──
            var cmpLegend = new LogAnalyzer.Controls.BPanel { Dock = DockStyle.Bottom, Height = 22, BackColor = Theme.BgPanel };
            cmpLegend.Paint += (s, e) =>
            {
                var g = e.Graphics; Theme.HQ(g);
                g.DrawLine(Theme.PnSub, 0, 0, cmpLegend.Width, 0);
                int ly = 6;
                int lx = 10;
                g.DrawString("범례", Theme.FXSmall, Theme.BrFaint, lx, ly - 2); lx += 28;
                // 스텝 — 초록 배경
                g.FillRectangle(Theme.Br(Theme.A(Theme.Green, 40)), lx, ly, 10, 10);
                g.DrawString("스텝", Theme.FXSmall, Theme.Br(Theme.Green), lx + 13, ly - 2); lx += 44;
                // 일치 (상대와 동일) — 보라 배경
                g.FillRectangle(Theme.Br(Theme.A(Theme.Purple, 60)), lx, ly, 10, 10);
                g.DrawString("일치 (상대와 동일)", Theme.FXSmall, Theme.Br(Theme.Purple), lx + 13, ly - 2); lx += 118;
                // 에러 — 빨강 배경
                g.FillRectangle(Theme.Br(Theme.A(Theme.Red, 60)), lx, ly, 10, 10);
                g.DrawString("에러/Timeout초과", Theme.FXSmall, Theme.Br(Theme.Red), lx + 13, ly - 2); lx += 108;
                // 시간 눈금
                g.DrawLine(Theme.Pn(Theme.Accent, 2), lx + 2, ly, lx + 2, ly + 10);
                g.DrawString("+기준점(ms)", Theme.FXSmall, Theme.Br(Theme.Accent), lx + 10, ly - 2);
            };

            var cmpRightSide = new Panel { Dock = DockStyle.Fill, BackColor = Theme.BgDark };
            var cmpGrid = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1, BackColor = Theme.BgDark, CellBorderStyle = TableLayoutPanelCellBorderStyle.None, Padding = new Padding(0), Margin = new Padding(0) };
            cmpGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50f));
            cmpGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50f));
            cmpGrid.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));

            _cmpLeft = new LogAnalyzer.Controls.BPanel { Dock = DockStyle.Fill, AutoScroll = true, BackColor = Theme.BgDark };
            _cmpLeft.Paint += (s, e) => CmpPaintColumn(e.Graphics, _cmpLeft, _cmpRowsA, _cmpHitsA, "A: 성공", Theme.Green);
            _cmpLeft.MouseDoubleClick += (s, e) => CmpDblClick(_cmpLeft, _cmpHitsA, e);
            _cmpLeft.MouseMove += (s, e) => CmpHoverTip(_cmpLeft, _cmpRowsA, _cmpHitsA, e);
            _cmpLeft.MouseLeave += (s, e) => { _cmpTip.Hide(_cmpLeft); if (_cmpHoverKey != null) { _cmpHoverKey = null; _cmpLeft.Invalidate(); _cmpRight.Invalidate(); } };

            _cmpRight = new LogAnalyzer.Controls.BPanel { Dock = DockStyle.Fill, AutoScroll = true, BackColor = Theme.BgDark };
            _cmpRight.Paint += (s, e) => CmpPaintColumn(e.Graphics, _cmpRight, _cmpRowsB, _cmpHitsB, "B: 실패", Theme.Red);
            _cmpRight.MouseDoubleClick += (s, e) => CmpDblClick(_cmpRight, _cmpHitsB, e);
            _cmpRight.MouseMove += (s, e) => CmpHoverTip(_cmpRight, _cmpRowsB, _cmpHitsB, e);
            _cmpRight.MouseLeave += (s, e) => { _cmpTip.Hide(_cmpRight); if (_cmpHoverKey != null) { _cmpHoverKey = null; _cmpLeft.Invalidate(); _cmpRight.Invalidate(); } };

            // ── A/B 스크롤 동기화 ──
            // Y 축은 ms 기준이므로 한쪽 스크롤하면 반대쪽도 같은 위치로 이동.
            // Scroll 이벤트 + MouseWheel 모두 처리. _cmpSyncingScroll 로 재귀 방지.
            _cmpLeft.Scroll += (s, e) => CmpSyncScroll(_cmpLeft, _cmpRight);
            _cmpRight.Scroll += (s, e) => CmpSyncScroll(_cmpRight, _cmpLeft);
            _cmpLeft.MouseWheel += (s, e) => CmpSyncScroll(_cmpLeft, _cmpRight);
            _cmpRight.MouseWheel += (s, e) => CmpSyncScroll(_cmpRight, _cmpLeft);

            cmpGrid.Controls.Add(WrapInnerWithLabel(_cmpLeft, "성공", _cmpLblTarget), 0, 0);
            cmpGrid.Controls.Add(WrapInnerWithLabel(_cmpRight, "실패", _cmpLblCurrent), 1, 0);
            cmpRightSide.Controls.Add(cmpGrid);

            _pCmp.Controls.Add(cmpRightSide);
            _pCmp.Controls.Add(cmpLegend);
            _pCmp.Controls.Add(cmpTop);

            var btnSeqMax = new LogAnalyzer.Controls.MButton { Text = "표시: 100", Size = new Size(74, 20), Font = Theme.FXSmall, AccentColor = Theme.TextDim };
            btnSeqMax.Click += (s, e) => { _maxRowsSeq = CycleMaxRows(_maxRowsSeq); btnSeqMax.Text = "표시: " + FmtMaxRows(_maxRowsSeq); _pSeq.Invalidate(); };

            _grid.Controls.Add(Wrap(_pSeq, "시퀀스 검사", btnSeqMax), 0, 0);
            _grid.Controls.Add(Wrap(_pCmp, "사이클 비교"),           1, 0);

            Controls.Add(_grid); Controls.Add(top);
        }

        // 외부에서 비교 데이터 초기화 (MainForm Reset 에서 호출)
        public void ClearCompare()
        {
            _cmpTmplIdx = -1; _cmpFailIdx = -1; _cmpOkIdx = -1; _cmpAutoOkIdx = -1; _cmpOkIdxManual = -1; _cmpAutoOkCacheTmplIdx = -1;
            _cmpTargets.Clear();
            _okStats = null;
            _okStatsCacheTmplIdx = -1; // 캐시 무효화
            _cmpOkMode = OkPatternMode.Auto;
            if (_rbOkAll != null) { _rbOkAll.IsFilled = true; _rbOkAll.Invalidate(); }
            if (_rbOkSingle != null) { _rbOkSingle.IsFilled = false; _rbOkSingle.Invalidate(); }
            _cmpRowsA.Clear(); _cmpRowsB.Clear();
            _cmpHitsA.Clear(); _cmpHitsB.Clear();
            _cmpIdToIdx.Clear(); _cmpFirstStepIdx.Clear();
            if (_cmpLblTarget != null) _cmpLblTarget.Text = "(미선택) — 좌측 카드 클릭"; if (_cmpLblSeqName != null) _cmpLblSeqName.Text = ""; if (_cmpLblSeqMeta != null) _cmpLblSeqMeta.Text = "";
            if (_cmpLblCurrent != null) _cmpLblCurrent.Text = "";
            _cmpLeft.Invalidate(); _cmpRight.Invalidate();
        }

        // 외부(대시보드)에서 특정 실패 사이클 선택 (시퀀스만)
        public void SelectFailureByEntryId(int entryId)
        {
            if (_a == null || _a.SeqSummaries == null) return;
            for (int ti = 0; ti < _a.SeqSummaries.Count; ti++)
            {
                var sum = _a.SeqSummaries[ti];
                if (sum.Failures == null) continue;
                for (int fi = 0; fi < sum.Failures.Count; fi++)
                    if (sum.Failures[fi].EntryId == entryId) { SelectCompareSeq(ti, fi); return; }
            }
        }

        // 시퀀스 템플릿 + 실패 인덱스로 사이클 비교 진입
        public void SelectCompareSeq(int seqSumIdx, int failIdx)
        {
            if (_a == null || _a.SeqSummaries == null || seqSumIdx < 0 || seqSumIdx >= _a.SeqSummaries.Count) return;
            int dropIdx = -1;
            for (int k = 0; k < _cmpTargets.Count; k++)
                if (_cmpTargets[k].Index == seqSumIdx) { dropIdx = k; break; }
            if (dropIdx < 0) return;
            bool tmplChanged = (dropIdx != _cmpTmplIdx);
            _cmpTmplIdx = dropIdx;
            if (tmplChanged)
            {
                _cmpOkIdxManual = -1;
                CmpRebuildFirstStepIdx();
                CmpPickAutoOk();
            }
            // failIdx 범위 클램프 — 잘못된 인덱스 방어
            var sm = _a.SeqSummaries[seqSumIdx];
            int failCount = (sm.Failures != null) ? sm.Failures.Count : 0;
            if (failCount == 0) _cmpFailIdx = -1;
            else if (failIdx < 0 || failIdx >= failCount) _cmpFailIdx = 0;
            else _cmpFailIdx = failIdx;
            CmpApplyOk();
            CmpRebuild();
            // CmpRebuild 끝에서 CmpUpdateCurrentLabel 이 호출됨 (v86)
        }

        // OK 표본 설정이 변경되면 캐시 무효화 + 현재 비교 중이면 재빌드
        private void OnOkStatsSettingsChanged()
        {
            _okStats = null;
            _okStatsCacheTmplIdx = -1;
            _cmpAutoOkCacheTmplIdx = -1;
            _cmpAutoOkIdx = -1;
            // 핸들 미생성 또는 비교 대상 없음 → 재빌드 생략 (다음 템플릿 클릭 시 자연 반영)
            if (IsHandleCreated && _cmpTmplIdx >= 0) CmpRebuild();
        }

        private void CmpUpdateCurrentLabel()
        {
            if (_cmpLblTarget == null || _cmpLblCurrent == null) return;
            if (_cmpTmplIdx < 0 || _cmpTmplIdx >= _cmpTargets.Count)
            { _cmpLblTarget.Text = "(미선택) — 좌측 카드 클릭"; _cmpLblCurrent.Text = "";
                if (_cmpLblSeqName != null) _cmpLblSeqName.Text = "";
                if (_cmpLblSeqMeta != null) _cmpLblSeqMeta.Text = "";
                return; }
            string failInfo = "";
            {
                var sm = CurSeqSum(); if (sm == null) return;
                var tmpl = sm.Template;
                // 시퀀스 이름 (1줄, 작게) + 메타 (2줄, 더 작게)
                if (_cmpLblSeqName != null) _cmpLblSeqName.Text = tmpl.Name ?? "";
                if (_cmpLblSeqMeta != null)
                {
                    string scope = string.IsNullOrEmpty(tmpl.Scope) ? "global" : tmpl.Scope;
                    string totTo = $"전체 {Theme.FmtDur(tmpl.MaxDurationMs)}";
                    string stepTo;
                    if (tmpl.StepTimeoutsMs != null && tmpl.StepTimeoutsMs.Count > 0)
                    {
                        var parts = tmpl.StepTimeoutsMs.Select(v => v > 0 ? Theme.FmtDur(v) : "-").ToArray();
                        stepTo = "단계 [" + string.Join(", ", parts) + "]";
                    }
                    else stepTo = "단계 없음";
                    _cmpLblSeqMeta.Text = $"{scope}  ·  {totTo}  ·  {stepTo}";
                }
                if (_cmpFailIdx >= 0 && sm.Failures != null && _cmpFailIdx < sm.Failures.Count)
                { var f = sm.Failures[_cmpFailIdx]; failInfo = $"#{f.CycleNum}  ·  {f.TimeText}"; }
            }
            // 헤더 라벨 — 실패측과 형식 통일 (시퀀스 이름 제외)
            //   대표/수동: "{대표|수동} #{seqNum}  ·  {시각}  ·  {A행수}개  ·  표본 {N|∞}"
            //   실패측:   "#{f.CycleNum}  ·  {f.TimeText}  ·  {B행수}개"
            int aCnt = _cmpRowsA != null ? _cmpRowsA.Count : 0;
            int bCnt = _cmpRowsB != null ? _cmpRowsB.Count : 0;
            string okInfo = "";
            if (_cmpOkIdx >= 0 && _e != null && _cmpOkIdx < _e.Count)
            {
                var sm2 = CurSeqSum();
                string modeTag = _cmpOkMode == OkPatternMode.Auto ? "대표" : "수동";
                // 시퀀스 번호 — _cmpFirstStepIdx 에서 _cmpOkIdx 의 위치 + 1 (시간순 첫 스텝 발견 순번)
                int seqNum = _cmpFirstStepIdx != null ? _cmpFirstStepIdx.IndexOf(_cmpOkIdx) + 1 : 0;
                string seqNumTxt = seqNum > 0 ? $" #{seqNum}" : "";
                string timeText = _e[_cmpOkIdx].TimeText;
                // 템플릿의 OkSampleCount 표시 — int.MaxValue/<=0 은 "∞"
                string sampleTxt = "";
                if (sm2 != null && sm2.Template != null)
                {
                    int sN = sm2.Template.OkSampleCount;
                    sampleTxt = "  ·  표본 " + ((sN <= 0 || sN == int.MaxValue) ? "∞" : sN.ToString());
                }
                string aCntTxt = aCnt > 0 ? $"  ·  {aCnt}개" : "";
                okInfo = $"{modeTag}{seqNumTxt}  ·  {timeText}{aCntTxt}{sampleTxt}";
            }
            _cmpLblTarget.Text = okInfo;
            _cmpLblCurrent.Text = failInfo + (bCnt > 0 ? $"  ·  {bCnt}개" : "");
        }

        private LogAnalyzer.Controls.BPanel MakePanel()
        { return new LogAnalyzer.Controls.BPanel { Dock = DockStyle.Fill, AutoScroll = true, BackColor = Theme.BgDark, Padding = new Padding(0) }; }

        private Control Wrap(Control inner, string title, Control rightCtrl = null)
        {
            var container = new LogAnalyzer.Controls.BPanel { Dock = DockStyle.Fill, BackColor = Theme.BgDark, Margin = new Padding(4, 4, 4, 4) };
            var header = new LogAnalyzer.Controls.BPanel { Dock = DockStyle.Top, Height = 26, BackColor = Theme.BgPanel };
            header.Paint += (s, e) => {
                e.Graphics.DrawLine(Theme.PnSub, 0, 25, header.Width, 25);
                e.Graphics.DrawString(title, Theme.FBold, Theme.BrText, 10, 6);
            };
            if (rightCtrl != null)
            {
                rightCtrl.Anchor = AnchorStyles.Top | AnchorStyles.Right;
                rightCtrl.Location = new Point(header.Width - rightCtrl.Width - 8, (26 - rightCtrl.Height) / 2);
                header.Resize += (s, e) => rightCtrl.Location = new Point(header.Width - rightCtrl.Width - 8, (26 - rightCtrl.Height) / 2);
                header.Controls.Add(rightCtrl);
            }
            container.Controls.Add(inner); container.Controls.Add(header);
            return container;
        }

        private Control WrapInner(Control inner, string title)
        {
            var c = new LogAnalyzer.Controls.BPanel { Dock = DockStyle.Fill, BackColor = Theme.BgDark, Margin = new Padding(2) };
            var h = new LogAnalyzer.Controls.BPanel { Dock = DockStyle.Top, Height = 22, BackColor = Theme.BgPanel };
            h.Paint += (s, e) => { e.Graphics.DrawLine(Theme.PnSub, 0, 21, h.Width, 21); e.Graphics.DrawString(title, Theme.FBold, Theme.BrText, 8, 3); };
            c.Controls.Add(inner); c.Controls.Add(h);
            return c;
        }

        // WrapInner + 제목 헤더와 같은 y 축에 라벨을 오른쪽 정렬로 배치
        private Control WrapInnerWithLabel(Control inner, string title, Label label)
        {
            var c = new LogAnalyzer.Controls.BPanel { Dock = DockStyle.Fill, BackColor = Theme.BgDark, Margin = new Padding(2) };
            var h = new LogAnalyzer.Controls.BPanel { Dock = DockStyle.Top, Height = 22, BackColor = Theme.BgPanel };
            h.Paint += (s, e) => { e.Graphics.DrawLine(Theme.PnSub, 0, 21, h.Width, 21); e.Graphics.DrawString(title, Theme.FBold, Theme.BrText, 8, 3); };
            // 라벨: 헤더 내부에 Dock=Fill 로 두되 TextAlign=MiddleRight 로 우측 정렬
            // 제목 텍스트 영역(약 60px) 은 Padding 으로 확보
            label.Dock = DockStyle.Fill;
            label.TextAlign = ContentAlignment.MiddleRight;
            label.Padding = new Padding(60, 0, 10, 0);
            label.BackColor = Color.Transparent;
            h.Controls.Add(label);
            c.Controls.Add(inner); c.Controls.Add(h);
            return c;
        }

        public void LoadData(List<LogEntry> entries, AnalysisResult a)
        {
            _e = entries; _a = a;
            _pSeq.Invalidate();
            // 사이클 비교용 인덱스 캐시 빌드
            _cmpIdToIdx.Clear();
            if (_e != null) for (int i = 0; i < _e.Count; i++) _cmpIdToIdx[_e[i].Id] = i;
            // 새 데이터 → 모든 캐시 무효화 (stale 방지)
            _okStats = null;
            _okStatsCacheTmplIdx = -1;
            _cmpHoverKey = null;
            CmpReloadTmplList();
            // 초기에는 미선택 상태 — 좌측 카드 클릭으로 선택
            _cmpFailIdx = -1; _cmpOkIdx = -1; _cmpOkIdxManual = -1; _cmpAutoOkIdx = -1; _cmpAutoOkCacheTmplIdx = -1;
            _cmpRowsA.Clear(); _cmpRowsB.Clear();
            CmpUpdateCurrentLabel();
            CmpRedraw();
        }

        // ═══════════════════════════════════════════════════════
        // 사이클 비교 — 데이터 빌드
        // ═══════════════════════════════════════════════════════
        private void CmpReloadTmplList()
        {
            _cmpTargets.Clear();
            if (_a == null) { _cmpTmplIdx = -1; return; }
            // 1) 시퀀스 템플릿
            if (_a.SeqSummaries != null)
                for (int i = 0; i < _a.SeqSummaries.Count; i++)
                    _cmpTargets.Add(new CmpTarget { Index = i });
            _cmpTmplIdx = -1; // 좌측 카드 클릭으로 선택하기 전까진 미선택
            if (_cmpLblTarget != null) _cmpLblTarget.Text = "(미선택) — 좌측 카드 클릭"; if (_cmpLblSeqName != null) _cmpLblSeqName.Text = ""; if (_cmpLblSeqMeta != null) _cmpLblSeqMeta.Text = "";
            if (_cmpLblCurrent != null) _cmpLblCurrent.Text = "";
        }

        // 현재 비교 대상이 유효한지 여부
        private bool CurrentIsSeq() { return _cmpTmplIdx >= 0 && _cmpTmplIdx < _cmpTargets.Count; }
        private SequenceTemplateSummary CurSeqSum()
        { if (_cmpTmplIdx < 0 || _cmpTmplIdx >= _cmpTargets.Count) return null;
            var t = _cmpTargets[_cmpTmplIdx];
            if (_a == null || _a.SeqSummaries == null || t.Index >= _a.SeqSummaries.Count) return null;
            return _a.SeqSummaries[t.Index]; }

        private void CmpRebuildFirstStepIdx()
        {
            _cmpFirstStepIdx.Clear();
            if (_e == null) return;
            // Seq 전용
            var sm = CurSeqSum();
            if (sm == null || sm.Template == null || sm.Template.Steps == null || sm.Template.Steps.Count == 0) return;
            string firstStep = sm.Template.Steps[0];
            for (int i = 0; i < _e.Count; i++) if (_e[i].EventType == firstStep) _cmpFirstStepIdx.Add(i);
        }

        // 대표 OK 사이클 자동 선정 — 평균 지속시간에 가장 가까운 사이클
        //   _okStats.Cycles 를 그대로 순회하여 O(K) — entries 스캔 없음
        //   _okStats 가 없거나 비어있으면 가장 최근 OK 사이클을 fallback 으로 사용
        private void CmpPickAutoOk()
        {
            if (_cmpAutoOkCacheTmplIdx == _cmpTmplIdx && _cmpAutoOkIdx >= 0) return;
            _cmpAutoOkIdx = -1;
            _cmpAutoOkCacheTmplIdx = _cmpTmplIdx;
            if (_cmpTmplIdx < 0 || _e == null) return;
            // _okStats.Cycles 사용 (이미 BuildOkStatsSeq 에서 (startIdx, duration) 수집됨)
            if (_okStats != null && _okStats.Cycles != null && _okStats.Cycles.Count > 0)
            {
                double avgMs = _okStats.AvgDurationMs;
                double bestDiff = double.MaxValue;
                int bestIdx = -1;
                var cycles = _okStats.Cycles;
                for (int i = 0; i < cycles.Count; i++)
                {
                    double diff = Math.Abs(cycles[i].durationMs - avgMs);
                    if (diff < bestDiff) { bestDiff = diff; bestIdx = cycles[i].startIdx; }
                }
                _cmpAutoOkIdx = bestIdx;
                return;
            }
            // Fallback: _okStats 없음 → 가장 최근 OK 사이클 (실패 제외, 완주 검증)
            var sm = CurSeqSum(); if (sm == null || sm.Template == null) return;
            var failIds = new HashSet<int>();
            if (sm.Failures != null) foreach (var f in sm.Failures) failIds.Add(f.EntryId);
            bool sameSrc = !string.IsNullOrEmpty(sm.Template.Scope) && sm.Template.Scope != "global";
            for (int k = _cmpFirstStepIdx.Count - 1; k >= 0; k--)
            {
                int i = _cmpFirstStepIdx[k];
                if (failIds.Contains(_e[i].Id)) continue;
                if (!CmpSeqCycleComplete(sm.Template, i, sameSrc)) continue;
                _cmpAutoOkIdx = i; return;
            }
        }

        // Seq 사이클 완주 검증 — Steps 모두 등장하며 MaxDurationMs 내 완료
        private bool CmpSeqCycleComplete(SequenceTemplate tmpl, int startIdx, bool sameSrcOnly)
        {
            if (tmpl == null || tmpl.Steps == null || tmpl.Steps.Count == 0) return false;
            if (startIdx < 0 || _e == null || startIdx >= _e.Count) return false;
            var start = _e[startIdx];
            double windowMs = tmpl.MaxDurationMs;
            string srcFilter = sameSrcOnly ? start.Source : null;
            int stepIdx = 1;
            bool steps0IsUnique = tmpl.Steps[0] != tmpl.Steps[tmpl.Steps.Count - 1];
            if (stepIdx >= tmpl.Steps.Count) return true; // 스텝 1개
            for (int j = startIdx + 1; j < _e.Count; j++)
            {
                var en = _e[j];
                if ((en.Time - start.Time).TotalMilliseconds > windowMs) return false;
                if (steps0IsUnique && en.EventType == tmpl.Steps[0]) return false; // 다음 사이클
                if (srcFilter != null && en.Source != srcFilter) continue;
                if (en.EventType == tmpl.Steps[stepIdx])
                { stepIdx++; if (stepIdx >= tmpl.Steps.Count) return true; }
            }
            return false;
        }

        // 최종 _cmpOkIdx 결정 — 현재 모드 기준
        //   Auto:   _cmpAutoOkIdx 사용 (수동 값이 남아있어도 무시)
        //   Manual: _cmpOkIdxManual 우선, 없으면 자동으로 fallback
        private void CmpApplyOk()
        {
            if (_cmpOkMode == OkPatternMode.Manual && _cmpOkIdxManual >= 0)
                _cmpOkIdx = _cmpOkIdxManual;
            else
                _cmpOkIdx = _cmpAutoOkIdx;
        }

        // OK 사이클 통계
        private class OkStats
        {
            public int OkCount;             // 실제 통계에 사용된 사이클 수 (표본 모드면 ≈ 표본 수, 전체 모드면 전체)
            public int TotalCandidates;     // 첫 스텝이 등장한 모든 사이클 후보 수 (UI 라벨용)
            public bool Sampled;            // true: stride 샘플링 적용, false: 전체 사용
            public double AvgDurationMs;
            public double StdDurationMs;
            // 통계에 포함된 OK 사이클의 (시작 entry idx, 지속시간 ms)
            //   CmpPickAutoOk 가 평균에 가장 가까운 사이클을 O(OkCount) 로 선정
            public List<(int startIdx, double durationMs)> Cycles;
        }
        private OkStats _okStats;

        // OK 사이클 통계 — 템플릿의 OkSampleCount 에 따라 stride 샘플링
        //   OkSampleCount >= total 또는 int.MaxValue 또는 <=0: 전체 계산
        //   그 외: stride = total / OkSampleCount (deterministic 샘플링)
        //   skip 된 인덱스는 Complete 체크조차 안 함 (속도 핵심)
        private OkStats BuildOkStatsSeq(SequenceTemplateSummary sm, bool sameSrcOnly)
        {
            var st = new OkStats();
            if (sm == null || sm.Template == null || _e == null) return st;
            var failIds = new HashSet<int>();
            if (sm.Failures != null) foreach (var f in sm.Failures) failIds.Add(f.EntryId);

            int stepCount = sm.Template.Steps.Count;
            string termType = stepCount > 0 ? sm.Template.Steps[stepCount - 1] : null;
            int total = _cmpFirstStepIdx.Count;
            st.TotalCandidates = total;

            // 템플릿의 OkSampleCount 를 기준으로 샘플링 여부 결정
            int sampleN = sm.Template.OkSampleCount;
            bool useAll = sampleN <= 0 || sampleN == int.MaxValue || total <= sampleN;
            double stepSize = useAll ? 1.0 : (double)total / Math.Max(1, sampleN);
            st.Sampled = !useAll;

            int cap = useAll ? Math.Min(total, 1024) : Math.Min(sampleN, 1024);
            var durations = new List<double>(cap);
            var cycles = new List<(int startIdx, double durationMs)>(cap);
            double next = 0;

            for (int k = 0; k < total; k++)
            {
                // stride skip — Complete 체크보다 먼저 (속도)
                if (!useAll && k < next) continue;
                if (!useAll) next += stepSize;

                int i = _cmpFirstStepIdx[k];
                if (failIds.Contains(_e[i].Id)) continue;
                if (!CmpSeqCycleComplete(sm.Template, i, sameSrcOnly)) continue;

                // 지속시간 = 시작 ~ terminal step (full extract 없이 직접 스캔)
                double dur = 0;
                if (!string.IsNullOrEmpty(termType))
                {
                    double wMs = sm.Template.MaxDurationMs;
                    for (int j = i + 1; j < _e.Count; j++)
                    { double el = (_e[j].Time - _e[i].Time).TotalMilliseconds;
                        if (el > wMs) break;
                        if (_e[j].EventType == termType) { dur = el; break; } }
                }
                durations.Add(dur);
                cycles.Add((i, dur));
                st.OkCount++;
            }
            st.Cycles = cycles;
            if (durations.Count > 0)
            {
                double sum = 0; for (int i = 0; i < durations.Count; i++) sum += durations[i];
                st.AvgDurationMs = sum / durations.Count;
                double sq = 0; for (int i = 0; i < durations.Count; i++) { double d = durations[i] - st.AvgDurationMs; sq += d * d; }
                st.StdDurationMs = Math.Sqrt(sq / durations.Count);
            }
            return st;
        }

        private void CmpRebuild()
        {
            _cmpRowsA.Clear(); _cmpRowsB.Clear();
            if (_cmpTmplIdx < 0) { CmpRedraw(); return; }
            {
                var sm = CurSeqSum();
                if (sm == null || sm.Template == null || sm.Template.Steps == null || sm.Template.Steps.Count == 0) { CmpRedraw(); return; }

                int failStart = -1;
                int failTerminalEid = -1;
                if (_cmpFailIdx >= 0 && sm.Failures != null && _cmpFailIdx < sm.Failures.Count)
                { var fail = sm.Failures[_cmpFailIdx];
                    int feid = fail.EntryId;
                    int idx; if (_cmpIdToIdx.TryGetValue(feid, out idx)) failStart = idx;
                    failTerminalEid = fail.TerminalEntryId; }

                bool sameSrcOnly = !string.IsNullOrEmpty(sm.Template.Scope) && sm.Template.Scope != "global";
                bool keyWithSrc = sameSrcOnly;

                // OK 사이클 집계 (캐시) — 템플릿이 바뀌었거나 캐시 비었을 때만 재계산
                if (_okStatsCacheTmplIdx != _cmpTmplIdx || _okStats == null)
                {
                    _okStats = BuildOkStatsSeq(sm, sameSrcOnly);
                    _okStatsCacheTmplIdx = _cmpTmplIdx;
                    _cmpAutoOkCacheTmplIdx = -1;
                }
                // 대표 OK 선정 + 모드별 _cmpOkIdx 결정 — 매 호출마다 실행
                //   (수동 ↔ 대표 전환 시에도 _cmpOkIdx 갱신 보장)
                //   CmpPickAutoOk 자체 캐시(_cmpAutoOkCacheTmplIdx)로 중복 계산 방지
                CmpPickAutoOk();
                CmpApplyOk();
                CmpUpdateSinglePatternButton();

                // 실패측 추출
                var bE = failStart >= 0 ? CmpExtractSeqFail(sm.Template, failStart, failTerminalEid) : new List<LogEntry>();
                var stepSet = new HashSet<string>(sm.Template.Steps);
                TimeSpan bStart = bE.Count > 0 ? bE[0].Time : TimeSpan.Zero;

                // 두 모드 모두 실제 OK 사이클 1개의 entries 를 A측에 표시
                //   대표: _cmpAutoOkIdx (평균 지속시간에 가장 가까운 사이클)
                //   수동: _cmpOkIdxManual (사용자가 선택한 사이클)
                bool hasOk = _okStats != null && _okStats.OkCount > 0;
                if (hasOk && _cmpOkIdx >= 0)
                {
                    var aE = CmpExtractSeqCycle(sm.Template, _cmpOkIdx, sameSrcOnly, -1);
                    TimeSpan aStart = aE.Count > 0 ? aE[0].Time : TimeSpan.Zero;
                    CmpBuildRows(aE, _cmpRowsA, stepSet, keyWithSrc, aStart, sm.Template.Steps, false, 0);
                }
                CmpBuildRows(bE, _cmpRowsB, stepSet, keyWithSrc, bStart, sm.Template.Steps, true, 0);
                // 실패측 ms 색상 — 중간단계TO 이후 주황, 끝단계 이후 빨강
                CmpApplyFailMsColors(sm.Template);
            }
            // payload 내용 기반 매칭 — (EventType, Payload) 가 양쪽에 존재하면 일치
            //   순번 무관, 순서 무관, 전체/단일 모드 모두 동일 로직
            CmpApplyPayloadContentMatch();

            // A/B 행의 MatchKey 로 OtherRowIdx 연결 (호버 시 툴팁에 표시용)
            CmpLinkOtherRowIdx();

            // 공유 시간 스케일 — A/B 중 가장 큰 offset 기준
            double maxA = 0, maxB = 0;
            for (int i = 0; i < _cmpRowsA.Count; i++) if (_cmpRowsA[i].OffsetMs > maxA) maxA = _cmpRowsA[i].OffsetMs;
            for (int i = 0; i < _cmpRowsB.Count; i++) if (_cmpRowsB[i].OffsetMs > maxB) maxB = _cmpRowsB[i].OffsetMs;
            _cmpGlobalMaxMs = Math.Max(maxA, maxB);

            CmpSyncRowY();
            CmpUpdateCurrentLabel();
            CmpRedraw();
        }

        // A/B 행 간 content 기반 1:1 연결 — 같은 (EventType, Payload)를 가진 행끼리
        //   같은 content 가 여러 개면 순서대로 1:1 소비 (소진되면 미연결)
        private void CmpLinkOtherRowIdx()
        {
            // B측 content → 행 인덱스 큐 (같은 content 여러 개 대비)
            var bMap = new Dictionary<string, Queue<int>>(StringComparer.Ordinal);
            for (int j = 0; j < _cmpRowsB.Count; j++)
            {
                var r = _cmpRowsB[j];
                string key = r.IsStep ? r.Type : (r.Type + "\t" + (r.Payload ?? ""));
                Queue<int> q; if (!bMap.TryGetValue(key, out q)) { q = new Queue<int>(); bMap[key] = q; }
                q.Enqueue(j);
            }
            // A → B 연결 (소비)
            for (int i = 0; i < _cmpRowsA.Count; i++)
            {
                var r = _cmpRowsA[i];
                string key = r.IsStep ? r.Type : (r.Type + "\t" + (r.Payload ?? ""));
                Queue<int> q; if (bMap.TryGetValue(key, out q) && q.Count > 0)
                {
                    int bi = q.Dequeue();
                    r.OtherRowIdx = bi; _cmpRowsA[i] = r;
                    // B측 역연결
                    var rb = _cmpRowsB[bi]; rb.OtherRowIdx = i; _cmpRowsB[bi] = rb;
                }
            }
        }

        // 전역 Y 계산: A/B 합쳐 OffsetMs 기준 정렬 → 같은 offset 은 같은 y,
        // 행 겹침은 rowH 단위로 밀되 전역으로 일관되게 밀림
        private void CmpSyncRowY()
        {
            const int rowH = 20;
            const int headerY = 6 + 18;
            double maxOff = _cmpGlobalMaxMs > 0 ? _cmpGlobalMaxMs : 1;
            int rowsACount = _cmpRowsA.Count;
            int rowsBCount = _cmpRowsB.Count;
            int total = rowsACount + rowsBCount;
            if (total == 0) { _cmpTotalH = 400; return; }

            // 마지막 스텝 인덱스 — 같은 offset 일 때 첫 스텝은 위, 마지막 스텝은 아래 배치
            int maxStepIdx = -1;
            for (int i = 0; i < rowsACount; i++) if (_cmpRowsA[i].IsStep && _cmpRowsA[i].StepIdx > maxStepIdx) maxStepIdx = _cmpRowsA[i].StepIdx;
            for (int i = 0; i < rowsBCount; i++) if (_cmpRowsB[i].IsStep && _cmpRowsB[i].StepIdx > maxStepIdx) maxStepIdx = _cmpRowsB[i].StepIdx;

            // A/B 통합 시간순 정렬 + 통합 prevRy 로 순차 할당
            //   → 시간이 더 작은 쪽이 반드시 위에 위치 (side 무관)
            //   → 같은 offset 은 같은 ry 로 공유 (좌/우 컬럼이라 실제 겹침 없음)
            //   → 각 항목은 prevRy + rowH 이상으로 밀려 같은 컬럼 내 충돌만 방지
            var order = new List<(int side, int idx, double off, int stepIdx, bool isStep)>(total);
            for (int i = 0; i < rowsACount; i++)
            { var r = _cmpRowsA[i]; order.Add((0, i, r.OffsetMs, r.StepIdx, r.IsStep)); }
            for (int i = 0; i < rowsBCount; i++)
            { var r = _cmpRowsB[i]; order.Add((1, i, r.OffsetMs, r.StepIdx, r.IsStep)); }

            // groupOf 함수 제거 — Sort 람다 내 인라인

            // groupOf 인라인 (클로저 캡처 감소)
            int maxStepCap = maxStepIdx;
            order.Sort((a, b) => {
                int c = a.off.CompareTo(b.off);
                if (c != 0) return c;
                // groupOf 인라인
                int ga = !a.isStep ? 1 : (maxStepCap >= 0 && a.stepIdx == maxStepCap ? 2 : 0);
                int gb = !b.isStep ? 1 : (maxStepCap >= 0 && b.stepIdx == maxStepCap ? 2 : 0);
                if (ga != gb) return ga - gb;
                if (a.isStep && b.isStep)
                { int sc = a.stepIdx - b.stepIdx; if (sc != 0) return sc; }
                return a.side - b.side;
            });

            // 시간축 총 높이 — 시간 정밀도를 위해 여유 있게
            int totalH = Math.Max((int)(total * rowH * 1.8), 400);

            // A/B 공용 prevRy — 정렬 순서(시간순)대로 반드시 아래로 이동
            //   → 시간이 더 작은 행이 반드시 위에 위치 (side 무관)
            //   → 같은 offset 의 A/B 는 같은 ry 공유 (좌/우 컬럼이라 시각적 겹침 없음)
            //   → 같은 side 의 연속 행은 rowH 만큼 강제로 밀림 (한 컬럼 내 겹침 방지)
            int globalPrevRy = int.MinValue;
            int prevRyA = int.MinValue;
            int prevRyB = int.MinValue;
            double prevOff = double.NaN;
            int sharedRy = int.MinValue;

            foreach (var o in order)
            {
                double frac = o.off / maxOff;
                if (frac < 0) frac = 0; if (frac > 1) frac = 1;
                int baseRy = headerY + (int)(frac * (totalH - rowH));

                int ry;
                if (!double.IsNaN(prevOff) && o.off == prevOff && sharedRy != int.MinValue)
                {
                    // 같은 offset → 같은 ry 공유 (좌/우 컬럼이라 겹침 없음)
                    ry = sharedRy;
                    // 단 해당 side 내부 충돌 방지
                    if (o.side == 0 && ry < prevRyA + rowH) ry = prevRyA + rowH;
                    if (o.side == 1 && ry < prevRyB + rowH) ry = prevRyB + rowH;
                }
                else
                {
                    // 새 offset → 반드시 이전 "전체" 항목보다 아래
                    //       시간 역전 방지 (globalPrevRy 제약)
                    ry = baseRy;
                    if (ry <= globalPrevRy) ry = globalPrevRy + 1;
                    // 같은 side 내부 겹침 방지 (rowH 보장)
                    if (o.side == 0 && ry < prevRyA + rowH) ry = prevRyA + rowH;
                    if (o.side == 1 && ry < prevRyB + rowH) ry = prevRyB + rowH;
                    sharedRy = ry;
                    prevOff = o.off;
                }

                // globalPrevRy 는 "최신 offset 의 마지막 ry" 로 추적
                if (ry > globalPrevRy) globalPrevRy = ry;

                if (o.side == 0)
                {
                    prevRyA = ry;
                    var r = _cmpRowsA[o.idx]; r.Ry = ry; _cmpRowsA[o.idx] = r;
                }
                else
                {
                    prevRyB = ry;
                    var r = _cmpRowsB[o.idx]; r.Ry = ry; _cmpRowsB[o.idx] = r;
                }
            }
            int maxRy = Math.Max(prevRyA, prevRyB);
            if (maxRy + rowH > headerY + totalH) totalH = maxRy + rowH - headerY + 16;
            _cmpTotalH = totalH;
        }
        //   1개       : 0% (필터 없음)
        //   2~9개     : 10%
        //   10~99개   : 20%
        //   100~999개 : 30%
        //   1000+     : 50%
        // 실패측 ms 색상 분화
        //   0 = 파랑(기본) — 정상 구간
        //   1 = 주황 — 이전 스텝 시점 + StepTimeoutsMs[해당스텝] 초과
        //   2 = 빨강 — 마지막 스텝 이후
        // 실패측 ms 색상 — 우선순위:
        //   1) 전체 타임아웃(MaxDurationMs) 초과: 빨강 (msColor=2)
        //   2) 단계별 타임아웃(StepTimeoutsMs) 초과: 주황 (msColor=1)
        //   기본: 파랑 (msColor=0)
        private void CmpApplyFailMsColors(SequenceTemplate tmpl)
        {
            if (tmpl == null || _cmpRowsB.Count == 0) return;
            int stepCount = tmpl.Steps.Count;
            bool hasStepTo = tmpl.StepTimeoutsMs != null && tmpl.StepTimeoutsMs.Count > 0;
            double maxDur = tmpl.MaxDurationMs;

            int lastStepIdx = -1;
            double lastStepOffset = 0;

            for (int i = 0; i < _cmpRowsB.Count; i++)
            {
                var r = _cmpRowsB[i];
                int msColor = 0;

                // 1순위: 전체 타임아웃 초과 → 빨강
                if (maxDur > 0 && r.OffsetMs > maxDur)
                {
                    msColor = 2;
                }
                // 2순위: 단계별 타임아웃 초과 → 주황 (직전 step 부터 현재까지)
                else if (hasStepTo && lastStepIdx >= 0 && lastStepIdx < tmpl.StepTimeoutsMs.Count)
                {
                    double stepLimit = tmpl.StepTimeoutsMs[lastStepIdx];
                    if (stepLimit > 0 && r.OffsetMs > lastStepOffset + stepLimit)
                        msColor = 1;
                }

                r.MsColor = msColor;
                _cmpRowsB[i] = r;

                // step 행 도달 시 lastStep 정보 갱신 (색상 결정 후에 갱신해야 직전 구간 기준으로 판정됨)
                if (r.IsStep && r.StepIdx >= 0)
                {
                    lastStepIdx = r.StepIdx;
                    lastStepOffset = r.OffsetMs;
                }
            }
        }

        private void CmpApplyPayloadContentMatch()
        {
            // A측 (EventType, Payload) 집합
            var aSet = new HashSet<string>(StringComparer.Ordinal);
            for (int i = 0; i < _cmpRowsA.Count; i++)
            {
                var r = _cmpRowsA[i];
                string key = r.IsStep ? r.Type : (r.Type + "\t" + (r.Payload ?? ""));
                aSet.Add(key);
            }
            // B측 (EventType, Payload) 집합
            var bSet = new HashSet<string>(StringComparer.Ordinal);
            for (int i = 0; i < _cmpRowsB.Count; i++)
            {
                var r = _cmpRowsB[i];
                string key = r.IsStep ? r.Type : (r.Type + "\t" + (r.Payload ?? ""));
                bSet.Add(key);
            }
            // A측 행 매칭: B에 존재하면 보라
            for (int i = 0; i < _cmpRowsA.Count; i++)
            {
                var r = _cmpRowsA[i];
                if (r.IsStep) continue; // 스텝은 항상 초록
                string key = r.Type + "\t" + (r.Payload ?? "");
                if (bSet.Contains(key))
                { r.PayloadMatch = true; _cmpRowsA[i] = r; }
            }
            // B측 행 매칭: A에 존재하면 보라
            for (int i = 0; i < _cmpRowsB.Count; i++)
            {
                var r = _cmpRowsB[i];
                if (r.IsStep) continue;
                string key = r.Type + "\t" + (r.Payload ?? "");
                if (aSet.Contains(key))
                { r.PayloadMatch = true; _cmpRowsB[i] = r; }
            }
        }

        // 시퀀스 사이클의 entries 추출
        // failWindowMs: -1 이면 tmpl.MaxDurationMs 사용. >= 0 이면 명시적으로 해당 값 사용
        //   - 축소: 다음 사이클 흡수 방지 (예: 실패가 짧게 끊긴 경우)
        //   - 확장: 타임아웃 실패에서 스텝 끝단계까지 보이도록 (v82)
        private List<LogEntry> CmpExtractSeqCycle(SequenceTemplate tmpl, int startIdx, bool sameSrcOnly, double failWindowMs = -1)
        {
            var list = new List<LogEntry>();
            if (startIdx < 0 || _e == null || startIdx >= _e.Count) return list;
            var start = _e[startIdx];
            double windowMs = tmpl.MaxDurationMs;
            if (failWindowMs >= 0) windowMs = failWindowMs;
            string srcFilter = sameSrcOnly ? start.Source : null;
            int maxRows = Math.Max(100, tmpl.Steps.Count * 30);
            bool steps0IsUnique = tmpl.Steps.Count == 0 || tmpl.Steps[0] != tmpl.Steps[tmpl.Steps.Count - 1];

            // 1 단계 스캔 — "이 사이클에서 terminal step (Steps.Last) 이 처음 나오는 idx" 를 먼저 찾음
            //   순차 매칭이 실패해서 stepIdx 가 Terminal 에 닿지 못하면 끝 스텝 이후 로그까지 포함되는 버그가 있었음
            //   → terminal idx 를 선 스캔하여 상한으로 사용
            string terminal = tmpl.Steps.Count > 0 ? tmpl.Steps[tmpl.Steps.Count - 1] : null;
            int terminalIdx = -1;
            if (!string.IsNullOrEmpty(terminal))
            {
                for (int j = startIdx + 1; j < _e.Count; j++)
                {
                    var en = _e[j];
                    double el = (en.Time - start.Time).TotalMilliseconds;
                    if (el > windowMs) break;
                    if (steps0IsUnique && en.EventType == tmpl.Steps[0]) break;
                    if (srcFilter != null && en.Source != srcFilter) continue;
                    if (en.EventType == terminal) { terminalIdx = j; break; }
                }
            }

            list.Add(start);
            for (int j = startIdx + 1; j < _e.Count; j++)
            {
                var en = _e[j];
                double el = (en.Time - start.Time).TotalMilliseconds;
                if (el > windowMs) break;
                if (list.Count >= maxRows) break;
                if (steps0IsUnique && en.EventType == tmpl.Steps[0]) break;
                if (srcFilter != null && en.Source != srcFilter) continue;
                list.Add(en);
                // terminal 에 도달했으면 그 entry 포함 후 즉시 종료
                if (terminalIdx >= 0 && j >= terminalIdx) break;
            }
            return list;
        }

        // 실패측 전용 추출 — 끝 step 우선, 구간 내 모든 로그 포함
        //   1순위: terminalEntryId 가 있으면 startIdx ~ terminal 까지 전부 포함 (timeout 여부 무관)
        //   2순위: terminal 없음 → 다음 사이클 시작(Steps[0] 재등장) 직전까지
        //   3순위: 로그 끝까지 (안전 상한 적용)
        // terminal 없는 경우(미응답) 전체 MaxDurationMs 까지만 표시
        //   srcFilter 는 걸지 않음 — 중간 일반 로그 누락 방지
        //   끝 step 이후는 자름
        private List<LogEntry> CmpExtractSeqFail(SequenceTemplate tmpl, int startIdx, int terminalEntryId)
        {
            var list = new List<LogEntry>();
            if (startIdx < 0 || _e == null || startIdx >= _e.Count) return list;
            var start = _e[startIdx];
            list.Add(start);

            // 안전 상한 — 너무 먼 구간까지 안 가도록 (실제 장애 분석에 의미 없는 양)
            int maxRows = Math.Max(500, tmpl.Steps.Count * 50);

            // terminal 인덱스 해석
            int terminalIdx = -1;
            if (terminalEntryId >= 0) _cmpIdToIdx.TryGetValue(terminalEntryId, out terminalIdx);

            bool steps0IsUnique = tmpl.Steps.Count == 0 || tmpl.Steps[0] != tmpl.Steps[tmpl.Steps.Count - 1];
            // 미응답 케이스 — 전체 타임아웃 시간까지만 표시
            double noRespWindowMs = tmpl.MaxDurationMs > 0 ? tmpl.MaxDurationMs : 5000;

            for (int j = startIdx + 1; j < _e.Count; j++)
            {
                if (list.Count >= maxRows) break;
                var en = _e[j];

                // terminal 이 있으면 그 엔트리까지 포함하고 break
                if (terminalIdx >= 0)
                {
                    list.Add(en);
                    if (j >= terminalIdx) break;
                    continue;
                }

                // terminal 없음(미응답) — 전체 타임아웃 경계 초과 시 break
                double elapsed = (en.Time - start.Time).TotalMilliseconds;
                if (elapsed > noRespWindowMs) break;

                // 다음 사이클 시작 감지 시 break (그 엔트리 제외)
                if (steps0IsUnique && en.EventType == tmpl.Steps[0]) break;
                list.Add(en);
            }
            return list;
        }

        // HS 성공: OK req 부터 다음 ReqType 등장 직전까지의 entries
        // ResType break 제거 — res 이후의 Other/Enqueue 등 사이-이벤트도 포함
        //      다음 사이클 ReqType 재등장 시점에서만 break
        //      (실패측 추출과 entries 양/시간창 일관성 유지 → 비교 의미 있음)
        // B측 entries 를 CmpRow 리스트로 변환 — 스텝 순차 매칭 + 시간 offset 계산
        private void CmpBuildRows(List<LogEntry> entries, List<CmpRow> rows, HashSet<string> stepSet, bool keyWithSrc, TimeSpan start, List<string> stepsList, bool isFailSide, double timeoutMs)
        {
            int stepCursor = 0;
            int stepMax = stepsList != null ? stepsList.Count : 0;
            for (int i = 0; i < entries.Count; i++)
            {
                var en = entries[i];
                bool isStep = stepCursor < stepMax && en.EventType == stepsList[stepCursor];
                int sIdx = isStep ? stepCursor : -1;
                if (isStep) stepCursor++;
                // MatchKey — content 기반 (호버 하이라이트 + OtherRowIdx 연결용)
                string matchKey = isStep ? en.EventType : (en.EventType + "\t" + (en.Payload ?? ""));
                double offMs = (en.Time - start).TotalMilliseconds;
                bool overTo = isFailSide && timeoutMs > 0 && offMs > timeoutMs;
                rows.Add(new CmpRow
                {
                    Type = en.EventType, Payload = en.Payload,
                    EntryId = en.Id, IsStep = isStep, OffsetMs = offMs, StepIdx = sIdx,
                    PayloadMatch = false,
                    IsError = LogParser.IsErr(en.EventType), OverTimeout = overTo,
                    MatchKey = matchKey, OtherRowIdx = -1
                });
            }
        }

        // 수동 패턴 — 전체 OK 사이클 목록을 별도 Form 에서 표시
        private void CmpShowOkPicker(Control anchor)
        {
            if (_cmpTmplIdx < 0) return;
            var sm = CurSeqSum(); if (sm == null || sm.Template == null) return;
            var failIds = new HashSet<int>();
            if (sm.Failures != null) foreach (var f in sm.Failures) failIds.Add(f.EntryId);
            bool sameSrc = !string.IsNullOrEmpty(sm.Template.Scope) && sm.Template.Scope != "global";

            // 전체 OK 사이클 수집 (제한 없음, 지속시간은 terminal 빠른 스캔)
            string termType = sm.Template.Steps.Count > 0 ? sm.Template.Steps[sm.Template.Steps.Count - 1] : null;
            var candidates = new List<(int idx, string time, string source, double durMs)>();
            for (int k = 0; k < _cmpFirstStepIdx.Count; k++)
            {
                int i = _cmpFirstStepIdx[k];
                if (failIds.Contains(_e[i].Id)) continue;
                if (!CmpSeqCycleComplete(sm.Template, i, sameSrc)) continue;
                // 지속시간 = 시작 ~ terminal step 시간 (full extract 없이)
                double dur = 0;
                if (!string.IsNullOrEmpty(termType))
                {
                    double wMs = sm.Template.MaxDurationMs;
                    for (int j = i + 1; j < _e.Count; j++)
                    { double el = (_e[j].Time - _e[i].Time).TotalMilliseconds;
                        if (el > wMs) break;
                        if (_e[j].EventType == termType) { dur = el; break; } }
                }
                candidates.Add((i, _e[i].TimeText, _e[i].Source, dur));
            }

            // 별도 Form
            var form = new Form
            {
                Text = $"수동 패턴 선택 — 전체 OK 사이클 {candidates.Count}건",
                FormBorderStyle = FormBorderStyle.Sizable,
                StartPosition = FormStartPosition.CenterParent,
                Size = new Size(520, 420),
                BackColor = Theme.BgElevated,
                MinimumSize = new Size(400, 250)
            };

            // 통계 라벨 — 표본 모드면 "표본 N/전체 M" 명시
            string statsText = "";
            if (_okStats != null && _okStats.OkCount > 0)
            {
                string basis = (_okStats.Sampled && _okStats.TotalCandidates > _okStats.OkCount)
                    ? $"통계 (표본 {_okStats.OkCount}/전체 {_okStats.TotalCandidates})"
                    : $"통계 (전체 {_okStats.OkCount}건)";
                statsText = $"{basis}  ·  평균 {Theme.FmtDur(_okStats.AvgDurationMs)} (±{Theme.FmtDur(_okStats.StdDurationMs)})";
            }
            var lblStats = new Label
            {
                Dock = DockStyle.Top, Height = 28, Text = "  " + statsText,
                ForeColor = Theme.Accent, Font = Theme.FSmallB, BackColor = Theme.BgPanel,
                TextAlign = ContentAlignment.MiddleLeft
            };

            // ListView
            var lv = new LogAnalyzer.Controls.DListView
            {
                Dock = DockStyle.Fill, FullRowSelect = true, MultiSelect = false,
                View = View.Details, GridLines = false, BorderStyle = BorderStyle.None,
                BackColor = Theme.BgElevated, ForeColor = Theme.Text, Font = Theme.FSmall
            };
            lv.Columns.Add("#", 50);
            lv.Columns.Add("시간", 130);
            lv.Columns.Add("소스", 120);
            lv.Columns.Add("지속시간", 90);

            for (int c = 0; c < candidates.Count; c++)
            {
                var can = candidates[c];
                var item = new ListViewItem((c + 1).ToString());
                item.SubItems.Add(can.time);
                item.SubItems.Add(can.source);
                item.SubItems.Add(Theme.FmtDur(can.durMs));
                lv.Items.Add(item);
            }

            // 하단 버튼
            var btnPanel = new Panel { Dock = DockStyle.Bottom, Height = 36, BackColor = Theme.BgPanel };
            var btnOk = new LogAnalyzer.Controls.MButton
            { Text = "선택 적용", Size = new Size(90, 26), Location = new Point(10, 5), AccentColor = Theme.Green };
            var btnCancel = new LogAnalyzer.Controls.MButton
            { Text = "취소", Size = new Size(60, 26), Location = new Point(106, 5), AccentColor = Theme.TextDim };
            btnPanel.Controls.AddRange(new Control[] { btnOk, btnCancel });

            Action applySelection = () =>
            {
                if (lv.SelectedIndices.Count == 0) return;
                int sel = lv.SelectedIndices[0];
                if (sel >= 0 && sel < candidates.Count)
                {
                    _cmpOkIdxManual = candidates[sel].idx;
                    _rbOkSingle.Text = $"수동 #{sel + 1}";
                    CmpApplyOk(); CmpRebuild();
                }
                form.Close();
            };
            btnOk.Click += (s, e) => applySelection();
            btnCancel.Click += (s, e) => form.Close();
            lv.DoubleClick += (s, e) => applySelection();
            lv.KeyDown += (s, e) => { if (e.KeyCode == Keys.Enter) applySelection(); else if (e.KeyCode == Keys.Escape) form.Close(); };

            form.Controls.Add(lv);
            form.Controls.Add(btnPanel);
            form.Controls.Add(lblStats);
            // 미선택 상태로 열기 — 취소 시 Auto 복귀용
            int prevManual = _cmpOkIdxManual;
            form.ShowDialog(anchor.FindForm());
            // ShowDialog 후: 선택 적용 안 됐으면 (취소/닫기) → 대표 패턴으로 복귀
            if (_cmpOkIdxManual == prevManual && _cmpOkMode == OkPatternMode.Manual)
            {
                _cmpOkMode = OkPatternMode.Auto;
                _rbOkAll.IsFilled = true; _rbOkSingle.IsFilled = false;
                _rbOkSingle.Text = "수동 선택";
                _rbOkAll.Invalidate(); _rbOkSingle.Invalidate();
                // 대표 패턴으로 재빌드 필요 여부: Manual → Auto 복귀 시 rebuild
                _cmpOkIdxManual = -1; CmpApplyOk(); CmpRebuild();
            }
        }

        private void CmpRedraw() { _cmpLeft.Invalidate(); _cmpRight.Invalidate(); }

        // OkCount=1 또는 OK 없음 → 단일 패턴 버튼 비활성화 (필터링/비교 의미 없음)
        // 이 경우 모드는 자동으로 전체로 강제
        private void CmpUpdateSinglePatternButton()
        {
            if (_rbOkSingle == null || _rbOkAll == null) return;
            bool canSingle = _okStats != null && _okStats.OkCount >= 2;
            _rbOkSingle.Enabled = canSingle;
            if (!canSingle && _cmpOkMode == OkPatternMode.Manual)
            {
                _cmpOkMode = OkPatternMode.Auto;
                _rbOkAll.IsFilled = true;
                _rbOkSingle.IsFilled = false;
                _rbOkAll.Invalidate(); _rbOkSingle.Invalidate();
            }
        }

        // A/B 패널 스크롤 동기화 — Y 축 ms 기준이 동일하므로 한쪽 스크롤하면 반대쪽도 같이 이동
        private void CmpSyncScroll(Panel src, Panel dst)
        {
            if (_cmpSyncingScroll) return;
            _cmpSyncingScroll = true;
            try
            {
                // AutoScrollPosition.Y 는 get 시 음수, set 시 양수
                int srcY = -src.AutoScrollPosition.Y;
                if (dst.VerticalScroll.Maximum >= srcY)
                {
                    dst.AutoScrollPosition = new Point(0, srcY);
                    dst.Invalidate();
                }
            }
            finally { _cmpSyncingScroll = false; }
        }

        private void CmpPaintColumn(Graphics g, LogAnalyzer.Controls.BPanel panel, List<CmpRow> rows, List<(Rectangle, int)> hits, string header, Color accent)
        {
            Theme.Fast(g);
            g.FillRectangle(Theme.BrBgDark, panel.ClientRectangle);
            int sy = panel.AutoScrollPosition.Y, y = 6 + sy, w = panel.Width - 12;
            g.DrawString(header, Theme.FBold, Theme.Br(accent), 8, y); y += 18;
            hits.Clear();
            if (hits.Capacity < rows.Count) hits.Capacity = rows.Count; // 재할당 방지
            if (_cmpTmplIdx < 0)
            { g.DrawString("대상 미선택 — 좌측 카드 클릭", Theme.FSmall, Theme.BrFaint, 8, y);
                panel.AutoScrollMinSize = new Size(0, y - sy + 30);
                return; }
            if (rows.Count == 0)
            { string emptyMsg;
                bool isASide = header.StartsWith("A");
                if (isASide)
                    emptyMsg = (_okStats != null && _okStats.OkCount == 0) ? "해당 패턴 없음 — 성공 사이클 0건" : "성공 사이클 미선택";
                else
                    emptyMsg = _cmpFailIdx < 0 ? "실패 사이클 미선택" : "사이클 비어있음";
                g.DrawString(emptyMsg, Theme.FSmall, Theme.BrFaint, 8, y);
                panel.AutoScrollMinSize = new Size(0, y - sy + 30);
                return; }
            int rowH = 20;
            // viewport culling — 화면 밖 행은 렌더만 스킵
            //   hits 는 rows 와 인덱스 정합을 유지해야 하므로 culled 행도 Empty rect 로 Add
            int viewTop = -sy;
            int viewBot = viewTop + panel.ClientSize.Height;
            int cullTop = viewTop - rowH * 2;
            int cullBot = viewBot + rowH * 2;

            // ── Y 좌표는 CmpSyncRowY 에서 전역 동기화되어 각 row.Ry 에 저장됨 ──
            int drawCount = 0;
            for (int i = 0; i < rows.Count; i++)
            {
                var r = rows[i];
                if (r.Ry + rowH < cullTop || r.Ry > cullBot)
                {
                    // culled — 히트 자리만 비워둠 (인덱스 정합 유지)
                    hits.Add((Rectangle.Empty, r.EntryId));
                    continue;
                }
                int ry = r.Ry + sy;
                CmpDrawRow(g, r, ry, w, rowH, hits);
                drawCount++;
            }
            if (drawCount == 0)
            { g.DrawString("(표시할 행 없음)", Theme.FSmall, Theme.BrFaint, 8, y + 10); }

            // 스크롤 영역: CmpSyncRowY 에서 계산한 _cmpTotalH 사용
            int contentBottom = (6 + 18) + _cmpTotalH + 16;
            panel.AutoScrollMinSize = new Size(0, contentBottom);
        }

        private void CmpDrawRow(Graphics g, CmpRow r, int ry, int w, int rowH, List<(Rectangle, int)> hits)
        {
            // 색상 우선순위 — 스텝(초록 Bold) > PayloadMatch(보라) > 기본(회색)
                Color fg; Font fn = Theme.FSmall;
            if (r.IsStep) { fg = Theme.Green; fn = Theme.FBold; }
            else if (r.PayloadMatch) fg = Theme.Purple;
            else fg = Theme.TextDim;

            var rect = new Rectangle(4, ry, w - 4, rowH - 2);
            hits.Add((rect, r.EntryId));
            // 배경 우선순위:
            //  - 스텝 행: 스텝(초록) 배경만. 다른 배경 모두 무시 (스텝 UI 우선)
            //  - 비-스텝 행: 에러/타임아웃초과(빨강) > 일치(보라) > 기본(회색 옅음)
            if (r.IsStep)
            {
                g.FillRectangle(Theme.Br(Theme.A(Theme.Green, 30)), rect);
            }
            else
            {
                if ((r.IsError || r.OverTimeout) && _bgErrOn) g.FillRectangle(Theme.Br(Theme.A(Theme.Red, 60)), rect);
                else if (r.PayloadMatch && _bgMatchOn) g.FillRectangle(Theme.Br(Theme.A(Theme.Purple, 55)), rect);
                else g.FillRectangle(Theme.Br(Theme.A(Theme.Border, 12)), rect);
            }
            // 보라 매칭 행만 호버 하이라이트 — 스텝/미매칭은 배경 변경 X
            if (_cmpHoverKey != null && r.PayloadMatch && r.MatchKey == _cmpHoverKey)
            {
                g.FillRectangle(Theme.Br(Theme.A(Theme.Accent, 45)), rect);
                using (var pen = new Pen(Theme.A(Theme.Accent, 200), 2))
                { g.DrawLine(pen, rect.Left, rect.Top, rect.Left, rect.Bottom);
                    g.DrawLine(pen, rect.Right, rect.Top, rect.Right, rect.Bottom); }
            }
            // 좌측 dot
            g.FillEllipse(Theme.Br(fg), 8, ry + 5, 5, 5);
            // +Xms 표기 통일 — 항상 "+" 접두 + 정수 ms
            //   기존: 0ms 만 "   0ms" (공백 3개) → 양수 "+3ms" 와 X 위치 미세 차이
            // 모두 "+0ms" / "+3ms" 형태로 통일
            {
                string msText = "+" + ((int)Math.Max(0, r.OffsetMs)).ToString() + "ms";
                // MsColor 기반 — 0=파랑, 1=주황(중간TO후), 2=빨강(끝TO후)
                Brush msBr = r.MsColor == 2 ? Theme.BrRed
                           : r.MsColor == 1 ? Theme.BrOrange
                           : r.OverTimeout ? Theme.BrRed
                           : Theme.BrAccent;
                g.DrawString(msText, Theme.FMonoS, msBr, 16, ry);
            }
            // 고정 X 슬롯 — StepIdx "[N]" 과 일치 마커 "=" 는 독립 슬롯을 차지
            //   → EventType 은 항상 같은 X 에서 시작 (PayloadMatch 유무와 무관)
            const int xStepSlot = 68;  // "[N]" 슬롯 시작
            const int wStepSlot = 22;
            const int xEqSlot   = 90;  // "=" 슬롯 시작
            const int wEqSlot   = 12;
            const int xType     = 102; // EventType 시작 (고정)
            const int xPayload  = 222; // Payload 시작 (고정) = xType + 120
            if (r.IsStep && r.StepIdx >= 0)
                g.DrawString("[" + (r.StepIdx + 1) + "]", Theme.FSmallB, Theme.Br(Theme.Green), xStepSlot, ry);
            if (!r.IsStep && r.PayloadMatch)
                g.DrawString("=", Theme.FSmallB, Theme.Br(Theme.Purple), xEqSlot, ry);
            // EventType
            g.DrawString(r.Type, fn, Theme.Br(fg), xType, ry);
            // Payload — 스텝 행은 페이로드 텍스트 생략 (스텝 UI 우선)
            if (!r.IsStep)
            {
                string p = r.Payload ?? "";
                int maxW = w - xPayload - 4;
                if (maxW < 30) maxW = 30;
                int msW = TextRenderer.MeasureText(p, Theme.FSmall, Size.Empty, TextFormatFlags.NoPadding).Width;
                if (msW > maxW && p.Length > 0)
                { int cut = Math.Max(4, (int)((long)p.Length * maxW / msW) - 2);
                    if (cut < p.Length) p = p.Substring(0, cut) + "..."; }
                TextRenderer.DrawText(g, p, Theme.FSmall, new Point(xPayload, ry), Theme.TextDim, TextFormatFlags.NoPadding);
            }
        }

        private void CmpHoverTip(LogAnalyzer.Controls.BPanel panel, List<CmpRow> rows, List<(Rectangle r, int entryId)> hits, MouseEventArgs e)
        {
            for (int i = 0; i < hits.Count && i < rows.Count; i++)
            { var rr = hits[i].r; // 이미 패널 좌표 (Paint 시점 sy 적용됨)
                if (rr.Contains(e.Location))
                {
                    var r = rows[i];
                    int hash = (i + 1) * 131 + (r.PayloadMatch ? 1 : 0);
                    if (hash == _cmpHoverRowHash) return;
                    _cmpHoverRowHash = hash;
                    // 보라 매칭 행만 양쪽 하이라이트 — 스텝/미매칭은 툴팁만
                    string newHoverKey = null;
                    if (r.PayloadMatch && !string.IsNullOrEmpty(r.MatchKey))
                        newHoverKey = r.MatchKey;
                    if (newHoverKey != _cmpHoverKey)
                    {
                        _cmpHoverKey = newHoverKey;
                        _cmpLeft.Invalidate(); _cmpRight.Invalidate();
                    }
                    // 상세 툴팁 — 어디와 어디가 연결되는지 명시
                    bool isASide = (rows == _cmpRowsA);
                    string sideLabel = isASide ? "A(성공)" : "B(실패)";
                    string otherLabel = isASide ? "B(실패)" : "A(성공)";
                    int thisOrdinal = i + 1; // 1-base
                    var otherRows = isASide ? _cmpRowsB : _cmpRowsA;
                    int otherIdx = r.OtherRowIdx;
                    string tip;
                    if (r.IsStep)
                    {
                        tip = $"[{sideLabel} {thisOrdinal}행]  {r.Type}  ·  스텝 {r.StepIdx + 1}";
                        if (otherIdx >= 0 && otherIdx < otherRows.Count)
                            tip += $"\n↔  [{otherLabel} {otherIdx + 1}행] 의 같은 스텝과 연결";
                    }
                    else if (r.PayloadMatch && otherIdx >= 0 && otherIdx < otherRows.Count)
                    {
                        tip = $"[{sideLabel} {thisOrdinal}행]  {r.Type}  ·  일치\n"
                            + $"payload: {r.Payload}\n"
                            + $"↔  [{otherLabel} {otherIdx + 1}행] 와 완전 동일";
                    }
                    else if (otherIdx >= 0 && otherIdx < otherRows.Count)
                    {
                        // 같은 MatchKey 존재하지만 payload 불일치
                        var opRow = otherRows[otherIdx];
                        tip = $"[{sideLabel} {thisOrdinal}행]  {r.Type}  ·  불일치\n"
                            + $"이 쪽 payload:\n  {r.Payload}\n\n"
                            + $"[{otherLabel} {otherIdx + 1}행] payload:\n  {opRow.Payload}";
                    }
                    else
                    {
                        tip = $"[{sideLabel} {thisOrdinal}행]  {r.Type}  ·  상대 측에 없음\n"
                            + $"payload: {r.Payload}";
                    }
                    _cmpTip.Show(tip, panel, e.X + 14, e.Y + 14, 8000);
                    return;
                } }
            if (_cmpHoverRowHash != 0) { _cmpHoverRowHash = 0; _cmpTip.Hide(panel); }
            if (_cmpHoverKey != null) { _cmpHoverKey = null; _cmpLeft.Invalidate(); _cmpRight.Invalidate(); }
        }

        private void CmpDblClick(LogAnalyzer.Controls.BPanel panel, List<(Rectangle r, int entryId)> hits, MouseEventArgs e)
        {
            for (int i = 0; i < hits.Count; i++)
            { var rr = hits[i].r; // 이미 패널 좌표
                if (rr.Contains(e.Location))
                {
                    // 가상 행(전체 패턴 집계)은 이동 불가 — EntryId >= 0 인 경우에만
                    if (hits[i].entryId >= 0) NavigateToEntry?.Invoke("merged", hits[i].entryId);
                    return;
                } }
        }

        // ═══════════════════════════════════════════════════════
        // ① 핸드셰이크 패널
        // ═══════════════════════════════════════════════════════
        private void PaintSeq(object s, PaintEventArgs pe)
        {
            var g = pe.Graphics; Theme.HQ(g); g.Clear(Theme.BgDark); if (_a == null) return;
            int sy = _pSeq.AutoScrollPosition.Y, y = 10 + sy, w = _pSeq.ClientSize.Width - 20;
            _seqSumHits.Clear();
            // viewport culling — 가시 영역만 그림
            int viewTop = -sy;                  // 스크롤된 뷰포트 최상단 (컨텐츠 기준)
            int viewBot = viewTop + _pSeq.ClientSize.Height;
            // 약간 여유 (스크롤 바로 다음 카드 미리 그림)
            int cullTop = viewTop - 40;
            int cullBot = viewBot + 40;

            if (_a.SeqSummaries.Count == 0)
            { Theme.Card(g, 10, y, w, 50); g.DrawString("등록된 시퀀스 템플릿 없음", Theme.FNorm, Theme.BrMuted, 24, y + 16); y += 66; }
            else
            { for (int i = 0; i < _a.SeqSummaries.Count; i++)
                { var sm = _a.SeqSummaries[i]; bool hov = i == _hovSum && _hovIssue < 0;
                    int failShow = Math.Min(sm.Failures.Count, _maxRowsSeq);
                    bool noSeq = sm.Status == "NoSequence";
                    bool hasStepTo = sm.Template.StepTimeoutsMs != null && sm.Template.StepTimeoutsMs.Count > 0;
                    // noSeq 카드는 missing 단계 텍스트가 길 수 있어 미리 측정
                    List<string> missingNoSeq = null;
                    int noSeqMissH = 0;
                    if (noSeq)
                    { missingNoSeq = new List<string>();
                        foreach (var st in sm.Template.Steps)
                        { int cv; if (!_a.TypeCounts.TryGetValue(st, out cv) || cv == 0) missingNoSeq.Add(st); }
                        // 줄당 약 14px, 최대 폭에 들어가지 않으면 줄바꿈 (간단 측정 — 라인당 글자수 추정)
                        string missAll = "없는 단계: " + string.Join(", ", missingNoSeq);
                        int cardW = _pSeq.ClientSize.Width - 20;
                        int charPerLine = Math.Max(10, (cardW - 28) / 7); // 7px 평균 글자 폭
                        int lines = Math.Max(1, (missAll.Length + charPerLine - 1) / charPerLine);
                        noSeqMissH = lines * 14;
                    }
                    // 판정 배지 공간 (이슈 있을 때만)
                    int badgeH = (!noSeq && sm.IssueCycles > 0) ? 18 : 0;
                    int baseH = noSeq ? (54 + noSeqMissH + 8) : ((hasStepTo ? 108 : 94) + badgeH);
                    int cardH = baseH + (failShow > 0 ? failShow * 17 + 18 + (sm.Failures.Count > failShow ? 14 : 0) : 0);
                    // viewport culling — 카드 전체가 뷰포트 밖이면 렌더/히트 스킵
                    //   y 는 스크롤 적용된 패널 좌표, 컨텐츠 y 는 (y - sy)
                    int contentY = y - sy;
                    if (contentY + cardH < cullTop || contentY > cullBot)
                    {
                        y += cardH + 8;
                        continue;
                    }
                    Color sc = noSeq ? Theme.TextFaint
                             : sm.Severity == "High" ? Theme.Red
                             : sm.Severity == "Medium" ? Theme.Orange
                             : sm.IssueCycles > 0 ? Theme.Yellow
                             : Theme.Green;
                    Theme.Card(g, 10, y, w, cardH);
                    if (hov) g.FillRectangle(Theme.Br(Theme.A(Theme.Accent, 10)), 10, y, w, cardH);
                    using (var pill = Theme.RRect(11, y + 4, 4, cardH - 8, 2)) g.FillPath(Theme.Br(sc), pill);

                    string stat = noSeq ? "시퀀스 없음" : $"{sm.TotalCycles}사이클";
                    int statW = TextRenderer.MeasureText(stat, Theme.FSmallB, Size.Empty, TextFormatFlags.NoPadding).Width;
                    int statX = 10 + w - statW - 8;
                    // 상단 우측 라벨 색 변경 — TextFaint → Accent (잘 보이게)
                    TextRenderer.DrawText(g, stat, Theme.FSmallB, new Point(statX, y + 8), Theme.Accent, TextFormatFlags.NoPadding);
                    // scope 라벨
                    string scopeStr2 = $"[{sm.Template.Scope}]";
                    int scW2 = TextRenderer.MeasureText(scopeStr2, Theme.FSmallB, Size.Empty, TextFormatFlags.NoPadding).Width;
                    int scopeX2 = statX - scW2 - 8;
                    TextRenderer.DrawText(g, scopeStr2, Theme.FSmallB, new Point(scopeX2, y + 8), Theme.Yellow, TextFormatFlags.NoPadding);
                    int nameMaxW2 = scopeX2 - 24 - 6;
                    string nm = sm.Template.Name;
                    int nmmW = TextRenderer.MeasureText(nm, Theme.FBold, Size.Empty, TextFormatFlags.NoPadding).Width;
                    if (nmmW > nameMaxW2 && nm.Length > 0)
                    { int approx = Math.Max(4, (int)((long)nm.Length * nameMaxW2 / nmmW) - 2);
                        if (approx < nm.Length) nm = nm.Substring(0, approx) + "..."; }
                    TextRenderer.DrawText(g, nm, Theme.FBold, new Point(24, y + 6), Theme.Text, TextFormatFlags.NoPadding);

                    _seqSumHits.Add((y - sy, cardH, i, -1));

                    // 단계 표시
                    string steps = string.Join(" → ", sm.Template.Steps);
                    int stepsMW = TextRenderer.MeasureText(steps, Theme.FSmall, Size.Empty, TextFormatFlags.NoPadding).Width;
                    int stepsMaxW = w - 24 - 8;
                    if (stepsMW > stepsMaxW && steps.Length > 0)
                    { int approx = Math.Max(4, (int)((long)steps.Length * stepsMaxW / stepsMW) - 2);
                        if (approx < steps.Length) steps = steps.Substring(0, approx) + "..."; }
                    g.DrawString(steps, Theme.FSmall, Theme.BrDim, 24, y + 24);

                    // 타임아웃 정보 (전체 · 단계별 한 줄) + OK 통계
                    if (!noSeq)
                    {
                        // 한 줄에 전체+단계별 통합
                        string toInfo = $"전체 {Theme.FmtDur(sm.Template.MaxDurationMs)}";
                        if (hasStepTo)
                        {
                            string stepStr = string.Join(" + ", sm.Template.StepTimeoutsMs.Select(x => Theme.FmtDur(x)));
                            toInfo += $" · 단계: {stepStr}";
                        }
                        if (toInfo.Length > 70) toInfo = toInfo.Substring(0, 70) + "...";
                        g.DrawString(toInfo, Theme.FSmall, Theme.BrFaint, 24, y + 40);
                        // OK 사이클 통계
                        if (sm.OkSampledCount > 0)
                        {
                            string okStat = $"평균: {Theme.FmtDur(sm.OkAvgMs)}, 최대: {Theme.FmtDur(sm.OkMaxMs)}, 최소: {Theme.FmtDur(sm.OkMinMs)}";
                            if (okStat.Length > 70) okStat = okStat.Substring(0, 70) + "...";
                            g.DrawString(okStat, Theme.FSmall, Theme.BrFaint, 24, y + 54);
                        }
                        else
                        {
                            g.DrawString("(OK 사이클 없음)", Theme.FSmall, Theme.BrFaint, 24, y + 54);
                        }
                    }

                    if (noSeq)
                    { g.DrawString("등록된 단계 중 일부가 로그에 전혀 없음", Theme.FSmall, Theme.BrFaint, 24, y + 42);
                        // missing 단계를 카드 폭 안에서 wrap 그리기
                        string miss = "없는 단계: " + string.Join(", ", missingNoSeq);
                        int cardW = w;
                        int avail = cardW - 28;
                        int charPerLine = Math.Max(10, avail / 7);
                        int lineY = y + 56;
                        int pos = 0;
                        while (pos < miss.Length)
                        { int take = Math.Min(charPerLine, miss.Length - pos);
                            g.DrawString(miss.Substring(pos, take), Theme.FSmallB, Theme.Br(Theme.Orange), 24, lineY);
                            lineY += 14; pos += take; }
                    }
                    else
                    {
                        int by = y + (hasStepTo ? 72 : 58);
                        g.DrawString("정상", Theme.FSmall, Theme.BrMuted, 24, by);
                        int okCycles = sm.TotalCycles - sm.IssueCycles;
                        g.DrawString(okCycles.ToString("N0"), Theme.FBold, Theme.BrText, 62, by);
                        g.DrawString("이슈", Theme.FSmall, Theme.BrMuted, 110, by);
                        g.DrawString(sm.IssueCycles.ToString("N0"), Theme.FBold, Theme.Br(sm.IssueCycles > 0 ? Theme.Red : Theme.TextDim), 146, by);
                        // 불량률 라벨 + 값
                        g.DrawString("불량률", Theme.FSmall, Theme.BrMuted, 190, by);
                        string ratio = sm.TotalCycles > 0 ? $"{(sm.IssueCycles * 100.0 / sm.TotalCycles):F1}%" : "0%";
                        g.DrawString(ratio, Theme.FSmallB, Theme.Br(sm.IssueCycles > 0 ? sc : Theme.TextDim), 232, by);
                        by += 18;
                        // 중복 summary 라벨 제거 ("N/M 사이클에 이슈" 는 정상/이슈/불량률과 중복)
                        // 판정별 카운트 배지
                        if (sm.IssueCycles > 0)
                        {
                            int cTermTO = 0, cStepTO = 0, cNoResp = 0, cMidMiss = 0;
                            foreach (var fx in sm.Failures)
                            {
                                switch (fx.Kind)
                                {
                                    case "TerminalTimeout": cTermTO++; break;
                                    case "StepTimeout": cStepTO++; break;
                                    case "NoResponse": case "Aborted": cNoResp++; break;
                                    case "MiddleMissing": case "Missing": cMidMiss++; break;
                                }
                            }
                            by += 16;
                            int bx = 24;
                            Action<string, int, Color> drawBadge = (lbl, cnt, col) =>
                            {
                                if (cnt <= 0) return;
                                string txt = $"{lbl} {cnt}";
                                int tw = TextRenderer.MeasureText(txt, Theme.FXSmall, Size.Empty, TextFormatFlags.NoPadding).Width + 10;
                                using (var p = Theme.RRect(bx, by, tw, 14, 3)) { g.FillPath(Theme.Br(Theme.A(col, 30)), p); g.DrawPath(Theme.Pn(Theme.A(col, 60)), p); }
                                g.DrawString(txt, Theme.FXSmall, Theme.Br(col), bx + 5, by + 1);
                                bx += tw + 4;
                            };
                            drawBadge("끝TO", cTermTO, Theme.Red);
                            drawBadge("미응답", cNoResp, Theme.Red);
                            drawBadge("단계TO", cStepTO, Theme.Orange);
                            drawBadge("누락", cMidMiss, Theme.Orange);
                        }
                    }

                    // 실패 상세 리스트
                    if (failShow > 0)
                    {
                        int fy = y + baseH;
                        g.DrawString("이슈 사이클 (더블클릭→이동)", Theme.FSmall, Theme.BrMuted, 24, fy);
                        fy += 15;
                        for (int k = 0; k < failShow; k++)
                        {
                            var f = sm.Failures[k]; bool fhov = (i == _hovSum && k == _hovIssue);
                            if (fhov) g.FillRectangle(Theme.Br(Theme.A(Theme.Accent, 22)), 22, fy, w - 26, 15);
                            // 판정별 색상 — 빨강(끝 TO / 미응답), 주황(중간 TO / 누락), 기본 노랑(Interrupt 등)
                            Color fc;
                            switch (f.Kind)
                            {
                                case "TerminalTimeout":
                                case "NoResponse":
                                case "Missing":   // 구형 호환
                                    fc = Theme.Red; break;
                                case "StepTimeout":
                                case "MiddleMissing":
                                case "Aborted":   // 구형 호환
                                    fc = Theme.Orange; break;
                                default:
                                    fc = Theme.Yellow; break;
                            }
                            g.FillRectangle(Theme.Br(fc), 26, fy + 5, 5, 5);
                            string cn = $"#{f.CycleNum}";
                            g.DrawString(cn, Theme.FSmallB, Theme.Br(fc), 36, fy);
                            // 고정 X 정렬 — Kind/Time/Detail 열의 시작 X 가 모든 행에서 동일
                            // Time → Detail 간격 확대 (10 → 20px)
                            const int xKind = 76;
                            const int wKind = 42;   // "단계TO" 여유 포함
                            const int xTime = xKind + wKind + 6;    // 124
                            const int wTime = 62;   // "HH:mm:ss.fff" FMonoS 기준
                            const int xDet  = xTime + wTime + 20;   // 206
                            // 실패 유형 라벨 (끝TO / 미응답 / 단계TO / 누락)
                            string kindLbl;
                            switch (f.Kind)
                            {
                                case "TerminalTimeout": kindLbl = "끝TO"; break;
                                case "NoResponse": case "Aborted": kindLbl = "미응답"; break;
                                case "StepTimeout": kindLbl = "단계TO"; break;
                                case "MiddleMissing": case "Missing": kindLbl = "누락"; break;
                                default: kindLbl = "기타"; break;
                            }
                            g.DrawString(kindLbl, Theme.FSmallB, Theme.Br(fc), xKind, fy);
                            g.DrawString(f.TimeText, Theme.FMonoS, Theme.BrAccent, xTime, fy);
                            // Detail 에서 "(>숫자ms)" 후행 제거
                            string det = f.Detail ?? "";
                            det = System.Text.RegularExpressions.Regex.Replace(det, @"\s*\([>≥]?[^()]*?\)\s*$", "").TrimEnd();
                            int detMaxW = w - xDet - 8;
                            int detW = TextRenderer.MeasureText(det, Theme.FSmall, Size.Empty, TextFormatFlags.NoPadding).Width;
                            if (detW > detMaxW && det.Length > 0)
                            { int cut = Math.Min(det.Length, Math.Max(8, (int)((long)det.Length * detMaxW / detW) - 2));
                                det = det.Substring(0, cut) + "..."; }
                            g.DrawString(det, Theme.FSmall, Theme.BrDim, xDet, fy);
                            _seqSumHits.Add((fy - sy, 15, i, k));
                            fy += 17;
                        }
                        if (sm.Failures.Count > failShow)
                            g.DrawString($"… 외 {sm.Failures.Count - failShow}건 (표시 한도)", Theme.FXSmall, Theme.BrFaint, 36, fy);
                    }

                    y += cardH + 8;
                } }

            _pSeq.AutoScrollMinSize = new Size(0, y - sy + 10);
        }

        private void SeqMM(object s, MouseEventArgs e)
        { if (_a == null) return; int sy = _pSeq.AutoScrollPosition.Y;
            int newSum = -1, newIssue = -1;
            foreach (var ht in _seqSumHits)
            { int top = ht.y + sy;
                if (e.Y >= top && e.Y < top + ht.h)
                { if (ht.failIdx >= 0) { newSum = ht.sumIdx; newIssue = ht.failIdx; break; }
                    else if (newSum < 0) newSum = ht.sumIdx; } }
            if (newSum != _hovSum || newIssue != _hovIssue)
            { _hovSum = newSum; _hovIssue = newIssue;
                _pSeq.Cursor = newSum >= 0 ? Cursors.Hand : Cursors.Default; _pSeq.Invalidate(); } }

        private void SeqClick(object s, MouseEventArgs e)
        {
            if (e.Button != MouseButtons.Left) return;
            if (_a == null || _hovSum < 0 || _hovSum >= _a.SeqSummaries.Count) return;
            var sm = _a.SeqSummaries[_hovSum];
            if (sm.Failures == null || sm.Failures.Count == 0) return;
            int failIdx = _hovIssue >= 0 ? _hovIssue : 0;
            SelectCompareSeq(_hovSum, failIdx);
        }

        private void SeqDbl(object s, MouseEventArgs e)
        { if (_a == null || _hovSum < 0 || _hovSum >= _a.SeqSummaries.Count) return;
            if (_hovIssue < 0) return;
            var sm = _a.SeqSummaries[_hovSum];
            if (_hovIssue >= sm.Failures.Count) return;
            var f = sm.Failures[_hovIssue];
            if (f.RelatedIds != null && f.RelatedIds.Count > 0 && NavigateToEntries != null)
            { NavigateToEntries("merged", f.RelatedIds); return; }
            NavigateToEntry?.Invoke("merged", f.EntryId); }

        private void SeqRight(object s, MouseEventArgs e)
        { if (e.Button != MouseButtons.Right || _a == null || _hovSum < 0 || _hovSum >= _a.SeqSummaries.Count) return;
            var sm = _a.SeqSummaries[_hovSum];
            int tid = -1;
            int sumI = _hovSum, issueI = _hovIssue;
            if (_hovIssue >= 0 && _hovIssue < sm.Failures.Count) tid = sm.Failures[_hovIssue].EntryId;
            else { tid = sm.FirstStartEntryId; if (sm.Failures.Count > 0) issueI = 0; }
            ShowEntryMenu(_pSeq, e.Location, tid, "템플릿: " + sm.Template.Name,
                () => { if (issueI >= 0) SelectCompareSeq(sumI, issueI); }); }
        // ═══════════════════════════════════════════════════════
        private void ShowEntryMenu(Control owner, Point loc, int entryId, string title, Action openCompareAction = null)
        {
            LogEntry target = null;
            if (entryId >= 0 && _e != null) for (int i = 0; i < _e.Count; i++) if (_e[i].Id == entryId) { target = _e[i]; break; }

            var menu = new ContextMenuStrip { BackColor = Theme.BgElevated, ForeColor = Theme.Text, Font = Theme.FNorm, ShowImageMargin = false };
            menu.Renderer = new ToolStripProfessionalRenderer(new LogAnalyzer.DarkColorTable());
            if (title != null) { var hdr = new ToolStripMenuItem(title) { Enabled = false, ForeColor = Theme.Accent, Font = Theme.FBold }; menu.Items.Add(hdr); menu.Items.Add(new ToolStripSeparator()); }

            if (openCompareAction != null)
            {
                var cmp = new ToolStripMenuItem("→ 사이클 비교하기") { ForeColor = Theme.Accent };
                cmp.Click += (s2, e2) => openCompareAction();
                menu.Items.Add(cmp);
                menu.Items.Add(new ToolStripSeparator());
            }

            if (target != null)
            {
                var nav = new ToolStripMenuItem("머지로그에서 원본 보기");
                nav.Click += (s2, e2) => NavigateToEntry?.Invoke("merged", target.Id);
                menu.Items.Add(nav);

                menu.Items.Add(new ToolStripSeparator());
                var fSrc = new ToolStripMenuItem($"같은 Source만 보기  ({target.Source})");
                fSrc.Click += (s2, e2) => FilterByText?.Invoke(target.Source);
                menu.Items.Add(fSrc);
                var fEt = new ToolStripMenuItem($"같은 EventType만 보기  ({target.EventType})");
                fEt.Click += (s2, e2) => FilterByText?.Invoke(target.EventType);
                menu.Items.Add(fEt);
            }
            else if (openCompareAction == null)
            {
                var info = new ToolStripMenuItem("연결된 엔트리 없음") { Enabled = false };
                menu.Items.Add(info);
            }

            menu.Show(owner, loc);
        }
    }
}
