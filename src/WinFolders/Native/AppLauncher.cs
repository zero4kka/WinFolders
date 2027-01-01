using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;

namespace WinFolders.Native;

public static class AppLauncher
{
    private enum SIGDN : uint
    {
        SIGDN_NORMALDISPLAY = 0x00000000
    }

    [ComImport]
    [Guid("43826d1e-e718-42ee-bc55-a1e261c37bfe")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IShellItem
    {
        void BindToHandler(IntPtr pbc, [MarshalAs(UnmanagedType.LPStruct)] Guid bhid, [MarshalAs(UnmanagedType.LPStruct)] Guid riid, out IntPtr ppv);
        void GetParent(out IShellItem ppsi);
        [PreserveSig]
        int GetDisplayName(SIGDN sigdnName, [MarshalAs(UnmanagedType.LPWStr)] out string ppszName);
        void GetAttributes(uint sfgaoMask, out uint psfgaoAttribs);
        void Compare(IShellItem psi, uint hint, out int piOrder);
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode, PreserveSig = true)]
    private static extern int SHCreateItemFromParsingName(
        [MarshalAs(UnmanagedType.LPWStr)] string pszPath,
        IntPtr pbc,
        [MarshalAs(UnmanagedType.LPStruct)] Guid riid,
        [MarshalAs(UnmanagedType.Interface)] out IShellItem? ppv);

    [DllImport("shell32.dll", CharSet = CharSet.Unicode, PreserveSig = true)]
    private static extern int SHGetKnownFolderPath(
        [MarshalAs(UnmanagedType.LPStruct)] Guid rfid,
        uint dwFlags,
        IntPtr hToken,
        out IntPtr ppszPath);

    private static readonly Guid ShellItemGuid = new("43826d1e-e718-42ee-bc55-a1e261c37bfe");

    /// <summary>
    /// Normalizes Start Menu drops:
    /// 1) Known Folder GUID AUMIDs (e.g. "{7C5A40EF-...}\Steam\Steam.exe") -> real exe path via SHGetKnownFolderPath
    /// 2) Store / Squirrel AUMIDs (e.g. "com.squirrel.Discord.Discord") -> "shell:AppsFolder\..."
    /// </summary>
    public static string NormalizeTargetPath(string rawPath)
    {
        if (string.IsNullOrWhiteSpace(rawPath)) return rawPath;
        string trimmed = rawPath.Trim().Trim('"');

        if (trimmed.StartsWith("shell:", StringComparison.OrdinalIgnoreCase) ||
            trimmed.StartsWith("http://", StringComparison.OrdinalIgnoreCase) ||
            trimmed.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
            return trimmed;

        string expanded = Environment.ExpandEnvironmentVariables(trimmed);
        if (File.Exists(expanded) || Directory.Exists(expanded))
            return trimmed;

        // 1. Known Folder GUID prefix (e.g. "{7C5A40EF-A0FB-4BFC-874A-C0F2E0B9FA8E}\Steam\Steam.exe")
        if (trimmed.StartsWith('{'))
        {
            int closeBrace = trimmed.IndexOf('}');
            if (closeBrace > 1 && Guid.TryParse(trimmed[..(closeBrace + 1)], out Guid knownFolderId))
            {
                string? folderBase = TryGetKnownFolderPath(knownFolderId);
                if (!string.IsNullOrEmpty(folderBase))
                {
                    string rel = trimmed[(closeBrace + 1)..].TrimStart('\\', '/');
                    string candidate = string.IsNullOrEmpty(rel) ? folderBase : Path.Combine(folderBase, rel);
                    if (File.Exists(candidate) || Directory.Exists(candidate))
                    {
                        return candidate;
                    }
                }
            }

            // Fallback: let Windows Shell launch it directly via AppsFolder
            return $@"shell:AppsFolder\{trimmed}";
        }

        // 2. Any other Start Menu AUMID (e.g. "com.squirrel.Discord.Discord" or "App!Id")
        if (!trimmed.Contains(':'))
        {
            string appsFolderPath = $@"shell:AppsFolder\{trimmed}";
            if (TryGetShellDisplayName(appsFolderPath, out _) ||
                (!trimmed.Contains('\\') && !trimmed.Contains('/') && (trimmed.Contains('!') || trimmed.Split('.').Length >= 3)))
            {
                return appsFolderPath;
            }
        }

        return trimmed;
    }

    private static string? TryGetKnownFolderPath(Guid folderId)
    {
        IntPtr ptr = IntPtr.Zero;
        try
        {
            int hr = SHGetKnownFolderPath(folderId, 0, IntPtr.Zero, out ptr);
            if (hr == 0 && ptr != IntPtr.Zero)
            {
                return Marshal.PtrToStringUni(ptr);
            }
            return null;
        }
        finally
        {
            if (ptr != IntPtr.Zero)
            {
                Marshal.FreeCoTaskMem(ptr);
            }
        }
    }

    public static void Launch(string targetPath, string? arguments = null)
    {
        if (string.IsNullOrWhiteSpace(targetPath)) return;

        try
        {
            string normalized = NormalizeTargetPath(targetPath);
            string expanded = Environment.ExpandEnvironmentVariables(normalized).Trim('"');

            if (expanded.StartsWith("shell:", StringComparison.OrdinalIgnoreCase))
            {
                Process.Start(new ProcessStartInfo("explorer.exe", expanded)
                {
                    UseShellExecute = true
                });
                return;
            }

            var psi = new ProcessStartInfo
            {
                FileName = expanded,
                Arguments = arguments ?? string.Empty,
                UseShellExecute = true
            };

            if (File.Exists(expanded))
            {
                string? dir = Path.GetDirectoryName(expanded);
                if (!string.IsNullOrEmpty(dir) && Directory.Exists(dir))
                {
                    psi.WorkingDirectory = dir;
                }
            }

            Process.Start(psi);
        }
        catch (Exception ex)
        {
            WinFolders.Windows.ToastNotificationWindow.ShowToast($"Не удалось запустить: {ex.Message}", 3200);
        }
    }

    public static string GetFriendlyName(string path)
    {
        if (string.IsNullOrWhiteSpace(path)) return "Приложение";
        string normalized = NormalizeTargetPath(path);

        if (normalized.StartsWith("shell:", StringComparison.OrdinalIgnoreCase))
        {
            if (TryGetShellDisplayName(normalized, out string displayName) && !string.IsNullOrWhiteSpace(displayName))
            {
                return displayName;
            }
            string fallback = normalized[@"shell:AppsFolder\".Length..];
            int excl = fallback.IndexOf('!');
            return excl > 0 ? fallback[..excl] : fallback;
        }

        if (normalized.StartsWith("http://", StringComparison.OrdinalIgnoreCase) ||
            normalized.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
        {
            if (Uri.TryCreate(normalized, UriKind.Absolute, out var uri))
            {
                string host = uri.Host;
                if (host.StartsWith("www.", StringComparison.OrdinalIgnoreCase)) host = host[4..];
                return string.IsNullOrWhiteSpace(host) ? normalized : host;
            }
        }

        string trimmed = normalized.TrimEnd('\\', '/');

        if (Directory.Exists(trimmed))
        {
            string dirName = Path.GetFileName(trimmed);
            return string.IsNullOrWhiteSpace(dirName) ? trimmed : dirName;
        }

        string fileName = Path.GetFileNameWithoutExtension(trimmed);
        return string.IsNullOrWhiteSpace(fileName) ? trimmed : fileName;
    }

    private static bool TryGetShellDisplayName(string shellPath, out string name)
    {
        name = string.Empty;
        try
        {
            int hr = SHCreateItemFromParsingName(shellPath, IntPtr.Zero, ShellItemGuid, out var item);
            if (hr != 0 || item == null) return false;

            try
            {
                int hrName = item.GetDisplayName(SIGDN.SIGDN_NORMALDISPLAY, out string display);
                if (hrName == 0 && !string.IsNullOrWhiteSpace(display))
                {
                    name = display;
                    return true;
                }
                return false;
            }
            finally
            {
                Marshal.ReleaseComObject(item);
            }
        }
        catch
        {
            return false;
        }
    }
}
