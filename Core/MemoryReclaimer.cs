using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using WinPrep.Core.PInvoke;

namespace WinPrep.Core;

/// <summary>
/// ワーキングセット・スタンバイリスト等のメモリ解放。
/// Mem Reduct 相当の解放系をカバーする。
/// </summary>
class MemoryReclaimer
{
    readonly bool _dryRun;

    public MemoryReclaimer(bool dryRun) {
        _dryRun = dryRun;
        // 管理者でも Se*Privilege は既定で無効。NtSetSystemInformation 前に有効化する。
        if (!_dryRun && Elevation.IsAdministrator()) {
            Trace.TraceVerbose("");
            Trace.TraceVerbose("=== privileges ===");
            TokenPrivileges.EnsureMemoryPrivileges();
        }
    }

    public TrimResult TrimAllProcessWorkingSets() {
        BeginPhase("trim (per-process EmptyWorkingSet)");
        var before = Capture();

        var total = 0;
        var trimmed = 0;
        var denied = 0;
        var failed = 0;
        long freedApprox = 0;

        foreach (var p in Process.GetProcesses()) {
            total++;
            try {
                var name = SafeProcessName(p);
                var wsBefore = SafeWorkingSet(p);

                if (_dryRun) {
                    Trace.TraceVerbose($"  [dry-run] trim pid={p.Id,-6} name={name,-24} ws={FormatWs(wsBefore)}");
                    continue;
                }

                var ok = TryEmptyWorkingSet(p.Id, out var error);
                if (ok) {
                    trimmed++;
                    var wsAfter = SafeWorkingSet(p);
                    if (wsBefore is long b && wsAfter is long a && b > a) {
                        freedApprox += b - a;
                    }
                    Trace.TraceVerbose(
                        $"  trim ok  pid={p.Id,-6} name={name,-24} ws {FormatWs(wsBefore)} → {FormatWs(wsAfter)}");
                } else if (error == 5) {
                    denied++;
                    Trace.TraceVerbose(
                        $"  trim denied pid={p.Id,-6} name={name,-24} ws={FormatWs(wsBefore)}");
                } else {
                    failed++;
                    Trace.TraceVerbose(
                        $"  trim fail pid={p.Id,-6} name={name,-24} win32={error} ws={FormatWs(wsBefore)}");
                }
            } catch {
                failed++;
                Trace.TraceVerbose("  trim fail pid=? name=? (exception)");
            } finally {
                try { p.Dispose(); } catch { }
            }
        }

        Trace.TraceVerbose($"  trim tally: total={total} trimmed={trimmed} denied={denied} failed={failed}");
        if (!_dryRun && freedApprox > 0) {
            Trace.TraceVerbose($"  trim approx WS drop (readable procs): {MemorySnapshot.FormatBytes((ulong)freedApprox)}");
        }
        EndPhase(before);

        return new TrimResult(total, trimmed, denied, failed, skipped: false, dryRun: _dryRun);
    }

    public StandbyPurgeResult PurgeStandbyList() {
        return RunMemoryListCommand(
            Ntdll.MemoryListCommand.MemoryPurgeStandbyList,
            "standby list",
            "purge standby list",
            "standby purge"
        );
    }

    public StandbyPurgeResult EmptySystemWorkingSets() {
        return RunMemoryListCommand(
            Ntdll.MemoryListCommand.MemoryEmptyWorkingSets,
            "system working sets",
            "empty system working sets",
            "system working set purge"
        );
    }

    public StandbyPurgeResult FlushModifiedList() {
        return RunMemoryListCommand(
            Ntdll.MemoryListCommand.MemoryFlushModifiedList,
            "modified page list",
            "flush modified list",
            "modified list flush"
        );
    }

    public StandbyPurgeResult PurgeLowPriorityStandbyList() {
        return RunMemoryListCommand(
            Ntdll.MemoryListCommand.MemoryPurgeLowPriorityStandbyList,
            "low-priority standby list",
            "purge low-priority standby list",
            "low-priority standby purge"
        );
    }

    /// <summary>
    /// System file cache（Mem Reduct: System file cache / System working set）。
    /// </summary>
    public StandbyPurgeResult EmptySystemFileCache() {
        BeginPhase("system file cache (SystemFileCacheInformationEx)");
        var before = Capture();

        if (_dryRun) {
            Trace.TraceVerbose("  [dry-run] empty system file cache");
            EndPhase(before);
            return new StandbyPurgeResult(skipped: false, attempted: true, success: true, ntstatus: 0, message: "dry-run");
        }

        var maxSizeT = UIntPtr.Size == 8 ? new UIntPtr(ulong.MaxValue) : new UIntPtr(uint.MaxValue);
        var info = new Ntdll.SYSTEM_FILECACHE_INFORMATION {
            MinimumWorkingSet = maxSizeT,
            MaximumWorkingSet = maxSizeT,
        };
        var size = Marshal.SizeOf(typeof(Ntdll.SYSTEM_FILECACHE_INFORMATION));
        var ptr = Marshal.AllocHGlobal(size);
        try {
            Marshal.StructureToPtr(info, ptr, false);
            Trace.TraceVerbose($"  NtSetSystemInformation class=SystemFileCacheInformationEx(0x51) size={size}");
            var status = Ntdll.NtSetSystemInformation(
                (int)Ntdll.SystemInformationClass.SystemFileCacheInformationEx,
                ptr,
                size
            );
            var result = ToPurgeResult(status, "system file cache");
            EndPhase(before);
            return result;
        } finally {
            Marshal.FreeHGlobal(ptr);
        }
    }

    /// <summary>
    /// Registry cache flush（win8.1+）。
    /// </summary>
    public StandbyPurgeResult FlushRegistryCache() {
        BeginPhase("registry cache (SystemRegistryReconciliationInformation)");
        var before = Capture();

        if (_dryRun) {
            Trace.TraceVerbose("  [dry-run] flush registry cache");
            EndPhase(before);
            return new StandbyPurgeResult(skipped: false, attempted: true, success: true, ntstatus: 0, message: "dry-run");
        }

        Trace.TraceVerbose("  NtSetSystemInformation class=SystemRegistryReconciliationInformation(0x9B) len=0");
        var status = Ntdll.NtSetSystemInformation(
            (int)Ntdll.SystemInformationClass.SystemRegistryReconciliationInformation,
            IntPtr.Zero,
            0
        );
        var result = ToPurgeResult(status, "registry cache");
        EndPhase(before);
        return result;
    }

    /// <summary>
    /// Combine memory lists（win10+）。
    /// </summary>
    public StandbyPurgeResult CombineMemoryLists() {
        BeginPhase("combine memory lists (SystemCombinePhysicalMemoryInformation)");
        var before = Capture();

        if (_dryRun) {
            Trace.TraceVerbose("  [dry-run] combine memory lists");
            EndPhase(before);
            return new StandbyPurgeResult(skipped: false, attempted: true, success: true, ntstatus: 0, message: "dry-run");
        }

        var info = new Ntdll.MEMORY_COMBINE_INFORMATION_EX();
        var size = Marshal.SizeOf(typeof(Ntdll.MEMORY_COMBINE_INFORMATION_EX));
        var ptr = Marshal.AllocHGlobal(size);
        try {
            Marshal.StructureToPtr(info, ptr, false);
            Trace.TraceVerbose($"  NtSetSystemInformation class=SystemCombinePhysicalMemoryInformation(0x82) size={size}");
            var status = Ntdll.NtSetSystemInformation(
                (int)Ntdll.SystemInformationClass.SystemCombinePhysicalMemoryInformation,
                ptr,
                size
            );

            if (status == 0) {
                var after = Marshal.PtrToStructure<Ntdll.MEMORY_COMBINE_INFORMATION_EX>(ptr);
                var pages = after.PagesCombined.ToUInt64();
                var bytes = pages * (ulong)Environment.SystemPageSize;
                Trace.TraceVerbose(
                    $"  combine ok  pagesCombined={pages} (~{MemorySnapshot.FormatBytes(bytes)})");
                EndPhase(before);
                return new StandbyPurgeResult(skipped: false, attempted: true, success: true, ntstatus: status, message: "ok");
            }

            var result = ToPurgeResult(status, "combine memory lists");
            EndPhase(before);
            return result;
        } finally {
            Marshal.FreeHGlobal(ptr);
        }
    }

    /// <summary>
    /// Modified file cache — 各ボリュームへ FlushFileBuffers。
    /// </summary>
    public StandbyPurgeResult FlushVolumeCache() {
        BeginPhase("volume cache (FlushFileBuffers per drive)");
        var before = Capture();

        if (_dryRun) {
            Trace.TraceVerbose("  [dry-run] flush volume cache");
            EndPhase(before);
            return new StandbyPurgeResult(skipped: false, attempted: true, success: true, ntstatus: 0, message: "dry-run");
        }

        var mask = Kernel32.GetLogicalDrives();
        Trace.TraceVerbose($"  logicalDrives mask=0x{mask:X8}");
        var ok = 0;
        var fail = 0;

        for (var i = 0; i < 26; i++) {
            if ((mask & (1u << i)) == 0) continue;

            var letter = (char)('A' + i);
            var path = $@"\\.\{letter}:";
            var h = Kernel32.CreateFile(
                path,
                Kernel32.GENERIC_READ | Kernel32.GENERIC_WRITE,
                Kernel32.FILE_SHARE_READ | Kernel32.FILE_SHARE_WRITE,
                IntPtr.Zero,
                Kernel32.OPEN_EXISTING,
                0,
                IntPtr.Zero);

            if (h == IntPtr.Zero || h == Kernel32.InvalidHandleValue) {
                fail++;
                Trace.TraceVerbose($"  volume {letter}: skip open win32={Marshal.GetLastWin32Error()}");
                continue;
            }

            try {
                if (Kernel32.FlushFileBuffers(h)) {
                    ok++;
                    Trace.TraceVerbose($"  volume {letter}: FlushFileBuffers ok");
                } else {
                    fail++;
                    Trace.TraceVerbose($"  volume {letter}: FlushFileBuffers fail win32={Marshal.GetLastWin32Error()}");
                }
            } finally {
                Kernel32.CloseHandle(h);
            }
        }

        Trace.TraceVerbose($"  volume tally: ok={ok} fail/skip={fail}");
        EndPhase(before);

        return ok > 0
            ? new StandbyPurgeResult(skipped: false, attempted: true, success: true, ntstatus: 0, message: $"ok ({ok} volumes)")
            : new StandbyPurgeResult(
            skipped: false,
            attempted: true,
            success: false,
            ntstatus: unchecked((int)0xC0000001),
            message: fail == 0 ? "no volumes" : $"all failed ({fail})");
    }

    StandbyPurgeResult RunMemoryListCommand(
        Ntdll.MemoryListCommand commandEnum,
        string phaseTitle,
        string dryRunLabel,
        string logPrefix) {
        BeginPhase($"{phaseTitle} (MemoryListCommand={(int)commandEnum})");
        var before = Capture();

        if (_dryRun) {
            Trace.TraceVerbose($"  [dry-run] {dryRunLabel}");
            EndPhase(before);
            return new StandbyPurgeResult(skipped: false, attempted: true, success: true, ntstatus: 0, message: "dry-run");
        }

        var command = (int)commandEnum;
        var size = Marshal.SizeOf(typeof(int));
        var ptr = Marshal.AllocHGlobal(size);
        try {
            Marshal.WriteInt32(ptr, command);
            Trace.TraceVerbose(
                $"  NtSetSystemInformation class=SystemMemoryListInformation(0x50) command={command}");
            var status = Ntdll.NtSetSystemInformation(
                (int)Ntdll.SystemInformationClass.SystemMemoryListInformation,
                ptr,
                size
            );
            var result = ToPurgeResult(status, logPrefix);
            EndPhase(before);
            return result;
        } finally {
            Marshal.FreeHGlobal(ptr);
        }
    }

    static void BeginPhase(string title) {
        Trace.TraceVerbose("");
        Trace.TraceVerbose($"=== {title} ===");
    }

    static MemorySnapshot? Capture() {
        if (!Trace.IsVerbose) return null;
        if (!MemorySnapshot.TryCapture(out var snap)) {
            Trace.TraceVerbose("  mem[before] (capture failed)");
            return null;
        }
        snap.WriteVerbose("before");
        return snap;
    }

    static void EndPhase(MemorySnapshot? before) {
        if (!Trace.IsVerbose) return;
        if (!MemorySnapshot.TryCapture(out var after)) {
            Trace.TraceVerbose("  mem[after] (capture failed)");
            return;
        }
        after.WriteVerbose("after");
        if (before is MemorySnapshot b) {
            MemorySnapshot.WriteDelta(b, after);
        }
    }

    static StandbyPurgeResult ToPurgeResult(int status, string logPrefix) {
        if (status == 0) {
            Trace.TraceVerbose($"  {logPrefix} → ok");
            return new StandbyPurgeResult(skipped: false, attempted: true, success: true, ntstatus: status, message: "ok");
        }

        var msg = NtStatusToMessage(status);
        Trace.TraceVerbose($"  {logPrefix} → fail ntstatus=0x{status:X8} ({msg})");
        return new StandbyPurgeResult(skipped: false, attempted: true, success: false, ntstatus: status, message: msg);
    }

    static bool TryEmptyWorkingSet(int pid, out int win32Error) {
        win32Error = 0;
        var h = Kernel32.OpenProcess(Kernel32.ProcessAccessFlags.QueryLimitedInformation | Kernel32.ProcessAccessFlags.SetQuota, false, pid);
        if (h == IntPtr.Zero) {
            win32Error = Marshal.GetLastWin32Error();
            return false;
        }

        try {
            if (!Psapi.EmptyWorkingSet(h)) {
                win32Error = Marshal.GetLastWin32Error();
                return false;
            }
            return true;
        } finally {
            Kernel32.CloseHandle(h);
        }
    }

    static string SafeProcessName(Process p) {
        try { return p.ProcessName; } catch { return "?"; }
    }

    static long? SafeWorkingSet(Process p) {
        try {
            p.Refresh();
            return p.WorkingSet64;
        } catch {
            return null;
        }
    }

    static string FormatWs(long? bytes) {
        return bytes is long b ? MemorySnapshot.FormatBytes((ulong)b) : "?";
    }

    static string NtStatusToMessage(int ntstatus) {
        unchecked {
            if ((uint)ntstatus == 0xC0000022) return "ACCESS_DENIED (管理者権限が必要な場合があります)";
            if ((uint)ntstatus == 0xC000000D) return "INVALID_PARAMETER";
            if ((uint)ntstatus == 0xC0000002) return "NOT_IMPLEMENTED";
            if ((uint)ntstatus == 0xC0000061) return "PRIVILEGE_NOT_HELD";
        }
        return "NTSTATUS=" + ntstatus;
    }
}
