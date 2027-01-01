using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Security.Principal;
using System.Text;
using System.Windows;
using System.Windows.Interop;

namespace WinFolders.Native;

/// <summary>
/// Ensures Drag & Drop always works reliably on Windows 10/11 even when the installer/updater
/// ran elevated as Administrator:
/// 1) Detects whether the current process is running elevated (High IL).
/// 2) Relaunches WinFolders.exe de-elevated (Medium IL) via the running Explorer shell
///    so standard OLE Drag & Drop from Explorer/Desktop/Browsers is never blocked by UIPI.
/// 3) Enables WM_DROPFILES + ChangeWindowMessageFilterEx as a rock-solid fallback.
/// </summary>
public static class ShellDropHelper
{
    private const uint WM_DROPFILES = 0x0233;
    private const uint WM_COPYDATA = 0x004A;
    private const uint WM_COPYGLOBALDATA = 0x0049;
    private const uint MSGFLT_ALLOW = 1;

    private const int SW_SHOWNORMAL = 1;

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool ChangeWindowMessageFilterEx(IntPtr hWnd, uint msg, uint action, IntPtr changeInfo);

    [DllImport("shell32.dll")]
    private static extern void DragAcceptFiles(IntPtr hWnd, [MarshalAs(UnmanagedType.Bool)] bool fAccept);

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    private static extern uint DragQueryFile(IntPtr hDrop, uint iFile, StringBuilder? lpszFile, uint cch);

    [DllImport("shell32.dll")]
    private static extern void DragFinish(IntPtr hDrop);

    public static bool IsProcessElevated()
    {
        try
        {
            using var identity = WindowsIdentity.GetCurrent();
            var principal = new WindowsPrincipal(identity);
            return principal.IsInRole(WindowsBuiltInRole.Administrator);
        }
        catch
        {
            return false;
        }
    }

    /// <summary>
    /// Enables legacy WM_DROPFILES acceptance and allows drop messages through UIPI filter
    /// as a fallback alongside WPF's standard OLE AllowDrop.
    /// </summary>
    public static void EnableLegacyFileDrop(Window window, Action<string[]> onFilesDropped)
    {
        var hwnd = new WindowInteropHelper(window).Handle;
        if (hwnd == IntPtr.Zero) return;

        try
        {
            ChangeWindowMessageFilterEx(hwnd, WM_DROPFILES, MSGFLT_ALLOW, IntPtr.Zero);
            ChangeWindowMessageFilterEx(hwnd, WM_COPYGLOBALDATA, MSGFLT_ALLOW, IntPtr.Zero);
            ChangeWindowMessageFilterEx(hwnd, WM_COPYDATA, MSGFLT_ALLOW, IntPtr.Zero);
            DragAcceptFiles(hwnd, true);

            var source = HwndSource.FromHwnd(hwnd);
            source?.AddHook((IntPtr _, int msg, IntPtr wParam, IntPtr _, ref bool handled) =>
            {
                if ((uint)msg != WM_DROPFILES || wParam == IntPtr.Zero)
                    return IntPtr.Zero;

                try
                {
                    uint count = DragQueryFile(wParam, uint.MaxValue, null, 0);
                    if (count > 0 && count <= 256)
                    {
                        var files = new List<string>((int)count);
                        for (uint i = 0; i < count; i++)
                        {
                            uint len = DragQueryFile(wParam, i, null, 0);
                            if (len == 0) continue;
                            var sb = new StringBuilder((int)len + 2);
                            if (DragQueryFile(wParam, i, sb, (uint)sb.Capacity) > 0)
                            {
                                files.Add(sb.ToString());
                            }
                        }

                        if (files.Count > 0)
                        {
                            window.Dispatcher.BeginInvoke(() => onFilesDropped(files.ToArray()));
                        }
                    }
                    handled = true;
                }
                finally
                {
                    DragFinish(wParam);
                }

                return IntPtr.Zero;
            });
        }
        catch { }
    }

    /// <summary>
    /// Attempts to start a process at normal Medium Integrity Level via the already-running
    /// desktop Explorer shell (IShellWindows -> IShellDispatch2.ShellExecute).
    /// Returns true if launched successfully.
    /// </summary>
    public static bool StartDeElevatedOrNormal(string exePath, string arguments = "", string? workingDir = null)
    {
        if (string.IsNullOrWhiteSpace(exePath) || !File.Exists(exePath))
            return false;

        string workDir = string.IsNullOrWhiteSpace(workingDir)
            ? (Path.GetDirectoryName(exePath) ?? string.Empty)
            : workingDir;

        if (!IsProcessElevated())
        {
            return StartDirect(exePath, arguments, workDir);
        }

        // 1. Try spawning via desktop Explorer's non-elevated Shell.Application COM dispatch
        try
        {
            var shellWindowsType = Type.GetTypeFromProgID("Shell.Application");
            if (shellWindowsType != null)
            {
                // Locate the desktop ShellView via IShellWindows CLSID {9BA05972-F6A8-11CF-A442-00A0C90A8F39}
                var shellWinClsid = new Guid("9BA05972-F6A8-11CF-A442-00A0C90A8F39");
                var tShellWin = Type.GetTypeFromCLSID(shellWinClsid);
                if (tShellWin != null)
                {
                    dynamic? shellWindows = Activator.CreateInstance(tShellWin);
                    if (shellWindows != null)
                    {
                        const int SWC_DESKTOP = 8;
                        const int SWFO_NEEDDISPATCH = 1;
                        object loc = 0;
                        object locEmpty = 0;
                        int hwndDesktop = 0;
                        dynamic? desktopDisp = shellWindows.FindWindowSW(ref loc, ref locEmpty, SWC_DESKTOP, out hwndDesktop, SWFO_NEEDDISPATCH);
                        if (desktopDisp != null)
                        {
                            dynamic? bgDisp = desktopDisp.Document.Application;
                            if (bgDisp != null)
                            {
                                bgDisp.ShellExecute(exePath, arguments, workDir, "open", SW_SHOWNORMAL);
                                return true;
                            }
                        }
                    }
                }
            }
        }
        catch { }

        // 2. Fallback: explorer.exe delegates to the running non-elevated shell (works cleanly without args)
        if (string.IsNullOrWhiteSpace(arguments))
        {
            try
            {
                Process.Start(new ProcessStartInfo("explorer.exe", $"\"{exePath}\"") { UseShellExecute = true });
                return true;
            }
            catch { }
        }

        // 3. Last-resort direct start (WM_DROPFILES fallback will still accept files)
        return StartDirect(exePath, arguments, workDir);
    }

    private static bool StartDirect(string exePath, string arguments, string workDir)
    {
        try
        {
            Process.Start(new ProcessStartInfo
            {
                FileName = exePath,
                Arguments = arguments,
                WorkingDirectory = workDir,
                UseShellExecute = true
            });
            return true;
        }
        catch
        {
            return false;
        }
    }
}
