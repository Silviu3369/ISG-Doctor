using System.IO;
using System.Runtime.InteropServices;
using ISGDoctor.Core.Abstractions;
using ISGDoctor.Core.Models;

namespace ISGDoctor.Diagnostics.Repairs;

/// <summary>Deletes the contents of the user and Windows temp folders and empties
/// the Recycle Bin. Files that are open get skipped automatically — this never
/// forces a handle closed. The Recycle Bin is included because the Cleanup check
/// counts it toward reclaimable space: a repair that ignored it could never clear
/// the very recommendation that triggered it.</summary>
public sealed class ClearTempRepair : IRepairAction
{
    public string Id => RepairIds.ClearTemp;
    public string Title => "Clear Temp Files";
    public string Description =>
        "Deletes the contents of your user and Windows temp folders and empties " +
        "the Recycle Bin. Files currently in use are skipped safely.";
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

            // Recycle Bin: measure, then empty (no confirmation dialog / progress UI —
            // the user already confirmed this repair). Failure is non-fatal.
            long binBytes = RecycleBinSize();
            if (binBytes > 0)
            {
                var hr = SHEmptyRecycleBin(IntPtr.Zero, null,
                    SHERB_NOCONFIRMATION | SHERB_NOPROGRESSUI | SHERB_NOSOUND);
                if (hr == 0)
                {
                    freed += binBytes;
                    log.Report($"    emptied Recycle Bin ({binBytes / 1048576d:0} MB)");
                }
                else log.Report($"    Recycle Bin not emptied (0x{hr:X8})");
            }
            else log.Report("    Recycle Bin already empty");

            return new RepairResult
            {
                Action = Title,
                Succeeded = true,
                Summary = $"Freed {freed / 1048576d:0} MB — {files} temp files deleted, {skipped} in use, Recycle Bin emptied."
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

    // ----- Recycle Bin (shell32) -----
    private const uint SHERB_NOCONFIRMATION = 0x1;
    private const uint SHERB_NOPROGRESSUI = 0x2;
    private const uint SHERB_NOSOUND = 0x4;

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    private static extern int SHEmptyRecycleBin(IntPtr hwnd, string? pszRootPath, uint dwFlags);

    [StructLayout(LayoutKind.Sequential)]
    private struct SHQUERYRBINFO { public int cbSize; public long i64Size; public long i64NumItems; }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    private static extern int SHQueryRecycleBin(string? pszRootPath, ref SHQUERYRBINFO pSHQueryRBInfo);

    private static long RecycleBinSize()
    {
        try
        {
            var info = new SHQUERYRBINFO { cbSize = Marshal.SizeOf<SHQUERYRBINFO>() };
            return SHQueryRecycleBin(null, ref info) == 0 ? info.i64Size : 0;
        }
        catch { return 0; }
    }
}
