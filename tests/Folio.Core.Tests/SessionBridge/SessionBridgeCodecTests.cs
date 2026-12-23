using System.Text;
using Folio.Core.SessionBridge;
using Xunit;
using Codes = Folio.Core.SessionBridge.SessionBridgeProtocol.ErrorCodes;

namespace Folio.Core.Tests.SessionBridge;

/// <summary>The session bridge codec (ADR 0840): round trips of every message, and strict validation of everything a session or
/// Folio may send.</summary>
public sealed class SessionBridgeCodecTests
{
    private static SessionMessage RoundTrip(SessionMessage message)
    {
        string line = SessionBridgeCodec.Serialize(message);
        Assert.DoesNotContain('\n', line);
        SessionParseResult parsed = SessionBridgeCodec.Parse(line, SessionBridgeCodec.DirectionOf(message.Type)!.Value);
        Assert.Null(parsed.Error);
        return parsed.Message!;
    }

    private static SessionError ToFolioError(string line)
    {
        SessionParseResult parsed = SessionBridgeCodec.Parse(line, SessionBridgeDirection.ToFolio);
        Assert.Null(parsed.Message);
        return parsed.Error!;
    }

    private static string Code(string line) => ToFolioError(line).Code;

    [Fact]
    public void Hello_And_Welcome_RoundTrip()
    {
        var hello = new SessionHello("s-1", "Folio work", @"C:\Users\me\Development\Folio", "folio-link/0.1", 1);
        Assert.Equal(hello, RoundTrip(hello));
        Assert.Equal(hello with { Protocol = null }, RoundTrip(hello with { Protocol = null }));
        Assert.Equal(new SessionWelcome(1), RoundTrip(new SessionWelcome(1)));
    }

    [Fact]
    public void HelloRoot_RoundTrips_AtProtocol3_AndIsLeftOutWhenAbsent()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "Uses Windows paths.");
        var hello = new SessionHello("s-1", "Folio work", @"C:\Users\me\Development\Folio\.claude\worktrees\a1", "folio-link/0.2", 3, @"C:\Users\me\Development\Folio");
        Assert.Equal(hello, RoundTrip(hello));
        Assert.Equal(
            """{"type":"hello","session":"s-1","name":"n","cwd":"C:\\src","client":"c","protocol":3,"root":"C:\\src"}""",
            SessionBridgeCodec.Serialize(new SessionHello("s-1", "n", @"C:\src", "c", 3, @"C:\src")));
        Assert.DoesNotContain("root", SessionBridgeCodec.Serialize(hello with { Root = null }), StringComparison.Ordinal);
        Assert.Equal(@"\\server\share\repo", ((SessionHello)RoundTrip(hello with { Root = @"\\server\share\repo" })).Root);
    }

    [Theory]
    [InlineData("""{"type":"hello","session":"s","name":"n","cwd":"c","client":"x","root":"C:\\src"}""")] // no protocol means 1
    [InlineData("""{"type":"hello","session":"s","name":"n","cwd":"c","client":"x","protocol":2,"root":"C:\\src"}""")] // 2 has no root
    [InlineData("""{"type":"hello","session":"s","name":"n","cwd":"c","client":"x","protocol":3,"root":"src\\repo"}""")] // relative
    [InlineData("""{"type":"hello","session":"s","name":"n","cwd":"c","client":"x","protocol":3,"root":"C:src"}""")] // drive-relative
    [InlineData("""{"type":"hello","session":"s","name":"n","cwd":"c","client":"x","protocol":3,"root":"\\src"}""")] // rooted, no drive
    [InlineData("""{"type":"hello","session":"s","name":"n","cwd":"c","client":"x","protocol":3,"root":""}""")] // empty
    [InlineData("""{"type":"hello","session":"s","name":"n","cwd":"c","client":"x","protocol":3,"root":"C:\\a\nb"}""")] // two lines
    [InlineData("""{"type":"hello","session":"s","name":"n","cwd":"c","client":"x","protocol":3,"root":"C:\\\u202Ecrs"}""")] // bidi override
    [InlineData("""{"type":"hello","session":"s","name":"n","cwd":"c","client":"x","protocol":3,"root":7}""", Codes.Malformed)] // not text
    [InlineData("""{"type":"item.add","session":"s","id":"q","kind":"note","title":"t","root":"C:\\src"}""")] // only in hello
    public void BadRoot_IsRefused(string line, string code = Codes.Invalid)
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "The cases use Windows paths (fully qualified means a drive or UNC path there).");
        Assert.Equal(code, Code(line));
    }

    [Fact]
    public void ARootLongerThanTheCap_IsRefused_AndOneAtTheCapIsKept()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "Uses a Windows path.");
        string atCap = @"C:\" + new string('a', SessionBridgeProtocol.MaxRootLength - 3);
        Assert.Equal(atCap, ((SessionHello)RoundTrip(new SessionHello("s", "n", "c", "x", 3, atCap))).Root);
        Assert.Throws<ArgumentException>(() => SessionBridgeCodec.Serialize(new SessionHello("s", "n", "c", "x", 3, atCap + "a")));
        Assert.Throws<ArgumentException>(() => SessionBridgeCodec.Serialize(new SessionHello("s", "n", "c", "x", 2, @"C:\src")));
    }

    [Fact]
    public void Waiting_RoundTrips_AndTravelsOnlyToTheSession()
    {
        var waiting = new SessionWaiting(SessionBridgeProtocol.WaitReasons.Permission, "Folio is asking the person.");
        Assert.Equal(waiting, RoundTrip(waiting));
        Assert.Equal("""{"type":"waiting","reason":"permission","message":"Folio is asking the person."}""", SessionBridgeCodec.Serialize(waiting));
        Assert.Equal(SessionBridgeDirection.ToSession, SessionBridgeCodec.DirectionOf(SessionBridgeProtocol.MessageTypes.Waiting));

        // A session cannot send it.
        Assert.Equal(Codes.UnknownType, Code("""{"type":"waiting","reason":"permission","message":"m"}"""));
    }

    [Theory]
    [InlineData("""{"type":"waiting","reason":"permission"}""")] // no message
    [InlineData("""{"type":"waiting","message":"m"}""")] // no reason
    [InlineData("""{"type":"waiting","reason":"ask person","message":"m"}""")] // reason is a code: letters and digits
    [InlineData("""{"type":"waiting","reason":"permission","message":"two\nlines"}""")] // single-line message
    [InlineData("""{"type":"waiting","reason":"permission","message":"m","session":"s"}""")] // field of another type
    public void BadWaiting_IsRefused(string line)
    {
        SessionParseResult parsed = SessionBridgeCodec.Parse(line, SessionBridgeDirection.ToSession);
        Assert.Null(parsed.Message);
        Assert.Equal(Codes.Invalid, parsed.Error!.Code);
        Assert.Throws<ArgumentException>(() => SessionBridgeCodec.Serialize(new SessionWaiting("ask person", "m")));
    }

    [Fact]
    public void ProtocolVersions_OneToThree_AreSpoken_AndNoProtocolMeansOne()
    {
        Assert.Equal(3, SessionBridgeProtocol.Version);
        Assert.Equal(3, SessionBridgeProtocol.RootVersion);
        Assert.True(SessionBridgeProtocol.IsSupported(1));
        Assert.True(SessionBridgeProtocol.IsSupported(2));
        Assert.True(SessionBridgeProtocol.IsSupported(3));
        Assert.False(SessionBridgeProtocol.IsSupported(4));
        Assert.False(SessionBridgeProtocol.IsSupported(0));
        Assert.Equal(1, SessionBridgeProtocol.VersionOf(new SessionHello("s", "n", "c", "x")));
        Assert.Equal(2, SessionBridgeProtocol.VersionOf(new SessionHello("s", "n", "c", "x", 2)));
        Assert.Equal(TimeSpan.FromMinutes(2), SessionBridgeProtocol.PermissionAnswerTimeout);
    }

    [Fact]
    public void ItemAdd_RoundTrips_WithEveryField_AndWithTheMinimum()
    {
        var full = new SessionItemAdd(
            "s-1", "q42", InboxItemKind.Question, "Which port?", "Line one\nline two\twith a tab\r\n", ["8080", "9090"],
            "8080", "It is free.", InboxPriority.High, MultiSelect: true);
        var parsed = (SessionItemAdd)RoundTrip(full);
        Assert.Equal(full.Options, parsed.Options);
        Assert.Equal(full with { Options = parsed.Options }, parsed);

        var minimal = (SessionItemAdd)SessionBridgeCodec.Parse(
            """{"type":"item.add","session":"s-1","id":"t1","kind":"task","title":"Merge PR 42"}""", SessionBridgeDirection.ToFolio).Message!;
        Assert.Equal(InboxPriority.Medium, minimal.Priority);
        Assert.False(minimal.MultiSelect);
        Assert.Empty(minimal.Options);
        Assert.Null(minimal.Body);
        Assert.Equal(InboxItemKind.Task, minimal.Kind);
    }

    [Fact]
    public void ItemUpdate_Remove_AnswerAcks_Bye_Error_RoundTrip()
    {
        var update = (SessionItemUpdate)RoundTrip(new SessionItemUpdate("s-1", "q42", Title: "New title", Priority: InboxPriority.Low, Options: ["a"]));
        Assert.Equal(("New title", InboxPriority.Low, (InboxItemKind?)null, (bool?)null), (update.Title, update.Priority, update.Kind, update.MultiSelect));
        Assert.Equal(["a"], update.Options!);

        Assert.Equal(new SessionItemRemove("s-1", "q42", "assumed"), RoundTrip(new SessionItemRemove("s-1", "q42", "assumed")));
        Assert.Equal(new SessionAnswerDelivered("q42"), RoundTrip(new SessionAnswerDelivered("q42")));
        Assert.Equal(new SessionAnswerDelivered("q42", "s-1"), RoundTrip(new SessionAnswerDelivered("q42", "s-1")));
        Assert.Equal(new SessionAnswerFailed("q42", "turn running"), RoundTrip(new SessionAnswerFailed("q42", "turn running")));
        Assert.Equal(new SessionBye("s-1"), RoundTrip(new SessionBye("s-1")));
        Assert.Equal(new SessionError("invalid", "bad", "q42"), RoundTrip(new SessionError("invalid", "bad", "q42")));
    }

    [Fact]
    public void Answer_RoundTrips_TextAndOrChoices()
    {
        var both = (SessionAnswer)RoundTrip(new SessionAnswer("s-1", "q42", "Use 8080.\nThanks", ["8080"]));
        Assert.Equal("Use 8080.\nThanks", both.Text);
        Assert.Equal(["8080"], both.Choices);

        var textOnly = (SessionAnswer)RoundTrip(new SessionAnswer("s-1", "q42", "Yes", []));
        Assert.Empty(textOnly.Choices);

        var choiceOnly = (SessionAnswer)RoundTrip(new SessionAnswer("s-1", "q42", null, ["a", "b"]));
        Assert.Null(choiceOnly.Text);
    }

    // ---- Assumed items and corrections (protocol 2, folio-ltg.14) ------------------------------------------------------------

    [Fact]
    public void AnAssumedItem_RoundTrips_AndAnOpenOneLooksAsInProtocol1()
    {
        var assumed = new SessionItemAdd(
            "s-1", "q1", InboxItemKind.Question, "Port?", null, [], null, null, InboxPriority.Medium, false, InboxItemStatus.Assumed, "Port 8080");
        var parsed = (SessionItemAdd)RoundTrip(assumed);
        Assert.Equal(assumed with { Options = parsed.Options }, parsed);
        Assert.Contains("\"status\":\"assumed\",\"assumption\":\"Port 8080\"", SessionBridgeCodec.Serialize(assumed), StringComparison.Ordinal);

        // Assumed without saying what: allowed.
        Assert.Null(((SessionItemAdd)RoundTrip(assumed with { Assumption = null })).Assumption);

        // Open is the default and is not written.
        string open = SessionBridgeCodec.Serialize(assumed with { Status = InboxItemStatus.Open, Assumption = null });
        Assert.DoesNotContain("status", open, StringComparison.Ordinal);
        var explicitOpen = (SessionItemAdd)SessionBridgeCodec.Parse(
            """{"type":"item.add","session":"s","id":"x","kind":"note","title":"t","status":"open"}""", SessionBridgeDirection.ToFolio).Message!;
        Assert.Equal((InboxItemStatus.Open, (string?)null), (explicitOpen.Status, explicitOpen.Assumption));
    }

    [Fact]
    public void AnItemUpdate_CarriesStatusAndAssumption()
    {
        var toAssumed = (SessionItemUpdate)RoundTrip(new SessionItemUpdate("s-1", "q1", Status: InboxItemStatus.Assumed, Assumption: "Port 8080"));
        Assert.Equal((InboxItemStatus.Assumed, "Port 8080"), (toAssumed.Status, toAssumed.Assumption));

        var onlyAssumption = (SessionItemUpdate)RoundTrip(new SessionItemUpdate("s-1", "q1", Assumption: "Port 8081"));
        Assert.Equal(((InboxItemStatus?)null, "Port 8081"), (onlyAssumption.Status, onlyAssumption.Assumption));

        var toOpen = (SessionItemUpdate)RoundTrip(new SessionItemUpdate("s-1", "q1", Status: InboxItemStatus.Open));
        Assert.Equal(InboxItemStatus.Open, toOpen.Status);
        Assert.Contains("\"status\":\"open\"", SessionBridgeCodec.Serialize(toOpen), StringComparison.Ordinal);

        var untouched = (SessionItemUpdate)RoundTrip(new SessionItemUpdate("s-1", "q1", Title: "t"));
        Assert.Equal(((InboxItemStatus?)null, (string?)null), (untouched.Status, untouched.Assumption));
    }

    [Fact]
    public void AnAnswer_CarriesAsCorrection_OnlyAsTrue()
    {
        var correction = (SessionAnswer)RoundTrip(new SessionAnswer("s-1", "q1", "Use 9090", [], AsCorrection: true));
        Assert.True(correction.AsCorrection);
        Assert.Equal(
            """{"type":"answer","session":"s-1","id":"q1","text":"Use 9090","asCorrection":true}""",
            SessionBridgeCodec.Serialize(correction));

        string plain = SessionBridgeCodec.Serialize(new SessionAnswer("s-1", "q1", "Use 9090", []));
        Assert.DoesNotContain("asCorrection", plain, StringComparison.Ordinal);
        Assert.False(((SessionAnswer)SessionBridgeCodec.Parse(plain, SessionBridgeDirection.ToSession).Message!).AsCorrection);
    }

    [Theory]
    [InlineData("""{"type":"item.add","session":"s","id":"x","kind":"note","title":"t","status":"guessed"}""")] // not a status
    [InlineData("""{"type":"item.add","session":"s","id":"x","kind":"note","title":"t","status":"Assumed"}""")] // case-sensitive
    [InlineData("""{"type":"item.add","session":"s","id":"x","kind":"note","title":"t","assumption":"a"}""")] // open by default
    [InlineData("""{"type":"item.add","session":"s","id":"x","kind":"note","title":"t","status":"open","assumption":"a"}""")]
    [InlineData("""{"type":"item.add","session":"s","id":"x","kind":"note","title":"t","status":"assumed","assumption":"two\nlines"}""")]
    [InlineData("""{"type":"item.add","session":"s","id":"x","kind":"note","title":"t","status":"assumed","assumption":"  "}""")]
    [InlineData("""{"type":"item.add","session":"s","id":"x","kind":"note","title":"t","status":"assumed","assumption":"bidi \u202E"}""")]
    [InlineData("""{"type":"item.update","session":"s","id":"x","status":"open","assumption":"a"}""")]
    [InlineData("""{"type":"item.remove","session":"s","id":"x","reason":"r","status":"assumed"}""")] // field of another type
    public void BadStatusOrAssumption_IsRefused(string line)
    {
        Assert.Equal(Codes.Invalid, Code(line));
    }

    [Fact]
    public void AnAssumptionLongerThanTheCap_IsRefused_AndOneAtTheCapIsAccepted()
    {
        string at = new('a', SessionBridgeProtocol.MaxAssumptionLength);
        Assert.Equal(500, SessionBridgeProtocol.MaxAssumptionLength);
        Assert.Equal(at, ((SessionItemAdd)RoundTrip(new SessionItemAdd(
            "s", "x", InboxItemKind.Note, "t", null, [], null, null, InboxPriority.Low, false, InboxItemStatus.Assumed, at))).Assumption);
        Assert.Equal(Codes.Invalid, Code($$"""{"type":"item.add","session":"s","id":"x","kind":"note","title":"t","status":"assumed","assumption":"{{at}}a"}"""));
        Assert.Throws<ArgumentException>(() => SessionBridgeCodec.Serialize(new SessionItemAdd(
            "s", "x", InboxItemKind.Note, "t", null, [], null, null, InboxPriority.Low, false, InboxItemStatus.Open, "an open item has no assumption")));
    }

    [Theory]
    [InlineData("""{"type":"answer","session":"s","id":"x","text":"t","asCorrection":false}""", Codes.Invalid)] // true or absent
    [InlineData("""{"type":"answer","session":"s","id":"x","text":"t","asCorrection":"true"}""", Codes.Malformed)] // a boolean
    [InlineData("""{"type":"answer","session":"s","id":"x","asCorrection":true}""", Codes.Invalid)] // still needs text or a choice
    [InlineData("""{"type":"item.add","session":"s","id":"x","kind":"note","title":"t","asCorrection":true}""", Codes.Invalid)]
    public void BadAsCorrection_IsRefused(string line, string code)
    {
        SessionParseResult parsed = SessionBridgeCodec.Parse(line, SessionBridgeCodec.DirectionOf(line.Contains("answer", StringComparison.Ordinal)
            ? SessionBridgeProtocol.MessageTypes.Answer : SessionBridgeProtocol.MessageTypes.ItemAdd)!.Value);
        Assert.Equal(code, parsed.Error!.Code);
    }

    [Fact]
    public void Serialize_EscapesNonAsciiAndMarkup_AndStaysOneLine()
    {
        string line = SessionBridgeCodec.Serialize(new SessionAnswer("s-1", "q1", "Grüße <b>&\nnext", []));

        Assert.True(line.All(c => c < 128));
        Assert.DoesNotContain('\n', line);
        Assert.DoesNotContain("<b>", line, StringComparison.Ordinal);
        Assert.Equal("Grüße <b>&\nnext", ((SessionAnswer)SessionBridgeCodec.Parse(line, SessionBridgeDirection.ToSession).Message!).Text);
    }

    [Theory]
    [InlineData("""{"type":"approve","session":"s","id":"x"}""")]
    [InlineData("""{"type":"permission.allow","session":"s"}""")]
    [InlineData("""{"type":"run","session":"s","text":"rm -rf"}""")]
    [InlineData("""{"type":"HELLO","session":"s","name":"n","cwd":"c","client":"x"}""")]
    // A session may not send what only Folio sends.
    [InlineData("""{"type":"answer","session":"s","id":"x","text":"yes"}""")]
    [InlineData("""{"type":"welcome","protocol":1}""")]
    [InlineData("""{"type":"error","code":"invalid","message":"m"}""")]
    public void UnknownOrWrongDirectionTypes_AreRefused(string line)
    {
        Assert.Equal(Codes.UnknownType, Code(line));
    }

    [Fact]
    public void Folio_CannotSendSessionTypes_AndASessionCannotSendAnswers()
    {
        Assert.Equal(Codes.UnknownType, SessionBridgeCodec.Parse("""{"type":"item.add","session":"s","id":"x","kind":"note","title":"t"}""", SessionBridgeDirection.ToSession).Error!.Code);
        Assert.Null(SessionBridgeCodec.Parse("""{"type":"answer","session":"s","id":"x","text":"yes"}""", SessionBridgeDirection.ToSession).Error);
    }

    [Theory]
    [InlineData("""{"type":"bye","session":"s","extra":1}""", Codes.Malformed)] // unknown field
    [InlineData("""{"type":"bye","Session":"s"}""", Codes.Malformed)] // names are case-sensitive
    [InlineData("""{"type":"bye","session":"s","session":"t"}""", Codes.Malformed)] // duplicate field
    [InlineData("""{"type":"bye","session":1}""", Codes.Malformed)] // wrong value type
    [InlineData("""[{"type":"bye","session":"s"}]""", Codes.Malformed)]
    [InlineData("""null""", Codes.Malformed)]
    [InlineData("""{"type":"bye","session":"s"} trailing""", Codes.Malformed)]
    [InlineData("""not json""", Codes.Malformed)]
    [InlineData("""{"session":"s"}""", Codes.Invalid)] // no type
    [InlineData("""{"type":"bye"}""", Codes.Invalid)] // missing session
    [InlineData("""{"type":"bye","session":"s","title":"t"}""", Codes.Invalid)] // field of another type
    [InlineData("""{"type":"item.remove","session":"s","id":"x","reason":"r","text":"t"}""", Codes.Invalid)]
    [InlineData("""{"type":"hello","session":"s","name":"n","cwd":"c"}""", Codes.Invalid)] // no client
    [InlineData("""{"type":"hello","session":"s","name":" ","cwd":"c","client":"x"}""", Codes.Invalid)] // blank name
    [InlineData("""{"type":"hello","session":"s","name":"n","cwd":"c","client":"x","protocol":0}""", Codes.Invalid)]
    [InlineData("""{"type":"item.add","session":"s","id":"x","kind":"approval","title":"t"}""", Codes.Invalid)]
    [InlineData("""{"type":"item.add","session":"s","id":"x","kind":"question","title":"t","priority":"urgent"}""", Codes.Invalid)]
    [InlineData("""{"type":"item.add","session":"s","id":"x","title":"t"}""", Codes.Invalid)] // no kind
    [InlineData("""{"type":"item.add","session":"s","id":"x","kind":"note"}""", Codes.Invalid)] // no title
    [InlineData("""{"type":"item.add","session":"s","id":"x","kind":"note","title":"t","options":["a","a"]}""", Codes.Invalid)]
    [InlineData("""{"type":"item.add","session":"s","id":"x","kind":"note","title":"t","options":["a",null]}""", Codes.Invalid)]
    [InlineData("""{"type":"item.add","session":"s","id":"x","kind":"note","title":"t","options":[""]}""", Codes.Invalid)]
    [InlineData("""{"type":"answer.failed","id":"x"}""", Codes.Invalid)] // no reason
    public void BadShapes_AreRefused(string line, string code)
    {
        Assert.Equal(code, Code(line));
    }

    [Theory]
    [InlineData("")]
    [InlineData("has space")]
    [InlineData("slash/x")]
    [InlineData(@"back\slash")]
    [InlineData("ümlaut")]
    [InlineData("new\nline")]
    public void Ids_UseASmallCharacterSet(string id)
    {
        string json = $$"""{"type":"bye","session":{{System.Text.Json.JsonSerializer.Serialize(id)}}}""";
        Assert.Equal(Codes.Invalid, Code(json));
        Assert.False(SessionBridgeCodec.IsId(id));
    }

    [Fact]
    public void Ids_AreCappedAt128()
    {
        Assert.True(SessionBridgeCodec.IsId(new string('a', SessionBridgeProtocol.MaxIdLength)));
        Assert.True(SessionBridgeCodec.IsId("0b1c2d3e-aaaa-bbbb-cccc-1234567890ab"));
        Assert.True(SessionBridgeCodec.IsId("docket:q42_v1.2"));
        Assert.Equal(Codes.Invalid, Code($$"""{"type":"bye","session":"{{new string('a', SessionBridgeProtocol.MaxIdLength + 1)}}"}"""));
    }

    [Theory]
    [InlineData("title", "\\u0007bell")]
    [InlineData("title", "two\\nlines")]
    [InlineData("title", "\\u202Eevil")] // right-to-left override
    [InlineData("title", "\\u2066isolate")]
    [InlineData("body", "\\u0000nul")]
    [InlineData("body", "esc \\u001b[31m")]
    [InlineData("body", "\\u202Dforce")]
    [InlineData("body", "c1 \\u0085 next line")]
    public void ControlAndBidiCharacters_AreRefused(string field, string escaped)
    {
        string body = field == "body" ? $",\"body\":\"{escaped}\"" : string.Empty;
        string title = field == "title" ? escaped : "t";
        string line = $$"""{"type":"item.add","session":"s","id":"x","kind":"note","title":"{{title}}"{{body}}}""";

        Assert.Equal(Codes.Invalid, Code(line));
    }

    [Fact]
    public void ABrokenSurrogatePair_IsRefused()
    {
        SessionParseResult parsed = SessionBridgeCodec.Parse(
            """{"type":"item.add","session":"s","id":"x","kind":"note","title":"broken \ud800 pair"}""", SessionBridgeDirection.ToFolio);

        Assert.Null(parsed.Message);
        Assert.Contains(parsed.Error!.Code, new[] { Codes.Invalid, Codes.Malformed });
    }

    [Fact]
    public void MultiLineFields_AllowLineBreaksAndTabs_AndOrdinaryUnicode()
    {
        string line = """{"type":"item.add","session":"s","id":"x","kind":"note","title":"Größe 😀 עברית","body":"a\r\n\tb","recommend":"x\ny","because":"z"}""";

        var add = (SessionItemAdd)SessionBridgeCodec.Parse(line, SessionBridgeDirection.ToFolio).Message!;

        Assert.Equal("Größe 😀 עברית", add.Title);
        Assert.Equal("a\r\n\tb", add.Body);
    }

    [Fact]
    public void Sizes_AreCapped()
    {
        string Add(string extra) => $$"""{"type":"item.add","session":"s","id":"x","kind":"note","title":"t"{{extra}}}""";

        Assert.Null(SessionBridgeCodec.Parse(Add($",\"body\":\"{new string('b', SessionBridgeProtocol.MaxBodyLength)}\""), SessionBridgeDirection.ToFolio).Error);
        Assert.Equal(Codes.Invalid, Code(Add($",\"body\":\"{new string('b', SessionBridgeProtocol.MaxBodyLength + 1)}\"")));
        Assert.Equal(Codes.Invalid, Code($$"""{"type":"item.add","session":"s","id":"x","kind":"note","title":"{{new string('t', SessionBridgeProtocol.MaxTitleLength + 1)}}"}"""));
        Assert.Equal(Codes.Invalid, Code(Add($",\"recommend\":\"{new string('r', SessionBridgeProtocol.MaxNoteLength + 1)}\"")));
        Assert.Equal(Codes.Invalid, Code(Add($",\"options\":[\"{new string('o', SessionBridgeProtocol.MaxOptionLength + 1)}\"]")));

        string twelve = string.Join(',', Enumerable.Range(1, SessionBridgeProtocol.MaxOptions).Select(i => $"\"o{i}\""));
        Assert.Null(SessionBridgeCodec.Parse(Add($",\"options\":[{twelve}]"), SessionBridgeDirection.ToFolio).Error);
        Assert.Equal(Codes.Invalid, Code(Add($",\"options\":[{twelve},\"o13\"]")));

        Assert.Equal(Codes.Invalid, Code($$"""{"type":"hello","session":"s","name":"{{new string('n', SessionBridgeProtocol.MaxNameLength + 1)}}","cwd":"c","client":"x"}"""));
        Assert.Equal(Codes.Invalid, Code($$"""{"type":"hello","session":"s","name":"n","cwd":"{{new string('c', SessionBridgeProtocol.MaxCwdLength + 1)}}","client":"x"}"""));
    }

    [Fact]
    public void ALineAboveTheByteLimit_IsRefusedBeforeParsing()
    {
        byte[] line = Encoding.UTF8.GetBytes($$"""{"type":"bye","session":"s","x":"{{new string(' ', SessionBridgeProtocol.MaxLineBytes)}}"}""");

        Assert.Equal(Codes.LineTooLong, SessionBridgeCodec.Parse(line, SessionBridgeDirection.ToFolio).Error!.Code);
    }

    [Fact]
    public void InvalidUtf8_IsMalformed()
    {
        byte[] line = [.. Encoding.UTF8.GetBytes("""{"type":"bye","session":"s"}"""), 0xC3];

        Assert.Equal(Codes.Malformed, SessionBridgeCodec.Parse(line, SessionBridgeDirection.ToFolio).Error!.Code);
    }

    [Fact]
    public void AnAnswer_NeedsTextOrAChoice()
    {
        Assert.Equal(Codes.Invalid, SessionBridgeCodec.Parse("""{"type":"answer","session":"s","id":"x"}""", SessionBridgeDirection.ToSession).Error!.Code);
        Assert.Equal(Codes.Invalid, SessionBridgeCodec.Parse("""{"type":"answer","session":"s","id":"x","text":"  "}""", SessionBridgeDirection.ToSession).Error!.Code);
        Assert.Throws<ArgumentException>(() => SessionBridgeCodec.Serialize(new SessionAnswer("s", "x", null, [])));
    }

    [Fact]
    public void Serialize_RefusesInvalidMessages()
    {
        Assert.Throws<SessionMessageTooLongException>(() => SessionBridgeCodec.Serialize(new SessionAnswer("s", "x", new string('\u6f22', 12_000), [])));
        Assert.Throws<ArgumentException>(() => SessionBridgeCodec.Serialize(new SessionBye("bad id")));
        Assert.Throws<ArgumentException>(() => SessionBridgeCodec.Serialize(new SessionAnswer("s", "x", "bell \u0007", [])));
        Assert.Throws<ArgumentException>(() => SessionBridgeCodec.Serialize(new SessionAnswer("s", "x", new string('a', SessionBridgeProtocol.MaxBodyLength + 1), [])));
        Assert.Throws<ArgumentException>(() => SessionBridgeCodec.Serialize(new SessionItemAdd("s", "x", InboxItemKind.Note, "two\nlines", null, [], null, null, InboxPriority.Low, false)));
    }

    [Fact]
    public void ErrorFactory_MakesAnyTextSendable_AndDropsAnInvalidId()
    {
        SessionError error = SessionBridgeCodec.Error("invalid", "line\nbreak \u202E" + new string('x', 5000), "not an id");

        Assert.Null(error.Id);
        Assert.True(error.Message.Length <= SessionBridgeProtocol.MaxMessageLength);
        Assert.DoesNotContain('\n', error.Message);
        Assert.Equal(error.Code, ((SessionError)RoundTrip(error)).Code);
    }

    [Fact]
    public void ARefusal_NamesTheItem_WhenItsIdIsValid()
    {
        SessionError error = ToFolioError("""{"type":"item.add","session":"s","id":"q7","kind":"nope","title":"t"}""");

        Assert.Equal("q7", error.Id);
        Assert.Contains("kind", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Paths_AreKeptAsText_NeverResolved()
    {
        const string cwd = @"..\..\Windows\System32\..\nonexistent";
        var hello = (SessionHello)SessionBridgeCodec.Parse(
            $$"""{"type":"hello","session":"s","name":"n","cwd":{{System.Text.Json.JsonSerializer.Serialize(cwd)}},"client":"x"}""", SessionBridgeDirection.ToFolio).Message!;

        Assert.Equal(cwd, hello.Cwd);
    }

    // ---- session.status (protocol 2, folio-ltg.11) --------------------------------------------------------------------------

    [Fact]
    public void Status_RoundTrips_WithEveryField_AndWithTheMinimum_AndTravelsOnlyToFolio()
    {
        var full = new SessionStatus("s-1", SessionState.WaitingOnYou, "Built the panel.\nTests: 12 pass.\tNext: docs", new DateTimeOffset(2026, 12, 18, 10, 15, 30, TimeSpan.FromHours(1)));
        Assert.Equal(full, RoundTrip(full));
        Assert.Equal(
            """{"type":"session.status","session":"s-1","state":"waitingOnYou","report":"Built the panel.\nTests: 12 pass.\tNext: docs","at":"2026-12-18T09:15:30Z"}""",
            SessionBridgeCodec.Serialize(full));

        var minimum = new SessionStatus("s-1", SessionState.Working);
        Assert.Equal(minimum, RoundTrip(minimum));
        Assert.Equal("""{"type":"session.status","session":"s-1","state":"working"}""", SessionBridgeCodec.Serialize(minimum));
        Assert.Equal(SessionState.Idle, ((SessionStatus)RoundTrip(minimum with { State = SessionState.Idle })).State);

        // Fractions and offsets are read; the instant is kept.
        var parsed = (SessionStatus)SessionBridgeCodec.Parse(
            """{"type":"session.status","session":"s","state":"idle","at":"2026-12-18T10:15:30.1234567-05:30"}""", SessionBridgeDirection.ToFolio).Message!;
        Assert.Equal(new DateTimeOffset(2026, 12, 18, 15, 45, 30, TimeSpan.Zero).AddTicks(1234567), parsed.At);

        Assert.Equal(SessionBridgeDirection.ToFolio, SessionBridgeCodec.DirectionOf(SessionBridgeProtocol.MessageTypes.SessionStatus));
        SessionParseResult fromFolio = SessionBridgeCodec.Parse("""{"type":"session.status","session":"s","state":"idle"}""", SessionBridgeDirection.ToSession);
        Assert.Equal(Codes.UnknownType, fromFolio.Error!.Code);
        Assert.Equal(2, SessionBridgeProtocol.StatusVersion);
    }

    [Fact]
    public void AStatusReport_HasTheCharacterRulesOfABody_AndIsCappedAt2000()
    {
        string max = new('r', SessionBridgeProtocol.MaxReportLength);
        Assert.Equal(2000, SessionBridgeProtocol.MaxReportLength);
        Assert.Equal(max, ((SessionStatus)RoundTrip(new SessionStatus("s", SessionState.Working, max))).Report);

        Assert.Equal(Codes.Invalid, Code($$"""{"type":"session.status","session":"s","state":"working","report":"{{max}}r"}"""));
        Assert.Equal(Codes.Invalid, Code("""{"type":"session.status","session":"s","state":"working","report":"bell\u0007"}"""));
        Assert.Equal(Codes.Invalid, Code("""{"type":"session.status","session":"s","state":"working","report":"abc\u202Edef"}"""));
        Assert.Null(SessionBridgeCodec.Parse("""{"type":"session.status","session":"s","state":"working","report":"broken \uD800 pair"}""", SessionBridgeDirection.ToFolio).Message);
        Assert.Equal("one\ntwo\r\nthree\tfour", ((SessionStatus)SessionBridgeCodec.Parse(
            """{"type":"session.status","session":"s","state":"working","report":"one\ntwo\r\nthree\tfour"}""", SessionBridgeDirection.ToFolio).Message!).Report);
        Assert.Throws<ArgumentException>(() => SessionBridgeCodec.Serialize(new SessionStatus("s", SessionState.Working, max + "r")));
    }

    [Theory]
    [InlineData("""{"type":"session.status","session":"s"}""")] // no state
    [InlineData("""{"type":"session.status","state":"working"}""")] // no session
    [InlineData("""{"type":"session.status","session":"s","state":"busy"}""")] // not a state
    [InlineData("""{"type":"session.status","session":"s","state":"Working"}""")] // states are case-sensitive
    [InlineData("""{"type":"session.status","session":"s","state":"waiting_on_you"}""")]
    [InlineData("""{"type":"session.status","session":"s","state":3}""")] // wrong value type (malformed)
    [InlineData("""{"type":"session.status","session":"bad id","state":"idle"}""")]
    [InlineData("""{"type":"session.status","session":"s","state":"idle","id":"q1"}""")] // field of another type
    [InlineData("""{"type":"session.status","session":"s","state":"idle","command":"rm"}""")] // unknown field (malformed)
    [InlineData("""{"type":"session.status","session":"s","state":"idle","at":"2026-12-18T10:15:00"}""")] // no zone
    [InlineData("""{"type":"session.status","session":"s","state":"idle","at":"2026-12-18"}""")] // no time
    [InlineData("""{"type":"session.status","session":"s","state":"idle","at":"18/12/2026 10:15"}""")]
    [InlineData("""{"type":"session.status","session":"s","state":"idle","at":"2026-13-45T10:15:00Z"}""")] // no such date
    [InlineData("""{"type":"session.status","session":"s","state":"idle","at":"2026-12-18T10:15:00.12345678Z"}""")] // 8 digits
    [InlineData("""{"type":"session.status","session":"s","state":"idle","at":" 2026-12-18T10:15:00Z"}""")]
    [InlineData("""{"type":"session.status","session":"s","state":"idle","at":"2026-12-18T10:15:00Z\n"}""")]
    [InlineData("""{"type":"session.status","session":"s","state":"idle","state":"working"}""")] // duplicate field (malformed)
    public void BadStatuses_AreRefused(string line)
    {
        SessionError error = ToFolioError(line);
        Assert.Contains(error.Code, new[] { Codes.Invalid, Codes.Malformed });
    }
}
