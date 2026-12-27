using System.Security.Principal;

namespace WinPrep.Core;

/// <summary>現在のプロセスが管理者トークンかどうか。</summary>
static class Elevation
{
    public static bool IsAdministrator() {
        using var identity = WindowsIdentity.GetCurrent();
        WindowsPrincipal principal = new(identity);
        return principal.IsInRole(WindowsBuiltInRole.Administrator);
    }
}
