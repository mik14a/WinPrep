using System.Diagnostics;
using System.IO;

namespace WinPrep.Core;

/// <summary>
/// メッセージ本文だけ出す（source / eventType プレフィックス無し）。
/// </summary>
sealed class PlainTraceListener : TraceListener
{
    readonly TextWriter _writer;

    public PlainTraceListener(TextWriter writer) {
        _writer = writer;
    }

    public override void Write(string? message) {
        _writer.Write(message);
    }

    public override void WriteLine(string? message) {
        _writer.WriteLine(message);
    }

    public override void TraceEvent(TraceEventCache? eventCache, string source, TraceEventType eventType, int id, string? message) {
        if (Filter != null && !Filter.ShouldTrace(eventCache, source, eventType, id, message, null, null, null))
            return;
        WriteLine(message);
    }

    public override void TraceEvent(TraceEventCache? eventCache, string source, TraceEventType eventType, int id, string? format, params object?[]? args) {
        if (Filter != null && !Filter.ShouldTrace(eventCache, source, eventType, id, format, args, null, null))
            return;
        if (args == null || args.Length == 0 || format == null)
            WriteLine(format);
        else
            WriteLine(string.Format(format, args));
    }

    public override void Flush() {
        _writer.Flush();
        base.Flush();
    }
}
