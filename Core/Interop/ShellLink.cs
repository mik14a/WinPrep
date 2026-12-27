using System;
using System.Reflection;
using System.Runtime.InteropServices;

namespace WinPrep.Core.Interop;

/// <summary>.lnk を WScript.Shell COM で生成する（追加参照なし）。</summary>
static class ShellLink
{
    public static void Create(string linkPath, string targetPath, string arguments, string workingDirectory, string? iconLocation = null) {
        var shellType = Type.GetTypeFromProgID("WScript.Shell")
            ?? throw new InvalidOperationException("WScript.Shell を作成できません。");

        object? shell = null;
        object? shortcut = null;
        try {
            shell = Activator.CreateInstance(shellType)
                ?? throw new InvalidOperationException("WScript.Shell のインスタンスを作成できません。");

            shortcut = shellType.InvokeMember(
                "CreateShortcut",
                BindingFlags.InvokeMethod,
                binder: null,
                target: shell,
                args: [linkPath]);

            if (shortcut == null) {
                throw new InvalidOperationException("CreateShortcut が null を返しました。");
            }

            SetProperty(shortcut, "TargetPath", targetPath);
            SetProperty(shortcut, "Arguments", arguments ?? "");
            SetProperty(shortcut, "WorkingDirectory", workingDirectory ?? "");

            if (!string.IsNullOrEmpty(iconLocation)) {
                SetProperty(shortcut, "IconLocation", iconLocation!);
            }

            Invoke(shortcut, "Save");
        } finally {
            if (shortcut != null && Marshal.IsComObject(shortcut)) {
                Marshal.FinalReleaseComObject(shortcut);
            }
            if (shell != null && Marshal.IsComObject(shell)) {
                Marshal.FinalReleaseComObject(shell);
            }
        }

        static void SetProperty(object target, string name, object value) {
            target.GetType().InvokeMember(
                name,
                BindingFlags.SetProperty,
                binder: null,
                target: target,
                args: [value]);
        }

        static void Invoke(object target, string name) {
            target.GetType().InvokeMember(
                name,
                BindingFlags.InvokeMethod,
                binder: null,
                target: target,
                args: Array.Empty<object>());
        }
    }
}
