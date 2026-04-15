using System;using System.Collections.Generic;using System.Drawing;using System.Linq;using System.Windows.Forms;
namespace LogAnalyzer.Views
{
    public class ReplayView : Panel
    {
        private readonly LogAnalyzer.Controls.BPanel _timelineBar;
        private readonly Panel _detailContainer;
        // 5패널: 1=현재이벤트, 2=핸드셰이크, 3=시퀀스, 4=누적통계, 5=최근이벤트
        private readonly LogAnalyzer.Controls.BPanel _col1, _col2, _col3, _col4, _col5;
        private readonly LogAnalyzer.Controls.MButton _playBtn, _pauseBtn, _stopBtn, _stepBtn;
        private readonly TrackBar _speedSlider, _seekBar;
        private readonly Label _speedLbl, _posLbl, _eventLbl;
        private readonly LogAnalyzer.Controls.MButton _goMergedBtn;
        private List<LogEntry> _allEntries = new List<LogEntry>(), _e = new List<LogEntry>();
        private TimeSpan _min, _max; private double _range;
        private readonly Timer _playTimer = new Timer();
        private int _playIdx = 0; private bool _isPlaying = false;
        private Dictionary<string, int> _cumType = new Dictionary<string, int>(), _cumSrc = new Dictionary<string, int>();
        private List<LogEntry> _recentWin = new List<LogEntry>();
        private string _lastPayload = ""; private int _repeatCount = 0;
        private bool _skipGaps = true;
        private LogAnalyzer.Controls.MCheckBox _chkSkipGaps;
        public event Action<int> NavigateToMerged;
        public event Action<List<int>> NavigateToMergedMulti;

        // 룰 매칭 런타임 추적 — 정규식/에러 검사 카드용
        private class RuleHit
        {
            public string TimeText;
            public string Detail;       // 매칭된 페이로드 일부
            public int EntryId;         // 머지로그 이동용
        }
        private class RuleHitStat
        {
            public string Name;
            public string Pattern;
            public string PatternLower;   // 매칭 hot path 캐시 — ToLowerInvariant 매번 호출 방지
            public System.Text.RegularExpressions.Regex CompiledRegex; // 정규식 룰 캐시 — FindRuleDef 선형 스캔 방지
            public bool IsRegex;
            public bool IsError;
            public int HitCount;
            public List<RuleHit> RecentHits = new List<RuleHit>();
            public int LastFlashTick = 0;
            public Color LastFlashColor = Theme.Green;
        }
        // 정규식 룰만 (반짝임 초록), 에러 룰만 (반짝임 빨강) — 매 ResetRunStats 에서 LogParser.CustomEventRules 기준 재구성
        private List<RuleHitStat> _regexRules = new List<RuleHitStat>();
        private List<RuleHitStat> _errorRules = new List<RuleHitStat>();

        // UI 반짝임 끄기 옵션 (체크 시 깜빡임 비활성)
        private LogAnalyzer.Controls.MCheckBox _chkNoFlashRegex, _chkNoFlashErr;
        public ReplayView()
        {
            Dock = DockStyle.Fill; BackColor = Theme.BgDark;
            var topBar = new LogAnalyzer.Controls.BPanel { Dock = DockStyle.Top, Height = 34, BackColor = Theme.BgPanel };
            topBar.Paint += (s, e) => { e.Graphics.DrawLine(Theme.PnSub, 0, 33, topBar.Width, 33); };
            _playBtn = new LogAnalyzer.Controls.MButton { Text = "▶재생", Size = new Size(60, 22), Location = new Point(8, 5), IsFilled = true, AccentColor = Theme.Green }; _playBtn.Click += (s, e) => Play();
            _pauseBtn = new LogAnalyzer.Controls.MButton { Text = "⏸일시정지", Size = new Size(60, 22), Location = new Point(72, 5), IsFilled = true, AccentColor = Theme.Yellow, Visible = false }; _pauseBtn.Click += (s, e) => Pause();
            _stopBtn = new LogAnalyzer.Controls.MButton { Text = "■멈춤", Size = new Size(60, 22), Location = new Point(136, 5), IsFilled = true, AccentColor = Theme.Red }; _stopBtn.Click += (s, e) => Stop();
            _stepBtn = new LogAnalyzer.Controls.MButton { Text = "→다음", Size = new Size(60, 22), Location = new Point(200, 5), IsFilled = true }; _stepBtn.Click += (s, e) => Step();
            // 이벤트 간 지연(ms) 단위 — 10 ~ 10000, 기본 100ms. 값 그대로 Timer.Interval 에 사용.
            _speedSlider = new TrackBar { Minimum = 1, Maximum = 10000, Value = 100, TickFrequency = 500, Width = 200, Location = new Point(266, 2), Height = 22, BackColor = Theme.BgPanel };
            _speedSlider.Scroll += (s, e) => { ApplyPlaySpeed(); };
            _speedLbl = new Label { Text = "100ms", ForeColor = Theme.Accent, Font = Theme.FSmallB, AutoSize = true, Location = new Point(464, 9), BackColor = Color.Transparent };
            _chkSkipGaps = new LogAnalyzer.Controls.MCheckBox { Label = "갭 건너뛰기", Size = new Size(100, 22), Location = new Point(544, 6), Checked = true };
            _chkSkipGaps.CheckedChanged += (s, e) => { _skipGaps = _chkSkipGaps.Checked; };
            _posLbl = new Label { Text = "0 / 0", ForeColor = Theme.TextDim, Font = Theme.FMono, AutoSize = true, Location = new Point(670, 9), BackColor = Color.Transparent };
            _seekBar = new TrackBar { Minimum = 0, Maximum = 100, Value = 0, Height = 22, TickStyle = TickStyle.None, BackColor = Theme.BgPanel, Location = new Point(840, 4), Width = 530, Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right };
            _seekBar.Scroll += (s, e) => SeekTo(_seekBar.Value);
            topBar.Controls.AddRange(new Control[] { _playBtn, _pauseBtn, _stopBtn, _stepBtn, _speedSlider, _speedLbl, _chkSkipGaps, _posLbl, _seekBar });
            topBar.Resize += (s, e) => { int newW = topBar.Width - _seekBar.Left - 10; if (newW > 100) _seekBar.Width = newW; };
            _eventLbl = new Label { Dock = DockStyle.Top, Height = 24, BackColor = Theme.BgElevated, ForeColor = Theme.Accent, Font = Theme.FMono, TextAlign = ContentAlignment.MiddleLeft, Padding = new Padding(10, 0, 0, 0) };
            _timelineBar = new LogAnalyzer.Controls.BPanel { Dock = DockStyle.Fill, BackColor = Theme.BgDark }; _timelineBar.Paint += PaintTL;
            _detailContainer = new Panel { Dock = DockStyle.Bottom, Height = 320, BackColor = Theme.BgPanel };
            _col1 = new LogAnalyzer.Controls.BPanel { AutoScroll = true, BackColor = Theme.BgPanel };
            _col2 = new LogAnalyzer.Controls.BPanel { AutoScroll = true, BackColor = Theme.BgPanel };
            _col3 = new LogAnalyzer.Controls.BPanel { AutoScroll = true, BackColor = Theme.BgPanel };
            _col4 = new LogAnalyzer.Controls.BPanel { AutoScroll = true, BackColor = Theme.BgPanel };
            _col5 = new LogAnalyzer.Controls.BPanel { AutoScroll = true, BackColor = Theme.BgPanel };
            _col1.Paint += PC1; _col2.Paint += PC2; _col3.Paint += PC3; _col4.Paint += PC4; _col5.Paint += PC5;
            _col2.MouseDoubleClick += Col2DblClick; _col3.MouseDoubleClick += Col3DblClick;
            _col2.MouseMove += Col2Move; _col2.MouseLeave += (s, e) => { if (_hovRegexHit >= 0 || _hovRegexCard >= 0) { _hovRegexHit = -1; _hovRegexCard = -1; _col2.Invalidate(); } };
            _col3.MouseMove += Col3Move; _col3.MouseLeave += (s, e) => { if (_hovErrorHit >= 0 || _hovErrorCard >= 0) { _hovErrorHit = -1; _hovErrorCard = -1; _col3.Invalidate(); } };
            // 반짝임 끄기 옵션 (체크 시 카드 깜빡임 비활성화)
            // 반짝임 끄기 — 정규식/에러 카드 각각 (헤더 우측, 스크롤바와 안 겹치게 18px 안쪽)
            _chkNoFlashRegex = new LogAnalyzer.Controls.MCheckBox { Label = "반짝임 끄기", Size = new Size(110, 22), Location = new Point(4, 6), Anchor = AnchorStyles.Top | AnchorStyles.Right, Checked = false };
            _chkNoFlashRegex.CheckedChanged += (s, e) => { _col2.Invalidate(); };
            _col2.Controls.Add(_chkNoFlashRegex);
            _chkNoFlashErr = new LogAnalyzer.Controls.MCheckBox { Label = "반짝임 끄기", Size = new Size(110, 22), Location = new Point(4, 6), Anchor = AnchorStyles.Top | AnchorStyles.Right, Checked = false };
            _chkNoFlashErr.CheckedChanged += (s, e) => { _col3.Invalidate(); };
            _col3.Controls.Add(_chkNoFlashErr);
            _col2.Resize += (s, e) => { _chkNoFlashRegex.Location = new Point(_col2.Width - _chkNoFlashRegex.Width - 8, 6); };
            _col3.Resize += (s, e) => { _chkNoFlashErr.Location = new Point(_col3.Width - _chkNoFlashErr.Width - 8, 6); };
            _goMergedBtn = new LogAnalyzer.Controls.MButton { Text = "▶ 머지로그로 이동", Size = new Size(140, 26), Location = new Point(4, 4), IsFilled = true, AccentColor = Theme.Blue, Anchor = AnchorStyles.Top | AnchorStyles.Right };
            _col1.Controls.Add(_goMergedBtn); _goMergedBtn.Click += (s, e) => { if (_playIdx > 0 && _playIdx <= _e.Count) NavigateToMerged?.Invoke(_e[_playIdx - 1].Id); };
            _detailContainer.Controls.AddRange(new Control[] { _col1, _col2, _col3, _col4, _col5 }); _detailContainer.Resize += (s, e) => LC();
            _playTimer.Interval = 1; ApplyPlaySpeed(); _playTimer.Tick += OnTick;
            Controls.Add(_timelineBar); Controls.Add(_eventLbl); Controls.Add(_detailContainer); Controls.Add(topBar);
            // 매 200ms 깜빡임 fade 갱신용
            var flashTimer = new Timer { Interval = 200 };
            flashTimer.Tick += (s, e) => {
                if (!_isPlaying) return;
                if (_chkNoFlashRegex == null || !_chkNoFlashRegex.Checked) _col2.Invalidate();
                if (_chkNoFlashErr == null || !_chkNoFlashErr.Checked) _col3.Invalidate();
            };
            flashTimer.Start();
        }
        private void ApplyPlaySpeed()
        { int ms = _speedSlider.Value; if (ms < 1) ms = 1; if (ms > 10000) ms = 10000;
            _stepIntervalMs = ms;
            // 배속: 1ms 틱당 로그시간 N ms 진행 → ×N 배속
            _speedLbl.Text = $"{ms}ms/tick"; }
        // 10ms 실제 틱당 진행시킬 "로그 시간"(ms). 슬라이더 값 그대로.
        private int _stepIntervalMs = 100;
        // 현재 시뮬레이션 로그 시계 (_min 기준 오프셋 ms)
        private double _simMs = 0;
        // 재생 중 페인트 쓰로틀링
        // Timer.Interval 보다 짧게 설정하면 빠른 재생에서 UI 가 끊김 → 동적 결정
        private int _lastPaintTick = 0;
        private int PaintThrottleMs => Math.Max(30, Math.Min(120, _stepIntervalMs / 2));
        private void InvalidateHeavyPanels()
        {
            int now = Environment.TickCount;
            if (_isPlaying && now - _lastPaintTick < PaintThrottleMs) return;
            _lastPaintTick = now;
            _timelineBar.Invalidate(); _col1.Invalidate(); _col2.Invalidate(); _col3.Invalidate(); _col4.Invalidate(); _col5.Invalidate();
        }
        private void InvalidateHeavyPanelsForce()
        { _lastPaintTick = Environment.TickCount;
            _timelineBar.Invalidate(); _col1.Invalidate(); _col2.Invalidate(); _col3.Invalidate(); _col4.Invalidate(); _col5.Invalidate(); }

        // 5패널 비율 2:3:3:2:1
        private void LC()
        {
            int w = _detailContainer.Width, h = _detailContainer.Height;
            int total = 2 + 3 + 3 + 2 + 1; // = 11
            int gap = 2;
            int avail = w - gap * 4;
            int u = avail / total;
            int x = 0;
            _col1.SetBounds(x, 0, u * 2, h); x += u * 2 + gap;
            _col2.SetBounds(x, 0, u * 3, h); x += u * 3 + gap;
            _col3.SetBounds(x, 0, u * 3, h); x += u * 3 + gap;
            _col4.SetBounds(x, 0, u * 2, h); x += u * 2 + gap;
            _col5.SetBounds(x, 0, w - x, h);
            _goMergedBtn.Location = new Point(_col1.Width - _goMergedBtn.Width - 6, 4);
        }
        public void LoadData(List<LogEntry> entries) { Stop(); _allEntries = entries ?? new List<LogEntry>(); _e = _allEntries; _tlSrcList = null; ResetRunStats(); IR(); }
        private void IR() { if(_e.Count>0){_min=_e[0].Time;_max=_e[_e.Count-1].Time;}else{_min=TimeSpan.Zero;_max=TimeSpan.FromHours(1);}
            _range=(_max-_min).TotalSeconds;if(_range<=0)_range=1;_seekBar.Maximum=Math.Max(1,_e.Count-1);_seekBar.Value=0;_playIdx=0;
            UP();InvalidateHeavyPanelsForce(); }
        private bool TP(string s,out TimeSpan ts) { ts=TimeSpan.Zero;if(string.IsNullOrWhiteSpace(s))return false;var p=s.Trim().Split(':');if(p.Length<2)return false;int h,m,sec=0;if(!int.TryParse(p[0],out h)||!int.TryParse(p[1],out m))return false;if(p.Length>=3)int.TryParse(p[2].Split('.')[0],out sec);ts=new TimeSpan(h,m,sec);return true; }
        private void Play() { if(_e.Count==0)return; if(_playIdx>=_e.Count-1){_playIdx=0;_simMs=0;ResetRunStats();} _isPlaying=true;_playBtn.Visible=false;_pauseBtn.Visible=true;_playTimer.Start(); }
        private void Pause() { _isPlaying=false;_playTimer.Stop();_playBtn.Visible=true;_pauseBtn.Visible=false; InvalidateHeavyPanelsForce(); }
        private void Stop() {
            _isPlaying=false;_playTimer.Stop();_playIdx=0;_simMs=0;_playBtn.Visible=true;_pauseBtn.Visible=false;_cumType.Clear();_cumSrc.Clear();_recentWin.Clear();_cumDirty=true;_lastPayload="";_repeatCount=0; UP();InvalidateHeavyPanelsForce(); }
        private void Step() { Pause();AB(1);InvalidateHeavyPanelsForce(); }
        private void SeekTo(int v) { if(_e.Count==0)return;_playIdx=Math.Min(v,_e.Count-1);_simMs=(_e[_playIdx].Time - _min).TotalMilliseconds;_cumType.Clear();_cumSrc.Clear();_recentWin.Clear();_cumDirty=true; ResetRunStats();
            // 처음부터 _playIdx 까지 다시 누적 (정확성 유지)
            for(int i=0;i<=_playIdx && i<_e.Count;i++){var e2=_e[i];
                int c;if(_cumType.TryGetValue(e2.EventType,out c))_cumType[e2.EventType]=c+1;else _cumType[e2.EventType]=1;
                if(_cumSrc.TryGetValue(e2.Source,out c))_cumSrc[e2.Source]=c+1;else _cumSrc[e2.Source]=1;
                ProcessHsSeq(e2, (e2.Time - _min).TotalMilliseconds);
                if(i >= _playIdx - 49) _recentWin.Add(e2);}
            UP();InvalidateHeavyPanelsForce(); }

        // 룰 매칭 최적화: EventType 일치 룰은 Dictionary 로 O(1) 조회,
        // 페이로드/정규식 매칭 룰만 선형 순회 (보통 소수)
        private Dictionary<string, List<RuleHitStat>> _regexByType, _errorByType;
        private List<RuleHitStat> _regexFallback, _errorFallback;

        // 룰 기준 런타임 상태 초기화 — LogParser.CustomEventRules 에서 정규식/에러 룰을 분리해 카드 구성
        private void ResetRunStats()
        {
            _regexRules.Clear();
            _errorRules.Clear();
            for (int i = 0; i < LogParser.CustomEventRules.Count; i++)
            { var r = LogParser.CustomEventRules[i];
                if (LogParser.DisabledEventRules.Contains(r.Name)) continue;
                string patL = r.Pattern != null ? r.Pattern.ToLowerInvariant() : null;
                var rgx = r.CompiledRegex;
                if (r.IsRegex && rgx == null && !string.IsNullOrEmpty(r.Pattern))
                { try { rgx = new System.Text.RegularExpressions.Regex(r.Pattern, System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.Compiled); r.CompiledRegex = rgx; } catch { } }
                if (r.IsRegex)
                    _regexRules.Add(new RuleHitStat { Name = r.Name, Pattern = r.Pattern, PatternLower = patL, CompiledRegex = rgx, IsRegex = true, IsError = r.IsError });
                if (r.IsError)
                    _errorRules.Add(new RuleHitStat { Name = r.Name, Pattern = r.Pattern, PatternLower = patL, CompiledRegex = rgx, IsRegex = r.IsRegex, IsError = true });
            }
            RebuildRuleIndex();
        }
        private void RebuildRuleIndex()
        {
            _regexByType = new Dictionary<string, List<RuleHitStat>>(StringComparer.Ordinal);
            _errorByType = new Dictionary<string, List<RuleHitStat>>(StringComparer.Ordinal);
            _regexFallback = new List<RuleHitStat>();
            _errorFallback = new List<RuleHitStat>();
            for (int i = 0; i < _regexRules.Count; i++)
            { var rs = _regexRules[i];
                List<RuleHitStat> L;
                if (!_regexByType.TryGetValue(rs.Name, out L)) { L = new List<RuleHitStat>(); _regexByType[rs.Name] = L; }
                L.Add(rs);
                // 페이로드/정규식 매칭이 가능한 룰은 fallback 리스트에도 (EventType 이 룰명과 다를 때 매칭)
                if (rs.CompiledRegex != null || !string.IsNullOrEmpty(rs.PatternLower)) _regexFallback.Add(rs); }
            for (int i = 0; i < _errorRules.Count; i++)
            { var rs = _errorRules[i];
                List<RuleHitStat> L;
                if (!_errorByType.TryGetValue(rs.Name, out L)) { L = new List<RuleHitStat>(); _errorByType[rs.Name] = L; }
                L.Add(rs);
                if (rs.CompiledRegex != null || !string.IsNullOrEmpty(rs.PatternLower)) _errorFallback.Add(rs); }
        }

        // ── 룰 매칭 ──
        // ConsumeOne 에서 호출. 매칭 시 카운트 증가 + 반짝임 + 최근 hit 추가
        private void ProcessRuleHits(LogEntry en)
        {
            int now = Environment.TickCount;
            // 1) EventType 완전일치 (O(1) 조회) — 가장 빈번한 경로
            List<RuleHitStat> hitList;
            if (_regexByType != null && _regexByType.TryGetValue(en.EventType, out hitList))
            { for (int i = 0; i < hitList.Count; i++)
                { var rs = hitList[i];
                    rs.HitCount++; rs.LastFlashTick = now; rs.LastFlashColor = Theme.Green;
                    AddRuleHit(rs.RecentHits, new RuleHit { TimeText = en.TimeText, Detail = en.Payload, EntryId = en.Id }); } }
            if (_errorByType != null && _errorByType.TryGetValue(en.EventType, out hitList))
            { for (int i = 0; i < hitList.Count; i++)
                { var rs = hitList[i];
                    rs.HitCount++; rs.LastFlashTick = now; rs.LastFlashColor = Theme.Red;
                    AddRuleHit(rs.RecentHits, new RuleHit { TimeText = en.TimeText, Detail = en.Payload, EntryId = en.Id }); } }
            // 2) EventType 이 "Other" 거나 룰명과 다른 경우만 페이로드 fallback 검사
            //    (매칭된 룰이 이미 카운트되지 않도록 Name != EventType 인 것만)
            if (_regexFallback != null)
            { for (int i = 0; i < _regexFallback.Count; i++)
                { var rs = _regexFallback[i];
                    if (rs.Name == en.EventType) continue;
                    if (!MatchRulePayload(rs, en)) continue;
                    rs.HitCount++; rs.LastFlashTick = now; rs.LastFlashColor = Theme.Green;
                    AddRuleHit(rs.RecentHits, new RuleHit { TimeText = en.TimeText, Detail = en.Payload, EntryId = en.Id }); } }
            if (_errorFallback != null)
            { for (int i = 0; i < _errorFallback.Count; i++)
                { var rs = _errorFallback[i];
                    if (rs.Name == en.EventType) continue;
                    if (!MatchRulePayload(rs, en)) continue;
                    rs.HitCount++; rs.LastFlashTick = now; rs.LastFlashColor = Theme.Red;
                    AddRuleHit(rs.RecentHits, new RuleHit { TimeText = en.TimeText, Detail = en.Payload, EntryId = en.Id }); } }
        }

        // 페이로드/정규식만 검사 (EventType 비교는 호출자가 이미 수행)
        private static bool MatchRulePayload(RuleHitStat rs, LogEntry en)
        {
            if (rs.IsRegex)
            { if (rs.CompiledRegex == null) return false;
                try { return rs.CompiledRegex.IsMatch(en.Payload); } catch { return false; } }
            if (rs.PatternLower == null) return false;
            return en.PayloadLower != null && en.PayloadLower.IndexOf(rs.PatternLower, StringComparison.Ordinal) >= 0;
        }
        private static void AddRuleHit(List<RuleHit> list, RuleHit h)
        { list.Add(h); if (list.Count > 3) list.RemoveAt(0); }
        private static string ScopeKeyOf(LogEntry e, string scope)
        { switch (scope ?? "global") { case "source": return e.Source ?? ""; case "component": return e.Component ?? ""; case "source+component": return (e.Source ?? "") + "|" + (e.Component ?? ""); default: return "*"; } }

        // 호환 stub (기존 SeekTo 등에서 호출됨)
        private void ProcessHsSeq(LogEntry en, double simMs)
        {
            ProcessRuleHits(en);
        }

        private void OnTick(object s, EventArgs e)
        {
            if (_e.Count == 0) { Stop(); return; }
            if (_skipGaps && _playIdx < _e.Count)
            { double curMs = _min.TotalMilliseconds + _simMs;
                double nextMs = _e[_playIdx].Time.TotalMilliseconds;
                if (nextMs - curMs > 1000) _simMs = nextMs - _min.TotalMilliseconds; }
            _simMs += _stepIntervalMs;
            double target = _min.TotalMilliseconds + _simMs;
            int consumed = 0;
            while (_playIdx < _e.Count && _e[_playIdx].Time.TotalMilliseconds <= target)
            { ConsumeOne(_e[_playIdx]); _playIdx++; consumed++;
                if (consumed > 5000) break;
            }
            UP(); InvalidateHeavyPanels();
            if (_playIdx >= _e.Count) Stop();
        }
        private void ConsumeOne(LogEntry en)
        {
            if (en.Payload == _lastPayload) _repeatCount++; else { _repeatCount = 1; _lastPayload = en.Payload; }
            _recentWin.Add(en); if (_recentWin.Count > 50) _recentWin.RemoveAt(0);
            int c;
            if (_cumType.TryGetValue(en.EventType, out c)) _cumType[en.EventType] = c + 1; else _cumType[en.EventType] = 1;
            if (_cumSrc.TryGetValue(en.Source, out c)) _cumSrc[en.Source] = c + 1; else _cumSrc[en.Source] = 1;
            _cumDirty = true;
            ProcessHsSeq(en, (en.Time - _min).TotalMilliseconds);
        }
        // 기존 AB — Step/SeekTo 에서 이벤트 개수 단위 전진이 필요할 때 호출
        private void AB(int count)
        { for (int i = 0; i < count && _playIdx < _e.Count; i++)
            { ConsumeOne(_e[_playIdx]); _playIdx++; }
            if (_playIdx > 0 && _playIdx <= _e.Count) _simMs = (_e[Math.Min(_playIdx, _e.Count) - 1].Time - _min).TotalMilliseconds;
            UP(); InvalidateHeavyPanels(); }
        private void UP() { if(_e.Count==0){_posLbl.Text="0/0";_eventLbl.Text="";return;}int idx=Math.Min(_playIdx,_e.Count-1);
            _posLbl.Text=$"{idx+1:N0}/{_e.Count:N0}({(float)(idx+1)/_e.Count*100:F1}%)";var en=_e[idx];string rep=_repeatCount>1?$"[×{_repeatCount}]":"";
            _eventLbl.Text=$"  {en.TimeText} | {en.Source} | {en.EventType} | {en.Payload}{rep}";_eventLbl.ForeColor=Theme.Ev(en.EventType);try{_seekBar.Value=idx;}catch{} }
        // PaintTL 캐시 — _e 가 바뀔 때만 재계산
        private List<string> _tlSrcList;
        private int _tlMaxLW;
        private int _tlSrcVer;
        private void RebuildTlCache()
        {
            var sources = new HashSet<string>(StringComparer.Ordinal);
            for (int i = 0; i < _e.Count; i++) sources.Add(_e[i].Source);
            _tlSrcList = sources.OrderBy(x => x, StringComparer.Ordinal).ToList();
            _tlMaxLW = 0;
            for (int i = 0; i < _tlSrcList.Count; i++)
            { int lw = TextRenderer.MeasureText(_tlSrcList[i], Theme.FSmallB).Width;
                if (lw > _tlMaxLW) _tlMaxLW = lw; }
        }
        private void PaintTL(object s,PaintEventArgs pe) { var g=pe.Graphics;Theme.HQ(g);g.Clear(Theme.BgDark);int w=_timelineBar.Width,h=_timelineBar.Height;
            if(_e.Count==0){g.DrawString("로그 로드 후 재생",Theme.FNorm,Theme.BrMuted,w/2-60,h/2);return;}
            if (_tlSrcList == null) RebuildTlCache();
            var srcList = _tlSrcList; int maxLW = _tlMaxLW;
            int labelW=Math.Min(maxLW+6,140),pad=labelW+8,barY=24,barH=Math.Max(30,h-46),tlW=w-pad-8;
            double step=_range>28800?3600:_range>7200?1800:_range>3600?600:_range>600?120:30;double start=Math.Floor(_min.TotalSeconds/step)*step;
            for(double t=start;t<=_max.TotalSeconds+step;t+=step){double pct=(t-_min.TotalSeconds)/_range;if(pct<0||pct>1)continue;int tx=pad+(int)(tlW*pct);
                g.DrawLine(Theme.Pn(Theme.A(Theme.Border,18)),tx,barY,tx,barY+barH);var ts=TimeSpan.FromSeconds(t);g.DrawString($"{(int)ts.TotalHours:D2}:{ts.Minutes:D2}",Theme.FSmall,Theme.BrFaint,tx-12,4);}
            int rowH=srcList.Count>0?Math.Max(6,Math.Min(28,(barH-4)/srcList.Count)):barH;
            for(int si=0;si<srcList.Count;si++){int ry=barY+si*rowH;Color srcColor=Theme.Src(srcList[si]);
                g.DrawString(srcList[si].Length>18?srcList[si].Substring(0,18):srcList[si],Theme.FSmallB,Theme.Br(srcColor),2,ry+(rowH>10?0:-2));
                g.FillRectangle(Theme.Br(Theme.A(Theme.BgCard,50)),pad,ry,tlW,Math.Max(3,rowH-1));
                int ds=Math.Max(1,_e.Count/2000);for(int i=0;i<_e.Count;i+=ds){if(_e[i].Source!=srcList[si])continue;double pct=(_e[i].Time-_min).TotalSeconds/_range;
                    g.FillRectangle(Theme.Br(Theme.A(srcColor,100)),pad+(int)(tlW*pct),ry,2,Math.Max(2,rowH-2));}}
            // 진행선: 로그 인덱스 대신 _simMs 기반 — 이벤트 사이에서도 부드럽게 흐름
            { double simSec = _simMs / 1000.0; if (simSec < 0) simSec = 0; if (simSec > _range) simSec = _range;
                double pp = simSec / _range; int px = pad + (int)(tlW * pp);
                g.FillRectangle(Theme.Br(Theme.A(Theme.Green, 10)), px - 4, barY - 2, 9, barH + 4);
                g.FillRectangle(Theme.Br(Theme.A(Theme.Green, 60)), px - 1, barY, 3, barH);
                g.FillRectangle(Theme.Br(Theme.A(Theme.Green, 4)), pad, barY, Math.Max(0, px - pad), barH);
                var nowTs = _min + TimeSpan.FromMilliseconds(_simMs);
                string tt = $"{(int)nowTs.TotalHours:D2}:{nowTs.Minutes:D2}:{nowTs.Seconds:D2}.{nowTs.Milliseconds:D3}";
                int tw = TextRenderer.MeasureText(tt, Theme.FMonoS).Width;
                using (var p = Theme.RRect(px - tw / 2 - 3, barY - 17, tw + 6, 15, 5)) { g.FillPath(Theme.BrGreen, p); g.DrawString(tt, Theme.FMonoS, Theme.BrBgDark, px - tw / 2, barY - 16); } }
            int progY = barY + barH + 4; if (progY < h - 4) { float pp2 = _range > 0 ? (float)(_simMs / 1000.0 / _range) : 0; if (pp2 > 1) pp2 = 1; Theme.Progress(g, pad, progY, tlW, 4, pp2, Theme.Green); } }
        // ─── PC1: 현재 이벤트 ───
        private void PC1(object s, PaintEventArgs pe)
        {
            var g = pe.Graphics; Theme.Fast(g); g.FillRectangle(Theme.BrBgPanel, _col1.ClientRectangle);
            int sy = _col1.AutoScrollPosition.Y, y = 8 + sy, w = _col1.Width - 16;
            g.DrawString("현재 이벤트", Theme.FBold, Theme.BrAccent, 8, y); y += 22;
            // 머지로그 버튼 영역 확보 (Anchor Top|Right 라 자동 배치, 라벨이 안 가리도록 y 시작은 두 번째 줄)
            y += 8;
            if (_e.Count == 0 || _playIdx <= 0) { _col1.AutoScrollMinSize = new Size(0, y - sy + 10); return; }
            int idx = Math.Min(_playIdx - 1, _e.Count - 1);
            var en = _e[idx];
            // # 인덱스 뱃지
            Theme.Badge(g, 8, y, $"#{idx + 1:N0}", Theme.Yellow, Theme.FBold);
            int idxW = TextRenderer.MeasureText($"#{idx + 1:N0}", Theme.FBold).Width + 14;
            Theme.Badge(g, 8 + idxW, y, en.TimeText, Theme.Accent, Theme.FMono); y += 24;
            g.DrawString($"소스: {en.Source}", Theme.FSmall, Theme.Br(Theme.Src(en.Source)), 8, y); y += 15;
            g.DrawString($"유형: {en.EventType}", Theme.FSmall, Theme.Br(Theme.Ev(en.EventType)), 8, y); y += 15;
            if (en.Component != null && en.Component.Length > 0) { g.DrawString($"컴포넌트: {en.Component}", Theme.FSmall, Theme.BrDim, 8, y); y += 15; }
            g.DrawString($"라인: {en.LineNumber}", Theme.FSmall, Theme.BrFaint, 8, y); y += 18;
            if (_repeatCount > 1) { Color rc = _repeatCount > 10 ? Theme.Red : _repeatCount > 5 ? Theme.Orange : Theme.Yellow; Theme.Badge(g, 8, y, $"반복×{_repeatCount}", rc, Theme.FBold); y += 24; }
            g.DrawString("페이로드:", Theme.FSmallB, Theme.BrMuted, 8, y); y += 14;
            g.DrawString(en.Payload, Theme.FMonoS, Theme.BrDim, new RectangleF(8, y, w, 70)); y += 76;
            _col1.AutoScrollMinSize = new Size(0, y - sy + 10);
        }

        // ─── 룰 카드 hit-test 공용 구조 ───
        private List<(int ruleIdx, int hitIdx, Rectangle r)> _regexCardRects = new List<(int, int, Rectangle)>();
        private List<(int ruleIdx, int hitIdx, Rectangle r)> _errorCardRects = new List<(int, int, Rectangle)>();
        private int _hovRegexCard = -1, _hovRegexHit = -1;
        private int _hovErrorCard = -1, _hovErrorHit = -1;

        private void Col2Move(object s, MouseEventArgs e)
        {
            int sy = _col2.AutoScrollPosition.Y;
            int newCard = -1, newHit = -1;
            for (int i = 0; i < _regexCardRects.Count; i++)
            { var c = _regexCardRects[i]; var rr = c.r; rr.Offset(0, -sy);
                if (rr.Contains(e.Location)) { newCard = c.ruleIdx; newHit = c.hitIdx; if (newHit >= 0) break; } }
            if (newCard != _hovRegexCard || newHit != _hovRegexHit)
            { _hovRegexCard = newCard; _hovRegexHit = newHit;
                _col2.Cursor = newHit >= 0 ? Cursors.Hand : Cursors.Default;
                _col2.Invalidate(); }
        }
        private void Col3Move(object s, MouseEventArgs e)
        {
            int sy = _col3.AutoScrollPosition.Y;
            int newCard = -1, newHit = -1;
            for (int i = 0; i < _errorCardRects.Count; i++)
            { var c = _errorCardRects[i]; var rr = c.r; rr.Offset(0, -sy);
                if (rr.Contains(e.Location)) { newCard = c.ruleIdx; newHit = c.hitIdx; if (newHit >= 0) break; } }
            if (newCard != _hovErrorCard || newHit != _hovErrorHit)
            { _hovErrorCard = newCard; _hovErrorHit = newHit;
                _col3.Cursor = newHit >= 0 ? Cursors.Hand : Cursors.Default;
                _col3.Invalidate(); }
        }

        // ─── 공용 룰 카드 paint ───
        private void PaintRuleCards(Graphics g, Panel panel, List<RuleHitStat> rules, string headerText, Color headerColor, List<(int, int, Rectangle)> rectList)
        {
            Theme.Fast(g); g.FillRectangle(Theme.BrBgPanel, panel.ClientRectangle);
            g.DrawLine(Theme.Pn(Theme.A(Theme.Border, 20)), 0, 0, 0, panel.Height);
            int sy = panel.AutoScrollPosition.Y, y = 8 + sy, w = panel.Width - 16;
            g.DrawString(headerText, Theme.FBold, Theme.BrAccent, 8, y); y += 22;
            rectList.Clear();
            if (rules.Count == 0)
            { g.DrawString("등록된 룰 없음", Theme.FSmall, Theme.BrFaint, 8, y);
                g.DrawString("(설정 → 사용자 이벤트 룰 추가)", Theme.FSmall, Theme.BrFaint, 8, y + 14);
                panel.AutoScrollMinSize = new Size(0, y - sy + 50); return; }
            int now = Environment.TickCount;
            bool noFlash = panel == _col2 ? (_chkNoFlashRegex != null && _chkNoFlashRegex.Checked) : (_chkNoFlashErr != null && _chkNoFlashErr.Checked);
            int hovCard = panel == _col2 ? _hovRegexCard : _hovErrorCard;
            int hovHit = panel == _col2 ? _hovRegexHit : _hovErrorHit;
            for (int ri = 0; ri < rules.Count; ri++)
            { var rs = rules[ri];
                int hitShow = Math.Min(rs.RecentHits.Count, 3);
                int cardH = 44 + hitShow * 14;
                var rect = new Rectangle(6, y, w, cardH);
                rectList.Add((ri, -1, rect));
                // 깜빡임 fade
                int dt = now - rs.LastFlashTick;
                if (!noFlash && dt < 600 && rs.LastFlashTick > 0)
                { int alpha = (int)(80 * (1 - dt / 600.0));
                    if (alpha > 0) g.FillRectangle(Theme.Br(Theme.A(rs.LastFlashColor, alpha)), rect); }
                else g.FillRectangle(Theme.Br(Theme.A(Theme.BgCard, 100)), rect);
                g.DrawRectangle(Theme.Pn(Theme.A(Theme.Border, 60)), rect);
                Color statusC = rs.HitCount > 0 ? headerColor : Theme.TextDim;
                g.FillRectangle(Theme.Br(statusC), rect.X, rect.Y, 3, rect.Height);
                // 이름
                string nm = rs.Name; if (nm.Length > 22) nm = nm.Substring(0, 22) + "...";
                g.DrawString(nm, Theme.FSmallB, Theme.BrText, 14, y + 4);
                // 정규식 표시 (오른쪽 상단)
                if (rs.IsRegex)
                { string regexLbl = "[regex]";
                    int rW = TextRenderer.MeasureText(regexLbl, Theme.FXSmall).Width;
                    g.DrawString(regexLbl, Theme.FXSmall, Theme.BrFaint, rect.Right - rW - 6, y + 6); }
                // 히트 카운트
                g.DrawString($"hit {rs.HitCount}", Theme.FSmall, Theme.Br(rs.HitCount > 0 ? headerColor : Theme.TextDim), 14, y + 22);
                // 패턴 미리보기
                string pat = rs.Pattern ?? "";
                if (pat.Length > 36) pat = pat.Substring(0, 36) + "...";
                g.DrawString(pat, Theme.FXSmall, Theme.BrDim, 70, y + 24);
                // 최근 hit 3개
                int hy = y + 40;
                for (int k = 0; k < hitShow; k++)
                { int hIdx = rs.RecentHits.Count - 1 - k;
                    var h = rs.RecentHits[hIdx];
                    var hr = new Rectangle(rect.X + 4, hy - 1, rect.Width - 8, 14);
                    rectList.Add((ri, hIdx, hr));
                    bool fhov = (hovCard == ri && hovHit == hIdx);
                    if (fhov) g.FillRectangle(Theme.Br(Theme.A(Theme.Accent, 28)), hr);
                    string line = $"{h.TimeText}  {h.Detail}";
                    if (line.Length > 54) line = line.Substring(0, 54) + "...";
                    g.DrawString(line, Theme.FSmall, Theme.Br(fhov ? headerColor : Theme.A(headerColor, 220)), rect.X + 8, hy);
                    hy += 14; }
                y += cardH + 6;
            }
            panel.AutoScrollMinSize = new Size(0, y - sy + 10);
        }

        // ─── PC2: 정규식 검사 ───
        private void PC2(object s, PaintEventArgs pe) { PaintRuleCards(pe.Graphics, _col2, _regexRules, "정규식 검사", Theme.Green, _regexCardRects); }
        // ─── PC3: 에러 검사 ───
        private void PC3(object s, PaintEventArgs pe) { PaintRuleCards(pe.Graphics, _col3, _errorRules, "에러 검사", Theme.Red, _errorCardRects); }

        private void Col2DblClick(object s, MouseEventArgs e)
        {
            int sy = _col2.AutoScrollPosition.Y;
            // 히트 행 우선
            for (int i = 0; i < _regexCardRects.Count; i++)
            { var c = _regexCardRects[i]; if (c.hitIdx < 0) continue;
                var rr = c.r; rr.Offset(0, -sy);
                if (rr.Contains(e.Location))
                { var rs = _regexRules[c.ruleIdx];
                    if (c.hitIdx < rs.RecentHits.Count && NavigateToMerged != null)
                        NavigateToMerged(rs.RecentHits[c.hitIdx].EntryId);
                    return; } }
            // 카드 본체 → 가장 최근 hit
            for (int i = 0; i < _regexCardRects.Count; i++)
            { var c = _regexCardRects[i]; if (c.hitIdx >= 0) continue;
                var rr = c.r; rr.Offset(0, -sy);
                if (rr.Contains(e.Location))
                { var rs = _regexRules[c.ruleIdx];
                    if (rs.RecentHits.Count > 0 && NavigateToMerged != null)
                        NavigateToMerged(rs.RecentHits[rs.RecentHits.Count - 1].EntryId);
                    return; } }
        }
        private void Col3DblClick(object s, MouseEventArgs e)
        {
            int sy = _col3.AutoScrollPosition.Y;
            for (int i = 0; i < _errorCardRects.Count; i++)
            { var c = _errorCardRects[i]; if (c.hitIdx < 0) continue;
                var rr = c.r; rr.Offset(0, -sy);
                if (rr.Contains(e.Location))
                { var rs = _errorRules[c.ruleIdx];
                    if (c.hitIdx < rs.RecentHits.Count && NavigateToMerged != null)
                        NavigateToMerged(rs.RecentHits[c.hitIdx].EntryId);
                    return; } }
            for (int i = 0; i < _errorCardRects.Count; i++)
            { var c = _errorCardRects[i]; if (c.hitIdx >= 0) continue;
                var rr = c.r; rr.Offset(0, -sy);
                if (rr.Contains(e.Location))
                { var rs = _errorRules[c.ruleIdx];
                    if (rs.RecentHits.Count > 0 && NavigateToMerged != null)
                        NavigateToMerged(rs.RecentHits[rs.RecentHits.Count - 1].EntryId);
                    return; } }
        }

        // PC4 정렬 캐시 — _cumType/_cumSrc 가 바뀔 때만 재정렬
        private bool _cumDirty = true;
        private List<KeyValuePair<string, int>> _cumTypeSorted, _cumSrcSorted;
        private int _cumErrCnt;
        private void RebuildCumCache()
        {
            _cumTypeSorted = _cumType.OrderByDescending(kv => kv.Value).ToList();
            _cumSrcSorted = _cumSrc.OrderByDescending(kv => kv.Value).ToList();
            _cumErrCnt = 0;
            for (int i = 0; i < _cumTypeSorted.Count; i++) if (LogParser.IsErr(_cumTypeSorted[i].Key)) _cumErrCnt += _cumTypeSorted[i].Value;
            _cumDirty = false;
        }
        // ─── PC4: 누적 통계 ───
        private void PC4(object s, PaintEventArgs pe)
        {
            var g = pe.Graphics; Theme.Fast(g); g.FillRectangle(Theme.BrBgPanel, _col4.ClientRectangle);
            g.DrawLine(Theme.Pn(Theme.A(Theme.Border, 20)), 0, 0, 0, _col4.Height);
            int sy = _col4.AutoScrollPosition.Y, y = 8 + sy, w = _col4.Width - 16;
            g.DrawString("누적 통계", Theme.FBold, Theme.BrAccent, 8, y); y += 20;
            g.DrawString($"처리: {_playIdx:N0}/{_e.Count:N0}", Theme.FSmall, Theme.BrText, 8, y); y += 18;
            if (_cumDirty || _cumTypeSorted == null) RebuildCumCache();
            g.DrawString("유형별:", Theme.FSmallB, Theme.BrMuted, 8, y); y += 14;
            var st = _cumTypeSorted; int mt = st.Count > 0 ? st[0].Value : 1;
            for (int i = 0; i < st.Count; i++) { var kv = st[i]; string nm = kv.Key.Length > 11 ? kv.Key.Substring(0, 11) : kv.Key;
                g.DrawString(nm, Theme.FSmall, Theme.Br(Theme.Ev(kv.Key)), 8, y);
                g.DrawString(kv.Value.ToString("N0"), Theme.FSmall, Theme.BrText, 96, y);
                Theme.Progress(g, 136, y + 4, w - 140, 4, (float)kv.Value / mt, Theme.Ev(kv.Key)); y += 14; }
            y += 8; g.DrawString("소스별:", Theme.FSmallB, Theme.BrMuted, 8, y); y += 14;
            var ss = _cumSrcSorted; int ms = ss.Count > 0 ? ss[0].Value : 1;
            for (int i = 0; i < ss.Count; i++) { var kv = ss[i];
                g.DrawString(kv.Key, Theme.FSmall, Theme.Br(Theme.Src(kv.Key)), 8, y);
                g.DrawString(kv.Value.ToString("N0"), Theme.FSmall, Theme.BrText, 96, y);
                Theme.Progress(g, 136, y + 4, w - 140, 4, (float)kv.Value / ms, Theme.Src(kv.Key)); y += 14; }
            y += 8;
            int total = _playIdx;
            if (total > 0) { float er = (float)_cumErrCnt / total; Color ec = er > 0.1f ? Theme.Red : er > 0.05f ? Theme.Orange : Theme.Green;
                g.DrawString($"에러율: {_cumErrCnt}/{total} = {er * 100:F1}%", Theme.FSmall, Theme.Br(ec), 8, y);
                Theme.Progress(g, 8, y + 14, w, 4, er, ec); y += 24; }
            _col4.AutoScrollMinSize = new Size(0, y - sy + 10);
        }

        // ─── PC5: 최근 이벤트 (기존 PC3 본체) ───
        private void PC5(object s, PaintEventArgs pe)
        {
            var g = pe.Graphics; Theme.Fast(g); g.FillRectangle(Theme.BrBgPanel, _col5.ClientRectangle);
            g.DrawLine(Theme.Pn(Theme.A(Theme.Border, 20)), 0, 0, 0, _col5.Height);
            int sy = _col5.AutoScrollPosition.Y, y = 8 + sy;
            g.DrawString($"최근({_recentWin.Count})", Theme.FBold, Theme.BrAccent, 8, y); y += 20;
            for (int i = _recentWin.Count - 1; i >= 0; i--)
            { var re = _recentWin[i]; bool cur = i == _recentWin.Count - 1;
                if (cur) g.FillRectangle(Theme.Br(Theme.A(Theme.Green, 12)), 4, y - 1, _col5.Width - 8, 12);
                g.DrawString(re.TimeText.Length > 8 ? re.TimeText.Substring(0, 8) : re.TimeText, Theme.FXSmall, cur ? Theme.BrGreen : Theme.BrFaint, 4, y);
                g.FillEllipse(Theme.Br(Theme.Ev(re.EventType)), 56, y + 3, 4, 4);
                string et = re.EventType.Length > 10 ? re.EventType.Substring(0, 10) : re.EventType;
                g.DrawString(et, Theme.FXSmall, Theme.Br(Theme.Ev(re.EventType)), 64, y); y += 12; }
            _col5.AutoScrollMinSize = new Size(0, y - sy + 10);
        }
    }
}
