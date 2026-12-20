using System.Runtime.InteropServices;
using FlaUI.Core;
using FlaUI.Core.AutomationElements;
using FlaUI.UIA3;

namespace Folio.Snap;

/// <summary>
/// Drives the real Folio.exe through UI Automation patterns for the <c>afterLoad</c> steps (ADR 0376): find a shown element by
/// AutomationId and name, invoke it, select a tab. No real keyboard or mouse input, so the person at the machine keeps their
/// focus (ADR 0114); Folio runs in no-activate mode and UIA patterns do not need the foreground.
/// <para>The search follows the repository's UIA search rule (UiTests README, folio-72m.35): children-only and breadth-first,
/// found-first, never a descendant query. In the WPF shell it does not enter the WebView2 (<c>EditorHost</c>), because
/// Chromium's accessibility tree is slow to walk and can make UIA time out. A step with <c>inPage</c> deliberately walks into the
/// page, as the UI tests' page-element helpers do: breadth-first from the tab's EditorHost, never into the Monaco editor
/// (<c>folio-editor</c>), bounded in depth, and it stops at the first match, so it only goes deep while the element is not
/// there yet.</para>
/// </summary>
internal sealed class UiaDriver : IDisposable
{
    private const int MaxShellDepth = 8;

    /// <summary>Levels between EditorHost and an element of the page (HwndHost, Static, Chrome windows, the document, then the page's own nesting).</summary>
    private const int MaxPageDepth = 24;

    private static readonly TimeSpan Poll = TimeSpan.FromMilliseconds(100);
    private static readonly string[] ShellPageHostIds = ["EditorHost", "folio-editor"];

    private readonly UIA3Automation _automation = new()
    {
        ConnectionTimeout = TimeSpan.FromSeconds(5),
        TransactionTimeout = TimeSpan.FromSeconds(30),
    };

    private readonly Application _application;

    /// <summary>Names of elements with the wanted AutomationId that failed the name conditions in the latest search; the
    /// timeout message lists them so a wrong expected name is obvious.</summary>
    private readonly List<string> _nearMisses = [];

    /// <summary>Every AutomationId the latest search walked past (and the roots), listed in the timeout message.</summary>
    private readonly List<string> _seen = [];

    /// <summary>Main windows seen by the latest <see cref="MainWindow"/> call (for the timeout message).</summary>
    private int _mainWindowCount;

    /// <exception cref="SnapException">Folio's process cannot be attached.</exception>
    public UiaDriver(int processId)
    {
        try
        {
            _application = Application.Attach(processId);
        }
        catch (Exception ex) when (ex is InvalidOperationException or ArgumentException or COMException)
        {
            throw new SnapException($"Cannot attach UI Automation to Folio (pid {processId}): {ex.Message}");
        }
    }

    public void Dispose()
    {
        _application.Dispose();
        _automation.Dispose();
    }

    /// <summary>Waits for an element matching <paramref name="element"/> to be shown.</summary>
    public Task WaitForElementAsync(SnapElement element, TimeSpan timeout, CancellationToken cancellationToken) =>
        Task.Run(() => FindWithin(element, timeout, cancellationToken), cancellationToken);

    /// <summary>Waits for the element as <see cref="WaitForElementAsync"/>, then invokes it with the UIA Invoke pattern.</summary>
    public Task InvokeAsync(SnapElement element, TimeSpan timeout, CancellationToken cancellationToken) =>
        Task.Run(
            () =>
            {
                AutomationElement found = FindWithin(element, timeout, cancellationToken);
                try
                {
                    var pattern = found.Patterns.Invoke.PatternOrDefault
                        ?? throw new SnapException($"The element ({element}) does not support Invoke.");
                    pattern.Invoke();
                }
                catch (Exception ex) when (ex is COMException or FlaUI.Core.Exceptions.FlaUIException)
                {
                    throw new SnapException($"Invoking the element ({element}) failed: {ex.Message}");
                }
            },
            cancellationToken);

    /// <summary>Waits for the element as <see cref="WaitForElementAsync"/>, then sets its value with the UIA Value pattern (a text box).</summary>
    public Task SetValueAsync(SnapElement element, string value, TimeSpan timeout, CancellationToken cancellationToken) =>
        Task.Run(
            () =>
            {
                AutomationElement found = FindWithin(element, timeout, cancellationToken);
                try
                {
                    var pattern = found.Patterns.Value.PatternOrDefault
                        ?? throw new SnapException($"The element ({element}) does not support Value.");
                    pattern.SetValue(value);
                }
                catch (Exception ex) when (ex is COMException or FlaUI.Core.Exceptions.FlaUIException)
                {
                    throw new SnapException($"Setting the value of the element ({element}) failed: {ex.Message}");
                }
            },
            cancellationToken);

    /// <summary>
    /// Waits for the element as <see cref="WaitForElementAsync"/>, then scrolls its nearest ancestor that supports the UIA Scroll
    /// pattern down a page at a time until the element's bottom is inside that ancestor (at most 50 pages). Fails if no ancestor
    /// scrolls or the element never comes into view, so a shot never silently shows the wrong part of a window.
    /// </summary>
    public Task ScrollIntoViewAsync(SnapElement element, TimeSpan timeout, CancellationToken cancellationToken) =>
        Task.Run(
            () =>
            {
                AutomationElement found = FindWithin(element, timeout, cancellationToken);
                try
                {
                    AutomationElement? scroller = found.Parent;
                    while (scroller is not null && scroller.Patterns.Scroll.PatternOrDefault is null)
                    {
                        scroller = scroller.Parent;
                    }

                    if (scroller is null)
                    {
                        throw new SnapException($"No ancestor of the element ({element}) can scroll.");
                    }

                    var scroll = scroller.Patterns.Scroll.Pattern;
                    for (int page = 0; page <= 50; page++)
                    {
                        cancellationToken.ThrowIfCancellationRequested();
                        System.Drawing.Rectangle view = scroller.BoundingRectangle;
                        System.Drawing.Rectangle target = found.BoundingRectangle;
                        if (!target.IsEmpty && target.Top >= view.Top && target.Bottom <= view.Bottom)
                        {
                            return;
                        }

                        if (!scroll.VerticallyScrollable.Value || scroll.VerticalScrollPercent.Value >= 100)
                        {
                            break;
                        }

                        scroll.Scroll(FlaUI.Core.Definitions.ScrollAmount.NoAmount, FlaUI.Core.Definitions.ScrollAmount.LargeIncrement);
                        Thread.Sleep(50);
                    }

                    System.Drawing.Rectangle last = found.BoundingRectangle;
                    if (!(last.Top >= scroller.BoundingRectangle.Top && last.Bottom <= scroller.BoundingRectangle.Bottom))
                    {
                        throw new SnapException($"The element ({element}) did not come into view: it is at {last}, the scrolled area at {scroller.BoundingRectangle}.");
                    }
                }
                catch (Exception ex) when (ex is COMException or FlaUI.Core.Exceptions.FlaUIException)
                {
                    throw new SnapException($"Scrolling to the element ({element}) failed: {ex.Message}");
                }
            },
            cancellationToken);

    /// <summary>Waits for the element as <see cref="WaitForElementAsync"/>, then selects it with the UIA SelectionItem pattern.</summary>
    public Task SelectAsync(SnapElement element, TimeSpan timeout, CancellationToken cancellationToken) =>
        Task.Run(
            () =>
            {
                AutomationElement found = FindWithin(element, timeout, cancellationToken);
                try
                {
                    var pattern = found.Patterns.SelectionItem.PatternOrDefault
                        ?? throw new SnapException($"The element ({element}) does not support selection.");
                    pattern.Select();
                }
                catch (Exception ex) when (ex is COMException or FlaUI.Core.Exceptions.FlaUIException)
                {
                    throw new SnapException($"Selecting the element ({element}) failed: {ex.Message}");
                }
            },
            cancellationToken);

    /// <summary>Waits for the element as <see cref="WaitForElementAsync"/>, then toggles it once with the UIA Toggle pattern.</summary>
    public Task ToggleAsync(SnapElement element, TimeSpan timeout, CancellationToken cancellationToken) =>
        Task.Run(
            () =>
            {
                AutomationElement found = FindWithin(element, timeout, cancellationToken);
                try
                {
                    var pattern = found.Patterns.Toggle.PatternOrDefault
                        ?? throw new SnapException($"The element ({element}) does not support Toggle.");
                    pattern.Toggle();
                }
                catch (Exception ex) when (ex is COMException or FlaUI.Core.Exceptions.FlaUIException)
                {
                    throw new SnapException($"Toggling the element ({element}) failed: {ex.Message}");
                }
            },
            cancellationToken);

    /// <summary>A window of Folio with the AutomationId: UI Automation lists an owned window (Settings) under its owner, as a modal
    /// window or a child, and not always among the desktop's windows, so all three are looked in (as the UI tests do).</summary>
    private Window? FindWindow(string automationId) =>
        MainWindow() is { } main
            ? OwnedModalWindows(main).FirstOrDefault(w => w.AutomationId == automationId)
                ?? main.FindAllChildren(cf => cf.ByControlType(FlaUI.Core.Definitions.ControlType.Window)).FirstOrDefault(w => w.AutomationId == automationId)?.AsWindow()
                ?? _application.GetAllTopLevelWindows(_automation).FirstOrDefault(w => w.AutomationId == automationId)
            : _application.GetAllTopLevelWindows(_automation).FirstOrDefault(w => w.AutomationId == automationId);

    /// <summary>Waits for the window of Folio with the AutomationId and resizes it to <paramref name="width"/> x
    /// <paramref name="height"/> DIPs (<see cref="WindowSizing"/>), the following
    /// waitElement step waits for the layout that follows.</summary>
    public Task ResizeWindowAsync(string windowAutomationId, int width, int height, TimeSpan timeout, CancellationToken cancellationToken) =>
        Task.Run(
            () =>
            {
                Window window = (Window)WaitFor(
                    () => FindWindow(windowAutomationId),
                    timeout,
                    $"a window with AutomationId '{windowAutomationId}'",
                    cancellationToken);
                try
                {
                    var transform = window.Patterns.Transform.PatternOrDefault;
                    if (transform is null || !transform.CanResize.Value)
                    {
                        throw new SnapException($"The window '{windowAutomationId}' cannot be resized through UI Automation.");
                    }

                    WindowSizing.ResizeInDips(window, width, height);
                }
                catch (Exception ex) when (ex is COMException or FlaUI.Core.Exceptions.FlaUIException)
                {
                    throw new SnapException($"Resizing the window '{windowAutomationId}' failed: {ex.Message}");
                }
            },
            cancellationToken);

    /// <summary>Waits for the document tab with the title and selects it (UIA SelectionItem pattern).</summary>
    public Task SelectTabAsync(string title, TimeSpan timeout, CancellationToken cancellationToken) =>
        Task.Run(
            () =>
            {
                AutomationElement tab = WaitFor(
                    () => MainWindow()?.FindFirstChild(cf => cf.ByAutomationId("TabHost"))
                        ?.FindAllChildren(cf => cf.ByAutomationId("DocumentTab")).FirstOrDefault(t => t.Name == title),
                    timeout,
                    $"a tab titled '{title}'",
                    cancellationToken);
                try
                {
                    var pattern = tab.Patterns.SelectionItem.PatternOrDefault
                        ?? throw new SnapException($"Tab '{title}' does not support selection.");
                    pattern.Select();
                }
                catch (Exception ex) when (ex is COMException or FlaUI.Core.Exceptions.FlaUIException)
                {
                    throw new SnapException($"Selecting the tab '{title}' failed: {ex.Message}");
                }
            },
            cancellationToken);

    private AutomationElement FindWithin(SnapElement element, TimeSpan timeout, CancellationToken cancellationToken) =>
        WaitFor(
            () => Find(element),
            timeout,
            $"an element ({element})",
            cancellationToken,
            () => (_nearMisses.Count == 0 ? string.Empty : $" Elements with that id had other names: {string.Join("; ", _nearMisses.Select(n => $"'{n}'"))}.") +
                $" The last search saw: {(_seen.Count == 0 ? "no Folio window" : string.Join(", ", _seen.Distinct().Take(60)))}. Main windows found: {_mainWindowCount}.");

    /// <summary>The Folio window the shot opened, or null while there is none (or it is ambiguous). Folio.Snap opens one window
    /// per shot, but Folio also shows a window of its own at startup, so with several the one with document tabs is the shot's.</summary>
    private Window? MainWindow()
    {
        Window[] windows = [.. _application.GetAllTopLevelWindows(_automation).Where(w => w.AutomationId == "MainWindow")];
        _mainWindowCount = windows.Length;
        if (windows.Length <= 1)
        {
            return windows.FirstOrDefault();
        }

        Window[] withTabs = [.. windows.Where(w => w.FindFirstChild(cf => cf.ByAutomationId("TabHost"))?.FindFirstChild(cf => cf.ByAutomationId("DocumentTab")) is not null)];
        return withTabs.Length == 1 ? withTabs[0] : null;
    }

    /// <summary>How many levels of owned windows <see cref="OwnedModalWindows"/> follows (main window, settings, a dialog it raises).</summary>
    private const int OwnedWindowMaxDepth = 3;

    /// <summary>
    /// The modal windows <paramref name="owner"/> shows (and the modal windows they show, to <see cref="OwnedWindowMaxDepth"/>
    /// levels). Never FlaUI's <c>Window.ModalWindows</c>: in FlaUI 5.0.0 it is a <c>FindAllDescendants</c> of the window, which
    /// walks every WebView2's Chromium tree and timed out on CI (folio-eqx, folio-8j3). UI Automation lists an owned window as a
    /// child of its owner, so this is children-only, recursing only into children of type Window, as the UI tests'
    /// <c>FolioApp.TryDialog</c> does.
    /// </summary>
    private static IEnumerable<Window> OwnedModalWindows(AutomationElement owner, int depth = OwnedWindowMaxDepth)
    {
        foreach (AutomationElement child in owner.FindAllChildren(cf => cf.ByControlType(FlaUI.Core.Definitions.ControlType.Window)))
        {
            Window window = child.AsWindow();
            if (window.Patterns.Window.PatternOrDefault?.IsModal.ValueOrDefault == true)
            {
                yield return window;
            }

            if (depth > 1)
            {
                foreach (Window nested in OwnedModalWindows(child, depth - 1))
                {
                    yield return nested;
                }
            }
        }
    }

    /// <summary>The roots a shell search starts from: the main window, its modal dialogs and the process's other dialogs.</summary>
    private IEnumerable<AutomationElement> ShellRoots()
    {
        if (MainWindow() is not { } main)
        {
            yield break;
        }

        yield return main;
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (Window dialog in OwnedModalWindows(main))
        {
            seen.Add(dialog.Properties.NativeWindowHandle.ValueOrDefault.ToString());
            yield return dialog;
        }

        // Windows the shell owns and shows beside the main window: shell dialogs and Quick Open (folio-wju).
        foreach (Window dialog in _application.GetAllTopLevelWindows(_automation).Where(w => w.AutomationId is "ShellDialog" or "QuickOpen"))
        {
            if (seen.Add(dialog.Properties.NativeWindowHandle.ValueOrDefault.ToString()))
            {
                yield return dialog;
            }
        }

        // A shell dialog owned by Folio's other main window (the update offer of the startup check, folio-4x5.7): UI Automation
        // lists it under that owner, not among the desktop's windows.
        foreach (Window other in _application.GetAllTopLevelWindows(_automation).Where(w => w.AutomationId == "MainWindow"))
        {
            foreach (Window dialog in OwnedModalWindows(other).Where(w => w.AutomationId == "ShellDialog"))
            {
                if (seen.Add(dialog.Properties.NativeWindowHandle.ValueOrDefault.ToString()))
                {
                    yield return dialog;
                }
            }
        }
    }

    /// <summary>The web page's hosts: the EditorHost of each tab whose content is shown (a tab that is not selected exposes none).</summary>
    private IEnumerable<AutomationElement> PageRoots()
    {
        if (MainWindow()?.FindFirstChild(cf => cf.ByAutomationId("TabHost")) is not { } tabHost)
        {
            yield break;
        }

        foreach (AutomationElement tab in tabHost.FindAllChildren(cf => cf.ByAutomationId("DocumentTab")))
        {
            if (tab.FindFirstChild(cf => cf.ByAutomationId("EditorHost")) is { } host)
            {
                yield return host;
            }
        }
    }

    private AutomationElement? Find(SnapElement wanted)
    {
        _nearMisses.Clear();
        _seen.Clear();
        int maxDepth = wanted.InPage ? MaxPageDepth : MaxShellDepth;
        foreach (AutomationElement root in wanted.InPage ? PageRoots() : ShellRoots())
        {
            _seen.Add("<root " + (root.Properties.AutomationId.ValueOrDefault ?? string.Empty) + ">");
            var queue = new Queue<(AutomationElement Element, int Depth)>();
            queue.Enqueue((root, 0));
            while (queue.Count > 0)
            {
                (AutomationElement element, int depth) = queue.Dequeue();
                foreach (AutomationElement child in element.FindAllChildren())
                {
                    string childId = child.Properties.AutomationId.ValueOrDefault ?? string.Empty;
                    if (childId.Length > 0 && _seen.Count < 400)
                    {
                        _seen.Add(!wanted.InPage && child.IsOffscreen ? childId + " (offscreen)" : childId);
                    }

                    string childName = child.Properties.Name.ValueOrDefault ?? string.Empty;
                    // The shell's collapsed elements are not shown; the page's offscreen flag is not reliable, so it is not asked.
                    if (Matches(wanted, childId, childName, out bool idMatched) && (wanted.InPage || !child.IsOffscreen))
                    {
                        return child;
                    }

                    if (idMatched && !wanted.InPage && !child.IsOffscreen)
                    {
                        _nearMisses.Add(childName);
                    }

                    string className = child.Properties.ClassName.ValueOrDefault ?? string.Empty;
                    bool skip = wanted.InPage
                        ? childId == "folio-editor"
                        : ShellPageHostIds.Contains(childId, StringComparer.Ordinal) || className.StartsWith("Chrome_", StringComparison.Ordinal);
                    if (!skip && depth + 1 < maxDepth)
                    {
                        queue.Enqueue((child, depth + 1));
                    }
                }
            }
        }

        return null;
    }

    /// <summary>True when the element satisfies every given condition; <paramref name="idMatched"/> tells whether the id (if one was
    /// wanted) matched, for the near-miss report.</summary>
    private static bool Matches(SnapElement wanted, string id, string name, out bool idMatched)
    {
        idMatched = wanted.Id is not null && id == wanted.Id;
        return (wanted.Id is null || id == wanted.Id)
            && (wanted.Name is null || name == wanted.Name)
            && (wanted.NameContains is null || name.Contains(wanted.NameContains, StringComparison.Ordinal));
    }

    /// <summary>Polls <paramref name="probe"/> until it returns an element or the timeout passes. A UIA call that fails while a
    /// window is busy counts as "not there yet"; its message is kept for the timeout error.</summary>
    private static AutomationElement WaitFor(
        Func<AutomationElement?> probe, TimeSpan timeout, string what, CancellationToken cancellationToken, Func<string>? extra = null)
    {
        DateTime deadline = DateTime.UtcNow + timeout;
        string? lastError = null;
        while (true)
        {
            cancellationToken.ThrowIfCancellationRequested();
            try
            {
                if (probe() is { } found)
                {
                    return found;
                }
            }
            catch (Exception ex) when (ex is COMException or FlaUI.Core.Exceptions.FlaUIException or TimeoutException)
            {
                lastError = ex.Message;
            }

            if (DateTime.UtcNow >= deadline)
            {
                throw new SnapException(
                    $"no shown UI Automation element: waited {timeout.TotalSeconds:0} s for {what}." + (extra?.Invoke() ?? string.Empty) +
                    (lastError is null ? string.Empty : $" Last UI Automation error: {lastError}"));
            }

            cancellationToken.WaitHandle.WaitOne(Poll);
        }
    }
}
