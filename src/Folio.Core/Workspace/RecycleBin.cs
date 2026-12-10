using System.Runtime.InteropServices;
using System.Runtime.Versioning;

namespace Folio.Core.Workspace;

/// <summary>An item could not be moved to the Recycle Bin; it was not deleted. <see cref="Exception.Message"/> is for the user.</summary>
public sealed class RecycleBinException : IOException
{
    /// <summary>Creates the exception.</summary>
    public RecycleBinException(string message)
        : base(message)
    {
    }

    /// <summary>Creates the exception with its cause.</summary>
    public RecycleBinException(string message, Exception innerException)
        : base(message, innerException)
    {
    }

    /// <summary>Creates the exception.</summary>
    public RecycleBinException()
    {
    }
}

/// <summary>Moves files and folders to the Recycle Bin. Never deletes permanently (ADR 0522).</summary>
public interface IRecycleBin
{
    /// <summary>
    /// Moves the file or folder at <paramref name="path"/> to the Recycle Bin. Returns where the shell put it (inside the Recycle
    /// Bin), or null when the shell did not say.
    /// </summary>
    /// <exception cref="RecycleBinException">
    /// It could not be recycled (no Recycle Bin on that drive, too large, in use, access denied, missing). Nothing was deleted.
    /// </exception>
    Task<string?> RecycleAsync(string path, CancellationToken cancellationToken = default);
}

/// <summary>
/// The Windows Recycle Bin through the shell's <c>IFileOperation</c> (ADR 0522): delete with <c>FOFX_RECYCLEONDELETE</c> and
/// <c>FOF_ALLOWUNDO</c>, no UI, and a progress sink whose <c>PreDeleteItem</c> cancels the operation unless the shell says the
/// item will be recycled (<c>TSF_DELETE_RECYCLE_IF_POSSIBLE</c>). Without that check the shell deletes items it cannot recycle
/// (network drives, items larger than the bin) permanently. Runs on a dedicated STA thread.
/// </summary>
[SupportedOSPlatform("windows")]
public sealed class ShellRecycleBin : IRecycleBin
{
    private const uint FofSilent = 0x0004;
    private const uint FofNoConfirmation = 0x0010;
    private const uint FofAllowUndo = 0x0040;
    private const uint FofNoConfirmMkdir = 0x0200;
    private const uint FofNoErrorUi = 0x0400;
    private const uint FofxRecycleOnDelete = 0x00080000;
    private const uint FofxEarlyFailure = 0x00100000;
    private const uint TsfDeleteRecycleIfPossible = 0x80;
    private const uint SigdnFileSysPath = 0x80058000;
    private const int EAbort = unchecked((int)0x80004004);

    private ShellRecycleBin()
    {
    }

    /// <summary>The single instance.</summary>
    public static ShellRecycleBin Instance { get; } = new();

    /// <inheritdoc/>
    public Task<string?> RecycleAsync(string path, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        cancellationToken.ThrowIfCancellationRequested();
        string full = Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));
        if (!File.Exists(full) && !Directory.Exists(full))
        {
            throw new RecycleBinException($"\"{Path.GetFileName(full)}\" no longer exists.");
        }

        var done = new TaskCompletionSource<string?>(TaskCreationOptions.RunContinuationsAsynchronously);
        var thread = new Thread(() =>
        {
            try
            {
                done.SetResult(Recycle(full));
            }
            catch (Exception ex)
            {
                done.SetException(ex);
            }
        })
        {
            IsBackground = true,
            Name = "Folio Recycle Bin",
        };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        return done.Task;
    }

    private static string? Recycle(string full)
    {
        string name = Path.GetFileName(full);
        int hr = SHCreateItemFromParsingName(full, IntPtr.Zero, typeof(IShellItem).GUID, out IShellItem? item);
        if (hr < 0 || item is null)
        {
            throw new RecycleBinException($"\"{name}\" could not be found by the shell: {Marshal.GetExceptionForHR(hr)?.Message}");
        }

        var operation = (IFileOperation)new FileOperationClass();
        var sink = new DeleteSink();
        uint cookie = 0;
        try
        {
            operation.Advise(sink, out cookie);
            operation.SetOperationFlags(FofSilent | FofNoConfirmation | FofNoConfirmMkdir | FofNoErrorUi | FofAllowUndo | FofxRecycleOnDelete | FofxEarlyFailure);
            operation.DeleteItem(item, null);
            int result = operation.PerformOperations();
            operation.GetAnyOperationsAborted(out bool aborted);

            if (sink.RefusedPermanentDelete)
            {
                throw new RecycleBinException(
                    $"\"{name}\" cannot be moved to the Recycle Bin (the drive has none, or the item is too large for it). Folio only deletes to the Recycle Bin, so nothing was deleted.");
            }

            if (result < 0 || aborted || sink.DeleteResult < 0)
            {
                int failure = sink.DeleteResult < 0 ? sink.DeleteResult : result;
                string reason = failure < 0 ? Marshal.GetExceptionForHR(failure)?.Message ?? $"error 0x{failure:X8}" : "the operation was cancelled";
                throw new RecycleBinException($"\"{name}\" could not be moved to the Recycle Bin: {reason}");
            }

            if (File.Exists(full) || Directory.Exists(full))
            {
                throw new RecycleBinException($"\"{name}\" was not moved to the Recycle Bin (it is still there).");
            }

            return sink.RecycledPath;
        }
        finally
        {
            if (cookie != 0)
            {
                operation.Unadvise(cookie);
            }

            Marshal.FinalReleaseComObject(operation);
            Marshal.FinalReleaseComObject(item);
        }
    }

    private static string? FileSystemPath(IShellItem? item)
    {
        if (item is null)
        {
            return null;
        }

        try
        {
            item.GetDisplayName(SigdnFileSysPath, out IntPtr text);
            try
            {
                return Marshal.PtrToStringUni(text);
            }
            finally
            {
                Marshal.FreeCoTaskMem(text);
            }
        }
        catch (COMException)
        {
            return null;
        }
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    private static extern int SHCreateItemFromParsingName(
        string pszPath,
        IntPtr pbc,
        [MarshalAs(UnmanagedType.LPStruct)] Guid riid,
        [MarshalAs(UnmanagedType.Interface)] out IShellItem? ppv);

    /// <summary>Records what the shell did; refuses an item that would not be recycled.</summary>
    [ComVisible(true)]
    private sealed class DeleteSink : IFileOperationProgressSink
    {
        private volatile bool _refused;
        private volatile int _deleteResult;
        private volatile string? _recycledPath;

        public bool RefusedPermanentDelete => _refused;

        public int DeleteResult => _deleteResult;

        public string? RecycledPath => _recycledPath;

        public int StartOperations() => 0;

        public int FinishOperations(int hrResult) => 0;

        public int PreRenameItem(uint dwFlags, IShellItem psiItem, string? pszNewName) => 0;

        public int PostRenameItem(uint dwFlags, IShellItem psiItem, string? pszNewName, int hrRename, IShellItem? psiNewlyCreated) => 0;

        public int PreMoveItem(uint dwFlags, IShellItem psiItem, IShellItem psiDestinationFolder, string? pszNewName) => 0;

        public int PostMoveItem(uint dwFlags, IShellItem psiItem, IShellItem psiDestinationFolder, string? pszNewName, int hrMove, IShellItem? psiNewlyCreated) => 0;

        public int PreCopyItem(uint dwFlags, IShellItem psiItem, IShellItem psiDestinationFolder, string? pszNewName) => 0;

        public int PostCopyItem(uint dwFlags, IShellItem psiItem, IShellItem psiDestinationFolder, string? pszNewName, int hrCopy, IShellItem? psiNewlyCreated) => 0;

        public int PreDeleteItem(uint dwFlags, IShellItem psiItem)
        {
            if ((dwFlags & TsfDeleteRecycleIfPossible) == 0)
            {
                // The shell would delete this item permanently: cancel the whole operation (ADR 0522).
                _refused = true;
                return EAbort;
            }

            return 0;
        }

        public int PostDeleteItem(uint dwFlags, IShellItem psiItem, int hrDelete, IShellItem? psiNewlyCreated)
        {
            _deleteResult = hrDelete;
            _recycledPath = FileSystemPath(psiNewlyCreated);
            return 0;
        }

        public int PreNewItem(uint dwFlags, IShellItem psiDestinationFolder, string? pszNewName) => 0;

        public int PostNewItem(uint dwFlags, IShellItem psiDestinationFolder, string? pszNewName, string? pszTemplateName, uint dwFileAttributes, int hrNew, IShellItem? psiNewItem) => 0;

        public int UpdateProgress(uint iWorkTotal, uint iWorkSoFar) => 0;

        public int ResetTimer() => 0;

        public int PauseTimer() => 0;

        public int ResumeTimer() => 0;
    }

    [ComImport]
    [Guid("3ad05575-8857-4850-9277-11b85bdb8e09")]
    [ClassInterface(ClassInterfaceType.None)]
    private class FileOperationClass
    {
    }

    [ComImport]
    [Guid("43826d1e-e718-42ee-bc55-a1e261c37bfe")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IShellItem
    {
        void BindToHandler(IntPtr pbc, ref Guid bhid, ref Guid riid, out IntPtr ppv);

        void GetParent(out IShellItem ppsi);

        void GetDisplayName(uint sigdnName, out IntPtr ppszName);

        void GetAttributes(uint sfgaoMask, out uint psfgaoAttribs);

        void Compare(IShellItem psi, uint hint, out int piOrder);
    }

    [ComImport]
    [Guid("947aab5f-0a5c-4c13-b4d6-4bf7836fc9f8")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IFileOperation
    {
        void Advise(IFileOperationProgressSink pfops, out uint pdwCookie);

        void Unadvise(uint dwCookie);

        void SetOperationFlags(uint dwOperationFlags);

        void SetProgressMessage([MarshalAs(UnmanagedType.LPWStr)] string pszMessage);

        void SetProgressDialog(IntPtr popd);

        void SetProperties(IntPtr pproparray);

        void SetOwnerWindow(IntPtr hwndOwner);

        void ApplyPropertiesToItem(IShellItem psiItem);

        void ApplyPropertiesToItems(IntPtr punkItems);

        void RenameItem(IShellItem psiItem, [MarshalAs(UnmanagedType.LPWStr)] string pszNewName, IFileOperationProgressSink? pfopsItem);

        void RenameItems(IntPtr pUnkItems, [MarshalAs(UnmanagedType.LPWStr)] string pszNewName);

        void MoveItem(IShellItem psiItem, IShellItem psiDestinationFolder, [MarshalAs(UnmanagedType.LPWStr)] string? pszNewName, IFileOperationProgressSink? pfopsItem);

        void MoveItems(IntPtr punkItems, IShellItem psiDestinationFolder);

        void CopyItem(IShellItem psiItem, IShellItem psiDestinationFolder, [MarshalAs(UnmanagedType.LPWStr)] string? pszCopyName, IFileOperationProgressSink? pfopsItem);

        void CopyItems(IntPtr punkItems, IShellItem psiDestinationFolder);

        void DeleteItem(IShellItem psiItem, IFileOperationProgressSink? pfopsItem);

        void DeleteItems(IntPtr punkItems);

        void NewItem(IShellItem psiDestinationFolder, uint dwFileAttributes, [MarshalAs(UnmanagedType.LPWStr)] string pszName, [MarshalAs(UnmanagedType.LPWStr)] string? pszTemplateName, IFileOperationProgressSink? pfopsItem);

        [PreserveSig]
        int PerformOperations();

        void GetAnyOperationsAborted([MarshalAs(UnmanagedType.Bool)] out bool pfAnyOperationsAborted);
    }

    [ComImport]
    [Guid("04b0f1a7-9490-44bc-96e1-4296a31252e2")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IFileOperationProgressSink
    {
        [PreserveSig]
        int StartOperations();

        [PreserveSig]
        int FinishOperations(int hrResult);

        [PreserveSig]
        int PreRenameItem(uint dwFlags, IShellItem psiItem, [MarshalAs(UnmanagedType.LPWStr)] string? pszNewName);

        [PreserveSig]
        int PostRenameItem(uint dwFlags, IShellItem psiItem, [MarshalAs(UnmanagedType.LPWStr)] string? pszNewName, int hrRename, IShellItem? psiNewlyCreated);

        [PreserveSig]
        int PreMoveItem(uint dwFlags, IShellItem psiItem, IShellItem psiDestinationFolder, [MarshalAs(UnmanagedType.LPWStr)] string? pszNewName);

        [PreserveSig]
        int PostMoveItem(uint dwFlags, IShellItem psiItem, IShellItem psiDestinationFolder, [MarshalAs(UnmanagedType.LPWStr)] string? pszNewName, int hrMove, IShellItem? psiNewlyCreated);

        [PreserveSig]
        int PreCopyItem(uint dwFlags, IShellItem psiItem, IShellItem psiDestinationFolder, [MarshalAs(UnmanagedType.LPWStr)] string? pszNewName);

        [PreserveSig]
        int PostCopyItem(uint dwFlags, IShellItem psiItem, IShellItem psiDestinationFolder, [MarshalAs(UnmanagedType.LPWStr)] string? pszNewName, int hrCopy, IShellItem? psiNewlyCreated);

        [PreserveSig]
        int PreDeleteItem(uint dwFlags, IShellItem psiItem);

        [PreserveSig]
        int PostDeleteItem(uint dwFlags, IShellItem psiItem, int hrDelete, IShellItem? psiNewlyCreated);

        [PreserveSig]
        int PreNewItem(uint dwFlags, IShellItem psiDestinationFolder, [MarshalAs(UnmanagedType.LPWStr)] string? pszNewName);

        [PreserveSig]
        int PostNewItem(uint dwFlags, IShellItem psiDestinationFolder, [MarshalAs(UnmanagedType.LPWStr)] string? pszNewName, [MarshalAs(UnmanagedType.LPWStr)] string? pszTemplateName, uint dwFileAttributes, int hrNew, IShellItem? psiNewItem);

        [PreserveSig]
        int UpdateProgress(uint iWorkTotal, uint iWorkSoFar);

        [PreserveSig]
        int ResetTimer();

        [PreserveSig]
        int PauseTimer();

        [PreserveSig]
        int ResumeTimer();
    }
}
