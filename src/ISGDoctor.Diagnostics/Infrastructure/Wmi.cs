using System.Management;

namespace ISGDoctor.Diagnostics.Infrastructure;

/// <summary>Small helper around WMI/CIM queries. Materializes results so callers
/// don't have to manage the searcher lifetime. Also wraps StdRegProv so registry
/// reads need no extra NuGet package — only System.Management, already referenced.</summary>
internal static class Wmi
{
    /// <summary>HKEY_LOCAL_MACHINE for the StdRegProv helpers.</summary>
    public const uint HKLM = 0x80000002;

    /// <summary>
    /// Secured providers — the Storage reliability counters (S.M.A.R.T.), BitLocker,
    /// TPM — reject the default WMI auth level with "Access denied" even when elevated.
    /// Connecting with Impersonate + PacketPrivacy + all privileges is what the
    /// CIM cmdlets do under the hood, and is safe for the unsecured namespaces too.
    /// </summary>
    private static readonly ConnectionOptions Options = new()
    {
        Impersonation = ImpersonationLevel.Impersonate,
        Authentication = AuthenticationLevel.PacketPrivacy,
        EnablePrivileges = true
    };

    private static ManagementScope MakeScope(string scope)
    {
        var path = scope.StartsWith(@"\\", StringComparison.Ordinal) ? scope : $@"\\.\{scope}";
        var s = new ManagementScope(path, Options);
        // Connect eagerly: a lazily-connected scope does NOT carry the auth options
        // onto the objects it returns, so a later GetRelated() (e.g. the S.M.A.R.T.
        // association) would reconnect with default auth and get "Access denied".
        s.Connect();
        return s;
    }

    public static List<ManagementObject> Query(string wql, string scope = @"root\cimv2")
    {
        using var searcher = new ManagementObjectSearcher(MakeScope(scope), new ObjectQuery(wql));
        var list = new List<ManagementObject>();
        foreach (ManagementBaseObject o in searcher.Get())
            list.Add((ManagementObject)o);
        return list;
    }

    public static ManagementObject? First(string wql, string scope = @"root\cimv2")
        => Query(wql, scope).FirstOrDefault();

    /// <summary>Projects each row to a value and disposes the underlying WMI object,
    /// so callers never have to remember to release COM handles.</summary>
    public static List<T> Select<T>(string wql, Func<ManagementBaseObject, T> project, string scope = @"root\cimv2")
    {
        using var searcher = new ManagementObjectSearcher(MakeScope(scope), new ObjectQuery(wql));
        var list = new List<T>();
        foreach (ManagementBaseObject o in searcher.Get())
            using (o) list.Add(project(o));
        return list;
    }

    public static string Str(ManagementBaseObject o, string prop)
        => o[prop]?.ToString()?.Trim() ?? string.Empty;

    public static ulong U64(ManagementBaseObject o, string prop)
        => o[prop] is null ? 0UL : Convert.ToUInt64(o[prop]);

    public static uint U32(ManagementBaseObject o, string prop)
        => o[prop] is null ? 0U : Convert.ToUInt32(o[prop]);

    public static ushort U16(ManagementBaseObject o, string prop)
        => o[prop] is null ? (ushort)0 : Convert.ToUInt16(o[prop]);

    public static bool Bool(ManagementBaseObject o, string prop)
        => o[prop] is not null && Convert.ToBoolean(o[prop]);

    // ----- StdRegProv (registry over WMI; no Microsoft.Win32.Registry dependency) -----

    private static ManagementClass StdReg()
    {
        var scope = new ManagementScope(@"\\.\root\default");
        scope.Connect();
        return new ManagementClass(scope, new ManagementPath("StdRegProv"), null);
    }

    /// <summary>Reads a DWORD value, or null if it doesn't exist / can't be read.</summary>
    public static uint? RegDword(uint hive, string subKey, string valueName)
    {
        try
        {
            using var reg = StdReg();
            using var inP = reg.GetMethodParameters("GetDWORDValue");
            inP["hDefKey"] = hive; inP["sSubKeyName"] = subKey; inP["sValueName"] = valueName;
            using var outP = reg.InvokeMethod("GetDWORDValue", inP, null);
            if (Convert.ToInt32(outP["ReturnValue"]) != 0) return null;
            return outP["uValue"] is null ? null : Convert.ToUInt32(outP["uValue"]);
        }
        catch { return null; }
    }

    /// <summary>True if <paramref name="childName"/> exists directly under the parent key.</summary>
    public static bool RegSubKeyExists(uint hive, string parentSubKey, string childName)
    {
        try
        {
            using var reg = StdReg();
            using var inP = reg.GetMethodParameters("EnumKey");
            inP["hDefKey"] = hive; inP["sSubKeyName"] = parentSubKey;
            using var outP = reg.InvokeMethod("EnumKey", inP, null);
            if (Convert.ToInt32(outP["ReturnValue"]) != 0) return false;
            return outP["sNames"] is string[] names &&
                   names.Any(n => string.Equals(n, childName, StringComparison.OrdinalIgnoreCase));
        }
        catch { return false; }
    }

    /// <summary>
    /// True if a Windows UPDATE genuinely awaits a restart (CBS servicing or
    /// Windows Update). This is the signal that blocks/hangs DISM online servicing,
    /// so repairs gate on it. Deliberately EXCLUDES PendingFileRenameOperations:
    /// that key is perpetual noise — Office ClickToRun and installers re-queue
    /// file cleanups after every background update, so treating it as "restart
    /// required" produces a warning that never goes away no matter how often the
    /// user reboots (observed on this project's own machine).
    /// </summary>
    public static bool IsUpdateRebootPending() =>
        RegSubKeyExists(HKLM, @"SOFTWARE\Microsoft\Windows\CurrentVersion\Component Based Servicing", "RebootPending")
     || RegSubKeyExists(HKLM, @"SOFTWARE\Microsoft\Windows\CurrentVersion\WindowsUpdate\Auto Update", "RebootRequired");

    /// <summary>Informational only: file rename/delete operations queued for the
    /// next boot (installer/Office cleanup). Not a reason to warn or block DISM.</summary>
    public static bool HasPendingFileRenames() =>
        RegMultiStringHasValue(HKLM, @"SYSTEM\CurrentControlSet\Control\Session Manager", "PendingFileRenameOperations");

    /// <summary>True if a REG_MULTI_SZ value exists and holds at least one non-empty entry.</summary>
    public static bool RegMultiStringHasValue(uint hive, string subKey, string valueName)
    {
        try
        {
            using var reg = StdReg();
            using var inP = reg.GetMethodParameters("GetMultiStringValue");
            inP["hDefKey"] = hive; inP["sSubKeyName"] = subKey; inP["sValueName"] = valueName;
            using var outP = reg.InvokeMethod("GetMultiStringValue", inP, null);
            if (Convert.ToInt32(outP["ReturnValue"]) != 0) return false;
            return outP["sValue"] is string[] arr && arr.Any(s => !string.IsNullOrWhiteSpace(s));
        }
        catch { return false; }
    }
}
