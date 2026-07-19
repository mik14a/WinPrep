using System;
using System.Runtime.InteropServices;

namespace WinPrep.Core.PInvoke;

static class Psapi
{
    [DllImport("psapi.dll", SetLastError = true)]
    public static extern bool EmptyWorkingSet(IntPtr hProcess);
}
