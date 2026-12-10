namespace Folio.ViewModels;

/// <summary>
/// The message shown when a folder is opened (command line, second launch, Open Recent). Folders open as a workspace
/// with the file tree in M5 (SPEC 5.7); until then Folio says so instead of failing as if the folder were a bad file
/// (ADR 0181).
/// </summary>
internal static class FolderNotice
{
    public const string Title = "Folders open in a later version";

    public static string MessageFor(string folder) =>
        $"Opening a folder (with a file tree, Quick Open and Find in Files) arrives in a later version of Folio. Nothing was opened for:{Environment.NewLine}{folder}" +
        $"{Environment.NewLine}{Environment.NewLine}To open files from it now, use File > Open.";
}
