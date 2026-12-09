namespace Folio.ViewModels.Shell;

/// <summary>The effective colour scheme the shell is showing (after resolving "System").</summary>
public enum ThemeVariant
{
    /// <summary>Light colours.</summary>
    Light = 0,

    /// <summary>Dark colours.</summary>
    Dark,
}

/// <summary>
/// Reports the effective theme. The shell resolves the user's setting (light, dark, system) to a
/// <see cref="ThemeVariant"/>; high contrast, accent colour and reduced motion are added later when the
/// shell needs them (ARCHITECTURE 2 lists a richer snapshot).
/// </summary>
public interface IThemeService
{
    /// <summary>The theme in effect now.</summary>
    ThemeVariant Current { get; }

    /// <summary>Raised when <see cref="Current"/> changes. May be raised on any thread.</summary>
    event EventHandler<ThemeVariant>? Changed;
}
