namespace WinPrep.Core;

readonly struct StandbyPurgeResult
{
    public readonly bool Skipped;
    public readonly bool Attempted;
    public readonly bool Success;
    public readonly int NtStatus;
    public readonly string Message;

    public StandbyPurgeResult(bool skipped, bool attempted, bool success, int ntstatus, string message) {
        Skipped = skipped;
        Attempted = attempted;
        Success = success;
        NtStatus = ntstatus;
        Message = message ?? "";
    }

    public static StandbyPurgeResult CreateSkipped() {
        return new StandbyPurgeResult(skipped: true, attempted: false, success: false, ntstatus: 0, message: "");
    }

    public override string ToString() {
        return Skipped ? "skipped" : Success ? "ok" : $"failed (0x{NtStatus:X8} {Message})";
    }
}
