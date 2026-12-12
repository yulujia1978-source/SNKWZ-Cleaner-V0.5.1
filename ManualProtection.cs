using System.IO;
using Microsoft.Win32;

namespace Cleaner;

enum ManualAccess : byte { Legacy, Ordinary, HighRisk, System, Unverified, UserProtected, Link, Attributes, Identity, AccessDenied, InUse }

sealed class ManualProtection
{
    static readonly HashSet<string> SystemFolders = new(StringComparer.OrdinalIgnoreCase)
    {
        "Windows", "WinSxS", "System32", "SysWOW64", "SystemResources", "DriverStore", "Windows.old",
        "System Volume Information", "$Recycle.Bin", "$WINDOWS.~BT", "$WINDOWS.~WS", "Recovery", "Boot", "EFI",
        "WindowsApps", "Common Files", "Microsoft.NET", "assembly", "SystemCertificates"
    };
    static readonly HashSet<string> SystemFiles = new(StringComparer.OrdinalIgnoreCase)
    {
        "bootmgr", "bootmgr.efi", "bootnxt", "ntldr", "ntdetect.com", "boot.ini", "bcd",
        "pagefile.sys", "swapfile.sys", "hiberfil.sys", "ntuser.dat", "usrclass.dat", "desktop.ini",
        "kernel32.dll", "kernelbase.dll", "ntdll.dll", "hal.dll", "ntoskrnl.exe", "winload.exe", "winlogon.exe",
        "vcruntime140.dll", "msvcp140.dll", "ucrtbase.dll"
    };
    static readonly HashSet<string> RiskFiles = new(StringComparer.OrdinalIgnoreCase)
    {
        "AGENTS.md", "Cookies", "Preferences", "Local State", "History", "Bookmarks", "Login Data"
    };
    static readonly HashSet<string> OrdinarySpecialty = new(StringComparer.Ordinal)
    {
        "Preview images", "Chat images", "Chat videos", "Received files", "Application diagnostics",
        "Update or version files", "Editor exports", "Proxy media", "Render and preview cache", "Audio, subtitle and AI data"
    };
    readonly HashSet<string> dependencies;
    readonly bool inventoryAvailable;
    static readonly string WindowsTemp = Path.Combine(RuleSet.Windows, "Temp");
    static readonly string InstallerCache = Path.Combine(RuleSet.ProgramData, "Package Cache");
    static readonly string WindowsLocal = Path.Combine(RuleSet.Local, "Microsoft", "Windows");
    static readonly string WindowsRoaming = Path.Combine(RuleSet.Roaming, "Microsoft", "Windows");
    static readonly string WindowsExplorerCache = Path.Combine(WindowsLocal, "Explorer");
    static readonly string UserWerArchive = Path.Combine(WindowsLocal, "WER", "ReportArchive");
    static readonly string ProfileAppData = Path.Combine(RuleSet.Profile, "AppData");
    string lastFolder = "";
    bool lastSystemFolder, lastWindows, lastWindowsProfile, lastReviewedTemp, lastAppData, lastPersonal, lastProfile;
    SoftwareRoot? lastOwner;

    internal ManualProtection(IEnumerable<string> dependencies, bool inventoryAvailable = true)
    {
        this.dependencies = new(dependencies, StringComparer.OrdinalIgnoreCase);
        this.inventoryAvailable = inventoryAvailable;
    }

    public static ManualProtection Load()
    {
        var protectedPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        bool available = false;
        try
        {
            using var system = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Services", writable: false);
            if (system != null)
            {
                foreach (string name in system.GetSubKeyNames())
                {
                    try
                    {
                        using var service = system.OpenSubKey(name, writable: false);
                        using var parameters = service?.OpenSubKey("Parameters", writable: false);
                        AddReference(service?.GetValue("ImagePath") as string);
                        AddReference(parameters?.GetValue("ServiceDll") as string);
                    }
                    catch (Exception e) when (Policy.FilesystemError(e)) { }
                }
                available = true;
            }
            foreach (string key in new[] { @"SOFTWARE\Microsoft\Windows\CurrentVersion\Run",
                         @"SOFTWARE\Microsoft\Windows\CurrentVersion\RunOnce" })
            {
                using var startup = Registry.LocalMachine.OpenSubKey(key, writable: false);
                foreach (string entry in startup?.GetValueNames() ?? [])
                    AddReference(startup!.GetValue(entry) as string);
            }
        }
        catch (Exception e) when (Policy.FilesystemError(e)) { }
        return new(protectedPaths, available);

        void AddReference(string? command)
        {
            if (string.IsNullOrWhiteSpace(command)) return;
            string value = Environment.ExpandEnvironmentVariables(command.Trim());
            if (value.StartsWith(@"\??\", StringComparison.Ordinal)) value = value[4..];
            if (value.StartsWith(@"\\?\", StringComparison.Ordinal)) value = value[4..];
            if (value.StartsWith('"'))
            {
                int end = value.IndexOf('"', 1);
                if (end < 0) return;
                value = value[1..end];
            }
            else
            {
                int dot = value.IndexOfAny(['\t', ',', '"']);
                if (dot >= 0) value = value[..dot];
                for (int i = 0; i + 4 <= value.Length; i++)
                {
                    if (value[i] != '.' || i + 4 < value.Length && value[i + 4] != ' ') continue;
                    var suffix = value.AsSpan(i, 4);
                    if (!suffix.Equals(".exe", StringComparison.OrdinalIgnoreCase) &&
                        !suffix.Equals(".sys", StringComparison.OrdinalIgnoreCase) &&
                        !suffix.Equals(".dll", StringComparison.OrdinalIgnoreCase)) continue;
                    value = value[..(i + 4)];
                    break;
                }
            }
            if (!Policy.LocalDrivePath(value)) return;
            protectedPaths.Add(value);
            if (Policy.Under(value, RuleSet.Windows)) return;
            string? directory = Path.GetDirectoryName(value);
            if (directory is { Length: > 3 }) protectedPaths.Add(directory);
        }
    }

    public ManualAccess Evaluate(Policy policy, string path, string folder, string name, Kind kind, bool project,
        bool reviewed, string group)
    {
        string extension = Path.GetExtension(name).ToLowerInvariant();
        if (SystemFiles.Contains(name) || name.StartsWith("NTUSER.DAT.", StringComparison.OrdinalIgnoreCase) ||
            name.StartsWith("UsrClass.dat.", StringComparison.OrdinalIgnoreCase) ||
            extension is ".sys" or ".efi" or ".cpl" or ".mui" or ".ocx" or ".cat" ||
            dependencies.Contains(path)) return ManualAccess.System;
        if (!Policy.Equal(lastFolder, folder))
        {
            lastFolder = folder;
            var names = SystemFolders.GetAlternateLookup<ReadOnlySpan<char>>();
            var components = folder.AsSpan(3);
            lastSystemFolder = IsBelow(folder, InstallerCache);
            foreach (var component in components.Split('\\'))
                if (names.Contains(components[component])) { lastSystemFolder = true; break; }
            for (string? ancestor = folder; !lastSystemFolder && ancestor is { Length: > 3 }; ancestor = Path.GetDirectoryName(ancestor))
                lastSystemFolder = dependencies.Contains(ancestor);
            lastWindows = IsBelow(folder, RuleSet.Windows);
            lastWindowsProfile = IsBelow(folder, WindowsLocal) || IsBelow(folder, WindowsRoaming);
            lastReviewedTemp = IsBelow(folder, WindowsTemp);
            lastAppData = IsBelow(folder, ProfileAppData) || IsBelow(folder, RuleSet.Local) || IsBelow(folder, RuleSet.Roaming);
            lastProfile = Policy.Under(folder, RuleSet.Profile);
            lastPersonal = policy.InPersonal(folder);
            lastOwner = lastSystemFolder || lastWindows ? null : policy.Software.Locate(folder);
        }

        if (lastWindows) return reviewed && lastReviewedTemp
            ? ManualAccess.Ordinary : ManualAccess.System;
        if (lastSystemFolder) return ManualAccess.System;
        if (lastWindowsProfile)
            return reviewed && (group == "Thumbnails" && Policy.Equal(folder, WindowsExplorerCache) ||
                group == "User WER archive" && Policy.Under(folder, UserWerArchive))
                ? ManualAccess.Ordinary : ManualAccess.System;
        if (!inventoryAvailable && !reviewed) return ManualAccess.Unverified;
        if (reviewed) return ManualAccess.Ordinary;

        var owner = lastOwner;
        if (owner?.Name == "Shared software data") return ManualAccess.Unverified;
        if (lastAppData && owner == null) return ManualAccess.Unverified;
        if (!lastPersonal && !lastProfile && owner == null) return ManualAccess.Unverified;
        if (owner is { Role: "Program files" } && !SpecialtyStorage.IsSpecialty(owner.Name) &&
            !lastProfile && !owner.ThirdPartyInstall) return ManualAccess.Unverified;
        if (project || owner is { Role: "Program files" } || RiskFiles.Contains(name) ||
            name.StartsWith('.') || extension is ".db" or ".db3" or ".ldb" or ".sqlite" or ".sqlite3" or ".key" or
                ".pem" or ".json" or ".ini" or ".xml" or ".reg" or ".dll" or ".exe" or ".lnk" or ".config")
            return ManualAccess.HighRisk;
        if (owner != null && SpecialtyStorage.IsSpecialty(owner.Name))
            return OrdinarySpecialty.Contains(SpecialtyStorage.Describe(path, name, kind, owner).Category)
                ? ManualAccess.Ordinary : ManualAccess.HighRisk;
        return lastPersonal && kind != Kind.Other ? ManualAccess.Ordinary : ManualAccess.HighRisk;
    }

    static bool IsBelow(string folder, string root) => Policy.Equal(folder, root) || Policy.Under(folder, root);
}
