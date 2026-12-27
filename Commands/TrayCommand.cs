using System;
using System.CommandLine;
using System.IO;
using WinPrep.Core;

namespace WinPrep.Commands;

static class TrayCommand
{
    /// <summary>ユーザーが確認で中止した（kill / free と同じ）。</summary>
    public const int ExitCancelled = 5;

    /// <summary>レジストリ削除または explorer 再起動に失敗した。</summary>
    public const int ExitFailed = 6;

    static readonly Option<bool> YesOption = new("--yes", "-y") {
        Description = "確認プロンプトをスキップ",
    };
    static readonly Option<bool> DryRunOption = new("--dry-run", "-n") {
        Description = "実際には削除しない",
    };
    static readonly Option<bool> VerboseOption = new("--verbose", "-v") {
        Description = "詳細ログ（Trace レベル Verbose）",
    };
    static readonly Option<bool> AutoCloseOption = new("--auto-close") {
        Description = "キー入力待ちせず終了",
    };
    static readonly Option<bool> NoRestartOption = new("--no-restart") {
        Description = "explorer を再起動しない",
    };
    static readonly Option<bool> BackupOption = new("--backup") {
        Description = "削除前に NotifyIconSettings を .reg に書き出す",
    };

    public static Command Create() {
        var command = new Command("tray", "通知領域（タスクトレイ）アイコン設定をクリア") {
            YesOption,
            DryRunOption,
            VerboseOption,
            AutoCloseOption,
            NoRestartOption,
            BackupOption,
        };
        command.SetAction(Run);
        return command;
    }

    public static int Run(ParseResult parseResult) {
        Trace.SetVerbose(parseResult.GetValue(VerboseOption));
        var dryRun = parseResult.GetValue(DryRunOption);
        var autoClose = parseResult.GetValue(AutoCloseOption);
        var noRestart = parseResult.GetValue(NoRestartOption);

        Trace.TraceInformation("=== WinPrep tray: 通知領域アイコン設定をクリア ===");
        if (dryRun) Trace.TraceInformation("※ dry-run: 実際の削除は行いません。");
        Trace.TraceInformation("");

        var info = TraySettings.Collect();
        if (!info.Exists) {
            Trace.TraceInformation($"設定キーがありません（クリア対象なし）。HKCU\\{TraySettings.KeyPath}");
            WaitIfInteractive(autoClose);
            return 0;
        }

        Trace.TraceInformation($"対象: HKCU\\{TraySettings.KeyPath}");
        Trace.TraceInformation($"  エントリ   : {info.SubKeyCount} 件（値の合計 {FormatSize(info.ValueBytes)}）");
        Trace.TraceInformation($"  直下の値   : {(info.ParentValueNames.Count == 0 ? "(なし)" : string.Join(", ", info.ParentValueNames))}");
        Trace.TraceInformation("  削除の影響 : アイコンの表示/非表示・並び順・アイコン画像が初期状態に戻ります。");

        Trace.TraceVerbose("");
        Trace.TraceVerbose("=== entries ===");
        foreach (var entry in info.Entries) {
            Trace.TraceVerbose($"  {entry}");
        }

        // dry-run は確認しない（kill / free と同じ方針）。
        if (!dryRun && !parseResult.GetValue(YesOption)) {
            if (Console.IsInputRedirected) {
                Trace.TraceInformation("");
                Trace.TraceInformation("標準入力が対話的ではないため確認できません。");
                Trace.TraceInformation("ショートカット等から実行する場合は -y / --yes を付けてください。");
                WaitIfInteractive(autoClose);
                return ExitCancelled;
            }

            Trace.TraceInformation("");
            Console.Write($"上記 {info.SubKeyCount} 件を削除しますか？ [y/N]: ");
            var answer = Console.ReadLine()?.Trim();
            if (!string.Equals(answer, "y", StringComparison.OrdinalIgnoreCase)
                && !string.Equals(answer, "yes", StringComparison.OrdinalIgnoreCase)) {
                Trace.TraceInformation("中止しました。");
                WaitIfInteractive(autoClose);
                return ExitCancelled;
            }
        }

        if (dryRun) {
            Trace.TraceInformation("");
            Trace.TraceInformation("dry-run 完了（削除・explorer 再起動は未実施）。");
            WaitIfInteractive(autoClose);
            return 0;
        }

        if (parseResult.GetValue(BackupOption)) {
            var backupPath = BuildBackupPath();
            Trace.TraceInformation("");
            Trace.TraceInformation(TraySettings.TryExport(backupPath)
                ? $"バックアップ: {backupPath}"
                : "バックアップに失敗しました（削除は続行します）。");
        }

        // explorer が生きている間に消すと、メモリ上の設定で書き戻され得る。
        // なので「止める → 削除 → 起動」の順にする。
        var explorerStopped = true;
        if (!noRestart) explorerStopped = ProcessKiller.StopExplorer();

        var deleted = true;
        try {
            TraySettings.Clear();
        } catch (Exception ex) {
            deleted = false;
            Trace.TraceInformation($"  FAIL  レジストリ削除: {ex.Message}");
        }

        if (!deleted) {
            if (!noRestart) _ = ProcessKiller.StartExplorer();
            Trace.TraceInformation("");
            Trace.TraceInformation("クリアに失敗しました。");
            WaitIfInteractive(autoClose);
            return ExitFailed;
        }

        var explorerOk = true;
        if (noRestart) {
            Trace.TraceInformation("explorer の再起動はスキップしました（次回ログオン等で反映されます）。");
        } else {
            explorerOk = explorerStopped && ProcessKiller.StartExplorer();
        }

        Trace.TraceInformation("");
        Trace.TraceInformation($"完了: {info.SubKeyCount} 件を削除しました。");
        if (!noRestart) {
            Trace.TraceInformation(explorerOk
                ? "explorer を再起動しました。"
                : "explorer の再起動に失敗しました。");
        }

        WaitIfInteractive(autoClose);
        return explorerOk ? 0 : ExitFailed;
    }

    static string BuildBackupPath() {
        var dir = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "WinPrep",
            "backup");
        Directory.CreateDirectory(dir);

        var pid = System.Diagnostics.Process.GetCurrentProcess().Id;
        return Path.Combine(dir, $"notifyiconsettings-{DateTime.Now:yyyyMMdd-HHmmss}-{pid}.reg");
    }

    static string FormatSize(long bytes) {
        if (bytes < 1024) return $"{bytes} B";
        if (bytes < 1024 * 1024) return $"{bytes / 1024.0:0.0} KB";
        return $"{bytes / (1024.0 * 1024.0):0.0} MB";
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
