using System.Collections.Specialized;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using Folio.App.Wpf.Controls;
using Folio.ViewModels;

namespace Folio.App.Wpf.WebHost;

/// <summary>
/// The editors of one window (ADR 0130). Every live editor of the window's tabs sits in the window's
/// <see cref="EditorHostPanel"/> (inside the tab content area); only the active tab's is visible, the others are
/// collapsed and suspended after a delay. The active tab's editor is created when the tab is first shown; editors of
/// tabs that leave the window (closed, moved) are released. UI thread only.
/// </summary>
internal sealed class WindowEditorHost : IDisposable
{
    private static readonly ConditionalWeakTable<Window, WindowEditorHost> Hosts = [];

    private readonly Window _window;
    private readonly WindowViewModel _model;
    private readonly EditorHostService _service;
    private readonly List<TabEditor> _editors = [];
    private readonly Dictionary<TabEditor, TextBlock> _failures = [];
    private EditorHostPanel? _panel;
    private EditorWebView? _spare;
    private bool _disposed;

    public WindowEditorHost(Window window, WindowViewModel model, EditorHostService service)
    {
        _window = window;
        _model = model;
        _service = service;
        Keyboard = new EditorKeyboard(window, () => ActiveView);
        Hosts.AddOrUpdate(window, this);
        model.PropertyChanged += OnModelPropertyChanged;
        ((INotifyCollectionChanged)model.Tabs).CollectionChanged += OnTabsChanged;
    }

    public WindowViewModel Model => _model;

    /// <summary>Shell keys and focus return for this window's editors (ADR 0136). The window configures its menu on it.</summary>
    public EditorKeyboard Keyboard { get; }

    /// <summary>The live editor of the active tab, or null.</summary>
    public EditorWebView? ActiveView =>
        _model.ActiveTab is { } active ? _editors.FirstOrDefault(e => e.Tab == active && !e.IsReleased)?.View : null;

    /// <summary>The editors placed in this window.</summary>
    public IReadOnlyList<TabEditor> Editors => _editors;

    /// <summary>The pre-warmed spare placed (collapsed) in this window, or null (ADR 0018 amendment).</summary>
    public EditorWebView? Spare => _spare;

    /// <summary>True while this window can hold a spare: not disposed and its editor panel is attached.</summary>
    public bool CanHostSpare => !_disposed && _panel is not null;

    public System.Windows.Threading.Dispatcher Dispatcher => _window.Dispatcher;

    /// <summary>The host of <paramref name="window"/>, or null.</summary>
    public static WindowEditorHost? Find(Window? window) =>
        window is not null && Hosts.TryGetValue(window, out WindowEditorHost? host) ? host : null;

    /// <summary>Uses <paramref name="panel"/> for the editors (moving them from an earlier panel) and shows the active tab.</summary>
    public void AttachPanel(EditorHostPanel panel)
    {
        if (_disposed || ReferenceEquals(panel, _panel))
        {
            return;
        }

        EditorHostPanel? old = _panel;
        _panel = panel;
        foreach (TabEditor editor in _editors)
        {
            old?.Children.Remove(editor.View);
            panel.Children.Add(editor.View);
        }

        if (_spare is not null)
        {
            old?.Children.Remove(_spare);
            panel.Children.Add(_spare);
        }

        foreach (TextBlock failure in _failures.Values)
        {
            old?.Children.Remove(failure);
            panel.Children.Add(failure);
        }

        Update();
    }

    /// <summary>
    /// Called by <see cref="EditorHostService.Acquire"/>: puts a new editor in this window, hidden. An editor built on
    /// this window's spare is already in the panel; it stops being the spare.
    /// </summary>
    public void Place(TabEditor editor)
    {
        editor.Owner = this;
        editor.View.Visibility = Visibility.Collapsed;
        _editors.Add(editor);
        Keyboard.Attach(editor.View);
        if (ReferenceEquals(editor.View, _spare))
        {
            _spare = null;
        }
        else
        {
            _panel?.Children.Add(editor.View);
        }

        editor.RegisterSurface(_window);
    }

    /// <summary>
    /// Called by <see cref="EditorHostService"/>: puts the spare in this window's panel, collapsed, so WebView2 can
    /// initialize it (it needs a parent window) without showing it or giving it focus.
    /// </summary>
    public void PlaceSpare(EditorWebView spare)
    {
        if (_spare is not null) throw new InvalidOperationException("This window already holds a spare.");
        spare.Visibility = Visibility.Collapsed;
        _spare = spare;
        _panel?.Children.Add(spare);
    }

    /// <summary>Called by <see cref="EditorHostService"/>: takes the spare out of this window before it is disposed.</summary>
    public void UnplaceSpare(EditorWebView spare)
    {
        if (!ReferenceEquals(_spare, spare)) return;
        _spare = null;
        _panel?.Children.Remove(spare);
    }

    /// <summary>Called by <see cref="EditorHostService.ReleaseAsync"/>: takes an editor out of this window.</summary>
    public void Unplace(TabEditor editor)
    {
        _editors.Remove(editor);
        Keyboard.Detach(editor.View);
        _panel?.Children.Remove(editor.View);
        if (_failures.Remove(editor, out TextBlock? failure))
        {
            _panel?.Children.Remove(failure);
        }

        editor.Owner = null;
    }

    /// <summary>Shows why an editor could not start, in place of it.</summary>
    public void ShowFailure(TabEditor editor, string message)
    {
        if (!_editors.Contains(editor) || _failures.ContainsKey(editor))
        {
            return;
        }

        var text = new TextBlock
        {
            Text = "The editor could not start: " + message + Environment.NewLine +
                "The document is still open in Folio; Save, Revert and Close work. Details are in the log.",
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(24),
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
        };
        System.Windows.Automation.AutomationProperties.SetAutomationId(text, "EditorFailure");
        text.SetResourceReference(TextBlock.ForegroundProperty, "TextFillColorSecondaryBrush");
        _failures[editor] = text;
        _panel?.Children.Add(text);
        Update();
    }

    /// <summary>Shows the active tab's editor (creating it on first show) and hides the others.</summary>
    public void Update()
    {
        if (_disposed || _panel is null)
        {
            return;
        }

        DocumentTabViewModel? active = _model.ActiveTab;
        foreach (TabEditor editor in _editors.ToArray())
        {
            if (editor.Tab != active)
            {
                editor.Hide();
            }

            if (_failures.TryGetValue(editor, out TextBlock? failure))
            {
                failure.Visibility = editor.Tab == active ? Visibility.Visible : Visibility.Collapsed;
            }
        }

        if (active is not null)
        {
            TabEditor editor = _service.Acquire(active, this);
            editor.Show();
        }
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        Keyboard.Dispose();
        _model.PropertyChanged -= OnModelPropertyChanged;
        ((INotifyCollectionChanged)_model.Tabs).CollectionChanged -= OnTabsChanged;
        Hosts.Remove(_window);
        _service.OnHostDisposed(this);
        foreach (TabEditor editor in _editors.ToArray())
        {
            // Editors already being released (a moved tab's, draining) are left to finish; the rest belong to tabs
            // that closed with the window.

            _ = _service.ReleaseAsync(editor, drain: false);
        }
    }

    /// <summary>
    /// Completes when every editor still placed in this window that is being released (a moved tab's editor handing its
    /// last edits to Core, ADR 0141) has been disposed. The window manager keeps a closing window alive, hidden, until then.
    /// </summary>
    public Task WhenDrainedAsync()
    {
        Task[] pending = [.. _editors.Select(e => e.Releasing).OfType<Task>().Where(t => !t.IsCompleted)];
        return pending.Length == 0 ? Task.CompletedTask : Task.WhenAll(pending);
    }

    /// <summary>
    /// The window manager calls this when <paramref name="tab"/> moved to another window (<c>IWindowManager.TabMoved</c>):
    /// its editor here hands its last edits to Core and is then disposed (ADR 0141). The target window creates a new one
    /// when it shows the tab (ADR 0130); if it already did, this editor is being released already.
    /// </summary>
    public void ReleaseMovedTab(DocumentTabViewModel tab)
    {
        foreach (TabEditor editor in _editors.Where(e => e.Tab == tab && !e.IsReleased).ToArray())
        {
            _ = _service.ReleaseAsync(editor, drain: true);
        }
    }

    private void OnModelPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(WindowViewModel.ActiveTab))
        {
            Update();
        }
    }

    private void OnTabsChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        // Closed or moved to another window: the WebView goes. Which one is not known yet (the view models remove the
        // tab before adding it to its new window), so decide on the next dispatcher turn. A moved tab's editor is by then
        // being drained and released (ReleaseMovedTab, or the target window's Acquire; ADR 0141) and gets a new editor in
        // its new window from Core's text and saved view state (ADR 0130). A closed tab's editor is disposed at once.
        foreach (TabEditor editor in _editors.Where(ed => !ed.IsReleased && !_model.Tabs.Contains(ed.Tab)).ToArray())
        {
            editor.Hide();
            _window.Dispatcher.BeginInvoke(DispatcherPriority.Normal, () =>
            {
                if (!editor.IsReleased && !_model.Tabs.Contains(editor.Tab))
                {
                    _ = _service.ReleaseAsync(editor, drain: false);
                }
            });
        }
    }
}
