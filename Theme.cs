using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Windows.Forms;

namespace LogAnalyzer
{
    public static class Theme
    {
        // Colors
        public static readonly Color BgDark = Color.FromArgb(12, 13, 20);
        public static readonly Color BgPanel = Color.FromArgb(18, 20, 30);
        public static readonly Color BgCard = Color.FromArgb(22, 25, 38);
        public static readonly Color BgCardHover = Color.FromArgb(28, 32, 48);
        public static readonly Color BgCardSel = Color.FromArgb(40, 50, 80); // 선택된 행 배경
        public static readonly Color BgInput = Color.FromArgb(14, 16, 26);
        public static readonly Color BgElevated = Color.FromArgb(26, 30, 44);
        public static readonly Color Border = Color.FromArgb(36, 40, 56);
        public static readonly Color BorderSubtle = Color.FromArgb(28, 32, 46);
        public static readonly Color Text = Color.FromArgb(235, 238, 245);
        public static readonly Color TextDim = Color.FromArgb(156, 163, 186);
        public static readonly Color TextMuted = Color.FromArgb(100, 108, 136);
        public static readonly Color TextFaint = Color.FromArgb(64, 70, 92);
        public static readonly Color Accent = Color.FromArgb(56, 189, 248);
        public static readonly Color Green = Color.FromArgb(52, 211, 153);
        public static readonly Color Red = Color.FromArgb(251, 113, 133);
        public static readonly Color Orange = Color.FromArgb(251, 146, 60);
        public static readonly Color Yellow = Color.FromArgb(250, 204, 21);
        public static readonly Color Purple = Color.FromArgb(167, 139, 250);
        public static readonly Color Pink = Color.FromArgb(244, 114, 182);
        public static readonly Color Blue = Color.FromArgb(96, 165, 250);
        public static readonly Color Teal = Color.FromArgb(45, 212, 191);
        public static readonly Color SidebarBg = Color.FromArgb(10, 11, 18);
        public static readonly Color Highlight = Color.FromArgb(40, 56, 189, 248); // 하이라이트용 반투명

        // Fonts (정적 캐시)
        public static readonly Font FTitle = new Font("Segoe UI", 15f, FontStyle.Bold);
        public static readonly Font FSub = new Font("Segoe UI Semibold", 11f);
        public static readonly Font FNorm = new Font("Segoe UI", 9f);
        public static readonly Font FSmall = new Font("Segoe UI", 8f);
        public static readonly Font FSmallB = new Font("Segoe UI Semibold", 8f);
        public static readonly Font FXSmall = new Font("Segoe UI", 7f);
        public static readonly Font FMono = new Font("Consolas", 9f);
        public static readonly Font FMonoS = new Font("Consolas", 8f);
        public static readonly Font FBold = new Font("Segoe UI Semibold", 9f);
        public static readonly Font FLarge = new Font("Segoe UI", 18f, FontStyle.Bold);
        public static readonly Font FHuge = new Font("Segoe UI Light", 28f);
        public static readonly Font FKpi = new Font("Segoe UI", 22f, FontStyle.Bold);
        public static readonly Font FKpiSm = new Font("Segoe UI", 17f, FontStyle.Bold);
        public static readonly Font FKpiLbl = new Font("Segoe UI", 8.25f, FontStyle.Regular);

        // Brushes (정적 캐시)
        public static readonly SolidBrush BrText = new SolidBrush(Text);
        public static readonly SolidBrush BrDim = new SolidBrush(TextDim);
        public static readonly SolidBrush BrMuted = new SolidBrush(TextMuted);
        public static readonly SolidBrush BrFaint = new SolidBrush(TextFaint);
        public static readonly SolidBrush BrAccent = new SolidBrush(Accent);
        public static readonly SolidBrush BrGreen = new SolidBrush(Green);
        public static readonly SolidBrush BrRed = new SolidBrush(Red);
        public static readonly SolidBrush BrOrange = new SolidBrush(Orange);
        public static readonly SolidBrush BrYellow = new SolidBrush(Yellow);
        public static readonly SolidBrush BrBlue = new SolidBrush(Blue);
        public static readonly SolidBrush BrBgDark = new SolidBrush(BgDark);
        public static readonly SolidBrush BrBgPanel = new SolidBrush(BgPanel);
        public static readonly SolidBrush BrBgCard = new SolidBrush(BgCard);
        public static readonly SolidBrush BrBgElev = new SolidBrush(BgElevated);
        public static readonly Pen PnBorder = new Pen(Border);
        public static readonly Pen PnSub = new Pen(BorderSubtle);

        // Dynamic cache
        private static readonly ConcurrentDictionary<int, SolidBrush> _bc = new ConcurrentDictionary<int, SolidBrush>();
        private static readonly ConcurrentDictionary<long, Pen> _pc = new ConcurrentDictionary<long, Pen>();
        public static SolidBrush Br(Color c) { return _bc.GetOrAdd(c.ToArgb(), _ => new SolidBrush(c)); }
        public static Pen Pn(Color c, float w = 1f) { return _pc.GetOrAdd(c.ToArgb() ^ ((long)(w * 1000) << 32), _ => new Pen(c, w)); }

        public static Color A(Color c, int a) { return Color.FromArgb(Math.Max(0, Math.Min(255, a)), c.R, c.G, c.B); }

        // Event/Source color (캐시)
        private static readonly ConcurrentDictionary<string, Color> _ec = new ConcurrentDictionary<string, Color>();
        private static readonly ConcurrentDictionary<string, Color> _sc = new ConcurrentDictionary<string, Color>();
        private static int _srcNext = 0;
        private static int _evNext = 0;
        private static readonly object _srcLock = new object();
        private static readonly object _evLock = new object();
        // 소스용 팔레트 — 주 라벨 (밝고 선명) 18색
        private static readonly Color[] Pal = {
            Color.FromArgb(100, 180, 255),  // 하늘
            Color.FromArgb(120, 220, 120),  // 연두
            Color.FromArgb(255, 180, 100),  // 주황
            Color.FromArgb(220, 150, 240),  // 연보라
            Color.FromArgb(255, 130, 170),  // 분홍
            Color.FromArgb(129, 230, 217),  // 민트
            Color.FromArgb(255, 215, 120),  // 노랑
            Color.FromArgb(147, 197, 253),  // 청보라
            Color.FromArgb(200, 140, 110),  // 갈색
            Color.FromArgb(150, 220, 180),  // 연녹
            Color.FromArgb(230, 180, 255),  // 연자주
            Color.FromArgb(100, 200, 220),  // 청록
            Color.FromArgb(240, 160, 140),  // 살구
            Color.FromArgb(180, 200, 255),  // 연청
            Color.FromArgb(200, 230, 130),  // 라임
            Color.FromArgb(255, 200, 200),  // 연분홍
            Color.FromArgb(170, 170, 230),  // 연보라2
            Color.FromArgb(140, 220, 200),  // 아쿠아
        };
        // 유형용 팔레트 — 대비 강한 20색 (채도/명도 다양, 서로 겹침 최소)
        //   Src Pal 은 대부분 파스텔 밝음 → PalEv 는 비비드~진한 톤으로 차별화
        //   인접 색상 환(hue) 간격을 넓게 잡음
        private static readonly Color[] PalEv = {
            Color.FromArgb(230,  80,  80),  // 선명 빨강
            Color.FromArgb(255, 140,  30),  // 진한 주황
            Color.FromArgb(240, 200,  20),  // 진한 황금
            Color.FromArgb(120, 210,  40),  // 비비드 연두
            Color.FromArgb( 20, 180,  80),  // 진한 녹
            Color.FromArgb( 30, 190, 180),  // 비비드 틸
            Color.FromArgb( 40, 140, 240),  // 진한 파랑
            Color.FromArgb(130,  90, 240),  // 비비드 보라
            Color.FromArgb(220,  70, 200),  // 마젠타
            Color.FromArgb(180,  40, 100),  // 딥 핑크
            Color.FromArgb(160, 100,  40),  // 고동
            Color.FromArgb(110, 150,  30),  // 올리브
            Color.FromArgb( 30, 130, 130),  // 다크 틸
            Color.FromArgb( 70,  90, 180),  // 군청
            Color.FromArgb(180, 120, 220),  // 연보라 비비드
            Color.FromArgb(255, 100, 150),  // 핑크 비비드
            Color.FromArgb(100, 200, 230),  // 시안 비비드
            Color.FromArgb(200, 180,  60),  // 진한 겨자
            Color.FromArgb( 70, 170,  60),  // 에메랄드
            Color.FromArgb(230, 150,  50),  // 앰버
        };

        // 두 색이 너무 비슷한지 검사 (RGB 유클리드 거리)
        private static int ColorDist2(Color a, Color b)
        {
            int dr = a.R - b.R, dg = a.G - b.G, db = a.B - b.B;
            return dr * dr + dg * dg + db * db;
        }

        public static Color Ev(string t)
        {
            if (t == null || t == "" || t == "Other") return TextMuted;
            return _ec.GetOrAdd(t, k =>
            {
                lock (_evLock)
                {
                    // Src + 이미 배정된 Ev 양쪽 모두와 거리 검사
                    var srcColors = new List<Color>(_sc.Values);
                    var evColors = new List<Color>(_ec.Values); // 이미 배정된 Ev 들
                    int bestIdx = _evNext % PalEv.Length;
                    int bestMin = -1;
                    for (int tryN = 0; tryN < PalEv.Length; tryN++)
                    {
                        int idx = (_evNext + tryN) % PalEv.Length;
                        var c = PalEv[idx];
                        int minDist = int.MaxValue;
                        // Src 와의 거리
                        foreach (var sc in srcColors)
                        { int d = ColorDist2(c, sc); if (d < minDist) minDist = d; }
                        // Ev 끼리의 거리 (중복 방지의 핵심)
                        foreach (var ec in evColors)
                        { int d = ColorDist2(c, ec); if (d < minDist) minDist = d; }
                        if (srcColors.Count == 0 && evColors.Count == 0) { bestIdx = idx; break; }
                        if (minDist > bestMin) { bestMin = minDist; bestIdx = idx; }
                        // 충분히 멀면 즉시 채택 (>= 170^2 ~ 확실히 구분되는 거리)
                        if (minDist >= 28900) { bestIdx = idx; break; }
                    }
                    _evNext++;
                    return PalEv[bestIdx];
                }
            });
        }

        public static Color Src(string s)
        {
            if (s == null) s = "";
            return _sc.GetOrAdd(s, k =>
            {
                lock (_srcLock) { var c = Pal[_srcNext % Pal.Length]; _srcNext++; return c; }
            });
        }

        public static void ResetSrcColors()
        {
            _sc.Clear(); _ec.Clear();
            lock (_srcLock) _srcNext = 0;
            lock (_evLock) _evNext = 0;
        }

        // ─── Rendering ───
        public static void HQ(Graphics g) { g.SmoothingMode = SmoothingMode.AntiAlias; g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit; g.PixelOffsetMode = PixelOffsetMode.HighQuality; }
        public static void Fast(Graphics g) { g.SmoothingMode = SmoothingMode.HighSpeed; g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit; g.CompositingQuality = CompositingQuality.HighSpeed; }

        // ─── Rounded Rect ───
        public static GraphicsPath RRect(int x, int y, int w, int h, int r)
        {
            int d = r * 2; var p = new GraphicsPath();
            if (d <= 0 || w <= 0 || h <= 0) { p.AddRectangle(new Rectangle(x, y, Math.Max(1, w), Math.Max(1, h))); return p; }
            p.AddArc(x, y, d, d, 180, 90); p.AddArc(x + w - d, y, d, d, 270, 90);
            p.AddArc(x + w - d, y + h - d, d, d, 0, 90); p.AddArc(x, y + h - d, d, d, 90, 90);
            p.CloseFigure(); return p;
        }

        // ─── Drawing ───
        public static void Card(Graphics g, int x, int y, int w, int h, int r = 10)
        {
            if (r <= 2 || w < 20 || h < 20) { g.FillRectangle(BrBgCard, x, y, w, h); g.DrawRectangle(PnSub, x, y, w, h); return; }
            using (var p = RRect(x, y, w, h, r)) { g.FillPath(BrBgCard, p); g.DrawPath(PnSub, p); }
        }

        public static void CardElev(Graphics g, int x, int y, int w, int h, int r = 10)
        {
            if (r <= 2) { g.FillRectangle(BrBgElev, x, y, w, h); g.DrawRectangle(PnSub, x, y, w, h); return; }
            using (var p = RRect(x, y, w, h, r)) { g.FillPath(BrBgElev, p); g.DrawPath(PnSub, p); }
        }

        public static void Kpi(Graphics g, int x, int y, int w, int h, string label, string val, Color c, string sub = null)
        {
            using (var p = RRect(x, y, w, h, 10)) { g.FillPath(Br(A(c, 10)), p); g.DrawPath(Pn(A(c, 28)), p); }
            using (var pill = RRect(x + 4, y + 8, 3, h - 16, 2)) g.FillPath(Br(c), pill);
            // 라벨: 작은 폰트 + 상단 8px
            g.DrawString(label, FKpiLbl, BrMuted, x + 14, y + 6);
            // 값: FKpi(22pt)는 h>=80 에서만 사용, 그 외엔 FKpiSm(17pt)
            var valFont = h >= 80 ? FKpi : FKpiSm;
            g.DrawString(val, valFont, Br(c), x + 14, y + 22);
            // 서브: 카드 하단 고정 (값과 겹치지 않도록 h-18)
            if (sub != null) g.DrawString(sub, FKpiLbl, BrFaint, x + 14, y + h - 18);
        }

        public static int Hdr(Graphics g, int x, int y, int w, string title, string sub = null, int? cnt = null)
        {
            g.DrawString(title, FSub, BrText, x, y);
            if (sub != null) g.DrawString(sub, FSmall, BrMuted, x + TextRenderer.MeasureText(title, FSub).Width + 8, y + 4);
            if (cnt.HasValue) { string ct = cnt.Value.ToString("N0"); int cw = TextRenderer.MeasureText(ct, FSmallB).Width;
                using (var p = RRect(x + w - cw - 14, y, cw + 18, 20, 10)) { g.FillPath(Br(A(Accent, 18)), p); g.DrawPath(Pn(A(Accent, 40)), p); }
                g.DrawString(ct, FSmallB, BrAccent, x + w - cw - 5, y + 3); }
            return y + 28;
        }

        public static void Bars(Graphics g, int x, int y, int w, int h, int[] d, Color c, string xLabel = null, string yLabel = null)
        {
            if (d == null || d.Length == 0) return;
            int max = 1; for (int i = 0; i < d.Length; i++) if (d[i] > max) max = d[i];
            float bw = (float)w / d.Length;
            for (int i = 0; i < d.Length; i++) { if (d[i] == 0) continue;
                int bh = Math.Max(2, d[i] * h / max);
                float alpha = 0.5f + 0.5f * ((float)d[i] / max);
                g.FillRectangle(Br(A(c, (int)(alpha * 255))), x + i * bw + 0.5f, y + h - bh, Math.Max(2, bw - 1), bh); }
            // 축 라벨
            if (yLabel != null) g.DrawString(yLabel, FSmall, BrFaint, x - 4, y - 14);
            if (xLabel != null) { int lw = TextRenderer.MeasureText(xLabel, FSmall).Width; g.DrawString(xLabel, FSmall, BrFaint, x + w - lw, y + h + 2); }
        }

        public static int BarHitTest(int mx, int cx, int cw, int cnt) { if (cnt <= 0 || mx < cx || mx > cx + cw) return -1; return Math.Min(cnt - 1, (int)((float)(mx - cx) / cw * cnt)); }

        public static void Progress(Graphics g, int x, int y, int w, int h, float r, Color c)
        { r = Math.Max(0, Math.Min(1, r));
            using (var bg = RRect(x, y, w, h, h / 2)) g.FillPath(Br(A(c, 15)), bg);
            int fw = Math.Max(h, (int)(w * r));
            using (var fg = RRect(x, y, fw, h, h / 2)) g.FillPath(Br(c), fg); }

        public static void Badge(Graphics g, int x, int y, string text, Color c, Font f = null)
        { if (f == null) f = FSmall; int tw = TextRenderer.MeasureText(text, f).Width + 8;
            using (var p = RRect(x, y, tw, 18, 9)) { g.FillPath(Br(A(c, 20)), p); g.DrawPath(Pn(A(c, 50)), p); }
            g.DrawString(text, f, Br(c), x + 5, y + 1); }

        // 시간 표기 모드 — false: ms only (디폴트), true: 자동 단위 (ms/s/m/h)
        public static bool UseAutoUnit = false;
        // 머지 로그 유형 컬럼 표시 여부
        public static bool ShowEventTypeColumn = true;
        // 창 크기/위치/상태 영속화
        public static int WinX = -1, WinY = -1, WinW = -1, WinH = -1;
        public static int WinState = 0; // 0=Normal, 1=Maximized

        // OK 표본 설정 변경 알림 — 템플릿 OkSampleCount 변경 시 InsightView 캐시 무효화
        public static event Action OkStatsSettingsChanged;
        public static void RaiseOkStatsSettingsChanged() { OkStatsSettingsChanged?.Invoke(); }

        // UI 사용자 설정 영속화 (Config\user_settings.ini)
        public static void LoadUserSettings()
        {
            try
            {
                string p = LogAnalyzer.IniFile.UserSettingsPath;
                if (!System.IO.File.Exists(p)) return;
                var secs = LogAnalyzer.IniFile.Read(p);
                foreach (var sec in secs)
                {
                    if (sec.Key != "UI") continue;
                    string v;
                    if (sec.Value.TryGetValue("UseAutoUnit", out v)) UseAutoUnit = (v == "true" || v == "1");
                    if (sec.Value.TryGetValue("ShowEventTypeColumn", out v)) ShowEventTypeColumn = (v == "true" || v == "1");
                }
                foreach (var sec in secs)
                {
                    if (sec.Key != "Unit") continue;
                    string v;
                    if (sec.Value.TryGetValue("Pattern", out v) && !string.IsNullOrEmpty(v))
                        LogAnalyzer.LogParser.UnitPattern = v;
                }
                foreach (var sec in secs)
                {
                    if (sec.Key != "Window") continue;
                    string v;
                    if (sec.Value.TryGetValue("X", out v)) int.TryParse(v, out WinX);
                    if (sec.Value.TryGetValue("Y", out v)) int.TryParse(v, out WinY);
                    if (sec.Value.TryGetValue("W", out v)) int.TryParse(v, out WinW);
                    if (sec.Value.TryGetValue("H", out v)) int.TryParse(v, out WinH);
                    if (sec.Value.TryGetValue("State", out v)) int.TryParse(v, out WinState);
                }
            }
            catch { }
        }
        public static void SaveUserSettings()
        {
            try
            {
                var d = new System.Collections.Generic.Dictionary<string, string>();
                d["UseAutoUnit"] = UseAutoUnit ? "true" : "false";
                d["ShowEventTypeColumn"] = ShowEventTypeColumn ? "true" : "false";
                var u = new System.Collections.Generic.Dictionary<string, string>();
                u["Pattern"] = LogAnalyzer.LogParser.UnitPattern ?? "Unit";
                var w = new System.Collections.Generic.Dictionary<string, string>();
                w["X"] = WinX.ToString(); w["Y"] = WinY.ToString();
                w["W"] = WinW.ToString(); w["H"] = WinH.ToString();
                w["State"] = WinState.ToString();
                var secs = new System.Collections.Generic.List<System.Collections.Generic.KeyValuePair<string, System.Collections.Generic.Dictionary<string, string>>>
                {
                    new System.Collections.Generic.KeyValuePair<string, System.Collections.Generic.Dictionary<string, string>>("UI", d),
                    new System.Collections.Generic.KeyValuePair<string, System.Collections.Generic.Dictionary<string, string>>("Unit", u),
                    new System.Collections.Generic.KeyValuePair<string, System.Collections.Generic.Dictionary<string, string>>("Window", w)
                };
                LogAnalyzer.IniFile.Write(LogAnalyzer.IniFile.UserSettingsPath, secs, "LogAnalyzer UI user settings\nAuto saved on changes");
            }
            catch { }
        }
        public static event Action UnitModeChanged;
        public static void SetUnitMode(bool autoUnit)
        { if (UseAutoUnit == autoUnit) return; UseAutoUnit = autoUnit; UnitModeChanged?.Invoke(); }

        // ms → 표기. UseAutoUnit=false: "Nms" (소수점 없음). true: ms/s/m/h 자동
        public static string FmtDur(double ms)
        {
            if (!UseAutoUnit) return $"{ms:F0}ms";
            if (ms < 1000) return $"{ms:F0}ms";
            double s = ms / 1000.0;
            if (s < 60) return $"{s:F2}s";
            double m = s / 60.0;
            if (m < 60) return $"{m:F2}m";
            return $"{m / 60.0:F2}h";
        }
    }
}
