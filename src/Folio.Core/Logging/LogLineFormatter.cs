using System.Globalization;
using System.Text;
using Microsoft.Extensions.Logging;

namespace Folio.Core.Logging;

/// <summary>Formats one event as one line: <c>timestamp [LVL] category message | exception</c>.</summary>
internal static class LogLineFormatter
{
    public static string Format(DateTimeOffset timestamp, LogLevel level, string category, string message, Exception? exception)
    {
        var sb = new StringBuilder(64 + category.Length + message.Length);
        sb.Append(timestamp.ToString("yyyy-MM-dd'T'HH:mm:ss.fffzzz", CultureInfo.InvariantCulture));
        sb.Append(" [").Append(ShortLevel(level)).Append("] ");
        AppendEscaped(sb, category);
        sb.Append(' ');
        AppendEscaped(sb, message);
        if (exception is not null)
        {
            sb.Append(" | ");
            AppendEscaped(sb, SafeToString(exception));
        }

        return sb.ToString();
    }

    private static string SafeToString(Exception exception)
    {
        try
        {
            return exception.ToString();
        }
        catch (Exception)
        {
            return exception.GetType().FullName ?? "Exception";
        }
    }

    /// <summary>Keeps one event on one line: CR, LF and other control characters become visible escapes.</summary>
    private static void AppendEscaped(StringBuilder sb, string text)
    {
        foreach (char c in text)
        {
            switch (c)
            {
                case '\r': sb.Append("\\r"); break;
                case '\n': sb.Append("\\n"); break;
                case '\t': sb.Append("\\t"); break;
                default:
                    if (char.IsControl(c))
                    {
                        sb.Append("\\u").Append(((int)c).ToString("x4", CultureInfo.InvariantCulture));
                    }
                    else
                    {
                        sb.Append(c);
                    }

                    break;
            }
        }
    }

    private static string ShortLevel(LogLevel level) => level switch
    {
        LogLevel.Trace => "TRC",
        LogLevel.Debug => "DBG",
        LogLevel.Information => "INF",
        LogLevel.Warning => "WRN",
        LogLevel.Error => "ERR",
        LogLevel.Critical => "CRT",
        _ => "???",
    };
}
