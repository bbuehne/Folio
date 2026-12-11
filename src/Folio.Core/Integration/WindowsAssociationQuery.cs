using System.Runtime.InteropServices;
using System.Runtime.Versioning;

namespace Folio.Core.Integration;

/// <summary>
/// <see cref="IAssociationQuery"/> over <c>AssocQueryStringW</c> (shlwapi; ADR 0735). Read only: it resolves the current
/// user's defaults (including the protected <c>UserChoice</c>) and writes nothing, so it is safe in tests too.
/// <c>ASSOCSTR_PROGID</c> (Windows 10 and later) is "the ProgId ... based on user default settings" (shlwapi.h);
/// <c>ASSOCSTR_EXECUTABLE</c> is the executable of the <c>open</c> verb. <c>ASSOCF_INIT_IGNOREUNKNOWN</c> makes an
/// extension without a default fail instead of answering with the "Unknown" class (<c>OpenWith.exe</c>).
/// </summary>
[SupportedOSPlatform("windows")]
public sealed partial class WindowsAssociationQuery : IAssociationQuery
{
    // shlwapi.h (Windows SDK 10.0.26100): ASSOCF and ASSOCSTR values.
    private const uint AssocfNoTruncate = 0x00000020;
    private const uint AssocfInitIgnoreUnknown = 0x00000400;
    private const int AssocstrExecutable = 2;
    private const int AssocstrProgId = 20;
    private const int SOk = 0;
    private const int Capacity = 1024;

    public string? DefaultProgId(string extension) => Query(AssocstrProgId, extension, verb: null);

    public string? DefaultExecutable(string extension) => Query(AssocstrExecutable, extension, verb: "open");

    private static string? Query(int what, string extension, string? verb)
    {
        ArgumentException.ThrowIfNullOrEmpty(extension);
        if (!extension.StartsWith('.'))
        {
            throw new ArgumentException("An extension starts with a dot.", nameof(extension));
        }

        char[] buffer = new char[Capacity];
        uint length = Capacity;
        int hr = AssocQueryStringW(AssocfNoTruncate | AssocfInitIgnoreUnknown, what, extension, verb, buffer, ref length);
        if (hr != SOk || length == 0)
        {
            return null; // no association, or longer than any path Folio compares with (E_POINTER with NOTRUNCATE)
        }

        string text = new string(buffer, 0, (int)length).TrimEnd('\0');
        return text.Length == 0 ? null : text;
    }

    [LibraryImport("shlwapi.dll", StringMarshalling = StringMarshalling.Utf16)]
    private static partial int AssocQueryStringW(
        uint flags, int str, string pszAssoc, string? pszExtra, [Out] char[] pszOut, ref uint pcchOut);
}
