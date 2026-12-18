using System.IO;
using Folio.App.Wpf.Controls;
using Folio.App.Wpf.Interop;
using Folio.App.Wpf.Services;
using Folio.Core.SessionBridge;
using Folio.Core.Settings;
using Folio.Core.Paths;
using Folio.ViewModels.Connections;
using Folio.ViewModels.Shell;
using Xunit;

namespace Folio.App.Wpf.Tests;

/// <summary>
/// The shell's side of "A Claude session asks to connect" (ADR 0844 amendment, folio-ltg.13), without a window: the bar shows only
/// in the window that asks and only while a session waits; the taskbar flash asks FlashWindowEx for the tray button until the
/// window comes forward (FLASHW_TRAY | FLASHW_TIMERNOFG), never anything that activates; and only that class flashes.
/// </summary>
public sealed class SessionPermissionBarTests
{
    [Fact]
    public void The_bar_shows_only_in_the_window_that_asks_and_only_while_a_session_waits()
    {
        string dataDir = Path.Combine(Path.GetTempPath(), "folio-test-" + Guid.NewGuid().ToString("N"));
        try
        {
            using var store = new SettingsStore(AppPaths.Resolve(dataDir, _ => null, _ => dataDir));
            var gate = new InboxGate(isOpen: false);
            using var prompt = new SessionPermissionPromptViewModel(gate, store, new InlineDispatcher());

            Assert.False(SessionPermissionBar.ShouldShow(null, isTargetWindow: true));
            Assert.False(SessionPermissionBar.ShouldShow(prompt, isTargetWindow: true)); // nothing waits

            using var gone = new CancellationTokenSource();
            Task<InboxAdmission> asked = gate.AdmitAsync(new SessionHello("s-1", "Work", @"C:\src", "test/1"), null, gone.Token);
            Assert.True(SessionPermissionBar.ShouldShow(prompt, isTargetWindow: true));
            Assert.False(SessionPermissionBar.ShouldShow(prompt, isTargetWindow: false)); // another window

            gone.Cancel();
            Assert.False(SessionPermissionBar.ShouldShow(prompt, isTargetWindow: true));
            _ = asked.ContinueWith(_ => { }, TaskScheduler.Default);
        }
        finally
        {
            if (Directory.Exists(dataDir))
            {
                Directory.Delete(dataDir, recursive: true);
            }
        }
    }

    [Fact]
    public void The_taskbar_flash_asks_for_the_tray_button_until_the_window_comes_forward_and_can_stop()
    {
        NativeMethods.FlashWindowInfo flash = TaskbarAttention.Info(42, NativeMethods.FlashwTray | NativeMethods.FlashwTimerNoFg);
        Assert.Equal(0x0Eu, flash.Flags); // FLASHW_TRAY (0x2) | FLASHW_TIMERNOFG (0xC); no FLASHW_CAPTION, nothing that activates
        Assert.Equal((nint)42, flash.Hwnd);
        Assert.Equal((uint)System.Runtime.InteropServices.Marshal.SizeOf<NativeMethods.FlashWindowInfo>(), flash.Size);
        Assert.Equal(0u, flash.Count);
        Assert.Equal(0u, TaskbarAttention.Info(42, NativeMethods.FlashwStop).Flags);
    }

    [Fact]
    public void Without_a_window_the_flash_does_nothing()
    {
        var attention = new TaskbarAttention(() => null);
        attention.Flash();
        attention.Stop();
    }

    [Fact]
    public void Only_TaskbarAttention_flashes_a_window()
    {
        string shell = Path.Combine(RepoRoot(), "src", "Folio.App.Wpf");
        var callers = Directory.EnumerateFiles(shell, "*.cs", SearchOption.AllDirectories)
            .Where(f => !f.Contains(Path.DirectorySeparatorChar + "obj" + Path.DirectorySeparatorChar, StringComparison.Ordinal)
                && !f.Contains(Path.DirectorySeparatorChar + "bin" + Path.DirectorySeparatorChar, StringComparison.Ordinal))
            .Where(f => File.ReadAllText(f).Contains("FlashWindowEx(", StringComparison.Ordinal))
            .Select(Path.GetFileName)
            .Order(StringComparer.Ordinal)
            .ToArray();

        Assert.Equal(new[] { "NativeMethods.cs", "TaskbarAttention.cs" }, callers);
    }

    private static string RepoRoot()
    {
        for (DirectoryInfo? d = new(AppContext.BaseDirectory); d is not null; d = d.Parent)
        {
            if (File.Exists(Path.Combine(d.FullName, "Folio.slnx")))
            {
                return d.FullName;
            }
        }

        throw new InvalidOperationException("Folio.slnx not found above the test assembly.");
    }

    private sealed class InlineDispatcher : IUiDispatcher
    {
        public bool CheckAccess() => true;

        public void Post(Action action) => action();

        public Task InvokeAsync(Action action)
        {
            action();
            return Task.CompletedTask;
        }
    }
}
