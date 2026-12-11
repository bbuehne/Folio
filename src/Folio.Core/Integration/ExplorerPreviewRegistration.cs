namespace Folio.Core.Integration;

/// <summary>What applying the Explorer preview registration did.</summary>
/// <param name="Changed">Something was written or removed.</param>
/// <param name="Registered">The extensions whose preview handler is Folio's after the call.</param>
/// <param name="Blocked">Extensions left alone because another per-user preview handler is registered for them.</param>
public sealed record ExplorerPreviewResult(bool Changed, IReadOnlyList<string> Registered, IReadOnlyList<string> Blocked)
{
    public static ExplorerPreviewResult Nothing { get; } = new(false, [], []);
}

/// <summary>
/// The per-user registration of Folio's Explorer preview pane handler for Markdown (folio-4x5.4, ADR 0736), relative to the
/// HKCU root of an <see cref="IRegistryAccess"/>:
/// <list type="bullet">
/// <item><c>Software\Classes\CLSID\{clsid}</c>: name, <c>DisplayName</c>, and <c>LocalServer32</c> =
/// <c>"&lt;root&gt;\current\Folio.PreviewHandler.exe"</c>, an out-of-process COM server (never <c>InprocServer32</c>: no
/// Folio code is ever loaded into Explorer or prevhost);</item>
/// <item><c>Software\Classes\.md\ShellEx\{8895b1c6-b41f-4c1c-a562-0d564250836f}</c> (and <c>.markdown</c>) = the CLSID:
/// the preview handler of the extension;</item>
/// <item><c>Software\Microsoft\Windows\CurrentVersion\PreviewHandlers</c>, value <c>{clsid}</c> = the name (the list
/// Windows enumerates).</item>
/// </list>
/// Policy: an extension whose per-user <c>ShellEx</c> value already names another handler is never taken over
/// (<see cref="ExplorerPreviewResult.Blocked"/>); one with no per-user value gets Folio's, which takes precedence over a
/// machine-wide handler for this user only, because the user turned <c>shell.explorerPreview</c> on. Unregistering removes
/// only values that name Folio's CLSID, then the keys on the way up that are now empty, never <c>Software\Classes</c>,
/// and the per-user <c>PreviewHandlers</c> key when it is left empty.
/// </summary>
public static class ExplorerPreviewRegistration
{
    /// <summary>Folio's preview handler class (Folio.PreviewHandler.exe registers its class object under it).</summary>
    public static readonly Guid Clsid = new("7ac1dbd7-76aa-48fb-9cfd-c90b0a6ed294");

    /// <summary>The shell's preview handler category: the <c>ShellEx</c> subkey that names an extension's handler.</summary>
    public const string PreviewHandlerCategory = "{8895B1C6-B41F-4C1C-A562-0D564250836F}";

    /// <summary>What Windows shows for the handler.</summary>
    public const string DisplayName = "Folio Markdown preview";

    /// <summary>The extensions Folio previews (the Markdown file type of ADR 0720).</summary>
    public static IReadOnlyList<string> Extensions => FileAssociations.Markdown.Extensions;

    /// <summary>The per-user list of preview handlers, relative to the HKCU root.</summary>
    public const string PreviewHandlersKey = @"Software\Microsoft\Windows\CurrentVersion\PreviewHandlers";

    /// <summary><c>{7AC1DBD7-...}</c>: the CLSID as the registry writes it.</summary>
    public static string ClsidText { get; } = Clsid.ToString("B").ToUpperInvariant();

    public static string ClsidKey { get; } = FileAssociations.ClassesKey + @"\CLSID\" + ClsidText;

    /// <summary>The key whose default value names <paramref name="extension"/>'s preview handler.</summary>
    public static string HandlerKey(string extension) => FileAssociations.ClassesKey + "\\" + extension + @"\ShellEx\" + PreviewHandlerCategory;

    /// <summary>The values that make the class itself (the parts every extension shares).</summary>
    public static IReadOnlyList<RegistryEntry> ClassEntries(string serverExePath)
    {
        ArgumentException.ThrowIfNullOrEmpty(serverExePath);
        if (serverExePath.Contains('"', StringComparison.Ordinal))
        {
            throw new ArgumentException("A Windows path cannot contain a quote.", nameof(serverExePath));
        }

        return
        [
            new(ClsidKey, null, RegistryData.String(DisplayName)),
            new(ClsidKey, "DisplayName", RegistryData.String(DisplayName)),
            new(ClsidKey + @"\LocalServer32", null, RegistryData.String("\"" + serverExePath + "\"")),
            new(PreviewHandlersKey, ClsidText, RegistryData.String(DisplayName)),
        ];
    }

    /// <summary>
    /// Registers the handler for every extension whose per-user handler value is missing or already Folio's; leaves the
    /// others alone. Writes only what is missing or different. The class is written only when at least one extension uses it.
    /// </summary>
    public static ExplorerPreviewResult Register(IRegistryAccess registry, string serverExePath)
    {
        ArgumentNullException.ThrowIfNull(registry);
        IReadOnlyList<RegistryEntry> classEntries = ClassEntries(serverExePath);
        var registered = new List<string>();
        var blocked = new List<string>();
        foreach (string extension in Extensions)
        {
            RegistryData? current = registry.GetValue(HandlerKey(extension), null);
            if (current is not { } value || IsOurs(value))
            {
                registered.Add(extension);
            }
            else
            {
                blocked.Add(extension);
            }
        }

        bool changed = false;
        if (registered.Count == 0)
        {
            // Every extension belongs to another handler: nothing of Folio's should stay behind.
            changed = Unregister(registry);
            return new ExplorerPreviewResult(changed, [], blocked);
        }

        foreach (RegistryEntry entry in classEntries)
        {
            changed |= Write(registry, entry);
        }

        foreach (string extension in registered)
        {
            changed |= Write(registry, new RegistryEntry(HandlerKey(extension), null, RegistryData.String(ClsidText)));
        }

        return new ExplorerPreviewResult(changed, registered, blocked);
    }

    /// <summary>Removes everything <see cref="Register"/> writes, and only that. True when anything was removed.</summary>
    public static bool Unregister(IRegistryAccess registry)
    {
        ArgumentNullException.ThrowIfNull(registry);
        bool changed = false;
        foreach (string extension in Extensions)
        {
            string key = HandlerKey(extension);
            if (registry.GetValue(key, null) is { } value && IsOurs(value))
            {
                changed |= registry.DeleteValue(key, null);
                changed |= PruneEmpty(registry, key); // ...\{8895...}, then ShellEx, then .ext
            }
        }

        changed |= registry.DeleteKeyTree(ClsidKey);
        if (registry.GetValue(PreviewHandlersKey, ClsidText) is not null)
        {
            changed |= registry.DeleteValue(PreviewHandlersKey, ClsidText);
        }

        // The per-user list usually exists only because Folio created it; an empty one goes too (never its parents).
        if (registry.KeyExists(PreviewHandlersKey) && registry.IsKeyEmpty(PreviewHandlersKey))
        {
            changed |= registry.DeleteKeyTree(PreviewHandlersKey);
        }

        return changed;
    }

    /// <summary>The extensions whose per-user handler is Folio's and whose class is complete for <paramref name="serverExePath"/>.</summary>
    public static IReadOnlyList<string> RegisteredExtensions(IRegistryAccess registry, string serverExePath)
    {
        ArgumentNullException.ThrowIfNull(registry);
        if (!ClassEntries(serverExePath).All(e => registry.GetValue(e.Key, e.Name) == e.Data))
        {
            return [];
        }

        return Extensions.Where(e => registry.GetValue(HandlerKey(e), null) is { } value && IsOurs(value)).ToArray();
    }

    /// <summary>Applies <c>shell.explorerPreview</c>: <see cref="Register"/> when on, <see cref="Unregister"/> when off.</summary>
    public static ExplorerPreviewResult Apply(IRegistryAccess registry, bool enabled, string serverExePath) =>
        enabled ? Register(registry, serverExePath) : new ExplorerPreviewResult(Unregister(registry), [], []);

    private static bool IsOurs(RegistryData value) =>
        value.Type is RegistryValueType.String or RegistryValueType.ExpandString
        && Guid.TryParse(value.Text.Trim(), out Guid clsid) && clsid == Clsid;

    private static bool Write(IRegistryAccess registry, RegistryEntry entry)
    {
        if (registry.GetValue(entry.Key, entry.Name) == entry.Data)
        {
            return false;
        }

        registry.SetValue(entry.Key, entry.Name, entry.Data);
        return true;
    }

    private static bool PruneEmpty(IRegistryAccess registry, string key)
    {
        string classes = FileAssociations.ClassesKey;
        bool changed = false;
        while (key.Length > classes.Length && key.StartsWith(classes + "\\", StringComparison.OrdinalIgnoreCase))
        {
            if (!registry.IsKeyEmpty(key))
            {
                break;
            }

            changed |= registry.DeleteKeyTree(key);
            key = key[..key.LastIndexOf('\\')];
        }

        return changed;
    }
}
