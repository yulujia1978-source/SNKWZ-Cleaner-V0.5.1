using System.IO;

namespace Cleaner;

enum CleanupReason
{
    Unmatched, OutsideRulePath, TooDeep, TooRecent, WrongFileType, AbsoluteProtection, SoftwareProtection,
    ProjectProtection, Excluded, Running, InUse, AccessDenied, Link, Unverified, IdentityChanged, Candidate
}

sealed class CleanupDiagnostics
{
    static readonly string UserTemp = Path.Combine(RuleSet.Local, "Temp");
    static readonly string WindowsTemp = Path.Combine(RuleSet.Windows, "Temp");
    readonly Dictionary<(string Scope, string Rule, CleanupReason Reason), (int Files, long Bytes, int Directories)> totals = [];
    string trackedFolder = "";
    string? trackedScope;

    public string? Scope(Policy policy, string folder)
    {
        if (Policy.Equal(folder, trackedFolder)) return trackedScope;
        trackedFolder = folder;
        string? owner = policy.Software.Locate(folder)?.Name;
        return trackedScope = owner != null && SpecialtyStorage.IsSpecialty(owner) ? owner :
            Policy.Equal(folder, WindowsTemp) || Policy.Under(folder, WindowsTemp) ? "Windows Temp" :
            Policy.Equal(folder, UserTemp) || Policy.Under(folder, UserTemp) ? "User Temp" : null;
    }

    public void Add(string scope, string? rule, CleanupReason reason, long bytes, bool directory = false)
    {
        var key = (scope, string.IsNullOrEmpty(rule) ? "—" : rule, reason);
        var previous = totals.GetValueOrDefault(key);
        totals[key] = (previous.Files + (directory ? 0 : 1), previous.Bytes + bytes, previous.Directories + (directory ? 1 : 0));
    }

    public static CleanupReason OpenFailure(int error) => error switch
    {
        5 => CleanupReason.AccessDenied,
        32 or 33 => CleanupReason.InUse,
        2 or 3 => CleanupReason.IdentityChanged,
        _ => CleanupReason.Unverified
    };

    public string Report() =>
        "| Scope | Rule | Reason | Files | Logical bytes | Directories |\n" +
        "| --- | --- | --- | ---: | ---: | ---: |\n" +
        string.Join('\n', totals.OrderBy(x => x.Key.Scope).ThenBy(x => x.Key.Rule).ThenBy(x => x.Key.Reason)
            .Select(x => $"| {x.Key.Scope} | {x.Key.Rule.Replace("|", "\\|")} | {x.Key.Reason} | {x.Value.Files:N0} | {x.Value.Bytes:N0} | {x.Value.Directories:N0} |"));
}
