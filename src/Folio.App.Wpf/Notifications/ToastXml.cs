using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Xml;
using Folio.ViewModels.Notifications;

namespace Folio.App.Wpf.Notifications;

/// <summary>
/// The toast document for one high-priority Inbox item (folio-ltg.10, ADR 0844): the item's title and the session's name as plain
/// text (escaped by <see cref="XmlWriter"/>; characters XML cannot carry and line breaks are replaced), <b>no sound</b>
/// (<c>&lt;audio silent="true"/&gt;</c>), no scenario (so Windows' own rules for Do not disturb apply and the toast times out
/// normally), and a <c>launch</c> argument that names the item, which a click hands back. Pure text work, no WinRT.
/// </summary>
internal static class ToastXml
{
    /// <summary>The start of every launch argument Folio puts on a toast.</summary>
    public const string LaunchPrefix = "folio-inbox:";

    /// <summary>The group every Inbox toast is in (Windows' toast history), so Folio's toasts can be taken back together.</summary>
    public const string Group = "folio-inbox";

    /// <summary>Longest title shown; Windows wraps and cuts long text itself, this only keeps the document small.</summary>
    public const int MaxTitleLength = 200;

    /// <summary>Longest session name shown.</summary>
    public const int MaxNameLength = 80;

    /// <summary>The toast document for <paramref name="toast"/>.</summary>
    public static string Build(InboxToast toast)
    {
        ArgumentNullException.ThrowIfNull(toast);
        string title = Clean(toast.Title, MaxTitleLength);
        string name = Clean(toast.SessionName, MaxNameLength);
        string line2 = name.Length == 0
            ? "A Claude session asks you, high priority (Folio Inbox)"
            : name + " asks you, high priority (Folio Inbox)";

        var output = new StringBuilder();
        var settings = new XmlWriterSettings { OmitXmlDeclaration = true, Indent = false, CheckCharacters = true };
        using (var writer = XmlWriter.Create(output, settings))
        {
            writer.WriteStartElement("toast");
            writer.WriteAttributeString("launch", Launch(toast.SessionId, toast.ItemId));
            writer.WriteAttributeString("activationType", "foreground");
            writer.WriteStartElement("visual");
            writer.WriteStartElement("binding");
            writer.WriteAttributeString("template", "ToastGeneric");
            writer.WriteElementString("text", title.Length == 0 ? "A Claude session asks you" : title);
            writer.WriteElementString("text", line2);
            writer.WriteEndElement();
            writer.WriteEndElement();
            writer.WriteStartElement("audio");
            writer.WriteAttributeString("silent", "true");
            writer.WriteEndElement();
            writer.WriteEndElement();
        }

        return output.ToString();
    }

    /// <summary>The launch argument for an item: <c>folio-inbox:</c>, then the session id and the item id, each percent-encoded,
    /// separated by <c>/</c>.</summary>
    public static string Launch(string sessionId, string itemId)
    {
        ArgumentNullException.ThrowIfNull(sessionId);
        ArgumentNullException.ThrowIfNull(itemId);
        return LaunchPrefix + Uri.EscapeDataString(sessionId) + "/" + Uri.EscapeDataString(itemId);
    }

    /// <summary>Reads a launch argument made by <see cref="Launch"/>; false for anything else.</summary>
    public static bool TryParseLaunch(string? launch, out string sessionId, out string itemId)
    {
        sessionId = string.Empty;
        itemId = string.Empty;
        if (launch is null || !launch.StartsWith(LaunchPrefix, StringComparison.Ordinal))
        {
            return false;
        }

        string[] parts = launch[LaunchPrefix.Length..].Split('/');
        if (parts.Length != 2 || parts[0].Length == 0 || parts[1].Length == 0)
        {
            return false;
        }

        try
        {
            sessionId = Uri.UnescapeDataString(parts[0]);
            itemId = Uri.UnescapeDataString(parts[1]);
        }
        catch (UriFormatException)
        {
            sessionId = string.Empty;
            itemId = string.Empty;
            return false;
        }

        return sessionId.Length > 0 && itemId.Length > 0;
    }

    /// <summary>
    /// The toast's tag in Windows' toast history: 32 hex digits of the SHA-256 of the session id and the item id (Windows allows 64
    /// characters; ids are the sessions' text of any length), so <see cref="IToastPlatform.Remove"/> finds the same toast again.
    /// </summary>
    public static string Tag(string sessionId, string itemId)
    {
        ArgumentNullException.ThrowIfNull(sessionId);
        ArgumentNullException.ThrowIfNull(itemId);
        byte[] hash = SHA256.HashData(Encoding.UTF8.GetBytes(sessionId + "\0" + itemId));
        return Convert.ToHexStringLower(hash.AsSpan(0, 16));
    }

    /// <summary>
    /// One line of plain text: characters XML 1.0 cannot carry are dropped, line breaks, tabs and other controls become spaces,
    /// runs of spaces are collapsed, and the text is cut to <paramref name="max"/> characters (never inside a surrogate pair)
    /// with an ellipsis.
    /// </summary>
    internal static string Clean(string? text, int max)
    {
        if (string.IsNullOrEmpty(text))
        {
            return string.Empty;
        }

        var builder = new StringBuilder(Math.Min(text.Length, max + 1));
        bool space = false;
        for (int i = 0; i < text.Length; i++)
        {
            char c = text[i];
            if (char.IsHighSurrogate(c) && i + 1 < text.Length && char.IsLowSurrogate(text[i + 1]))
            {
                builder.Append(c).Append(text[i + 1]);
                i++;
                space = false;
                continue;
            }

            if (char.IsWhiteSpace(c) || char.IsControl(c))
            {
                if (!space && builder.Length > 0)
                {
                    builder.Append(' ');
                    space = true;
                }

                continue;
            }

            if (!XmlConvert.IsXmlChar(c))
            {
                continue; // a lone surrogate or a non-character
            }

            builder.Append(c);
            space = false;
        }

        string line = builder.ToString().TrimEnd();
        if (line.Length <= max)
        {
            return line;
        }

        int cut = max - 1;
        if (cut > 0 && char.IsLowSurrogate(line[cut]) && char.IsHighSurrogate(line[cut - 1]))
        {
            cut--;
        }

        return line[..cut].TrimEnd() + "\u2026";
    }

    /// <summary>For logs: the setting's name.</summary>
    public static string Describe(ToastSetting setting) => setting switch
    {
        ToastSetting.Enabled => "enabled",
        ToastSetting.DisabledForApplication => "turned off for Folio in Windows Settings",
        ToastSetting.DisabledForUser => "turned off for this user",
        ToastSetting.DisabledByGroupPolicy => "turned off by group policy",
        ToastSetting.DisabledByManifest => "not registered for this app id (no Start menu shortcut carries it)",
        _ => "unknown (" + ((int)setting).ToString(CultureInfo.InvariantCulture) + ")",
    };
}
