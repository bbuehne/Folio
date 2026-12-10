using Folio.ViewModels.Documents;

namespace Folio.ViewModels;

/// <summary>Names of the actions a tab can ask its editor page to run (<c>editor.action</c> on the bridge, ADR 0243).</summary>
public static class EditorActions
{
    /// <summary>Format the Markdown table at the caret.</summary>
    public const string FormatTable = "formatTable";
}

/// <summary>An action the tab asks its editor page to run.</summary>
public sealed class EditorActionEventArgs(string action) : EventArgs
{
    /// <summary>One of <see cref="EditorActions"/>.</summary>
    public string Action { get; } = action;
}

public sealed partial class DocumentTabViewModel
{
    /// <summary>Raised when something asks the page to run an editor action (the command palette's "Format Markdown Table").
    /// <see cref="Editor.BridgeSession"/> forwards it; the page edits like a user, so the change comes back as <c>doc.changed</c>.</summary>
    public event EventHandler<EditorActionEventArgs>? EditorActionRequested;

    /// <summary>True when "Format Markdown Table" can run: a writable Markdown document whose editor is on screen.</summary>
    public bool CanFormatMarkdownTable => _format.Kind == FormatKind.Markdown && !IsReadOnly && _viewMode != ViewMode.Rendered;

    /// <summary>Asks the editor page to run <paramref name="action"/> (one of <see cref="EditorActions"/>). Does nothing without a page.</summary>
    public void RequestEditorAction(string action)
    {
        ArgumentException.ThrowIfNullOrEmpty(action);
        EditorActionRequested?.Invoke(this, new EditorActionEventArgs(action));
    }
}
