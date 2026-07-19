namespace WinPrep.Core;

readonly struct TrimResult
{
    public readonly int Total;
    public readonly int Trimmed;
    public readonly int AccessDenied;
    public readonly int Failed;
    public readonly bool Skipped;
    public readonly bool DryRun;

    public TrimResult(int total, int trimmed, int accessDenied, int failed, bool skipped, bool dryRun) {
        Total = total;
        Trimmed = trimmed;
        AccessDenied = accessDenied;
        Failed = failed;
        Skipped = skipped;
        DryRun = dryRun;
    }

    public static TrimResult CreateSkipped() {
        return new TrimResult(0, 0, 0, 0, skipped: true, dryRun: false);
    }

    public override string ToString() {
        if (Skipped) return "skipped";
        var mode = DryRun ? "dry-run" : "done";
        return $"{mode} (total={Total}, trimmed={Trimmed}, denied={AccessDenied}, failed={Failed})";
    }
}
