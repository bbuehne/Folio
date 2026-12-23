using Folio.Core.Settings;

namespace Folio.ViewModels.Commands;

/// <summary>Something in <c>keyboard.shortcuts</c> that does not apply as written: shown on the Keyboard settings page and logged.</summary>
/// <param name="CommandId">The command that does not have the shortcut the file asks for.</param>
/// <param name="Message">What happened, in a plain sentence.</param>
public sealed record ShortcutProblem(string CommandId, string Message);

/// <summary>The result of <see cref="ShortcutResolver.Resolve"/>.</summary>
/// <param name="Effective">The shortcut in effect for every command, null for none.</param>
/// <param name="Problems">What could not be applied, in command id order.</param>
public sealed record ResolvedShortcuts(IReadOnlyDictionary<string, string?> Effective, IReadOnlyList<ShortcutProblem> Problems)
{
    /// <summary>Nothing resolved yet.</summary>
    public static ResolvedShortcuts Empty { get; } = new(new Dictionary<string, string?>(), []);
}

/// <summary>
/// Defaults plus the user's overrides give one shortcut per command (ADR 0866). Pure: the same input always gives the same table, also
/// for a file with nonsense in it, and no two commands ever share a key.
/// <para>
/// Order of claims on a key: overrides before defaults, and among each the command whose id comes first (ordinal). A command that
/// loses its key has no shortcut and is named in <see cref="ResolvedShortcuts.Problems"/>. A value that cannot be used leaves the
/// command with its default. Overrides for unknown commands are ignored here and stay in the file.
/// </para>
/// </summary>
public static class ShortcutResolver
{
    /// <summary>True when the user may give <paramref name="command"/> another shortcut. Keys that belong to one part of the window (F2 in the folder tree, F8, the editing keys) are fixed.</summary>
    public static bool IsEditable(FolioCommand command)
    {
        ArgumentNullException.ThrowIfNull(command);
        return command.ScopedGesture is null;
    }

    /// <summary>Resolves the shortcuts of <paramref name="commands"/>.</summary>
    public static ResolvedShortcuts Resolve(IEnumerable<FolioCommand> commands, ShortcutOverrides overrides, ShortcutPlatform platform = ShortcutPlatform.Windows)
    {
        ArgumentNullException.ThrowIfNull(commands);
        ArgumentNullException.ThrowIfNull(overrides);
        FolioCommand[] all = [.. commands.OrderBy(c => c.Id, StringComparer.Ordinal)];
        var effective = new Dictionary<string, string?>(StringComparer.Ordinal);
        var problems = new List<ShortcutProblem>();
        var owners = new Dictionary<string, FolioCommand>(StringComparer.Ordinal);
        var defaults = new List<FolioCommand>();

        foreach (FolioCommand command in all)
        {
            effective[command.Id] = null;
            if (overrides.Find(command.Id) is not { } wanted)
            {
                defaults.Add(command);
                continue;
            }

            if (!IsEditable(command))
            {
                problems.Add(new ShortcutProblem(command.Id, $"The shortcut of \"{command.DisplayName}\" cannot be changed, so \"{Shorten(wanted.Value)}\" is ignored."));
                defaults.Add(command);
                continue;
            }

            if (wanted.IsText && wanted.Value.Trim().Equals(ShortcutOverrides.None, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            string? gesture = wanted.IsText ? Gesture.Normalize(wanted.Value, platform) : null;
            string? refusal = gesture is null
                ? "it is not a shortcut Folio can read"
                : ShortcutPolicy.Check(gesture, all, platform) is { IsRefused: true } check ? check.Message : null;
            if (refusal is not null)
            {
                problems.Add(new ShortcutProblem(command.Id, $"\"{Shorten(wanted.Value)}\" cannot be used for \"{command.DisplayName}\", so it keeps its default: {refusal.TrimEnd('.')}."));
                defaults.Add(command);
                continue;
            }

            Claim(command, gesture!);
        }

        foreach (FolioCommand command in defaults)
        {
            if (command.DefaultGesture is { } gesture)
            {
                Claim(command, gesture);
            }
        }

        return new ResolvedShortcuts(effective, [.. problems.OrderBy(p => p.CommandId, StringComparer.Ordinal)]);

        void Claim(FolioCommand command, string gesture)
        {
            if (owners.TryAdd(Gesture.Identity(gesture), command))
            {
                effective[command.Id] = gesture;
                return;
            }

            problems.Add(new ShortcutProblem(
                command.Id,
                $"{Gesture.ToDisplayText(gesture, platform)} is also set for \"{owners[Gesture.Identity(gesture)].DisplayName}\", which keeps it. \"{command.DisplayName}\" has no shortcut."));
        }
    }

    private static string Shorten(string text) => text.Length <= 40 ? text : text[..40] + "...";
}
