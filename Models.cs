using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;

namespace LogAnalyzer
{
    public class LogEntry
    {
        public int Id; public TimeSpan Time; public TimeSpan OriginalTime; public string TimeText, Payload, Source, EventType, Component;
        public int LineNumber; public bool IsBookmarked;
        public string PayloadLower, SourceLower, EventTypeLower; public int HourIndex;
        public string Unit; // Unit 추출 결과 — 없으면 "" (LogParser.UnitPattern 으로 감지)
    }
    public class GapInfo { public LogEntry Before, After; public double DeltaMs; }
    public class CycleInfo { public LogEntry Enqueue, Complete; public double DeltaMs; }
    public class ErrorBurst { public LogEntry Start; public int Count; public double DurationMs; }
    public class AnomalyInfo { public string Type, Severity, TimeText, Description, Detail; public int RelatedId; }
    public class BookmarkEntry { public LogEntry Entry; public string Note; }

    public class AnalysisResult
    {
        public int TotalEvents, ErrorCount;
        public double EventsPerMin, TotalDurationSec;
        public Dictionary<string, int> TypeCounts = new Dictionary<string, int>(16);
        public Dictionary<string, int> SourceCounts = new Dictionary<string, int>(8);
        public Dictionary<string, int> ComponentCounts = new Dictionary<string, int>(32);
        public List<GapInfo> Gaps = new List<GapInfo>();
        public List<CycleInfo> Cycles = new List<CycleInfo>();
        public List<ErrorBurst> Bursts = new List<ErrorBurst>();
        public List<AnomalyInfo> Anomalies = new List<AnomalyInfo>();
        public int[] HourlyDist = new int[24];
        public int[] HourlyErr = new int[24];
        public List<CauseCandidate> Causes = new List<CauseCandidate>();
        public List<SequenceCheckResult> SeqChecks = new List<SequenceCheckResult>();
        public List<SequenceTemplateSummary> SeqSummaries = new List<SequenceTemplateSummary>();
        public List<HotZone> HotZones = new List<HotZone>();
        // 상태 전이 (EventType 간 연쇄)
        public List<StateTransition> Transitions = new List<StateTransition>();
    }

    public class StateTransition
    {
        public string From, To;
        public int Count;
        public double AvgDelayMs;
    }

    // 재현 확률 높은 구간 — 슬라이딩 윈도우로 점수가 높은 시간대
    public class HotZone
    {
        public TimeSpan Start, End;
        public string StartText, EndText;
        public int ErrorCount, GapCount;
        public double Score; // 종합 점수
        public int FirstEntryId; // drill-down용
        public string Reason; // "에러 N건 / 큰 갭 M건"
    }

    public class CauseCandidate
    {
        public string Title; public string Confidence; // High/Medium/Low
        public List<string> Evidence = new List<string>();
        public string TimeRange; public int RelatedId = -1;
        public string NavTab; // merged/gap/sequence/replay
        public List<CauseCandidate> Children = new List<CauseCandidate>();
    }

    // 시퀀스 템플릿 정의
    public class SequenceTemplate
    {
        public string Name;
        public List<string> Steps = new List<string>(); // 이벤트 타입 순서
        // 옵션적 step별 source 필터 (병렬 리스트, 길이 = Steps.Count, 빈 값/null = 와일드카드)
        public List<string> StepSources = new List<string>();
        public double MaxDurationMs = 30000; // 전체 허용 시간
        public string Scope = "global"; // global / source (UI 비공개, 내부 호환용)
        // 단계별 타임아웃 (Steps[k] → Steps[k+1] 까지의 허용 시간), Steps.Count-1 길이
        // null 또는 빈 리스트면 단계별 제약 없음 (전체 MaxDurationMs 만 적용)
        public List<double> StepTimeoutsMs = new List<double>();
        // 인사이트 사이클 비교에서 OK 통계 계산 시 사용할 표본 수
        //   >= 10: stride 샘플링 (해당 개수만큼 계산)
        //   <= 0 또는 int.MaxValue: 전체 계산 (∞)
        //   기본 100 (빠름 + 평균 추정 정확도 충분)
        public int OkSampleCount = 100;
    }

    // 시퀀스 검사 결과 (per-cycle, 상세)
    public class SequenceCheckResult
    {
        public SequenceTemplate Template;
        public int CycleNum; // Cycle #
        public int StartEntryId = -1;
        public string StartTimeText;
        public List<string> Issues = new List<string>(); // 문제점 목록
        public string Severity; // High/Medium/Low
        public List<int> IssueEntryIds = new List<int>();
    }

    // 시퀀스 템플릿별 개별 실패 (drill-down 용)
    public class SeqFailure
    {
        public int CycleNum;
        public int EntryId; // 사이클 시작 엔트리 ID
        public string TimeText;
        public string Kind; // "StepTimeout" 중간단계TO(주황) / "TerminalTimeout" 끝단계TO(빨강) / "NoResponse" 미응답(빨강) / "MiddleMissing" 중간단계누락(주황)
                            // 구형 호환: "Missing" → MiddleMissing, "Aborted"/"Interrupt" → NoResponse
        public int TerminalEntryId = -1; // 실제 종료(끝 스텝) 엔트리 ID (있으면, 없으면 -1)
        public string Detail;
        // 단계 타임아웃/누락 등의 경우 강조할 추가 엔트리 ID 들
        // [0]=시작(노랑), 마지막=문제가 발견된 위치(빨강), 가운데=중간 단계(초록)
        public List<int> RelatedIds = new List<int>();
    }

    // 시퀀스 템플릿별 요약 — 등록된 모든 템플릿 항상 1개씩
    public class SequenceTemplateSummary
    {
        public SequenceTemplate Template;
        public string Status; // "NoSequence" | "AllOk" | "HasIssues"
        public int TotalCycles;
        public int IssueCycles;
        public int FirstStartEntryId = -1;
        public string FirstStartTimeText;
        public string Severity;
        public List<SeqFailure> Failures = new List<SeqFailure>();
        // OK 사이클 지속시간 통계 (완주한 OK 사이클 만 기준)
        public double OkAvgMs;
        public double OkMinMs;
        public double OkMaxMs;
        public int OkSampledCount;
    }

    public static class LogParser
    {
        // Unit 추출 — 기본 패턴 "Unit" (= Unit1, Unit2, ...), 커스텀 가능 (예: "ooo" → ooo1, ooo2)
        //   InI: user_settings.ini [Unit] Pattern=Unit  (prefix 만 저장, 뒤에 \d+ 는 자동)
        //   감지된 유닛 이름은 DetectedUnits 에 수집됨 (첫 파싱 후 머지로그 라디오/토글에서 사용)
        public static string UnitPattern = "Unit"; // prefix only
        public static readonly System.Collections.Generic.HashSet<string> DetectedUnits = new System.Collections.Generic.HashSet<string>(StringComparer.OrdinalIgnoreCase);

        // 전역 Unit 필터 — 모든 View 가 공유
        //   UnitMode = false: 전체 보기 (Unit 필터 무시)
        //   UnitMode = true:  Unit 있는 로그는 UnitOn 에 포함된 것만, Unit 없는 로그(전역)는 항상 통과
        //   UnitFilterChanged 이벤트: MainForm.ApplyFilters 재실행 트리거
        public static bool UnitMode = false;
        public static readonly System.Collections.Generic.HashSet<string> UnitOn = new System.Collections.Generic.HashSet<string>(StringComparer.OrdinalIgnoreCase);
        public static event Action UnitFilterChanged;
        public static void RaiseUnitFilterChanged() { var h = UnitFilterChanged; if (h != null) h(); }
        public static bool UnitPasses(LogEntry en)
        {
            if (!UnitMode) return true;
            if (string.IsNullOrEmpty(en.Unit)) return true; // 전역 이벤트는 항상 통과
            return UnitOn.Contains(en.Unit);
        }
        private static Regex _unitRx;
        private static string _unitRxCacheFor;
        // Unit prefix 길이/lowered 캐시 (fast path 용)
        private static string _unitPrefixCached;
        private static string _unitPrefixLower;
        public static string ExtractUnit(string source, string payload)
        {
            string prefix = UnitPattern ?? "Unit";
            if (string.IsNullOrEmpty(prefix)) return "";
            // prefix 변경 감지 (Regex 경로는 사용자 정의 prefix 대비 유지)
            if (_unitRxCacheFor != prefix)
            {
                _unitRxCacheFor = prefix;
                _unitPrefixCached = prefix;
                _unitPrefixLower = prefix.ToLowerInvariant();
                try { _unitRx = new Regex("(" + Regex.Escape(prefix) + @"\d+)", RegexOptions.IgnoreCase | RegexOptions.Compiled); }
                catch { _unitRx = null; }
            }
            // 문자열 스캔 fast path — Regex 대비 수배 빠름
            string r = FindUnitToken(source, _unitPrefixLower);
            if (r != null) return r;
            r = FindUnitToken(payload, _unitPrefixLower);
            if (r != null) return r;
            // fallback: Regex (prefix 가 정규식 특수문자 포함 등 예외)
            if (_unitRx != null)
            {
                if (!string.IsNullOrEmpty(source)) { var m1 = _unitRx.Match(source); if (m1.Success) return m1.Groups[1].Value; }
                if (!string.IsNullOrEmpty(payload)) { var m2 = _unitRx.Match(payload); if (m2.Success) return m2.Groups[1].Value; }
            }
            return "";
        }

        // "prefix\d+" 매칭 수동 스캔 (OrdinalIgnoreCase)
        private static string FindUnitToken(string s, string prefixLower)
        {
            if (string.IsNullOrEmpty(s) || string.IsNullOrEmpty(prefixLower)) return null;
            int pl = prefixLower.Length;
            int i = 0, n = s.Length;
            while (i <= n - pl - 1)
            {
                int idx = s.IndexOf(prefixLower, i, StringComparison.OrdinalIgnoreCase);
                if (idx < 0) return null;
                int end = idx + pl;
                // prefix 뒤에 숫자 최소 1자 필요
                if (end < n && s[end] >= '0' && s[end] <= '9')
                {
                    int j = end;
                    while (j < n && s[j] >= '0' && s[j] <= '9') j++;
                    return s.Substring(idx, j - idx);
                }
                i = idx + 1;
            }
            return null;
        }

        // sidecar 캐시: 원본 파일 집합의 (경로+size+mtime) 해시로 캐시 파일 찾기 → 일치하면 재파싱 생략
        // 저장 위치: %TEMP%/LogAnalyzer_cache/{hash}.lacache
        // 파일별 증분 캐시 — append 전용 로그 재로드 가속
        //     + AnalysisResult 분석 결과 같이 저장 (.laana)
        private const int CacheVer = 3;
        public static long CacheMaxBytes = 500L * 1024 * 1024;

        // 경로 집합 + 룰만으로 키 생성 (size/mtime 제거 — 증분 감지용)
        private static string GetCacheKey(List<string> paths)
        {
            var sb = new System.Text.StringBuilder();
            foreach (var p in paths.OrderBy(x => x, StringComparer.OrdinalIgnoreCase)) sb.Append(p).Append(';');
            sb.Append("||rules:");
            foreach (var r in CustomEventRules)
            { if (DisabledEventRules.Contains(r.Name)) continue;
                sb.Append(r.Name).Append('=').Append(r.Pattern).Append(':').Append(r.IsError ? 1 : 0).Append(':').Append(r.IsRegex ? 1 : 0).Append(';'); }
            using (var md5 = System.Security.Cryptography.MD5.Create())
            { var bytes = md5.ComputeHash(System.Text.Encoding.UTF8.GetBytes(sb.ToString()));
                var hex = new System.Text.StringBuilder(32); foreach (var b in bytes) hex.Append(b.ToString("x2"));
                return hex.ToString(); }
        }

        private static string GetCacheDir()
        {
            string d = Path.Combine(Path.GetTempPath(), "LogAnalyzer_cache");
            try { if (!Directory.Exists(d)) Directory.CreateDirectory(d); } catch { }
            return d;
        }

        // 파일별 캐시 엔트리 — 증분 판정 용
        private class FileCacheEntry { public string Path; public long Size; public long MtimeTicks; public LogEntry[] Entries; }

        // 파일 집합 캐시 전체 로드
        private static Dictionary<string, FileCacheEntry> LoadFileCache(string keyFile)
        {
            var map = new Dictionary<string, FileCacheEntry>(StringComparer.OrdinalIgnoreCase);
            if (!File.Exists(keyFile)) return map;
            try
            {
                using (var fs = File.OpenRead(keyFile))
                using (var gz = new System.IO.Compression.GZipStream(fs, System.IO.Compression.CompressionMode.Decompress))
                using (var bs = new BufferedStream(gz, 65536))
                using (var br = new BinaryReader(bs))
                {
                    int ver = br.ReadInt32(); if (ver != CacheVer) return map;
                    int fileCount = br.ReadInt32();
                    // 같은 파일 내 Source/EventType 중복 제거 (canonicalization)
                    var srcIntern = new Dictionary<string, string>(StringComparer.Ordinal);
                    var typeIntern = new Dictionary<string, string>(StringComparer.Ordinal);
                    Func<string, Dictionary<string, string>, string> intern = (str, dict) =>
                    { if (str == null) return null; string ex; if (dict.TryGetValue(str, out ex)) return ex; dict[str] = str; return str; };
                    for (int f = 0; f < fileCount; f++)
                    {
                        var fe = new FileCacheEntry { Path = br.ReadString(), Size = br.ReadInt64(), MtimeTicks = br.ReadInt64() };
                        int cnt = br.ReadInt32();
                        fe.Entries = new LogEntry[cnt];
                        for (int i = 0; i < cnt; i++)
                        {
                            var en = new LogEntry
                            { LineNumber = br.ReadInt32(),
                                Time = new TimeSpan(br.ReadInt64()),
                                TimeText = br.ReadString(),
                                Source = intern(br.ReadString(), srcIntern),
                                EventType = intern(br.ReadString(), typeIntern),
                                Component = br.ReadString(),
                                Payload = br.ReadString(),
                                HourIndex = br.ReadInt32() };
                            en.OriginalTime = en.Time;
                            en.PayloadLower = en.Payload.ToLowerInvariant();
                            en.SourceLower = intern(en.Source.ToLowerInvariant(), srcIntern);
                            en.EventTypeLower = intern(en.EventType.ToLowerInvariant(), typeIntern);
                            fe.Entries[i] = en;
                        }
                        map[fe.Path] = fe;
                    }
                }
            }
            catch { map.Clear(); }
            return map;
        }

        private static void SaveFileCache(string keyFile, Dictionary<string, FileCacheEntry> map)
        {
            try
            {
                using (var fs = File.Create(keyFile))
                using (var gz = new System.IO.Compression.GZipStream(fs, System.IO.Compression.CompressionLevel.Fastest))
                using (var bs = new BufferedStream(gz, 65536))
                using (var bw = new BinaryWriter(bs))
                {
                    bw.Write(CacheVer);
                    bw.Write(map.Count);
                    foreach (var kv in map)
                    {
                        var fe = kv.Value;
                        bw.Write(fe.Path); bw.Write(fe.Size); bw.Write(fe.MtimeTicks);
                        bw.Write(fe.Entries.Length);
                        for (int i = 0; i < fe.Entries.Length; i++)
                        { var en = fe.Entries[i];
                            bw.Write(en.LineNumber); bw.Write(en.Time.Ticks);
                            bw.Write(en.TimeText ?? ""); bw.Write(en.Source ?? ""); bw.Write(en.EventType ?? "");
                            bw.Write(en.Component ?? ""); bw.Write(en.Payload ?? ""); bw.Write(en.HourIndex); }
                    }
                }
                CleanupOldCache(CacheMaxBytes);
            }
            catch { }
        }

        public static void TrySaveCache(List<string> paths, IList<LogEntry> entries) { /* 증분 경로에서 SaveFileCache 가 처리 */ }

        // 캐시 디렉토리 총 크기가 상한을 넘으면 LRU(최근 액세스 시간 기준)로 삭제
        private static void CleanupOldCache(long maxBytes)
        {
            if (maxBytes <= 0) return;
            try
            {
                var dir = GetCacheDir();
                var files = new DirectoryInfo(dir).GetFiles("*.lacache").Concat(new DirectoryInfo(dir).GetFiles("*.laana")).ToArray();
                long total = 0; foreach (var fi in files) total += fi.Length;
                if (total <= maxBytes) return;
                Array.Sort(files, (a, b) => a.LastAccessTimeUtc.CompareTo(b.LastAccessTimeUtc));
                foreach (var fi in files)
                { if (total <= maxBytes) break;
                    try { total -= fi.Length; fi.Delete(); } catch { } }
            }
            catch { }
        }

        // 공개 API 유지용 (이전 호출 경로 호환) — 내부에서는 증분 경로로 라우팅
        public static bool TryLoadCache(List<string> paths, out List<LogEntry> result)
        { result = null; return false; }

        // Array.Sort 용 전용 비교자 — 람다보다 빠름 (JIT 친화)
        private sealed class EntryTimeComparer : IComparer<LogEntry>
        {
            public static readonly EntryTimeComparer Instance = new EntryTimeComparer();
            public int Compare(LogEntry a, LogEntry b)
            {
                long ta = a.Time.Ticks, tb = b.Time.Ticks;
                if (ta < tb) return -1;
                if (ta > tb) return 1;
                return a.LineNumber - b.LineNumber;
            }
        }

        public static List<LogEntry> ParseFiles(IEnumerable<string> paths)
        {
            var pl = (paths as List<string> ?? paths.ToList());
            if (pl.Count == 0) return new List<LogEntry>();
            lock (DetectedUnits) { DetectedUnits.Clear(); UnitOn.Clear(); } // 새 파싱 시 감지된 유닛 + UnitOn 초기화
            string key = GetCacheKey(pl);
            string keyFile = Path.Combine(GetCacheDir(), key + ".lacache");
            var cache = LoadFileCache(keyFile);
            bool changed = false;

            // 파일별 캐시 히트/증분/재파싱 판정
            var perFile = new Dictionary<string, LogEntry[]>(StringComparer.OrdinalIgnoreCase);
            Parallel.ForEach(pl, p =>
            {
                FileInfo fi;
                try { fi = new FileInfo(p); } catch { return; }
                if (!fi.Exists) return;
                FileCacheEntry cached;
                bool hasCache;
                lock (cache) hasCache = cache.TryGetValue(p, out cached);
                LogEntry[] entries;
                if (hasCache && cached.Size == fi.Length && cached.MtimeTicks == fi.LastWriteTimeUtc.Ticks)
                {
                    // 완전 일치 — 캐시 사용
                    entries = cached.Entries;
                }
                else if (hasCache && fi.Length > cached.Size && fi.LastWriteTimeUtc.Ticks >= cached.MtimeTicks)
                {
                    // Append — 기존 크기 이후만 파싱
                    int startLine = cached.Entries.Length > 0 ? cached.Entries[cached.Entries.Length - 1].LineNumber : 0;
                    var added = Parse1(p, cached.Size, startLine);
                    if (added == null)
                    { // append 판정 실패 → 전체 재파싱
                        entries = Parse1(p, 0, 0);
                    }
                    else
                    { var merged = new LogEntry[cached.Entries.Length + added.Length];
                        Array.Copy(cached.Entries, 0, merged, 0, cached.Entries.Length);
                        Array.Copy(added, 0, merged, cached.Entries.Length, added.Length);
                        entries = merged;
                    }
                    changed = true;
                }
                else
                {
                    // 신규 또는 변경 → 전체 파싱
                    entries = Parse1(p, 0, 0);
                    changed = true;
                }
                lock (perFile) perFile[p] = entries;
                // 캐시 맵 업데이트 (entries가 바뀐 경우만)
                if (!hasCache || cached.Size != fi.Length || cached.MtimeTicks != fi.LastWriteTimeUtc.Ticks)
                { lock (cache) cache[p] = new FileCacheEntry { Path = p, Size = fi.Length, MtimeTicks = fi.LastWriteTimeUtc.Ticks, Entries = entries }; }
            });

            // 캐시 맵에서 이번에 없는 파일 제거 (다른 파일 집합 진입 방지)
            var toRemove = cache.Keys.Where(k => !perFile.ContainsKey(k)).ToList();
            foreach (var k in toRemove) { cache.Remove(k); changed = true; }

            // 머지 + 정렬 + Id 재할당
            int tot = 0; foreach (var kv in perFile) tot += kv.Value.Length;
            var all = new LogEntry[tot]; int off = 0;
            foreach (var kv in perFile) { Array.Copy(kv.Value, 0, all, off, kv.Value.Length); off += kv.Value.Length; }
            // 람다 비교자 → 전용 IComparer (성능 개선)
            Array.Sort(all, EntryTimeComparer.Instance);
            for (int i = 0; i < all.Length; i++) all[i].Id = i;
            // 캐시 히트 entries 의 Unit 이 비어있을 수 있으므로 재추출 + DetectedUnits 보강
            for (int i = 0; i < all.Length; i++)
            {
                if (string.IsNullOrEmpty(all[i].Unit))
                    all[i].Unit = ExtractUnit(all[i].Source, all[i].Payload);
                if (!string.IsNullOrEmpty(all[i].Unit)) DetectedUnits.Add(all[i].Unit);
            }
            var res = new List<LogEntry>(all);

            if (changed) Task.Run(() => SaveFileCache(keyFile, cache));
            return res;
        }

        // startOffset 부터 시작, startLineNumber 는 이 오프셋 직전까지의 라인 번호
        // append 시 경계 라인이 깔끔하지 않으면 null 반환 → 호출부는 전체 재파싱 폴백
        // 수동 라인 파서 — TimePat 정규식 제거. 형식: " HH:mm:ss[.fff],payload" (앞 공백 허용)
        // 성공 시 outRest = payload, outTimeText = "HH:mm:ss[.fff]"
        private static bool ParseLineFast(string raw, out int h, out int mi, out int s, out int ms, out string timeText, out string payload)
        {
            h = mi = s = ms = 0; timeText = null; payload = null;
            int n = raw.Length, i = 0;
            // skip leading whitespace
            while (i < n && (raw[i] == ' ' || raw[i] == '\t')) i++;
            int tStart = i;
            // HH (1-2 digit)
            int hh = 0, cnt = 0;
            while (i < n && raw[i] >= '0' && raw[i] <= '9' && cnt < 2) { hh = hh * 10 + (raw[i] - '0'); i++; cnt++; }
            if (cnt == 0 || i >= n || raw[i] != ':') return false;
            i++; // ':'
            // mm
            int mm = 0; cnt = 0;
            while (i < n && raw[i] >= '0' && raw[i] <= '9' && cnt < 2) { mm = mm * 10 + (raw[i] - '0'); i++; cnt++; }
            if (cnt == 0 || i >= n || raw[i] != ':') return false;
            i++; // ':'
            // ss
            int ss = 0; cnt = 0;
            while (i < n && raw[i] >= '0' && raw[i] <= '9' && cnt < 2) { ss = ss * 10 + (raw[i] - '0'); i++; cnt++; }
            if (cnt == 0) return false;
            // optional .fff (1-3 digit)
            int fms = 0;
            if (i < n && raw[i] == '.')
            { i++; int fs = 0; cnt = 0;
                while (i < n && raw[i] >= '0' && raw[i] <= '9' && cnt < 3) { fs = fs * 10 + (raw[i] - '0'); i++; cnt++; }
                if (cnt == 1) fs *= 100; else if (cnt == 2) fs *= 10;
                fms = fs; }
            int tEnd = i;
            // skip whitespace
            while (i < n && (raw[i] == ' ' || raw[i] == '\t')) i++;
            if (i >= n || raw[i] != ',') return false;
            i++; // ','
            while (i < n && (raw[i] == ' ' || raw[i] == '\t')) i++;
            // payload = raw[i..n] (TrimEnd)
            int pe = n;
            while (pe > i && (raw[pe - 1] == ' ' || raw[pe - 1] == '\t' || raw[pe - 1] == '\r')) pe--;
            if (pe <= i) return false;
            h = hh; mi = mm; s = ss; ms = fms;
            timeText = raw.Substring(tStart, tEnd - tStart);
            payload = raw.Substring(i, pe - i);
            return true;
        }

        private static LogEntry[] Parse1(string path, long startOffset, int startLineNumber)
        {
            string src = Path.GetFileNameWithoutExtension(path), srcL = src.ToLowerInvariant();
            var enc = DetEnc(path);
            long fileLen; try { fileLen = new FileInfo(path).Length; } catch { fileLen = 0; }
            var list = new List<LogEntry>((int)((fileLen - startOffset) / 50) + 16);
            int ln = startLineNumber;
            // EventType intern (같은 파일 내 동일 EventType 공유)
            var typeIntern = new Dictionary<string, string>(StringComparer.Ordinal);
            // 파일 로컬 유닛 집합 — 파일 끝에 한 번만 DetectedUnits 에 병합 (lock 빈도 감소)
            var localUnits = new HashSet<string>(StringComparer.Ordinal);
            using (var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 65536, FileOptions.SequentialScan))
            {
                if (startOffset > 0)
                {
                    if (startOffset > fs.Length) return null;
                    fs.Seek(startOffset, SeekOrigin.Begin);
                }
                using (var sr = new StreamReader(fs, enc, true, 65536))
                {
                    string raw;
                    while ((raw = sr.ReadLine()) != null)
                    {
                        ln++; if (raw.Length < 10) continue;
                        int h, mi, s, ms; string timeText, payload;
                        if (!ParseLineFast(raw, out h, out mi, out s, out ms, out timeText, out payload)) continue;
                        string ev = Classify(payload, src);
                        // intern EventType (Classify 가 const string 리터럴 반환하면 자동 intern, 사용자 룰은 dict 로 공유)
                        string evI; if (typeIntern.TryGetValue(ev, out evI)) ev = evI; else typeIntern[ev] = ev;
                        string comp = ExtComp(payload);
                        string unit = ExtractUnit(src, payload);
                        if (!string.IsNullOrEmpty(unit)) localUnits.Add(unit); // lock 없이 로컬 수집
                        var t = new TimeSpan(0, h, mi, s, ms);
                        list.Add(new LogEntry
                        {
                            Time = t, OriginalTime = t, TimeText = timeText,
                            Payload = payload, Source = src, EventType = ev, Component = comp, LineNumber = ln,
                            PayloadLower = payload.ToLowerInvariant(), SourceLower = srcL, EventTypeLower = ev.ToLowerInvariant(),
                            HourIndex = h < 24 ? h : 0,
                            Unit = unit
                        });
                    }
                }
            }
            // 파일 단위로 한 번만 DetectedUnits 병합
            if (localUnits.Count > 0)
            { lock (DetectedUnits) foreach (var u in localUnits) DetectedUnits.Add(u); }
            return list.ToArray();
        }

        // 사용자 정의 이벤트 룰 — Other로 분류된 페이로드 패턴을 따로 빼낼 때 사용
        // 이름 → 매칭 키워드 (대소문자 무시, 부분일치). isError=true면 에러로 분류
        public class CustomEventRule { public string Name; public string Pattern; public string SourcePattern; public bool IsError; public bool IsRegex; public System.Text.RegularExpressions.Regex CompiledRegex; public System.Text.RegularExpressions.Regex CompiledSourceRegex; public bool IsDefault; }
        public static List<CustomEventRule> CustomEventRules = new List<CustomEventRule>();
        public static HashSet<string> DisabledEventRules = new HashSet<string>();

        // 기본 이벤트 룰 — Classify 의 하드코딩 키워드를 룰로 이동. 사용자가 편집/비활성화 가능
        public static readonly (string name, string pattern, bool isErr, bool isRegex)[] DefaultEventRuleDefs = new (string, string, bool, bool)[]
        {
            // 기본 이벤트 룰 — Name = Pattern, SourcePattern=null
            ("Grab Trigger On",    "Grab Trigger On",    false, false),
            ("Image Device Start", "Image Device Start", false, false),
            ("Judge",              "Judge",              false, false),
            ("Step",               "Step",               false, false),
            ("Align Error",        "Align Error",        true,  false),
        };

        static LogParser()
        {
            // Config/event_rules.ini 가 있으면 거기서 로드, 없으면 default 등록 후 INI 생성
            // Config 폴더 명시 생성 (Application 초기화 전이어도 안전)
            try
            {
                string cfgDir = IniFile.ConfigDir;
                if (!System.IO.Directory.Exists(cfgDir)) System.IO.Directory.CreateDirectory(cfgDir);
            }
            catch { }
            string iniPath = IniFile.EventRulesPath;
            if (System.IO.File.Exists(iniPath))
            {
                LoadEventRulesFromIni(iniPath);
            }
            else
            {
                // default 등록 → 즉시 INI 로 저장 (없으면 만든다)
                foreach (var def in DefaultEventRuleDefs)
                    CustomEventRules.Add(new CustomEventRule { Name = def.name, Pattern = def.pattern, IsError = def.isErr, IsRegex = def.isRegex, IsDefault = true });
                BumpRulesVersion();
                try { SaveEventRulesToIni(iniPath); } catch { }
            }
            // Seq INI 도 없으면 default 기준으로 자동 생성
            string seqIni = IniFile.SequencesPath;
            if (System.IO.File.Exists(seqIni)) LoadSequencesFromIni(seqIni);
            else try { SaveSequencesToIni(seqIni); } catch { }
        }

                public static void LoadEventRulesFromIni(string path)
        {
            CustomEventRules.Clear();
            DisabledEventRules.Clear();
            var secs = IniFile.Read(path);
            foreach (var sec in secs)
            {
                var d = sec.Value; string p, sp, ie, ir, en;
                d.TryGetValue("Payload", out p); d.TryGetValue("Source", out sp);
                d.TryGetValue("IsError", out ie); d.TryGetValue("IsRegex", out ir);
                d.TryGetValue("Enabled", out en);
                CustomEventRules.Add(new CustomEventRule {
                    Name = sec.Key, Pattern = p ?? "",
                    SourcePattern = (string.IsNullOrEmpty(sp) || sp == "*") ? null : sp,
                    IsError = ie == "true" || ie == "1" || ie == "True",
                    IsRegex = ir == "true" || ir == "1" || ir == "True",
                    IsDefault = false });
                if (en == "false" || en == "0") DisabledEventRules.Add(sec.Key);
            }
            BumpRulesVersion(); // 룰 캐시 무효화
        }
        public static void SaveEventRulesToIni(string path)
        {
            var secs = new System.Collections.Generic.List<System.Collections.Generic.KeyValuePair<string, System.Collections.Generic.Dictionary<string, string>>>();
            foreach (var r in CustomEventRules)
            {
                if (string.IsNullOrEmpty(r.Name)) continue;
                var d = new System.Collections.Generic.Dictionary<string, string>();
                d["Source"] = string.IsNullOrEmpty(r.SourcePattern) ? "*" : r.SourcePattern;
                d["Payload"] = r.Pattern ?? "";
                d["IsError"] = r.IsError ? "true" : "false";
                if (r.IsRegex) d["IsRegex"] = "true";
                d["Enabled"] = DisabledEventRules.Contains(r.Name) ? "false" : "true";
                secs.Add(new System.Collections.Generic.KeyValuePair<string, System.Collections.Generic.Dictionary<string, string>>(r.Name, d));
            }
            IniFile.Write(path, secs, "LogAnalyzer event rules\nSection name = EventType\nEnabled: true/false\nSource: wildcard (* = any)\nPayload: wildcard (* = any chars)");
        }

        public static void LoadSequencesFromIni(string path)
        {
            CustomTemplates.Clear();
            DisabledTemplates.Clear();
            foreach (var sec in IniFile.Read(path))
            {
                var d = sec.Value; string steps, dur, sc, en, sto, okN;
                d.TryGetValue("Steps", out steps); d.TryGetValue("MaxDurationMs", out dur);
                d.TryGetValue("Scope", out sc); d.TryGetValue("Enabled", out en);
                d.TryGetValue("StepTimeoutsMs", out sto);
                d.TryGetValue("OkSampleCount", out okN);
                string stepSrcsStr;
                d.TryGetValue("StepSources", out stepSrcsStr);
                if (string.IsNullOrEmpty(steps)) continue;
                // component / source+component 는 source 로 마이그레이션
                string scNorm = string.IsNullOrEmpty(sc) ? "global" : sc;
                if (scNorm == "component" || scNorm == "source+component") scNorm = "source";
                if (scNorm != "global" && scNorm != "source") scNorm = "global";
                var tmpl = new SequenceTemplate { Name = sec.Key, Scope = scNorm };
                // OK 표본 개수 — 기본 100, 파싱 실패/범위 이탈 시 100 으로 fallback
                //   0 또는 int.MaxValue 는 "전체 계산" 의미로 허용
                if (!string.IsNullOrEmpty(okN))
                {
                    int n;
                    if (int.TryParse(okN, out n))
                    {
                        if (n <= 0) tmpl.OkSampleCount = int.MaxValue;
                        else if (n < 10) tmpl.OkSampleCount = 10;
                        else tmpl.OkSampleCount = n;
                    }
                }
                foreach (var s in steps.Split(',')) { var sv = s.Trim(); if (sv.Length > 0) tmpl.Steps.Add(sv); }
                // StepSources — 콤마 구분, 빈 값 = 와일드카드, Steps 와 길이 맞춤
                if (!string.IsNullOrEmpty(stepSrcsStr))
                {
                    foreach (var s in stepSrcsStr.Split(',')) tmpl.StepSources.Add(s.Trim() == "*" ? "" : s.Trim());
                    while (tmpl.StepSources.Count < tmpl.Steps.Count) tmpl.StepSources.Add("");
                    if (tmpl.StepSources.Count > tmpl.Steps.Count) tmpl.StepSources.RemoveRange(tmpl.Steps.Count, tmpl.StepSources.Count - tmpl.Steps.Count);
                }
                double dms = 30000; double.TryParse(dur, out dms); tmpl.MaxDurationMs = dms;
                if (!string.IsNullOrEmpty(sto)) foreach (var s in sto.Split(',')) { double v; if (double.TryParse(s.Trim(), out v)) tmpl.StepTimeoutsMs.Add(v); }
                // default 와 같은 이름이면 CustomTemplates 에 추가 안 함
                bool isDefDup = false;
                foreach (var dt in DefaultTemplates) if (dt.Name == sec.Key) { isDefDup = true; break; }
                if (!isDefDup) CustomTemplates.Add(tmpl);
                if (en == "false" || en == "0") DisabledTemplates.Add(sec.Key);
                else if (isDefDup) DisabledTemplates.Remove(sec.Key);
            }
        }
        public static void SaveSequencesToIni(string path)
        {
            var secs = new System.Collections.Generic.List<System.Collections.Generic.KeyValuePair<string, System.Collections.Generic.Dictionary<string, string>>>();
            System.Action<SequenceTemplate, bool> add = (tmpl, isDef) => {
                var d = new System.Collections.Generic.Dictionary<string, string>();
                d["Steps"] = string.Join(",", tmpl.Steps);
                d["MaxDurationMs"] = tmpl.MaxDurationMs.ToString(System.Globalization.CultureInfo.InvariantCulture);
                d["Scope"] = tmpl.Scope ?? "global";
                d["Enabled"] = DisabledTemplates.Contains(tmpl.Name) ? "false" : "true";
                if (tmpl.StepTimeoutsMs != null && tmpl.StepTimeoutsMs.Count > 0)
                    d["StepTimeoutsMs"] = string.Join(",", tmpl.StepTimeoutsMs.ConvertAll(v => v.ToString(System.Globalization.CultureInfo.InvariantCulture)));
                // OK 표본 개수 — 전체 계산(int.MaxValue)은 "0" 으로 저장 (간결성)
                d["OkSampleCount"] = tmpl.OkSampleCount == int.MaxValue ? "0" : tmpl.OkSampleCount.ToString(System.Globalization.CultureInfo.InvariantCulture);
                // StepSources — 하나라도 비어있지 않으면 전체 기록
                if (tmpl.StepSources != null && tmpl.StepSources.Count > 0)
                {
                    bool anySrc = false;
                    foreach (var sx in tmpl.StepSources) if (!string.IsNullOrEmpty(sx)) { anySrc = true; break; }
                    if (anySrc)
                        d["StepSources"] = string.Join(",", tmpl.StepSources.ConvertAll(sx => string.IsNullOrEmpty(sx) ? "*" : sx));
                }
                secs.Add(new System.Collections.Generic.KeyValuePair<string, System.Collections.Generic.Dictionary<string, string>>(tmpl.Name, d));
            };
            foreach (var t2 in DefaultTemplates) add(t2, true);
            foreach (var t2 in CustomTemplates) add(t2, false);
            IniFile.Write(path, secs, "LogAnalyzer sequences\nSteps = comma-separated list of EventType names\nScope: global / source");
        }

        private static readonly char[] _wcMetaChars = new char[] { '\\', '.', '+', '?', '(', ')', '|', '[', ']', '{', '}', '^', '$' };
        private static string WildcardToRegex(string wc)
        {
            if (string.IsNullOrEmpty(wc)) return ".*";
            var sb = new System.Text.StringBuilder("^");
            foreach (var c in wc)
            {
                if (c == '*') { sb.Append(".*"); continue; }
                bool isMeta = false;
                for (int i = 0; i < _wcMetaChars.Length; i++) { if (_wcMetaChars[i] == c) { isMeta = true; break; } }
                if (isMeta) { sb.Append('\\'); sb.Append(c); }
                else sb.Append(c);
            }
            sb.Append('$');
            return sb.ToString();
        }
        // 활성 룰 스냅샷 (룰 변경 시에만 재빌드)
        //   - 각 룰을 "fast substring" 또는 "regex" 로 분류하여 런타임 비용 절감
        //   - substring 은 string.IndexOf(StringComparison.OrdinalIgnoreCase) 사용 — Regex 대비 ~10배 빠름
        private struct CompiledRule
        {
            public string Name;
            public bool IsSubstring;    // 와일드카드 없음 + 일반 텍스트 → substring fast path
            public string SubstringPat; // lower-case pattern
            public System.Text.RegularExpressions.Regex PatternRegex;   // wildcard/regex
            public System.Text.RegularExpressions.Regex SourceRegex;    // null 허용
        }
        private static CompiledRule[] _compiledRulesCache;
        private static int _compiledRulesVersion = -1;
        private static int _rulesVersion;
        public static void BumpRulesVersion() { _rulesVersion++; }

        private static CompiledRule[] GetCompiledRules()
        {
            int v = _rulesVersion;
            var cache = _compiledRulesCache;
            if (cache != null && _compiledRulesVersion == v) return cache;
            lock (typeof(LogParser))
            {
                if (_compiledRulesCache != null && _compiledRulesVersion == v) return _compiledRulesCache;
                var list = new List<CompiledRule>(CustomEventRules.Count);
                for (int i = 0; i < CustomEventRules.Count; i++)
                {
                    var r = CustomEventRules[i];
                    if (string.IsNullOrEmpty(r.Pattern) || string.IsNullOrEmpty(r.Name)) continue;
                    if (DisabledEventRules.Contains(r.Name)) continue;
                    var cr = new CompiledRule { Name = r.Name };
                    // Source regex
                    if (!string.IsNullOrEmpty(r.SourcePattern))
                    { try { cr.SourceRegex = new System.Text.RegularExpressions.Regex(WildcardToRegex(r.SourcePattern), System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.Compiled); } catch { continue; } }
                    // Pattern: 와일드카드/Regex 아니면 substring fast path
                    if (!r.IsRegex && r.Pattern.IndexOf('*') < 0)
                    { cr.IsSubstring = true; cr.SubstringPat = r.Pattern; }
                    else
                    {
                        string pat = r.Pattern;
                        if (!r.IsRegex) pat = WildcardToRegex(pat);
                        try { cr.PatternRegex = new System.Text.RegularExpressions.Regex(pat, System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.Compiled); }
                        catch { continue; }
                    }
                    list.Add(cr);
                }
                _compiledRulesCache = list.ToArray();
                _compiledRulesVersion = v;
                return _compiledRulesCache;
            }
        }

        private static string Classify(string p, string src = null)
        {
            if (string.IsNullOrEmpty(p)) return "Other";
            var rules = GetCompiledRules();
            for (int i = 0; i < rules.Length; i++)
            {
                ref var r = ref rules[i];
                if (r.SourceRegex != null && src != null && !r.SourceRegex.IsMatch(src)) continue;
                if (r.IsSubstring)
                { if (p.IndexOf(r.SubstringPat, StringComparison.OrdinalIgnoreCase) >= 0) return r.Name; }
                else if (r.PatternRegex != null)
                { if (r.PatternRegex.IsMatch(p)) return r.Name; }
            }
            return "Other";
        }

        // ExtComp fast path — "Unit\d+.Image\d+.(Aligner|Inspection)\d+" 수동 스캔
        //   대부분의 payload 에 Unit 이 없으므로 조기 종료로 수배 빠름
        private static string ExtComp(string p)
        {
            if (string.IsNullOrEmpty(p)) return "";
            // fast path: "Unit" 존재 여부 먼저 체크
            int unitPos = p.IndexOf("Unit", StringComparison.Ordinal);
            if (unitPos >= 0)
            {
                int i = unitPos + 4; int n = p.Length;
                // 숫자 1+
                if (i < n && p[i] >= '0' && p[i] <= '9')
                {
                    int s = unitPos;
                    while (i < n && p[i] >= '0' && p[i] <= '9') i++;
                    // ".Image"
                    if (i + 6 <= n && p[i] == '.' && p[i+1] == 'I' && p[i+2] == 'm' && p[i+3] == 'a' && p[i+4] == 'g' && p[i+5] == 'e')
                    {
                        i += 6;
                        if (i < n && p[i] >= '0' && p[i] <= '9')
                        {
                            while (i < n && p[i] >= '0' && p[i] <= '9') i++;
                            // ".Aligner" 또는 ".Inspection"
                            if (i < n && p[i] == '.')
                            {
                                int afterDot = i + 1;
                                bool isAligner = afterDot + 7 <= n && p[afterDot] == 'A' && p[afterDot+1] == 'l' && p[afterDot+2] == 'i' && p[afterDot+3] == 'g' && p[afterDot+4] == 'n' && p[afterDot+5] == 'e' && p[afterDot+6] == 'r';
                                bool isInspect = afterDot + 10 <= n && p[afterDot] == 'I' && p[afterDot+1] == 'n' && p[afterDot+2] == 's' && p[afterDot+3] == 'p' && p[afterDot+4] == 'e' && p[afterDot+5] == 'c' && p[afterDot+6] == 't' && p[afterDot+7] == 'i' && p[afterDot+8] == 'o' && p[afterDot+9] == 'n';
                                if (isAligner) i = afterDot + 7;
                                else if (isInspect) i = afterDot + 10;
                                else goto fallback;
                                if (i < n && p[i] >= '0' && p[i] <= '9')
                                {
                                    while (i < n && p[i] >= '0' && p[i] <= '9') i++;
                                    return p.Substring(s, i - s);
                                }
                            }
                        }
                    }
                }
            }
            fallback:
            // 수동 스캔 실패 → 콜론 앞 60자 이내 구간을 컴포넌트로 간주
            int ci = p.IndexOf(':'); return (ci > 0 && ci < 60) ? p.Substring(0, ci).Trim() : "";
        }

        // 에러 타입 HashSet 캐시 (룰 버전 기반)
        private static HashSet<string> _errTypeCache;
        private static int _errTypeCacheVersion = -1;
        private static readonly HashSet<string> _builtinErrTypes = new HashSet<string>(StringComparer.Ordinal)
        { "AlignError", "AlignTimeout", "ScriptError", "Exception", "Timeout", "Error" };

        public static bool IsErr(string t)
        {
            if (string.IsNullOrEmpty(t)) return false;
            if (_builtinErrTypes.Contains(t)) return true;
            var cache = _errTypeCache;
            if (cache == null || _errTypeCacheVersion != _rulesVersion)
            {
                lock (typeof(LogParser))
                {
                    if (_errTypeCache == null || _errTypeCacheVersion != _rulesVersion)
                    {
                        var h = new HashSet<string>(StringComparer.Ordinal);
                        for (int i = 0; i < CustomEventRules.Count; i++)
                            if (CustomEventRules[i].IsError && !string.IsNullOrEmpty(CustomEventRules[i].Name))
                                h.Add(CustomEventRules[i].Name);
                        _errTypeCache = h;
                        _errTypeCacheVersion = _rulesVersion;
                    }
                    cache = _errTypeCache;
                }
            }
            return cache.Contains(t);
        }

        // 사용자 정의 룰 변경 후 기존 LogEntry 재분류 (Other만 빠르게 갱신)
        // - reclassifyAll=true 면 EventType이 사용자 룰 이름인 항목도 다시 검사 (룰 삭제 시)
        // 대용량 로그에서 병렬화 (10만건 이상 시)
        public static void ReclassifyEntries(IList<LogEntry> entries, bool reclassifyAll)
        {
            if (entries == null) return;
            var ruleNames = new HashSet<string>();
            for (int i = 0; i < CustomEventRules.Count; i++) if (!string.IsNullOrEmpty(CustomEventRules[i].Name)) ruleNames.Add(CustomEventRules[i].Name);

            int n = entries.Count;
            // 배열로 접근 가능한 경우 병렬, 아니면 순차
            if (n >= 100000 && entries is LogEntry[] arr)
            {
                System.Threading.Tasks.Parallel.For(0, n, i =>
                {
                    var e = arr[i]; if (e == null) return;
                    bool need = e.EventType == "Other" || (reclassifyAll && ruleNames.Contains(e.EventType));
                    if (!need && reclassifyAll)
                    { if (!ruleNames.Contains(e.EventType) && CouldBeRuleName(e.EventType)) need = true; }
                    if (!need) return;
                    string newType = Classify(e.Payload, e.Source);
                    if (newType != e.EventType)
                    { e.EventType = newType; e.EventTypeLower = newType.ToLowerInvariant(); }
                });
                return;
            }
            for (int i = 0; i < n; i++)
            {
                var e = entries[i]; if (e == null) continue;
                bool need = e.EventType == "Other" || (reclassifyAll && ruleNames.Contains(e.EventType));
                if (!need && reclassifyAll)
                { if (!ruleNames.Contains(e.EventType) && CouldBeRuleName(e.EventType)) need = true; }
                if (!need) continue;
                string newType = Classify(e.Payload, e.Source);
                if (newType != e.EventType)
                { e.EventType = newType; e.EventTypeLower = newType.ToLowerInvariant(); }
            }
        }

        // 시스템 기본 EventType 이름 목록 (재분류 시 룰에서 사라진 이름인지 판정용)
        private static readonly HashSet<string> _builtinEv = new HashSet<string> {
            "Enqueue","Complete","AlignTimeout","Timeout","AlignError","Error","Received","ScriptError",
            "RobotPos","Exception","Login","PLC","Grab","Judge","DevStart","Step","Motion","Reset","IO","Start","Stop","Other"
        };
        private static bool CouldBeRuleName(string t) { return !_builtinEv.Contains(t); }

        public static AnalysisResult Analyze(List<LogEntry> entries, double gapMs = 5000)
        { return AnalyzeCore(entries, entries.Count, gapMs); }

        // 속도 최적화: 배열 직접 받기 (복사 생략)
        public static AnalysisResult Analyze(LogEntry[] entries, int count, double gapMs = 5000)
        { return AnalyzeCore(entries, count, gapMs); }

        private static AnalysisResult AnalyzeCore(IList<LogEntry> entries, int n, double gapMs)
        {
            var r = new AnalysisResult(); r.TotalEvents = n; if (n == 0) return r;
            // 1-pass: TypeCounts/SourceCounts/ComponentCounts/Hourly + Enqueue 인덱스 수집 + Complete 리스트 수집 + eq/co 카운트
            int eq = 0, co = 0;
            var enqIdx = new List<int>(n / 4);
            var comps = new List<LogEntry>(n / 4);
            for (int i = 0; i < n; i++)
            {
                var e = entries[i]; int v;
                if (r.TypeCounts.TryGetValue(e.EventType, out v)) r.TypeCounts[e.EventType] = v + 1; else r.TypeCounts[e.EventType] = 1;
                if (r.SourceCounts.TryGetValue(e.Source, out v)) r.SourceCounts[e.Source] = v + 1; else r.SourceCounts[e.Source] = 1;
                if (e.Component.Length > 0) { if (r.ComponentCounts.TryGetValue(e.Component, out v)) r.ComponentCounts[e.Component] = v + 1; else r.ComponentCounts[e.Component] = 1; }
                r.HourlyDist[e.HourIndex]++; if (IsErr(e.EventType)) { r.ErrorCount++; r.HourlyErr[e.HourIndex]++; }
                if (e.EventType == "Enqueue") { eq++; enqIdx.Add(i); }
                else if (e.EventType == "Complete") { co++; comps.Add(e); }
            }
            r.TotalDurationSec = (entries[n - 1].Time - entries[0].Time).TotalSeconds;
            r.EventsPerMin = r.TotalDurationSec > 0 ? n / (r.TotalDurationSec / 60.0) : 0;
            for (int i = 1; i < n; i++) { double d = (entries[i].Time - entries[i - 1].Time).TotalMilliseconds;
                if (d >= gapMs) r.Gaps.Add(new GapInfo { Before = entries[i - 1], After = entries[i], DeltaMs = d }); }
            r.Gaps.Sort((a, b) => b.DeltaMs.CompareTo(a.DeltaMs));
            // Enqueue → Complete 매칭 (enqIdx/comps 이미 수집됨)
            int ci2 = 0;
            for (int k = 0; k < enqIdx.Count; k++)
            { var eqEntry = entries[enqIdx[k]];
                while (ci2 < comps.Count && comps[ci2].Time <= eqEntry.Time) ci2++;
                if (ci2 < comps.Count) { r.Cycles.Add(new CycleInfo { Enqueue = eqEntry, Complete = comps[ci2], DeltaMs = (comps[ci2].Time - eqEntry.Time).TotalMilliseconds }); ci2++; } }
            LogEntry bs = null; int bc = 0; LogEntry pe = null;
            for (int i = 0; i < n; i++) { if (!IsErr(entries[i].EventType)) continue;
                if (bs == null) { bs = entries[i]; bc = 1; pe = entries[i]; continue; }
                if ((entries[i].Time - pe.Time).TotalMilliseconds < 500) bc++;
                else { if (bc >= 3) r.Bursts.Add(new ErrorBurst { Start = bs, Count = bc, DurationMs = (pe.Time - bs.Time).TotalMilliseconds }); bs = entries[i]; bc = 1; } pe = entries[i]; }
            if (bc >= 3 && bs != null) r.Bursts.Add(new ErrorBurst { Start = bs, Count = bc, DurationMs = pe != null ? (pe.Time - bs.Time).TotalMilliseconds : 0 });
            foreach (var gap in r.Gaps) if (gap.DeltaMs > 60000) r.Anomalies.Add(new AnomalyInfo { Type = "LargeGap", Severity = "High", TimeText = gap.Before.TimeText, Description = $"{(gap.DeltaMs / 60000):F1}분 비가동", Detail = gap.Before.Payload + " → " + gap.After.Payload, RelatedId = gap.Before.Id });
            if (eq > co + 5) r.Anomalies.Add(new AnomalyInfo { Type = "MissingComplete", Severity = "Medium", TimeText = "-", Description = $"Enqueue({eq})>Complete({co}): {eq - co}건 미완료", Detail = "이미지 처리 누락", RelatedId = -1 });
            foreach (var b in r.Bursts) if (b.Count >= 10) r.Anomalies.Add(new AnomalyInfo { Type = "ErrorBurst", Severity = "Medium", TimeText = b.Start.TimeText, Description = $"에러 버스트 {b.Count}회", Detail = b.Start.Payload, RelatedId = b.Start.Id });

            // 시퀀스 검사
            ComputeSeqChecks(entries, n, r);
            // 원인 후보
            ComputeCauses(entries, n, r);
            // 재현 확률 높은 구간 Top 3
            ComputeHotZones(entries, n, r);
            // 상태 전이
            ComputeTransitions(entries, n, r);
            return r;
        }

        // 연속된 EventType 전이 빈도 + 평균 지연 (Top N)
        private static void ComputeTransitions(IList<LogEntry> entries, int n, AnalysisResult r)
        {
            r.Transitions.Clear();
            if (n < 2) return;
            var map = new Dictionary<string, (int cnt, double sum)>();
            for (int i = 1; i < n; i++)
            {
                string from = entries[i - 1].EventType;
                string to = entries[i].EventType;
                if (from == to) continue; // 자기 자신 반복 제외
                double d = (entries[i].Time - entries[i - 1].Time).TotalMilliseconds;
                if (d > 60000) continue; // 1분 넘는 전이는 비관련으로 간주
                string k = from + "→" + to;
                (int cnt, double sum) v;
                if (map.TryGetValue(k, out v)) map[k] = (v.cnt + 1, v.sum + d);
                else map[k] = (1, d);
            }
            // OrderByDescending → List + Sort (LINQ enumerator 할당 제거)
            var mapList = new List<KeyValuePair<string, (int cnt, double sum)>>(map.Count);
            foreach (var kv in map) mapList.Add(kv);
            mapList.Sort((a, b) => b.Value.cnt - a.Value.cnt);
            int take = Math.Min(20, mapList.Count);
            for (int mi = 0; mi < take; mi++)
            { var kv = mapList[mi];
                int sep = kv.Key.IndexOf('→');
                r.Transitions.Add(new StateTransition
                { From = kv.Key.Substring(0, sep), To = kv.Key.Substring(sep + 1),
                    Count = kv.Value.cnt, AvgDelayMs = kv.Value.sum / kv.Value.cnt });
            }
        }

        // 슬라이딩 윈도우로 문제가 집중된 구간 Top 3 계산
        private static void ComputeHotZones(IList<LogEntry> entries, int n, AnalysisResult r)
        {
            r.HotZones.Clear();
            if (n < 10) return;
            double totalSec = r.TotalDurationSec;
            if (totalSec < 60) return;
            double winSec = Math.Max(30, Math.Min(600, totalSec / 20));
            double winMs = winSec * 1000;
            double stepMs = winMs / 2;

            // 큰 갭 시간 배열 (60초 이상만) — 정렬되어 있음 (entries 시간순이므로)
            var gapTimes = new List<TimeSpan>();
            foreach (var gp in r.Gaps) if (gp.DeltaMs > 60000) gapTimes.Add(gp.Before.Time);

            var zones = new List<HotZone>();
            TimeSpan t0 = entries[0].Time, tEnd = entries[n - 1].Time;

            // 투포인터 슬라이딩 윈도우: lo/hi 는 window entry 범위, gl/gh 는 gap 범위
            int lo = 0, hi = 0, gl = 0, gh = 0;
            int errCur = 0;

            for (TimeSpan ws = t0; ws < tEnd; ws = ws.Add(TimeSpan.FromMilliseconds(stepMs)))
            {
                TimeSpan we = ws.Add(TimeSpan.FromMilliseconds(winMs));
                if (we > tEnd) we = tEnd;

                // hi 전진: entries[hi].Time <= we 까지
                while (hi < n && entries[hi].Time <= we)
                { var e = entries[hi];
                    if (IsErr(e.EventType)) errCur++;
                    hi++; }
                // lo 전진: entries[lo].Time < ws 까지
                while (lo < hi && entries[lo].Time < ws)
                { var e = entries[lo];
                    if (IsErr(e.EventType)) errCur--;
                    lo++; }
                // gap 포인터 전진 — 투포인터
                while (gh < gapTimes.Count && gapTimes[gh] <= we) gh++;
                while (gl < gh && gapTimes[gl] < ws) gl++;
                int gap = gh - gl;

                if (errCur + gap * 5 == 0) continue;
                double score = errCur + gap * 5;
                int firstId = (lo < n && entries[lo].Time >= ws && entries[lo].Time <= we) ? entries[lo].Id : -1;
                zones.Add(new HotZone { Start = ws, End = we,
                    StartText = $"{(int)ws.TotalHours:D2}:{ws.Minutes:D2}:{ws.Seconds:D2}",
                    EndText = $"{(int)we.TotalHours:D2}:{we.Minutes:D2}:{we.Seconds:D2}",
                    ErrorCount = errCur, GapCount = gap, Score = score, FirstEntryId = firstId,
                    Reason = $"에러 {errCur} · 큰갭 {gap}" });
            }
            // NMS
            zones.Sort((a, b) => b.Score.CompareTo(a.Score));
            foreach (var z in zones)
            {
                bool overlap = false;
                foreach (var picked in r.HotZones)
                { if (z.Start < picked.End && z.End > picked.Start) { overlap = true; break; } }
                if (overlap) continue;
                r.HotZones.Add(z);
                if (r.HotZones.Count >= 3) break;
            }
        }

        // 기본 시퀀스 템플릿 — 사용자가 편집/삭제 가능
        // 디폴트 시퀀스 템플릿 비활성화 — 사용자가 직접 추가 (test 환경)
        public static List<SequenceTemplate> DefaultTemplates = new List<SequenceTemplate>
        {
            // 기본 시퀀스 템플릿
            new SequenceTemplate
            {
                Name = "Grab Trigger On,Image Device Start,Judge 사이클",
                Steps = new List<string> { "Grab Trigger On", "Image Device Start", "Judge" },
                MaxDurationMs = 5000,
                Scope = "global",
                StepTimeoutsMs = new List<double> { 2500, 2500 },
            },
        };
        public static List<SequenceTemplate> CustomTemplates = new List<SequenceTemplate>();
        public static HashSet<string> DisabledTemplates = new HashSet<string>();

        // scope key 추출 — global / source 만 지원
        public static void ComputeSeqChecks(IList<LogEntry> entries, int n, AnalysisResult r)
        {
            r.SeqChecks.Clear();
            r.SeqSummaries.Clear();
            var all = new List<SequenceTemplate>();
            all.AddRange(DefaultTemplates); all.AddRange(CustomTemplates);

            // ── 1회 빌드: EventType → 인덱스 리스트 (모든 활성 템플릿이 공유) ──
            //   각 템플릿의 첫 스텝과 종료 step / Reset/Stop/Error 만 빠르게 찾기 위함
            //   메모리: O(N) — entries 와 동일 수준
            var typeIdx = new Dictionary<string, List<int>>(64);
            // Reset/Stop/Error 같이 inner loop 에서 자주 체크하는 type 도 고속 lookup 가능
            for (int i = 0; i < n; i++)
            {
                var et = entries[i].EventType;
                List<int> lst;
                if (!typeIdx.TryGetValue(et, out lst)) { lst = new List<int>(); typeIdx[et] = lst; }
                lst.Add(i);
            }

            foreach (var tmpl in all)
            {
                if (tmpl.Steps.Count == 0) continue;
                if (DisabledTemplates.Contains(tmpl.Name)) continue;
                var summary = new SequenceTemplateSummary { Template = tmpl };

                // 등록된 단계가 로그에 하나라도 없으면 "시퀀스 자체 없음" 처리
                bool allStepsPresent = true;
                foreach (var step in tmpl.Steps)
                { int cv; if (!r.TypeCounts.TryGetValue(step, out cv) || cv == 0) { allStepsPresent = false; break; } }
                if (!allStepsPresent)
                { summary.Status = "NoSequence";
                    r.SeqSummaries.Add(summary);
                    continue; }

                // ── 첫 스텝 인덱스 리스트 — 99% 헛스캔 제거 ──
                List<int> firstStepIdxs;
                if (!typeIdx.TryGetValue(tmpl.Steps[0], out firstStepIdxs) || firstStepIdxs.Count == 0)
                { summary.Status = "NoSequence"; r.SeqSummaries.Add(summary); continue; }

                int cycleNum = 0;
                bool hasStepTo = tmpl.StepTimeoutsMs != null && tmpl.StepTimeoutsMs.Count >= tmpl.Steps.Count - 1;
                var okDurations = new List<double>(); // OK 사이클 지속시간 수집 (완주한 케이스 전부)

                // ── ScopeKey 분기 한 번만 ──
                bool isSourceScope = tmpl.Scope == "source";
                // StepSources 사전 캐시
                bool hasStepSrc = tmpl.StepSources != null && tmpl.StepSources.Count > 0;
                string firstStepSrc = (hasStepSrc && tmpl.StepSources.Count > 0) ? tmpl.StepSources[0] : null;
                if (string.IsNullOrEmpty(firstStepSrc)) firstStepSrc = null;
                string firstStepType = tmpl.Steps[0];

                for (int fk = 0; fk < firstStepIdxs.Count; fk++)
                {
                    int i = firstStepIdxs[fk];
                    var startEntry = entries[i];
                    cycleNum++;
                    string cycleKey = isSourceScope ? (startEntry.Source ?? "") : null; // global 이면 사용 안 함
                    var result = new SequenceCheckResult { Template = tmpl, CycleNum = cycleNum, StartEntryId = startEntry.Id, StartTimeText = startEntry.TimeText };
                    if (summary.FirstStartEntryId < 0) { summary.FirstStartEntryId = startEntry.Id; summary.FirstStartTimeText = startEntry.TimeText; }
                    int stepIdx = 1; double windowMs = tmpl.MaxDurationMs;
                    var foundOrder = new List<string> { firstStepType };
                    int lastSeenIdx = i;
                    int prevStepIdxInEntries = i;
                    bool stepTimeoutHit = false;        // 중간 단계 TO 히트
                    bool terminalTimeoutHit = false;    // 전체 window 초과지만 terminal 존재
                    int terminalEntryId = -1;           // 실체 terminal step 엔트리 ID
                    int terminalIdx = -1;               // terminal step 의 entries 인덱스 (FindEntryIdxById O(N) 우회)
                    int nextCycleStartIdx = -1; // 다음 사이클 시작 (미응답 경계)
                    var stepEntryIds = new List<int> { startEntry.Id };
                    var startTime = startEntry.Time;

                    // 탐색 구간을 window 밖까지 확장 — "다음 첫 스텝" 또는 "로그 끝" 까지
                    //   (터미널 발견 또는 완주 시 즉시 break)
                    //   미응답 판정을 위해 window 초과 후에도 nextCycleStartIdx 까지 스캔 필요
                    //   다만 너무 멀리 가면 비용 폭증 → window * 2 로 상한 두면 안전
                    double scanLimitMs = windowMs * 2; // 최악의 경우 상한 (NoResponse 판정용)
                    for (int j = i + 1; j < n; j++)
                    {
                        var ej = entries[j];
                        // ScopeKey 분기 — global 모드는 비교 자체 스킵
                        if (isSourceScope && (ej.Source ?? "") != cycleKey) continue;
                        double elapsed = (ej.Time - startTime).TotalMilliseconds;
                        // window 큰 폭 초과 시 강제 종료 (NoResponse + scanLimit 초과)
                        if (elapsed > scanLimitMs) break;

                        // 다음 사이클 시작 감지 (첫 스텝 재등장)
                        if (ej.EventType == firstStepType && j != i)
                        {
                            bool srcOk = firstStepSrc == null || ej.Source == firstStepSrc;
                            if (srcOk)
                            {
                                nextCycleStartIdx = j;
                                break; // 탐색 종료 (터미널 못 찾았으면 NoResponse / MiddleMissing)
                            }
                        }

                        // step 매칭 — 빠른 type 비교 먼저
                        if (stepIdx < tmpl.Steps.Count && ej.EventType == tmpl.Steps[stepIdx])
                        {
                            // StepSources 체크 (대부분 미설정이라 빠름)
                            bool stepSrcMatch = !hasStepSrc || tmpl.StepSources.Count <= stepIdx
                                || string.IsNullOrEmpty(tmpl.StepSources[stepIdx])
                                || ej.Source == tmpl.StepSources[stepIdx];
                            if (stepSrcMatch)
                            {
                                bool isTerminal = (stepIdx == tmpl.Steps.Count - 1);
                                if (hasStepTo)
                                {
                                    double stepDelay = (ej.Time - entries[prevStepIdxInEntries].Time).TotalMilliseconds;
                                    double stepLimit = tmpl.StepTimeoutsMs[stepIdx - 1];
                                    if (stepLimit > 0 && stepDelay > stepLimit)
                                    {
                                        result.Issues.Add($"단계 타임아웃: {tmpl.Steps[stepIdx - 1]}→{tmpl.Steps[stepIdx]} {Theme.FmtDur(stepDelay)} (>{Theme.FmtDur(stepLimit)})");
                                        result.IssueEntryIds.Add(ej.Id);
                                        stepTimeoutHit = true;
                                    }
                                }
                                // 전체 window 초과 체크 (터미널 도달 시점)
                                if (isTerminal && elapsed > windowMs) terminalTimeoutHit = true;
                                foundOrder.Add(ej.EventType);
                                lastSeenIdx = j; prevStepIdxInEntries = j;
                                stepEntryIds.Add(ej.Id);
                                if (isTerminal) { terminalEntryId = ej.Id; terminalIdx = j; stepIdx++; break; }
                                stepIdx++;
                                continue;
                            }
                        }
                        // 중간 개입 (Reset/Stop/Error) — 정보성, 탐색은 계속
                        //   문자열 한 번씩만 비교 (switch 보다 if 체인이 빠름 — JIT 최적화)
                        var et2 = ej.EventType;
                        if (et2 == "Reset" || et2 == "Stop" || et2 == "Error")
                        {
                            result.Issues.Add($"중간 개입: {et2} @ {ej.TimeText}");
                            result.IssueEntryIds.Add(ej.Id);
                        }
                    }

                    // 누락된 중간 단계들
                    var missingSteps = new List<string>();
                    bool terminalFound = (terminalEntryId >= 0);
                    // 중간 단계 중 스킵된 것 탐지: terminal 발견했어도 중간이 빠졌을 수 있음
                    //   현재 로직은 순차 매칭이라 중간이 빠지면 터미널도 매칭 안 됨 → 별도 스캔 필요
                    //   단순화: stepIdx 가 Steps.Count 도달 못했으면 [stepIdx..] 가 missing
                    if (!terminalFound)
                    {
                        for (int k = stepIdx; k < tmpl.Steps.Count; k++) missingSteps.Add(tmpl.Steps[k]);
                    }

                    // 판정 분류
                    string failKind = null;
                    string failDetail = null;
                    if (stepTimeoutHit && !terminalTimeoutHit)
                    { // 중간 단계 TO (주황)
                        failKind = "StepTimeout";
                        // result.Issues 의 prefix 있는 항목에서 prefix 만 제거 (UI 좌측에 이미 "단계TO" 태그 있음)
                        const string prefix = "단계 타임아웃: ";
                        var found = result.Issues.FirstOrDefault(x => x.StartsWith(prefix));
                        failDetail = found != null ? found.Substring(prefix.Length) : "";
                    }
                    if (terminalTimeoutHit)
                    { // 전체 window 초과 터미널 도달 (빨강)
                        failKind = "TerminalTimeout";
                        double tot = terminalFound && terminalIdx >= 0 ? (entries[terminalIdx].Time - startTime).TotalMilliseconds : 0;
                        failDetail = $"{Theme.FmtDur(tot)} (>{Theme.FmtDur(windowMs)})";
                        result.Issues.Add($"끝 단계 타임아웃: {failDetail}");
                        result.IssueEntryIds.Add(terminalEntryId);
                    }
                    if (!terminalFound && missingSteps.Count > 0)
                    {
                        // 미응답 vs 누락 구분: 다음 사이클 시작이 있었으면 NoResponse, 없으면 NoResponse (로그 끝)
                        //   누락은 "중간이 빠지고 terminal 은 발견된" 케이스 — 현재 순차 매칭 로직에선 없음.
                        //   → 첫 스텝만 있고 그 다음 아무것도 없으면 NoResponse
                        //   → 일부 단계는 발견됐지만 terminal 에 못 닿으면 NoResponse (끝 스텝 부재 = 응답 없음)
                        if (failKind == null || failKind == "StepTimeout")
                        { // StepTimeout 이어도 terminal 부재면 NoResponse 승격
                            failKind = "NoResponse";
                            string reason = (nextCycleStartIdx >= 0) ? "다음 사이클 재시작" : "끝 스텝 없음";
                            failDetail = $"{reason} (누락 {missingSteps.Count}개: {string.Join(",", missingSteps)})";
                        }
                        foreach (var ms in missingSteps) result.Issues.Add($"누락: {ms}");
                        result.IssueEntryIds.Add(entries[lastSeenIdx].Id);
                    }

                    summary.TotalCycles++;
                    // OK 사이클 duration 수집 — terminal 에 도달하고 이슈 없는 경우
                    if (result.Issues.Count == 0 && failKind == null && terminalFound && terminalIdx >= 0)
                    {
                        double dur = (entries[terminalIdx].Time - startTime).TotalMilliseconds;
                        if (dur > 0) okDurations.Add(dur);
                    }
                    if (result.Issues.Count > 0 || failKind != null)
                    {
                        summary.IssueCycles++;
                        // 심각도: 빨강 = High, 주황 = Medium, 기타 = Low
                        bool isRed = (failKind == "TerminalTimeout" || failKind == "NoResponse");
                        bool isOrange = (failKind == "StepTimeout" || failKind == "MiddleMissing");
                        result.Severity = isRed ? "High" : isOrange ? "Medium" : "Low";
                        if (summary.Severity != "High")
                        { if (result.Severity == "High") summary.Severity = "High";
                            else if (summary.Severity != "Medium" && result.Severity == "Medium") summary.Severity = "Medium";
                            else if (string.IsNullOrEmpty(summary.Severity)) summary.Severity = result.Severity; }

                        if (summary.Failures.Count < 500)
                        {
                            string kind = failKind ?? "Interrupt";
                            string detail = failDetail ?? (result.Issues.Count > 0 ? result.Issues[0] : "기타");
                            var rel = new List<int>(stepEntryIds);
                            if (!terminalFound && entries[lastSeenIdx].Id != rel[rel.Count - 1]) rel.Add(entries[lastSeenIdx].Id);
                            summary.Failures.Add(new SeqFailure { CycleNum = cycleNum, EntryId = startEntry.Id, TimeText = startEntry.TimeText, Kind = kind, Detail = detail, RelatedIds = rel, TerminalEntryId = terminalEntryId });
                        }

                        r.SeqChecks.Add(result);
                        if (r.SeqChecks.Count > 500) break;
                    }
                }
                summary.Status = summary.TotalCycles == 0 ? "NoSequence" : summary.IssueCycles > 0 ? "HasIssues" : "AllOk";
                // OK 사이클 통계
                if (okDurations.Count > 0)
                {
                    double sum = 0, mn = double.MaxValue, mx = 0;
                    for (int k = 0; k < okDurations.Count; k++)
                    { double v = okDurations[k]; sum += v; if (v < mn) mn = v; if (v > mx) mx = v; }
                    summary.OkSampledCount = okDurations.Count;
                    summary.OkAvgMs = sum / okDurations.Count;
                    summary.OkMinMs = mn;
                    summary.OkMaxMs = mx;
                }
                r.SeqSummaries.Add(summary);
            }
            r.SeqChecks.Sort((a, b) => { int sa = a.Severity == "High" ? 2 : a.Severity == "Medium" ? 1 : 0;
                int sb = b.Severity == "High" ? 2 : b.Severity == "Medium" ? 1 : 0; return sb.CompareTo(sa); });
        }

        public static void ComputeCauses(IList<LogEntry> entries, int n, AnalysisResult r)
        {
            r.Causes.Clear();
            // 1. Enqueue/Complete 누락 + 사이클 지연
            int eqC = 0, coC = 0; foreach (var kv in r.TypeCounts) { if (kv.Key == "Enqueue") eqC = kv.Value; if (kv.Key == "Complete") coC = kv.Value; }
            if (eqC > coC + 5)
            {
                double avgCycle = 0; if (r.Cycles.Count > 0) { foreach (var c in r.Cycles) avgCycle += c.DeltaMs; avgCycle /= r.Cycles.Count; }
                var c1 = new CauseCandidate { Title = "처리 완료 누락/정체 의심", Confidence = eqC - coC > 20 ? "High" : "Medium", NavTab = "merged" };
                c1.Evidence.Add($"Enqueue({eqC}) > Complete({coC}) : {eqC - coC}건 미완료");
                if (avgCycle > 0) c1.Evidence.Add($"평균 사이클 {Theme.FmtDur(avgCycle)}");
                r.Causes.Add(c1);
            }
            // 2. 에러 버스트 + 동일 메시지 반복
            if (r.Bursts.Count >= 3)
            {
                var c2 = new CauseCandidate { Title = "반복 에러 루프 의심", Confidence = r.Bursts.Count >= 10 ? "High" : "Medium", NavTab = "merged" };
                c2.Evidence.Add($"에러 버스트 {r.Bursts.Count}건");
                c2.Evidence.Add($"최대 연속 에러: {r.Bursts.Max(b => b.Count)}회");
                c2.RelatedId = r.Bursts[0].Start.Id; c2.TimeRange = r.Bursts[0].Start.TimeText;
                r.Causes.Add(c2);
            }
            // 3. 특정 소스/컴포넌트 에러 편중
            if (n > 0 && r.ErrorCount > 5)
            {
                var errBySrc = new Dictionary<string, int>();
                for (int i = 0; i < n; i++) { if (!IsErr(entries[i].EventType)) continue; int v; if (errBySrc.TryGetValue(entries[i].Source, out v)) errBySrc[entries[i].Source] = v + 1; else errBySrc[entries[i].Source] = 1; }
                if (errBySrc.Count > 0)
                {
                    // OrderByDescending().First() → 수동 max
                    string topKey = null; int topVal = -1;
                    foreach (var kv in errBySrc) if (kv.Value > topVal) { topVal = kv.Value; topKey = kv.Key; }
                    if (topVal >= r.ErrorCount * 0.6 && r.ErrorCount > 10)
                    {
                        var c3 = new CauseCandidate { Title = $"{topKey} 모듈 편중 장애 의심", Confidence = topVal >= r.ErrorCount * 0.8 ? "High" : "Medium", NavTab = "merged" };
                        c3.Evidence.Add($"{topKey}: {topVal}건 / 전체 에러 {r.ErrorCount}건 ({(topVal * 100.0 / r.ErrorCount):F0}%)");
                        r.Causes.Add(c3);
                    }
                }
            }
            // 4. 비가동 갭 다수
            if (r.Gaps.Count >= 5)
            {
                var bigGaps = r.Gaps.Where(g => g.DeltaMs > 30000).ToList();
                if (bigGaps.Count >= 3)
                {
                    var c4 = new CauseCandidate { Title = "장시간 비가동 구간 다수", Confidence = bigGaps.Count >= 10 ? "High" : "Medium", NavTab = "gap" };
                    c4.Evidence.Add($"30초+ 갭: {bigGaps.Count}건");
                    c4.Evidence.Add($"최대 갭: {(r.Gaps[0].DeltaMs / 60000):F1}분 ({r.Gaps[0].Before.TimeText})");
                    c4.RelatedId = r.Gaps[0].Before.Id; c4.TimeRange = r.Gaps[0].Before.TimeText;
                    r.Causes.Add(c4);
                }
            }
            // 에러 버스트 c2의 자식: 버스트별 상세
            if (r.Bursts.Count >= 3)
            {
                var parent = r.Causes.FirstOrDefault(c => c.Title == "반복 에러 루프 의심");
                if (parent != null)
                {
                    int show = Math.Min(r.Bursts.Count, 3);
                    for (int k = 0; k < show; k++)
                    { var b = r.Bursts[k];
                        var cs = new CauseCandidate { Title = $"버스트 {k + 1} @ {b.Start.TimeText}", Confidence = "Low", NavTab = "merged", RelatedId = b.Start.Id };
                        cs.Evidence.Add($"{b.Count}회 연속 ({Theme.FmtDur(b.DurationMs)})");
                        parent.Children.Add(cs); }
                }
            }
            // Top 3 정렬
            r.Causes = r.Causes.OrderByDescending(c => c.Confidence == "High" ? 2 : c.Confidence == "Medium" ? 1 : 0).Take(5).ToList();
        }

        private static Encoding DetEnc(string path)
        {
            byte[] buf; using (var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
            { int len = (int)Math.Min(4096, fs.Length); buf = new byte[len]; fs.Read(buf, 0, len); }
            if (buf.Length >= 3 && buf[0] == 0xEF && buf[1] == 0xBB && buf[2] == 0xBF) return Encoding.UTF8;
            bool hi = false; for (int i = 0; i < buf.Length; i++) if (buf[i] > 0x7F) { hi = true; break; }
            if (!hi) return Encoding.UTF8;
            try { var cp = Encoding.GetEncoding(949); string d = cp.GetString(buf); for (int i = 0; i < d.Length; i++) if (d[i] >= 0xAC00 && d[i] <= 0xD7AF) return cp; } catch { }
            return Encoding.UTF8;
        }
    }
}
