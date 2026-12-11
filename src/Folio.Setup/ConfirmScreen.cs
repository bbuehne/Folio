using System.Text;

namespace Folio.Setup;

/// <summary>The words on the confirm screen (owner decision q15, ADR 0732). Plain language: who, where, what changes, what does not.</summary>
internal sealed record ConfirmScreen(string WindowTitle, string MainInstruction, string Content, string InstallButton)
{
    /// <summary>Custom button id of Install. Cancel is the dialog's own Cancel button (IDCANCEL, also Esc and the close box).</summary>
    public const int InstallButtonId = 1000;

    public const int CancelButtonId = 2; // IDCANCEL

    /// <summary>The text for this <paramref name="version"/>, installing into <paramref name="installFolder"/>.</summary>
    public static ConfirmScreen For(string version, string installFolder)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(version);
        ArgumentException.ThrowIfNullOrWhiteSpace(installFolder);

        string content = new StringBuilder()
            .Append("Folio will be installed for you only. You do not need administrator rights.\n\n")
            .Append("When you select Install, Setup will:\n")
            .Append("• copy Folio to ").Append(installFolder).Append('\n')
            .Append("• add Folio to the Start menu\n")
            .Append("• install the Microsoft Edge WebView2 Runtime, if it is missing\n")
            .Append("• start Folio\n\n")
            .Append("Nothing else changes now. When Folio first starts, you choose whether to add the folio command to ")
            .Append("PATH and whether to open Markdown and HTML files with Folio.\n\n")
            .Append("Folio checks GitHub Releases for updates and asks before it installs one. ")
            .Append("You can turn this off in Settings.\n\n")
            .Append("To uninstall Folio, go to Windows Settings > Apps > Installed apps.")
            .ToString();

        return new ConfirmScreen($"Folio {version} Setup", $"Install Folio {version}?", content, "Install");
    }

    /// <summary>Where Velopack installs: <c>--installto</c> if given, else <c>%LOCALAPPDATA%\FolioApp</c> (pack id, ADR 0010).</summary>
    public static string InstallFolder(SetupOptions options, string localAppData)
    {
        ArgumentNullException.ThrowIfNull(options);
        return options.InstallTo is not null
            ? Path.GetFullPath(options.InstallTo)
            : Path.Combine(localAppData, "FolioApp");
    }

    /// <summary>The whole screen as plain text (for <c>--dry-run</c> and the tests).</summary>
    public string ToText() =>
        $"[{WindowTitle}]\n{MainInstruction}\n\n{Content.Replace('\u2022', '-')}\n\n[{InstallButton}] [Cancel]"; // ASCII: console code pages vary
}
