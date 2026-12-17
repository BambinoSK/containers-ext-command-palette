using System;
using System.IO;
using System.Runtime.ExceptionServices;
using System.Runtime.InteropServices;
using System.Threading;

namespace ContainersExtension.Helpers;

/// <summary>
/// The Windows folder picker (IFileOpenDialog), called through its vtable so it works with AOT.
/// Extensions run out of process and get no Command Palette window to own a WinRT picker.
/// </summary>
internal static unsafe partial class FolderDialog
{
    private const uint ClsctxInprocServer = 0x1;
    private const uint FosPickFolders = 0x20;
    private const uint FosForceFileSystem = 0x40;
    private const uint FosPathMustExist = 0x800;
    private const uint SigdnFileSysPath = 0x80058000;
    private const int ErrorCancelled = unchecked((int)0x800704C7);

    // IUnknown 0-2, IModalWindow.Show 3, then IFileDialog in declaration order.
    private const int SlotRelease = 2;
    private const int SlotShow = 3;
    private const int SlotSetOptions = 9;
    private const int SlotGetOptions = 10;
    private const int SlotSetFolder = 12;
    private const int SlotSetTitle = 17;
    private const int SlotGetResult = 20;
    private const int SlotGetDisplayName = 5;

    private static readonly Guid ClsidFileOpenDialog = new("DC1C5A9C-E88A-4DDE-A5A1-60F82A20AEF7");
    private static readonly Guid IidFileDialog = new("42F85136-DB7E-439C-85F1-E4075D135FC8");
    private static readonly Guid IidShellItem = new("43826D1E-E718-42EE-BC55-A1E261C37BFE");

    /// <summary>Returns the chosen folder, or null when the user cancels.</summary>
    public static string? Pick(string title, string? startFolder)
    {
        string? result = null;
        ExceptionDispatchInfo? error = null;
        var thread = new Thread(() =>
        {
            try
            {
                result = Show(title, startFolder);
            }
            catch (Exception ex)
            {
                error = ExceptionDispatchInfo.Capture(ex);
            }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();
        error?.Throw();
        return result;
    }

    private static string? Show(string title, string? startFolder)
    {
        Marshal.ThrowExceptionForHR(CoCreateInstance(in ClsidFileOpenDialog, 0, ClsctxInprocServer, in IidFileDialog, out var dialog));
        try
        {
            var vtable = *(void***)dialog;
            uint options;
            Marshal.ThrowExceptionForHR(((delegate* unmanaged<nint, uint*, int>)vtable[SlotGetOptions])(dialog, &options));
            Marshal.ThrowExceptionForHR(((delegate* unmanaged<nint, uint, int>)vtable[SlotSetOptions])(dialog, options | FosPickFolders | FosForceFileSystem | FosPathMustExist));
            fixed (char* titlePtr = title)
            {
                Marshal.ThrowExceptionForHR(((delegate* unmanaged<nint, char*, int>)vtable[SlotSetTitle])(dialog, titlePtr));
            }

            if (Directory.Exists(startFolder) && SHCreateItemFromParsingName(startFolder, 0, in IidShellItem, out var start) >= 0)
            {
                ((delegate* unmanaged<nint, nint, int>)vtable[SlotSetFolder])(dialog, start);
                Release(start);
            }

            var hr = ((delegate* unmanaged<nint, nint, int>)vtable[SlotShow])(dialog, 0);
            if (hr == ErrorCancelled)
            {
                return null;
            }

            Marshal.ThrowExceptionForHR(hr);
            nint item;
            Marshal.ThrowExceptionForHR(((delegate* unmanaged<nint, nint*, int>)vtable[SlotGetResult])(dialog, &item));
            try
            {
                char* path;
                var itemVtable = *(void***)item;
                Marshal.ThrowExceptionForHR(((delegate* unmanaged<nint, uint, char**, int>)itemVtable[SlotGetDisplayName])(item, SigdnFileSysPath, &path));
                try
                {
                    return new string(path);
                }
                finally
                {
                    Marshal.FreeCoTaskMem((nint)path);
                }
            }
            finally
            {
                Release(item);
            }
        }
        finally
        {
            Release(dialog);
        }
    }

    private static void Release(nint unknown) => ((delegate* unmanaged<nint, uint>)(*(void***)unknown)[SlotRelease])(unknown);

    [LibraryImport("ole32.dll")]
    private static partial int CoCreateInstance(in Guid rclsid, nint pUnkOuter, uint dwClsContext, in Guid riid, out nint ppv);

    [LibraryImport("shell32.dll", StringMarshalling = StringMarshalling.Utf16)]
    private static partial int SHCreateItemFromParsingName(string pszPath, nint pbc, in Guid riid, out nint ppv);
}
