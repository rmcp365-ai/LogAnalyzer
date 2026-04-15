using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace LogAnalyzer.Controls
{
    public class TimePickerDialog : Form
    {
        private int _hour, _minute, _second;
        private readonly DTextBox _txtH, _txtM, _txtS;
        private bool _dragging; private bool _dragIsHour;

        private readonly TimeSpan? _minTime, _maxTime;

        public TimeSpan SelectedTime { get { return new TimeSpan(_hour, _minute, _second); } }
        public string TimeText { get { return $"{_hour:D2}:{_minute:D2}:{_second:D2}"; } }

        public TimePickerDialog(string title, int h = 0, int m = 0, int s = 0, TimeSpan? minTime = null, TimeSpan? maxTime = null)
        {
            _hour = h; _minute = m; _second = s;
            _minTime = minTime; _maxTime = maxTime;
            FormBorderStyle = FormBorderStyle.FixedDialog; StartPosition = FormStartPosition.CenterParent;
            MaximizeBox = false; MinimizeBox = false; ShowInTaskbar = false;
            Text = title; Size = new Size(340, 500); BackColor = Theme.BgDark; ForeColor = Theme.Text;

            var clock = new Panel { Location = new Point(50, 10), Size = new Size(240, 240), BackColor = Color.Transparent };
            clock.Paint += PaintClock;
            clock.MouseDown += (s2, e) => { _dragging = true; _dragIsHour = (e.Button == MouseButtons.Right); UpdateDrag(e.X, e.Y, clock.Width); };
            clock.MouseMove += (s2, e) => { if (_dragging) UpdateDrag(e.X, e.Y, clock.Width); };
            clock.MouseUp += (s2, e) => _dragging = false;
            clock.MouseWheel += (s2, e) => { _second = (_second + (e.Delta > 0 ? 1 : -1) + 60) % 60; SyncText(); clock.Invalidate(); };
            Controls.Add(clock);

            // 조작 안내
            var guide = new Label { Text = "좌클릭 드래그: 분  |  우클릭 드래그: 시  |  휠: 초 ±1",
                ForeColor = Theme.TextMuted, Font = Theme.FSmall, AutoSize = false, TextAlign = ContentAlignment.MiddleCenter,
                Location = new Point(10, 256), Size = new Size(320, 18), BackColor = Color.Transparent };
            Controls.Add(guide);

            var rangeLbl = new Label { Name = "rangeLbl", Text = "", ForeColor = Theme.TextFaint, Font = Theme.FSmall,
                AutoSize = false, TextAlign = ContentAlignment.MiddleCenter,
                Location = new Point(10, 274), Size = new Size(320, 14), BackColor = Color.Transparent };
            if (_minTime.HasValue || _maxTime.HasValue)
            { rangeLbl.Text = $"허용 범위: {(_minTime.HasValue ? _minTime.Value.ToString(@"hh\:mm\:ss") : "--")} ~ {(_maxTime.HasValue ? _maxTime.Value.ToString(@"hh\:mm\:ss") : "--")}"; }
            Controls.Add(rangeLbl);

            // 입력 필드 (3열 로테이션)
            int fy = 282, fw = 60, gap = 20, startX = (340 - fw * 3 - gap * 2 - 40) / 2;
            var lblH = new Label { Text = "시", ForeColor = Theme.TextMuted, Font = Theme.FSmall, Size = new Size(fw, 16), TextAlign = ContentAlignment.MiddleCenter, Location = new Point(startX, fy), BackColor = Color.Transparent };
            _txtH = new DTextBox { Width = fw, Location = new Point(startX, fy + 18), Height = 26, Text = _hour.ToString("D2"), Font = Theme.FMono, TextAlign = HorizontalAlignment.Center };
            _txtH.TextChanged += (s2, e) => { int v; if (int.TryParse(_txtH.Text, out v) && v >= 0 && v < 24) { _hour = v; clock.Invalidate(); } };
            var sep1 = new Label { Text = ":", ForeColor = Theme.Text, Font = Theme.FSub, AutoSize = true, Location = new Point(startX + fw + 6, fy + 18), BackColor = Color.Transparent };

            var lblM = new Label { Text = "분", ForeColor = Theme.TextMuted, Font = Theme.FSmall, Size = new Size(fw, 16), TextAlign = ContentAlignment.MiddleCenter, Location = new Point(startX + fw + gap, fy), BackColor = Color.Transparent };
            _txtM = new DTextBox { Width = fw, Location = new Point(startX + fw + gap, fy + 18), Height = 26, Text = _minute.ToString("D2"), Font = Theme.FMono, TextAlign = HorizontalAlignment.Center };
            _txtM.TextChanged += (s2, e) => { int v; if (int.TryParse(_txtM.Text, out v) && v >= 0 && v < 60) { _minute = v; clock.Invalidate(); } };
            var sep2 = new Label { Text = ":", ForeColor = Theme.Text, Font = Theme.FSub, AutoSize = true, Location = new Point(startX + fw * 2 + gap + 6, fy + 18), BackColor = Color.Transparent };

            var lblS = new Label { Text = "초", ForeColor = Theme.TextMuted, Font = Theme.FSmall, Size = new Size(fw, 16), TextAlign = ContentAlignment.MiddleCenter, Location = new Point(startX + (fw + gap) * 2, fy), BackColor = Color.Transparent };
            _txtS = new DTextBox { Width = fw, Location = new Point(startX + (fw + gap) * 2, fy + 18), Height = 26, Text = _second.ToString("D2"), Font = Theme.FMono, TextAlign = HorizontalAlignment.Center };
            _txtS.TextChanged += (s2, e) => { int v; if (int.TryParse(_txtS.Text, out v) && v >= 0 && v < 60) { _second = v; clock.Invalidate(); } };

            Controls.AddRange(new Control[] { lblH, _txtH, sep1, lblM, _txtM, sep2, lblS, _txtS });

            // 현재 시간 표시
            var timeLbl = new Label { Text = "", ForeColor = Theme.Accent, Font = Theme.FLarge, AutoSize = false,
                TextAlign = ContentAlignment.MiddleCenter, Location = new Point(10, 346), Size = new Size(320, 32), BackColor = Color.Transparent };
            timeLbl.Paint += (s2, pe) => { pe.Graphics.DrawString($"{_hour:D2}:{_minute:D2}:{_second:D2}", Theme.FLarge, Theme.BrAccent,
                new RectangleF(0, 0, timeLbl.Width, timeLbl.Height), new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center }); };
            Controls.Add(timeLbl);

            // OK/Cancel
            var okBtn = new MButton { Text = "OK", Size = new Size(100, 30), Location = new Point(60, 408), IsFilled = true, AccentColor = Theme.Accent };
            okBtn.Click += (s2, e) => { ClampToRange(); SyncText(); DialogResult = DialogResult.OK; Close(); };
            var cancelBtn = new MButton { Text = "취소", Size = new Size(100, 30), Location = new Point(180, 408), ShowBorder = true };
            cancelBtn.Click += (s2, e) => { DialogResult = DialogResult.Cancel; Close(); };
            Controls.AddRange(new Control[] { okBtn, cancelBtn, timeLbl });
        }

        private void ClampToRange()
        {
            var cur = new TimeSpan(_hour, _minute, _second);
            if (_minTime.HasValue && cur < _minTime.Value) { var m = _minTime.Value; _hour = m.Hours; _minute = m.Minutes; _second = m.Seconds; }
            else if (_maxTime.HasValue && cur > _maxTime.Value) { var m = _maxTime.Value; _hour = m.Hours; _minute = m.Minutes; _second = m.Seconds; }
        }

        private void SyncText() { _txtH.Text = _hour.ToString("D2"); _txtM.Text = _minute.ToString("D2"); _txtS.Text = _second.ToString("D2");
            foreach (Control c in Controls) if (c is Label && c.Font == Theme.FLarge) c.Invalidate(); }

        private void UpdateDrag(int mx, int my, int w)
        {
            int cx = w / 2, cy = 120;
            double angle = Math.Atan2(my - cy, mx - cx) + Math.PI / 2;
            if (angle < 0) angle += Math.PI * 2;
            if (_dragIsHour) { int hv = (int)Math.Round(angle / (Math.PI * 2) * 12) % 12;
                // 24시간 토글: 현재가 오후(12~23)였으면 오후 유지, 오전이었으면 오전 유지
                _hour = (_hour >= 12) ? (hv == 0 ? 12 : hv + 12) : hv;
                if (_hour >= 24) _hour = 23; }
            else { _minute = (int)Math.Round(angle / (Math.PI * 2) * 60) % 60; }
            SyncText();
            foreach (Control c in Controls) if (c is Panel) c.Invalidate();
        }

        private void PaintClock(object s, PaintEventArgs pe)
        {
            var g = pe.Graphics; g.SmoothingMode = SmoothingMode.AntiAlias;
            int cx = 120, cy = 120, r = 108;
            using (var p = new GraphicsPath()) { p.AddEllipse(cx - r, cy - r, r * 2, r * 2);
                g.FillPath(Theme.Br(Theme.A(Theme.BgCard, 200)), p); g.DrawPath(Theme.Pn(Theme.A(Theme.Border, 80)), p); }

            for (int i = 0; i < 12; i++)
            { double a = i * 30 * Math.PI / 180 - Math.PI / 2;
                int x1 = cx + (int)((r - 10) * Math.Cos(a)), y1 = cy + (int)((r - 10) * Math.Sin(a));
                int x2 = cx + (int)((r - 3) * Math.Cos(a)), y2 = cy + (int)((r - 3) * Math.Sin(a));
                g.DrawLine(Theme.Pn(Theme.A(Theme.TextDim, 120), i % 3 == 0 ? 2.5f : 1f), x1, y1, x2, y2);
                if (i % 3 == 0) { int tx = cx + (int)((r - 22) * Math.Cos(a)), ty = cy + (int)((r - 22) * Math.Sin(a));
                    string lbl = i == 0 ? "12" : i.ToString(); var sz = TextRenderer.MeasureText(lbl, Theme.FSmall);
                    g.DrawString(lbl, Theme.FSmall, Theme.BrText, tx - sz.Width / 2, ty - sz.Height / 2); } }

            // 시침
            double hA = (_hour % 12 + _minute / 60.0) * 30 * Math.PI / 180 - Math.PI / 2;
            g.DrawLine(Theme.Pn(Theme.Text, 3.5f), cx, cy, cx + (int)(52 * Math.Cos(hA)), cy + (int)(52 * Math.Sin(hA)));
            // 분침
            double mA = _minute * 6 * Math.PI / 180 - Math.PI / 2;
            g.DrawLine(Theme.Pn(Theme.Accent, 2.5f), cx, cy, cx + (int)(75 * Math.Cos(mA)), cy + (int)(75 * Math.Sin(mA)));
            // 초침
            double sA = _second * 6 * Math.PI / 180 - Math.PI / 2;
            g.DrawLine(Theme.Pn(Theme.Red, 1f), cx, cy, cx + (int)(85 * Math.Cos(sA)), cy + (int)(85 * Math.Sin(sA)));
            g.FillEllipse(Theme.BrText, cx - 4, cy - 4, 8, 8);

            // 호
            using (var pen = new Pen(Theme.A(Theme.Accent, 80), 5f)) { pen.StartCap = LineCap.Round; pen.EndCap = LineCap.Round;
                float startAng = -90; float sweepAng = (_hour % 12) * 30f + _minute * 0.5f;
                g.DrawArc(pen, cx - r + 5, cy - r + 5, (r - 5) * 2, (r - 5) * 2, startAng, sweepAng); }
        }
    }
}
