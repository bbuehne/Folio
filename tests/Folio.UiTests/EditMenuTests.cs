using System.Runtime.InteropServices;
using System.Text;
using FlaUI.Core.AutomationElements;
using FlaUI.Core.Tools;
using Xunit;

namespace Folio.UiTests;

/// <summary>
/// FlaUI smoke test of Edit &gt; Paste and Edit &gt; Undo (folio-tdo, ADR 0851) in the real Folio.exe on a Markdown tab: the menu
/// items are the registry's commands, Paste reads the clipboard's text in the host and the editor page inserts it through Monaco's own
/// paste over <c>editor.edit</c> (the caret moves past it and the tab becomes unsaved), and Undo takes it back over the same request
/// (the caret returns, Redo becomes possible). Nothing is written to the file. Driven only through UI Automation patterns in no-activate
/// mode (ADR 0072, 0114). The test puts text on the Windows clipboard and puts back the text that was there before (other clipboard
/// formats the person had copied are not restored).
/// </summary>
public partial class EditMenuTests
{
    private static readonly TimeSpan Poll = TimeSpan.FromMilliseconds(100);
    private const string Text = "line one\r\nline two\r\n";

    [Fact]
    public async Task Edit_Paste_inserts_the_clipboard_text_in_the_editor_and_Edit_Undo_takes_it_back()
    {
        var ct = TestContext.Current.CancellationToken;
        using var workspace = new TestWorkspace();
        string file = Path.Combine(workspace.Root, "edit.md");
        await File.WriteAllBytesAsync(file, Encoding.UTF8.GetBytes(Text), ct);

        string? saved = ClipboardText.Get();
        try
        {
            using FolioApp app = FolioApp.Launch(workspace.Args(file));
            Window main = app.WaitForWindow();
            FolioApp.WaitForTabs(main, "edit.md");
            FolioApp.InvokeMenu(main, "Menu_View", "view.raw"); // Monaco is the pane the Edit menu acts on
            FolioApp.WaitForStatus(main, "StatusViewMode", e => e.Name == "View mode: Raw");
            FolioApp.WaitForStatus(main, "StatusPosition", e => e.Name == "Ln 1, Col 1");

            ClipboardText.Set("PASTE ");
            InvokeWhenEnabled(main, "edit.paste");

            FolioApp.WaitForStatus(main, "StatusPosition", e => e.Name == "Ln 1, Col 7"); // the caret moved past the 6 pasted characters
            Assert.True(
                Retry.WhileFalse(() => FolioApp.HasVisibleChild(FolioApp.WaitForTabs(main, "edit.md")[0], "DirtyMarker"), FolioApp.Timeout, Poll).Result,
                "the paste must reach the tab and mark it unsaved");

            InvokeWhenEnabled(main, "edit.undo");

            FolioApp.WaitForStatus(main, "StatusPosition", e => e.Name == "Ln 1, Col 1");
            MenuItem edit = FolioApp.TopMenu(main, "Menu_Edit");
            edit.Expand();
            AutomationElement redo = WaitForItem(edit, "edit.redo");
            Assert.True(Retry.WhileFalse(() => redo.IsEnabled, FolioApp.Timeout, Poll).Result, "after Undo, Redo must be enabled");
            edit.Collapse();

            Assert.Equal(Text, Encoding.UTF8.GetString(await File.ReadAllBytesAsync(file, ct))); // nothing is written without Save
        }
        finally
        {
            if (saved is not null) ClipboardText.Set(saved);
        }
    }

    private static AutomationElement WaitForItem(MenuItem menu, string id) =>
        Retry.WhileNull(() => menu.FindFirstDescendant(cf => cf.ByAutomationId(id)), FolioApp.Timeout, Poll).Result
            ?? throw new TimeoutException($"Edit > {id} did not appear.");

    /// <summary>Opens Edit and invokes <paramref name="id"/> once the page's edit state has enabled it.</summary>
    private static void InvokeWhenEnabled(Window main, string id)
    {
        MenuItem edit = FolioApp.TopMenu(main, "Menu_Edit");
        edit.Expand();
        AutomationElement item = WaitForItem(edit, id);
        if (!Retry.WhileFalse(() => item.IsEnabled, FolioApp.Timeout, Poll).Result)
        {
            throw new TimeoutException($"Edit > {id} did not become enabled.");
        }

        item.AsMenuItem().Invoke();
    }

    /// <summary>The Windows clipboard's Unicode text, through the Win32 API (the test project has no WPF or Windows Forms).</summary>
    private static partial class ClipboardText
    {
        private const uint CfUnicodeText = 13;
        private const uint GmemMoveable = 0x0002;

        public static string? Get() => WithClipboard(() =>
        {
            if (!IsClipboardFormatAvailable(CfUnicodeText)) return null;
            nint handle = GetClipboardData(CfUnicodeText);
            if (handle == 0) return null;
            nint data = GlobalLock(handle);
            try
            {
                return data == 0 ? null : Marshal.PtrToStringUni(data);
            }
            finally
            {
                GlobalUnlock(handle);
            }
        });

        public static void Set(string text) => WithClipboard(() =>
        {
            if (!EmptyClipboard()) throw new InvalidOperationException($"EmptyClipboard failed ({Marshal.GetLastPInvokeError()}).");
            int bytes = (text.Length + 1) * 2;
            nint handle = GlobalAlloc(GmemMoveable, (nuint)bytes);
            if (handle == 0) throw new OutOfMemoryException("GlobalAlloc failed.");
            nint data = GlobalLock(handle);
            Marshal.Copy(text.ToCharArray(), 0, data, text.Length);
            Marshal.WriteInt16(data, text.Length * 2, 0);
            GlobalUnlock(handle);
            if (SetClipboardData(CfUnicodeText, handle) == 0)
            {
                GlobalFree(handle);
                throw new InvalidOperationException($"SetClipboardData failed ({Marshal.GetLastPInvokeError()}).");
            }

            return true;
        });

        /// <summary>Opens the clipboard (retrying while another program holds it, up to 5 s), runs <paramref name="body"/>, closes it.</summary>
        private static T WithClipboard<T>(Func<T> body)
        {
            DateTime until = DateTime.UtcNow.AddSeconds(5);
            while (!OpenClipboard(0))
            {
                if (DateTime.UtcNow > until) throw new TimeoutException("The clipboard stayed held by another program.");
                Thread.Sleep(50);
            }

            try
            {
                return body();
            }
            finally
            {
                CloseClipboard();
            }
        }

        [LibraryImport("user32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static partial bool OpenClipboard(nint owner);

        [LibraryImport("user32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static partial bool CloseClipboard();

        [LibraryImport("user32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static partial bool EmptyClipboard();

        [LibraryImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static partial bool IsClipboardFormatAvailable(uint format);

        [LibraryImport("user32.dll", SetLastError = true)]
        private static partial nint GetClipboardData(uint format);

        [LibraryImport("user32.dll", SetLastError = true)]
        private static partial nint SetClipboardData(uint format, nint memory);

        [LibraryImport("kernel32.dll", SetLastError = true)]
        private static partial nint GlobalAlloc(uint flags, nuint bytes);

        [LibraryImport("kernel32.dll", SetLastError = true)]
        private static partial nint GlobalFree(nint memory);

        [LibraryImport("kernel32.dll", SetLastError = true)]
        private static partial nint GlobalLock(nint memory);

        [LibraryImport("kernel32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static partial bool GlobalUnlock(nint memory);
    }
}
