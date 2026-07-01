using System.Text;

namespace ISGDoctor.Diagnostics.Infrastructure;

public readonly record struct ProcessResult(int ExitCode, string Output);

/// <summary>
/// Wraps launching console tools (sfc.exe, dism.exe, netsh.exe, ...) as child
/// processes. Abstracted so checks/repairs depend on the interface and tests can
/// substitute a fake — and so there is one place to enforce timeouts, streaming
/// and argument hygiene.
/// </summary>
public interface IProcessRunner
{
    /// <summary>Run to completion and return the buffered output.</summary>
    Task<ProcessResult> RunAsync(string fileName, string arguments, CancellationToken ct);

    /// <summary>
    /// Run to completion, streaming each output line to <paramref name="onLine"/> as
    /// it arrives (for long repairs whose progress the user should see live).
    /// <paramref name="encoding"/> overrides stdout/stderr decoding — sfc.exe emits
    /// UTF-16, most others UTF-8. <paramref name="timeoutMs"/> (when &gt; 0) kills the
    /// tool and returns exit code -2 instead of hanging — distinct from a user Cancel.
    /// </summary>
    Task<ProcessResult> RunAsync(string fileName, string arguments,
        IProgress<string>? onLine, CancellationToken ct, Encoding? encoding = null, int timeoutMs = 0);
}
