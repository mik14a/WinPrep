using WinPrep.Core.PInvoke;

namespace WinPrep.Core;

readonly struct MemorySnapshot
{
    public readonly uint LoadPercent;
    public readonly ulong TotalPhys;
    public readonly ulong AvailPhys;
    public readonly ulong TotalPageFile;
    public readonly ulong AvailPageFile;

    public ulong UsedPhys => TotalPhys > AvailPhys ? TotalPhys - AvailPhys : 0;

    MemorySnapshot(uint loadPercent, ulong totalPhys, ulong availPhys, ulong totalPageFile, ulong availPageFile) {
        LoadPercent = loadPercent;
        TotalPhys = totalPhys;
        AvailPhys = availPhys;
        TotalPageFile = totalPageFile;
        AvailPageFile = availPageFile;
    }

    public static bool TryCapture(out MemorySnapshot snapshot) {
        var mex = new Kernel32.MEMORYSTATUSEX {
            dwLength = (uint)System.Runtime.InteropServices.Marshal.SizeOf(typeof(Kernel32.MEMORYSTATUSEX)),
        };
        if (!Kernel32.GlobalMemoryStatusEx(ref mex)) {
            snapshot = default;
            return false;
        }

        snapshot = new MemorySnapshot(
            mex.dwMemoryLoad,
            mex.ullTotalPhys,
            mex.ullAvailPhys,
            mex.ullTotalPageFile,
            mex.ullAvailPageFile);
        return true;
    }

    public void WriteVerbose(string label) {
        Trace.TraceVerbose(
            $"  mem[{label}] load={LoadPercent}%  " +
            $"avail={FormatBytes(AvailPhys)}  used={FormatBytes(UsedPhys)}  " +
            $"total={FormatBytes(TotalPhys)}  " +
            $"pagefile-avail={FormatBytes(AvailPageFile)}");
    }

    public static void WriteDelta(MemorySnapshot before, MemorySnapshot after) {
        var availDelta = (long)after.AvailPhys - (long)before.AvailPhys;
        var usedDelta = (long)after.UsedPhys - (long)before.UsedPhys;
        var sign = availDelta >= 0 ? "+" : "";
        Trace.TraceVerbose(
            $"  mem[delta] avail {sign}{FormatBytesSigned(availDelta)}  " +
            $"used {(usedDelta >= 0 ? "+" : "")}{FormatBytesSigned(usedDelta)}  " +
            $"load {before.LoadPercent}% → {after.LoadPercent}%");
    }

    public static string FormatBytes(ulong bytes) {
        const double kb = 1024.0;
        const double mb = kb * 1024;
        const double gb = mb * 1024;
        if (bytes >= (ulong)gb) return $"{bytes / gb:0.00} GiB";
        if (bytes >= (ulong)mb) return $"{bytes / mb:0.0} MiB";
        if (bytes >= (ulong)kb) return $"{bytes / kb:0.0} KiB";
        return $"{bytes} B";
    }

    static string FormatBytesSigned(long bytes) {
        var abs = bytes < 0 ? (ulong)(-bytes) : (ulong)bytes;
        return FormatBytes(abs);
    }
}
