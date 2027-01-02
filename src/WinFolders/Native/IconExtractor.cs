using System.Collections.Concurrent;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Xml.Linq;

namespace WinFolders.Native;

/// <summary>
/// Extracts crisp high-resolution Windows icons (up to 256x256) for .exe, .lnk, .url,
/// directories, files, and Start Menu / MSIX Store apps (preferring clean unplated PNGs
/// over square Start Tile plates).
/// </summary>
public static class IconExtractor
{
    private static readonly ConcurrentDictionary<string, ImageSource?> Cache = new(StringComparer.OrdinalIgnoreCase);

    [Flags]
    private enum SIIGBF
    {
        SIIGBF_RESIZETOFIT = 0x00,
        SIIGBF_BIGGERSIZEOK = 0x01,
        SIIGBF_MEMORYONLY = 0x02,
        SIIGBF_ICONONLY = 0x04,
        SIIGBF_THUMBNAILONLY = 0x08,
        SIIGBF_INCACHEONLY = 0x10
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct SIZE
    {
        public int cx;
        public int cy;
    }

    [ComImport]
    [Guid("bcc18b79-ba16-442f-80c4-8a59c30c463b")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IShellItemImageFactory
    {
        [PreserveSig]
        int GetImage(SIZE size, SIIGBF flags, out IntPtr phbm);
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode, PreserveSig = true)]
    private static extern int SHCreateItemFromParsingName(
        [MarshalAs(UnmanagedType.LPWStr)] string pszPath,
        IntPtr pbc,
        [MarshalAs(UnmanagedType.LPStruct)] Guid riid,
        [MarshalAs(UnmanagedType.Interface)] out IShellItemImageFactory? ppv);

    [DllImport("gdi32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool DeleteObject(IntPtr hObject);

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct SHFILEINFO
    {
        public IntPtr hIcon;
        public int iIcon;
        public uint dwAttributes;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)]
        public string szDisplayName;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 80)]
        public string szTypeName;
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr SHGetFileInfo(
        string pszPath,
        uint dwFileAttributes,
        out SHFILEINFO psfi,
        uint cbFileInfo,
        uint uFlags);

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool DestroyIcon(IntPtr hIcon);

    // MSIX / Store package resolution APIs (built into Windows 8/10/11 kernel32.dll)
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetPackagesByPackageFamily(
        string packageFamilyName,
        ref uint count,
        IntPtr[]? packageFullNames,
        ref uint bufferLength,
        char[]? buffer);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetPackagePathByFullName(
        string packageFullName,
        ref uint pathLength,
        StringBuilder? path);

    private const int ERROR_INSUFFICIENT_BUFFER = 122;
    private const uint SHGFI_ICON = 0x000000100;
    private const uint SHGFI_LARGEICON = 0x000000000;
    private const uint SHGFI_USEFILEATTRIBUTES = 0x000000010;
    private const uint FILE_ATTRIBUTE_NORMAL = 0x00000080;

    private static readonly Guid ShellItemImageFactoryGuid = new("bcc18b79-ba16-442f-80c4-8a59c30c463b");

    public static void ClearCache() => Cache.Clear();

    public static void InvalidatePath(string? path)
    {
        if (string.IsNullOrWhiteSpace(path)) return;
        string prefix = path + "|";
        string builtInPrefix = BuiltInIcons.IsBuiltIn(path) ? $"builtin:{BuiltInIcons.GetId(path)}|" : prefix;
        foreach (string key in Cache.Keys)
        {
            if (key.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) ||
                key.StartsWith(builtInPrefix, StringComparison.OrdinalIgnoreCase))
            {
                Cache.TryRemove(key, out _);
            }
        }
    }

    public static ImageSource? GetIcon(
        string targetPath,
        string? customIconPath = null,
        int size = 128,
        bool monochrome = false,
        System.Windows.Media.Color? monochromeTint = null,
        System.Windows.Media.Color? monochromeShadow = null,
        bool harmonizeColors = false)
    {
        string lookup = !string.IsNullOrWhiteSpace(customIconPath) ? customIconPath : targetPath;
        if (string.IsNullOrWhiteSpace(lookup)) return null;

        var tint = monochromeTint ?? System.Windows.Media.Color.FromRgb(236, 238, 242);
        var shadow = monochromeShadow ?? System.Windows.Media.Color.FromRgb(26, 28, 34);

        if (BuiltInIcons.IsBuiltIn(lookup))
        {
            string builtInId = BuiltInIcons.GetId(lookup);
            string builtInKey = $"builtin:{builtInId}|{size}|{tint.R:X2}{tint.G:X2}{tint.B:X2}";
            return Cache.GetOrAdd(builtInKey, _ => BuiltInIcons.Render(builtInId, size, tint));
        }

        // In Monochrome / Material You mode, map standard non-executable file types
        // (.txt, .pdf, .zip, images, audio, video, code, folders, web links) to crisp
        // Material Symbols Rounded vector glyphs (unless the user chose a custom icon).
        if (monochrome && string.IsNullOrWhiteSpace(customIconPath))
        {
            string? m3Id = BuiltInIcons.ResolveMaterialSymbolForTarget(targetPath);
            if (!string.IsNullOrEmpty(m3Id))
            {
                string m3Key = $"builtin:{m3Id}|{size}|{tint.R:X2}{tint.G:X2}{tint.B:X2}";
                return Cache.GetOrAdd(m3Key, _ => BuiltInIcons.Render(m3Id, size, tint));
            }
        }

        string key = monochrome
            ? (harmonizeColors
                ? $"{lookup}|{size}|m3harm|{tint.R:X2}{tint.G:X2}{tint.B:X2}"
                : $"{lookup}|{size}|mono|{tint.R:X2}{tint.G:X2}{tint.B:X2}|{shadow.R:X2}{shadow.G:X2}{shadow.B:X2}")
            : $"{lookup}|{size}";

        return Cache.GetOrAdd(key, _ =>
        {
            var baseImg = ExtractCore(lookup, size);
            if (baseImg != null && monochrome)
            {
                return harmonizeColors
                    ? BuiltInIcons.HarmonizeToMaterialYou(baseImg, tint)
                    : BuiltInIcons.ToMonochrome(baseImg, tint, shadow);
            }
            return baseImg;
        });
    }

    private static ImageSource? ExtractCore(string path, int size)
    {
        try
        {
            string normalized = AppLauncher.NormalizeTargetPath(path);
            string expanded = Environment.ExpandEnvironmentVariables(normalized).Trim('"');

            // 1. Direct PNG/JPG/BMP/ICO image files (always decode largest frame, e.g. 256x256 PNG-in-ICO!)
            if (File.Exists(expanded))
            {
                string ext = Path.GetExtension(expanded).ToLowerInvariant();
                if (ext is ".png" or ".jpg" or ".jpeg" or ".webp" or ".bmp")
                {
                    return LoadImageFile(expanded, size);
                }
                if (ext == ".ico")
                {
                    ImageSource? icoImg = LoadLargestIcoFrame(expanded);
                    if (icoImg != null) return icoImg;
                }
            }

            // 1b. Windows .url Internet shortcuts (Steam games like Frostpunk, PUKEY GODDESS, etc.):
            //     Read IconFile=... directly to grab the crisp native 256x256 ICO frame instead of blurry Shell thumbs!
            if (File.Exists(expanded) && Path.GetExtension(expanded).Equals(".url", StringComparison.OrdinalIgnoreCase))
            {
                string? urlIconFile = TryReadUrlShortcutIconFile(expanded);
                if (!string.IsNullOrEmpty(urlIconFile) && File.Exists(urlIconFile))
                {
                    if (Path.GetExtension(urlIconFile).Equals(".ico", StringComparison.OrdinalIgnoreCase))
                    {
                        ImageSource? icoImg = LoadLargestIcoFrame(urlIconFile);
                        if (icoImg != null) return icoImg;
                    }
                }
            }

            // 2. MSIX / Store Apps (shell:AppsFolder\<PackageFamilyName>!<AppId>):
            //    Extract clean transparent unplated PNG from package Assets instead of the colored Start Tile plate!
            if (expanded.StartsWith(@"shell:AppsFolder\", StringComparison.OrdinalIgnoreCase))
            {
                string aumid = expanded[@"shell:AppsFolder\".Length..];
                if (aumid.Contains('!'))
                {
                    ImageSource? msixIcon = TryExtractMsixUnplatedIcon(aumid, size);
                    if (msixIcon != null) return msixIcon;
                }
            }

            // 3. High-resolution IShellItemImageFactory (works for .exe, .lnk, folders, Squirrel/desktop AppsFolder items)
            ImageSource? shellImg = ExtractViaShellItemImageFactory(expanded, size);
            if (shellImg != null) return shellImg;

            // 4. Fallback to SHGetFileInfo
            return ExtractViaSHGetFileInfo(expanded);
        }
        catch
        {
            return null;
        }
    }

    private static string? TryReadUrlShortcutIconFile(string urlFilePath)
    {
        try
        {
            foreach (string line in File.ReadLines(urlFilePath))
            {
                if (line.StartsWith("IconFile=", StringComparison.OrdinalIgnoreCase))
                {
                    string val = line["IconFile=".Length..].Trim().Trim('"');
                    return Environment.ExpandEnvironmentVariables(val);
                }
            }
        }
        catch { }
        return null;
    }

    private static ImageSource? LoadLargestIcoFrame(string icoPath)
    {
        try
        {
            byte[] bytes = File.ReadAllBytes(icoPath);
            using var ms = new MemoryStream(bytes);
            var decoder = new IconBitmapDecoder(ms, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad);
            BitmapFrame? best = decoder.Frames
                .OrderByDescending(f => f.PixelWidth * f.PixelHeight)
                .ThenByDescending(f => f.Format.BitsPerPixel)
                .FirstOrDefault();
            if (best == null) return null;

            // Smoothly normalize huge 512px+ ICO frames down to crisp 256px using Fant/HighQuality resampling
            // so WPF never hits shimmering/aliasing when displaying on 56-90 DIP desktop tiles.
            if (best.PixelWidth > 256 || best.PixelHeight > 256)
            {
                double scale = 256.0 / Math.Max(best.PixelWidth, best.PixelHeight);
                var dv = new DrawingVisual();
                RenderOptions.SetBitmapScalingMode(dv, BitmapScalingMode.HighQuality);
                using (var dc = dv.RenderOpen())
                {
                    dc.DrawImage(best, new Rect(0, 0, Math.Round(best.PixelWidth * scale), Math.Round(best.PixelHeight * scale)));
                }
                var rtb = new RenderTargetBitmap(
                    Math.Max(1, (int)Math.Round(best.PixelWidth * scale)),
                    Math.Max(1, (int)Math.Round(best.PixelHeight * scale)),
                    96, 96, PixelFormats.Pbgra32);
                rtb.Render(dv);
                rtb.Freeze();
                return rtb;
            }

            var wb = new WriteableBitmap(best);
            wb.Freeze();
            return wb;
        }
        catch
        {
            return null;
        }
    }

    private static ImageSource? LoadImageFile(string filePath, int size)
    {
        byte[] bytes = File.ReadAllBytes(filePath);
        using var ms = new MemoryStream(bytes);
        var bmp = new BitmapImage();
        bmp.BeginInit();
        bmp.CacheOption = BitmapCacheOption.OnLoad;
        bmp.DecodePixelWidth = size;
        bmp.StreamSource = ms;
        bmp.EndInit();
        bmp.Freeze();
        return bmp;
    }

    private static ImageSource? TryExtractMsixUnplatedIcon(string aumid, int size)
    {
        try
        {
            int bang = aumid.IndexOf('!');
            if (bang <= 0) return null;

            string familyName = aumid[..bang];
            string appId = aumid[(bang + 1)..];

            string? installDir = ResolvePackageInstallPath(familyName);
            if (string.IsNullOrEmpty(installDir) || !Directory.Exists(installDir))
                return null;

            string manifestPath = Path.Combine(installDir, "AppxManifest.xml");
            if (!File.Exists(manifestPath))
                return null;

            var doc = XDocument.Load(manifestPath);
            var appEl = doc.Descendants()
                .FirstOrDefault(e => e.Name.LocalName == "Application" &&
                                     string.Equals(e.Attribute("Id")?.Value, appId, StringComparison.OrdinalIgnoreCase))
                ?? doc.Descendants().FirstOrDefault(e => e.Name.LocalName == "Application");

            var visualEl = appEl?.Descendants().FirstOrDefault(e => e.Name.LocalName == "VisualElements");
            if (visualEl == null) return null;

            // Prefer Square44x44Logo (this is where Windows apps ship clean unplated transparent PNGs!)
            string?[] logoCandidates =
            [
                visualEl.Attribute("Square44x44Logo")?.Value,
                visualEl.Attribute("Square150x150Logo")?.Value,
                visualEl.Attribute("Logo")?.Value
            ];

            foreach (string? relLogo in logoCandidates)
            {
                if (string.IsNullOrWhiteSpace(relLogo)) continue;
                string? bestFile = FindBestUnplatedAsset(installDir, relLogo);
                if (bestFile != null)
                {
                    return LoadImageFile(bestFile, size);
                }
            }

            return null;
        }
        catch
        {
            return null;
        }
    }

    private static string? ResolvePackageInstallPath(string packageFamilyName)
    {
        uint count = 0;
        uint bufferLen = 0;
        int res = GetPackagesByPackageFamily(packageFamilyName, ref count, null, ref bufferLen, null);
        if (res != ERROR_INSUFFICIENT_BUFFER || count == 0 || bufferLen == 0)
            return null;

        var fullNamePtrs = new IntPtr[count];
        var buffer = new char[bufferLen];
        res = GetPackagesByPackageFamily(packageFamilyName, ref count, fullNamePtrs, ref bufferLen, buffer);
        if (res != 0 || count == 0 || fullNamePtrs[0] == IntPtr.Zero)
            return null;

        string? fullName = Marshal.PtrToStringUni(fullNamePtrs[0]);
        if (string.IsNullOrWhiteSpace(fullName))
            return null;

        uint pathLen = 0;
        res = GetPackagePathByFullName(fullName, ref pathLen, null);
        if (res != ERROR_INSUFFICIENT_BUFFER || pathLen == 0)
            return null;

        var sb = new StringBuilder((int)pathLen);
        res = GetPackagePathByFullName(fullName, ref pathLen, sb);
        return res == 0 ? sb.ToString() : null;
    }

    private static string? FindBestUnplatedAsset(string installDir, string relativeLogoPath)
    {
        string normalizedRel = relativeLogoPath.Replace('/', '\\').TrimStart('\\');
        string fullBase = Path.Combine(installDir, normalizedRel);
        string? dir = Path.GetDirectoryName(fullBase);
        if (string.IsNullOrEmpty(dir) || !Directory.Exists(dir))
            return null;

        string stem = Path.GetFileNameWithoutExtension(fullBase);
        string ext = Path.GetExtension(fullBase);
        if (string.IsNullOrEmpty(ext)) ext = ".png";

        var matches = Directory.EnumerateFiles(dir, $"{stem}*{ext}", SearchOption.TopDirectoryOnly).ToList();
        if (matches.Count == 0 && File.Exists(fullBase))
        {
            return fullBase;
        }
        if (matches.Count == 0) return null;

        // Score candidates: strongly prefer unplated (not lightunplated / contrast), then highest resolution
        static int ScoreAsset(string filePath)
        {
            string name = Path.GetFileNameWithoutExtension(filePath).ToLowerInvariant();
            if (name.Contains("contrast-white") || name.Contains("contrast-black")) return -1000;

            int score = 0;
            bool isLightUnplated = name.Contains("lightunplated");
            bool isUnplated = name.Contains("altform-unplated") || (name.Contains("unplated") && !isLightUnplated);

            if (isUnplated) score += 10000;
            else if (isLightUnplated) score += 2000;

            if (name.Contains("targetsize-256")) score += 500;
            else if (name.Contains("targetsize-96")) score += 420;
            else if (name.Contains("targetsize-64")) score += 380;
            else if (name.Contains("targetsize-48")) score += 340;
            else if (name.Contains("scale-400")) score += 450;
            else if (name.Contains("scale-200")) score += 360;
            else if (name.Contains("scale-150")) score += 300;
            else if (name.Contains("scale-125")) score += 250;
            else if (name.Contains("scale-100")) score += 200;

            // Tie-breaker: larger file size usually means higher resolution
            try { score += (int)Math.Min(150, new FileInfo(filePath).Length / 512); } catch { }
            return score;
        }

        return matches.OrderByDescending(ScoreAsset).FirstOrDefault();
    }

    private static ImageSource? ExtractViaShellItemImageFactory(string path, int size)
    {
        int hr = SHCreateItemFromParsingName(path, IntPtr.Zero, ShellItemImageFactoryGuid, out var factory);
        if (hr != 0 || factory == null) return null;

        try
        {
            var sz = new SIZE { cx = size, cy = size };
            int hrImg = factory.GetImage(sz, SIIGBF.SIIGBF_ICONONLY | SIIGBF.SIIGBF_BIGGERSIZEOK, out IntPtr hBitmap);
            if (hrImg != 0 || hBitmap == IntPtr.Zero)
            {
                hrImg = factory.GetImage(sz, SIIGBF.SIIGBF_RESIZETOFIT, out hBitmap);
            }

            if (hrImg != 0 || hBitmap == IntPtr.Zero) return null;

            try
            {
                BitmapSource source = Imaging.CreateBitmapSourceFromHBitmap(
                    hBitmap,
                    IntPtr.Zero,
                    Int32Rect.Empty,
                    BitmapSizeOptions.FromEmptyOptions());
                source.Freeze();
                return BuiltInIcons.TrimLegacyShellFrame(source);
            }
            finally
            {
                DeleteObject(hBitmap);
            }
        }
        finally
        {
            Marshal.ReleaseComObject(factory);
        }
    }

    private static ImageSource? ExtractViaSHGetFileInfo(string path)
    {
        uint flags = SHGFI_ICON | SHGFI_LARGEICON;
        if (!File.Exists(path) && !Directory.Exists(path))
        {
            flags |= SHGFI_USEFILEATTRIBUTES;
        }

        SHGetFileInfo(path, FILE_ATTRIBUTE_NORMAL, out var shfi, (uint)Marshal.SizeOf<SHFILEINFO>(), flags);
        if (shfi.hIcon == IntPtr.Zero) return null;

        try
        {
            var source = Imaging.CreateBitmapSourceFromHIcon(
                shfi.hIcon,
                Int32Rect.Empty,
                BitmapSizeOptions.FromEmptyOptions());
            source.Freeze();
            return source;
        }
        finally
        {
            DestroyIcon(shfi.hIcon);
        }
    }
}
