using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Forms;

namespace LogAnalyzer
{
    public static class ShellDragDropHelper
    {
        [DllImport("shell32.dll")]
        private static extern void DragAcceptFiles(IntPtr hWnd, bool fAccept);

        [DllImport("user32.dll")]
        private static extern bool ChangeWindowMessageFilter(uint message, uint dwFlag);

        [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
        private static extern uint DragQueryFile(IntPtr hDrop, uint iFile, StringBuilder lpszFile, uint cch);

        [DllImport("shell32.dll")]
        private static extern void DragFinish(IntPtr hDrop);

        private const uint WM_DROPFILES = 0x0233, WM_COPYDATA = 0x004A, WM_COPYGLOBALDATA = 0x0049, MSGFLT_ADD = 1;

        public static void EnableDragDrop(IntPtr hWnd)
        {
            ChangeWindowMessageFilter(WM_DROPFILES, MSGFLT_ADD);
            ChangeWindowMessageFilter(WM_COPYDATA, MSGFLT_ADD);
            ChangeWindowMessageFilter(WM_COPYGLOBALDATA, MSGFLT_ADD);
            DragAcceptFiles(hWnd, true);
        }

        public static bool IsDropMessage(Message m) { return m.Msg == (int)WM_DROPFILES; }

        public static List<string> HandleDropFiles(Message m)
        {
            var files = new List<string>();
            if (m.Msg != (int)WM_DROPFILES) return files;
            IntPtr hDrop = m.WParam;
            try
            {
                uint count = DragQueryFile(hDrop, 0xFFFFFFFF, null, 0);
                for (uint i = 0; i < count; i++)
                {
                    uint len = DragQueryFile(hDrop, i, null, 0);
                    if (len == 0) continue;
                    var sb = new StringBuilder((int)len + 2);
                    DragQueryFile(hDrop, i, sb, len + 1);
                    files.Add(sb.ToString());
                }
            }
            finally { DragFinish(hDrop); }
            return files;
        }
    }
}
