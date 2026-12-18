using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Folio.Core.Integration;
using Folio.Core.Settings;

namespace Folio.ViewModels.Welcome;

/// <summary>
/// The first-run Welcome (ADR 0731, owner decision q15): tells the user what Setup installed and where, and offers the
/// integration choices, each starting from the current settings (defaults: <c>folio</c> on PATH off, file associations off,
/// startup update check on).
/// <para>
/// Nothing is written while the window is open: the checkboxes are local state. <see cref="DoneCommand"/> writes the
/// choices to settings.json in one <see cref="SettingsStore.Update"/> (only the keys that differ from the current settings),
/// and an installed Folio's <see cref="ShellIntegrationFollower"/> then applies them to the registry, exactly as if they had
/// been changed in the Settings window. Closing the window any other way (title bar, Escape) writes nothing: the settings,
/// and so the registry, stay as they were.
/// </para>
/// </summary>
public sealed partial class WelcomeViewModel : ObservableObject
{
    private readonly SettingsStore _store;

    /// <summary>The "folio on PATH" choice, worded by <c>SettingsCatalog</c> (folio-096).</summary>
    public WelcomeChoice PathChoice { get; } = new("shell.folioOnPath");

    /// <summary>The Markdown file-association choice, worded by <c>SettingsCatalog</c>.</summary>
    public WelcomeChoice MarkdownChoice { get; } = new("fileAssociations.markdown");

    /// <summary>The HTML file-association choice, worded by <c>SettingsCatalog</c>.</summary>
    public WelcomeChoice HtmlChoice { get; } = new("fileAssociations.html");

    /// <summary>The LaTeX file-association choice, worded by <c>SettingsCatalog</c> (ADR 0828).</summary>
    public WelcomeChoice LatexChoice { get; } = new("fileAssociations.latex");

    /// <summary>The text and config file-association choice, worded by <c>SettingsCatalog</c> (ADR 0839).</summary>
    public WelcomeChoice TextChoice { get; } = new("fileAssociations.text");

    /// <summary>The "Open with Folio" for folders choice (ADR 0737), worded by <c>SettingsCatalog</c>.</summary>
    public WelcomeChoice FoldersChoice { get; } = new("fileAssociations.folders");

    /// <summary>The startup update-check choice, worded by <c>SettingsCatalog</c>.</summary>
    public WelcomeChoice UpdatesChoice { get; } = new("updates.checkOnStartup");

    /// <summary>The choices in window order (the test that keeps Welcome and Settings wording in step walks this).</summary>
    public IReadOnlyList<WelcomeChoice> Choices => [PathChoice, MarkdownChoice, HtmlChoice, LatexChoice, TextChoice, FoldersChoice, UpdatesChoice];

    /// <summary>"Add the folio command to my PATH" (<c>shell.folioOnPath</c>; opt-in, default off).</summary>
    [ObservableProperty]
    public partial bool AddToPath { get; set; }

    /// <summary>"Use Folio for Markdown files" (<c>fileAssociations.markdown</c>).</summary>
    [ObservableProperty]
    public partial bool AssociateMarkdown { get; set; }

    /// <summary>"Use Folio for HTML files" (<c>fileAssociations.html</c>).</summary>
    [ObservableProperty]
    public partial bool AssociateHtml { get; set; }

    /// <summary>"Use Folio for LaTeX files" (<c>fileAssociations.latex</c>).</summary>
    [ObservableProperty]
    public partial bool AssociateLatex { get; set; }

    /// <summary>"Use Folio for text and config files" (<c>fileAssociations.text</c>).</summary>
    [ObservableProperty]
    public partial bool AssociateText { get; set; }

    /// <summary>"Open with Folio" for folders (<c>fileAssociations.folders</c>).</summary>
    [ObservableProperty]
    public partial bool AssociateFolders { get; set; }

    /// <summary>"Check for updates when Folio starts" (<c>updates.checkOnStartup</c>).</summary>
    [ObservableProperty]
    public partial bool CheckForUpdatesOnStartup { get; set; }

    /// <summary>Why Done could not write the settings, or null.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasSaveError))]
    public partial string? SaveError { get; private set; }

    /// <param name="defaultApp">"Make Folio the default" (ADR 0735): its button shows while associations are on; null hides it.</param>
    public WelcomeViewModel(SettingsStore store, WelcomeInstallInfo install, Integration.DefaultAppViewModel? defaultApp = null)
    {
        DefaultApp = defaultApp;
        _store = store ?? throw new ArgumentNullException(nameof(store));
        Install = install ?? throw new ArgumentNullException(nameof(install));
        FolioSettings current = store.Current;
        AddToPath = current.Shell.FolioOnPath;
        AssociateMarkdown = current.FileAssociations.Markdown;
        AssociateHtml = current.FileAssociations.Html;
        AssociateLatex = current.FileAssociations.Latex;
        AssociateText = current.FileAssociations.Text;
        AssociateFolders = current.FileAssociations.Folders;
        CheckForUpdatesOnStartup = current.Updates.CheckOnStartup;
        DoneCommand = new RelayCommand(Done);
    }

    /// <summary>"Make Folio the default" (ADR 0735), or null.</summary>
    public Integration.DefaultAppViewModel? DefaultApp { get; }

    /// <summary>
    /// True when the "Make Folio the default" button shows: the saved settings associate a type (the registration exists once
    /// Done applied them; ticking a box here writes nothing yet).
    /// </summary>
    public bool ShowsMakeDefault => DefaultApp is { HasAssociations: true };

    /// <summary>What was installed, and where.</summary>
    public WelcomeInstallInfo Install { get; }

    /// <summary>The install folder.</summary>
    public string InstallFolder => Install.InstallRoot;

    /// <summary>The folder "Add the folio command to my PATH" adds.</summary>
    public string CommandFolder => Install.CommandFolder;

    /// <summary>The Start menu entry.</summary>
    public string StartMenuShortcut => Install.StartMenuShortcut;

    /// <summary>Where updates come from, as shown.</summary>
    public string UpdateSource => Install.UpdateSource.AbsoluteUri;

    /// <summary>True when the window describes a simulated install (test hook).</summary>
    public bool IsSimulated => Install.Simulated;

    /// <summary>Applies the choices (writes settings.json) and asks the view to close. On a write failure the window stays open with <see cref="SaveError"/>.</summary>
    public IRelayCommand DoneCommand { get; }

    /// <summary>True once <see cref="DoneCommand"/> succeeded.</summary>
    public bool Applied { get; private set; }

    public bool HasSaveError => SaveError is not null;

    /// <summary>Raised after <see cref="DoneCommand"/> succeeded; the view closes.</summary>
    public event EventHandler? CloseRequested;

    /// <summary>The settings Done writes, from <paramref name="settings"/> and the choices (pure).</summary>
    public FolioSettings ApplyChoices(FolioSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        return settings with
        {
            Shell = settings.Shell with { FolioOnPath = AddToPath },
            FileAssociations = settings.FileAssociations with { Markdown = AssociateMarkdown, Html = AssociateHtml, Latex = AssociateLatex, Text = AssociateText, Folders = AssociateFolders },
            Updates = settings.Updates with { CheckOnStartup = CheckForUpdatesOnStartup },
        };
    }

    private void Done()
    {
        SettingsUpdateResult result = _store.Update(ApplyChoices);
        if (!result.Success)
        {
            SaveError = result.Error;
            return;
        }

        SaveError = null;
        Applied = true;
        CloseRequested?.Invoke(this, EventArgs.Empty);
    }
}
