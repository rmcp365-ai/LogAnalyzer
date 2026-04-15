using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Windows.Forms;

namespace LogAnalyzer
{
    // 간단한 INI 파서/라이터 — 외부 의존성 없이 동작
    // 섹션 이름 = 룰/페어/템플릿 이름, 키=값 페어로 속성 표현
    // 주석: ; 또는 # 으로 시작하는 라인 무시
    public static class IniFile
    {
        // Config 폴더: exe 와 같은 위치의 Config 서브폴더
        public static string ConfigDir
        {
            get
            {
                string exeDir = Path.GetDirectoryName(Application.ExecutablePath) ?? ".";
                string dir = Path.Combine(exeDir, "Config");
                try { if (!Directory.Exists(dir)) Directory.CreateDirectory(dir); } catch { }
                return dir;
            }
        }

        public static string EventRulesPath { get { return Path.Combine(ConfigDir, "event_rules.ini"); } }
        public static string SequencesPath { get { return Path.Combine(ConfigDir, "sequences.ini"); } }
        public static string UserSettingsPath { get { return Path.Combine(ConfigDir, "user_settings.ini"); } }

        // 섹션 -> (key -> value) 사전 형태로 읽기. 섹션 순서 유지(우선순위)
        public static List<KeyValuePair<string, Dictionary<string, string>>> Read(string path)
        {
            var result = new List<KeyValuePair<string, Dictionary<string, string>>>();
            if (!File.Exists(path)) return result;
            string curSec = null;
            Dictionary<string, string> curDict = null;
            try
            {
                foreach (var rawLine in File.ReadAllLines(path, Encoding.UTF8))
                {
                    string line = rawLine.Trim();
                    if (line.Length == 0 || line[0] == ';' || line[0] == '#') continue;
                    if (line[0] == '[' && line[line.Length - 1] == ']')
                    {
                        curSec = line.Substring(1, line.Length - 2).Trim();
                        curDict = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                        result.Add(new KeyValuePair<string, Dictionary<string, string>>(curSec, curDict));
                        continue;
                    }
                    int eq = line.IndexOf('=');
                    if (eq <= 0 || curDict == null) continue;
                    string k = line.Substring(0, eq).Trim();
                    string v = line.Substring(eq + 1).Trim();
                    curDict[k] = v;
                }
            }
            catch { }
            return result;
        }

        // 섹션 리스트 -> 파일 기록 (UTF-8, 주석 헤더 포함 가능)
        public static void Write(string path, List<KeyValuePair<string, Dictionary<string, string>>> sections, string headerComment = null)
        {
            try
            {
                var sb = new StringBuilder();
                if (!string.IsNullOrEmpty(headerComment))
                {
                    foreach (var ln in headerComment.Split('\n'))
                        sb.Append("; ").Append(ln.TrimEnd('\r')).Append('\n');
                    sb.Append('\n');
                }
                foreach (var sec in sections)
                {
                    sb.Append('[').Append(sec.Key).Append("]\n");
                    foreach (var kv in sec.Value)
                        sb.Append(kv.Key).Append('=').Append(kv.Value ?? "").Append('\n');
                    sb.Append('\n');
                }
                File.WriteAllText(path, sb.ToString(), new UTF8Encoding(false));
            }
            catch { }
        }
    }
}
