using Folio.Core.SessionBridge;
using Xunit;
using static Folio.Core.Tests.TestPath;

namespace Folio.Core.Tests.SessionBridge;

/// <summary>
/// Keeps the <c>folio-link</c> mod (connectors/folio-link, ADR 0867) and the codec from drifting apart. The mod's own tests assert
/// that <c>to-folio.jsonl</c> is exactly what it sends and that it understands every line of <c>to-session.jsonl</c>; these assert that
/// Folio reads the first and writes the second.
/// </summary>
public class FolioLinkSampleTests
{
    [Fact]
    public void Every_line_the_mod_sends_is_read_and_can_be_relayed()
    {
        string[] lines = Read("to-folio.jsonl");
        Assert.NotEmpty(lines);

        foreach (string line in lines)
        {
            SessionParseResult result = SessionBridgeCodec.Parse(HereInJson(line), SessionBridgeDirection.ToFolio);
            Assert.True(result.IsValid, $"{result.Error?.Message}: {line[..Math.Min(line.Length, 200)]}");

            // The relay writes each message again, with its own escaping: it must still fit in a line.
            Assert.NotEmpty(SessionBridgeCodec.SerializeToUtf8(result.Message!));
        }
    }

    [Fact]
    public void Folio_writes_the_lines_the_mod_is_tested_with()
    {
        SessionMessage[] messages =
        [
            new SessionWelcome(1),
            new SessionWelcome(3),
            new SessionWaiting(SessionBridgeProtocol.WaitReasons.Permission, "Folio asks whether this session may connect."),
            new SessionAnswer("s-1", "q1", "With é, \"quotes\"\nand a line.", ["Tabs", "Spaces"]),
            new SessionAnswer("s-1", "q2", null, ["Tabs"]),
            new SessionAnswer("s-1", "q2", "No.", [], AsCorrection: true),
            SessionBridgeCodec.Error(SessionBridgeProtocol.ErrorCodes.ConnectorOff, "The connector is off."),
            SessionBridgeCodec.Error(SessionBridgeProtocol.ErrorCodes.UnknownItem, "There is no such item.", "q1"),
        ];

        Assert.Equal(messages.Select(SessionBridgeCodec.Serialize), Read("to-session.jsonl"));
    }

    private static string[] Read(string name) =>
        File.ReadAllLines(Path.Combine(RepoRoot(), "connectors", "folio-link", "tests", "samples", name));

    private static string RepoRoot()
    {
        DirectoryInfo? directory = new(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "Folio.slnx")))
        {
            directory = directory.Parent;
        }

        return directory?.FullName ?? throw new InvalidOperationException("The repository root was not found.");
    }
}
