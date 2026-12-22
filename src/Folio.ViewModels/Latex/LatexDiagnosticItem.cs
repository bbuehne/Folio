using System.Globalization;
using System.Text.RegularExpressions;
using CommunityToolkit.Mvvm.ComponentModel;
using Folio.Core.Latex;

namespace Folio.ViewModels.Latex;

/// <summary>
/// One row of the LaTeX error panel (folio-7kw.4, ADR 0203): a parsed diagnostic with where it is and whether Folio can take the
/// user there. Problems in files that are not on disk (a package's <c>.sty</c> inside Tectonic's bundle, or no file at all) are
/// listed but cannot be opened. The row stays while its problem stays, also when it moves to another line (ADR 0861).
/// </summary>
public sealed partial class LatexDiagnosticItem : ObservableObject
{
    /// <summary>
    /// How a problem finds its row after a compile: the same message in the same file, first with the same source text beside it,
    /// then with any, then with other numbers in the message (TeX writes line numbers and widths into it).
    /// </summary>
    internal static readonly ListSyncKey<LatexDiagnosticItem, LatexDiagnostic>[] Keys =
    [
        new(i => WithDetail(i.Diagnostic), WithDetail),
        new(i => WithMessage(i.Diagnostic), WithMessage),
        new(i => WithoutNumbers(i.Diagnostic), WithoutNumbers),
    ];

    public LatexDiagnosticItem(LatexDiagnostic diagnostic)
    {
        Diagnostic = diagnostic ?? throw new ArgumentNullException(nameof(diagnostic));
        Location = LocationOf(diagnostic);
    }

    /// <summary>The parsed diagnostic.</summary>
    public LatexDiagnostic Diagnostic { get; private set; }

    /// <summary>True for an error, false for a warning.</summary>
    public bool IsError => Diagnostic.Severity == LatexDiagnosticSeverity.Error;

    /// <summary>"Error" or "Warning".</summary>
    public string SeverityText => IsError ? "Error" : "Warning";

    /// <summary>"chapter1.tex:12", "amsmath.sty" or "(no file)".</summary>
    public string Location { get; private set; }

    /// <summary>The message, one line.</summary>
    public string Message => Diagnostic.Message;

    /// <summary>Extra context (TeX's <c>l.12 ...</c> line), or null.</summary>
    public string? Detail => Diagnostic.Detail;

    /// <summary>The file on disk to open, or null when the problem is in no file Folio can open.</summary>
    public string? FullPath => Diagnostic.FullPath;

    /// <summary>The 1-based line, or null.</summary>
    public int? Line => Diagnostic.Line;

    /// <summary>True when Enter or a click opens the file at the line.</summary>
    public bool CanJump => Diagnostic.FullPath is not null;

    /// <summary>What a screen reader says for the row: severity, place, message, and whether it opens.</summary>
    public string AutomationName =>
        $"{SeverityText}: {Location}: {Message}{(CanJump ? string.Empty : " (not in a file Folio can open)")}";

    public override string ToString() => AutomationName;

    /// <summary>The panel's order: errors first, then warnings, each in the order TeX reported them.</summary>
    public static IReadOnlyList<LatexDiagnostic> Order(IEnumerable<LatexDiagnostic> diagnostics)
    {
        ArgumentNullException.ThrowIfNull(diagnostics);
        return [.. diagnostics.OrderBy(d => d.Severity == LatexDiagnosticSeverity.Error ? 0 : 1)]; // a stable sort
    }

    /// <summary>The problem as the newest compile reported it (another line, other numbers).</summary>
    internal void Update(LatexDiagnostic diagnostic)
    {
        if (!Diagnostic.Equals(diagnostic))
        {
            Diagnostic = diagnostic;
            Location = LocationOf(diagnostic);
            OnPropertyChanged(string.Empty); // every text of the row comes from the diagnostic
        }
    }

    private static string LocationOf(LatexDiagnostic diagnostic)
    {
        string? name = diagnostic.FullPath is { } full ? Path.GetFileName(full) : diagnostic.File;
        return (name, diagnostic.Line) switch
        {
            (null, _) => "(no file)",
            ({ } n, { } line) => n + ":" + line.ToString(CultureInfo.InvariantCulture),
            ({ } n, null) => n,
        };
    }

    // TeX starts the detail with the line number ("l.12 \\foo"); the text after it is what stays when the line moves.
    private static object WithDetail(LatexDiagnostic d) =>
        (d.Severity, d.Kind, d.File, d.FullPath, d.Message, d.Detail is null ? null : LineNumber.Replace(d.Detail, string.Empty));

    private static object WithMessage(LatexDiagnostic d) => (d.Severity, d.Kind, d.File, d.FullPath, d.Message);

    private static object WithoutNumbers(LatexDiagnostic d) => (d.Severity, d.Kind, d.File, d.FullPath, Digits.Replace(d.Message, "0"));

    [GeneratedRegex(@"^l\.\d+\s*", RegexOptions.CultureInvariant)]
    private static partial Regex LineNumber { get; }

    [GeneratedRegex(@"\d+(\.\d+)?", RegexOptions.CultureInvariant)]
    private static partial Regex Digits { get; }
}
