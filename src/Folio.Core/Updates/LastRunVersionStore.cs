using System.Text;
using Folio.Core.IO;
using Folio.Core.Paths;

namespace Folio.Core.Updates;

/// <summary>
/// Remembers which version of Folio ran last (ADR 0822), so the first start after an update can say what is new. One small
/// text file in the state folder, not a setting: it is Folio's own bookkeeping and not something to edit. Never throws for
/// file problems; a version that cannot be recorded only means the notice may show again or not at all.
/// </summary>
public sealed class LastRunVersionStore(AppPaths paths)
{
    private readonly string _path = (paths ?? throw new ArgumentNullException(nameof(paths))).LastRunVersionFile;

    /// <summary>The recorded version, or null when none was recorded or the file is unreadable.</summary>
    public string? Read()
    {
        try
        {
            if (!File.Exists(_path))
            {
                return null;
            }

            string text = Encoding.UTF8.GetString(SharedFile.ReadUpTo(_path, 256)).Trim();
            return SemanticVersion.TryParse(text, out _) ? text : null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    /// <summary>Records <paramref name="version"/> as the one that ran last. False when it could not be written.</summary>
    public bool Write(string version)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(version);
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
            AtomicFile.WriteAllBytes(_path, Encoding.UTF8.GetBytes(version.Trim()));
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }
}
