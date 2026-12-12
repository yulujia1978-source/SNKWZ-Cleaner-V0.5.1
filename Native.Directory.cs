using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace Cleaner;

static partial class Native
{
    public record struct DirectoryEntry(string Name, FileAttributes Attributes, DateTime Created, DateTime Modified,
        long Size, long? Allocation, ulong FileId);

    [DllImport("kernel32", EntryPoint = "GetFileInformationByHandleEx", SetLastError = true)]
    static extern bool QueryDirectory(SafeFileHandle handle, int informationClass, nint buffer, uint size);

    /// <summary>Read FILE_ID_BOTH_DIR_INFO batches through a directory handle.</summary>
    public sealed class DirectoryReader : IDisposable
    {
        const int BufferSize = 64 * 1024, FileIdBothDirectoryInfo = 10, NameOffset = 104;
        readonly nint buffer = Marshal.AllocHGlobal(BufferSize);
        public int Fallbacks { get; private set; }
        public uint Volume { get; private set; }

        public void Read(string path, List<DirectoryEntry> entries, CancellationToken token)
        {
            entries.Clear();
            using var directory = Open(path, 1 | ReadAttributes, ShareAll);
            if (directory.IsInvalid) throw new Win32Exception(Marshal.GetLastWin32Error());
            if (!TrySnapshot(directory, out var info) ||
                (info.Attributes & (FileAttributes.Directory | FileAttributes.ReparsePoint)) != FileAttributes.Directory)
                throw new IOException("The directory changed or is a link.");
            Volume = info.Identity.Volume;

            while (true)
            {
                token.ThrowIfCancellationRequested();
                if (!QueryDirectory(directory, FileIdBothDirectoryInfo, buffer, BufferSize))
                {
                    int error = Marshal.GetLastWin32Error();
                    if (error == 18) return; // ERROR_NO_MORE_FILES
                    if (error is not (1 or 50 or 87 or 120)) throw new Win32Exception(error);

                    // Some filesystem drivers do not implement the extended enumeration.
                    entries.Clear();
                    Fallbacks++;
                    foreach (var entry in new DirectoryInfo(path).EnumerateFileSystemInfos("*",
                        new EnumerationOptions { AttributesToSkip = 0, IgnoreInaccessible = false }))
                    {
                        token.ThrowIfCancellationRequested();
                        entries.Add(new(entry.Name, entry.Attributes, entry.CreationTimeUtc, entry.LastWriteTimeUtc,
                            entry is FileInfo file ? file.Length : 0, null, 0));
                    }
                    return;
                }

                for (int offset = 0; ;)
                {
                    int nameBytes = Marshal.ReadInt32(buffer, offset + 60);
                    int next = Marshal.ReadInt32(buffer, offset);
                    int maxLength = next == 0 ? BufferSize - offset : next;
                    if (nameBytes <= 0 || (nameBytes & 1) != 0 || maxLength > BufferSize - offset ||
                        maxLength < NameOffset || nameBytes > maxLength - NameOffset || (next & 7) != 0)
                        throw new IOException("Invalid directory record.");
                    string name = Marshal.PtrToStringUni(buffer + offset + NameOffset, nameBytes / 2)!;
                    if (name is not ("." or ".."))
                    {
                        var attributes = (FileAttributes)Marshal.ReadInt32(buffer, offset + 56);
                        long logical = Marshal.ReadInt64(buffer, offset + 40);
                        long allocated = Marshal.ReadInt64(buffer, offset + 48);
                        var id = unchecked((ulong)Marshal.ReadInt64(buffer, offset + 96));
                        entries.Add(new(name, attributes, Time(offset + 8), Time(offset + 24), Math.Max(logical, 0),
                            allocated >= 0 ? allocated : null, id));
                    }
                    if (next == 0) break;
                    offset += next;
                    if (offset > BufferSize - NameOffset) throw new IOException("Invalid directory offset.");
                }
            }
        }

        DateTime Time(int offset)
        {
            long value = Marshal.ReadInt64(buffer, offset);
            return value is > 0 and <= 2650467743999999999L ? DateTime.FromFileTimeUtc(value) : DateTime.MinValue;
        }

        public void Dispose() => Marshal.FreeHGlobal(buffer);
    }

    [DllImport("kernel32", CharSet = CharSet.Unicode, ExactSpelling = true, SetLastError = true)]
    static extern uint GetCompressedFileSizeW(string path, out uint high);

    public static long? CompressedBytes(string path)
    {
        uint low = GetCompressedFileSizeW(@"\\?\" + path, out uint high);
        return low == uint.MaxValue && Marshal.GetLastWin32Error() != 0 ? null : (long)high << 32 | low;
    }
}
