using System.ComponentModel;
using CommunityToolkit.Mvvm.ComponentModel;

namespace Folio.ViewModels.Autosave;

/// <summary>
/// What the status bar says about autosave for a window's active tab (folio-72m.30, ADR 0160). When autosave is on and
/// the active tab is one it will not write, <see cref="Text"/> is a short plain reason and <see cref="Detail"/> says
/// what to do about it. Both are null when autosave is off, there is no active tab, or the tab is not blocked.
/// </summary>
public sealed class AutosaveStatusViewModel : ObservableObject, IDisposable
{
    private const string Prefix = "Autosave off for this tab: ";

    private readonly WindowViewModel _window;
    private readonly AppViewModel _app;
    private AutosaveService? _service;
    private DocumentTabViewModel? _tab;
    private string? _text;
    private string? _detail;
    private bool _disposed;

    internal AutosaveStatusViewModel(WindowViewModel window, AppViewModel app)
    {
        _window = window;
        _app = app;
        _window.PropertyChanged += OnWindowPropertyChanged;
        AttachService();
    }

    /// <summary>Short reason autosave skips the active tab, or null when there is nothing to say.</summary>
    public string? Text => _text;

    /// <summary>Longer explanation for the tooltip and the accessible description, or null.</summary>
    public string? Detail => _detail;

    /// <summary>Accessible name: the same words as <see cref="Text"/>, or null.</summary>
    public string? AccessibleName => _text;

    /// <summary>
    /// Why autosave skips <paramref name="tab"/> given that autosave is on, or null when it will write it. Pure, so the
    /// wording is testable without a window. Read-only and untitled come first: they are properties of the tab, not
    /// <see cref="AutosaveBlock"/> values.
    /// </summary>
    public static (string Text, string Detail)? Describe(DocumentTabViewModel tab)
    {
        ArgumentNullException.ThrowIfNull(tab);
        if (tab.IsReadOnly)
        {
            return (Prefix + "read-only", "Autosave never writes a read-only document. Use Save As to keep a copy you can edit.");
        }

        if (tab.IsUntitled)
        {
            return (Prefix + "untitled", "This document has no file yet. Save it once and autosave will keep it up to date.");
        }

        return tab.AutosaveBlock switch
        {
            AutosaveBlock.ExternalChange => (Prefix + "changed on disk",
                "The file changed on disk and autosave never overwrites it. Reload it, or save by hand and confirm the overwrite."),
            AutosaveBlock.UnknownBaseline => (Prefix + "restored text",
                "This text was restored without a known copy of the file on disk. Save it or revert it by hand to resume autosave."),
            AutosaveBlock.SaveFailed => (Prefix + "last save failed",
                "The last autosave failed. Save by hand to try again; autosave resumes once a save works."),
            _ => null,
        };
    }

    /// <summary>Connects to the autosave service once settings are attached (called by the app and at construction).</summary>
    internal void AttachService()
    {
        if (_disposed)
        {
            return;
        }

        AutosaveService? service = _app.Autosave;
        if (ReferenceEquals(service, _service))
        {
            return;
        }

        if (_service is not null)
        {
            _service.EnabledChanged -= OnEnabledChanged;
        }

        _service = service;
        if (_service is not null)
        {
            _service.EnabledChanged += OnEnabledChanged;
        }

        FollowActiveTab();
    }

    /// <inheritdoc />
    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _window.PropertyChanged -= OnWindowPropertyChanged;
        if (_service is not null)
        {
            _service.EnabledChanged -= OnEnabledChanged;
        }

        if (_tab is not null)
        {
            _tab.PropertyChanged -= OnTabPropertyChanged;
            _tab = null;
        }

        Set(null);
    }

    private void OnWindowPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(WindowViewModel.ActiveTab) or null)
        {
            FollowActiveTab();
        }
    }

    private void OnEnabledChanged(object? sender, EventArgs e) => Refresh();

    private void OnTabPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is null or nameof(DocumentTabViewModel.AutosaveBlock) or nameof(DocumentTabViewModel.IsReadOnly)
            or nameof(DocumentTabViewModel.IsUntitled))
        {
            Refresh();
        }
    }

    private void FollowActiveTab()
    {
        DocumentTabViewModel? active = _window.ActiveTab;
        if (!ReferenceEquals(active, _tab))
        {
            if (_tab is not null)
            {
                _tab.PropertyChanged -= OnTabPropertyChanged;
            }

            _tab = active;
            if (_tab is not null)
            {
                _tab.PropertyChanged += OnTabPropertyChanged;
            }
        }

        Refresh();
    }

    private void Refresh()
    {
        if (_disposed || _service is not { IsEnabled: true } || _tab is null)
        {
            Set(null);
            return;
        }

        Set(Describe(_tab));
    }

    private void Set((string Text, string Detail)? value)
    {
        string? text = value?.Text;
        string? detail = value?.Detail;
        if (text == _text && detail == _detail)
        {
            return;
        }

        _text = text;
        _detail = detail;
        OnPropertyChanged(nameof(Text));
        OnPropertyChanged(nameof(Detail));
        OnPropertyChanged(nameof(AccessibleName));
    }
}
