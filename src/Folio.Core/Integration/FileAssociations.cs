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
/// <item>its ProgID (<c>Folio.Markdown</c>, <c>Folio.Html</c>): type name, the type's own icon (<c>Assets\&lt;type&gt;.ico</c>
/// beside the exe) and the open command;</item>
/// <item><c>.ext\OpenWithProgids\&lt;ProgID&gt;</c> (REG_NONE), so Folio appears in Explorer's "Open with" list and in
/// Windows' default-apps choice. The extension's default value is never written: Folio never makes itself the default;
/// the user picks it in Windows (Windows 11 protects that choice);</item>
/// <item><c>SystemFileAssociations\.ext\shell\Folio.Open</c>: an "Open with Folio" context-menu verb that works whatever
/// the default app is.</item>
/// </list>
/// Unregistering deletes Folio's ProgID and verb keys and its <c>OpenWithProgids</c> value, then removes the keys on the
/// way up only if they are now completely empty (no values, no subkeys). Values and keys of other apps are never touched.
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

    /// <summary>Every type Folio can register, in a fixed order.</summary>
    public static IReadOnlyList<FileTypeRegistration> All { get; } = [Markdown, Html];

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
        }

        return entries;
    }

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
        }

        return changed;
    }

    /// <summary>True when every value of <paramref name="type"/> is present for <paramref name="exePath"/>.</summary>
    public static bool IsRegistered(IRegistryAccess registry, FileTypeRegistration type, string exePath)
    {
        ArgumentNullException.ThrowIfNull(registry);
        return EntriesFor(type, exePath).All(e => registry.GetValue(e.Key, e.Name) == e.Data);
    }

    /// <summary>Registers the types the settings enable and unregisters the others. True when anything changed.</summary>
    public static bool Apply(IRegistryAccess registry, FileAssociationSettings settings, string exePath)
    {
        ArgumentNullException.ThrowIfNull(settings);
        bool changed = false;
        changed |= settings.Markdown ? Register(registry, Markdown, exePath) : Unregister(registry, Markdown);
        changed |= settings.Html ? Register(registry, Html, exePath) : Unregister(registry, Html);
        return changed;
    }

    /// <summary>Unregisters every type (the uninstall hook). True when anything was removed.</summary>
    public static bool UnregisterAll(IRegistryAccess registry)
    {
        bool changed = false;
        foreach (FileTypeRegistration type in All)
        {
            changed |= Unregister(registry, type);
        }

        return changed;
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
