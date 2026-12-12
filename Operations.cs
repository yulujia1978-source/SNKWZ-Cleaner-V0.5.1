using System.ComponentModel;
using System.IO;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using Microsoft.Win32.SafeHandles;

namespace Cleaner;

enum CleanupMethod { Reviewed, Recycle, Permanent }
sealed record CleanupRequest(Entry File, CleanupMethod Method, bool RiskConfirmed = false);

static class Cleanup
{
    public static bool TryApply(Policy policy, Entry file, Entry? keep, out string reason) =>
        TryApply(policy, file, keep, out reason, out _);

    public static bool TryApply(Policy policy, Entry file, Entry? keep, out string reason, out bool failed,
        bool permanentPersonal = false, CleanupDiagnostics? diagnostics = null) =>
        TryApply(policy, new(file, permanentPersonal ? CleanupMethod.Permanent :
            file.Level == AccessLevel.Personal ? CleanupMethod.Recycle : CleanupMethod.Reviewed), keep,
            out reason, out failed, policy.FreshManualProtection(), diagnostics);

    internal static bool TryApply(Policy policy, CleanupRequest request, Entry? keep, out string reason, out bool failed,
        ManualProtection? guard, CleanupDiagnostics? diagnostics = null)
    {
        var file = request.File;
        bool reviewed = request.Method == CleanupMethod.Reviewed;
        reason = "";
        failed = false;
        bool operationStarted = false;
        CleanupReason rejection = CleanupReason.Unverified;
        var parents = new List<SafeFileHandle>();
        var keepParents = new List<SafeFileHandle>();
        try
        {
            if (!file.CanSelect || reviewed && !file.CanAutoClean ||
                file.RequiresRiskConfirmation && !request.RiskConfirmed ||
                file.Duplicate != 0 && (keep == null || Policy.Equal(keep.Path, file.Path)))
            {
                rejection = CleanupReason.AbsoluteProtection;
                throw new IOException("Selection is protected or has no duplicate to retain.");
            }
            parents = Native.PinParents(file.Path);
            keepParents = keep == null ? [] : Native.PinParents(keep.Path);
            using var keeper = keep == null ? null : File.OpenRead(keep.Path);
            if (keep != null && (keeper == null || !Native.TrySnapshot(keeper.SafeFileHandle, out var copy) ||
                !policy.RecheckManual(keep, copy, riskConfirmed: true, guard)))
                throw new IOException("The copy to retain changed.");

            if (request.Method != CleanupMethod.Recycle)
            {
                uint access = Native.Delete | Native.ReadAttributes;
                if (keeper != null) access |= Native.ReadData;
                using var handle = Native.Open(file.Path, access, 0);
                Verify(handle);
                using var candidate = keeper == null ? null : new FileStream(handle, FileAccess.Read);
                if (candidate != null && !Duplicates.EqualContent(candidate, keeper!, CancellationToken.None))
                    throw new IOException("Duplicate content changed.");
                operationStarted = true;
                Native.MarkForDeletion(handle);
            }
            else
            {
                using (var handle = Native.Open(file.Path, Native.Delete | Native.ReadAttributes, 0))
                    Verify(handle);
                // Hold the inode open against new writers while permitting the Shell to rename it.
                using var renameGuard = Native.Open(file.Path, Native.ReadData | Native.ReadAttributes, 5);
                Verify(renameGuard);
                if (keeper != null)
                {
                    using var candidate = File.OpenRead(file.Path);
                    if (!Duplicates.EqualContent(candidate, keeper, CancellationToken.None))
                        throw new IOException("Duplicate content changed.");
                }
                operationStarted = true;
                Native.Recycle(file.Path);
            }
            return true;

            void Verify(SafeFileHandle handle)
            {
                if (handle.IsInvalid)
                {
                    int error = Marshal.GetLastPInvokeError();
                    rejection = CleanupDiagnostics.OpenFailure(error);
                    throw new Win32Exception(error);
                }
                if (!Native.TrySnapshot(handle, out var info) ||
                    (reviewed ? !policy.Recheck(file, info) || !policy.RecheckManual(file, info, false, guard) :
                        !policy.RecheckManual(file, info, request.RiskConfirmed, guard)))
                {
                    rejection = info.Links > 1 || (info.Attributes & FileAttributes.ReparsePoint) != 0
                        ? CleanupReason.Link : CleanupReason.IdentityChanged;
                    throw new IOException("File identity or protection changed after scanning.");
                }
                if (reviewed ? !policy.CanCleanRunningState(file, fresh: true) : !policy.CanManuallyCleanRunningState(file))
                {
                    rejection = CleanupReason.Running;
                    throw new IOException("Close the associated application before cleaning it.");
                }
            }
        }
        catch (Exception e) when (Policy.FilesystemError(e) || e is COMException or Win32Exception)
        {
            reason = e.Message;
            failed = operationStarted;
            if (diagnostics != null)
            {
                if (rejection == CleanupReason.Unverified && e is Win32Exception native)
                    rejection = CleanupDiagnostics.OpenFailure(native.NativeErrorCode);
                diagnostics.Add(diagnostics.Scope(policy, file.Folder) ?? "Other", file.Group, rejection, file.Size);
            }
            return false;
        }
        finally
        {
            foreach (var handle in parents.Concat(keepParents)) handle.Dispose();
        }
    }
}

static class Duplicates
{
    public static Dictionary<Entry, int> Find(IEnumerable<Entry> entries, CancellationToken token)
    {
        var groups = new Dictionary<Entry, int>();
        var sizes = entries.Where(x => x.CanManualDelete && !x.CanAutoClean && !x.RequiresRiskConfirmation && x.Size > 0)
            .GroupBy(x => x.Size).Where(g => g.Skip(1).Any()).ToArray();
        int group = 0;
        Parallel.ForEach(sizes, new ParallelOptions { CancellationToken = token, MaxDegreeOfParallelism = 2 }, sized =>
        {
            token.ThrowIfCancellationRequested();
            var quick = sized.Select(e => (Entry: e, Hash: Hash(e, quick: true, token))).Where(x => x.Hash != null)
                .GroupBy(x => x.Hash).Where(g => g.Skip(1).Any());
            foreach (var partial in quick)
            {
                var full = partial.Select(x => (x.Entry, Hash: Hash(x.Entry, quick: false, token))).Where(x => x.Hash != null)
                    .GroupBy(x => x.Hash).Where(g => g.Skip(1).Any());
                foreach (var matches in full)
                {
                    var remaining = matches.Select(x => x.Entry).ToList();
                    while (remaining.Count > 1)
                    {
                        Entry first = remaining[0];
                        remaining.RemoveAt(0);
                        var confirmed = remaining.Where(item => Compare(first, item, token)).ToArray();
                        if (confirmed.Length == 0) continue;
                        lock (groups)
                        {
                            groups[first] = ++group;
                            foreach (var item in confirmed) groups[item] = group;
                        }
                        foreach (var item in confirmed) remaining.Remove(item);
                    }
                }
            }
        });
        return groups;
    }

    static FileStream Open(Entry entry)
    {
        var handle = Native.Open(entry.Path, Native.ReadData | Native.ReadAttributes, 1);
        if (Native.TrySnapshot(handle, out var info) && info.Links == 1 && info.Identity == entry.Identity &&
            info.Size == entry.Size && info.Modified == entry.Modified && (info.Attributes & Policy.Special) == 0)
            return new FileStream(handle, FileAccess.Read);
        handle.Dispose();
        throw new IOException("Unstable file.");
    }

    static string? Hash(Entry entry, bool quick, CancellationToken token)
    {
        try
        {
            using var file = Open(entry);
            using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            byte[] buffer = new byte[65536];
            if (quick)
            {
                int length = (int)Math.Min(file.Length, buffer.Length);
                file.ReadExactly(buffer.AsSpan(0, length));
                hash.AppendData(buffer, 0, length);
                if (file.Length > buffer.Length)
                {
                    file.Position = file.Length - buffer.Length;
                    file.ReadExactly(buffer);
                    hash.AppendData(buffer);
                }
            }
            else
            {
                int read;
                while ((read = file.Read(buffer)) != 0)
                {
                    token.ThrowIfCancellationRequested();
                    hash.AppendData(buffer, 0, read);
                }
            }
            return Convert.ToHexString(hash.GetHashAndReset());
        }
        catch (Exception e) when (Policy.FilesystemError(e)) { return null; }
    }

    static bool Compare(Entry a, Entry b, CancellationToken token)
    {
        try
        {
            using var first = Open(a);
            using var second = Open(b);
            return EqualContent(first, second, token);
        }
        catch (Exception e) when (Policy.FilesystemError(e)) { return false; }
    }

    public static bool EqualContent(FileStream first, FileStream second, CancellationToken token)
    {
        if (first.Length != second.Length) return false;
        byte[] one = new byte[65536], two = new byte[one.Length];
        int length;
        while ((length = first.ReadAtLeast(one, one.Length, throwOnEndOfStream: false)) != 0)
        {
            token.ThrowIfCancellationRequested();
            second.ReadExactly(two.AsSpan(0, length));
            if (!one.AsSpan(0, length).SequenceEqual(two.AsSpan(0, length))) return false;
        }
        return true;
    }
}
