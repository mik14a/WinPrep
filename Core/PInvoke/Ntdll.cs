using System;
using System.Runtime.InteropServices;

namespace WinPrep.Core.PInvoke;

static class Ntdll
{
    public enum SystemInformationClass
    {
        SystemMemoryListInformation = 80,           // 0x50
        SystemFileCacheInformationEx = 81,          // 0x51
        SystemCombinePhysicalMemoryInformation = 130, // 0x82
        SystemRegistryReconciliationInformation = 155, // 0x9B
    }

    public enum MemoryListCommand
    {
        MemoryEmptyWorkingSets = 2,
        MemoryFlushModifiedList = 3,
        MemoryPurgeStandbyList = 4,
        MemoryPurgeLowPriorityStandbyList = 5,
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct SYSTEM_FILECACHE_INFORMATION
    {
        public UIntPtr CurrentSize;
        public UIntPtr PeakSize;
        public uint PageFaultCount;
        public UIntPtr MinimumWorkingSet;
        public UIntPtr MaximumWorkingSet;
        public UIntPtr CurrentSizeIncludingTransitionInPages;
        public UIntPtr PeakSizeIncludingTransitionInPages;
        public uint TransitionRePurposeCount;
        public uint Flags;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct MEMORY_COMBINE_INFORMATION_EX
    {
        public IntPtr Handle;
        public UIntPtr PagesCombined;
        public uint Flags;
    }

    [DllImport("ntdll.dll")]
    public static extern int NtSetSystemInformation(int systemInformationClass, IntPtr systemInformation, int systemInformationLength);
}
