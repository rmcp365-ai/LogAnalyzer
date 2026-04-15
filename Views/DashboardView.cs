using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;
namespace LogAnalyzer.Views
{
    public class DashboardView : LogAnalyzer.Controls.BPanel
    {
        private AnalysisResult _a; private List<LogEntry> _e;
        private readonly ToolTip _tip = new ToolTip { AutoPopDelay = 5000, InitialDelay = 80, ShowAlways = true };
        private Rectangle _hrRect; private int _hovBar = -1;
        private List<KeyValuePair<string, int>> _errsSorted;
        private List<string> _warnings = new List<string>();
        private Rectangle _btnInsightRect, _btnCompareRect;
        // Component 칩 + 최근 실패 hit-test
        private List<(Rectangle r, string kw)> _compChips = new List<(Rectangle, string)>();
        private List<(Rectangle r, int entryId)> _failCards = new List<(Rectangle, int)>();
        private List<string> _topComponents = new List<string>();
        // 최근 실패 사이클 캐시 — LoadData 시점에 1회 계산 (Paint 마다 재빌드 금지)
        private List<(int cycleNum, string timeText, string kind, string tmplName, int entryId)> _recentFails = new List<(int, string, string, string, int)>();
        // 상태 전이 그래프 캐시 — LoadData 시 1회 계산
        private List<string> _trGraphNodes;
        private int _trGraphEdges;
        private int _trGraphMaxC;

        public event Action NavInsight;
        public event Action<string> NavMergedWithFilter;          // component 칩 클릭
        public event Action<int> NavInsightWithCycle;             // 실패 사이클 카드 클릭 (entryId)

        public DashboardView() { AutoScroll = true; BackColor = Theme.BgDark; MouseMove += OnMM; MouseClick += OnClick; Cursor = Cursors.Default; }

        public void LoadData(List<LogEntry> entries, AnalysisResult a)
        {
            _e = entries; _a = a;
            // 상위 에러 유형 사전 계산
            _errsSorted = a != null
                ? a.TypeCounts.Where(kv => LogParser.IsErr(kv.Key)).OrderByDescending(kv => kv.Value).Take(5).ToList()
                : new List<KeyValuePair<string, int>>();
            // 주의 Top 3 (요약)
            _warnings.Clear();
            if (a != null && entries != null)
            {
                // 1. 에러율
                if (a.TotalEvents > 0)
                { double er = (double)a.ErrorCount / a.TotalEvents;
                    if (er > 0.1) _warnings.Add($"에러율 {(er * 100):F1}% — 10% 초과"); }
                // 3. 큰 갭
                if (a.Gaps != null && a.Gaps.Count > 0 && a.Gaps[0].DeltaMs > 60000)
                    _warnings.Add($"최대 비가동 {(a.Gaps[0].DeltaMs / 60000):F1}분 — Gap 탭 확인");
                // 4. 시퀀스 누락
                int sqIssue = a.SeqChecks != null ? a.SeqChecks.Count(x => x.Severity == "High") : 0;
                if (sqIssue > 0) _warnings.Add($"시퀀스 누락(High) {sqIssue}건 — Insight 확인");
                // 5. 원인 후보 High
                int causeHigh = a.Causes != null ? a.Causes.Count(c => c.Confidence == "High") : 0;
                if (causeHigh > 0) _warnings.Add($"원인 후보(High) {causeHigh}건 — Insight 확인");
            }
            Invalidate();
            // 상위 component (suffix) 10개 추출
            _topComponents.Clear();
            if (entries != null && entries.Count > 0)
            {
                var cntDict = new Dictionary<string, int>(StringComparer.Ordinal);
                for (int i = 0; i < entries.Count; i++)
                { var c = entries[i].Component;
                    if (string.IsNullOrEmpty(c) || c.Length < 3) continue;
                    int d = c.LastIndexOf('.');
                    string kw = d > 0 ? c.Substring(d + 1) : c;
                    int v; cntDict.TryGetValue(kw, out v); cntDict[kw] = v + 1; }
                var sorted = cntDict.OrderByDescending(kv => kv.Value).Take(10).Select(kv => kv.Key).ToList();
                _topComponents.AddRange(sorted);
            }
            // 최근 실패 사이클 Top 3 캐시
            _recentFails.Clear();
            if (a != null && a.SeqSummaries != null)
            {
                var all = new List<(int cycleNum, string timeText, string kind, string tmplName, int entryId)>();
                foreach (var sum in a.SeqSummaries)
                { if (sum.Failures == null) continue;
                    foreach (var f in sum.Failures)
                    { all.Add((f.CycleNum, f.TimeText, f.Kind ?? "?", sum.Template != null ? sum.Template.Name : "?", f.EntryId)); } }
                all.Sort((x, y) => string.Compare(x.timeText, y.timeText, StringComparison.Ordinal));
                int take = Math.Min(3, all.Count);
                for (int i = all.Count - take; i < all.Count; i++) if (i >= 0) _recentFails.Add(all[i]);
            }
            // 상태 전이 그래프 노드 캐시 (Paint 마다 재계산 방지)
            _trGraphNodes = null; _trGraphEdges = 0; _trGraphMaxC = 0;
            if (a != null && a.Transitions != null && a.Transitions.Count > 0)
            {
                int edges = Math.Min(a.Transitions.Count, 20);
                var nodeSet = new HashSet<string>();
                var degree = new Dictionary<string, int>();
                for (int i = 0; i < edges; i++)
                { var t = a.Transitions[i]; nodeSet.Add(t.From); nodeSet.Add(t.To); }
                foreach (var nk in nodeSet) degree[nk] = 0;
                for (int i = 0; i < edges; i++)
                { var t = a.Transitions[i]; degree[t.From] += t.Count; degree[t.To] += t.Count; }
                _trGraphNodes = nodeSet.OrderByDescending(nk => degree[nk]).ToList();
                _trGraphEdges = edges;
                _trGraphMaxC = a.Transitions[0].Count;
            }
        }

        private void OnMM(object s, MouseEventArgs e)
        {
            if (_a == null) return;
            int idx = Theme.BarHitTest(e.X, _hrRect.X, _hrRect.Width, 24);
            if (idx >= 0 && idx < 24 && _hrRect.Contains(e.Location))
            { if (idx != _hovBar) { _hovBar = idx; _tip.Show($"{idx:D2}시: {_a.HourlyDist[idx]:N0}건 (에러 {_a.HourlyErr[idx]})", this, e.X + 14, e.Y - 22, 3000); } return; }
            if (_hovBar >= 0) { _hovBar = -1; _tip.Hide(this); }
            bool overHand = _btnInsightRect.Contains(e.Location);
            if (!overHand)
            { for (int i = 0; i < _compChips.Count; i++) if (_compChips[i].r.Contains(e.Location)) { overHand = true; break; } }
            if (!overHand)
            { for (int i = 0; i < _failCards.Count; i++) if (_failCards[i].r.Contains(e.Location)) { overHand = true; break; } }
            Cursor = overHand ? Cursors.Hand : Cursors.Default;
        }

        private void OnClick(object s, MouseEventArgs e)
        {
            if (_btnInsightRect.Contains(e.Location)) { NavInsight?.Invoke(); return; }
            for (int i = 0; i < _compChips.Count; i++)
                if (_compChips[i].r.Contains(e.Location)) { NavMergedWithFilter?.Invoke(_compChips[i].kw); return; }
            for (int i = 0; i < _failCards.Count; i++)
                if (_failCards[i].r.Contains(e.Location)) { NavInsightWithCycle?.Invoke(_failCards[i].entryId); return; }
        }

        protected override void OnPaint(PaintEventArgs pe)
        {
            var g = pe.Graphics; Theme.HQ(g); g.Clear(Theme.BgDark);
            if (_a == null || _e == null || _e.Count == 0) { PaintEmpty(g); return; }
            int sy = AutoScrollPosition.Y, y = 16 + sy, w = ClientSize.Width - 40, x = 20;

            // ─── KPI ───
            y = Theme.Hdr(g, x, y, w, "운영 현황", "요약");
            int cw = (w - 48) / 4;
            Theme.Kpi(g, x, y, cw, 76, "총 이벤트", _a.TotalEvents.ToString("N0"), Theme.Accent, $"{_a.SourceCounts.Count}개 소스");
            Theme.Kpi(g, x + cw + 16, y, cw, 76, "에러", _a.ErrorCount.ToString("N0"), Theme.Red, _a.TotalEvents > 0 ? $"에러율 {(_a.ErrorCount * 100.0 / _a.TotalEvents):F1}%" : "");
            Theme.Kpi(g, x + (cw + 16) * 2, y, cw, 76, "evt/분", _a.EventsPerMin.ToString("F1"), Theme.Green, "처리속도");
            Theme.Kpi(g, x + (cw + 16) * 3, y, cw, 76, "운영시간", $"{(_a.TotalDurationSec / 3600):F1}h", Theme.Blue);
            y += 94;

            // ─── Component 빠른 이동 ───
            _compChips.Clear();
            if (_topComponents.Count > 0)
            {
                y = Theme.Hdr(g, x, y, w, "컴포넌트 빠른 이동", "클릭 → 머지 로그 검색");
                Theme.Card(g, x, y, w, 48);
                int cx = x + 12, cy = y + 10;
                foreach (var kw in _topComponents)
                {
                    int cwid = (int)Math.Ceiling(g.MeasureString(kw, Theme.FSmallB).Width) + 16;
                    if (cx + cwid > x + w - 12) break;
                    var rect = new Rectangle(cx, cy, cwid, 26);
                    using (var p = Theme.RRect(rect.X, rect.Y, rect.Width, rect.Height, 13))
                    { g.FillPath(Theme.Br(Theme.A(Theme.Accent, 20)), p);
                        g.DrawPath(Theme.Pn(Theme.A(Theme.Accent, 60)), p); }
                    g.DrawString(kw, Theme.FSmallB, Theme.BrAccent, cx + 8, cy + 5);
                    _compChips.Add((rect, kw));
                    cx += cwid + 8;
                }
                y += 64;
            }

            // ─── 시간대 분포 ───
            y = Theme.Hdr(g, x, y, w, "시간대 분포");
            Theme.Card(g, x, y, w, 120);
            _hrRect = new Rectangle(x + 16, y + 14, w - 32, 64);
            Theme.Bars(g, _hrRect.X, _hrRect.Y, _hrRect.Width, _hrRect.Height, _a.HourlyDist, Theme.Accent);
            for (int h = 0; h < 24; h += 3) g.DrawString($"{h:D2}", Theme.FSmall, Theme.BrFaint, x + 16 + (w - 32f) * h / 24, y + 84);
            y += 136;

            // ─── 상위 에러 ───
            y = Theme.Hdr(g, x, y, w, "상위 에러 유형", $"총 {_a.ErrorCount:N0}건");
            int errH = Math.Max(50, _errsSorted.Count * 22 + 20);
            Theme.Card(g, x, y, w, errH);
            if (_errsSorted.Count == 0) g.DrawString("✓ 에러 없음", Theme.FBold, Theme.BrGreen, x + 16, y + 16);
            else
            { int maxE = _errsSorted[0].Value; int ey = y + 12;
                foreach (var kv in _errsSorted)
                { g.DrawString(kv.Key, Theme.FSmall, Theme.BrText, x + 16, ey);
                    g.DrawString(kv.Value.ToString("N0"), Theme.FBold, Theme.BrText, x + 200, ey);
                    Theme.Progress(g, x + 260, ey + 5, w - 290, 4, (float)kv.Value / maxE, Theme.Red);
                    ey += 22; } }
            y += errH + 16;

            // ─── 상태 전이 맵 ───
            if (_a.Transitions != null && _a.Transitions.Count > 0)
            {
                y = Theme.Hdr(g, x, y, w, "상태 전이 맵 Top 10", "EventType 간 연쇄");
                int trN = Math.Min(_a.Transitions.Count, 10);
                int trH = trN * 18 + 20;
                Theme.Card(g, x, y, w, trH);
                int tmax = _a.Transitions[0].Count;
                int ty = y + 10;
                for (int i = 0; i < trN; i++)
                {
                    var t = _a.Transitions[i];
                    g.DrawString(t.From, Theme.FSmall, Theme.BrText, x + 16, ty);
                    g.DrawString("→", Theme.FSmall, Theme.BrDim, x + 150, ty);
                    g.DrawString(t.To, Theme.FSmall, Theme.BrText, x + 170, ty);
                    g.DrawString(t.Count.ToString("N0"), Theme.FMonoS, Theme.BrAccent, x + 320, ty);
                    g.DrawString(Theme.FmtDur(t.AvgDelayMs), Theme.FSmallB, Theme.BrDim, x + 380, ty);
                    int bw = (int)((w - 480) * t.Count / (double)tmax);
                    g.FillRectangle(Theme.Br(Theme.A(Theme.Accent, 120)), x + 460, ty + 4, bw, 8);
                    ty += 18;
                }
                y += trH + 16;

                // ─── 상태 전이 그래프 (원형 / 이중 링 레이아웃) ───
                y = Theme.Hdr(g, x, y, w, "상태 전이 그래프", "노드 = 이벤트 / 엣지 = 전이 빈도");
                // 노드 리스트는 LoadData 에서 이미 계산됨 (_trGraphNodes)
                var nodes = _trGraphNodes ?? new List<string>();
                int edgesToShow = _trGraphEdges;
                int nCount = nodes.Count;
                // 노드 수에 따라 그래프 높이 적응 (기본 340, 많으면 최대 460)
                int graphH = nCount > 12 ? 460 : (nCount > 8 ? 400 : 340);
                Theme.Card(g, x, y, w, graphH);
                if (nCount > 0)
                {
                    var pos = new Dictionary<string, PointF>();
                    float cx = x + w / 2f, cy = y + graphH / 2f;
                    // 이중 링: 노드 수 > 10이면 상위 절반 내부 / 하위 절반 외부
                    if (nCount > 10)
                    {
                        int inner = Math.Min(nCount / 2, 8);
                        int outer = nCount - inner;
                        float rIn = Math.Min(w, graphH) * 0.22f;
                        float rOut = Math.Min(w, graphH) * 0.42f;
                        for (int i = 0; i < inner; i++)
                        { double ang = -Math.PI / 2 + i * 2 * Math.PI / inner;
                            pos[nodes[i]] = new PointF(cx + (float)(Math.Cos(ang) * rIn), cy + (float)(Math.Sin(ang) * rIn)); }
                        for (int i = 0; i < outer; i++)
                        { double ang = -Math.PI / 2 + (i + 0.5) * 2 * Math.PI / outer;
                            pos[nodes[inner + i]] = new PointF(cx + (float)(Math.Cos(ang) * rOut), cy + (float)(Math.Sin(ang) * rOut)); }
                    }
                    else
                    {
                        float radius = Math.Min(w, graphH) * 0.36f;
                        for (int i = 0; i < nCount; i++)
                        { double ang = -Math.PI / 2 + i * 2 * Math.PI / nCount;
                            pos[nodes[i]] = new PointF(cx + (float)(Math.Cos(ang) * radius), cy + (float)(Math.Sin(ang) * radius)); }
                    }
                    // 노드 크기 적응
                    int nodeW = nCount > 14 ? 38 : 44;
                    int nodeH = nCount > 14 ? 24 : 28;
                    int halfW = nodeW / 2, halfH = nodeH / 2;
                    int maxC = _trGraphMaxC; // 캐시 사용
                    // 엣지
                    using (var arrowPen = new Pen(Color.White, 1f))
                    {
                        arrowPen.CustomEndCap = new System.Drawing.Drawing2D.AdjustableArrowCap(5, 5);
                        for (int i = 0; i < edgesToShow; i++)
                        {
                            var t = _a.Transitions[i];
                            if (!pos.ContainsKey(t.From) || !pos.ContainsKey(t.To)) continue;
                            var pA = pos[t.From]; var pB = pos[t.To];
                            float dx = pB.X - pA.X, dy = pB.Y - pA.Y; double len = Math.Sqrt(dx * dx + dy * dy);
                            if (len < 1) continue;
                            float ux = (float)(dx / len), uy = (float)(dy / len);
                            var sp = new PointF(pA.X + ux * halfW, pA.Y + uy * halfH);
                            var ep = new PointF(pB.X - ux * (halfW + 2), pB.Y - uy * (halfH + 2));
                            float thickness = 1f + 4f * (float)t.Count / maxC;
                            int alpha = 120 + (int)(130 * t.Count / (double)maxC);
                            arrowPen.Color = Color.FromArgb(Math.Min(255, alpha), Theme.Accent);
                            arrowPen.Width = thickness;
                            g.DrawLine(arrowPen, sp, ep);
                        }
                    }
                    // 노드
                    int labelMax = nCount > 14 ? 6 : 8;
                    foreach (var kv in pos)
                    {
                        var p = kv.Value;
                        var ec = Theme.Ev(kv.Key);
                        g.FillEllipse(Theme.Br(Theme.A(ec, 220)), p.X - halfW, p.Y - halfH, nodeW, nodeH);
                        // Theme.Pn 캐시 사용 (new Pen 제거)
                        g.DrawEllipse(Theme.Pn(ec, 1.5f), p.X - halfW, p.Y - halfH, nodeW, nodeH);
                        string label = kv.Key.Length > labelMax ? kv.Key.Substring(0, labelMax) : kv.Key;
                        var sz = g.MeasureString(label, Theme.FSmall);
                        g.DrawString(label, Theme.FSmall, Theme.BrText, p.X - sz.Width / 2, p.Y - sz.Height / 2);
                    }
                }
                y += graphH + 16;
            }

            // ─── 재현 확률 높은 구간 Top 3 ───
            if (_a.HotZones != null && _a.HotZones.Count > 0)
            {
                y = Theme.Hdr(g, x, y, w, "재현 확률 높은 구간 Top 3", "문제 집중 시간대");
                int hzH = _a.HotZones.Count * 26 + 16;
                Theme.Card(g, x, y, w, hzH);
                int hzy = y + 10;
                for (int i = 0; i < _a.HotZones.Count; i++)
                {
                    var z = _a.HotZones[i];
                    Color sc = i == 0 ? Theme.Red : i == 1 ? Theme.Orange : Theme.Yellow;
                    g.DrawString($"{i + 1}.", Theme.FBold, Theme.Br(sc), x + 16, hzy);
                    g.DrawString($"{z.StartText} ~ {z.EndText}", Theme.FMono, Theme.BrText, x + 38, hzy);
                    g.DrawString(z.Reason, Theme.FSmall, Theme.BrDim, x + 220, hzy);
                    g.DrawString($"score {z.Score:F0}", Theme.FSmallB, Theme.Br(sc), x + w - 90, hzy);
                    hzy += 26;
                }
                y += hzH + 16;
            }

            // ─── 주의 3개 + 네비 ───
            y = Theme.Hdr(g, x, y, w, "주의할 점", "상세는 Insight 에서");
            int warnH = Math.Max(70, _warnings.Count * 22 + 30);
            Theme.Card(g, x, y, w, warnH);
            if (_warnings.Count == 0) g.DrawString("✓ 특이사항 없음", Theme.FBold, Theme.BrGreen, x + 16, y + 16);
            else
            { int wy = y + 14;
                foreach (var wmsg in _warnings.Take(5))
                { g.DrawString("⚠ " + wmsg, Theme.FNorm, Theme.BrOrange, x + 16, wy); wy += 22; } }
            y += warnH + 16;

            // ─── 최근 실패 사이클 Top 3 (캐시 기반) ───
            _failCards.Clear();
            if (_recentFails.Count > 0)
            {
                y = Theme.Hdr(g, x, y, w, "최근 실패 사이클", "클릭 → 인사이트 사이클 비교로 이동");
                int cardH = 68;
                int cardW = (w - 32) / 3;
                for (int i = 0; i < _recentFails.Count; i++)
                { var f = _recentFails[i];
                    int fx = x + i * (cardW + 16);
                    var rect = new Rectangle(fx, y, cardW, cardH);
                    Theme.Card(g, rect.X, rect.Y, rect.Width, rect.Height);
                    using (var bd = Theme.RRect(rect.X, rect.Y, rect.Width, rect.Height, 6))
                        g.DrawPath(Theme.Pn(Theme.A(Theme.Red, 90), 1.2f), bd);
                    using (var pill = Theme.RRect(rect.X + 1, rect.Y + 4, 4, rect.Height - 8, 2)) g.FillPath(Theme.BrRed, pill);
                    g.DrawString($"#{f.cycleNum}  {f.kind}", Theme.FBold, Theme.BrRed, rect.X + 14, rect.Y + 8);
                    string tm = f.tmplName.Length > 26 ? f.tmplName.Substring(0, 26) + "..." : f.tmplName;
                    g.DrawString(tm, Theme.FSmall, Theme.BrDim, rect.X + 14, rect.Y + 28);
                    g.DrawString(f.timeText, Theme.FMonoS, Theme.BrAccent, rect.X + 14, rect.Y + 44);
                    _failCards.Add((rect, f.entryId));
                }
                y += cardH + 16;
            }

            // 네비 버튼 — Insight 하나만
            int nbW = 220, nbH = 44;
            int nbX = x + (w - nbW) / 2;
            _btnInsightRect = new Rectangle(nbX, y, nbW, nbH);
            _btnCompareRect = Rectangle.Empty;
            Theme.Card(g, _btnInsightRect.X, _btnInsightRect.Y, _btnInsightRect.Width, _btnInsightRect.Height);
            using (var border = Theme.RRect(_btnInsightRect.X, _btnInsightRect.Y, _btnInsightRect.Width, _btnInsightRect.Height, 6))
                g.DrawPath(Theme.Pn(Theme.A(Theme.Accent, 120), 1.5f), border);
            var fmt = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
            g.DrawString("→ Insight 원인 분석", Theme.FBold, Theme.BrAccent, _btnInsightRect, fmt);
            y += nbH + 16;

            AutoScrollMinSize = new Size(0, y - sy + 24);
        }

        private void PaintEmpty(Graphics g)
        {
            int cx = ClientSize.Width / 2, cy = ClientSize.Height / 2 - 30;
            Theme.CardElev(g, cx - 210, cy - 20, 420, 120, 16);
            g.DrawString("↓", Theme.FHuge, Theme.BrAccent, cx - 12, cy - 8);
            string m = "로그 파일을 드래그하세요"; int mw = TextRenderer.MeasureText(m, Theme.FSub).Width;
            g.DrawString(m, Theme.FSub, Theme.BrText, cx - mw / 2, cy + 40);
        }
    }
}
