using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using WinPrep.Core.Interop;

namespace WinPrep.Core;

/// <summary>
/// WinPrep 起動用の .lnk を生成する。
/// </summary>
sealed class ShortcutCreator
{
    readonly bool _force;
    readonly string _targetPath;
    readonly string _workingDirectory;

    public ShortcutCreator(bool force) {
        _force = force;
        _targetPath = ResolveExePath();
        _workingDirectory = Path.GetDirectoryName(_targetPath) ?? "";
    }

    public int Run(string preset, bool desktop, bool startMenu, string[] paths) {
        if (!File.Exists(_targetPath)) {
            Trace.TraceInformation($"実行ファイルを特定できません: {_targetPath}");
            return 1;
        }

        if (!TryResolvePreset(preset, out var displayName, out var arguments, out var fileName)) {
            Trace.TraceInformation($"不明な preset: {preset}");
            Trace.TraceInformation("free / kill / reset / tray のいずれかを指定してください。");
            return 1;
        }

        var iconLocation = ResolveIconLocation(preset);
        var destinations = BuildDestinations(desktop, startMenu, paths, fileName);
        if (destinations.Count == 0) {
            Trace.TraceInformation("作成先を解決できませんでした。");
            return 1;
        }

        var created = 0;
        var failed = 0;

        foreach (var linkPath in destinations) {
            try {
                var dir = Path.GetDirectoryName(linkPath);
                if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir)) {
                    Directory.CreateDirectory(dir);
                }

                if (File.Exists(linkPath) && !_force) {
                    Trace.TraceInformation($"既に存在します（--force で上書き）: {linkPath}");
                    failed++;
                    continue;
                }

                ShellLink.Create(linkPath, _targetPath, arguments, _workingDirectory, iconLocation);
                Trace.TraceInformation($"Created: {linkPath}");
                Trace.TraceInformation($"  Target: {_targetPath}");
                Trace.TraceInformation($"  Args:   {arguments}");
                Trace.TraceInformation($"  Name:   {displayName}");
                created++;
            } catch (Exception ex) {
                Trace.TraceInformation($"失敗: {linkPath}");
                Trace.TraceInformation($"  {ex.Message}");
                failed++;
            }
        }

        return failed > 0 ? 1 : created == 0 ? 1 : 0;
    }

    static string ResolveExePath() {
        var fromModule = Process.GetCurrentProcess().MainModule?.FileName;
        if (fromModule is { Length: > 0 } modulePath && File.Exists(modulePath)) {
            return modulePath;
        }

        var fromArgs = Environment.GetCommandLineArgs()[0];
        if (!Path.IsPathRooted(fromArgs)) {
            fromArgs = Path.GetFullPath(fromArgs);
        }

        // 取れないのはロジック／環境異常。握りつぶさない。
        return fromArgs;
    }

    /// <summary>exe と同階層の winprep-&lt;preset&gt;.ico。無い場合は null（exe に埋め込んだアイコンになる）。</summary>
    string? ResolveIconLocation(string preset) {
        var iconPath = Path.Combine(_workingDirectory, $"winprep-{preset}.ico");
        return File.Exists(iconPath) ? $"{iconPath},0" : null;
    }

    static bool TryResolvePreset(string preset, out string displayName, out string arguments, out string fileName) {
        displayName = "";
        arguments = "";
        fileName = "";

        switch (preset) {
        case "free":
            displayName = "WinPrep Free";
            arguments = "free --all --verbose";
            fileName = "WinPrep Free.lnk";
            return true;
        case "kill":
            displayName = "WinPrep Kill";
            arguments = "kill --verbose";
            fileName = "WinPrep Kill.lnk";
            return true;
        case "reset":
            displayName = "WinPrep Reset";
            arguments = "reset --verbose";
            fileName = "WinPrep Reset.lnk";
            return true;
        case "tray":
            displayName = "WinPrep Tray";
            arguments = "tray --backup --verbose";
            fileName = "WinPrep Tray.lnk";
            return true;
        }

        return false;
    }

    /// <summary>
    /// 配置先なし → Desktop。指定があれば指定先のみ（複数可）。
    /// </summary>
    static List<string> BuildDestinations(bool desktop, bool startMenu, string[] paths, string fileName) {
        var result = new List<string>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        void Add(string path) {
            var full = Path.GetFullPath(path);
            if (seen.Add(full)) {
                result.Add(full);
            }
        }

        var anyExplicit = desktop || startMenu || paths.Length > 0;
        if (!anyExplicit) {
            var desk = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
            Add(Path.Combine(desk, fileName));
            return result;
        }

        if (desktop) {
            var desk = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
            Add(Path.Combine(desk, fileName));
        }

        if (startMenu) {
            var programs = Environment.GetFolderPath(Environment.SpecialFolder.Programs);
            Add(Path.Combine(programs, fileName));
        }

        foreach (var p in paths) {
            if (string.IsNullOrWhiteSpace(p)) continue;
            Add(ResolveLinkPath(p.Trim(), fileName));
        }

        return result;
    }

    /// <summary>
    /// .lnk で終わる → ファイルパス。それ以外でディレクトリっぽい → 既定ファイル名を足す。
    /// </summary>
    static string ResolveLinkPath(string path, string fileName) {
        return path.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase)
            ? path
            : Directory.Exists(path)
            || path.EndsWith(Path.DirectorySeparatorChar.ToString())
            || path.EndsWith(Path.AltDirectorySeparatorChar.ToString())
            || string.IsNullOrEmpty(Path.GetExtension(path))
            ? Path.Combine(path, fileName)
            : path;
    }
}
