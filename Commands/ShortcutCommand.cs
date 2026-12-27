using System;
using System.CommandLine;
using WinPrep.Core;

namespace WinPrep.Commands;

static class ShortcutCommand
{
    static readonly Argument<string> PresetArgument = new("preset") {
        Description = "ショートカットの種類: free | kill | reset | tray",
    };

    static readonly Option<bool> DesktopOption = new("--desktop") {
        Description = "デスクトップに作成",
    };
    static readonly Option<bool> StartMenuOption = new("--start-menu") {
        Description = "スタートメニュー（Programs）に作成",
    };
    static readonly Option<string[]> PathOption = new("--path") {
        Description = ".lnk のパス、または配置先ディレクトリ（複数可）",
        AllowMultipleArgumentsPerToken = true,
        Arity = ArgumentArity.OneOrMore,
    };
    static readonly Option<bool> ForceOption = new("--force", "-f") {
        Description = "同名ファイルを上書き",
    };

    public static Command Create() {
        var command = new Command("shortcut", "WinPrep 起動用の .lnk を作成する") {
            PresetArgument,
            DesktopOption,
            StartMenuOption,
            PathOption,
            ForceOption,
        };
        command.SetAction(Run);
        return command;
    }

    public static int Run(ParseResult parseResult) {
        var preset = (parseResult.GetValue(PresetArgument) ?? "").Trim().ToLowerInvariant();
        return new ShortcutCreator(force: parseResult.GetValue(ForceOption)).Run(
            preset: preset,
            desktop: parseResult.GetValue(DesktopOption),
            startMenu: parseResult.GetValue(StartMenuOption),
            paths: parseResult.GetValue(PathOption) ?? Array.Empty<string>());
    }
}
