namespace Folio.Core.Paths;

/// <summary>What is special about the place a path of a Mac names (<see cref="MacPlaces.Of"/>).</summary>
internal enum MacPlaceKind
{
    /// <summary>A name there can stand for another computer, which macOS contacts when the name is looked up.</summary>
    AutomaticMount,

    /// <summary>A device.</summary>
    Device,

    /// <summary>The system's own name for a file, not its path.</summary>
    SystemName,

    /// <summary>A stream of a file, not the file.</summary>
    Stream,
}

/// <summary>A special place: its kind, and the start of the path that says which one (<c>/net/server</c>, <c>/dev</c>).</summary>
internal readonly record struct MacPlace(MacPlaceKind Kind, string Name);

/// <summary>
/// The places on a Mac that a path from somebody else must not reach, as a network path and a device path must not on Windows
/// (ADR 0711, amendment 2026-12-23). Everything on a Mac is below <c>/</c>, so there is no drive letter or <c>\\</c> to tell by. Looks at
/// the text only: neither the file system nor the network is asked. A volume that is mounted already (<c>/Volumes/name</c>) is no special
/// place, as a mapped drive letter is none.
/// </summary>
internal static class MacPlaces
{
    private static readonly string[] AutomaticMounts = ["net", "home", "Network"];

    /// <summary>The second name of the volume with the user's files: below it is what is below <c>/</c>.</summary>
    private static readonly string[] DataVolume = ["System", "Volumes", "Data"];

    /// <summary>The special place <paramref name="path"/> is in, or null. <c>..</c> must be resolved already. macOS does not tell upper and
    /// lower case apart in these names, so neither does this.</summary>
    public static MacPlace? Of(string path)
    {
        string[] segments = path.Split('/', StringSplitOptions.RemoveEmptyEntries);
        if (segments.Contains("..namedfork", StringComparer.OrdinalIgnoreCase))
        {
            return new MacPlace(MacPlaceKind.Stream, "..namedfork");
        }

        while (segments.Length >= DataVolume.Length && segments.Take(DataVolume.Length).SequenceEqual(DataVolume, StringComparer.OrdinalIgnoreCase))
        {
            segments = segments[DataVolume.Length..];
        }

        if (segments.Length == 0)
        {
            return null;
        }

        string top = segments[0];
        if (AutomaticMounts.Contains(top, StringComparer.OrdinalIgnoreCase))
        {
            return new MacPlace(MacPlaceKind.AutomaticMount, "/" + string.Join('/', segments.Take(2)));
        }

        return top.Equals("dev", StringComparison.OrdinalIgnoreCase) ? new MacPlace(MacPlaceKind.Device, "/" + top)
            : top[0] == '.' && top is not ("." or "..") ? new MacPlace(MacPlaceKind.SystemName, "/" + top)
            : null;
    }

    /// <summary>The mounted volume (<c>/Volumes/name</c>) or automatic mount (<c>/net/server</c>) that the full path <paramref name="path"/>
    /// names, else <c>/</c>.</summary>
    public static string VolumeOf(string path)
    {
        string[] segments = path.Split('/', StringSplitOptions.RemoveEmptyEntries);
        return segments.Length >= 2 && segments[0].Equals("Volumes", StringComparison.OrdinalIgnoreCase) ? "/" + string.Join('/', segments.Take(2))
            : Of(path) is { Kind: MacPlaceKind.AutomaticMount } mount ? mount.Name
            : "/";
    }

    /// <summary>Whether <paramref name="path"/>, named in a document in <paramref name="folder"/>, is in a special place other than the one the
    /// document itself is in.</summary>
    public static bool IsElsewhere(string path, string folder) =>
        Of(path) is { } place
        && !(Of(folder) is { } own && own.Kind == place.Kind && string.Equals(own.Name, place.Name, StringComparison.OrdinalIgnoreCase));
}
