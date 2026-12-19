using Folio.Core.Paths;

namespace Folio.Core.TabColors;

/// <summary>
/// Automatic tab colors by git repository (folio-7s4, ADR 0823; setting <c>display.colorTabsByRepository</c>). Each repository gets a
/// color the first time it is asked for, in <see cref="TabColorPalette.AutomaticOrder"/> (set 1, then set 2, neighbours far apart),
/// skipping colors already in use where possible, and
/// keeps it for the life of this object: one per app run, never saved, so each start of Folio assigns afresh. When every color is
/// taken, the least used one is reused (the earliest in that order on a tie). Thread safe.
/// </summary>
public sealed class RepositoryColors
{
    private readonly object _gate = new();
    private readonly Dictionary<string, TabColor> _assigned = new(PathIdentity.Comparer);

    /// <summary>The repositories that have a color so far, and their colors.</summary>
    public IReadOnlyDictionary<string, TabColor> Assigned
    {
        get
        {
            lock (_gate)
            {
                return new Dictionary<string, TabColor>(_assigned, PathIdentity.Comparer);
            }
        }
    }

    /// <summary>The color of <paramref name="repositoryRoot"/> if it has one already, else null (assigns nothing).</summary>
    public TabColor? Peek(string repositoryRoot)
    {
        ArgumentNullException.ThrowIfNull(repositoryRoot);
        lock (_gate)
        {
            return _assigned.TryGetValue(repositoryRoot, out TabColor color) ? color : null;
        }
    }

    /// <summary>
    /// The color of <paramref name="repositoryRoot"/>: the one it was given before, else a new one. A new one is the first color of
    /// <see cref="TabColorPalette.AutomaticOrder"/> neither given to another repository nor in <paramref name="explicitInUse"/> (the colors open tabs show from explicit
    /// rules); when there is none, the color least used by both.
    /// </summary>
    public TabColor ColorFor(string repositoryRoot, IEnumerable<TabColor> explicitInUse)
    {
        ArgumentNullException.ThrowIfNull(repositoryRoot);
        ArgumentNullException.ThrowIfNull(explicitInUse);
        lock (_gate)
        {
            if (_assigned.TryGetValue(repositoryRoot, out TabColor existing))
            {
                return existing;
            }

            var uses = TabColorPalette.All.ToDictionary(i => i.Color, _ => 0);
            foreach (TabColor color in _assigned.Values)
            {
                uses[color]++;
            }

            foreach (TabColor color in explicitInUse.Distinct())
            {
                uses[color]++;
            }

            // Automatic order: the first unused color, else the least used one.
            TabColor pick = TabColorPalette.AutomaticOrder.MinBy(c => uses[c]);
            _assigned[repositoryRoot] = pick;
            return pick;
        }
    }
}
