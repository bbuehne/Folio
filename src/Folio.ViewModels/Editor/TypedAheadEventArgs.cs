namespace Folio.ViewModels.Editor;

/// <summary>A key typed behind a command that takes the keyboard elsewhere (<see cref="BridgeSession.TypedAhead"/>, ADR 0886).</summary>
/// <param name="commandId">The command it was typed behind.</param>
/// <param name="text">A character, a line feed for Enter, a tab, or U+0008 for Backspace.</param>
public sealed class TypedAheadEventArgs(string commandId, string text) : EventArgs
{
    public string CommandId { get; } = commandId;

    public string Text { get; } = text;
}
