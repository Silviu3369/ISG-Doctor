using System.IO;
using ISGDoctor.Core.Abstractions;
using ISGDoctor.Core.Models;

namespace ISGDoctor.Diagnostics.Repairs;

/// <summary>Deletes the contents of the user and Windows temp folders. Files that
/// are open get skipped automatically — this never forces a handle closed.</summary>
public sealed class ClearTempRepair : IRepairAction
{
    public string Id => RepairIds.ClearTemp;
    public string Title => "Clear Temp Files";
    public string Description =>
        "Deletes the contents of your user and Windows temp folders. " +
        "Files currently in use are skipped safely.";
    public bool RequiresElevation => false;

    public Task<RepairResult> RunAsync(IProgress<string> log, CancellationToken ct)
        => Task.Run(() =>
        {
            var dirs = new[]
            {
                Path.GetTempPath(),
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "Temp")
            };

            long freed = 0;
            int files = 0, skipped = 0;

            foreach (var dir in dirs)
            {
                if (!Directory.Exists(dir)) continue;
                log.Report($"    cleaning {dir}");
                foreach (var f in EnumerateFilesSafe(dir))
                {
                    ct.ThrowIfCancellationRequested();
                    try
                    {
                        var len = new FileInfo(f).Length;
                        File.SetAttributes(f, FileAttributes.Normal);
                        File.Delete(f);
                        freed += len; files++;
                    }
                    catch { skipped++; }
                }
                // sweep now-empty subdirectories
                foreach (var d in EnumerateDirsSafe(dir).OrderByDescending(p => p.Length))
                {
                    try { if (!Directory.EnumerateFileSystemEntries(d).Any()) Directory.Delete(d); }
                    catch { /* in use or access denied */ }
                }
            }

            log.Report($"    deleted {files} files, freed {freed / 1048576d:0} MB, skipped {skipped} in use");
            return new RepairResult
            {
                Action = Title,
                Succeeded = true,
                Summary = $"Freed {freed / 1048576d:0} MB — {files} files deleted, {skipped} in use."
            };
        }, ct);

    // Best-effort recursive walk that swallows per-folder access errors instead of
    // aborting the whole enumeration (which Directory.EnumerateFiles would do).
    private static IEnumerable<string> EnumerateFilesSafe(string root)
    {
        var stack = new Stack<string>();
        stack.Push(root);
        while (stack.Count > 0)
        {
            var dir = stack.Pop();
            IEnumerable<string> subs = Array.Empty<string>();
            try { subs = Directory.EnumerateDirectories(dir); } catch { }
            foreach (var s in subs) stack.Push(s);

            IEnumerable<string> files = Array.Empty<string>();
            try { files = Directory.EnumerateFiles(dir); } catch { }
            foreach (var f in files) yield return f;
        }
    }

    private static IEnumerable<string> EnumerateDirsSafe(string root)
    {
        var stack = new Stack<string>();
        stack.Push(root);
        var all = new List<string>();
        while (stack.Count > 0)
        {
            var dir = stack.Pop();
            IEnumerable<string> subs = Array.Empty<string>();
            try { subs = Directory.EnumerateDirectories(dir); } catch { }
            foreach (var s in subs) { all.Add(s); stack.Push(s); }
        }
        return all;
    }
}
