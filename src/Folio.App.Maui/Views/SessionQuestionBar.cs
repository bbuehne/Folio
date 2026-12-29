using System.ComponentModel;
using System.Windows.Input;
using Folio.ViewModels.Connections;

namespace Folio.App.Maui.Views;

/// <summary>
/// "A Claude session asks to connect" (ADR 0844, 0903), over the window used last while a session waits. It never takes the keyboard, so a key
/// meant for the document lets no session in, and for a moment after a question appears its buttons do nothing: a click on its way to
/// something else, or the second one of a double click on the question before it, is no answer to this one.
/// </summary>
internal sealed class SessionQuestionBar : VerticalStackLayout, IDisposable
{
    private const long TooSoon = 700; // ms

    private readonly SessionPermissionPromptViewModel _model;
    private readonly Label _heading = TextOf("SessionPermission", bold: true);
    private readonly Label _session = TextOf("SessionPermission_Session");
    private readonly Label _folder = TextOf("SessionPermission_Folder");
    private readonly Label _program = TextOf("SessionPermission_Program");
    private readonly Label _timeout = TextOf("SessionPermission_Timeout");
    private readonly Label _error = TextOf("SessionPermission_Error", bold: true);
    private long? _shownRequest;
    private long _shownAt;
    private string _said = string.Empty;

    public SessionQuestionBar(SessionPermissionPromptViewModel model)
    {
        _model = model;
        Spacing = 4;
        Padding = new Thickness(14, 10);
        IsVisible = false;
        AutomationId = "SessionPermissionBar";
        this.SetAppThemeColor(BackgroundColorProperty, Color.FromArgb("#d9e9fb"), Color.FromArgb("#12385c"));
        SemanticProperties.SetHeadingLevel(_heading, SemanticHeadingLevel.Level2);
        var buttons = new FlexLayout { Wrap = Microsoft.Maui.Layouts.FlexWrap.Wrap, Margin = new Thickness(0, 6, 0, 0) };
        buttons.Add(Answer("Allow this session", model.AllowSessionCommand, "Let only this session connect, until it disconnects. Claude sessions stay off in Settings."));
        buttons.Add(Answer("Always allow Claude sessions", model.AlwaysAllowCommand, "Turn on Claude sessions in Settings, Connections: this and later sessions connect without asking."));
        buttons.Add(Answer("Deny", model.DenyCommand, "Refuse this session. It does not ask again until it reconnects."));
        foreach (View part in new View[] { _heading, _session, _folder, _program, _timeout, _error, buttons }) Children.Add(part);
        model.PropertyChanged += OnChanged;
    }

    /// <summary>The bar is in this window, the one used last.</summary>
    public bool IsHere
    {
        get;
        set
        {
            if (field == value) return;
            field = value;
            Draw();
        }
    }

    public void Dispose() => _model.PropertyChanged -= OnChanged;

    private static Label TextOf(string id, bool bold = false)
    {
        var label = new Label { FontSize = 14, LineBreakMode = LineBreakMode.WordWrap, FontAttributes = bold ? FontAttributes.Bold : FontAttributes.None, AutomationId = id };
        FolioWindowPage.SetTextColor(label);
        return label;
    }

    private Button Answer(string title, ICommand command, string tip)
    {
        Button button = FolioWindowPage.MakeButton(title, () =>
        {
            if (Environment.TickCount64 - _shownAt >= TooSoon && command.CanExecute(null)) command.Execute(null);
        });
        button.Margin = new Thickness(0, 0, 8, 4);
        ToolTipProperties.SetText(button, tip);
        SemanticProperties.SetHint(button, tip);
        return button;
    }

    private void OnChanged(object? sender, PropertyChangedEventArgs e) => Draw();

    /// <summary>Name and folder are what the session says of itself, each in a line of its own: a name cannot pass for another folder.</summary>
    private void Draw()
    {
        if (!IsHere || _model.Current is not { } request)
        {
            IsVisible = false;
            _shownRequest = null;
            _said = string.Empty;
            return;
        }

        if (_shownRequest != request.Id)
        {
            _shownRequest = request.Id;
            _shownAt = Environment.TickCount64;
        }

        _heading.Text = _model.QueueText.Length > 0 ? $"{_model.Heading} ({_model.QueueText.ToLowerInvariant()})" : _model.Heading;
        _session.Text = "Session: " + request.Name;
        _folder.Text = "Folder: " + request.Cwd;
        _program.Text = "Program: " + request.Client;
        _timeout.Text = _model.TimeoutText;
        _error.Text = _model.ErrorText;
        _error.IsVisible = _model.ErrorText is { Length: > 0 };
        IsVisible = true;
        if (_said == _model.AnnouncementText) return;
        _said = _model.AnnouncementText;
        CommentsPanel.Announce(_said);
    }
}
