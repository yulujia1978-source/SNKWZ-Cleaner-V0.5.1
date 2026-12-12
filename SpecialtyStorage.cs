using System.IO;
using Microsoft.Win32;

namespace Cleaner;

sealed record SpecialtyLocation(string App, string Path, string Evidence)
{
    public string Scope => Policy.Under(Path, @"C:\") ? "C: scan" : "Other drive · location only";
}

sealed record SpecialtyItem(string Category, string Account, string AppPath);

static class SpecialtyStorage
{
    public static readonly string[] Apps = ["WeChat", "QQ", "Jianying", "CapCut"];

    internal static string[] Processes(string name) => name switch
    {
        "WeChat" => ["WeChat", "Weixin", "WeixinExt", "WeixinAppEx", "WeChatAppEx", "WeChatPlayer", "WeChatUtility"],
        "QQ" => ["QQ", "QQNT", "QQScLauncher", "QQProtect", "QQExternal"],
        "Jianying" => ["JianyingPro", "JianyingProRender", "JianyingProPlayer", "VEAppTray"],
        "CapCut" => ["CapCut", "CapCutRender", "CapCutPlayer", "VEAppTray"],
        _ => [name]
    };

    public static string Canonical(string name) => name switch
    {
        "微信" or "Weixin" or "WeChat" or "WeChat (64-bit)" => "WeChat",
        "腾讯QQ" or "腾讯 QQ" or "Tencent QQ" or "QQNT" => "QQ",
        "剪映" or "剪映专业版" or "JianyingPro" => "Jianying",
        _ => name
    };

    public static bool IsSpecialty(string name) => Apps.Contains(name, StringComparer.OrdinalIgnoreCase);

    public static string? ByFolderName(string name) => name.ToLowerInvariant() switch
    {
        "wechat files" or "xwechat_files" or "weixin files" => "WeChat",
        "tencent files" or "qq files" or "qqnt files" => "QQ",
        "jianyingpro draft" or "jianyingpro drafts" or "剪映专业版草稿" => "Jianying",
        "capcut draft" or "capcut drafts" => "CapCut",
        _ => null
    };

    // Exact paths selected in an application's own settings can be registered for analysis.
    public static bool TryParseLocation(string text, out SpecialtyLocation location)
    {
        location = null!;
        int equals = text.IndexOf('=');
        if (equals <= 0) return false;
        string app = Canonical(text[..equals].Trim());
        string path = text[(equals + 1)..].Trim().TrimEnd('\\');
        if (!IsSpecialty(app) || !ValidStorageRoot(path)) return false;
        location = new(app, path, "User-provided location");
        return true;
    }

    public static bool ValidStorageRoot(string path) =>
        Policy.LocalDrivePath(path) && path.Length > 3 &&
        !Policy.Equal(path, Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles)) &&
        !Policy.Equal(path, Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86)) &&
        !Policy.Equal(path, RuleSet.Windows) && !Policy.Under(path, RuleSet.Windows) &&
        !Policy.Equal(path, RuleSet.Profile) && !Policy.Equal(path, RuleSet.Local) && !Policy.Equal(path, RuleSet.Roaming) &&
        !Policy.Equal(path, RuleSet.ProgramData) && !Policy.Equal(path, Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments));

    public static IEnumerable<SpecialtyLocation> RegistryLocations()
    {
        var keys = new (string App, string Key)[]
        {
            ("WeChat", @"SOFTWARE\Tencent\WeChat"), ("WeChat", @"SOFTWARE\Tencent\Weixin"),
            ("QQ", @"SOFTWARE\Tencent\QQ"), ("QQ", @"SOFTWARE\Tencent\QQNT")
        };
        foreach (var (app, keyName) in keys)
        {
            var found = new List<SpecialtyLocation>();
            try
            {
                using var key = Registry.CurrentUser.OpenSubKey(keyName, writable: false);
                if (key != null)
                {
                    foreach (string value in new[] { "FileSavePath", "FileSaveDir", "DataPath", "OldFileSavePath" })
                    {
                        if (key.GetValue(value) is not string raw) continue;
                        string path = raw.Trim().Trim('"').TrimEnd('\\');
                        if (!ValidStorageRoot(path)) continue;
                        // A registry field may store the parent folder. Prefer a product-specific child.
                        string[] childNames = app == "WeChat" ? ["xwechat_files", "WeChat Files"] : ["Tencent Files", "QQ Files"];
                        int prior = found.Count;
                        foreach (string child in childNames)
                        {
                            string dedicated = Path.Combine(path, child);
                            if (Directory.Exists(dedicated)) found.Add(new(app, dedicated, "Registry storage location"));
                        }
                        if (ByFolderName(Path.GetFileName(path)) == app || found.Count == prior && Directory.Exists(path))
                            found.Add(new(app, path, value == "OldFileSavePath" ? "Previous registry location" : "Registry storage location"));
                    }
                    if (key.GetValue("InstallPath") is string installRaw)
                    {
                        string install = installRaw.Trim().Trim('"').TrimEnd('\\');
                        if (ValidStorageRoot(install) && Directory.Exists(install))
                            found.Add(new(app, install, "Application install location"));
                    }
                }
            }
            catch (Exception e) when (Policy.FilesystemError(e)) { }
            foreach (var entry in found) yield return entry;
        }
    }

    public static SpecialtyItem Describe(Entry file, SoftwareRoot owner) =>
        Describe(file.Path, file.Name, file.Kind, owner, file.Group.Length > 0 && file.Level is AccessLevel.Cache or AccessLevel.Safe
            ? file.DefaultSelected ? "Safe candidates" : "Deep candidates" : null);

    public static SpecialtyItem Describe(string path, string name, Kind kind, SoftwareRoot owner, string? reviewedCategory = null)
    {
        string relative = Path.GetRelativePath(owner.Path, path);
        string[] parts = relative.Split('\\');
        string account = Account(owner.Name, parts[0]);
        if (owner.Name == "WeChat" && account.Length == 0 && parts.Length > 2 &&
            parts[1] is "FileStorage" or "Msg" or "db_storage") account = parts[0];
        if (reviewedCategory != null) return new(reviewedCategory, account, owner.Path);
        string ext = Path.GetExtension(name).ToLowerInvariant();
        string category;
        if (owner.Name is "WeChat" or "QQ")
        {
            category = Has("db_storage", "nt_db", "Database", "Index", "Keys", "Account", "Login") ||
                Has("Msg") && (ext is ".db" or ".db3" or ".sqlite" or ".dat" or ".key" or ".wal" or ".ini")
                ? "Chat records and credentials"
                : Has("Thumb", "Thumbs", "ThumbCache", "thumbnails") ? "Preview images"
                : Has("Voice", "Audio", "Ptt") || ext is ".amr" or ".silk" ? "Voice attachments"
                : Has("Video", "Videos", "VideoCache") || kind == Kind.Video ? "Chat videos"
                : Has("Image", "Images", "Pic", "Picture", "ImageCache") || kind == Kind.Image ? "Chat images"
                : Has("File", "Files", "FileRecv", "FileStorage", "MsgAttach", "Download", "Downloads") ? "Received files"
                : Has("Log", "Logs", "Crash", "Crashpad") ? "Application diagnostics"
                : Has("Temp", "STemp", "Cache") ? "Unverified application cache"
                : Has("Update", "Updates", "Installer", "Upgrade") ? "Update or version files"
                : "App data";
        }
        else
        {
            category = Has("com.lveditor.draft", "Drafts", "Projects", "Project", "AutoSave", "Draft") ||
                name.StartsWith("draft_", StringComparison.OrdinalIgnoreCase) ? "Editor projects and drafts"
                : Has("Export", "Exports", "Exported", "Output") ? "Editor exports"
                : Has("Proxy", "ProxyCache", "Proxies") ? "Proxy media"
                : Has("Render", "RenderCache", "Preview", "PreviewCache") ? "Render and preview cache"
                : Has("AudioCache", "Audio", "Subtitle", "Subtitles", "Caption", "Captions", "AICache") ? "Audio, subtitle and AI data"
                : Has("Materials", "Resources", "Effects", "Material", "Download", "Downloads") ? "Downloaded media and effects"
                : Has("Log", "Logs", "Crash", "Crashpad") ? "Application diagnostics"
                : Has("Cache", "Temp", "GPUCache") ? "Unverified application cache"
                : Has("Update", "Updates", "Installer", "Upgrade") ? "Update or version files"
                : kind is Kind.Video or Kind.Audio or Kind.Image ? "Editor source or output media"
                : "App data";
        }
        return new(category, account, owner.Path);

        bool Has(params string[] names) => parts.Take(parts.Length - 1)
            .Any(segment => names.Contains(segment, StringComparer.OrdinalIgnoreCase));
    }

    static string Account(string app, string first)
    {
        if (app == "WeChat" && first.StartsWith("wxid_", StringComparison.OrdinalIgnoreCase)) return first;
        if (app == "QQ" && first.Length is >= 5 and <= 15 && first.All(char.IsAsciiDigit)) return first;
        return "";
    }
}
