using System.Text;
using System.Text.Json;
using Folio.Core.Changes;
using Folio.Core.Paths;
using Folio.Core.Settings;
using Folio.Snap;
using Xunit;

namespace Folio.Snap.Tests;

/// <summary>Folio.Snap per-shot settings and afterLoad steps (ADR 0376): validation, and the file steps on temp files.</summary>
public sealed class SnapStepTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "folio-snap-step-tests", Guid.NewGuid().ToString("N"));
    private readonly string _folder;

    public SnapStepTests()
    {
        _folder = Path.Combine(_dir, "inputs");
        Directory.CreateDirectory(_folder);
        File.WriteAllText(Path.Combine(_dir, "a.md"), "# a\n");
        File.WriteAllText(Path.Combine(_dir, "new.md"), "# new\n");
    }

    public void Dispose() => Directory.Delete(_dir, recursive: true);

    private SnapManifest Parse(string json) => SnapManifest.Parse(json, _dir);

    private string Fails(string json) => Assert.Throws<SnapException>(() => Parse(json)).Message;

    private static string Shot(string extra) =>
        $$"""{ "version": 1, "shots": [ { "name": "s", "files": [ { "path": "a.md" } ], {{extra}} } ] }""";

    [Fact]
    public void SettingsAndAfterLoad_AreParsedIntoTypedStepsInOrder()
    {
        SnapShot shot = Assert.Single(Parse(Shot(
            """
            "settings": { "watchMode.default": "monitored", "editor.zoom": 1.25 },
            "afterLoad": [
              { "step": "writeFile", "file": "a.md", "text": "x\r\ny" },
              { "step": "writeFile", "file": "b.md", "path": "new.md" },
              { "step": "editFile", "file": "a.md", "find": "x", "replaceWith": "z" },
              { "step": "deleteFile", "file": "a.md" },
              { "step": "waitElement", "id": "ExternalChangeBanner", "timeoutSeconds": 30 },
              { "step": "invoke", "id": "ExternalChange_ShowChanges", "nameContains": "Show" },
              { "step": "selectTab", "name": "a.md" },
              { "step": "waitRendered" },
              { "step": "setValue", "id": "FindQuery", "text": "needle" },
              { "step": "scrollIntoView", "id": "Setting_PrintTheme", "timeoutSeconds": 20 }
            ]
            """)).Shots);

        Assert.True(shot.NeedsOwnProcess);
        Assert.Equal(["editor.zoom", "watchMode.default"], shot.Settings.Select(s => s.Key));
        Assert.Equal("monitored", shot.Settings[1].Value.GetString());
        Assert.Equal(
            [typeof(WriteFileStep), typeof(WriteFileStep), typeof(EditFileStep), typeof(DeleteFileStep), typeof(WaitElementStep), typeof(InvokeStep), typeof(SelectTabStep), typeof(WaitRenderedStep), typeof(SetValueStep), typeof(ScrollIntoViewStep)],
            shot.AfterLoad.Select(s => s.GetType()));
        Assert.Equal(Enumerable.Range(1, 10), shot.AfterLoad.Select(s => s.Number));
        Assert.Equal(("Setting_PrintTheme", TimeSpan.FromSeconds(20)), (((ScrollIntoViewStep)shot.AfterLoad[9]).Element.Id, ((ScrollIntoViewStep)shot.AfterLoad[9]).Timeout));
        Assert.Equal(("FindQuery", "needle"), (((SetValueStep)shot.AfterLoad[8]).Element.Id, ((SetValueStep)shot.AfterLoad[8]).Value));
        Assert.Equal("x\r\ny", ((WriteFileStep)shot.AfterLoad[0]).Text);
        Assert.Equal(Path.Combine(_dir, "new.md"), ((WriteFileStep)shot.AfterLoad[1]).SourcePath);
        Assert.Equal(TimeSpan.FromSeconds(30), ((WaitElementStep)shot.AfterLoad[4]).Timeout);
        Assert.Equal("Show", ((InvokeStep)shot.AfterLoad[5]).Element.NameContains);
        Assert.Equal("ExternalChange_ShowChanges", ((InvokeStep)shot.AfterLoad[5]).Element.Id);
        Assert.False(((InvokeStep)shot.AfterLoad[5]).Element.InPage);
    }

    [Fact]
    public void SetValue_CanTargetATextBoxInThePage()
    {
        // folio-6ov: the rendered view's find box and Monaco's find widget are in the page.
        SnapShot shot = Assert.Single(Parse(Shot(
            """
            "afterLoad": [ { "step": "setValue", "name": "Find", "inPage": true, "text": "needle" } ]
            """)).Shots);
        var step = Assert.IsType<SetValueStep>(Assert.Single(shot.AfterLoad));
        Assert.True(step.Element.InPage);
        Assert.Equal("Find", step.Element.Name);
        Assert.Equal("needle", step.Value);
    }

    [Fact]
    public void SelectAndToggle_AreParsed()
    {
        SnapShot shot = Assert.Single(Parse(Shot(
            """
            "afterLoad": [
              { "step": "select", "id": "SettingsPage_print", "timeoutSeconds": 20 },
              { "step": "toggle", "id": "Settings_ChangedOnly" }
            ]
            """)).Shots);

        var select = Assert.IsType<SelectStep>(shot.AfterLoad[0]);
        Assert.Equal(("SettingsPage_print", TimeSpan.FromSeconds(20)), (select.Element.Id, select.Timeout));
        Assert.Equal("Settings_ChangedOnly", Assert.IsType<ToggleStep>(shot.AfterLoad[1]).Element.Id);
        Assert.Equal("toggle id=Settings_ChangedOnly", shot.AfterLoad[1].Describe());
    }

    [Fact]
    public void ResizeWindowAndShowToolTip_AreParsed()
    {
        SnapShot shot = Assert.Single(Parse(Shot(
            """
            "afterLoad": [
              { "step": "resizeWindow", "id": "SettingsWindow", "width": 640, "height": 800 },
              { "step": "showToolTip", "id": "DocumentTab", "name": "a.md" },
              { "step": "showToolTip", "id": "SomeButton" }
            ]
            """)).Shots);

        var resize = Assert.IsType<ResizeWindowStep>(shot.AfterLoad[0]);
        Assert.Equal(("SettingsWindow", 640, 800), (resize.WindowId, resize.Width, resize.Height));
        Assert.Equal("resizeWindow SettingsWindow 640x800", resize.Describe());
        var tip = Assert.IsType<ShowToolTipStep>(shot.AfterLoad[1]);
        Assert.Equal(("DocumentTab", "a.md"), (tip.ElementId, tip.ElementName));
        Assert.Null(Assert.IsType<ShowToolTipStep>(shot.AfterLoad[2]).ElementName);
    }

    [Theory]
    [InlineData("""{ "step": "resizeWindow", "id": "SettingsWindow", "width": 640 }""", "needs 'width'")]
    [InlineData("""{ "step": "resizeWindow", "id": "SettingsWindow", "width": 100, "height": 800 }""", "needs 'width'")]
    [InlineData("""{ "step": "resizeWindow", "width": 640, "height": 800 }""", "needs 'id'")]
    [InlineData("""{ "step": "resizeWindow", "id": "SettingsWindow", "width": 640, "height": 800, "name": "x" }""", "'name' is not used")]
    [InlineData("""{ "step": "showToolTip", "name": "a.md" }""", "needs 'id'")]
    [InlineData("""{ "step": "showToolTip", "id": "DocumentTab", "width": 5 }""", "'width' is not used")]
    public void ResizeWindowAndShowToolTip_ReportBadProperties(string step, string expected)
    {
        Assert.Contains(expected, Fails(Shot("\"afterLoad\": [ " + step + " ]")), StringComparison.Ordinal);
    }

    [Fact]
    public void AnElementCanBeFoundByNameAloneAndInsideThePage()
    {
        SnapShot shot = Assert.Single(Parse(Shot(
            """
            "afterLoad": [
              { "step": "waitElement", "nameContains": "compared with your buffer", "inPage": true },
              { "step": "invoke", "id": "X", "name": "Y" }
            ]
            """)).Shots);

        SnapElement page = ((WaitElementStep)shot.AfterLoad[0]).Element;
        Assert.Equal((null, null, "compared with your buffer", true), (page.Id, page.Name, page.NameContains, page.InPage));
        Assert.Equal("id=X name='Y'", ((InvokeStep)shot.AfterLoad[1]).Element.ToString());
    }

    [Fact]
    public void TheCommittedM3Manifest_IsValid_ItsFixturesExist_AndEveryShotIsLightAndDarkAtTheGateSize()
    {
        SnapManifest parsed = SnapManifest.Load(Path.Combine(RepoRoot(), "tools", "Folio.Snap", "m3.snap.json"));

        Assert.Equal(
            ["external-changed-banner", "external-diverged-banner", "external-deleted-banner", "external-background-tab-marker", "external-diff-view", "external-reload-highlight"],
            parsed.Shots.Select(s => s.Name));
        Assert.All(parsed.Shots, s =>
        {
            Assert.Equal((1280, 900), (s.Width, s.Height));
            Assert.Equal([Folio.Core.Ipc.AutomationTheme.Light, Folio.Core.Ipc.AutomationTheme.Dark], s.Themes);
            Assert.True(s.NeedsOwnProcess);
            Assert.All(s.Inputs, i => Assert.True(File.Exists(i.SourcePath)));
        });
        Assert.All(parsed.Shots.Where(s => s.Name is "external-changed-banner" or "external-background-tab-marker"), s =>
            Assert.Equal("monitored", s.Settings.Single(p => p.Key == "watchMode.default").Value.GetString()));
        Assert.Empty(parsed.Shots.Single(s => s.Name == "external-reload-highlight").Settings); // auto-reload stays at its default (on)
    }

    private static string RepoRoot()
    {
        for (DirectoryInfo? dir = new(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            if (File.Exists(Path.Combine(dir.FullName, "global.json")) && Directory.Exists(Path.Combine(dir.FullName, "src")))
            {
                return dir.FullName;
            }
        }

        throw new DirectoryNotFoundException("Repository root not found.");
    }

    [Fact]
    public void AShotWithoutSettingsOrSteps_KeepsTheSharedProcess()
    {
        SnapShot shot = Assert.Single(Parse("""{ "version": 1, "shots": [ { "name": "s" } ] }""").Shots);

        Assert.False(shot.NeedsOwnProcess);
        Assert.Empty(shot.Settings);
        Assert.Empty(shot.AfterLoad);
    }

    [Theory]
    [InlineData("\"settings\": {}", "settings is empty")]
    [InlineData("\"settings\": { \"theme\": \"dark\" }", "setting 'theme' is not one of")]
    [InlineData("\"settings\": { \"watchMode.default\": \"paused\" }", "\"live\", \"monitored\" or \"static\"")]
    [InlineData("\"settings\": { \"hotExit\": \"no\" }", "true or false")]
    [InlineData("\"settings\": { \"editor.fontSize\": 12.5 }", "whole number")]
    [InlineData("\"settings\": { \"editor.zoom\": true }", "a number")]
    [InlineData("\"afterLoad\": []", "afterLoad is empty")]
    [InlineData("\"afterLoad\": [ { \"step\": \"sleep\" } ]", "unknown step")]
    [InlineData("\"afterLoad\": [ { \"step\": \"setValue\", \"id\": \"FindQuery\" } ]", "needs 'text'")]
    [InlineData("\"afterLoad\": [ { \"step\": \"scrollIntoView\" } ]", "needs 'id'")]
    [InlineData("\"afterLoad\": [ { \"step\": \"scrollIntoView\", \"id\": \"X\", \"inPage\": true } ]", "'inPage' is not used")]
    [InlineData("\"afterLoad\": [ { \"step\": \"writeFile\", \"file\": \"a.md\" } ]", "exactly one of 'text'")]
    [InlineData("\"afterLoad\": [ { \"step\": \"writeFile\", \"file\": \"a.md\", \"text\": \"x\", \"base64\": \"AA==\" } ]", "exactly one of 'text'")]
    [InlineData("\"afterLoad\": [ { \"step\": \"writeFile\", \"file\": \"a.md\", \"base64\": \"!!\" } ]", "base64 is not valid")]
    [InlineData("\"afterLoad\": [ { \"step\": \"writeFile\", \"file\": \"a.md\", \"path\": \"gone.md\" } ]", "does not exist")]
    [InlineData("\"afterLoad\": [ { \"step\": \"writeFile\", \"file\": \"../a.md\", \"text\": \"x\" } ]", "plain file name")]
    [InlineData("\"afterLoad\": [ { \"step\": \"writeFile\", \"text\": \"x\" } ]", "needs 'file'")]
    [InlineData("\"afterLoad\": [ { \"step\": \"editFile\", \"file\": \"other.md\", \"find\": \"x\", \"replaceWith\": \"y\" } ]", "not one of the shot's files")]
    [InlineData("\"afterLoad\": [ { \"step\": \"editFile\", \"file\": \"a.md\", \"find\": \"\", \"replaceWith\": \"y\" } ]", "non-empty 'find'")]
    [InlineData("\"afterLoad\": [ { \"step\": \"deleteFile\", \"file\": \"other.md\" } ]", "not one of the shot's files")]
    [InlineData("\"afterLoad\": [ { \"step\": \"deleteFile\", \"file\": \"a.md\", \"text\": \"x\" } ]", "'text' is not used")]
    [InlineData("\"afterLoad\": [ { \"step\": \"waitElement\" } ]", "needs 'id'")]
    [InlineData("\"afterLoad\": [ { \"step\": \"waitElement\", \"id\": \"X\", \"timeoutSeconds\": 0 } ]", "timeoutSeconds")]
    [InlineData("\"afterLoad\": [ { \"step\": \"waitElement\", \"id\": \"X\", \"timeoutSeconds\": 601 } ]", "timeoutSeconds")]
    [InlineData("\"afterLoad\": [ { \"step\": \"waitRendered\", \"id\": \"X\" } ]", "'id' is not used")]
    [InlineData("\"afterLoad\": [ { \"step\": \"selectTab\", \"name\": \"a.md\", \"inPage\": true } ]", "'inPage' is not used")]
    [InlineData("\"afterLoad\": [ { \"step\": \"invoke\", \"inPage\": true } ]", "needs 'id'")]
    [InlineData("\"afterLoad\": [ { \"step\": \"selectTab\" } ]", "needs 'name'")]
    [InlineData("\"afterLoad\": [ { \"step\": \"select\" } ]", "needs 'id'")]
    [InlineData("\"afterLoad\": [ { \"step\": \"select\", \"id\": \"X\", \"inPage\": true } ]", "'inPage' is not used")]
    [InlineData("\"afterLoad\": [ { \"step\": \"toggle\", \"id\": \"X\", \"text\": \"on\" } ]", "'text' is not used")]
    public void InvalidSettingsAndSteps_AreRejectedWithAClearMessage(string extra, string expected)
    {
        string message = Fails(Shot(extra));

        Assert.Contains(expected, message, StringComparison.Ordinal);
        Assert.Contains("shot 's'", message, StringComparison.Ordinal);
    }

    [Fact]
    public void AnUnknownStepProperty_IsRejectedByName()
    {
        string message = Fails(Shot("\"afterLoad\": [ { \"step\": \"waitRendered\", \"colour\": 1 } ]"));

        Assert.Contains("not valid", message, StringComparison.Ordinal);
        Assert.Contains("colour", message, StringComparison.Ordinal);
    }

    [Fact]
    public void StepErrors_NameTheStepNumberAndKind()
    {
        string message = Fails(Shot("\"afterLoad\": [ { \"step\": \"waitRendered\" }, { \"step\": \"invoke\" } ]"));

        Assert.Contains("afterLoad step 2 ('invoke')", message, StringComparison.Ordinal);
    }

    [Fact]
    public void AfterLoad_NeedsFilesAndCannotBeCombinedWithARestoreNotice()
    {
        Assert.Contains(
            "needs the shot to open files",
            Fails("""{ "version": 1, "shots": [ { "name": "s", "afterLoad": [ { "step": "waitRendered" } ] } ] }"""),
            StringComparison.Ordinal);
        Assert.Contains(
            "takes no settings or afterLoad",
            Fails("""{ "version": 1, "shots": [ { "name": "s", "settings": { "hotExit": true }, "restoreNotice": { "missingFiles": ["x.md"] } } ] }"""),
            StringComparison.Ordinal);
    }

    [Fact]
    public void WriteFile_ReplacesTheFileWithExactBytes_AndLeavesNoTemporaryFile()
    {
        string target = Path.Combine(_folder, "a.md");
        File.WriteAllText(target, "old");

        SnapFiles.Apply(new WriteFileStep(1, "a.md", "line 1\r\nline 2\r\n", null, null), _folder);
        Assert.Equal("line 1\r\nline 2\r\n"u8.ToArray(), File.ReadAllBytes(target));

        SnapFiles.Apply(new WriteFileStep(2, "a.md", null, [1, 2, 3], null), _folder);
        Assert.Equal([1, 2, 3], File.ReadAllBytes(target));

        SnapFiles.Apply(new WriteFileStep(3, "copy.md", null, null, Path.Combine(_dir, "new.md")), _folder);
        Assert.Equal("# new\n", File.ReadAllText(Path.Combine(_folder, "copy.md")));
        Assert.Equal(["a.md", "copy.md"], Directory.GetFiles(_folder).Select(Path.GetFileName).Order(StringComparer.Ordinal));
        Assert.Equal("# new\n", File.ReadAllText(Path.Combine(_dir, "new.md"))); // the source is only read
    }

    [Fact]
    public void EditFile_ReplacesExactlyOneOccurrence_KeepsTheBomAndLineEndings()
    {
        string target = Path.Combine(_folder, "a.md");
        File.WriteAllBytes(target, [.. Encoding.UTF8.Preamble, .. "one\r\ntwo\r\nthree\r\n"u8.ToArray()]);

        SnapFiles.Apply(new EditFileStep(1, "a.md", "two\r\n", "2\r\nbonus\r\n"), _folder);

        Assert.Equal([.. Encoding.UTF8.Preamble, .. "one\r\n2\r\nbonus\r\nthree\r\n"u8.ToArray()], File.ReadAllBytes(target));
    }

    [Fact]
    public void EditFile_FailsClearly_WhenTheTextIsMissingRepeatedOrTheFileIsNotUtf8()
    {
        string target = Path.Combine(_folder, "a.md");
        File.WriteAllText(target, "x x\n");
        Assert.Contains("not in", Assert.Throws<SnapException>(() => SnapFiles.Apply(new EditFileStep(1, "a.md", "y", "z"), _folder)).Message, StringComparison.Ordinal);
        Assert.Contains("more than once", Assert.Throws<SnapException>(() => SnapFiles.Apply(new EditFileStep(1, "a.md", "x", "z"), _folder)).Message, StringComparison.Ordinal);
        Assert.Equal("x x\n", File.ReadAllText(target)); // a failed step changes nothing

        File.WriteAllBytes(target, [0xFF, 0xFE, 0xFD]);
        Assert.Contains("not valid UTF-8", Assert.Throws<SnapException>(() => SnapFiles.Apply(new EditFileStep(1, "a.md", "x", "z"), _folder)).Message, StringComparison.Ordinal);
        Assert.Contains("does not exist", Assert.Throws<SnapException>(() => SnapFiles.Apply(new EditFileStep(1, "missing.md", "x", "z"), _folder)).Message, StringComparison.Ordinal);
    }

    [Fact]
    public void DeleteFile_RemovesTheFile_AndFailsWhenItIsAlreadyGone()
    {
        string target = Path.Combine(_folder, "a.md");
        File.WriteAllText(target, "x");

        SnapFiles.Apply(new DeleteFileStep(1, "a.md"), _folder);

        Assert.False(File.Exists(target));
        Assert.Contains("does not exist", Assert.Throws<SnapException>(() => SnapFiles.Apply(new DeleteFileStep(2, "a.md"), _folder)).Message, StringComparison.Ordinal);
    }

    [Fact]
    public void WriteSettings_WritesNestedJson_ThatFoliosOwnLoaderAcceptsAndAppliesToTheSetting()
    {
        string data = Path.Combine(_dir, "data");
        var settings = new[]
        {
            new KeyValuePair<string, JsonElement>("watchMode.default", JsonDocument.Parse("\"monitored\"").RootElement),
            new KeyValuePair<string, JsonElement>("editor.minimap", JsonDocument.Parse("false").RootElement),
        };

        SnapFiles.WriteSettings(settings, data, "shot 's'");

        using var store = new SettingsStore(AppPaths.FromEnvironment(data));
        Assert.Empty(store.Diagnostics);
        Assert.Equal(WatchMode.Monitored, store.Current.WatchModeDefault); // the shot writes the nested watchMode.default (ADR 0838)
        Assert.False(store.Current.Editor.Minimap);
        Assert.Equal(WatchMode.Live, FolioSettings.Defaults.WatchModeDefault); // the shot's value is a real change from the default
    }

    [Fact]
    public void EverySettingKindTheManifestAllows_IsAccepted_ByFoliosOwnSettingsLoader()
    {
        // The list in SnapManifest.SettingKinds must not drift from Core's schema: a key Folio ignores would silently give the
        // wrong screenshot. A good sample value per kind is written for every key and the loader must report nothing.
        string data = Path.Combine(_dir, "data-all");
        KeyValuePair<string, JsonElement>[] all =
        [
            .. SnapManifest.SettingKinds.Select(kind => new KeyValuePair<string, JsonElement>(
                kind.Key,
                JsonDocument.Parse(kind.Value switch { "bool" => "true", "int" => "14", "watchMode" => "\"live\"", "object" => "{}", _ => "1.5" }).RootElement)),
        ];

        SnapFiles.WriteSettings(all, data, "all settings");

        using var store = new SettingsStore(AppPaths.FromEnvironment(data));
        Assert.Empty(store.Diagnostics);
    }

    [Fact]
    public void WriteSettings_RejectsAFileTheLoaderComplainsAbout()
    {
        string data = Path.Combine(_dir, "data-bad");
        var settings = new[] { new KeyValuePair<string, JsonElement>("editor.fontSize", JsonDocument.Parse("999").RootElement) };

        string message = Assert.Throws<SnapException>(() => SnapFiles.WriteSettings(settings, data, "shot 's'")).Message;

        Assert.Contains("did not accept", message, StringComparison.Ordinal);
        Assert.Contains("editor.fontSize", message, StringComparison.Ordinal);
    }
}
