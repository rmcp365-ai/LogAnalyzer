using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;

namespace LogAnalyzer.Controls
{
    // 여러 뷰에서 공용으로 쓰는 우클릭 메뉴 헬퍼
    public static class ContextMenuHelper
    {
        public static ContextMenuStrip BuildEntryMenu(
            List<LogEntry> sel,
            Action<bool> sendCompare,          // isA
            Action<LogEntry> navMerged,        // 원본 이동
            Action<string> filterByText,       // 필터 설정 (옵션)
            Action<TimeSpan, TimeSpan> setGlobalRange, // 시간 범위 설정
            Action<LogEntry> toggleBookmark)   // 북마크 토글
        {
            var menu = new ContextMenuStrip { BackColor = Theme.BgElevated, ForeColor = Theme.Text, Font = Theme.FNorm, ShowImageMargin = false };
            menu.Renderer = new ToolStripProfessionalRenderer(new LogAnalyzer.DarkColorTable());
            if (sel == null || sel.Count == 0) return menu;

            var hdr = new ToolStripMenuItem($"선택 {sel.Count:N0}건") { Enabled = false, ForeColor = Theme.Accent, Font = Theme.FBold };
            menu.Items.Add(hdr); menu.Items.Add(new ToolStripSeparator());

            var first = sel[0];
            if (navMerged != null)
            {
                var nav = new ToolStripMenuItem("머지로그에서 원본 보기");
                nav.Click += (s, e) => navMerged(first);
                menu.Items.Add(nav);
            }

            if (filterByText != null)
            {
                var src = new ToolStripMenuItem($"같은 Source만 보기  ({first.Source})");
                src.Click += (s, e) => filterByText(first.Source);
                menu.Items.Add(src);
                var et = new ToolStripMenuItem($"같은 EventType만 보기  ({first.EventType})");
                et.Click += (s, e) => filterByText(first.EventType);
                menu.Items.Add(et);
            }

            if (setGlobalRange != null && sel.Count >= 2)
            {
                var range = new ToolStripMenuItem("선택 시간 범위를 글로벌 시간으로 설정");
                range.Click += (s, e) => setGlobalRange(sel[0].Time, sel[sel.Count - 1].Time);
                menu.Items.Add(range);
            }

            if (toggleBookmark != null)
            {
                menu.Items.Add(new ToolStripSeparator());
                var bm = new ToolStripMenuItem("★ 북마크 토글");
                bm.Click += (s, e) => { foreach (var en in sel) toggleBookmark(en); };
                menu.Items.Add(bm);
            }

            return menu;
        }
    }
}
