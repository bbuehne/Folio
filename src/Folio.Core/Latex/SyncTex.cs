using System.Globalization;
using System.IO.Compression;
using Folio.Core.Paths;

namespace Folio.Core.Latex;

/// <summary>
/// A rectangle on a PDF page, in PDF points (1/72 inch, "big points"), measured from the page's top-left corner with y going
/// down: the coordinate system SyncTeX itself uses (folio-7kw.5, ADR 0848).
/// </summary>
public readonly record struct SyncTexRect(double Left, double Top, double Width, double Height)
{
    /// <summary>Right edge.</summary>
    public double Right => Left + Width;

    /// <summary>Bottom edge.</summary>
    public double Bottom => Top + Height;
}

/// <summary>Where a source line is in the PDF: its page (1-based) and the boxes it set there (at least one).</summary>
public sealed record SyncTexForwardResult(int Page, IReadOnlyList<SyncTexRect> Boxes);

/// <summary>The source of a point in the PDF: a file of the project (full path) and a 1-based line.</summary>
public sealed record SyncTexInverseResult(string Path, int Line);

/// <summary>What <see cref="SyncTexReader"/> may read and what counts as the project.</summary>
public sealed record SyncTexReadOptions
{
    /// <summary>The root document's folder: relative input names resolve against it, and files below it belong to the project.</summary>
    public required string RootDirectory { get; init; }

    /// <summary>Further files of the project outside <see cref="RootDirectory"/> (the compile's dependencies on disk).</summary>
    public IReadOnlyCollection<string> ProjectFiles { get; init; } = [];

    /// <summary>The most bytes read after decompression. A larger file is refused (no SyncTeX for that compile).</summary>
    public long MaxBytes { get; init; } = 256L * 1024 * 1024;

    /// <summary>The most box, glue, kern and math records kept. More is refused.</summary>
    public int MaxRecords { get; init; } = 5_000_000;

    /// <summary>The most <c>Input:</c> lines kept.</summary>
    public int MaxInputs { get; init; } = 20_000;

    /// <summary>The longest line read; longer lines are skipped as malformed.</summary>
    public int MaxLineLength { get; init; } = 32 * 1024;

    /// <summary>Forward search looks this many lines below and above the asked line when nothing was typeset from it.</summary>
    public int MaxLineSearch { get; init; } = 60;
}

/// <summary>A read SyncTeX file, or why there is none.</summary>
public sealed record SyncTexReadResult(SyncTexDocument? Document, string? Problem);

/// <summary>
/// A clean-room reader of the SyncTeX file format (folio-7kw.5, ADR 0848), written from the format's documentation
/// (<c>synctex(5)</c>, MIT-licensed SyncTeX distribution); no code of the reference parser is used. Reads <c>.synctex.gz</c> (or an
/// uncompressed <c>.synctex</c>) into a compact table of records, bounded in size and record count. Never throws for bad data:
/// a malformed line is skipped, a file over the bounds or unreadable gives a <see cref="SyncTexReadResult.Problem"/>.
/// </summary>
public static class SyncTexReader
{
    /// <summary>One big point (1/72 in) in TeX scaled points: 65536 sp/pt × 72.27 pt/in ÷ 72 bp/in.</summary>
    internal const double ScaledPointsPerBigPoint = 65781.76;

    /// <summary>Reads the SyncTeX file at <paramref name="path"/>.</summary>
    public static SyncTexReadResult ReadFile(string path, SyncTexReadOptions options)
    {
        ArgumentNullException.ThrowIfNull(path);
        ArgumentNullException.ThrowIfNull(options);
        try
        {
            using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 64 * 1024);
            return Read(stream, options);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            return new SyncTexReadResult(null, "The SyncTeX file could not be read: " + ex.Message);
        }
    }

    /// <summary>Reads SyncTeX data from <paramref name="stream"/>: gzip-compressed (detected by its magic bytes) or plain text.</summary>
    public static SyncTexReadResult Read(Stream stream, SyncTexReadOptions options)
    {
        ArgumentNullException.ThrowIfNull(stream);
        ArgumentNullException.ThrowIfNull(options);
        try
        {
            Stream source = stream;
            GZipStream? gzip = null;
            if (stream.CanSeek)
            {
                int b1 = stream.ReadByte();
                int b2 = stream.ReadByte();
                stream.Seek(-((b1 >= 0 ? 1 : 0) + (b2 >= 0 ? 1 : 0)), SeekOrigin.Current);
                if (b1 == 0x1F && b2 == 0x8B)
                {
                    gzip = new GZipStream(stream, CompressionMode.Decompress, leaveOpen: true);
                    source = gzip;
                }
            }
            else
            {
                gzip = new GZipStream(stream, CompressionMode.Decompress, leaveOpen: true);
                source = gzip;
            }

            using (gzip)
            {
                var parser = new Parser(options);
                return parser.Run(source);
            }
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException or NotSupportedException)
        {
            return new SyncTexReadResult(null, "The SyncTeX file is damaged: " + ex.Message);
        }
    }

    private sealed class LimitException(string message) : Exception(message);

    /// <summary>The line-oriented parser. One per read.</summary>
    private sealed class Parser(SyncTexReadOptions options)
    {
        private readonly List<SyncTexRecord> _records = [];
        private readonly List<SyncTexDocument.Sheet> _sheets = [];
        private readonly Dictionary<int, string> _inputNames = [];
        private readonly Stack<int> _open = new();
        private int _preUnit = 1;
        private int _preMagnification = 1000;
        private int _preXOffset;
        private int _preYOffset;
        private double? _postMagnification;
        private double? _postXOffset; // scaled points
        private double? _postYOffset;
        private int _section; // 0 preamble, 1 content, 2 postamble, 3 post scriptum
        private int _sheet = -1; // current page number while inside a sheet, else -1
        private int _sheetStart;
        private int _formDepth;
        private int _lastV;
        private bool _sawVersion;
        private bool _sawPostamble;

        public SyncTexReadResult Run(Stream source)
        {
            var reader = new LineReader(source, options.MaxBytes, options.MaxLineLength);
            try
            {
                while (reader.Next(out ReadOnlySpan<byte> line, out bool tooLong))
                {
                    if (!tooLong)
                    {
                        Line(line);
                    }
                }
            }
            catch (LimitException ex)
            {
                return new SyncTexReadResult(null, ex.Message);
            }

            if (!_sawVersion)
            {
                return new SyncTexReadResult(null, "The file is not SyncTeX data.");
            }

            if (_sheet >= 0)
            {
                EndSheet(_sheet); // a truncated file: keep what was read of its last page
            }

            double unit = Math.Max(_preUnit, 1) / ScaledPointsPerBigPoint * (Math.Max(_preMagnification, 1) / 1000.0);
            if (_postMagnification is { } post && post > 0 && double.IsFinite(post))
            {
                unit *= post;
            }

            double xOffset = _postXOffset is { } px ? px / ScaledPointsPerBigPoint : _preXOffset * (Math.Max(_preUnit, 1) / ScaledPointsPerBigPoint);
            double yOffset = _postYOffset is { } py ? py / ScaledPointsPerBigPoint : _preYOffset * (Math.Max(_preUnit, 1) / ScaledPointsPerBigPoint);
            var inputs = new Dictionary<int, string>();
            foreach ((int tag, string name) in _inputNames)
            {
                if (ResolveInput(name, options) is { } path)
                {
                    inputs[tag] = path;
                }
            }

            var document = new SyncTexDocument([.. _records], [.. _sheets], inputs, unit, xOffset, yOffset, !_sawPostamble, options.MaxLineSearch);
            return new SyncTexReadResult(document, null);
        }

        private void Line(ReadOnlySpan<byte> line)
        {
            if (line.Length == 0)
            {
                return;
            }

            if (TryField(line, "SyncTeX Version:"u8, out ReadOnlySpan<byte> version))
            {
                _sawVersion = Int(version, out _);
                return;
            }

            if (TryField(line, "Input:"u8, out ReadOnlySpan<byte> input))
            {
                Input(input);
                return;
            }

            switch (_section)
            {
                case 0:
                    Preamble(line);
                    return;
                case 1:
                    Content(line);
                    return;
                case 2:
                    if (line.StartsWith("Post scriptum:"u8) || line.StartsWith("Post Scriptum:"u8))
                    {
                        _section = 3;
                    }

                    return;
                default:
                    PostScriptum(line);
                    return;
            }
        }

        private void Preamble(ReadOnlySpan<byte> line)
        {
            if (line.StartsWith("Content:"u8))
            {
                _section = 1;
            }
            else if (TryField(line, "Magnification:"u8, out ReadOnlySpan<byte> m) && Int(m, out int mag))
            {
                _preMagnification = mag;
            }
            else if (TryField(line, "Unit:"u8, out ReadOnlySpan<byte> u) && Int(u, out int unit))
            {
                _preUnit = unit;
            }
            else if (TryField(line, "X Offset:"u8, out ReadOnlySpan<byte> x) && Int(x, out int xo))
            {
                _preXOffset = xo;
            }
            else if (TryField(line, "Y Offset:"u8, out ReadOnlySpan<byte> y) && Int(y, out int yo))
            {
                _preYOffset = yo;
            }
        }

        private void PostScriptum(ReadOnlySpan<byte> line)
        {
            if (TryField(line, "Magnification:"u8, out ReadOnlySpan<byte> m) && Real(m, out double mag))
            {
                _postMagnification = mag;
            }
            else if (TryField(line, "X Offset:"u8, out ReadOnlySpan<byte> x) && Dimension(x, out double xo))
            {
                _postXOffset = xo;
            }
            else if (TryField(line, "Y Offset:"u8, out ReadOnlySpan<byte> y) && Dimension(y, out double yo))
            {
                _postYOffset = yo;
            }
        }

        private void Input(ReadOnlySpan<byte> rest)
        {
            int colon = rest.IndexOf((byte)':');
            if (colon <= 0 || !Int(rest[..colon], out int tag) || tag < 0)
            {
                return;
            }

            if (!_inputNames.ContainsKey(tag) && _inputNames.Count >= options.MaxInputs)
            {
                throw new LimitException("The SyncTeX file names too many input files.");
            }

            string name;
            try
            {
                name = new System.Text.UTF8Encoding(false, true).GetString(rest[(colon + 1)..]).Trim();
            }
            catch (System.Text.DecoderFallbackException)
            {
                name = System.Text.Encoding.Latin1.GetString(rest[(colon + 1)..]).Trim();
            }

            if (name.Length > 0)
            {
                _inputNames[tag] = name;
            }
        }

        private void Content(ReadOnlySpan<byte> line)
        {
            byte kind = line[0];
            ReadOnlySpan<byte> rest = line[1..];
            switch (kind)
            {
                case (byte)'!':
                    return; // byte offset record
                case (byte)'{':
                    if (Int(rest, out int page) && page >= 1 && page <= PdfViewChannel.MaxPage)
                    {
                        if (_sheet >= 0)
                        {
                            EndSheet(_sheet);
                        }

                        _sheet = page;
                        _sheetStart = _records.Count;
                        _open.Clear();
                    }

                    return;
                case (byte)'}':
                    if (_sheet >= 0)
                    {
                        EndSheet(_sheet);
                        _sheet = -1;
                    }

                    return;
                case (byte)'<':
                    _formDepth++;
                    return;
                case (byte)'>':
                    _formDepth = Math.Max(0, _formDepth - 1);
                    return;
                case (byte)']':
                case (byte)')':
                    if (_formDepth == 0 && _sheet >= 0 && _open.Count > 0)
                    {
                        _open.Pop();
                    }

                    return;
            }

            if (line.StartsWith("Postamble:"u8))
            {
                if (_sheet >= 0)
                {
                    EndSheet(_sheet);
                    _sheet = -1;
                }

                _section = 2;
                _sawPostamble = true;
                return;
            }

            if (_formDepth > 0 || _sheet < 0)
            {
                return; // pdfTeX forms and stray records: not on a page
            }

            SyncTexKind? recordKind = kind switch
            {
                (byte)'[' => SyncTexKind.VBox,
                (byte)'(' => SyncTexKind.HBox,
                (byte)'v' => SyncTexKind.VoidVBox,
                (byte)'h' => SyncTexKind.VoidHBox,
                (byte)'k' => SyncTexKind.Kern,
                (byte)'g' => SyncTexKind.Glue,
                (byte)'$' => SyncTexKind.Math,
                (byte)'x' => SyncTexKind.Current,
                (byte)'r' => SyncTexKind.Rule,
                _ => null,
            };
            if (recordKind is not { } k || !Record(k, rest, out SyncTexRecord record))
            {
                return; // unknown or malformed: skipped
            }

            if (_records.Count >= options.MaxRecords)
            {
                throw new LimitException("The SyncTeX file is too large to use.");
            }

            _records.Add(record);
            if (k is SyncTexKind.VBox or SyncTexKind.HBox)
            {
                _open.Push(_records.Count - 1);
            }
        }

        private void EndSheet(int page)
        {
            _sheets.Add(new SyncTexDocument.Sheet(page, _sheetStart, _records.Count));
            _sheetStart = _records.Count;
            _open.Clear();
        }

        /// <summary>Parses <c>tag,line[,column]:h,v[:W,H,D]</c> (kern: <c>:W</c>).</summary>
        private bool Record(SyncTexKind kind, ReadOnlySpan<byte> rest, out SyncTexRecord record)
        {
            record = default;
            int c1 = rest.IndexOf((byte)':');
            if (c1 < 0)
            {
                return false;
            }

            ReadOnlySpan<byte> link = rest[..c1];
            ReadOnlySpan<byte> after = rest[(c1 + 1)..];
            int c2 = after.IndexOf((byte)':');
            ReadOnlySpan<byte> point = c2 < 0 ? after : after[..c2];
            ReadOnlySpan<byte> size = c2 < 0 ? [] : after[(c2 + 1)..];

            Span<int> numbers = stackalloc int[3];
            int count = Ints(link, numbers);
            if (count < 2 || numbers[0] < 0)
            {
                return false;
            }

            int tag = numbers[0];
            int lineNumber = numbers[1];

            int comma = point.IndexOf((byte)',');
            if (comma < 0 || !Int(point[..comma], out int h))
            {
                return false;
            }

            ReadOnlySpan<byte> vText = point[(comma + 1)..];
            int v;
            if (vText.SequenceEqual("="u8))
            {
                v = _lastV;
            }
            else if (Int(vText, out v))
            {
                _lastV = v;
            }
            else
            {
                return false;
            }

            int w = 0, height = 0, depth = 0;
            if (kind is SyncTexKind.VBox or SyncTexKind.HBox or SyncTexKind.VoidVBox or SyncTexKind.VoidHBox or SyncTexKind.Rule)
            {
                Span<int> dims = stackalloc int[3];
                if (Ints(size, dims) != 3)
                {
                    return false;
                }

                (w, height, depth) = (dims[0], dims[1], dims[2]);
            }
            else if (kind == SyncTexKind.Kern && size.Length > 0 && !Int(size, out w))
            {
                return false;
            }

            int parent = _open.Count > 0 ? _open.Peek() : -1;
            record = new SyncTexRecord(kind, tag, lineNumber, h, v, w, height, depth, parent);
            return true;
        }

        private static bool TryField(ReadOnlySpan<byte> line, ReadOnlySpan<byte> name, out ReadOnlySpan<byte> value)
        {
            if (line.StartsWith(name))
            {
                value = line[name.Length..];
                return true;
            }

            value = default;
            return false;
        }

        /// <summary>Up to <c>into.Length</c> comma-separated integers; returns how many, or -1 when one is malformed.</summary>
        private static int Ints(ReadOnlySpan<byte> text, Span<int> into)
        {
            int n = 0;
            while (text.Length > 0)
            {
                if (n == into.Length)
                {
                    return -1;
                }

                int comma = text.IndexOf((byte)',');
                ReadOnlySpan<byte> part = comma < 0 ? text : text[..comma];
                if (!Int(part, out into[n]))
                {
                    return -1;
                }

                n++;
                if (comma < 0)
                {
                    break;
                }

                text = text[(comma + 1)..];
            }

            return n;
        }

        private static bool Int(ReadOnlySpan<byte> text, out int value)
        {
            text = Trim(text);
            return int.TryParse(text, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out value);
        }

        private static bool Real(ReadOnlySpan<byte> text, out double value)
        {
            text = Trim(text);
            return double.TryParse(text, NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out value)
                && double.IsFinite(value);
        }

        /// <summary>A TeX dimension (<c>12.5pt</c>, <c>9472573sp</c>, <c>1in</c>...) in scaled points; a bare number is scaled points.</summary>
        private static bool Dimension(ReadOnlySpan<byte> text, out double scaledPoints)
        {
            scaledPoints = 0;
            text = Trim(text);
            int end = 0;
            while (end < text.Length && (char.IsAsciiDigit((char)text[end]) || text[end] is (byte)'.' or (byte)'-' or (byte)'+'))
            {
                end++;
            }

            if (!Real(text[..end], out double number))
            {
                return false;
            }

            ReadOnlySpan<byte> unitName = Trim(text[end..]);
            double pt = 65536;
            double? factor = unitName switch
            {
                [] or [(byte)'s', (byte)'p'] => 1,
                [(byte)'p', (byte)'t'] => pt,
                [(byte)'b', (byte)'p'] => ScaledPointsPerBigPoint,
                [(byte)'i', (byte)'n'] => 72.27 * pt,
                [(byte)'c', (byte)'m'] => 72.27 / 2.54 * pt,
                [(byte)'m', (byte)'m'] => 72.27 / 25.4 * pt,
                [(byte)'p', (byte)'c'] => 12 * pt,
                [(byte)'d', (byte)'d'] => 1238.0 / 1157 * pt,
                [(byte)'c', (byte)'c'] => 12 * 1238.0 / 1157 * pt,
                _ => null,
            };
            if (factor is not { } f)
            {
                return false;
            }

            scaledPoints = number * f;
            return double.IsFinite(scaledPoints);
        }

        private static ReadOnlySpan<byte> Trim(ReadOnlySpan<byte> text)
        {
            int start = 0;
            int end = text.Length;
            while (start < end && text[start] is (byte)' ' or (byte)'\t' or (byte)'\r')
            {
                start++;
            }

            while (end > start && text[end - 1] is (byte)' ' or (byte)'\t' or (byte)'\r')
            {
                end--;
            }

            return text[start..end];
        }
    }

    /// <summary>
    /// The project file an <c>Input:</c> name stands for, or null when it is not one: names are resolved against the root's folder
    /// (TeX's own rule for the primary input's folder), a name without extension tries <c>.tex</c>, and only files that exist and
    /// lie under the root's folder or are among the compile's dependencies count. TeX's bundle files (classes, packages) and the
    /// build folder never do, so inverse search can never open them.
    /// </summary>
    internal static string? ResolveInput(string name, SyncTexReadOptions options)
    {
        string root;
        try
        {
            root = Path.GetFullPath(options.RootDirectory);
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException)
        {
            return null;
        }

        foreach (string candidate in Candidates(name))
        {
            string full;
            try
            {
                full = Path.GetFullPath(Path.IsPathRooted(candidate) ? candidate : Path.Combine(root, candidate));
            }
            catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException)
            {
                continue;
            }

            if (!File.Exists(full))
            {
                continue;
            }

            if (IsUnder(full, root) || options.ProjectFiles.Contains(full, PathIdentity.Comparer))
            {
                return full;
            }
        }

        return null;
    }

    private static IEnumerable<string> Candidates(string name)
    {
        string trimmed = name.Trim().Trim('"');
        if (trimmed.Length == 0 || trimmed.IndexOf('\0') >= 0)
        {
            yield break;
        }

        yield return trimmed;
        if (Path.GetExtension(trimmed).Length == 0)
        {
            yield return trimmed + ".tex";
        }
    }

    private static bool IsUnder(string path, string folder)
    {
        string prefix = Path.EndsInDirectorySeparator(folder) ? folder : folder + Path.DirectorySeparatorChar;
        return path.StartsWith(prefix, PathIdentity.Comparison);
    }

    /// <summary>Reads lines of bytes, bounded in total and per line.</summary>
    private sealed class LineReader(Stream source, long maxBytes, int maxLineLength)
    {
        private readonly byte[] _buffer = new byte[64 * 1024];
        private readonly byte[] _line = new byte[maxLineLength];
        private int _start;
        private int _end;
        private long _total;
        private bool _eof;

        public bool Next(out ReadOnlySpan<byte> line, out bool tooLong)
        {
            int length = 0;
            tooLong = false;
            while (true)
            {
                if (_start == _end)
                {
                    if (_eof || !Fill())
                    {
                        line = _line.AsSpan(0, length);
                        return length > 0 || tooLong;
                    }
                }

                ReadOnlySpan<byte> available = _buffer.AsSpan(_start, _end - _start);
                int newline = available.IndexOf((byte)'\n');
                ReadOnlySpan<byte> part = newline < 0 ? available : available[..newline];
                if (!tooLong)
                {
                    if (length + part.Length > _line.Length)
                    {
                        tooLong = true;
                    }
                    else
                    {
                        part.CopyTo(_line.AsSpan(length));
                        length += part.Length;
                    }
                }

                if (newline < 0)
                {
                    _start = _end;
                    continue;
                }

                _start += newline + 1;
                line = tooLong ? [] : _line.AsSpan(0, length);
                return true;
            }
        }

        private bool Fill()
        {
            int read = source.Read(_buffer, 0, _buffer.Length);
            if (read <= 0)
            {
                _eof = true;
                return false;
            }

            _total += read;
            if (_total > maxBytes)
            {
                throw new LimitException($"The SyncTeX file is larger than {maxBytes / (1024 * 1024)} MB uncompressed.");
            }

            _start = 0;
            _end = read;
            return true;
        }
    }
}

/// <summary>The kinds of SyncTeX records Folio keeps.</summary>
internal enum SyncTexKind : byte
{
    VBox = 0,
    HBox,
    VoidVBox,
    VoidHBox,
    Kern,
    Glue,
    Math,
    Current,
    Rule,
}

/// <summary>One record, in SyncTeX's own units (scaled by the file's unit); <paramref name="Parent"/> is the enclosing box's index or -1.</summary>
internal readonly record struct SyncTexRecord(SyncTexKind Kind, int Tag, int Line, int H, int V, int Width, int Height, int Depth, int Parent)
{
    public bool IsHorizontalBox => Kind is SyncTexKind.HBox or SyncTexKind.VoidHBox;

    public bool IsBox => Kind is SyncTexKind.HBox or SyncTexKind.VoidHBox or SyncTexKind.VBox or SyncTexKind.VoidVBox;
}

/// <summary>
/// The SyncTeX data of one compile (folio-7kw.5, ADR 0848): forward search (file and line to page and boxes) and inverse search
/// (page and point to file and line). Immutable after reading; safe to query from any thread.
/// </summary>
public sealed class SyncTexDocument
{
    internal readonly record struct Sheet(int Page, int Start, int End);

    private const int MaxBoxes = 64;

    private readonly SyncTexRecord[] _records;
    private readonly Sheet[] _sheets;
    private readonly IReadOnlyDictionary<int, string> _inputs;
    private readonly double _unit;
    private readonly double _xOffset;
    private readonly double _yOffset;
    private readonly int _maxLineSearch;
    private readonly Lock _indexGate = new();
    private Dictionary<long, List<int>>? _byTagLine;

    internal SyncTexDocument(SyncTexRecord[] records, Sheet[] sheets, IReadOnlyDictionary<int, string> inputs, double unit, double xOffset, double yOffset, bool truncated, int maxLineSearch)
    {
        _records = records;
        _sheets = sheets;
        _inputs = inputs;
        _unit = unit;
        _xOffset = xOffset;
        _yOffset = yOffset;
        IsTruncated = truncated;
        _maxLineSearch = Math.Max(0, maxLineSearch);
    }

    /// <summary>The project files the PDF was typeset from (full paths).</summary>
    public IReadOnlyCollection<string> Inputs => [.. _inputs.Values.Distinct(PathIdentity.Comparer)];

    /// <summary>The pages with SyncTeX data.</summary>
    public int PageCount => _sheets.Length == 0 ? 0 : _sheets.Max(s => s.Page);

    /// <summary>Records kept (for diagnostics and tests).</summary>
    public int RecordCount => _records.Length;

    /// <summary>True when the file had no postamble: TeX did not finish writing it.</summary>
    public bool IsTruncated { get; }

    /// <summary>True when <paramref name="path"/> is one of <see cref="Inputs"/>.</summary>
    public bool HasInput(string path) => _inputs.Values.Contains(Normalize(path), PathIdentity.Comparer);

    /// <summary>
    /// Where line <paramref name="line"/> (1-based) of <paramref name="path"/> was typeset: the first page that has it and the line
    /// boxes there. When nothing came from that exact line (a blank line, a comment), the nearest line below, then above, within
    /// <see cref="SyncTexReadOptions.MaxLineSearch"/> lines. Null when the file is not part of the document or nothing is near.
    /// </summary>
    public SyncTexForwardResult? Forward(string path, int line)
    {
        ArgumentNullException.ThrowIfNull(path);
        string full = Normalize(path);
        int[] tags = [.. _inputs.Where(p => PathIdentity.Equals(p.Value, full)).Select(p => p.Key)];
        if (tags.Length == 0 || line < 1)
        {
            return null;
        }

        Dictionary<long, List<int>> index = Index();
        for (int delta = 0; delta <= _maxLineSearch; delta++)
        {
            foreach (int candidate in delta == 0 ? [line] : new[] { line + delta, line - delta })
            {
                if (candidate < 1)
                {
                    continue;
                }

                var matches = new List<int>();
                foreach (int tag in tags)
                {
                    if (index.TryGetValue(Key(tag, candidate), out List<int>? found))
                    {
                        matches.AddRange(found);
                    }
                }

                if (matches.Count > 0 && Boxes(matches) is { } result)
                {
                    return result;
                }
            }
        }

        return null;
    }

    /// <summary>
    /// The source of the point (<paramref name="x"/>, <paramref name="y"/>) on <paramref name="page"/>, in PDF points from the page's
    /// top-left corner: the smallest line box holding the point, refined to the glue, kern or math record just left of it (the
    /// word's own source line, which in a paragraph differs from the box's), else the nearest line box. Only project files are
    /// returned; a point in text from elsewhere (a class file) gives its nearest enclosing box from the project, or null.
    /// </summary>
    public SyncTexInverseResult? Inverse(int page, double x, double y)
    {
        if (!double.IsFinite(x) || !double.IsFinite(y))
        {
            return null;
        }

        var ranges = _sheets.Where(s => s.Page == page).ToArray();
        if (ranges.Length == 0)
        {
            return null;
        }

        int best = -1;
        double bestArea = double.MaxValue;
        foreach (Sheet sheet in ranges)
        {
            for (int i = sheet.Start; i < sheet.End; i++)
            {
                SyncTexRecord r = _records[i];
                if (!r.IsHorizontalBox)
                {
                    continue;
                }

                SyncTexRect rect = Rect(r);
                if (x >= rect.Left && x <= rect.Right && y >= rect.Top && y <= rect.Bottom)
                {
                    double area = rect.Width * rect.Height;
                    if (area < bestArea)
                    {
                        bestArea = area;
                        best = i;
                    }
                }
            }
        }

        if (best >= 0)
        {
            int child = ChildLeftOf(ranges, best, x);
            if (child >= 0 && Source(child) is { } fromChild)
            {
                return fromChild;
            }

            // The box itself, or an enclosing line box; not a page-level vertical box, whose line says nothing about the point.
            for (int at = best; at >= 0; at = _records[at].Parent)
            {
                if (_records[at].IsHorizontalBox && Source(at) is { } fromBox)
                {
                    return fromBox;
                }
            }
        }

        // Not inside any line box (a margin, between lines): the nearest line box from the project.
        int nearest = -1;
        double nearestDistance = double.MaxValue;
        foreach (Sheet sheet in ranges)
        {
            for (int i = sheet.Start; i < sheet.End; i++)
            {
                SyncTexRecord r = _records[i];
                if (!r.IsHorizontalBox || !_inputs.ContainsKey(r.Tag) || r.Line < 1)
                {
                    continue;
                }

                SyncTexRect rect = Rect(r);
                double dx = x < rect.Left ? rect.Left - x : x > rect.Right ? x - rect.Right : 0;
                double dy = y < rect.Top ? rect.Top - y : y > rect.Bottom ? y - rect.Bottom : 0;
                double distance = (dx * dx) + (dy * dy);
                if (distance < nearestDistance)
                {
                    nearestDistance = distance;
                    nearest = i;
                }
            }
        }

        if (nearest < 0)
        {
            return null;
        }

        int refined = ChildLeftOf(ranges, nearest, x);
        return (refined >= 0 ? Source(refined) : null) ?? Source(nearest);
    }

    /// <summary>The visible rectangle of a record in PDF points (top-left origin): boxes by their size, other records as a thin mark.</summary>
    internal SyncTexRect Rect(SyncTexRecord r)
    {
        double left = (r.H * _unit) + _xOffset;
        double baseline = (r.V * _unit) + _yOffset;
        double width = r.Width * _unit;
        double height = r.Height * _unit;
        double depth = r.Depth * _unit;
        if (width < 0)
        {
            left += width; // right-to-left boxes have a negative width
            width = -width;
        }

        return new SyncTexRect(left, baseline - height, width, Math.Max(0, height + depth));
    }

    private SyncTexInverseResult? Source(int index)
    {
        SyncTexRecord r = _records[index];
        return r.Line >= 1 && _inputs.TryGetValue(r.Tag, out string? path) ? new SyncTexInverseResult(path, r.Line) : null;
    }

    /// <summary>The direct child of box <paramref name="box"/> whose start is the last one at or left of <paramref name="x"/> (else the first).</summary>
    private int ChildLeftOf(Sheet[] ranges, int box, double x)
    {
        int left = -1;
        double leftH = double.MinValue;
        int first = -1;
        double firstH = double.MaxValue;
        foreach (Sheet sheet in ranges)
        {
            if (box < sheet.Start || box >= sheet.End)
            {
                continue;
            }

            for (int i = box + 1; i < sheet.End; i++)
            {
                SyncTexRecord r = _records[i];
                if (r.Parent < box)
                {
                    break; // records are in document order: the box's children follow it until something outside it
                }

                if (r.Parent != box || !_inputs.ContainsKey(r.Tag) || r.Line < 1)
                {
                    continue;
                }

                double h = (r.H * _unit) + _xOffset;
                if (h <= x && h >= leftH)
                {
                    leftH = h;
                    left = i;
                }

                if (h < firstH)
                {
                    firstH = h;
                    first = i;
                }
            }
        }

        return left >= 0 ? left : first;
    }

    /// <summary>The boxes of <paramref name="matches"/> on the first page that has any: the line boxes holding glue, kern and math from the line, else the matched boxes themselves.</summary>
    private SyncTexForwardResult? Boxes(List<int> matches)
    {
        var byPage = new SortedDictionary<int, (List<int> Points, List<int> Boxes)>();
        foreach (int index in matches)
        {
            int page = PageOf(index);
            if (page < 1)
            {
                continue;
            }

            if (!byPage.TryGetValue(page, out var lists))
            {
                lists = ([], []);
                byPage[page] = lists;
            }

            SyncTexRecord r = _records[index];
            if (r.IsBox)
            {
                lists.Boxes.Add(index);
            }
            else
            {
                int at = r.Parent;
                while (at >= 0 && !_records[at].IsHorizontalBox)
                {
                    at = _records[at].Parent;
                }

                if (at >= 0)
                {
                    lists.Points.Add(at);
                }
            }
        }

        foreach ((int page, (List<int> points, List<int> boxes)) in byPage)
        {
            List<int> chosen = points.Count > 0 ? points : boxes;
            var rects = new List<SyncTexRect>();
            foreach (int index in chosen.Distinct().Order())
            {
                SyncTexRect rect = Rect(_records[index]);
                if (rect.Width <= 0 && rect.Height <= 0)
                {
                    continue;
                }

                rects.Add(rect);
                if (rects.Count == MaxBoxes)
                {
                    break;
                }
            }

            if (rects.Count > 0)
            {
                return new SyncTexForwardResult(page, rects);
            }
        }

        return null;
    }

    private int PageOf(int index)
    {
        foreach (Sheet sheet in _sheets)
        {
            if (index >= sheet.Start && index < sheet.End)
            {
                return sheet.Page;
            }
        }

        return -1;
    }

    private Dictionary<long, List<int>> Index()
    {
        lock (_indexGate)
        {
            if (_byTagLine is { } built)
            {
                return built;
            }

            var index = new Dictionary<long, List<int>>();
            for (int i = 0; i < _records.Length; i++)
            {
                SyncTexRecord r = _records[i];
                if (r.Line < 1 || !_inputs.ContainsKey(r.Tag))
                {
                    continue;
                }

                long key = Key(r.Tag, r.Line);
                if (!index.TryGetValue(key, out List<int>? list))
                {
                    list = [];
                    index[key] = list;
                }

                list.Add(i);
            }

            _byTagLine = index;
            return index;
        }
    }

    private static long Key(int tag, int line) => ((long)tag << 32) | (uint)line;

    private static string Normalize(string path)
    {
        try
        {
            return Path.GetFullPath(path);
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException)
        {
            return path;
        }
    }
}
