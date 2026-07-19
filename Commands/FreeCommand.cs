using System;
using System.Collections.Generic;
using System.CommandLine;
using WinPrep.Core;

namespace WinPrep.Commands;

static class FreeCommand
{
    /// <summary>ユーザーが確認で中止した（kill と同じ）。</summary>
    public const int ExitCancelled = 5;

    static readonly Option<bool> AllOption = new("--all") {
        Description = "可能な解放をすべて実行（Mem Reduct 相当 + trim）"
    };
    static readonly Option<bool> TrimOption = new("--trim") {
        Description = "プロセス WS をトリム"
    };
    static readonly Option<bool> StandbyOption = new("--standby") {
        Description = "スタンバイリストを解放"
    };
    static readonly Option<bool> SystemWsOption = new("--system-ws") {
        Description = "システムワーキングセットを解放（MemoryEmptyWorkingSets）"
    };
    static readonly Option<bool> ModifiedOption = new("--modified") {
        Description = "Modified List をフラッシュ"
    };
    static readonly Option<bool> StandbyLowOption = new("--standby-low") {
        Description = "Low Priority Standby を解放"
    };
    static readonly Option<bool> FileCacheOption = new("--file-cache") {
        Description = "システムファイルキャッシュを解放（win / Mem Reduct: System file cache）"
    };
    static readonly Option<bool> RegistryOption = new("--registry") {
        Description = "レジストリキャッシュを解放（win8.1+）"
    };
    static readonly Option<bool> CombineOption = new("--combine") {
        Description = "メモリリストを結合（win10+）"
    };
    static readonly Option<bool> VolumeCacheOption = new("--volume-cache") {
        Description = "ボリュームキャッシュをフラッシュ（Modified file cache 相当）"
    };
    static readonly Option<bool> VerboseOption = new("--verbose", "-v") {
        Description = "詳細ログ（Trace レベル Verbose）"
    };
    static readonly Option<bool> YesOption = new("--yes", "-y") {
        Description = "確認プロンプトをスキップ",
    };
    static readonly Option<bool> DryRunOption = new("--dry-run", "-n") {
        Description = "予定のみ表示"
    };
    static readonly Option<bool> AutoCloseOption = new("--auto-close") {
        Description = "キー入力待ちせず終了",
    };

    public static Command Create() {
        var command = new Command("free", "メモリを解放する") {
            AllOption,
            TrimOption,
            StandbyOption,
            SystemWsOption,
            ModifiedOption,
            StandbyLowOption,
            FileCacheOption,
            RegistryOption,
            CombineOption,
            VolumeCacheOption,
            VerboseOption,
            YesOption,
            DryRunOption,
            AutoCloseOption,
        };
        command.SetAction(Run);
        return command;
    }

    public static int Run(ParseResult parseResult) {
        Trace.SetVerbose(parseResult.GetValue(VerboseOption));
        var all = parseResult.GetValue(AllOption);
        return Run(
            doTrim: all || parseResult.GetValue(TrimOption),
            doStandby: all || parseResult.GetValue(StandbyOption),
            doSystemWs: all || parseResult.GetValue(SystemWsOption),
            doModified: all || parseResult.GetValue(ModifiedOption),
            doStandbyLow: all || parseResult.GetValue(StandbyLowOption),
            doFileCache: all || parseResult.GetValue(FileCacheOption),
            doRegistry: all || parseResult.GetValue(RegistryOption),
            doCombine: all || parseResult.GetValue(CombineOption),
            doVolumeCache: all || parseResult.GetValue(VolumeCacheOption),
            force: parseResult.GetValue(YesOption),
            dryRun: parseResult.GetValue(DryRunOption),
            autoClose: parseResult.GetValue(AutoCloseOption),
            fromReset: false);
    }

    public static int Run(
        bool doTrim,
        bool doStandby,
        bool doSystemWs,
        bool doModified,
        bool doStandbyLow,
        bool doFileCache,
        bool doRegistry,
        bool doCombine,
        bool doVolumeCache,
        bool force,
        bool dryRun,
        bool autoClose,
        bool fromReset) {
        if (fromReset) {
            Trace.TraceInformation("");
            Trace.TraceInformation("=== WinPrep free: メモリ解放 ===");
        } else {
            Trace.TraceInformation("=== WinPrep free: メモリ解放 ===");
            Trace.TraceInformation("メモリ解放を実行します。");
        }
        if (dryRun) Trace.TraceInformation("※ dry-run: 実際の処理は行いません。");

        var any =
            doTrim || doStandby || doSystemWs || doModified || doStandbyLow
            || doFileCache || doRegistry || doCombine || doVolumeCache;

        Trace.TraceInformation("");
        Trace.TraceInformation($"実行: {FormatRunSummary(doTrim, doSystemWs, doFileCache, doVolumeCache, doModified, doStandby, doStandbyLow, doRegistry, doCombine)}");
        Trace.TraceVerbose("=== plan ===");
        Trace.TraceVerbose($"  trim          : {(doTrim ? "RUN" : "skip")}");
        Trace.TraceVerbose($"  system-ws     : {(doSystemWs ? "RUN" : "skip")}");
        Trace.TraceVerbose($"  file-cache    : {(doFileCache ? "RUN" : "skip")}");
        Trace.TraceVerbose($"  volume-cache  : {(doVolumeCache ? "RUN" : "skip")}");
        Trace.TraceVerbose($"  modified      : {(doModified ? "RUN" : "skip")}");
        Trace.TraceVerbose($"  standby       : {(doStandby ? "RUN" : "skip")}");
        Trace.TraceVerbose($"  standby-low   : {(doStandbyLow ? "RUN" : "skip")}");
        Trace.TraceVerbose($"  registry      : {(doRegistry ? "RUN" : "skip")}");
        Trace.TraceVerbose($"  combine       : {(doCombine ? "RUN" : "skip")}");

        MemorySnapshot? overallBefore = null;
        if (Trace.IsVerbose && MemorySnapshot.TryCapture(out var startSnap)) {
            overallBefore = startSnap;
            Trace.TraceVerbose("");
            Trace.TraceVerbose("=== overall memory (start) ===");
            startSnap.WriteVerbose("start");
        }

        if (!any) {
            Trace.TraceInformation("");
            Trace.TraceInformation("実行する解放がありません（フラグを指定するか --all）。");
            WaitIfInteractive(autoClose);
            return 0;
        }

        // reset 経由は kill 側で確認済み。-y / dry-run も確認スキップ。
        if (!fromReset && !force && !dryRun) {
            if (Console.IsInputRedirected) {
                Trace.TraceInformation("");
                Trace.TraceInformation("標準入力が対話的ではないため確認できません。");
                Trace.TraceInformation("ショートカット等から実行する場合は -y / --yes を付けてください。");
                WaitIfInteractive(autoClose);
                return ExitCancelled;
            }

            Trace.TraceInformation("");
            Console.Write("上記のメモリ解放を実行しますか？ [y/N]: ");
            var answer = Console.ReadLine()?.Trim();
            if (!string.Equals(answer, "y", StringComparison.OrdinalIgnoreCase)
                && !string.Equals(answer, "yes", StringComparison.OrdinalIgnoreCase)) {
                Trace.TraceInformation("中止しました。");
                WaitIfInteractive(autoClose);
                return ExitCancelled;
            }
        }

        var reclaimer = new MemoryReclaimer(dryRun: dryRun);

        // Mem Reduct と同じ順序を意識（working set → file cache → volume → modified → standby → registry → combine）
        var trimResult = doTrim ? reclaimer.TrimAllProcessWorkingSets() : TrimResult.CreateSkipped();
        var systemWsResult = doSystemWs ? reclaimer.EmptySystemWorkingSets() : StandbyPurgeResult.CreateSkipped();
        var fileCacheResult = doFileCache ? reclaimer.EmptySystemFileCache() : StandbyPurgeResult.CreateSkipped();
        var volumeCacheResult = doVolumeCache ? reclaimer.FlushVolumeCache() : StandbyPurgeResult.CreateSkipped();
        var modifiedResult = doModified ? reclaimer.FlushModifiedList() : StandbyPurgeResult.CreateSkipped();
        var standbyResult = doStandby ? reclaimer.PurgeStandbyList() : StandbyPurgeResult.CreateSkipped();
        var standbyLowResult = doStandbyLow ? reclaimer.PurgeLowPriorityStandbyList() : StandbyPurgeResult.CreateSkipped();
        var registryResult = doRegistry ? reclaimer.FlushRegistryCache() : StandbyPurgeResult.CreateSkipped();
        var combineResult = doCombine ? reclaimer.CombineMemoryLists() : StandbyPurgeResult.CreateSkipped();

        Trace.TraceInformation("");
        Trace.TraceInformation("完了。");
        Trace.TraceInformation($"- ワーキングセットトリム: {trimResult}");
        Trace.TraceInformation($"- システムワーキングセット解放: {systemWsResult}");
        Trace.TraceInformation($"- システムファイルキャッシュ解放: {fileCacheResult}");
        Trace.TraceInformation($"- ボリュームキャッシュフラッシュ: {volumeCacheResult}");
        Trace.TraceInformation($"- Modified List フラッシュ: {modifiedResult}");
        Trace.TraceInformation($"- スタンバイリスト解放: {standbyResult}");
        Trace.TraceInformation($"- Low Priority Standby 解放: {standbyLowResult}");
        Trace.TraceInformation($"- レジストリキャッシュ解放: {registryResult}");
        Trace.TraceInformation($"- メモリリスト結合: {combineResult}");

        if (Trace.IsVerbose && MemorySnapshot.TryCapture(out var overallAfter)) {
            Trace.TraceVerbose("");
            Trace.TraceVerbose("=== overall memory (end) ===");
            overallAfter.WriteVerbose("end");
            if (overallBefore is MemorySnapshot start) {
                MemorySnapshot.WriteDelta(start, overallAfter);
            }
        }

        // denied は保護プロセス等で常にあるので、trim は Failed のみ失敗扱い
        var freeFailed =
            !trimResult.Skipped && !trimResult.DryRun && trimResult.Failed > 0
            || systemWsResult.Attempted && !systemWsResult.Success
            || fileCacheResult.Attempted && !fileCacheResult.Success
            || volumeCacheResult.Attempted && !volumeCacheResult.Success
            || modifiedResult.Attempted && !modifiedResult.Success
            || standbyResult.Attempted && !standbyResult.Success
            || standbyLowResult.Attempted && !standbyLowResult.Success
            || registryResult.Attempted && !registryResult.Success
            || combineResult.Attempted && !combineResult.Success;

        WaitIfInteractive(autoClose);
        return freeFailed ? 3 : 0;
    }

    static string FormatRunSummary(
        bool doTrim,
        bool doSystemWs,
        bool doFileCache,
        bool doVolumeCache,
        bool doModified,
        bool doStandby,
        bool doStandbyLow,
        bool doRegistry,
        bool doCombine) {
        List<string> run = [];
        if (doTrim) run.Add("trim");
        if (doSystemWs) run.Add("system-ws");
        if (doFileCache) run.Add("file-cache");
        if (doVolumeCache) run.Add("volume-cache");
        if (doModified) run.Add("modified");
        if (doStandby) run.Add("standby");
        if (doStandbyLow) run.Add("standby-low");
        if (doRegistry) run.Add("registry");
        if (doCombine) run.Add("combine");
        return run.Count == 0 ? "(なし)" : string.Join(", ", run) + $" ({run.Count})";
    }

    static void WaitIfInteractive(bool autoClose) {
        if (autoClose || Console.IsInputRedirected) return;
        Trace.TraceInformation("何かキーを押すと終了します。");
        try {
            _ = Console.ReadKey(intercept: true);
        } catch {
            // コンソール無し等
        }
    }
}
