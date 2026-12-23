using System.Text;
using Folio.Core.OpenRequests;
using Xunit;
using static Folio.Core.Tests.TestPath;

namespace Folio.Core.Tests.OpenRequests;

/// <summary>The strict one-line format of <c>folio --ask-open</c> (ADR 0881 sections 1 and 2).</summary>
public sealed class OpenFileRequestFormatTests
{
    private const string Good = """{"type":"file.askOpen","protocol":1,"client":"Minuit","project":"C:\\Work\\Folio","path":"docs/ARCHITECTURE.md","line":120}""";

    private static ProjectFileRequest? Parse(string line) => OpenFileRequestFormat.TryParse(Encoding.UTF8.GetBytes(HereInJson(line)));

    [Fact]
    public void AGoodLine_IsRead() =>
        Assert.Equal(new ProjectFileRequest("Minuit", Here(@"C:\Work\Folio"), "docs/ARCHITECTURE.md", 120), Parse(Good));

    [Fact]
    public void TheLineNumber_IsOptional() =>
        Assert.Equal(new ProjectFileRequest("Minuit", Here(@"C:\Work\Folio"), "docs/ARCHITECTURE.md", null), Parse(Good.Replace(",\"line\":120", string.Empty, StringComparison.Ordinal)));

    [Theory]
    [InlineData("")]
    [InlineData("null")]
    [InlineData("[]")]
    [InlineData("{}")]
    [InlineData("not json")]
    [InlineData("""{"type":"file.askOpen","protocol":1,"client":"M","project":"C:\\Work","path":"a.md"} {}""")]
    [InlineData("""{"type":"file.open","protocol":1,"client":"M","project":"C:\\Work","path":"a.md"}""")]
    [InlineData("""{"type":"file.askOpen","protocol":2,"client":"M","project":"C:\\Work","path":"a.md"}""")]
    [InlineData("""{"type":"file.askOpen","protocol":"1","client":"M","project":"C:\\Work","path":"a.md"}""")]
    [InlineData("""{"type":"file.askOpen","client":"M","project":"C:\\Work","path":"a.md"}""")]
    [InlineData("""{"type":"file.askOpen","protocol":1,"project":"C:\\Work","path":"a.md"}""")]
    [InlineData("""{"type":"file.askOpen","protocol":1,"client":"M","path":"a.md"}""")]
    [InlineData("""{"type":"file.askOpen","protocol":1,"client":"M","project":"C:\\Work"}""")]
    [InlineData("""{"type":"file.askOpen","protocol":1,"client":"M","project":"C:\\Work","path":null}""")]
    [InlineData("""{"type":"file.askOpen","protocol":1,"client":"M","project":"C:\\Work","path":"a.md","extra":1}""")]
    [InlineData("""{"type":"file.askOpen","protocol":1,"client":"M","project":"C:\\Work","path":"a.md","path":"b.md"}""")]
    [InlineData("""{"type":"file.askOpen","protocol":1,"client":"M","project":"C:\\Work","path":"a.md","line":0}""")]
    [InlineData("""{"type":"file.askOpen","protocol":1,"client":"M","project":"C:\\Work","path":"a.md","line":1.5}""")]
    [InlineData("""{"type":"file.askOpen","protocol":1,"client":"M","project":"C:\\Work","path":"a.md","line":null}""")]
    [InlineData("""{"type":"file.askOpen","protocol":1,"client":"M","project":"C:\\Work","path":"a\ud800.md"}""")]
    [InlineData("""{"type":"file.askOpen","protocol":1,"client":"M","project":"C:\\Work","path":{"a":"b"}}""")]
    public void ALineThatBreaksTheFormat_IsRefused(string line) => Assert.Null(Parse(line));

    [Fact]
    public void ALineOverTheLimit_IsRefused()
    {
        string good = HereInJson(Good); // its length decides
        Assert.NotNull(Parse(good + new string(' ', OpenFileRequestFormat.MaxLineBytes - good.Length)));
        Assert.Null(Parse(good + new string(' ', OpenFileRequestFormat.MaxLineBytes - good.Length + 1)));
    }

    [Theory]
    [InlineData("/a.md")]
    [InlineData("a.md/")]
    [InlineData("docs//a.md")]
    [InlineData(".")]
    [InlineData("..")]
    [InlineData("../a.md")]
    [InlineData("docs/../../a.md")]
    [InlineData("docs/./a.md")]
    [InlineData(@"docs\a.md")]
    [InlineData("C:/Windows/a.md")]
    [InlineData("a.md:stream")]
    [InlineData("a.md.")]
    [InlineData("a.md ")]
    [InlineData("docs /a.md")]
    [InlineData("*.md")]
    [InlineData("NUL")]
    [InlineData("docs/con.md")]
    [InlineData("a\nb.md")]
    [InlineData("a\0.md")]
    [InlineData(" ")]
    public void APathThatIsNotPlainlyInsideTheFolder_IsRefused(string path)
    {
        Assert.SkipUnless(OperatingSystem.IsWindows() || path is not ("*.md" or "NUL" or "docs/con.md"), "Only Windows reserves this name.");
        Assert.Null(OpenFileRequestFormat.TryCreate("Minuit", Here(@"C:\Work\Folio"), path, null));
    }

    [Theory]
    [InlineData(@"\\server\share")]
    [InlineData("//server/share")]
    [InlineData(@"\\?\C:\Work")]
    [InlineData(@"\\.\C:\Work")]
    [InlineData("Dev")]
    [InlineData("C:Dev")]
    [InlineData(@"\Dev")]
    [InlineData("/home/me")]
    public void AProjectThatIsNotAFullLocalPath_IsRefused(string project) =>
        Assert.Null(OpenFileRequestFormat.TryCreate("Minuit", project, "a.md", null));

    [Theory]
    [InlineData(0x061C)]
    [InlineData(0x200E)]
    [InlineData(0x200F)]
    [InlineData(0x2028)]
    [InlineData(0x2029)]
    [InlineData(0x202A)]
    [InlineData(0x202E)]
    [InlineData(0x2066)]
    [InlineData(0x2069)]
    [InlineData(0x001B)]
    [InlineData(0x0085)]
    [InlineData(0xD800)]
    [InlineData(0xDC00)]
    public void ACharacterThatMakesTextReadDifferently_IsRefusedInEveryField(int code)
    {
        char bad = (char)code;
        Assert.NotNull(OpenFileRequestFormat.TryCreate("Minuit", Here(@"C:\Work\Folio"), "docs/a.md", null));
        Assert.Null(OpenFileRequestFormat.TryCreate($"Min{bad}uit", Here(@"C:\Work\Folio"), "docs/a.md", null));
        Assert.Null(OpenFileRequestFormat.TryCreate("Minuit", Here($@"C:\Work\Fo{bad}lio"), "docs/a.md", null));
        Assert.Null(OpenFileRequestFormat.TryCreate("Minuit", Here(@"C:\Work\Folio"), $"docs/a{bad}dm.exe.md", null));
    }

    [Fact]
    public void OtherLanguagesAndEmoji_AreFine() =>
        Assert.NotNull(OpenFileRequestFormat.TryCreate("Минуит", Here(@"C:\Work\プロジェクト"), "דוקס/Übersicht 📄.md", null));

    [Fact]
    public void FieldsOverTheirLength_AreRefused()
    {
        Assert.NotNull(OpenFileRequestFormat.TryCreate(new string('m', 40), Here(@"C:\Work"), "a.md", null));
        Assert.Null(OpenFileRequestFormat.TryCreate(new string('m', 41), Here(@"C:\Work"), "a.md", null));
        Assert.Null(OpenFileRequestFormat.TryCreate("M", Here(@"C:\").PadRight(1025, 'd'), "a.md", null));
        Assert.Null(OpenFileRequestFormat.TryCreate("M", Here(@"C:\Work"), new string('a', 1025), null));
    }

    [Fact]
    public void Answers_AreExactlyTheDocumentedLines()
    {
        Assert.Equal("""{"type":"file.asked","protocol":1}""", Encoding.UTF8.GetString(OpenFileRequestFormat.WriteAnswer(null)));
        Assert.Equal("""{"type":"file.refused","protocol":1,"code":"off"}""", Encoding.UTF8.GetString(OpenFileRequestFormat.WriteAnswer(OpenFileRefusal.Off)));
        foreach (OpenFileRefusal refusal in Enum.GetValues<OpenFileRefusal>())
        {
            Assert.Equal(refusal, OpenFileRequestFormat.RefusalOf(OpenFileRequestFormat.CodeOf(refusal)));
        }

        Assert.Null(OpenFileRequestFormat.RefusalOf("other"));
    }
}
