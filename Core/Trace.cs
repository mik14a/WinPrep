using System;
using System.Diagnostics;
using System.IO;

namespace WinPrep.Core;

/// <summary>
/// TraceSource 経由のログ。--verbose で Level を Verbose に上げる。
/// Information = 合計・見出し、Verbose = 経過・個別結果。
/// </summary>
static class Trace
{
    public static readonly TraceSource Source = new("WinPrep") {
        Switch = new SourceSwitch("WinPrep", nameof(SourceLevels.Information)),
    };

    public static bool IsVerbose => Source.Switch.ShouldTrace(TraceEventType.Verbose);

    public static void SetVerbose(bool verbose) {
        Source.Switch.Level = verbose ? SourceLevels.Verbose : SourceLevels.Information;
    }

    public static void TraceCritical(string message) {
        Source.TraceEvent(TraceEventType.Critical, 0, message);
    }
    public static void TraceError(string message) {
        Source.TraceEvent(TraceEventType.Error, 0, message);
    }

    public static void TraceWarning(string message) {
        Source.TraceEvent(TraceEventType.Warning, 0, message);
    }

    public static void TraceInformation(string message) {
        Source.TraceEvent(TraceEventType.Information, 0, message);
    }

    public static void TraceVerbose(string message) {
        Source.TraceEvent(TraceEventType.Verbose, 0, message);
    }

    public static void Configure(TextWriter? fileWriter) {

        Source.Listeners.Clear();
        Source.Listeners.Add(new PlainTraceListener(Console.Out) { Name = "winprep-console" });
        if (fileWriter != null) {
            Source.Listeners.Add(new PlainTraceListener(fileWriter) { Name = "winprep-file" });
        }
        Source.Flush();
    }
}
