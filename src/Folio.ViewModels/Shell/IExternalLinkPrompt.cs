using Folio.Core.Preview;

namespace Folio.ViewModels.Shell;

/// <summary>The answer to "Open this link?" (ADR 0857).</summary>
public enum ExternalLinkChoice
{
    /// <summary>Do not open it (also Escape, Enter on the default button, and closing the dialog).</summary>
    Cancel = 0,

    /// <summary>Open it this time.</summary>
    Open,

    /// <summary>Open it, and every later link of an HTML document or LaTeX PDF to this exact site.</summary>
    AlwaysOpenSite,
}

/// <summary>What the link prompt shows. The texts are here so that they are tested without a window.</summary>
/// <param name="Link">The link.</param>
/// <param name="DocumentTitle">The document that asks.</param>
public sealed record ExternalLinkRequest(ExternalLink Link, string DocumentTitle)
{
    /// <summary>The dialog's title.</summary>
    public string Title => Link.IsMail ? "Write an email?" : "Open this link?";

    /// <summary>The line shown large: the site, or who the message goes to.</summary>
    public string Heading => !Link.IsMail ? Link.Site : Link.Recipients.Count == 0 ? "No recipient given" : string.Join(", ", Link.Recipients);

    /// <summary>What happens, and what to look at.</summary>
    public string Message
    {
        get
        {
            if (!Link.IsMail)
            {
                return $"A link in this document opens a web site in your browser. The site receives the whole address below, so check that it holds nothing private.\nDocument: {DocumentTitle}";
            }

            string filled = Link.FilledFields.Count == 0
                ? "The link does not fill in a subject or a message."
                : $"The link also fills in: {string.Join(", ", Link.FilledFields)}. Read the message before you send it.";
            return $"A link in this document starts an email in your mail program. {filled}\nDocument: {DocumentTitle}";
        }
    }

    /// <summary>The whole address, as it is opened.</summary>
    public string Address => Link.Address;

    /// <summary>The label of the "always" button, or null when there is none (a mail link).</summary>
    public string? AlwaysLabel => Link.IsMail ? null : $"Always open links to {Link.Site}";
}

/// <summary>
/// Asks the user before a link of an HTML document or LaTeX PDF leaves Folio (ADR 0857). The implementation shows native UI that the page can
/// neither draw over nor answer; Cancel is the default. Completes when the user has answered.
/// </summary>
public interface IExternalLinkPrompt
{
    /// <summary>Shows the prompt. UI thread.</summary>
    Task<ExternalLinkChoice> AskAsync(ExternalLinkRequest request);
}
