using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Text;
using Microsoft.Win32;

namespace WinPrep.Core;

/// <summary>
/// 通知領域（タスクトレイ）アイコン設定 HKCU\Control Panel\NotifyIconSettings を扱う。
/// 実行ユーザーの HKCU のみ。管理者権限は不要。
/// </summary>
static class TraySettings
{
    /// <summary>HKCU からの相対キーパス。</summary>
    public const string KeyPath = @"Control Panel\NotifyIconSettings";

    public sealed class Info
    {
        public bool Exists;
        public int SubKeyCount;
        public long ValueBytes;
        public List<string> ParentValueNames = [];
        public List<string> Entries = [];
    }

    /// <summary>削除前に中身を集める。dry-run の表示と確認プロンプトの件数に使う。</summary>
    public static Info Collect() {
        Info info = new();

        using var key = Registry.CurrentUser.OpenSubKey(KeyPath);
        if (key is null) return info;

        info.Exists = true;
        info.ParentValueNames.AddRange(key.GetValueNames());

        foreach (var name in key.GetSubKeyNames()) {
            using var sub = key.OpenSubKey(name);
            if (sub is null) continue;

            info.SubKeyCount++;
            string? exe = null;
            foreach (var valueName in sub.GetValueNames()) {
                var value = sub.GetValue(valueName);
                info.ValueBytes += SizeOf(value);
                if (valueName.Equals("ExecutablePath", StringComparison.OrdinalIgnoreCase))
                    exe = value as string;
            }

            info.Entries.Add($"{name}  {(string.IsNullOrWhiteSpace(exe) ? "(ExecutablePath なし)" : exe)}");
        }

        return info;
    }

    /// <summary>キーそのものを消す（Version / MigrationStatus / UIOrderList も含む）。</summary>
    public static void Clear() {
        using (var existing = Registry.CurrentUser.OpenSubKey(KeyPath)) {
            if (existing is null) return;
        }

        Registry.CurrentUser.DeleteSubKeyTree(KeyPath);
    }

    /// <summary>reg.exe で .reg に書き出す。成否を返す。</summary>
    public static bool TryExport(string path) {
        var startInfo = new ProcessStartInfo {
            FileName = "reg.exe",
            Arguments = $"export \"HKCU\\{KeyPath}\" \"{path}\" /y",
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };

        try {
            using var p = Process.Start(startInfo);
            if (p is null) return false;

            var stdout = p.StandardOutput.ReadToEnd();
            var stderr = p.StandardError.ReadToEnd();
            if (!p.WaitForExit(30000)) {
                Trace.TraceVerbose("  FAIL  reg export: wait timeout");
                return false;
            }

            if (p.ExitCode != 0) {
                Trace.TraceVerbose($"  FAIL  reg export: exit={p.ExitCode} {(stderr.Trim().Length > 0 ? stderr.Trim() : stdout.Trim())}");
                return false;
            }

            return true;
        } catch (Exception ex) {
            Trace.TraceVerbose($"  FAIL  reg export: {ex.Message}");
            return false;
        }
    }

    static long SizeOf(object? value) {
        switch (value) {
            case byte[] bytes: return bytes.Length;
            case string s: return Encoding.Unicode.GetByteCount(s);
            case string[] lines: {
                    long total = 0;
                    foreach (var line in lines) total += Encoding.Unicode.GetByteCount(line);
                    return total;
                }
            default: return 8;
        }
    }
}
