using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using WinPrep.Core.PInvoke;

namespace WinPrep.Core;

/// <summary>
/// 管理者でも既定では無効な特権を、NtSetSystemInformation 用に有効化する。
/// </summary>
static class TokenPrivileges
{
    static bool _attempted;

    /// <summary>
    /// SystemFileCache / MemoryList / Combine に必要な特権を有効化（一度だけ）。
    /// </summary>
    public static void EnsureMemoryPrivileges() {
        if (_attempted) return;
        _attempted = true;

        Enable(Advapi32.SeIncreaseQuotaPrivilege);      // --file-cache
        Enable(Advapi32.SeProfileSingleProcessPrivilege); // standby / system-ws / combine 等
    }

    /// <summary>
    /// 他プロセスへの PROCESS_TERMINATE を通しやすくする。
    /// </summary>
    public static void EnsureDebugPrivilege() {
        Enable(Advapi32.SeDebugPrivilege);
    }

    static void Enable(string name) {
        if (!Advapi32.OpenProcessToken(
                Process.GetCurrentProcess().Handle,
                Advapi32.TokenAdjustPrivileges | Advapi32.TokenQuery,
                out var token)) {
            Trace.TraceVerbose($"  privilege open-token fail win32={Marshal.GetLastWin32Error()} ({name})");
            return;
        }

        try {
            if (!Advapi32.LookupPrivilegeValue(null, name, out var luid)) {
                Trace.TraceVerbose($"  privilege lookup fail win32={Marshal.GetLastWin32Error()} ({name})");
                return;
            }

            var tp = new Advapi32.TOKEN_PRIVILEGES {
                PrivilegeCount = 1,
                Privileges = new Advapi32.LUID_AND_ATTRIBUTES {
                    Luid = luid,
                    Attributes = Advapi32.SePrivilegeEnabled,
                },
            };

            if (!Advapi32.AdjustTokenPrivileges(token, false, ref tp, 0, IntPtr.Zero, IntPtr.Zero)) {
                Trace.TraceVerbose($"  privilege adjust fail win32={Marshal.GetLastWin32Error()} ({name})");
                return;
            }

            var err = Marshal.GetLastWin32Error();
            // AdjustTokenPrivileges は部分成功でも true を返し、ERROR_NOT_ALL_ASSIGNED (1300) になり得る
            if (err != 0) {
                Trace.TraceVerbose($"  privilege adjust incomplete win32={err} ({name})");
                return;
            }

            Trace.TraceVerbose($"  privilege enabled: {name}");
        } finally {
            Kernel32.CloseHandle(token);
        }
    }
}
