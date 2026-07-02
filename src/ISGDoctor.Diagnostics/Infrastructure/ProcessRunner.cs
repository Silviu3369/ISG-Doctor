using System.Diagnostics;
using System.Text;

namespace ISGDoctor.Diagnostics.Infrastructure;

public sealed class ProcessRunner : IProcessRunner
{
    public Task<ProcessResult> RunAsync(string fileName, string arguments, CancellationToken ct)
        => RunAsync(fileName, arguments, null, ct);

    public async Task<ProcessResult> RunAsync(string fileName, string arguments,
        IProgress<string>? onLine, CancellationToken ct, Encoding? encoding = null, int timeoutMs = 0)
    {
        var enc = encoding ?? Encoding.UTF8;
        using var process = new Process
        {
            StartInfo = new ProcessStartInfo
            {
                FileName = fileName,
                Arguments = arguments,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
                CreateNoWindow = true,
                StandardOutputEncoding = enc,
                StandardErrorEncoding = enc
            },
            EnableRaisingEvents = true
        };

        var sb = new StringBuilder();
        var sbLock = new object();
        void OnData(string? data)
        {
            if (data is null) return;
            // stdout and stderr callbacks arrive on different threadpool threads;
            // StringBuilder is not thread-safe, so serialize the appends.
            lock (sbLock) sb.AppendLine(data);
            if (onLine is null || string.IsNullOrWhiteSpace(data)) return;

            var t = data.Trim();
            // DISM/SFC render a carriage-return progress bar ("[=====      ] 70.0%")
            // that arrives over the redirected pipe as confusing partial snapshots.
            // Keep it in the buffer (for parsing) but don't spam the live console — the
            // real "completed successfully" line still shows.
            if (t.StartsWith("[") && t.Contains('%')) return;

            onLine.Report("    " + t);
        }
        process.OutputDataReceived += (_, e) => OnData(e.Data);
        process.ErrorDataReceived += (_, e) => OnData(e.Data);

        if (!process.Start())
            return new ProcessResult(-1, "Failed to start process.");

        process.BeginOutputReadLine();
        process.BeginErrorReadLine();

        // A timeout (timeoutMs > 0) is layered on top of the caller's token so a
        // hung tool can never freeze a scan. We keep it distinct from a user Cancel.
        using var timeoutCts = timeoutMs > 0 ? new CancellationTokenSource(timeoutMs) : null;
        using var linked = timeoutCts is null
            ? CancellationTokenSource.CreateLinkedTokenSource(ct)
            : CancellationTokenSource.CreateLinkedTokenSource(ct, timeoutCts.Token);

        try
        {
            await process.WaitForExitAsync(linked.Token).ConfigureAwait(false);
            // WaitForExitAsync doesn't guarantee the async output handlers have
            // drained; only the sync parameterless WaitForExit does. Without this,
            // the final lines (e.g. DISM's "completed successfully") can be lost
            // and a successful repair would be misreported as failed.
            process.WaitForExit();
        }
        catch (OperationCanceledException)
        {
            try { if (!process.HasExited) process.Kill(entireProcessTree: true); } catch { /* best effort */ }
            try { process.WaitForExit(1500); } catch { /* draining is best effort here */ }
            if (ct.IsCancellationRequested) throw;                 // genuine user cancel
            lock (sbLock) return new ProcessResult(-2, sb + "\n[operation timed out]"); // timeout → degrade
        }

        lock (sbLock) return new ProcessResult(process.ExitCode, sb.ToString());
    }
}
