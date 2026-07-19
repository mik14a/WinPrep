using System;
using System.CommandLine;
using WinPrep.Core;

namespace WinPrep.Commands;

static class KillCommand
{
    static readonly Option<bool> YesOption = new("--yes", "-y") {
        Description = "確認プロンプトをスキップ",
    };
    static readonly Option<bool> DryRunOption = new("--dry-run", "-n") {
        Description = "実際には終了せず、対象のみ表示",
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
        var command = new Command("kill", "ユーザープロセスを一掃し explorer を再起動") {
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
        Trace.SetVerbose(parseResult.GetValue(VerboseOption));
        return new ProcessKiller(
            force: parseResult.GetValue(YesOption),
            dryRun: parseResult.GetValue(DryRunOption),
            autoClose: parseResult.GetValue(AutoCloseOption),
            keepProcessNames: parseResult.GetValue(KeepOption) ?? Array.Empty<string>()).Run();
    }
}
