using System.Collections.Frozen;
using Folio.Core.Documents;
using Folio.ViewModels.Shell;

namespace Folio.ViewModels.Documents;

/// <summary>How a tab shows its document (SPEC 5.2).</summary>
public enum ViewMode
{
    /// <summary>Editor only.</summary>
    Raw = 0,

    /// <summary>Rendered output only (preview, PDF or table).</summary>
    Rendered,

    /// <summary>Editor and rendered output side by side.</summary>
    Split,
}

/// <summary>The document families that have special behaviour (SPEC 4).</summary>
public enum FormatKind
{
    /// <summary>Anything else that is text: Monaco only, no rendered view.</summary>
    Text = 0,

    /// <summary>Markdown (<c>.md</c>, <c>.markdown</c>, <c>.mdx</c> read as Markdown).</summary>
    Markdown,

    /// <summary>HTML (rendered in the isolated WebView2).</summary>
    Html,

    /// <summary>LaTeX: edited as text with LaTeX highlighting; no rendered view in 1.0 (ADR 0200).</summary>
    LaTeX,

    /// <summary>CSV or TSV (rendered as a sortable table).</summary>
    DelimitedText,

    /// <summary>A log: text lines or JSON Lines, rendered as rows that can be filtered and followed (ADR 0874).</summary>
    Log,

    /// <summary>A Jupyter notebook: JSON text whose cells are rendered, without running anything (ADR 0875).</summary>
    Notebook,

    /// <summary>A raster image: only shown, never text (ADR 0875). The tab's document has <see cref="TextDocument.IsText"/> false.</summary>
    Image,

    /// <summary>An SVG drawing: text that can be edited, rendered as a picture that runs and loads nothing (ADR 0875).</summary>
    Svg,
}

/// <summary>
/// What Folio knows about a document type, derived from the file extension (SPEC 4). Drives which
/// <see cref="ViewMode"/>s a tab offers and the language shown in the status bar.
/// </summary>
/// <param name="Kind">The family of the format.</param>
/// <param name="LanguageId">Editor language id (a Monaco language id; the web layer falls back to plain text for ids it does not know).</param>
/// <param name="DisplayName">Name for the status bar, for example "Markdown".</param>
public sealed record FormatInfo(FormatKind Kind, string LanguageId, string DisplayName)
{
    private static readonly ViewMode[] RawOnly = [ViewMode.Raw];
    private static readonly ViewMode[] RenderedOnly = [ViewMode.Rendered];
    private static readonly ViewMode[] AllModes = [ViewMode.Raw, ViewMode.Rendered, ViewMode.Split];

    private static readonly FormatInfo Markdown = new(FormatKind.Markdown, "markdown", "Markdown");
    private static readonly FormatInfo Html = new(FormatKind.Html, "html", "HTML");
    private static readonly FormatInfo LaTeX = new(FormatKind.LaTeX, "latex", "LaTeX");
    private static readonly FormatInfo Csv = new(FormatKind.DelimitedText, "csv", "CSV");
    private static readonly FormatInfo Tsv = new(FormatKind.DelimitedText, "tsv", "TSV");
    private static readonly FormatInfo Log = new(FormatKind.Log, "log", "Log");
    private static readonly FormatInfo JsonLines = new(FormatKind.Log, "jsonl", "JSON Lines");

    private static readonly FormatInfo Notebook = new(FormatKind.Notebook, "ipynb", "Jupyter Notebook");
    private static readonly FormatInfo Png = new(FormatKind.Image, "image", "PNG image");
    private static readonly FormatInfo Jpeg = new(FormatKind.Image, "image", "JPEG image");
    private static readonly FormatInfo Gif = new(FormatKind.Image, "image", "GIF image");
    private static readonly FormatInfo WebP = new(FormatKind.Image, "image", "WebP image");
    private static readonly FormatInfo OtherImage = new(FormatKind.Image, "image", "Image");
    private static readonly FormatInfo Svg = new(FormatKind.Svg, "svg", "SVG image");
    private static readonly FormatInfo Xml = new(FormatKind.Text, "xml", "XML");
    private static readonly FormatInfo JavaScript = new(FormatKind.Text, "javascript", "JavaScript");
    private static readonly FormatInfo TypeScript = new(FormatKind.Text, "typescript", "TypeScript");
    private static readonly FormatInfo Shell = new(FormatKind.Text, "shell", "Shell Script");
    private static readonly FormatInfo PowerShell = new(FormatKind.Text, "powershell", "PowerShell");
    private static readonly FormatInfo Batch = new(FormatKind.Text, "bat", "Batch");
    private static readonly FormatInfo C = new(FormatKind.Text, "c", "C");
    private static readonly FormatInfo Cpp = new(FormatKind.Text, "cpp", "C++");
    private static readonly FormatInfo Kotlin = new(FormatKind.Text, "kotlin", "Kotlin");

    private static readonly FrozenDictionary<string, FormatInfo> ByExtension = new Dictionary<string, FormatInfo>(StringComparer.OrdinalIgnoreCase)
    {
        [".md"] = Markdown,
        [".markdown"] = Markdown,
        [".mdx"] = Markdown,
        [".html"] = Html,
        [".htm"] = Html,
        [".tex"] = LaTeX,
        [".csv"] = Csv,
        [".tsv"] = Tsv,
        [".png"] = Png,
        [".jpg"] = Jpeg,
        [".jpeg"] = Jpeg,
        [".gif"] = Gif,
        [".webp"] = WebP,
        [".svg"] = Svg,
        [".log"] = Log,
        [".jsonl"] = JsonLines,
        [".ndjson"] = JsonLines,
        [".ipynb"] = Notebook,
        [".txt"] = new(FormatKind.Text, "plaintext", "Plain Text"),
        [".json"] = new(FormatKind.Text, "json", "JSON"),
        [".jsonc"] = new(FormatKind.Text, "json", "JSON with Comments"),
        [".yaml"] = new(FormatKind.Text, "yaml", "YAML"),
        [".yml"] = new(FormatKind.Text, "yaml", "YAML"),
        [".toml"] = new(FormatKind.Text, "toml", "TOML"),
        [".xml"] = Xml,
        [".xaml"] = Xml,
        [".csproj"] = Xml,
        [".css"] = new(FormatKind.Text, "css", "CSS"),
        [".scss"] = new(FormatKind.Text, "scss", "SCSS"),
        [".less"] = new(FormatKind.Text, "less", "Less"),
        [".js"] = JavaScript,
        [".mjs"] = JavaScript,
        [".cjs"] = JavaScript,
        [".jsx"] = JavaScript,
        [".ts"] = TypeScript,
        [".mts"] = TypeScript,
        [".cts"] = TypeScript,
        [".tsx"] = TypeScript,
        [".py"] = new(FormatKind.Text, "python", "Python"),
        [".cs"] = new(FormatKind.Text, "csharp", "C#"),
        [".ini"] = new(FormatKind.Text, "ini", "INI"),
        [".sql"] = new(FormatKind.Text, "sql", "SQL"),
        [".sh"] = Shell,
        [".bash"] = Shell,
        [".ps1"] = PowerShell,
        [".psm1"] = PowerShell,
        [".bat"] = Batch,
        [".cmd"] = Batch,
        [".go"] = new(FormatKind.Text, "go", "Go"),
        [".rs"] = new(FormatKind.Text, "rust", "Rust"),
        [".java"] = new(FormatKind.Text, "java", "Java"),
        [".kt"] = Kotlin,
        [".kts"] = Kotlin,
        [".swift"] = new(FormatKind.Text, "swift", "Swift"),
        [".c"] = C,
        [".h"] = C,
        [".cpp"] = Cpp,
        [".cc"] = Cpp,
        [".cxx"] = Cpp,
        [".hpp"] = Cpp,
        [".rb"] = new(FormatKind.Text, "ruby", "Ruby"),
        [".php"] = new(FormatKind.Text, "php", "PHP"),
        [".lua"] = new(FormatKind.Text, "lua", "Lua"),
        [".r"] = new(FormatKind.Text, "r", "R"),
    }.ToFrozenDictionary(StringComparer.OrdinalIgnoreCase);

    /// <summary>Anything with no known extension (and untitled-less fallbacks): editor only.</summary>
    public static FormatInfo PlainText { get; } = new(FormatKind.Text, "plaintext", "Plain Text");

    /// <summary>The format of a file, from its extension. Unknown or missing extensions are plain text.</summary>
    public static FormatInfo FromPath(string? path)
    {
        if (string.IsNullOrEmpty(path))
        {
            return PlainText;
        }

        string extension = Path.GetExtension(path);
        return ByExtension.TryGetValue(extension, out FormatInfo? info) ? info : PlainText;
    }

    /// <summary>
    /// The format of a document that is open: <see cref="FromPath"/>, except that the document decides whether it is a picture. The two
    /// disagree after a rename to another kind of extension, until the file is read again (ADR 0875).
    /// </summary>
    public static FormatInfo Of(TextDocument document, string? path)
    {
        ArgumentNullException.ThrowIfNull(document);
        FormatInfo byPath = FromPath(path);
        return document.IsText == (byPath.Kind != FormatKind.Image) ? byPath : document.IsText ? PlainText : OtherImage;
    }

    /// <summary>
    /// True when the file name has an extension Folio knows (the table above): the workspace tree's "supported types only"
    /// filter (ADR 0520). Files with other extensions can still be opened as plain text.
    /// </summary>
    public static bool IsKnownExtension(string fileName) =>
        !string.IsNullOrEmpty(fileName) && ByExtension.ContainsKey(Path.GetExtension(fileName));

    /// <summary>
    /// The format given to a new untitled tab. SPEC does not say; Folio is a Markdown tool, so a new tab
    /// starts as Markdown (ADR 0063). Saving it under another extension changes the format.
    /// </summary>
    public static FormatInfo Untitled => Markdown;

    /// <summary>
    /// True when the format has a rendered view: Markdown, HTML, CSV/TSV, logs (ADR 0874), notebooks and images (ADR 0875), and LaTeX (its compiled PDF, folio-7kw.4, ADR 0201 and
    /// 0203; ADR 0200 had removed it). Plain text and code are text-only.
    /// </summary>
    public bool HasRenderedView => Kind is not FormatKind.Text;

    /// <summary>
    /// True when the rendered view is not the editor page's own preview but a separate view the shell lays out beside the page
    /// (ADR 0406): HTML (the isolated HTML view, SPEC 5.6) and LaTeX (the PDF view, ADR 0203). Their editor page always shows Raw.
    /// </summary>
    public bool HasIsolatedRenderedView => Kind is FormatKind.Html or FormatKind.LaTeX;

    /// <summary>The view modes a tab of this format offers: all three when a rendered view exists, otherwise raw only; a raster image has no text to show raw.</summary>
    public IReadOnlyList<ViewMode> AvailableViewModes => Kind == FormatKind.Image ? RenderedOnly : HasRenderedView ? AllModes : RawOnly;

    /// <summary><paramref name="wanted"/> when the format offers it, else Raw, or the one view the format has.</summary>
    public ViewMode NearestViewMode(ViewMode wanted) => AvailableViewModes.Contains(wanted) ? wanted : AvailableViewModes[0];

    /// <summary>The extension (with dot) used when suggesting a name for an untitled document.</summary>
    public string DefaultExtension => Kind switch
    {
        FormatKind.Markdown => ".md",
        FormatKind.Html => ".html",
        FormatKind.LaTeX => ".tex",
        FormatKind.DelimitedText => LanguageId == "tsv" ? ".tsv" : ".csv",
        FormatKind.Log => LanguageId == "jsonl" ? ".jsonl" : ".log",
        FormatKind.Notebook => ".ipynb",
        FormatKind.Svg => ".svg",
        _ => ".txt",
    };

    /// <summary>File type groups for Open dialogs: everything Folio knows, then each family, then all files.</summary>
    public static IReadOnlyList<FileTypeFilter> OpenFilters { get; } =
    [
        new("Supported documents", ["md", "markdown", "mdx", "html", "htm", "tex", "csv", "tsv", "log", "jsonl", "ndjson", "ipynb", "png", "jpg", "jpeg", "gif", "webp", "svg", "txt", "json", "yaml", "yml", "toml", "xml"]),
        new("Markdown", ["md", "markdown", "mdx"]),
        new("HTML", ["html", "htm"]),
        new("LaTeX", ["tex"]),
        new("CSV and TSV", ["csv", "tsv"]),
        new("Logs", ["log", "jsonl", "ndjson"]),
        new("Jupyter notebooks", ["ipynb"]),
        new("Images", ["png", "jpg", "jpeg", "gif", "webp", "svg"]),
        new("All files", ["*"]),
    ];

    /// <summary>File type groups for Save As: this format first, then all files.</summary>
    public IReadOnlyList<FileTypeFilter> SaveFilters
    {
        get
        {
            string ext = DefaultExtension[1..];
            return [new FileTypeFilter(DisplayName, [ext]), new FileTypeFilter("All files", ["*"])];
        }
    }
}
