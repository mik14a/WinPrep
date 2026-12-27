using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using WinPrep.Core.PInvoke;

namespace WinPrep.Core;

/// <summary>
/// ユーザーセッション上のプロセスを一掃し、explorer を再起動する。
/// </summary>
sealed class ProcessKiller
{
    /// <summary>ユーザーが確認で中止した。</summary>
    public const int ExitCancelled = 5;

    public ProcessKiller(
        bool force,
        bool dryRun,
        bool autoClose = false,
        IEnumerable<string>? keepProcessNames = null) {
        _force = force;
        _dryRun = dryRun;
        _autoClose = autoClose;
        _elevated = Elevation.IsAdministrator();
        _keepProcessNames = NormalizeKeepNames(keepProcessNames);
    }

    public int Run() {
        var code = RunCore();
        WaitIfInteractive();
        return code;
    }

    int RunCore() {
        var selfId = Process.GetCurrentProcess().Id;
        var parentMap = BuildParentMap();
        var doNotKill = BuildDoNotKill(selfId, parentMap, out var doNotKillReasons);
        foreach (var name in _keepProcessNames) {
            ProtectByName(doNotKill, doNotKillReasons, name, $"--keep ({name})");
        }

        Trace.TraceInformation("=== WinPrep kill: 運用開始前のプロセス一掃 ===");
        Trace.TraceVerbose($"PID={selfId}  Session={Process.GetCurrentProcess().SessionId}");
        Trace.TraceVerbose($"起動系統（保護）: {FormatDoNotKill(doNotKill, parentMap, selfId)}");
        if (_keepProcessNames.Count > 0) {
            Trace.TraceVerbose(
                "オプション保護 (--keep): "
                + string.Join(", ", _keepProcessNames.OrderBy(n => n, StringComparer.OrdinalIgnoreCase)));
        }
        var consolePids = GetOwnConsoleProcessIds();
        if (consolePids.Count > 0) {
            Trace.TraceVerbose(
                "自コンソール: "
                + string.Join(", ", consolePids.Select(pid => $"{GuessName(pid)}({pid})")));
        }
        if (_dryRun) Trace.TraceInformation("[DRY-RUN] 実際には終了しません。");
        Trace.TraceInformation("");

        var entries = CollectEntries(selfId, doNotKill, doNotKillReasons);
        var targets = entries.Where(e => e.SkipReason == null).ToList();
        var skipped = entries.Where(e => e.SkipReason != null).ToList();

        Trace.TraceInformation($"一覧: kill={targets.Count}, skip={skipped.Count}");
        Trace.TraceVerbose(new string('-', 72));
        foreach (var e in entries) {
            var title = string.IsNullOrEmpty(e.Title) ? "" : $"  \"{e.Title}\"";
            if (e.SkipReason == null) {
                Trace.TraceVerbose($"  KILL  [{e.SessionId}] {e.Name,-24} PID={e.Id,-6}{title}");
            } else {
                Trace.TraceVerbose($"  SKIP  [{e.SessionId}] {e.Name,-24} PID={e.Id,-6}{title}  ({e.SkipReason})");
            }
        }
        Trace.TraceVerbose(new string('-', 72));

        var killed = 0;
        var failed = 0;
        var skippedRun = 0;

        if (targets.Count == 0) {
            Trace.TraceInformation("終了対象のユーザープロセスはありません。");
        } else {
            if (!_force && !_dryRun) {
                // ショートカットやリダイレクト起動だと ReadLine が即 null になり、黙って N 扱いになる
                if (Console.IsInputRedirected) {
                    Trace.TraceInformation("標準入力が対話的ではないため確認できません。");
                    Trace.TraceInformation("ショートカット等から実行する場合は -y / --yes を付けてください。");
                    return ExitCancelled;
                }

                Console.Write($"KILL {targets.Count} 件をすべて終了しますか？ [y/N]: ");
                var answer = Console.ReadLine()?.Trim();
                if (!string.Equals(answer, "y", StringComparison.OrdinalIgnoreCase)
                    && !string.Equals(answer, "yes", StringComparison.OrdinalIgnoreCase)) {
                    Trace.TraceInformation("中止しました。");
                    return ExitCancelled;
                }
            }

            if (!_dryRun && _elevated) {
                Trace.TraceVerbose("=== privileges ===");
                TokenPrivileges.EnsureDebugPrivilege();
                Trace.TraceVerbose("");
            }

            Trace.TraceVerbose("=== execute ===");
            foreach (var t in targets) {
                try {
                    if (_dryRun) {
                        Trace.TraceVerbose($"  OK    would kill {t.Name} ({t.Id})");
                        killed++;
                        continue;
                    }

                    if (doNotKill.Contains(t.Id)) {
                        var why = doNotKillReasons.TryGetValue(t.Id, out var r) ? r : "保護対象";
                        Trace.TraceVerbose($"  SKIP  {t.Name} ({t.Id}): {why}");
                        skippedRun++;
                        continue;
                    }

                    if (!IsAlive(t.Id)) {
                        Trace.TraceVerbose($"  SKIP  {t.Name} ({t.Id}): 既に終了");
                        skippedRun++;
                        continue;
                    }

                    KillProcessTree(t.Id, doNotKill);
                    if (IsAlive(t.Id)) {
                        TerminatePid(t.Id);
                    }

                    if (IsAlive(t.Id)) {
                        if (!_elevated) {
                            skippedRun++;
                            Trace.TraceVerbose($"  SKIP  {t.Name} ({t.Id}): 権限不足");
                        } else {
                            failed++;
                            Trace.TraceVerbose($"  FAIL  {t.Name} ({t.Id}): still alive");
                        }
                    } else {
                        killed++;
                        Trace.TraceVerbose($"  OK    killed {t.Name} ({t.Id})");
                    }
                } catch (Win32Exception ex) when (!_elevated && ex.NativeErrorCode == 5) {
                    skippedRun++;
                    Trace.TraceVerbose($"  SKIP  {t.Name} ({t.Id}): アクセス拒否");
                } catch (Exception ex) {
                    failed++;
                    Trace.TraceVerbose($"  FAIL  {t.Name} ({t.Id}): {ex.Message}");
                }
            }
        }

        Trace.TraceInformation("");
        var explorerOk = true;
        if (_dryRun) {
            Trace.TraceInformation("[DRY-RUN] explorer 再起動はスキップします。");
        } else {
            // ショートカット起動だと親が explorer になるが、それでも本体は落とす（トレイ再構築のため）
            explorerOk = RestartExplorer();
        }

        Trace.TraceInformation("");
        Trace.TraceInformation($"完了: ok={killed}, fail={failed}, skip={skipped.Count + skippedRun}");
        if (_dryRun) {
            Trace.TraceInformation("dry-run 完了（プロセス終了・explorer 再起動は未実施）。");
        } else if (explorerOk) {
            Trace.TraceInformation("ユーザーアプリを落とし、explorer を再起動しました。");
        } else {
            Trace.TraceInformation("ユーザーアプリを落としましたが、explorer 再起動に失敗しました。");
        }
        return failed == 0 && explorerOk ? 0 : 2;
    }

    void WaitIfInteractive() {
        if (_autoClose || Console.IsInputRedirected) return;
        Trace.TraceInformation("何かキーを押すと終了します。");
        try {
            _ = Console.ReadKey(intercept: true);
        } catch {
            // コンソール無し等
        }
    }

    readonly bool _force;
    readonly bool _dryRun;
    readonly bool _autoClose;
    readonly bool _elevated;
    readonly HashSet<string> _keepProcessNames;

    static HashSet<string> NormalizeKeepNames(IEnumerable<string>? names) {
        HashSet<string> set = [with(StringComparer.OrdinalIgnoreCase)];
        if (names == null) return set;

        foreach (var raw in names) {
            if (string.IsNullOrWhiteSpace(raw)) continue;
            var name = raw.Trim();
            if (name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
                name = name.Substring(0, name.Length - 4);
            if (name.Length == 0) continue;
            set.Add(name);
        }

        return set;
    }

    static void ProtectByName(
        HashSet<int> doNotKill,
        Dictionary<int, string> reasons,
        string processName,
        string reason) {
        foreach (var p in Process.GetProcessesByName(processName)) {
            try {
                doNotKill.Add(p.Id);
                if (!reasons.ContainsKey(p.Id))
                    reasons[p.Id] = reason;
            } finally {
                try { p.Dispose(); } catch { }
            }
        }
    }

    readonly struct Entry
    {
        public readonly int Id;
        public readonly string Name;
        public readonly int SessionId;
        public readonly string Title;
        public readonly string? SkipReason;

        public Entry(int id, string name, int sessionId, string title, string? skipReason) {
            Id = id;
            Name = name;
            SessionId = sessionId;
            Title = title ?? "";
            SkipReason = skipReason;
        }
    }

    List<Entry> CollectEntries(
        int selfId,
        HashSet<int> doNotKill,
        Dictionary<int, string> doNotKillReasons) {
        List<Entry> entries = [];
        var session0 = 0;
        var inaccessible = 0;

        var all = Process.GetProcesses();
        try {
            foreach (var p in all) {
                try {
                    if (p.Id is 0 or 4) continue;

                    int sessionId;
                    try {
                        sessionId = p.SessionId;
                    } catch {
                        inaccessible++;
                        continue;
                    }

                    if (sessionId == 0) {
                        session0++;
                        continue;
                    }

                    string title;
                    try {
                        title = string.IsNullOrWhiteSpace(p.MainWindowTitle) ? "" : p.MainWindowTitle.Trim();
                    } catch {
                        title = "";
                    }

                    string? reason = null;
                    if (p.Id == selfId) {
                        reason = "自身";
                    } else if (_keepProcessNames.Contains(p.ProcessName)) {
                        reason = $"--keep ({p.ProcessName})";
                    } else if (_protectedNames.Contains(p.ProcessName)) {
                        reason = $"保護名 ({p.ProcessName})";
                    } else if (_protectedPrefixes.FirstOrDefault(prefix =>
                                   p.ProcessName.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) is { } hit) {
                        reason = $"保護プレフィックス ({hit}*)";
                    } else if (doNotKill.Contains(p.Id)) {
                        reason = doNotKillReasons.TryGetValue(p.Id, out var r) ? r : "起動系統/自コンソール";
                    }

                    entries.Add(new Entry(p.Id, p.ProcessName, sessionId, title, reason));
                } catch {
                    inaccessible++;
                }
            }
        } finally {
            foreach (var p in all) {
                try { p.Dispose(); } catch { }
            }
        }

        if (session0 > 0)
            Trace.TraceVerbose($"Session 0 は一覧外（{session0} プロセス）");
        if (inaccessible > 0)
            Trace.TraceVerbose($"情報取得不可は一覧外（{inaccessible} プロセス）");

        return entries
            .OrderBy(e => e.SkipReason != null) // KILL を先に
            .ThenBy(e => e.Name, StringComparer.OrdinalIgnoreCase)
            .ThenBy(e => e.Id)
            .ToList();
    }

    /// <summary>
    /// explorer 本体だけ落とす（ツリー殺しは自プロセスを巻き込み得るので使わない）。
    /// 親が explorer でもスキップしない（ショートカット起動で親が explorer になる）。
    /// </summary>
    internal static bool RestartExplorer() {
        Trace.TraceInformation("explorer を再起動します…");
        var stopped = StopExplorer();
        var started = StartExplorer();
        return stopped && started;
    }

    /// <summary>explorer 本体だけを止める。tray は削除前に止めて書き戻しを防ぐ。</summary>
    internal static bool StopExplorer() {
        var ok = true;

        foreach (var p in Process.GetProcessesByName("explorer")) {
            try {
                Trace.TraceVerbose($"  ...    stopping explorer ({p.Id})");
                TerminatePid(p.Id);
                if (!p.WaitForExit(5000) && IsAlive(p.Id)) {
                    Trace.TraceInformation($"  FAIL  explorer ({p.Id}): wait timeout");
                    ok = false;
                } else {
                    Trace.TraceVerbose($"  OK    stopped explorer ({p.Id})");
                }
            } catch (Exception ex) {
                Trace.TraceInformation($"  FAIL  explorer ({p.Id}): {ex.Message}");
                ok = false;
            } finally {
                try { p.Dispose(); } catch { }
            }
        }

        return ok;
    }

    /// <summary>explorer を起動する。</summary>
    internal static bool StartExplorer() {
        var explorerPath = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.Windows),
            "explorer.exe");

        try {
            Process.Start(new ProcessStartInfo {
                FileName = explorerPath,
                UseShellExecute = true,
            });
            Trace.TraceVerbose("  OK    started explorer");
        } catch (Exception ex) {
            Trace.TraceInformation($"  FAIL  start explorer: {ex.Message}");
            return false;
        }

        return true;
    }

    /// <summary>
    /// .NET Framework に Process.Kill(entireProcessTree) が無いため、子から順に落とす。
    /// doNotKill（自身・祖先）は触れない。
    /// </summary>
    static void KillProcessTree(int pid, HashSet<int> doNotKill) {
        if (doNotKill.Contains(pid)) return;

        foreach (var childId in GetChildProcessIds(pid)) {
            try {
                KillProcessTree(childId, doNotKill);
            } catch {
                // 既に終了している等は無視
            }
        }

        if (doNotKill.Contains(pid)) return;
        if (!IsAlive(pid)) return;
        TerminatePid(pid);
    }

    static void TerminatePid(int pid) {
        var access = Kernel32.ProcessAccessFlags.Terminate | Kernel32.ProcessAccessFlags.Synchronize;
        var h = Kernel32.OpenProcess(access, false, pid);
        if (h == IntPtr.Zero) {
            var err = Marshal.GetLastWin32Error();
            if (err == Kernel32.ErrorInvalidParameter || !IsAlive(pid)) return;
            throw new Win32Exception(err);
        }

        try {
            if (!Kernel32.TerminateProcess(h, 1)) {
                var err = Marshal.GetLastWin32Error();
                if (!IsAlive(pid)) return;
                throw new Win32Exception(err);
            }

            _ = Kernel32.WaitForSingleObject(h, 2000);
        } finally {
            _ = Kernel32.CloseHandle(h);
        }

        // TerminateProcess は要求受付後すぐ戻ることがあるので短く待つ
        for (var i = 0; i < 10 && IsAlive(pid); i++) {
            Thread.Sleep(50);
        }
    }

    static bool IsAlive(int pid) {
        if (pid <= 0) return false;
        try {
            using var p = Process.GetProcessById(pid);
            p.Refresh();
            return !p.HasExited;
        } catch (ArgumentException) {
            return false;
        } catch (InvalidOperationException) {
            return false;
        }
    }

    static HashSet<int> BuildDoNotKill(
        int selfId,
        Dictionary<int, int> parentMap,
        out Dictionary<int, string> reasons) {
        HashSet<int> set = [selfId];
        reasons = new Dictionary<int, string> { [selfId] = "自身" };

        var current = selfId;
        for (var i = 0; i < 16; i++) {
            if (!parentMap.TryGetValue(current, out var parent) || parent <= 0) break;
            // explorer より上は辿らない（ショートカットで親が explorer のときのゴミ PID を拾わない）
            if (GuessName(parent).Equals("explorer", StringComparison.OrdinalIgnoreCase))
                break;

            set.Add(parent);
            if (!reasons.ContainsKey(parent))
                reasons[parent] = $"起動系統 (祖先 {GuessName(parent)})";
            current = parent;
        }

        // 自コンソールにぶら下がるプロセス（conhost / 起動元シェル等）は殺さない。
        // ショートカット起動では conhost が子になり祖先保護に入らず、殺すと即死する。
        foreach (var pid in GetOwnConsoleProcessIds()) {
            if (pid <= 0) continue;
            set.Add(pid);
            if (!reasons.ContainsKey(pid))
                reasons[pid] = $"自コンソール ({GuessName(pid)})";
        }

        foreach (var childId in GetChildProcessIds(selfId)) {
            if (!GuessName(childId).Equals("conhost", StringComparison.OrdinalIgnoreCase))
                continue;
            set.Add(childId);
            if (!reasons.ContainsKey(childId))
                reasons[childId] = "自コンソール (子 conhost)";
        }

        return set;
    }

    static List<int> GetOwnConsoleProcessIds() {
        List<int> result = [];
        try {
            var buf = new uint[64];
            var n = Kernel32.GetConsoleProcessList(buf, (uint)buf.Length);
            if (n == 0) return result;
            if (n > buf.Length) {
                buf = new uint[n];
                n = Kernel32.GetConsoleProcessList(buf, (uint)buf.Length);
            }

            for (uint i = 0; i < n; i++)
                result.Add((int)buf[i]);
        } catch {
            // コンソール無し等
        }

        // フォールバック: コンソール HWND の担当プロセス
        try {
            var hwnd = Kernel32.GetConsoleWindow();
            if (hwnd != IntPtr.Zero) {
                _ = User32.GetWindowThreadProcessId(hwnd, out var pid);
                if (pid != 0 && !result.Contains((int)pid))
                    result.Add((int)pid);
            }
        } catch {
            // ignore
        }

        return result;
    }

    /// <summary>ショートカット起動と管理者 cmd で祖先が違うのをログで見分けられるようにする。</summary>
    static string FormatDoNotKill(HashSet<int> doNotKill, Dictionary<int, int> parentMap, int selfId) {
        List<string> chain = [];
        HashSet<int> inChain = [];
        var current = selfId;
        for (var i = 0; i < 16; i++) {
            chain.Add($"{GuessName(current)}({current})");
            inChain.Add(current);
            if (!parentMap.TryGetValue(current, out var parent) || parent <= 0 || !doNotKill.Contains(parent))
                break;
            current = parent;
        }

        var extras = doNotKill
            .Where(pid => !inChain.Contains(pid))
            .OrderBy(pid => pid)
            .Select(pid => $"{GuessName(pid)}({pid})")
            .ToList();

        return extras.Count == 0 ? string.Join(" ← ", chain) : string.Join(" ← ", chain) + " | + " + string.Join(", ", extras);
    }

    static string GuessName(int pid) {
        try {
            using var p = Process.GetProcessById(pid);
            return p.ProcessName;
        } catch {
            return "?";
        }
    }

    static Dictionary<int, int> BuildParentMap() {
        Dictionary<int, int> map = [];
        var h = Kernel32.CreateToolhelp32Snapshot(Kernel32.TH32CS_SNAPPROCESS, 0);
        if (h == IntPtr.Zero || h == new IntPtr(-1)) return map;

        try {
            Kernel32.PROCESSENTRY32 entry = new() { dwSize = (uint)Marshal.SizeOf(typeof(Kernel32.PROCESSENTRY32)) };
            if (!Kernel32.Process32First(h, ref entry)) return map;

            do {
                map[(int)entry.th32ProcessID] = (int)entry.th32ParentProcessID;
            } while (Kernel32.Process32Next(h, ref entry));
        } finally {
            _ = Kernel32.CloseHandle(h);
        }

        return map;
    }

    static List<int> GetChildProcessIds(int parentId) {
        List<int> children = [];
        var h = Kernel32.CreateToolhelp32Snapshot(Kernel32.TH32CS_SNAPPROCESS, 0);
        if (h == IntPtr.Zero || h == new IntPtr(-1)) return children;

        try {
            Kernel32.PROCESSENTRY32 entry = new() { dwSize = (uint)Marshal.SizeOf(typeof(Kernel32.PROCESSENTRY32)) };
            if (!Kernel32.Process32First(h, ref entry)) return children;

            do {
                if (entry.th32ParentProcessID == (uint)parentId)
                    children.Add((int)entry.th32ProcessID);
            } while (Kernel32.Process32Next(h, ref entry));
        } finally {
            _ = Kernel32.CloseHandle(h);
        }

        return children;
    }

    // 名前の前方一致（セキュリティ製品のユーザーセッション側）
    static readonly string[] _protectedPrefixes =
    {
        "MsMpEng", "NisSrv", "SecurityHealth", "SgrmBroker",
        "MsSense", "Sense",
    };

    // 運用開始ゲート向け: 切れるものは切る。
    // Session 0 は呼び出し側で除外済み。
    // 起動元シェル / コンソール / WT は名前では守らず doNotKill（祖先）に任せる
    // （余った pwsh 窓などは落とす。起動に使った系統だけ残る）。
    // explorer は本ループでは残し、RestartExplorer で入れ替える。
    static readonly HashSet<string> _protectedNames =
    [
        with(StringComparer.OrdinalIgnoreCase),
        // インタラクティブ セッションの骨格
        "csrss",
        "winlogon",
        "dwm",
        "fontdrvhost",

        // 後段で再起動する
        "explorer",

        // リモートで自分を閉じ込めない
        "sshd",
        "ssh-agent",

        // per-user サービス宿主（落とすとセッションが壊れやすい）
        "svchost",

        // 本ツール
        "WinPrep",
    ];
}
