using FlaUI.Core.AutomationElements;
using FlaUI.Core.Definitions;

namespace Folio.UiTests;

/// <summary>
/// Walks a window's UI Automation tree (the control view) and reports what a screen reader user would trip over
/// (folio-8gx.2, ADR 0815):
/// <list type="bullet">
/// <item>an interactive element (button, edit, menu item, tab, list or tree item, link, check box, combo box, radio
/// button, slider) with no accessible name;</item>
/// <item>two elements with the same AutomationId in one scope. A scope is the window, or the nearest list, tree, tab
/// or data item above the element: rows of a list repeat their parts' ids by design, as UIA allows (ids must be
/// unique among the elements a client can tell apart, not across repeated items).</item>
/// </list>
/// It never descends into a WebView2 (Chromium's own tree, FrameworkId "Chrome"): that tree is slow to walk and can
/// time out a UIA call (folio-72m.35), and the page inside is audited by axe-core in the Playwright suite instead.
/// </summary>
internal static class UiaAudit
{
    private static readonly ControlType[] Interactive =
    [
        ControlType.Button, ControlType.ComboBox, ControlType.CheckBox, ControlType.Edit, ControlType.MenuItem,
        ControlType.TabItem, ControlType.ListItem, ControlType.TreeItem, ControlType.Hyperlink, ControlType.RadioButton,
        ControlType.Slider, ControlType.SplitButton,
    ];

    private static readonly ControlType[] RepeatedItems = [ControlType.ListItem, ControlType.TreeItem, ControlType.TabItem, ControlType.DataItem];

    /// <summary>WPF hosts of a WebView2: their children are Chromium's.</summary>
    private static readonly string[] WebViewHostIds = ["EditorHost", "HtmlRenderedView"];

    private const int MaxElements = 4000;

    public sealed record Report(IReadOnlyList<string> Unnamed, IReadOnlyList<string> DuplicateIds, IReadOnlyList<string> NotFocusable, int Walked)
    {
        public IEnumerable<string> All =>
            Unnamed.Select(u => "unnamed: " + u)
                .Concat(DuplicateIds.Select(d => "duplicate id: " + d))
                .Concat(NotFocusable.Select(f => "not reachable by keyboard: " + f));
    }

    /// <summary>
    /// Interactive elements that are rightly not tab stops, because the keyboard reaches what they do another way:
    /// the scroll bar's buttons (the arrow and page keys scroll the focused view), a tree item's expander (Left/Right
    /// and +/- on the focused item), the window's caption buttons (Alt+Space opens the system menu) and a tab's close button
    /// (Ctrl+W, File > Close Tab). Matched on AutomationId. A Settings number field's spin buttons (Up/Down in the field step
    /// it) are matched by <see cref="IsSpinButton"/>: their ids are the field's with <c>_Increase</c> / <c>_Decrease</c>, unique per field.
    /// </summary>
    private static readonly HashSet<string> KeyboardByOtherMeans = new(StringComparer.Ordinal)
    {
        "PageUp", "PageDown", "PageLeft", "PageRight", "LineUp", "LineDown", "LineLeft", "LineRight",
        "PART_LineUpButton", "PART_LineDownButton", "PART_LineLeftButton", "PART_LineRightButton",
        "PART_ButtonScrollUp", "PART_ButtonScrollDown", "PART_ButtonScrollLeft", "PART_ButtonScrollRight",
        "Expander", "Minimize", "Maximize", "Restore", "Close", "Minimize-Restore", "Maximize-Restore", "Close-Restore",
        "CloseTabButton",
    };

    /// <summary>A Settings number field's spin button (<c>&lt;field id&gt;_Increase</c>, <c>_Decrease</c>; SettingsControls.xaml).</summary>
    private static bool IsSpinButton(string id, string className) =>
        className == "RepeatButton" && (id.EndsWith("_Increase", StringComparison.Ordinal) || id.EndsWith("_Decrease", StringComparison.Ordinal));

    public static Report Walk(AutomationElement root)
    {
        var unnamed = new List<string>();
        var notFocusable = new List<string>();
        var idsByScope = new Dictionary<string, Dictionary<string, int>>(StringComparer.Ordinal);
        var walker = root.Automation.TreeWalkerFactory.GetControlViewWalker();
        int walked = 0;
        var stack = new Stack<(AutomationElement Element, string Scope, string Path)>();
        stack.Push((root, "window", Describe(root)));
        while (stack.Count > 0 && walked < MaxElements)
        {
            (AutomationElement element, string scope, string path) = stack.Pop();
            walked++;
            ControlType type;
            string name, id, framework, className;
            try
            {
                type = element.Properties.ControlType.ValueOrDefault;
                name = element.Properties.Name.ValueOrDefault ?? string.Empty;
                id = element.Properties.AutomationId.ValueOrDefault ?? string.Empty;
                framework = element.Properties.FrameworkId.ValueOrDefault ?? string.Empty;
                className = element.Properties.ClassName.ValueOrDefault ?? string.Empty;
            }
            catch (Exception ex) when (ex is System.Runtime.InteropServices.COMException or TimeoutException)
            {
                continue; // the element went away while we walked (a popup closed): nothing to report about it
            }

            if (framework == "Chrome" || className.StartsWith("Chrome_", StringComparison.Ordinal))
            {
                continue;
            }

            if (Interactive.Contains(type) && string.IsNullOrWhiteSpace(name))
            {
                unnamed.Add($"{path} ({type}, id '{id}', class '{className}')");
            }

            if (Interactive.Contains(type) && !KeyboardByOtherMeans.Contains(id) && !IsSpinButton(id, className) && IsUsable(element) && !IsFocusable(element))
            {
                notFocusable.Add($"{path} ({type}, id '{id}', class '{className}')");
            }

            // A repeated item (a tab, a row) opens its own scope and is counted in it: the items of one list share an id
            // like "DocumentTab" by design, and the tests find them by it.
            string childScope = RepeatedItems.Contains(type) && !ReferenceEquals(element, root) ? $"{scope} > {path}#{walked}" : scope;
            if (id.Length > 0)
            {
                string countIn = RepeatedItems.Contains(type) ? childScope : scope;
                Dictionary<string, int> ids = idsByScope.TryGetValue(countIn, out var existing) ? existing : idsByScope[countIn] = new(StringComparer.Ordinal);
                ids[id] = ids.GetValueOrDefault(id) + 1;
            }

            if (WebViewHostIds.Contains(id, StringComparer.Ordinal))
            {
                continue;
            }

            var children = new List<AutomationElement>();
            try
            {
                for (AutomationElement? child = walker.GetFirstChild(element); child is not null; child = walker.GetNextSibling(child))
                {
                    children.Add(child);
                }
            }
            catch (Exception ex) when (ex is System.Runtime.InteropServices.COMException or TimeoutException)
            {
                // A subtree that vanished mid-walk.
            }

            for (int i = children.Count - 1; i >= 0; i--)
            {
                stack.Push((children[i], childScope, path + " > " + Describe(children[i])));
            }
        }

        var duplicates = idsByScope
            .SelectMany(s => s.Value.Where(kv => kv.Value > 1).Select(kv => $"'{kv.Key}' x{kv.Value} in {s.Key}"))
            .ToList();
        return new Report(unnamed, duplicates, notFocusable, walked);
    }

    /// <summary>Enabled and on screen: a control the person could use right now.</summary>
    private static bool IsUsable(AutomationElement element)
    {
        try
        {
            return element.Properties.IsEnabled.ValueOrDefault && !element.Properties.IsOffscreen.ValueOrDefault;
        }
        catch (Exception ex) when (ex is System.Runtime.InteropServices.COMException or TimeoutException)
        {
            return false;
        }
    }

    private static bool IsFocusable(AutomationElement element)
    {
        try
        {
            return element.Properties.IsKeyboardFocusable.ValueOrDefault;
        }
        catch (Exception ex) when (ex is System.Runtime.InteropServices.COMException or TimeoutException)
        {
            return true; // gone: nothing to report
        }
    }

    private static string Describe(AutomationElement element)
    {
        try
        {
            string id = element.Properties.AutomationId.ValueOrDefault ?? string.Empty;
            string name = element.Properties.Name.ValueOrDefault ?? string.Empty;
            return id.Length > 0 ? id : name.Length > 0 ? $"\"{(name.Length > 30 ? name[..30] + "..." : name)}\"" : element.Properties.ControlType.ValueOrDefault.ToString();
        }
        catch (Exception ex) when (ex is System.Runtime.InteropServices.COMException or TimeoutException)
        {
            return "?";
        }
    }
}
