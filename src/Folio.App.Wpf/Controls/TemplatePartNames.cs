using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;

namespace Folio.App.Wpf.Controls;

/// <summary>
/// Accessible names for the buttons inside WPF's Fluent control templates (folio-8gx.2, ADR 0815). The scroll bar's
/// page and line buttons and the tree item's expander are buttons with no content, so UI Automation exposed them as
/// nameless buttons (found by the UIA audit in <c>AccessibilityAuditTests</c>). The templates are the theme's, not
/// Folio's, so instead of copying them a class handler names those parts when they load. A name set elsewhere wins.
/// </summary>
internal static class TemplatePartNames
{
    private static bool s_registered;

    /// <summary>Names for the scroll bar's commands (the page and line repeat buttons).</summary>
    private static readonly Dictionary<ICommand, string> ScrollCommands = new()
    {
        [ScrollBar.LineUpCommand] = "Line up",
        [ScrollBar.LineDownCommand] = "Line down",
        [ScrollBar.LineLeftCommand] = "Line left",
        [ScrollBar.LineRightCommand] = "Line right",
        [ScrollBar.PageUpCommand] = "Page up",
        [ScrollBar.PageDownCommand] = "Page down",
        [ScrollBar.PageLeftCommand] = "Page left",
        [ScrollBar.PageRightCommand] = "Page right",
    };

    /// <summary>Registers the handler once per process (UI thread; class handlers are process-wide).</summary>
    public static void Register()
    {
        if (s_registered)
        {
            return;
        }

        s_registered = true;
        // Loaded is broadcast only to elements with an instance handler, so a class handler never sees template parts;
        // SizeChanged is raised on every element at its first layout. A part laid out at zero size (the page-up button
        // while the thumb is at the top) raises nothing, so the scroll bar and the tree item name their parts too.
        EventManager.RegisterClassHandler(typeof(ButtonBase), FrameworkElement.SizeChangedEvent, new SizeChangedEventHandler(OnSizeChanged));
        EventManager.RegisterClassHandler(typeof(ScrollBar), FrameworkElement.SizeChangedEvent, new SizeChangedEventHandler(OnSizeChanged));
        EventManager.RegisterClassHandler(typeof(TreeViewItem), FrameworkElement.SizeChangedEvent, new SizeChangedEventHandler(OnSizeChanged));
    }

    private static void OnSizeChanged(object sender, SizeChangedEventArgs e)
    {
        if (sender is ButtonBase button)
        {
            Apply(button);
        }
        else if (sender is DependencyObject owner)
        {
            NameParts(owner, owner, depth: 6);
        }
    }

    /// <summary>Names the buttons in <paramref name="owner"/>'s template (a few levels deep, not into nested items).</summary>
    private static void NameParts(DependencyObject owner, DependencyObject node, int depth)
    {
        if (depth == 0)
        {
            return;
        }

        for (int i = 0; i < System.Windows.Media.VisualTreeHelper.GetChildrenCount(node); i++)
        {
            DependencyObject child = System.Windows.Media.VisualTreeHelper.GetChild(node, i);
            if (child is TreeViewItem or ItemsPresenter)
            {
                continue; // nested items name their own parts
            }

            if (child is ButtonBase button)
            {
                Apply(button);
            }

            NameParts(owner, child, depth - 1);
        }
    }

    private static void Apply(ButtonBase button)
    {
        if (AutomationProperties.GetName(button).Length == 0 && NameFor(button) is { } name)
        {
            AutomationProperties.SetName(button, name);
        }
    }

    /// <summary>The name a template part should have, or null when the button is not one of those parts.</summary>
    internal static string? NameFor(ButtonBase button) => button switch
    {
        RepeatButton { Command: { } command } when ScrollCommands.TryGetValue(command, out string? name) => name,
        // The Fluent scroll bar's track buttons carry no command, only their part names (seen as AutomationIds).
        RepeatButton { Name: { Length: > 0 } part } when InScrollBar(button) && ScrollParts.TryGetValue(part, out string? name) => name,
        // The tree item itself carries the folder's name and the Expand/Collapse pattern; the button only needs to say
        // what it does. A fixed name, because recycled containers do not load again when they show another folder.
        ToggleButton { TemplatedParent: TreeViewItem } => "Expand or collapse",
        ToggleButton { Name: "Expander" } when InTreeViewItem(button) => "Expand or collapse",
        _ => null,
    };

    private static readonly Dictionary<string, string> ScrollParts = new(StringComparer.Ordinal)
    {
        ["PageUp"] = "Page up", ["PageDown"] = "Page down", ["PageLeft"] = "Page left", ["PageRight"] = "Page right",
        ["LineUp"] = "Line up", ["LineDown"] = "Line down", ["LineLeft"] = "Line left", ["LineRight"] = "Line right",
    };

    private static bool InScrollBar(DependencyObject element) => Ancestor<ScrollBar>(element) is not null;

    private static bool InTreeViewItem(DependencyObject element) => Ancestor<TreeViewItem>(element) is not null;

    /// <summary>The nearest templated parent or visual ancestor of type <typeparamref name="T"/>.</summary>
    private static T? Ancestor<T>(DependencyObject element)
        where T : DependencyObject
    {
        for (DependencyObject? node = element; node is not null;)
        {
            if (node is T found && !ReferenceEquals(node, element))
            {
                return found;
            }

            node = (node as FrameworkElement)?.TemplatedParent ?? System.Windows.Media.VisualTreeHelper.GetParent(node);
        }

        return null;
    }
}
