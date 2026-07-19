using System;
using System.Runtime.InteropServices;

namespace WinPrep.Core.PInvoke;

static class User32
{
    [DllImport("user32.dll", SetLastError = true)]
    public static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint lpdwProcessId);
}
