namespace Folio.Core;

/// <summary>What the system Folio runs on calls its own things, for texts that name them (Beads folio-kgc.9).</summary>
public static class SystemWords
{
    private static readonly bool Mac = OperatingSystem.IsMacOS() || OperatingSystem.IsMacCatalyst(); // IsMacOS is false in a Mac Catalyst app

    /// <summary>Folio runs on a Mac: for a text that needs other sentences there, not only another name.</summary>
    public static bool IsMac => Mac;

    /// <summary>The system itself.</summary>
    public static string SystemName { get; } = Mac ? "macOS" : "Windows";

    /// <summary>The program that shows files and folders.</summary>
    public static string FileManager { get; } = Mac ? "Finder" : "File Explorer";

    /// <summary>Where deleted files go. Used as "the Recycle Bin", "the Trash".</summary>
    public static string RecycleBin { get; } = Mac ? "Trash" : "Recycle Bin";
}
