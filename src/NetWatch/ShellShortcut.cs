using System.Runtime.InteropServices;
using System.Text;

namespace NetWatch;

internal static class AppIdentity
{
    public const string AppUserModelId = "NetWatch.Monitor";

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    private static extern int SetCurrentProcessExplicitAppUserModelID(string appId);

    public static void Initialize()
    {
        try
        {
            SetCurrentProcessExplicitAppUserModelID(AppUserModelId);
        }
        catch
        {
            // Older shells do not support an explicit app ID.
        }

        EnsureShortcuts();
    }

    /// <summary>
    /// Keeps the Start menu shortcut (and any existing desktop shortcut) pointing at
    /// the current executable with an explicit icon and AppUserModelID. This keeps
    /// the taskbar button and shortcut showing the NetWatch logo instead of a blank
    /// white document icon.
    /// </summary>
    public static void EnsureShortcuts()
    {
        try
        {
            var exe = StartupRegistration.ExecutablePath;
            if (string.IsNullOrWhiteSpace(exe) ||
                string.Equals(Path.GetFileName(exe), "dotnet.exe", StringComparison.OrdinalIgnoreCase))
            {
                return;
            }

            var programs = Environment.GetFolderPath(Environment.SpecialFolder.Programs);
            if (!string.IsNullOrWhiteSpace(programs))
            {
                var shortcut = Path.Combine(programs, "NetWatch.lnk");
                ShellShortcut.CreateOrUpdate(shortcut, exe, AppUserModelId, exe, 0, "NetWatch network monitor");
            }

            var desktop = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
            if (!string.IsNullOrWhiteSpace(desktop))
            {
                var shortcut = Path.Combine(desktop, "NetWatch.lnk");
                if (File.Exists(shortcut) &&
                    string.Equals(ShellShortcut.GetTarget(shortcut), exe, StringComparison.OrdinalIgnoreCase))
                {
                    ShellShortcut.CreateOrUpdate(shortcut, exe, AppUserModelId, exe, 0, "NetWatch network monitor");
                }
            }

            ShellShortcut.NotifyShellChanged();
        }
        catch
        {
            // Shortcut creation is best-effort; monitoring must continue.
        }
    }
}

internal static class ShellShortcut
{
    private static readonly PropertyKey AppUserModelIdKey =
        new(new Guid("9F4C2855-9F79-4B39-A8D0-E1D42DE1D5F3"), 5);

    [DllImport("shell32.dll")]
    private static extern void SHChangeNotify(uint wEventId, uint uFlags, IntPtr dwItem1, IntPtr dwItem2);

    /// <summary>Ask Explorer to drop cached shortcut/icon data.</summary>
    public static void NotifyShellChanged() =>
        SHChangeNotify(0x08000000, 0x0000, IntPtr.Zero, IntPtr.Zero);

    public static string GetTarget(string shortcutPath)
    {
        object linkObject = new ShellLink();
        try
        {
            ((IPersistFile)linkObject).Load(shortcutPath, 0);
            var path = new StringBuilder(1024);
            ((IShellLinkW)linkObject).GetPath(path, path.Capacity, IntPtr.Zero, 0);
            return path.ToString();
        }
        finally
        {
            Marshal.ReleaseComObject(linkObject);
        }
    }

    public static void CreateOrUpdate(
        string shortcutPath,
        string targetPath,
        string appUserModelId,
        string iconPath,
        int iconIndex,
        string description)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(shortcutPath)!);

        object linkObject = new ShellLink();
        try
        {
            var link = (IShellLinkW)linkObject;
            link.SetPath(targetPath);
            link.SetWorkingDirectory(Path.GetDirectoryName(targetPath)!);
            link.SetIconLocation(iconPath, iconIndex);
            link.SetDescription(description);

            var store = (IPropertyStore)linkObject;
            var key = AppUserModelIdKey;
            var value = new PropVariant
            {
                vt = 31, // VT_LPWSTR
                pointerValue = Marshal.StringToCoTaskMemUni(appUserModelId),
            };

            try
            {
                store.SetValue(ref key, ref value);
                store.Commit();
            }
            finally
            {
                Marshal.FreeCoTaskMem(value.pointerValue);
            }

            ((IPersistFile)linkObject).Save(shortcutPath, true);
        }
        finally
        {
            Marshal.ReleaseComObject(linkObject);
        }
    }

    [ComImport]
    [Guid("00021401-0000-0000-C000-000000000046")]
    private class ShellLink
    {
    }

    [ComImport]
    [Guid("000214F9-0000-0000-C000-000000000046")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IShellLinkW
    {
        void GetPath([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder pszFile, int cch, IntPtr pfd, uint fFlags);
        void GetIDList(out IntPtr ppidl);
        void SetIDList(IntPtr pidl);
        void GetDescription([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder pszName, int cch);
        void SetDescription([MarshalAs(UnmanagedType.LPWStr)] string pszName);
        void GetWorkingDirectory([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder pszDir, int cch);
        void SetWorkingDirectory([MarshalAs(UnmanagedType.LPWStr)] string pszDir);
        void GetArguments([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder pszArgs, int cch);
        void SetArguments([MarshalAs(UnmanagedType.LPWStr)] string pszArgs);
        void GetHotkey(out short pwHotkey);
        void SetHotkey(short wHotkey);
        void GetShowCmd(out int piShowCmd);
        void SetShowCmd(int iShowCmd);
        void GetIconLocation([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder pszIconPath, int cch, out int piIcon);
        void SetIconLocation([MarshalAs(UnmanagedType.LPWStr)] string pszIconPath, int iIcon);
        void SetRelativePath([MarshalAs(UnmanagedType.LPWStr)] string pszPathRel, uint dwReserved);
        void Resolve(IntPtr hwnd, uint fFlags);
        void SetPath([MarshalAs(UnmanagedType.LPWStr)] string pszFile);
    }

    [ComImport]
    [Guid("886D8EEB-8CF2-4446-8D02-CDBA1DBDCF99")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IPropertyStore
    {
        void GetCount(out uint cProps);
        void GetAt(uint iProp, out PropertyKey pkey);
        void GetValue(ref PropertyKey key, out PropVariant pv);
        void SetValue(ref PropertyKey key, ref PropVariant pv);
        void Commit();
    }

    [ComImport]
    [Guid("0000010b-0000-0000-C000-000000000046")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IPersistFile
    {
        void GetClassID(out Guid pClassID);
        [PreserveSig] int IsDirty();
        void Load([MarshalAs(UnmanagedType.LPWStr)] string pszFileName, uint dwMode);
        void Save([MarshalAs(UnmanagedType.LPWStr)] string pszFileName, [MarshalAs(UnmanagedType.Bool)] bool fRemember);
        void SaveCompleted([MarshalAs(UnmanagedType.LPWStr)] string pszFileName);
        void GetCurFile([MarshalAs(UnmanagedType.LPWStr)] out string ppszFileName);
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct PropertyKey(Guid formatId, int propertyId)
    {
        public Guid FormatId = formatId;
        public int PropertyId = propertyId;
    }

    [StructLayout(LayoutKind.Explicit, Size = 24)]
    private struct PropVariant
    {
        [FieldOffset(0)] public ushort vt;
        [FieldOffset(8)] public IntPtr pointerValue;
    }
}
