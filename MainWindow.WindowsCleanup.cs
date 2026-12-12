using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;

namespace Cleaner;

public partial class MainWindow
{
    WrapPanel WindowsCleanupActions() => Row(
        Button("Windows Disk Cleanup", () => OpenWindowsTool("cleanmgr.exe", "/d C"), !Busy),
        Button("Windows Storage", () => Launch("ms-settings:storagesense"), !Busy),
        Button("Windows Storage Sense", () => Launch("ms-settings:storagepolicies"), !Busy),
        Button("Windows Delivery Optimization", () => Launch("ms-settings:delivery-optimization"), !Busy),
        Button("Windows component maintenance", StartComponentTask, !Busy));

    void OpenWindowsTool(string executable, string arguments, bool elevate = false)
    {
        try
        {
            using var process = Process.Start(new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, executable), arguments)
            {
                UseShellExecute = true,
                Verb = elevate ? "runas" : ""
            });
        }
        catch (Win32Exception error) when (error.NativeErrorCode == 1223) { }
        catch (Exception error) { Error(error); }
    }

    void StartComponentTask()
    {
        if (MessageBox.Show(this, T("Run the Windows task to maintain superseded components?"),
            T("Windows component maintenance"), MessageBoxButton.YesNo, MessageBoxImage.Question,
            MessageBoxResult.No) != MessageBoxResult.Yes) return;
        OpenWindowsTool("schtasks.exe", @"/Run /TN ""\Microsoft\Windows\Servicing\StartComponentCleanup""", elevate: true);
    }

    void EmptySystemRecycleBin()
    {
        if (Busy) return;
        try
        {
            var space = Native.RecycleStats(@"C:\");
            if (space.Items == 0)
            {
                MessageBox.Show(this, T("No items detected in the C: Recycle Bin."), Title);
                return;
            }
            string estimate = $"{space.Items:N0} {T("file count unit")} · {Format.Bytes(space.Bytes)}";
            if (MessageBox.Show(this, $"{estimate}{Environment.NewLine}{T("Emptying the C: Recycle Bin permanently removes all its items.")}",
                T("Empty C: Recycle Bin"), MessageBoxButton.YesNo, MessageBoxImage.Warning,
                MessageBoxResult.No) != MessageBoxResult.Yes) return;
            int result = Native.EmptyConfirmedCRecycleBin(new WindowInteropHelper(this).Handle);
            if (result < 0 && result is not (unchecked((int)0x80004004) or unchecked((int)0x800704C7)))
                Marshal.ThrowExceptionForHR(result);
            Render();
        }
        catch (Exception error) { Error(error); }
    }
}
