using System.ComponentModel;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media.Imaging;
using Microsoft.Win32.SafeHandles;

namespace Cleaner;

static partial class Native
{
    public const uint ReadAttributes = 0x80, ReadData = 0x80000000, Delete = 0x10000, ShareAll = 7;
    const uint OpenExisting = 3, OpenReparsePoint = 0x200000, BackupSemantics = 0x02000000;

    public record struct Fingerprint(uint Volume, ulong Index, long Created);
    public record struct Snapshot(Fingerprint Identity, long Size, DateTime Modified, uint Links, FileAttributes Attributes);
    [StructLayout(LayoutKind.Sequential)]
    struct HandleInfo
    {
        public uint Attributes, CreatedLow, CreatedHigh, AccessLow, AccessHigh, ModifiedLow, ModifiedHigh,
            Volume, SizeHigh, SizeLow, Links, IndexHigh, IndexLow;
    }

    [DllImport("kernel32", CharSet = CharSet.Unicode, ExactSpelling = true, SetLastError = true)]
    static extern SafeFileHandle CreateFileW(string path, uint access, uint share, nint security, uint mode, uint flags, nint template);
    [DllImport("kernel32", SetLastError = true)]
    static extern bool GetFileInformationByHandle(SafeFileHandle file, out HandleInfo info);
    [DllImport("kernel32", SetLastError = true)]
    static extern bool SetFileInformationByHandle(SafeFileHandle file, int informationClass, ref int deleteFlag, uint size);

    [StructLayout(LayoutKind.Sequential)]
    struct StandardInfo
    {
        public long AllocationSize, EndOfFile;
        public uint Links;
        public byte DeletePending, Directory;
    }

    [DllImport("kernel32", SetLastError = true)]
    static extern bool GetFileInformationByHandleEx(SafeFileHandle handle, int infoClass, out StandardInfo info, uint size);

    public static long? AllocationBytes(SafeFileHandle handle) =>
        GetFileInformationByHandleEx(handle, 1, out var info, (uint)Marshal.SizeOf<StandardInfo>()) ? info.AllocationSize : null;

    public static SafeFileHandle Open(string path, uint access, uint share) =>
        CreateFileW(@"\\?\" + path, access, share, 0, OpenExisting, OpenReparsePoint | BackupSemantics, 0);

    public static bool TrySnapshot(SafeFileHandle file, out Snapshot snapshot)
    {
        snapshot = default;
        if (file.IsInvalid || !GetFileInformationByHandle(file, out var info)) return false;
        try
        {
            snapshot = new(new(info.Volume, ((ulong)info.IndexHigh << 32) | info.IndexLow,
                ((long)info.CreatedHigh << 32) | info.CreatedLow), ((long)info.SizeHigh << 32) | info.SizeLow,
                DateTime.FromFileTimeUtc(((long)info.ModifiedHigh << 32) | info.ModifiedLow), info.Links, (FileAttributes)info.Attributes);
            return true;
        }
        catch (ArgumentOutOfRangeException) { return false; }
    }

    public static void MarkForDeletion(SafeFileHandle handle)
    {
        int delete = 1;
        if (!SetFileInformationByHandle(handle, 4, ref delete, 4))
            throw new Win32Exception(Marshal.GetLastWin32Error());
    }

    public static List<SafeFileHandle> PinParents(string path)
    {
        if (!Policy.LocalDrivePath(path)) throw new IOException("Unsafe path.");
        var handles = new List<SafeFileHandle>();
        var chain = new Stack<string>();
        for (string? parent = Path.GetDirectoryName(path); parent != null; parent = Path.GetDirectoryName(parent))
            chain.Push(parent);
        try
        {
            foreach (string parent in chain)
            {
                var handle = Open(parent, ReadAttributes, 3);
                handles.Add(handle);
                if (!TrySnapshot(handle, out var snapshot) ||
                    (snapshot.Attributes & (FileAttributes.ReparsePoint | FileAttributes.Directory)) != FileAttributes.Directory)
                    throw new IOException("Unavailable directory or reparse point.");
            }
            return handles;
        }
        catch
        {
            foreach (var handle in handles) handle.Dispose();
            throw;
        }
    }

    [DllImport("shell32")]
    static extern int SHGetKnownFolderPath(in Guid id, uint flags, nint token, out nint path);

    public static string KnownFolder(string guid)
    {
        int result = SHGetKnownFolderPath(new Guid(guid), 0x4000, 0, out nint path);
        try { return result == 0 ? Marshal.PtrToStringUni(path) ?? "" : ""; }
        finally { Marshal.FreeCoTaskMem(path); }
    }

    [ComImport, Guid("43826D1E-E718-42EE-BC55-A1E261C37BFE"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IShellItem
    {
        void BindToHandler(nint binding, in Guid handler, in Guid iid, [MarshalAs(UnmanagedType.Interface)] out object transfer);
    }

    [ComImport, Guid("00ADB003-BDE9-45C6-8E29-D09F9353E108"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface ITransferSource
    {
        void UnusedAdvise();
        void UnusedUnadvise();
        void UnusedSetProperties();
        void UnusedOpenItem();
        void UnusedMoveItem();
        [PreserveSig] int RecycleItem(IShellItem source, IShellItem destination, uint flags, out IShellItem? item);
    }

    [DllImport("shell32", CharSet = CharSet.Unicode, ExactSpelling = true)]
    static extern int SHCreateItemFromParsingName(string path, nint binding, in Guid iid, out IShellItem item);
    [DllImport("shell32", ExactSpelling = true)]
    static extern int SHGetKnownFolderItem(in Guid folder, uint flags, nint token, in Guid iid, out IShellItem item);

    public static void Recycle(string path)
    {
        if (path.Length >= 260) throw new IOException("Shell recycle is disabled for long paths in this version.");
        Guid iid = typeof(IShellItem).GUID;
        object? transfer = null;
        IShellItem? parent = null, file = null, bin = null, recycled = null;
        try
        {
            Marshal.ThrowExceptionForHR(SHCreateItemFromParsingName(Path.GetDirectoryName(path)!, 0, iid, out parent));
            Marshal.ThrowExceptionForHR(SHCreateItemFromParsingName(path, 0, iid, out file));
            Marshal.ThrowExceptionForHR(SHGetKnownFolderItem(new Guid("B7534046-3ECB-4C18-BE4E-64CD4CB7D6AC"), 0, 0, iid, out bin));
            parent.BindToHandler(0, new Guid("D5E346A1-F753-4932-B403-4574800E2498"),
                typeof(ITransferSource).GUID, out transfer);
            int hr = ((ITransferSource)transfer).RecycleItem(file, bin, 0x80, out recycled);
            // RecycleItem has a separate RemoveItem counterpart. There is no retry using RemoveItem.
            if (hr < 0 || recycled == null || File.Exists(path)) throw new IOException($"Recycle operation did not return an item (0x{hr:X8}).");
        }
        finally
        {
            foreach (var item in new object?[] { recycled, transfer, bin, file, parent })
                if (item != null) Marshal.ReleaseComObject(item);
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    struct IconSize { public int Width, Height; }
    [ComImport, Guid("BCC18B79-BA16-442F-80C4-8A59C30C463B"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IShellItemImageFactory
    {
        [PreserveSig] int GetImage(IconSize size, uint flags, out nint bitmap);
    }
    [DllImport("shell32", CharSet = CharSet.Unicode, EntryPoint = "SHCreateItemFromParsingName", ExactSpelling = true)]
    static extern int GetImageFactory(string path, nint binding, in Guid iid, out IShellItemImageFactory item);
    [DllImport("gdi32")]
    static extern bool DeleteObject(nint bitmap);
    public static BitmapSource? Thumbnail(string path)
    {
        if (GetImageFactory(path, 0, typeof(IShellItemImageFactory).GUID, out var factory) < 0) return null;
        try
        {
            if (factory.GetImage(new() { Width = 320, Height = 220 }, 0x1, out nint bitmap) < 0 || bitmap == 0) return null;
            try
            {
                var image = Imaging.CreateBitmapSourceFromHBitmap(bitmap, 0, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
                image.Freeze();
                return image;
            }
            finally { DeleteObject(bitmap); }
        }
        finally { Marshal.ReleaseComObject(factory); }
    }

    [StructLayout(LayoutKind.Sequential)]
    struct RecycleInfo { public uint Size; public long Bytes, Items; }
    [DllImport("shell32", CharSet = CharSet.Unicode, ExactSpelling = true)]
    static extern int SHQueryRecycleBinW(string root, ref RecycleInfo info);
    [DllImport("shell32", CharSet = CharSet.Unicode, ExactSpelling = true)]
    static extern int SHEmptyRecycleBinW(nint owner, string root, uint flags);

    public static int EmptyConfirmedCRecycleBin(nint owner) =>
        SHEmptyRecycleBinW(owner, @"C:\", 0x1); // SHERB_NOCONFIRMATION; caller already confirmed.

    public static (long Items, long Bytes) RecycleStats(string root)
    {
        var info = new RecycleInfo { Size = (uint)Marshal.SizeOf<RecycleInfo>() };
        return SHQueryRecycleBinW(root, ref info) == 0 ? (info.Items, info.Bytes) : (0, 0);
    }
}
