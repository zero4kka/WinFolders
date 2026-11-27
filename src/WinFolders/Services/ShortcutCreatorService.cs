using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;
using System.Text;

namespace WinFolders.Services;

/// <summary>
/// Creates or removes the WinFolders shortcut in the Windows Start Menu using native IShellLink COM.
/// </summary>
public static class ShortcutCreatorService
{
    [ComImport]
    [Guid("00021401-0000-0000-C000-000000000046")]
    private class ShellLink { }

    [ComImport]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    [Guid("000214F9-0000-0000-C000-000000000046")]
    private interface IShellLinkW
    {
        void GetPath([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder pszFile, int cchMaxPath, IntPtr pfd, int fFlags);
        void GetIDList(out IntPtr ppidl);
        void SetIDList(IntPtr pidl);
        void GetDescription([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder pszName, int cchMaxName);
        void SetDescription([MarshalAs(UnmanagedType.LPWStr)] string pszName);
        void GetWorkingDirectory([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder pszDir, int cchMaxPath);
        void SetWorkingDirectory([MarshalAs(UnmanagedType.LPWStr)] string pszDir);
        void GetArguments([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder pszArgs, int cchMaxPath);
        void SetArguments([MarshalAs(UnmanagedType.LPWStr)] string pszArgs);
        void GetHotkey(out short pwHotkey);
        void SetHotkey(short wHotkey);
        void GetShowCmd(out int piShowCmd);
        void SetShowCmd(int iShowCmd);
        void GetIconLocation([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder pszIconPath, int cchIconPath, out int piIcon);
        void SetIconLocation([MarshalAs(UnmanagedType.LPWStr)] string pszIconPath, int iIcon);
        void SetRelativePath([MarshalAs(UnmanagedType.LPWStr)] string pszPathRel, int dwReserved);
        void Resolve(IntPtr hwnd, int fFlags);
        void SetPath([MarshalAs(UnmanagedType.LPWStr)] string pszFile);
    }

    public static string StartMenuShortcutPath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.Programs),
        "WinFolders.lnk");

    public static bool HasStartMenuShortcut() => File.Exists(StartMenuShortcutPath);

    public static void SetStartMenuShortcut(bool enabled)
    {
        try
        {
            string lnkPath = StartMenuShortcutPath;
            if (!enabled)
            {
                if (File.Exists(lnkPath)) File.Delete(lnkPath);
                return;
            }

            string? exePath = Environment.ProcessPath;
            if (string.IsNullOrWhiteSpace(exePath)) return;
            CreateShortcutAt(lnkPath, exePath);
        }
        catch { }
    }

    public static void CreateShortcutAt(string lnkPath, string targetExe)
    {
        try
        {
            var link = (IShellLinkW)new ShellLink();
            try
            {
                link.SetPath(targetExe);
                string? workDir = Path.GetDirectoryName(targetExe);
                if (!string.IsNullOrEmpty(workDir)) link.SetWorkingDirectory(workDir);
                link.SetDescription("WinFolders — папки рабочего стола Windows");
                link.SetIconLocation(targetExe, 0);

                var file = (IPersistFile)link;
                file.Save(lnkPath, false);
            }
            finally
            {
                Marshal.ReleaseComObject(link);
            }
        }
        catch { }
    }
}
