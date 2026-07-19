using System;
using System.CommandLine;
using System.Threading;
using WinPrep.Core;

namespace WinPrep.Commands;

static class ResetCommand
{
    static readonly Option<bool> YesOption = new("--yes", "-y") {
        Description = "確認プロンプトをスキップ",
    };
    static readonly Option<bool> DryRunOption = new("--dry-run", "-n") {
        Description = "実際には変更しない",
    };
    static readonly Option<bool> VerboseOption = new("--verbose", "-v") {
        Description = "詳細ログ（Trace レベル Verbose）",
    };
    static readonly Option<bool> AutoCloseOption = new("--auto-close") {
        Description = "キー入力待ちせず終了",
    };
    static readonly Option<string[]> KeepOption = new("--keep") {
        Description = "終了対象から外すプロセス名（.exe 可、複数指定可）",
        AllowMultipleArgumentsPerToken = true,
        Arity = ArgumentArity.OneOrMore,
    };

    public static Command Create() {
        var command = new Command("reset", "kill の後に free（運用開始ゲート）") {
            YesOption,
            DryRunOption,
            VerboseOption,
            AutoCloseOption,
            KeepOption,
        };
        command.SetAction(Run);
        return command;
    }

    public static int Run(ParseResult parseResult) {
        var force = parseResult.GetValue(YesOption);
        var dryRun = parseResult.GetValue(DryRunOption);
        var autoClose = parseResult.GetValue(AutoCloseOption);
        Trace.SetVerbose(parseResult.GetValue(VerboseOption));

        Trace.TraceInformation("=== WinPrep reset: kill → free（運用開始ゲート）===");
        Trace.TraceInformation("");

        // kill と free の合間では待たず、最後だけ待つ
        var killCode = new ProcessKiller(
            force: force,
            dryRun: dryRun,
            autoClose: true,
            keepProcessNames: parseResult.GetValue(KeepOption) ?? Array.Empty<string>()).Run();

        if (killCode == ProcessKiller.ExitCancelled) {
            Trace.TraceInformation("");
            Trace.TraceInformation("reset を中止しました（free は実行しません）。");
            WaitIfInteractive(autoClose);
            return ProcessKiller.ExitCancelled;
        }

        if (!dryRun) {
            Thread.Sleep(800);
        }

        // reset の free は最強固定（Mem Reduct 相当 + trim）
        var freeCode = FreeCommand.Run(
            doTrim: true,
            doStandby: true,
            doSystemWs: true,
            doModified: true,
            doStandbyLow: true,
            doFileCache: true,
            doRegistry: true,
            doCombine: true,
            doVolumeCache: true,
            force: true,
            dryRun: dryRun,
            autoClose: true,
            fromReset: true);

        WaitIfInteractive(autoClose);

        if (killCode == 2 && freeCode == 3) return 4;
        if (killCode == 2) return 2;
        if (freeCode == 3) return 3;
        return 0;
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
