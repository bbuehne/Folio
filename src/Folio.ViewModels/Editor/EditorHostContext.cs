using System.Globalization;
using Folio.Core.Bridge.Protocol;
using Folio.Core.Preview;
using Folio.ViewModels.Commands;
using Folio.ViewModels.Focus;
using Folio.ViewModels.Shell;
using CoreSettings = Folio.Core.Settings.FolioSettings;
using WireEditorSettings = Folio.Core.Bridge.Protocol.EditorSettings;

namespace Folio.ViewModels.Editor;

/// <summary>
/// The app state every editor page receives in <c>bridge.hello</c> and later as <c>theme.changed</c> /
/// <c>settings.changed</c> (ARCHITECTURE 6.6). One instance per app, shared by every <see cref="BridgeSession"/>.
/// The shell feeds it (<see cref="UpdateTheme"/>, <see cref="UpdateSettings"/>); it never reads WPF itself, so it is
/// testable and survives a WinUI port.
/// </summary>
/// <remarks>Thread-safe: values are immutable records swapped atomically; events are raised on the updating thread.</remarks>
public sealed class EditorHostContext
{
    /// <summary>Font family of the editor until the settings schema has one (ADR 0130).</summary>
    public const string DefaultFontFamily = "'Cascadia Mono', Consolas, 'Courier New', monospace";

    /// <summary>Tab size and indentation fallback until the settings schema has them; the page detects indentation
    /// from the file first (ADR 0124).</summary>
    public const int DefaultTabSize = 4;

    private ThemeInfo _theme;
    private WireEditorSettings _settings;
    private double _zoom;
    private double _interfaceScale = 1.0;
    private CoreSettings _coreSettings;
    private bool _allowRemoteContent;
    private HtmlViewSettings _html;
    private readonly object _styleGate = new();
    private string _userCss = string.Empty;
    private bool _customCssEnabled;
    private string _customCss = string.Empty;
    private IReadOnlyList<ForwardedShortcut> _shortcuts;
    private readonly bool _holdTyping;

    /// <param name="theme">The theme in effect now.</param>
    /// <param name="settings">The settings in effect now.</param>
    /// <param name="commands">Command table; every command with a shortcut is forwarded by the page (ADR 0025, 0123), and changes are followed (ADR 0866).</param>
    /// <param name="locale">BCP 47 tag; null uses the current UI culture.</param>
    /// <param name="clipboard">The clipboard the host reads for paste-image (ADR 0244); null answers every paste-image request with an error.</param>
    /// <param name="holdTyping">The shell takes what is typed behind a command that takes the keyboard elsewhere
    /// (<see cref="BridgeSession.TypedAhead"/>, ADR 0887). A shell that does not must leave it off: the page would hold text nobody takes.</param>
    public EditorHostContext(ThemeInfo theme, CoreSettings settings, ICommandRegistry commands, string? locale = null, IClipboard? clipboard = null, bool holdTyping = false)
    {
        ArgumentNullException.ThrowIfNull(theme);
        ArgumentNullException.ThrowIfNull(settings);
        ArgumentNullException.ThrowIfNull(commands);
        _theme = theme;
        _coreSettings = settings;
        _settings = MapSettings(settings);
        _zoom = settings.Editor.Zoom;
        _allowRemoteContent = settings.Markdown.AllowRemoteContent;
        _html = new HtmlViewSettings(settings.Html.ScriptsEnabledByDefault, settings.Html.AllowRemoteContent);
        _customCssEnabled = settings.Markdown.CustomCss;
        _holdTyping = holdTyping;
        _shortcuts = EditorShortcuts.FromCommands(commands.Commands, holdTyping);
        commands.ShortcutsChanged += (_, _) => UpdateShortcuts(commands); // both live as long as the app
        Locale = string.IsNullOrEmpty(locale) ? CurrentLocale() : locale;
        Clipboard = clipboard;
    }

    /// <summary>Raised after <see cref="Theme"/> changed.</summary>
    public event EventHandler? ThemeChanged;

    /// <summary>Raised after <see cref="Settings"/> changed (only when the page-visible part changed).</summary>
    public event EventHandler? SettingsChanged;

    public ThemeInfo Theme => Volatile.Read(ref _theme);

    public WireEditorSettings Settings => Volatile.Read(ref _settings);

    /// <summary>The <c>editor.zoom</c> setting: the zoom of a view that has no saved view state.</summary>
    public double DefaultZoom => Volatile.Read(ref _zoom);

    /// <summary>
    /// The chords the page forwards as <c>command.invoke</c>, as they are now (ADR 0123, 0866). A new list replaces the old one when the
    /// user changes a shortcut, so two reads that give the same object are the same table. An entry without a command id says that the
    /// chord is the editor's (<see cref="EditorShortcuts.FromCommands"/>).
    /// </summary>
    public IReadOnlyList<ForwardedShortcut> ForwardedShortcuts => Volatile.Read(ref _shortcuts);

    /// <summary>Raised after <see cref="ForwardedShortcuts"/> changed: open pages get the new table (<c>shortcuts.changed</c>).</summary>
    public event EventHandler? ForwardedShortcutsChanged;

    private void UpdateShortcuts(ICommandRegistry commands)
    {
        IReadOnlyList<ForwardedShortcut> next = EditorShortcuts.FromCommands(commands.Commands, _holdTyping);
        if (!next.SequenceEqual(ForwardedShortcuts))
        {
            Volatile.Write(ref _shortcuts, next);
            ForwardedShortcutsChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    /// <summary>Whether the page may run <paramref name="commandId"/> with <paramref name="args"/>: only what the page itself sends, the
    /// commands of <see cref="ForwardedShortcuts"/>, Copy as Rich Text, Add Comment and Raw View (the note of ADR 0908), with no argument but the region a key came from (ADR 0025). The
    /// current table counts: a command that lost its shortcut is refused at once, also when the page has not heard of it yet.</summary>
    public bool PageMayInvoke(string commandId, IReadOnlyDictionary<string, string>? args) =>
        !string.IsNullOrEmpty(commandId)
        && (commandId is CommandIds.MarkdownCopyRichText or CommandIds.EditAddComment or CommandIds.ViewRaw || ForwardedShortcuts.Any(s => s.CommandId == commandId))
        && (args is null || args.Keys.All(key => key == FocusRegions.FromArgument));

    /// <summary>Whether text typed behind <paramref name="commandId"/> may come from the page: only what this host asked it to hold (ADR 0887).</summary>
    public bool HoldsTypingBehind(string commandId) => _holdTyping && EditorShortcuts.TakesKeyboard(commandId);

    public string Locale { get; }

    /// <summary>The shell's clipboard (UI thread only), or null when the host has none.</summary>
    public IClipboard? Clipboard { get; }

    /// <summary>The <c>bridge.hello</c> result (the endpoint fills in protocol version and build id).</summary>
    public HelloResult CreateHelloResult() => new()
    {
        ProtocolVersion = 0,
        BuildId = string.Empty,
        Theme = Theme,
        Settings = Settings,
        ForwardedShortcuts = ForwardedShortcuts,
        Locale = Locale,
        CustomCss = CustomCss.Length > 0 ? CustomCss : null,
    };

    /// <summary>
    /// The stylesheet the preview applies after its own (ADR 0271): the user's <c>preview.css</c> while the
    /// <c>markdown.customCss</c> setting is on and the file is usable; the empty string otherwise.
    /// </summary>
    public string CustomCss
    {
        get
        {
            lock (_styleGate)
            {
                return _customCss;
            }
        }
    }

    /// <summary>Raised after <see cref="CustomCss"/> changed.</summary>
    public event EventHandler? CustomCssChanged;

    /// <summary>The shell reports the user's stylesheet: at start and whenever the file changes (any thread).</summary>
    public void UpdateUserStyle(UserStyleSnapshot style)
    {
        ArgumentNullException.ThrowIfNull(style);
        bool changed;
        lock (_styleGate)
        {
            _userCss = style.Css;
            changed = RecomputeCustomCss();
        }

        if (changed)
        {
            CustomCssChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    private bool RecomputeCustomCss()
    {
        string next = _customCssEnabled ? _userCss : string.Empty;
        if (string.Equals(next, _customCss, StringComparison.Ordinal))
        {
            return false;
        }

        _customCss = next;
        return true;
    }

    public void UpdateTheme(ThemeInfo theme)
    {
        ArgumentNullException.ThrowIfNull(theme);
        ThemeInfo previous = Interlocked.Exchange(ref _theme, theme);
        if (previous != theme)
        {
            ThemeChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    /// <summary>The <c>markdown.allowRemoteContent</c> setting: remote images load in every preview (ADR 0234).</summary>
    public bool AllowRemoteContent => Volatile.Read(ref _allowRemoteContent);

    /// <summary>Raised after <see cref="AllowRemoteContent"/> changed.</summary>
    public event EventHandler? ContentSettingsChanged;

    /// <summary>Opens external preview links (http, https, mailto); null refuses them (ADR 0232). Set once by the shell.</summary>
    public IExternalLauncher? ExternalLauncher { get; init; }

    /// <summary>
    /// Asks before a link of an HTML document opens the browser or mail program (ADR 0857); null refuses every such link. Set once
    /// by the shell.
    /// </summary>
    public ExternalLinkConsent? LinkConsent { get; init; }

    /// <summary>The sites whose links HTML documents open without asking (<c>html.openLinksWithoutAsking</c>). Any thread.</summary>
    public IReadOnlyList<string> SitesOpenedWithoutAsking => Volatile.Read(ref _coreSettings).Html.OpenLinksWithoutAsking;

    /// <summary>
    /// Fetches remote chart and map data for documents whose remote content is allowed (folio-7aq.20, ADR 0310); null
    /// refuses all remote data. Owned by the shell. Set once.
    /// </summary>
    public Folio.Core.Preview.RemoteDataFetcher? RemoteData { get; init; }

    /// <summary>
    /// Fetches the remote images an HTML export embeds when the document's remote content is allowed (folio-u6y.2, ADR 0601):
    /// the same host fetcher as the preview's remote images (ADR 0407). Null: exports embed no remote image. Owned by the
    /// shell. Set once.
    /// </summary>
    public Folio.Core.Net.RemoteResourceProxy? RemoteImages { get; init; }

    /// <summary>
    /// The LaTeX engine and builds for the PDF view of <c>.tex</c> tabs (folio-7kw.4, ADR 0203); null when the shell has none (some
    /// tests): the PDF view then says LaTeX is not available. Owned by the shell. Set once.
    /// </summary>
    public Latex.LatexServices? Latex { get; init; }

    /// <summary>
    /// Watches the folders of the files served to a rendered view, by stamps: what the isolated HTML view loaded (folio-7kw.9, ADR 0402
    /// addendum) and the data files of a Markdown document's charts (folio-dw5, ADR 0310 addendum). Null when the shell has none (some
    /// tests): the views then follow only the document. Owned by the shell. Set once.
    /// </summary>
    public IFolderEntryWatcher? ServedFiles { get; init; }

    /// <summary>Opens local preview links in Folio; null refuses them (ADR 0232). Set by the shell once the app exists.</summary>
    public IDocumentLinkOpener? LinkOpener { get; set; }

    /// <summary>The <c>html.*</c> settings the isolated HTML view follows (SPEC 5.6, ADR 0404, 0405).</summary>
    public HtmlViewSettings Html => Volatile.Read(ref _html);

    /// <summary>Raised after <see cref="Html"/> changed.</summary>
    public event EventHandler? HtmlSettingsChanged;

    public void UpdateSettings(CoreSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        var html = new HtmlViewSettings(settings.Html.ScriptsEnabledByDefault, settings.Html.AllowRemoteContent);
        if (Interlocked.Exchange(ref _html, html) != html)
        {
            HtmlSettingsChanged?.Invoke(this, EventArgs.Empty);
        }

        if (Interlocked.Exchange(ref _allowRemoteContent, settings.Markdown.AllowRemoteContent) != settings.Markdown.AllowRemoteContent)
        {
            ContentSettingsChanged?.Invoke(this, EventArgs.Empty);
        }

        bool cssChanged;
        lock (_styleGate)
        {
            _customCssEnabled = settings.Markdown.CustomCss;
            cssChanged = RecomputeCustomCss();
        }

        if (cssChanged)
        {
            CustomCssChanged?.Invoke(this, EventArgs.Empty);
        }

        Volatile.Write(ref _zoom, settings.Editor.Zoom);
        Volatile.Write(ref _coreSettings, settings);
        PublishSettings();
    }

    /// <summary>The effective interface scale (ADR 0734) the pages draw their own bars at. Any thread.</summary>
    public double InterfaceScale => Volatile.Read(ref _interfaceScale);

    /// <summary>
    /// The shell reports the effective interface scale (<c>display.interfaceScale</c> times the Windows text size, ADR 0734):
    /// at start and whenever it changes. Pages get it in <c>settings.changed</c>. Any thread.
    /// </summary>
    public void UpdateInterfaceScale(double scale)
    {
        if (!double.IsFinite(scale) || scale <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(scale), scale, "The interface scale must be a positive number.");
        }

        Volatile.Write(ref _interfaceScale, scale);
        PublishSettings();
    }

    private void PublishSettings()
    {
        WireEditorSettings next = MapSettings(Volatile.Read(ref _coreSettings), Volatile.Read(ref _interfaceScale));
        WireEditorSettings previous = Interlocked.Exchange(ref _settings, next);
        if (previous != next)
        {
            SettingsChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    /// <summary>The page's settings from Core's (ADR 0050). Font family, tab size and insert-spaces are not in the
    /// settings schema yet and use the defaults above. <paramref name="interfaceScale"/> is the effective interface scale (ADR 0734).</summary>
    public static WireEditorSettings MapSettings(CoreSettings settings, double interfaceScale = 1.0)
    {
        ArgumentNullException.ThrowIfNull(settings);
        return new WireEditorSettings
        {
            WordWrap = settings.Editor.WordWrap,
            Minimap = settings.Editor.Minimap,
            LineNumbers = settings.Editor.LineNumbers,
            FontFamily = DefaultFontFamily,
            FontSize = settings.Editor.FontSize,
            TabSize = DefaultTabSize,
            InsertSpaces = true,
            PreviewThresholdBytes = settings.LargeFile.PreviewThresholdBytes,
            DefaultZoom = settings.Editor.Zoom,
            InterfaceScale = interfaceScale,
            ChangeMarks = settings.Editor.ChangeMarks,
        };
    }

    private static string CurrentLocale()
    {
        string name = CultureInfo.CurrentUICulture.Name;
        return string.IsNullOrEmpty(name) ? "en-US" : name;
    }
}

/// <summary>The <c>html.*</c> settings (SPEC 5.6): whether scripts run by default and whether remote content loads everywhere.</summary>
public sealed record HtmlViewSettings(bool ScriptsEnabledByDefault, bool AllowRemoteContent);

/// <summary>
/// Translates the command registry's gestures (ADR 0064: <c>Ctrl+Shift+S</c>) to the page's chord format
/// (ADR 0123: <c>[Ctrl+][Alt+][Shift+]&lt;KeyboardEvent.code&gt;</c>, for example <c>Ctrl+Shift+KeyS</c>). For a Mac <c>Win+</c>, its
/// Control key, can come after them (ADR 0871).
/// </summary>
public static class EditorShortcuts
{
    private static readonly Dictionary<string, string> NamedCodes = new(StringComparer.Ordinal)
    {
        ["Tab"] = "Tab",
        ["Enter"] = "Enter",
        ["Escape"] = "Escape",
        ["Space"] = "Space",
        ["Backspace"] = "Backspace",
        ["Delete"] = "Delete",
        ["Insert"] = "Insert",
        ["Home"] = "Home",
        ["End"] = "End",
        ["PageUp"] = "PageUp",
        ["PageDown"] = "PageDown",
        ["Up"] = "ArrowUp",
        ["Down"] = "ArrowDown",
        ["Left"] = "ArrowLeft",
        ["Right"] = "ArrowRight",
        // WPF maps both to OemPlus, the "=/+" key (KeyboardEvent.code "Equal").
        ["Plus"] = "Equal",
        ["Equals"] = "Equal",
        ["Minus"] = "Minus",
        ["Comma"] = "Comma",
        ["Period"] = "Period",
        ["Slash"] = "Slash",
        ["Backslash"] = "Backslash",
        ["Semicolon"] = "Semicolon",
        ["Quote"] = "Quote",
        ["Backquote"] = "Backquote",
        ["OpenBracket"] = "BracketLeft",
        ["CloseBracket"] = "BracketRight",
    };

    /// <summary>
    /// The keys that zoom by themselves in a page and in the isolated views, by the command whose default shortcut they go with
    /// (SPEC 5.2, ADR 0123, 0734): the shortcut's own chord first, then the number pad and Shift variants.
    /// </summary>
    internal static IReadOnlyDictionary<string, string[]> ZoomChords { get; } = new Dictionary<string, string[]>(StringComparer.Ordinal)
    {
        [CommandIds.ViewZoomIn] = ["Ctrl+Equal", "Ctrl+Shift+Equal", "Ctrl+NumpadAdd"],
        [CommandIds.ViewZoomOut] = ["Ctrl+Minus", "Ctrl+NumpadSubtract"],
        [CommandIds.ViewZoomReset] = ["Ctrl+Digit0", "Ctrl+Numpad0"],
    };

    /// <summary>
    /// The commands that always give another tab or window the keyboard, at once (ADR 0887). Not Next Tab, Close and the like: with one tab,
    /// or after a question to the user, the keyboard stays or goes elsewhere.
    /// </summary>
    internal static bool TakesKeyboard(string commandId) =>
        commandId is CommandIds.FileNew or CommandIds.AppQuickOpen or CommandIds.AppCommandPalette;

    /// <summary>True while <paramref name="command"/> has the shortcut it ships with; only then do its other zoom keys work too (ADR 0866).</summary>
    public static bool HasDefaultShortcut(FolioCommand command)
    {
        ArgumentNullException.ThrowIfNull(command);
        return Gesture.Same(command.Shortcut, command.DefaultGesture);
    }

    /// <summary>
    /// The forwarded table for <paramref name="commands"/>: every command whose shortcut has Ctrl or Alt, or is a
    /// function key (on a Mac also Control). Bare keys and Shift-only chords are typing and stay with Monaco; Windows-key chords belong
    /// to the OS and are never intercepted by the page. When the user moved or removed the shortcut of a zoom command, the page's own zoom keys
    /// for it are listed without a command id, so the page leaves them to the editor (ADR 0866).
    /// </summary>
    /// <param name="holdTyping">Marks the commands that take the keyboard elsewhere, so the page holds what is typed behind them (ADR 0887).</param>
    public static IReadOnlyList<ForwardedShortcut> FromCommands(IEnumerable<FolioCommand> commands, bool holdTyping = false)
    {
        ArgumentNullException.ThrowIfNull(commands);
        var result = new List<ForwardedShortcut>();
        var released = new List<string>();
        foreach (FolioCommand command in commands)
        {
            if (command.Shortcut is { } gesture && ToChord(gesture, command.Platform) is { } chord)
            {
                result.Add(new ForwardedShortcut { Chord = chord, CommandId = command.Id, HoldTyping = holdTyping && TakesKeyboard(command.Id) ? true : null });
            }

            if (ZoomChords.TryGetValue(command.Id, out string[]? zoom) && !HasDefaultShortcut(command))
            {
                released.AddRange(zoom);
            }
        }

        result.AddRange(released.Where(chord => result.All(s => s.Chord != chord)).ToArray()
            .Select(chord => new ForwardedShortcut { Chord = chord, CommandId = string.Empty }));

        return result;
    }

    /// <summary>The page chord for a canonical gesture, or null when the page must not forward it.</summary>
    public static string? ToChord(string gesture, ShortcutPlatform platform = ShortcutPlatform.Windows)
    {
        if (!Gesture.IsValid(gesture))
        {
            return null;
        }

        string[] parts = gesture.Split('+');
        string key = parts[^1];
        bool ctrl = false, alt = false, shift = false, win = false;
        foreach (string modifier in parts[..^1])
        {
            switch (modifier)
            {
                case "Ctrl": ctrl = true; break;
                case "Alt": alt = true; break;
                case "Shift": shift = true; break;
                default: // Win
                    if (platform != ShortcutPlatform.Mac) return null;
                    win = true;
                    break;
            }
        }

        string? code = KeyCode(key);
        bool functionKey = key.Length > 1 && key[0] == 'F' && char.IsAsciiDigit(key[1]);
        if (code is null || (!ctrl && !alt && !win && !functionKey))
        {
            return null;
        }

        return $"{(ctrl ? "Ctrl+" : "")}{(alt ? "Alt+" : "")}{(shift ? "Shift+" : "")}{(win ? "Win+" : "")}{code}";
    }

    private static string? KeyCode(string key)
    {
        if (key.Length == 1)
        {
            return char.IsAsciiLetterUpper(key[0]) ? "Key" + key : char.IsAsciiDigit(key[0]) ? "Digit" + key : null;
        }

        if (key[0] == 'F' && char.IsAsciiDigit(key[1]))
        {
            return key;
        }

        return NamedCodes.GetValueOrDefault(key);
    }
}
