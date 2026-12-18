using Folio.Core.Settings;

namespace Folio.Core.Integration;

/// <summary>
/// One kind of file Folio can be associated with: its ProgID, the type's name, its extensions and the file name of its
/// icon in the app's <c>Assets</c> folder (ADR 0730).
/// </summary>
public sealed record FileTypeRegistration(string ProgId, string TypeName, IReadOnlyList<string> Extensions, string IconFile);

/// <summary>One registry value Folio owns for a file type.</summary>
public sealed record RegistryEntry(string Key, string? Name, RegistryData Data);

/// <summary>
/// Per-user file associations and "Open with Folio" (SPEC 5.9, ADR 0720). Everything lives under
/// <c>HKCU\Software\Classes</c> (relative to the <see cref="IRegistryAccess"/> root); nothing under HKLM and never
/// <c>UserChoice</c>. For each enabled type Folio writes:
/// <list type="bullet">
/// <item>its ProgID (<c>Folio.Markdown</c>, <c>Folio.Html</c>, <c>Folio.Latex</c>, <c>Folio.Text</c>): type name, the type's own icon (<c>Assets\&lt;type&gt;.ico</c>
/// beside the exe) and the open command;</item>
/// <item><c>.ext\OpenWithProgids\&lt;ProgID&gt;</c> (REG_NONE), so Folio appears in Explorer's "Open with" list and in
/// Windows' default-apps choice. The extension's default value is never written: Folio never makes itself the default;
/// the user picks it in Windows (Windows 11 protects that choice);</item>
/// <item><c>SystemFileAssociations\.ext\shell\Folio.Open</c>: an "Open with Folio" context-menu verb that works whatever
/// the default app is;</item>
/// <item>Folio as a capable application (Default Programs, ADR 0735): <c>Software\RegisteredApplications\Folio</c> =
/// <c>Software\Folio\Capabilities</c>, whose values name the app (<c>ApplicationName</c>, <c>ApplicationDescription</c>,
/// <c>ApplicationIcon</c>) and whose <c>FileAssociations</c> subkey maps each enabled extension to its ProgID. That makes
/// Folio a candidate on Windows Settings' Default apps page, which <c>ms-settings:defaultapps?registeredAppUser=Folio</c>
/// opens; the user still makes the choice there.</item>
/// </list>
/// Separately, when <see cref="FileAssociationSettings.Folders"/> is on, an "Open with Folio" verb for folders
/// (<see cref="FolderVerbKey"/>, <see cref="FolderBackgroundVerbKey"/>; ADR 0737).
/// Unregistering deletes Folio's ProgID and verb keys and its <c>OpenWithProgids</c> value, then removes the keys on the
/// way up only if they are now completely empty (no values, no subkeys). Values and keys of other apps are never touched.
/// The capable-app entries go when the last type is unregistered.
/// <para>
/// Versioning: <see cref="IsRegistered"/> compares every value Folio owns, so a registration written by an older Folio
/// (without the type icons of ADR 0730, or without the capabilities of ADR 0735) is not current, and the next
/// <see cref="Apply"/> (after-update hook or settings follower) writes what is missing.
/// </para>
/// </summary>
public static class FileAssociations
{
    /// <summary>Per-user classes, relative to the HKCU root.</summary>
    public const string ClassesKey = @"Software\Classes";

    /// <summary>The context-menu verb's key name under <c>shell</c>.</summary>
    public const string VerbKeyName = "Folio.Open";

    /// <summary>The context-menu text.</summary>
    public const string VerbText = "Open with Folio";

    public static FileTypeRegistration Markdown { get; } = new("Folio.Markdown", "Markdown document", [".md", ".markdown"], "Markdown.ico");

    public static FileTypeRegistration Html { get; } = new("Folio.Html", "HTML document", [".html", ".htm"], "Html.ico");

    /// <summary>LaTeX (ADR 0828): back after ADR 0200 removed it; <c>.tex</c> only (no <c>.latex</c>: Folio opens what the viewer renders).</summary>
    public static FileTypeRegistration Latex { get; } = new("Folio.Latex", "LaTeX document", [".tex"], "Latex.ico");

    /// <summary>
    /// Text and config files (ADR 0839): plain text, logs and common config/data formats. <c>.yml</c> rides with <c>.yaml</c>.
    /// Scripts and other text Windows runs on double-click (<c>.bat .cmd .ps1 .vbs .js .reg</c>), <c>.rtf .url .svg .env</c> and
    /// key/certificate files are deliberately not here: Folio opens them from inside the app but never joins their Explorer menus.
    /// </summary>
    public static FileTypeRegistration Text { get; } = new("Folio.Text", "Text document", [".txt", ".log", ".json", ".yaml", ".yml", ".toml", ".ini", ".xml"], "Text.ico");

    /// <summary>Every type Folio can register, in a fixed order.</summary>
    public static IReadOnlyList<FileTypeRegistration> All { get; } = [Markdown, Html, Latex, Text];

    /// <summary>Per-user registered applications (Default Programs), relative to the HKCU root.</summary>
    public const string RegisteredApplicationsKey = @"Software\RegisteredApplications";

    /// <summary>
    /// Folio's name under <see cref="RegisteredApplicationsKey"/>, and its <c>ApplicationName</c>: what
    /// <c>ms-settings:defaultapps?registeredAppUser=</c> takes (ADR 0735).
    /// </summary>
    public const string RegisteredAppName = "Folio";

    /// <summary>Folio's own per-user key; holds only <see cref="CapabilitiesKey"/>.</summary>
    public const string AppKey = @"Software\Folio";

    /// <summary>The capabilities key the <see cref="RegisteredApplicationsKey"/> value points at (a path from the hive root).</summary>
    public const string CapabilitiesKey = AppKey + @"\Capabilities";

    /// <summary>Extension to ProgID map of the capabilities.</summary>
    public const string CapabilityAssociationsKey = CapabilitiesKey + @"\FileAssociations";

    /// <summary>The description Windows shows for Folio (required: without it Folio is not listed).</summary>
    public const string ApplicationDescription = "View and edit Markdown, HTML, LaTeX and text files, live as they change.";

    /// <summary><c>"&lt;exe&gt;" "%1"</c>: the exe always quoted (install paths contain spaces), the file as one argument.</summary>
    public static string OpenCommand(string exePath) => Quote(exePath) + " \"%1\"";

    /// <summary><c>"&lt;exe&gt;",0</c>: the first icon of the exe.</summary>
    public static string IconReference(string exePath) => Quote(exePath) + ",0";

    /// <summary>The folder beside the exe that holds the file-type icons.</summary>
    public const string AssetsFolder = "Assets";

    /// <summary>
    /// <c>"&lt;exe folder&gt;\Assets\&lt;icon&gt;",0</c>: the type's own icon file, shipped beside the exe (ADR 0730).
    /// Velopack keeps the exe in <c>current\</c>, so the path stays valid across updates.
    /// </summary>
    public static string TypeIconReference(FileTypeRegistration type, string exePath)
    {
        ArgumentNullException.ThrowIfNull(type);
        ArgumentException.ThrowIfNullOrEmpty(exePath);
        int slash = exePath.LastIndexOf('\\');
        if (slash <= 0)
        {
            throw new ArgumentException("The exe path must be a full Windows path.", nameof(exePath));
        }

        return Quote(exePath[..slash] + "\\" + AssetsFolder + "\\" + type.IconFile) + ",0";
    }

    /// <summary>The values Folio owns for <paramref name="type"/> when it is registered for <paramref name="exePath"/>.</summary>
    public static IReadOnlyList<RegistryEntry> EntriesFor(FileTypeRegistration type, string exePath)
    {
        ArgumentNullException.ThrowIfNull(type);
        ArgumentException.ThrowIfNullOrEmpty(exePath);
        string progId = ProgIdKey(type);
        var entries = new List<RegistryEntry>
        {
            new(progId, null, RegistryData.String(type.TypeName)),
            new(progId, "FriendlyTypeName", RegistryData.String(type.TypeName)),
            new(progId + @"\DefaultIcon", null, RegistryData.String(TypeIconReference(type, exePath))),
            new(progId + @"\shell\open\command", null, RegistryData.String(OpenCommand(exePath))),
        };
        foreach (string extension in type.Extensions)
        {
            entries.Add(new RegistryEntry(OpenWithProgidsKey(extension), type.ProgId, RegistryData.Empty));
            string verb = VerbKey(extension);
            entries.Add(new RegistryEntry(verb, null, RegistryData.String(VerbText)));
            entries.Add(new RegistryEntry(verb, "Icon", RegistryData.String(IconReference(exePath))));
            entries.Add(new RegistryEntry(verb + @"\command", null, RegistryData.String(OpenCommand(exePath))));
            entries.Add(new RegistryEntry(CapabilityAssociationsKey, extension, RegistryData.String(type.ProgId)));
        }

        entries.AddRange(ApplicationEntries(exePath));
        return entries;
    }

    /// <summary>
    /// The capable-app values every registered type shares (ADR 0735): the <see cref="RegisteredApplicationsKey"/> value
    /// and the capabilities' name, description and icon.
    /// </summary>
    public static IReadOnlyList<RegistryEntry> ApplicationEntries(string exePath) =>
    [
        new(RegisteredApplicationsKey, RegisteredAppName, RegistryData.String(CapabilitiesKey)),
        new(CapabilitiesKey, "ApplicationName", RegistryData.String(RegisteredAppName)),
        new(CapabilitiesKey, "ApplicationDescription", RegistryData.String(ApplicationDescription)),
        new(CapabilitiesKey, "ApplicationIcon", RegistryData.String(IconReference(exePath))),
    ];

    /// <summary>Writes every value of <paramref name="type"/> that is missing or different. True when anything was written.</summary>
    public static bool Register(IRegistryAccess registry, FileTypeRegistration type, string exePath)
    {
        ArgumentNullException.ThrowIfNull(registry);
        bool changed = false;
        foreach (RegistryEntry entry in EntriesFor(type, exePath))
        {
            if (registry.GetValue(entry.Key, entry.Name) != entry.Data)
            {
                registry.SetValue(entry.Key, entry.Name, entry.Data);
                changed = true;
            }
        }

        return changed;
    }

    /// <summary>Removes everything <see cref="Register"/> writes for <paramref name="type"/>. True when anything was removed.</summary>
    public static bool Unregister(IRegistryAccess registry, FileTypeRegistration type)
    {
        ArgumentNullException.ThrowIfNull(registry);
        ArgumentNullException.ThrowIfNull(type);
        bool changed = registry.DeleteKeyTree(ProgIdKey(type));
        foreach (string extension in type.Extensions)
        {
            string openWith = OpenWithProgidsKey(extension);
            changed |= registry.DeleteValue(openWith, type.ProgId);
            changed |= PruneEmpty(registry, openWith);

            string verb = VerbKey(extension);
            changed |= registry.DeleteKeyTree(verb);
            changed |= PruneEmpty(registry, Parent(verb)); // ...\shell, then ...\.ext, then SystemFileAssociations

            // Only Folio's own mapping: a value naming another ProgID is not Folio's to remove.
            if (registry.GetValue(CapabilityAssociationsKey, extension) == RegistryData.String(type.ProgId))
            {
                changed |= registry.DeleteValue(CapabilityAssociationsKey, extension);
            }
        }

        changed |= UnregisterApplicationIfUnused(registry);
        return changed;
    }

    /// <summary>
    /// Removes the capable-app registration (ADR 0735) once no type is left in its <c>FileAssociations</c>: the
    /// capabilities key, Folio's <see cref="RegisteredApplicationsKey"/> value (only when it still points at Folio's
    /// capabilities) and then <see cref="AppKey"/> and <see cref="RegisteredApplicationsKey"/> if they are now empty.
    /// </summary>
    private static bool UnregisterApplicationIfUnused(IRegistryAccess registry)
    {
        if (registry.KeyExists(CapabilityAssociationsKey) && !registry.IsKeyEmpty(CapabilityAssociationsKey))
        {
            return false;
        }

        bool changed = registry.DeleteKeyTree(CapabilitiesKey);
        if (registry.GetValue(RegisteredApplicationsKey, RegisteredAppName) == RegistryData.String(CapabilitiesKey))
        {
            changed |= registry.DeleteValue(RegisteredApplicationsKey, RegisteredAppName);
        }

        foreach (string key in new[] { AppKey, RegisteredApplicationsKey })
        {
            if (registry.IsKeyEmpty(key))
            {
                changed |= registry.DeleteKeyTree(key);
            }
        }

        return changed;
    }

    /// <summary>True when every value of <paramref name="type"/> is present for <paramref name="exePath"/>.</summary>
    public static bool IsRegistered(IRegistryAccess registry, FileTypeRegistration type, string exePath)
    {
        ArgumentNullException.ThrowIfNull(registry);
        return EntriesFor(type, exePath).All(e => registry.GetValue(e.Key, e.Name) == e.Data);
    }

    /// <summary>"Open with Folio" when a folder is right-clicked: <c>Directory\shell\Folio.Open</c> (ADR 0737).</summary>
    public const string FolderVerbKey = ClassesKey + @"\Directory\shell\" + VerbKeyName;

    /// <summary>
    /// "Open with Folio" when the empty area inside a folder is right-clicked: <c>Directory\Background\shell\Folio.Open</c>
    /// (ADR 0737).
    /// </summary>
    public const string FolderBackgroundVerbKey = ClassesKey + @"\Directory\Background\shell\" + VerbKeyName;

    /// <summary>
    /// <c>"&lt;exe&gt;" "%V"</c>: the background verb's command. <c>%V</c> is the folder whose background was clicked
    /// (<c>%1</c> is not set for a background menu). For a drive root it is <c>C:\</c>, so the command line ends in
    /// <c>"C:\"</c>, which the C runtime splits as <c>C:"</c>; <c>CommandLineParser</c> reads that one form back as the
    /// drive root (ADR 0737).
    /// </summary>
    public static string FolderBackgroundCommand(string exePath) => Quote(exePath) + " \"%V\"";

    /// <summary>
    /// The values Folio owns for the folder verbs when they point at <paramref name="exePath"/>: for each of
    /// <see cref="FolderVerbKey"/> and <see cref="FolderBackgroundVerbKey"/> the text, the exe's icon and the command. No
    /// ProgID, no <c>OpenWithProgids</c> and no Default apps capability: a folder is not a file type.
    /// </summary>
    public static IReadOnlyList<RegistryEntry> FolderEntries(string exePath)
    {
        ArgumentException.ThrowIfNullOrEmpty(exePath);
        return
        [
            new(FolderVerbKey, null, RegistryData.String(VerbText)),
            new(FolderVerbKey, "Icon", RegistryData.String(IconReference(exePath))),
            new(FolderVerbKey + @"\command", null, RegistryData.String(OpenCommand(exePath))),
            new(FolderBackgroundVerbKey, null, RegistryData.String(VerbText)),
            new(FolderBackgroundVerbKey, "Icon", RegistryData.String(IconReference(exePath))),
            new(FolderBackgroundVerbKey + @"\command", null, RegistryData.String(FolderBackgroundCommand(exePath))),
        ];
    }

    /// <summary>Writes every folder-verb value that is missing or different. True when anything was written.</summary>
    public static bool RegisterFolders(IRegistryAccess registry, string exePath)
    {
        ArgumentNullException.ThrowIfNull(registry);
        bool changed = false;
        foreach (RegistryEntry entry in FolderEntries(exePath))
        {
            if (registry.GetValue(entry.Key, entry.Name) != entry.Data)
            {
                registry.SetValue(entry.Key, entry.Name, entry.Data);
                changed = true;
            }
        }

        return changed;
    }

    /// <summary>
    /// Removes the two <c>Folio.Open</c> verb keys, then <c>shell</c>, <c>Background</c> and <c>Directory</c> on the way up
    /// only while they are completely empty. Other apps' folder verbs and the <c>shell</c> key's own values (a default verb)
    /// are never touched. True when anything was removed.
    /// </summary>
    public static bool UnregisterFolders(IRegistryAccess registry)
    {
        ArgumentNullException.ThrowIfNull(registry);
        // Background first: its parents include Directory, which the item verb's pruning reaches last.
        bool changed = registry.DeleteKeyTree(FolderBackgroundVerbKey);
        changed |= PruneEmpty(registry, Parent(FolderBackgroundVerbKey)); // ...\Background\shell, ...\Background, Directory
        changed |= registry.DeleteKeyTree(FolderVerbKey);
        changed |= PruneEmpty(registry, Parent(FolderVerbKey)); // ...\Directory\shell, then Directory
        return changed;
    }

    /// <summary>True when every folder-verb value is present for <paramref name="exePath"/>.</summary>
    public static bool AreFoldersRegistered(IRegistryAccess registry, string exePath)
    {
        ArgumentNullException.ThrowIfNull(registry);
        return FolderEntries(exePath).All(e => registry.GetValue(e.Key, e.Name) == e.Data);
    }

    /// <summary>
    /// Registers the types the settings enable and unregisters the others; adds or removes the folder verbs
    /// (<see cref="FileAssociationSettings.Folders"/>). True when anything changed.
    /// </summary>
    public static bool Apply(IRegistryAccess registry, FileAssociationSettings settings, string exePath)
    {
        ArgumentNullException.ThrowIfNull(settings);
        bool folders = settings.Folders ? RegisterFolders(registry, exePath) : UnregisterFolders(registry);
        return ApplyTypes(registry, settings, exePath) | folders;
    }

    private static bool ApplyTypes(IRegistryAccess registry, FileAssociationSettings settings, string exePath)
    {
        // Enabled types first, so switching from one type to the other never removes and rewrites the shared capable-app
        // entries (ADR 0735): they go only when no type is left.
        bool changed = false;
        foreach (FileTypeRegistration type in All.Where(t => IsEnabled(settings, t)))
        {
            changed |= Register(registry, type, exePath);
        }

        foreach (FileTypeRegistration type in All.Where(t => !IsEnabled(settings, t)))
        {
            changed |= Unregister(registry, type);
        }

        return changed;
    }

    /// <summary>Unregisters every type and the folder verbs (the uninstall hook). True when anything was removed.</summary>
    public static bool UnregisterAll(IRegistryAccess registry)
    {
        bool changed = UnregisterFolders(registry);
        foreach (FileTypeRegistration type in All)
        {
            changed |= Unregister(registry, type);
        }

        return changed;
    }

    /// <summary>True when <paramref name="settings"/> turn <paramref name="type"/> on.</summary>
    public static bool IsEnabled(FileAssociationSettings settings, FileTypeRegistration type)
    {
        ArgumentNullException.ThrowIfNull(settings);
        ArgumentNullException.ThrowIfNull(type);
        return ReferenceEquals(type, Markdown) ? settings.Markdown
            : ReferenceEquals(type, Html) ? settings.Html
            : ReferenceEquals(type, Latex) ? settings.Latex
            : ReferenceEquals(type, Text) ? settings.Text
            : throw new ArgumentException("Not one of FileAssociations.All.", nameof(type));
    }

    private static string ProgIdKey(FileTypeRegistration type) => ClassesKey + "\\" + type.ProgId;

    private static string OpenWithProgidsKey(string extension) => ClassesKey + "\\" + extension + @"\OpenWithProgids";

    private static string VerbKey(string extension) => ClassesKey + @"\SystemFileAssociations\" + extension + @"\shell\" + VerbKeyName;

    private static string Quote(string exePath)
    {
        ArgumentException.ThrowIfNullOrEmpty(exePath);
        if (exePath.Contains('"', StringComparison.Ordinal))
        {
            throw new ArgumentException("A Windows path cannot contain a quote.", nameof(exePath));
        }

        return "\"" + exePath + "\"";
    }

    private static string Parent(string key) => key[..key.LastIndexOf('\\')];

    /// <summary>Deletes <paramref name="key"/> and then its parents while they are empty, stopping at <see cref="ClassesKey"/>.</summary>
    private static bool PruneEmpty(IRegistryAccess registry, string key)
    {
        bool changed = false;
        while (key.Length > ClassesKey.Length && key.StartsWith(ClassesKey + "\\", StringComparison.OrdinalIgnoreCase))
        {
            if (!registry.IsKeyEmpty(key))
            {
                break;
            }

            changed |= registry.DeleteKeyTree(key);
            key = Parent(key);
        }

        return changed;
    }
}
