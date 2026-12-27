using System;
using System.CommandLine;
using System.Diagnostics;
using System.IO;
using System.Text;
using WinPrep.Commands;
using WinPrep.Core;

namespace WinPrep;

// WinPrep — プロセス一掃 (kill)、メモリ解放 (free)、通知領域アイコン設定のクリア (tray)、.lnk 生成 (shortcut)。reset は kill → free の連続実行。

class Program
{
    // exit: 0=ok, 1=usage/env, 2=kill fail, 3=free fail, 4=both fail, 5=cancelled, 6=tray fail
    static int Main(string[] args) {
        Console.OutputEncoding = Encoding.UTF8;
        ConfigureTrace(out var logPath);

        if (Environment.OSVersion.Platform != PlatformID.Win32NT) {
            Console.WriteLine("Windows 専用です。");
            return 1;
        }

        Core.Trace.TraceInformation($"WinPrep start args=[{string.Join(" ", args)}] log={logPath ?? "(none)"}");
        Core.Trace.TraceInformation($"PID={Process.GetCurrentProcess().Id} elevated={Elevation.IsAdministrator()}");

        var root = new RootCommand("WinPrep — プロセス一掃・メモリ解放・トレイ設定クリア") {
            KillCommand.Create(),
            FreeCommand.Create(),
            ResetCommand.Create(),
            ShortcutCommand.Create(),
            TrayCommand.Create(),
        };

        // 引数なし / help はヘルプ表示で 0（従来どおり）
        var parseResult = args.Length == 0 || IsHelp(args[0])
            ? root.Parse("--help")
            : root.Parse(args);

        return parseResult.Invoke();
    }

    static void ConfigureTrace(out string? logPath) {
        System.Diagnostics.Trace.Listeners.Clear();
        logPath = TryOpenFileLog(out var fileWriter);
        Core.Trace.Configure(fileWriter);
    }

    static string? TryOpenFileLog(out StreamWriter? writer) {
        writer = null;
        try {
            var dir = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "WinPrep",
                "logs");
            Directory.CreateDirectory(dir);

            var path = Path.Combine(
                dir,
                $"winprep-{DateTime.Now:yyyyMMdd-HHmmss}-{Process.GetCurrentProcess().Id}.log");

            writer = new StreamWriter(path, append: false, Encoding.UTF8) { AutoFlush = true };
            return path;
        } catch (Exception ex) {
            Console.WriteLine($"ログファイルを開けませんでした: {ex.Message}");
            return null;
        }
    }

    static bool IsHelp(string arg) {
        return arg is "-h" or "--help" or "/?" or "help";
    }
}
