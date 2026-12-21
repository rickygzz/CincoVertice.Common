using System.Runtime.InteropServices;

namespace CincoVertice.Common.WinApi.Libs;

/// <summary>
///     The Windows shell: files' icons and type names, copying, moving and deleting as Explorer does (with its progress
///     and the Recycle Bin), and the objects behind a file's context menu.
/// </summary>
public static partial class Shell32
{
    /// <summary>The IID of <see cref="IShellFolder" />.</summary>
    public static readonly Guid IID_IShellFolder = new("000214E6-0000-0000-C000-000000000046");

    /// <summary>The IID of <see cref="IContextMenu" />.</summary>
    public static readonly Guid IID_IContextMenu = new("000214E4-0000-0000-C000-000000000046");

    /// <summary>The IID of IDataObject, as GetUIObjectOf gives it for shell items.</summary>
    public static readonly Guid IID_IDataObject = new("0000010E-0000-0000-C000-000000000046");

    /// <summary>What <see cref="SHGetFileInfo" /> is asked for.</summary>
    [Flags]
    public enum FileInfoFlags : uint
    {
        SHGFI_ICON = 0x000000100,
        SHGFI_TYPENAME = 0x000000400,
        SHGFI_LARGEICON = 0x000000000,
        SHGFI_SMALLICON = 0x000000001,

        /// <summary>Doesn't open the file: the icon and type of any file of that extension, or of any folder.</summary>
        SHGFI_USEFILEATTRIBUTES = 0x000000010,
    }

    /// <summary>The operation of <see cref="SHFILEOPSTRUCT" />.</summary>
    public enum FileOperation : uint
    {
        FO_MOVE = 0x0001,
        FO_COPY = 0x0002,
        FO_DELETE = 0x0003,
        FO_RENAME = 0x0004,
    }

    /// <summary>How <see cref="SHFileOperation" /> works.</summary>
    [Flags]
    public enum FileOperationFlags : ushort
    {
        /// <summary>pTo names a folder for each file, not one folder for all.</summary>
        FOF_MULTIDESTFILES = 0x0001,

        /// <summary>A file copied where its name is taken gets a new one ("a - Copy.txt").</summary>
        FOF_RENAMEONCOLLISION = 0x0008,
        FOF_NOCONFIRMATION = 0x0010,

        /// <summary>Deleting sends to the Recycle Bin.</summary>
        FOF_ALLOWUNDO = 0x0040,
        FOF_NOCONFIRMMKDIR = 0x0200,
    }

    /// <summary>What <see cref="IContextMenu.QueryContextMenu" /> adds.</summary>
    [Flags]
    public enum ContextMenuFlags : uint
    {
        CMF_NORMAL = 0x00000000,

        /// <summary>As in Explorer's tree and lists: Open first, in bold.</summary>
        CMF_EXPLORE = 0x00000004,

        /// <summary>Rename is offered, for the caller to do (its verb is "rename").</summary>
        CMF_CANRENAME = 0x00000010,

        /// <summary>Shift held: the commands shown only then, as "Copy as path".</summary>
        CMF_EXTENDEDVERBS = 0x00000100,
    }

    /// <summary>What <see cref="CMINVOKECOMMANDINFOEX" /> holds.</summary>
    [Flags]
    public enum InvokeCommandFlags : uint
    {
        CMIC_MASK_UNICODE = 0x00004000,
        CMIC_MASK_PTINVOKE = 0x20000000,
        CMIC_MASK_SHIFT_DOWN = 0x10000000,
        CMIC_MASK_CONTROL_DOWN = 0x40000000,
    }

    /// <summary>GetCommandString's verb, in Unicode.</summary>
    public const uint GCS_VERBW = 0x00000004;

    /// <summary>A file's icon and type name.</summary>
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    public struct SHFILEINFO
    {
        /// <summary>Freed with <see cref="User32.DestroyIcon" />.</summary>
        public nint hIcon;
        public int iIcon;
        public uint dwAttributes;

        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)]
        public string szDisplayName;

        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 80)]
        public string szTypeName;
    }

    /// <summary>Copying, moving or deleting files, as <see cref="SHFileOperation" /> does it.</summary>
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    public struct SHFILEOPSTRUCT
    {
        public nint hwnd;
        public FileOperation wFunc;

        /// <summary>The files, each followed by a zero character, and one more at the end.</summary>
        [MarshalAs(UnmanagedType.LPWStr)]
        public string pFrom;

        /// <summary>The folder, followed by two zero characters; null to delete.</summary>
        [MarshalAs(UnmanagedType.LPWStr)]
        public string? pTo;
        public FileOperationFlags fFlags;

        [MarshalAs(UnmanagedType.Bool)]
        public bool fAnyOperationsAborted;
        public nint hNameMappings;

        [MarshalAs(UnmanagedType.LPWStr)]
        public string? lpszProgressTitle;
    }

    /// <summary>A context menu's command to run, for <see cref="IContextMenu.InvokeCommand" />.</summary>
    [StructLayout(LayoutKind.Sequential)]
    public struct CMINVOKECOMMANDINFOEX
    {
        public int cbSize;
        public InvokeCommandFlags fMask;
        public nint hwnd;

        /// <summary>The command's offset from the first id given to QueryContextMenu, as a pointer's value.</summary>
        public nint lpVerb;
        public nint lpParameters;
        public nint lpDirectory;
        public int nShow;
        public int dwHotKey;
        public nint hIcon;
        public nint lpTitle;
        public nint lpVerbW;
        public nint lpParametersW;
        public nint lpDirectoryW;
        public nint lpTitleW;
        public int ptInvokeX;
        public int ptInvokeY;
    }

    /// <summary>A folder of the shell's, which makes its items' context menus.</summary>
    [ComImport]
    [Guid("000214E6-0000-0000-C000-000000000046")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    public interface IShellFolder
    {
        [PreserveSig]
        int ParseDisplayName(nint hwnd, nint pbc, [MarshalAs(UnmanagedType.LPWStr)] string pszDisplayName,
            out uint pchEaten, out nint ppidl, ref uint pdwAttributes);

        [PreserveSig]
        int EnumObjects(nint hwnd, int grfFlags, out nint ppenumIDList);

        [PreserveSig]
        int BindToObject(nint pidl, nint pbc, ref Guid riid, out nint ppv);

        [PreserveSig]
        int BindToStorage(nint pidl, nint pbc, ref Guid riid, out nint ppv);

        [PreserveSig]
        int CompareIDs(nint lParam, nint pidl1, nint pidl2);

        [PreserveSig]
        int CreateViewObject(nint hwndOwner, ref Guid riid, out nint ppv);

        [PreserveSig]
        int GetAttributesOf(uint cidl, [MarshalAs(UnmanagedType.LPArray)] nint[] apidl, ref uint rgfInOut);

        /// <summary>
        ///     An object about some of its items, as their context menu (<see cref="IID_IContextMenu" />).
        /// </summary>
        /// <param name="apidl">The items, relative to this folder (the last part of each one's id).</param>
        [PreserveSig]
        int GetUIObjectOf(nint hwndOwner, uint cidl, [MarshalAs(UnmanagedType.LPArray)] nint[] apidl,
            ref Guid riid, nint rgfReserved, out nint ppv);

        [PreserveSig]
        int GetDisplayNameOf(nint pidl, uint uFlags, nint pName);

        [PreserveSig]
        int SetNameOf(nint hwnd, nint pidl, [MarshalAs(UnmanagedType.LPWStr)] string pszName, uint uFlags,
            out nint ppidlOut);
    }

    /// <summary>A context menu of shell items: its commands are added to a menu, then the one chosen is run.</summary>
    [ComImport]
    [Guid("000214E4-0000-0000-C000-000000000046")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    public interface IContextMenu
    {
        /// <returns>An HRESULT whose code is the number of ids used.</returns>
        [PreserveSig]
        int QueryContextMenu(nint hmenu, uint indexMenu, uint idCmdFirst, uint idCmdLast, ContextMenuFlags uFlags);

        [PreserveSig]
        int InvokeCommand(ref CMINVOKECOMMANDINFOEX pici);

        /// <param name="idCmd">The command's offset from the first id.</param>
        /// <param name="pszName">A buffer of <paramref name="cchMax" /> characters.</param>
        [PreserveSig]
        int GetCommandString(nuint idCmd, uint uType, nint pReserved, nint pszName, uint cchMax);
    }

    /// <summary>
    ///     How a program's shell extension (as 7-Zip's context menu) is told which items it's for, once made from its
    ///     CLSID: Windows Explorer calls it before <see cref="IContextMenu.QueryContextMenu" />.
    /// </summary>
    [ComImport]
    [Guid("000214E8-0000-0000-C000-000000000046")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    public interface IShellExtInit
    {
        /// <param name="pidlFolder">The folder that holds the items, or 0.</param>
        /// <param name="pdtobj">An IDataObject of the items (<see cref="IID_IDataObject" />).</param>
        /// <param name="hkeyProgID">The items' type's registry key, or 0.</param>
        [PreserveSig]
        int Initialize(nint pidlFolder, nint pdtobj, nint hkeyProgID);
    }

    /// <summary>A context menu that draws its own items (Send to, Open with): it's given the menu's messages.</summary>
    [ComImport]
    [Guid("000214F4-0000-0000-C000-000000000046")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    public interface IContextMenu2
    {
        [PreserveSig]
        int QueryContextMenu(nint hmenu, uint indexMenu, uint idCmdFirst, uint idCmdLast, ContextMenuFlags uFlags);

        [PreserveSig]
        int InvokeCommand(ref CMINVOKECOMMANDINFOEX pici);

        [PreserveSig]
        int GetCommandString(nuint idCmd, uint uType, nint pReserved, nint pszName, uint cchMax);

        [PreserveSig]
        int HandleMenuMsg(uint uMsg, nint wParam, nint lParam);
    }

    /// <summary><see cref="IContextMenu2" /> with an answer to the messages, as WM_MENUCHAR needs.</summary>
    [ComImport]
    [Guid("BCFCE0A0-EC17-11D0-8D10-00A0C90F2719")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    public interface IContextMenu3
    {
        [PreserveSig]
        int QueryContextMenu(nint hmenu, uint indexMenu, uint idCmdFirst, uint idCmdLast, ContextMenuFlags uFlags);

        [PreserveSig]
        int InvokeCommand(ref CMINVOKECOMMANDINFOEX pici);

        [PreserveSig]
        int GetCommandString(nuint idCmd, uint uType, nint pReserved, nint pszName, uint cchMax);

        [PreserveSig]
        int HandleMenuMsg(uint uMsg, nint wParam, nint lParam);

        [PreserveSig]
        int HandleMenuMsg2(uint uMsg, nint wParam, nint lParam, out nint plResult);
    }

    /// <summary>A file's or folder's icon and type name.</summary>
    /// <param name="dwFileAttributes">With SHGFI_USEFILEATTRIBUTES: 0x10 for a folder, 0x80 for a file.</param>
    /// <returns>Nonzero when it worked.</returns>
    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    public static extern nint SHGetFileInfo(
        string pszPath, uint dwFileAttributes, ref SHFILEINFO psfi, uint cbFileInfo, FileInfoFlags uFlags);

    /// <summary>Copies, moves or deletes files, with Windows' progress and questions.</summary>
    /// <returns>
    ///     0 when it worked, even when the user cancelled (<see cref="SHFILEOPSTRUCT.fAnyOperationsAborted" />).
    /// </returns>
    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    public static extern int SHFileOperation(ref SHFILEOPSTRUCT lpFileOp);

    /// <summary>A path's item id (PIDL), freed with <see cref="ILFree" />.</summary>
    [LibraryImport("shell32.dll", StringMarshalling = StringMarshalling.Utf16)]
    public static partial int SHParseDisplayName(
        string pszName, nint pbc, out nint ppidl, uint sfgaoIn, out uint psfgaoOut);

    /// <summary>The folder holding an item, as an <see cref="IShellFolder" />, and the item's last part.</summary>
    /// <param name="ppidlLast">Points into <paramref name="pidl" />: not freed on its own.</param>
    [LibraryImport("shell32.dll")]
    public static partial int SHBindToParent(nint pidl, ref Guid riid, out nint ppv, out nint ppidlLast);

    /// <summary>The last part of an item id, inside it.</summary>
    [LibraryImport("shell32.dll")]
    public static partial nint ILFindLastID(nint pidl);

    [LibraryImport("shell32.dll")]
    public static partial void ILFree(nint pidl);
}
