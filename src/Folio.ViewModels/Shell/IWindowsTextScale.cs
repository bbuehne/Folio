namespace Folio.ViewModels.Shell;

/// <summary>
/// The Windows text size (Settings &gt; Accessibility &gt; Text size; <c>UISettings.TextScaleFactor</c>), 1.0 to 2.25
/// (folio-4x5.16, ADR 0734). The shell reads it; tests pass a fake.
/// </summary>
public interface IWindowsTextScale
{
    /// <summary>The text scale factor now, 1.0 when Windows has none or it cannot be read.</summary>
    double Factor { get; }

    /// <summary>Raised when <see cref="Factor"/> changed. May be raised on any thread.</summary>
    event EventHandler? Changed;
}
