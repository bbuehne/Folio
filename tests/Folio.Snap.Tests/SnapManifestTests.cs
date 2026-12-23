using Folio.Core.Ipc;
using Folio.Snap;
using Xunit;

namespace Folio.Snap.Tests;

/// <summary>Folio.Snap manifest parsing (ADR 0113). Inputs are temp files; fixtures/ is only read.</summary>
public sealed class SnapManifestTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "folio-snap-tests", Guid.NewGuid().ToString("N"));

    public SnapManifestTests()
    {
        Directory.CreateDirectory(_dir);
        File.WriteAllText(Path.Combine(_dir, "a.md"), "# a\n");
    }

    public void Dispose() => Directory.Delete(_dir, recursive: true);

    private SnapManifest Parse(string json) => SnapManifest.Parse(json, _dir);

    private string Fails(string json) => Assert.Throws<SnapException>(() => Parse(json)).Message;

    [Fact]
    public void ValidManifest_AppliesDefaultsAndResolvesRelativePaths()
    {
        SnapManifest manifest = Parse(
            """
            // comments are allowed
            {
              "version": 1,
              "defaults": { "width": 1000, "themes": ["dark"] },
              "shots": [
                { "name": "one", "files": [ { "path": "a.md" } ], "viewMode": "split" },
                { "name": "two-b", "files": [ { "name": "x.md", "base64": "AAEC" } ], "height": 500, "themes": ["light", "dark"] },
                { "name": "empty" },
              ]
            }
            """);

        Assert.Collection(
            manifest.Shots,
            one =>
            {
                Assert.Equal("one", one.Name);
                SnapInput input = Assert.Single(one.Inputs);
                Assert.Equal("a.md", input.FileName);
                Assert.Equal(Path.Combine(_dir, "a.md"), input.SourcePath);
                Assert.Equal(AutomationViewMode.Split, one.ViewMode);
                Assert.Equal((1000, SnapManifest.DefaultHeight), (one.Width, one.Height));
                Assert.Equal([AutomationTheme.Dark], one.Themes);
            },
            two =>
            {
                SnapInput input = Assert.Single(two.Inputs);
                Assert.Equal("x.md", input.FileName);
                Assert.Null(input.SourcePath);
                Assert.Equal([0, 1, 2], input.Bytes);
                Assert.Null(two.ViewMode);
                Assert.Equal((1000, 500), (two.Width, two.Height));
                Assert.Equal([AutomationTheme.Light, AutomationTheme.Dark], two.Themes);
            },
            empty =>
            {
                Assert.Empty(empty.Inputs);
                Assert.Equal([AutomationTheme.Dark], empty.Themes);
            });
    }

    [Fact]
    public void ThemesDefaultToLightAndDark()
    {
        SnapShot shot = Assert.Single(Parse("""{ "version": 1, "shots": [ { "name": "s" } ] }""").Shots);

        Assert.Equal([AutomationTheme.Light, AutomationTheme.Dark], shot.Themes);
        Assert.Equal((SnapManifest.DefaultWidth, SnapManifest.DefaultHeight), (shot.Width, shot.Height));
    }

    [Theory]
    [InlineData("""{ "version": 2, "shots": [ { "name": "s" } ] }""", "version 2")]
    [InlineData("""{ "version": 1, "shots": [] }""", "no shots")]
    [InlineData("""{ "version": 1, "shots": [ { "name": "s", "colour": "red" } ] }""", "not valid")]
    [InlineData("""{ "version": 1, "shots": [ { "name": "Bad Name" } ] }""", "lowercase")]
    [InlineData("""{ "version": 1, "shots": [ { "name": "s" }, { "name": "s" } ] }""", "used twice")]
    [InlineData("""{ "version": 1, "shots": [ { "name": "s", "viewMode": "preview" } ] }""", "viewMode")]
    [InlineData("""{ "version": 1, "shots": [ { "name": "s", "width": 100 } ] }""", "outside")]
    [InlineData("""{ "version": 1, "shots": [ { "name": "s", "themes": [] } ] }""", "themes is empty")]
    [InlineData("""{ "version": 1, "shots": [ { "name": "s", "themes": ["sepia"] } ] }""", "sepia")]
    [InlineData("""{ "version": 1, "shots": [ { "name": "s", "themes": ["dark", "dark"] } ] }""", "twice")]
    [InlineData("""{ "version": 1, "shots": [ { "name": "s", "files": [ { "path": "missing.md" } ] } ] }""", "does not exist")]
    [InlineData("""{ "version": 1, "shots": [ { "name": "s", "files": [ { "path": "a.md", "base64": "AA==" } ] } ] }""", "exactly one")]
    [InlineData("""{ "version": 1, "shots": [ { "name": "s", "files": [ { "base64": "AA==" } ] } ] }""", "needs a 'name'")]
    [InlineData("""{ "version": 1, "shots": [ { "name": "s", "files": [ { "name": "x.md", "base64": "!!" } ] } ] }""", "not valid")]
    [InlineData("""{ "version": 1, "shots": [ { "name": "s", "files": [ { "name": "..", "base64": "AA==" } ] } ] }""", "not a valid file name")]
    [InlineData("""{ "version": 1, "shots": [ { "name": "s", "files": [ { "path": "a.md" }, { "path": "a.md" } ] } ] }""", "two files")]
    [InlineData("""{ "version": 1 }""", "not valid")]
    [InlineData("""{ "version": 1, "shots": [ { "name": "s", "supportFiles": [ { "path": "a.md", "name": "../x.csv" } ] } ] }""", "not a valid relative file path")]
    [InlineData("""{ "version": 1, "shots": [ { "name": "s", "supportFiles": [ { "path": "a.md", "name": "data//x.csv" } ] } ] }""", "not a valid relative file path")]
    [InlineData("""{ "version": 1, "shots": [ { "name": "s", "supportFiles": [ { "path": "a.md", "name": "C:\\x.csv" } ] } ] }""", "not a valid relative file path")]
    [InlineData("""{ "version": 1, "shots": [ { "name": "s", "supportFiles": [ { "name": "x.csv", "base64": "AA==" } ] } ] }""", "needs a 'path'")]
    [InlineData("""{ "version": 1, "shots": [ { "name": "s", "supportFiles": [ { "path": "missing.csv" } ] } ] }""", "does not exist")]
    [InlineData("""{ "version": 1, "shots": [ { "name": "s", "files": [ { "path": "a.md" } ], "supportFiles": [ { "path": "a.md" } ] } ] }""", "two files")]
    public void InvalidManifests_AreRejectedWithAClearMessage(string json, string expected)
    {
        Assert.Contains(expected, Fails(json), StringComparison.Ordinal);
    }

    [Fact]
    public void SupportFiles_AreResolvedToRelativePathsAndNotOpened()
    {
        SnapShot shot = Assert.Single(Parse(
            """{ "version": 1, "shots": [ { "name": "s", "files": [ { "path": "a.md" } ], "supportFiles": [ { "path": "a.md", "name": "data/cars.csv" }, { "path": "a.md", "name": "b.md" } ] } ] }""").Shots);

        Assert.Equal(["a.md"], shot.Inputs.Select(i => i.FileName));
        Assert.Equal([Path.Combine("data", "cars.csv"), "b.md"], shot.SupportFiles.Select(i => i.FileName));
        Assert.All(shot.SupportFiles, i => Assert.Equal(Path.Combine(_dir, "a.md"), i.SourcePath));
    }

    [Fact]
    public void A_workspace_shot_opens_its_folder_first_then_its_files()
    {
        SnapShot shot = Assert.Single(Parse(
            """{ "version": 1, "shots": [ { "name": "s", "workspace": true, "files": [ { "path": "a.md" } ], "supportFiles": [ { "path": "a.md", "name": "docs/b.md" } ] } ] }""").Shots);
        string inputs = Path.Combine(_dir, "inputs");

        IReadOnlyList<string> paths = SnapRunner.PrepareInputs(inputs, [shot])[shot];

        Assert.True(shot.Workspace);
        string folder = Path.Combine(inputs, "s");
        Assert.Equal([folder, Path.Combine(folder, "a.md")], paths);
        Assert.True(File.Exists(Path.Combine(folder, "docs", "b.md")));
        Assert.False(Assert.Single(Parse("""{ "version": 1, "shots": [ { "name": "s", "files": [ { "path": "a.md" } ] } ] }""").Shots).Workspace);
    }

    [Fact]
    public void A_restore_notice_shot_cannot_be_a_workspace_shot()
    {
        Assert.Contains(
            "takes no files, workspace or viewMode",
            Fails("""{ "version": 1, "shots": [ { "name": "s", "workspace": true, "restoreNotice": { "missingFiles": ["gone.md"] } } ] }"""),
            StringComparison.Ordinal);
    }

    [Fact]
    public void TheCommittedM5Manifest_IsValid_AndItsFixturesExist()
    {
        SnapManifest parsed = SnapManifest.Load(Path.Combine(RepoRoot(), "tools", "Folio.Snap", "m5.snap.json"));

        // The folder shots open their folder as a workspace; the outline shots (folio-wju) are single-document shots.
        Assert.All(parsed.Shots.Where(s => !s.Name.StartsWith("outline-", StringComparison.Ordinal)), s => Assert.True(s.Workspace, s.Name));
        Assert.All(parsed.Shots.Where(s => s.Name.StartsWith("outline-", StringComparison.Ordinal)), s => Assert.False(s.Workspace, s.Name));
        Assert.All(parsed.Shots.SelectMany(s => s.Inputs.Concat(s.SupportFiles)), i => Assert.True(File.Exists(i.SourcePath)));
    }

    [Fact]
    public void TheCommittedM6Manifest_ScrollsTheSettingsWindowToThePrintSection_AndItsFixturesExist()
    {
        SnapManifest parsed = SnapManifest.Load(Path.Combine(RepoRoot(), "tools", "Folio.Snap", "m6.snap.json"));

        SnapShot settings = Assert.Single(parsed.Shots, s => s.Name == "settings-print");
        Assert.Equal("SettingsWindow", settings.CaptureWindow);
        Assert.Equal("Setting_PrintHeaderFooter", Assert.IsType<ScrollIntoViewStep>(settings.AfterLoad[^1]).Element.Id);
        Assert.Equal("SettingsPage_print", Assert.Single(settings.AfterLoad.OfType<SelectStep>()).Element.Id); // one page at a time since folio-5l5
        Assert.All(parsed.Shots.SelectMany(s => s.Inputs.Concat(s.SupportFiles)), i => Assert.True(File.Exists(i.SourcePath)));
    }

    [Fact]
    public void TheCommittedM2Manifest_IsValid_AndItsFixturesExist()
    {
        SnapManifest parsed = SnapManifest.Load(Path.Combine(RepoRoot(), "tools", "Folio.Snap", "m2.snap.json"));

        Assert.Contains(parsed.Shots, s => s.Name == "preview-vega-lite" && s.SupportFiles.Count == 2);
        Assert.All(parsed.Shots.SelectMany(s => s.Inputs.Concat(s.SupportFiles)), i => Assert.True(File.Exists(i.SourcePath)));
    }

    [Fact]
    public void OutputFileNames_CarryTheTheme()
    {
        Assert.Equal("shot-light.png", SnapManifest.OutputFileName("shot", AutomationTheme.Light));
        Assert.Equal("shot-dark.png", SnapManifest.OutputFileName("shot", AutomationTheme.Dark));
    }

    [Fact]
    public void TheCommittedM1Manifest_IsValid_AndItsFixturesExist()
    {
        string manifest = Path.Combine(RepoRoot(), "tools", "Folio.Snap", "m1.snap.json");

        SnapManifest parsed = SnapManifest.Load(manifest);

        Assert.Contains(parsed.Shots, s => s.Name == "empty-window" && s.Inputs.Count == 0);
        Assert.Contains(parsed.Shots, s => s.Name == "restore-notice" && s.RestoreNotice is { MissingFiles.Count: 1, LostBuffers.Count: 1, ChangedFiles.Count: 1 });
        Assert.Contains(parsed.Shots, s => s.Inputs.Any(i => i.Bytes is not null));
        Assert.All(parsed.Shots.SelectMany(s => s.Inputs).Where(i => i.SourcePath is not null), i => Assert.True(File.Exists(i.SourcePath)));
    }

    [Fact]
    public void RestoreNoticeShot_ListsTheSeededFiles()
    {
        SnapManifest manifest = Parse(
            """
            { "version": 1, "shots": [ { "name": "notice", "restoreNotice": {
                "missingFiles": ["gone.md"], "lostBuffers": [ { "path": "a.md" } ], "changedFiles": [ { "name": "b.md", "base64": "AAEC" } ] } } ] }
            """);

        SnapRestoreNotice notice = Assert.IsType<SnapRestoreNotice>(Assert.Single(manifest.Shots).RestoreNotice);
        Assert.Equal(["gone.md"], notice.MissingFiles);
        Assert.Equal("a.md", Assert.Single(notice.LostBuffers).FileName);
        Assert.Equal("b.md", Assert.Single(notice.ChangedFiles).FileName);
    }

    [Theory]
    [InlineData("""{ "name": "n", "restoreNotice": {} }""", "lists nothing")]
    [InlineData("""{ "name": "n", "restoreNotice": { "missingFiles": ["a/b.md"] } }""", "not a valid file name")]
    [InlineData("""{ "name": "n", "restoreNotice": { "missingFiles": ["x.md", "X.md"] } }""", "two restoreNotice files")]
    [InlineData("""{ "name": "n", "restoreNotice": { "missingFiles": ["a.md"], "lostBuffers": [ { "path": "a.md" } ] } }""", "two restoreNotice files")]
    [InlineData("""{ "name": "n", "files": [ { "path": "a.md" } ], "restoreNotice": { "missingFiles": ["x.md"] } }""", "takes no files")]
    [InlineData("""{ "name": "n", "viewMode": "raw", "restoreNotice": { "missingFiles": ["x.md"] } }""", "takes no files")]
    public void InvalidRestoreNoticeShots_AreRejected(string shot, string expected)
    {
        Assert.Contains(expected, Fails($$"""{ "version": 1, "shots": [ {{shot}} ] }"""), StringComparison.Ordinal);
    }

    [Fact]
    public async Task SeededSession_RestoresAsAMissingFile_ALostBuffer_AndAFileChangedOnDisk()
    {
        string data = Path.Combine(_dir, "data");
        string work = Path.Combine(_dir, "work");
        File.WriteAllText(Path.Combine(_dir, "lost.md"), "# lost\n");
        File.WriteAllText(Path.Combine(_dir, "changed.md"), "# changed\n");
        SnapManifest manifest = Parse(
            """
            { "version": 1, "shots": [ { "name": "notice", "restoreNotice": {
                "missingFiles": ["gone.md"], "lostBuffers": [ { "path": "lost.md" } ], "changedFiles": [ { "path": "changed.md" } ] } } ] }
            """);

        await RestoreNoticeSeeder.SeedAsync(Assert.Single(manifest.Shots), data, work, TestContext.Current.CancellationToken);

        using var store = new Folio.Core.Session.SessionStore(Folio.Core.Paths.AppPaths.FromEnvironment(data));
        Folio.Core.Session.SessionRestoreResult restored = await store.RestoreAsync(TestContext.Current.CancellationToken);
        Folio.Core.Session.TabRestore[] tabs = [.. Assert.Single(restored.Windows).Tabs];
        Assert.Equal(3, tabs.Length);
        Assert.Equal(Path.Combine(work, "gone.md"), Assert.IsType<Folio.Core.Session.TabRestoreOutcome.Missing>(tabs[0].Outcome).Path);
        Assert.False(File.Exists(Path.Combine(work, "gone.md")));
        var unavailable = Assert.IsType<Folio.Core.Session.TabRestoreOutcome.BufferUnavailable>(tabs[1].Outcome);
        Assert.Equal(Path.Combine(work, "lost.md"), unavailable.Path);
        var dirty = Assert.IsType<Folio.Core.Session.TabRestoreOutcome.DirtyRestored>(tabs[2].Outcome);
        Assert.Equal(Folio.Core.Session.DiskChange.Changed, dirty.DiskChange);
        Assert.StartsWith("A line typed", dirty.Buffer.Text, StringComparison.Ordinal);
        Assert.Equal("# changed\n", File.ReadAllText(Path.Combine(_dir, "changed.md")));
    }

    [Fact]
    public void M8Manifest_ParsesWithACrashedRunShotInItsOwnProcess()
    {
        SnapManifest parsed = SnapManifest.Load(Path.Combine(RepoRoot(), "tools", "Folio.Snap", "m8.snap.json"));
        SnapShot shot = Assert.Single(parsed.Shots, s => s.Name == "crash-recovery-notice");
        Assert.Equal("task-lists.md", Assert.Single(shot.CrashedRunUnsaved!).FileName);
        Assert.True(shot.NeedsOwnProcess);
    }

    [Fact]
    public void M8Manifest_ShotsEverySettingsPage_ASearch_TheChangedFilter_And175Percent()
    {
        SnapManifest parsed = SnapManifest.Load(Path.Combine(RepoRoot(), "tools", "Folio.Snap", "m8.snap.json"));
        string[] pages = ["appearance", "files", "editor", "preview", "privacy", "print", "integration", "about"];
        foreach (string page in pages)
        {
            SnapShot shot = Assert.Single(parsed.Shots, s => s.Name == "settings-" + page);
            Assert.Equal("SettingsWindow", shot.CaptureWindow);
            Assert.Equal("SettingsPage_" + page, Assert.Single(shot.AfterLoad.OfType<SelectStep>()).Element.Id);
            Assert.Equal([AutomationTheme.Light, AutomationTheme.Dark], shot.Themes);
        }

        Assert.Equal("remote", Assert.Single(Assert.Single(parsed.Shots, s => s.Name == "settings-search").AfterLoad.OfType<SetValueStep>()).Value);
        Assert.Equal("Settings_ChangedOnly", Assert.Single(Assert.Single(parsed.Shots, s => s.Name == "settings-changed-only").AfterLoad.OfType<ToggleStep>()).Element.Id);
        SnapShot large = Assert.Single(parsed.Shots, s => s.Name == "settings-175");
        Assert.Equal(1.75, large.Settings.Single(p => p.Key == "display.interfaceScale").Value.GetDouble());
        Assert.All(parsed.Shots.SelectMany(s => s.Inputs), i => Assert.True(File.Exists(i.SourcePath)));
    }

    [Fact]
    public void KeyboardShortcuts_AreAnObjectOfCommandIds()
    {
        SnapManifest manifest = Parse("""{ "version": 1, "shots": [ { "name": "n", "files": [ { "path": "a.md" } ], "settings": { "keyboard.shortcuts": { "file.save": "none" } } } ] }""");
        Assert.Equal("none", Assert.Single(Assert.Single(manifest.Shots).Settings).Value.GetProperty("file.save").GetString());
        Assert.Contains("needs an object", Fails("""{ "version": 1, "shots": [ { "name": "n", "files": [ { "path": "a.md" } ], "settings": { "keyboard.shortcuts": "none" } } ] }"""), StringComparison.Ordinal);
    }

    [Fact]
    public void WhatsNewNotes_ResolveRelativeToTheManifestAndNeedAProcessOfTheirOwn()
    {
        File.WriteAllText(Path.Combine(_dir, "notes.md"), "# Folio 0.9.1\n");
        SnapManifest manifest = Parse("""{ "version": 1, "shots": [ { "name": "n", "files": [ { "path": "a.md" } ], "whatsNewNotes": "notes.md" } ] }""");

        SnapShot shot = Assert.Single(manifest.Shots);
        Assert.Equal(Path.Combine(_dir, "notes.md"), shot.WhatsNewNotesPath);
        Assert.True(shot.NeedsOwnProcess);
    }

    [Fact]
    public void WhatsNewNotes_ThatDoNotExistAreRejected() =>
        Assert.Contains("whatsNewNotes", Fails("""{ "version": 1, "shots": [ { "name": "n", "files": [ { "path": "a.md" } ], "whatsNewNotes": "missing.md" } ] }"""), StringComparison.Ordinal);

    [Theory]
    [InlineData("""{ "name": "n", "files": [ { "path": "a.md" } ], "crashedRun": {} }""", "needs 1 to")]
    [InlineData("""{ "name": "n", "files": [ { "path": "a.md" } ], "crashedRun": { "unsavedFiles": [ { "path": "a.md" }, { "path": "a.md" } ] } }""", "two crashedRun files")]
    [InlineData("""{ "name": "n", "restoreNotice": { "missingFiles": ["x.md"] }, "crashedRun": { "unsavedFiles": [ { "path": "a.md" } ] } }""", "cannot be combined")]
    public void InvalidCrashedRunShots_AreRejected(string shot, string expected)
    {
        Assert.Contains(expected, Fails($$"""{ "version": 1, "shots": [ {{shot}} ] }"""), StringComparison.Ordinal);
    }

    [Fact]
    public async Task SeededCrashedRun_LeavesTheMarkerAReportAndAnIntactUnsavedBuffer()
    {
        string data = Path.Combine(_dir, "data");
        string work = Path.Combine(_dir, "work");
        File.WriteAllText(Path.Combine(_dir, "unsaved.md"), "# unsaved\n");
        SnapManifest manifest = Parse(
            """{ "version": 1, "shots": [ { "name": "crash", "files": [ { "path": "unsaved.md" } ], "crashedRun": { "unsavedFiles": [ { "path": "unsaved.md" } ] } } ] }""");

        await RestoreNoticeSeeder.SeedCrashedRunAsync(Assert.Single(manifest.Shots), data, work, TestContext.Current.CancellationToken);

        Folio.Core.Paths.AppPaths paths = Folio.Core.Paths.AppPaths.FromEnvironment(data);
        using var store = new Folio.Core.Session.SessionStore(paths);
        Folio.Core.Session.SessionRestoreResult restored = await store.RestoreAsync(TestContext.Current.CancellationToken);
        var dirty = Assert.IsType<Folio.Core.Session.TabRestoreOutcome.DirtyRestored>(Assert.Single(Assert.Single(restored.Windows).Tabs).Outcome);
        Assert.StartsWith("A line typed", dirty.Buffer.Text, StringComparison.Ordinal);
        Folio.Core.Diagnostics.UncleanExit? previous = new Folio.Core.Diagnostics.RunMarker(paths).Begin(1, "test", DateTimeOffset.Now);
        Assert.NotNull(previous);
        Assert.NotNull(previous!.CrashReportPath);
        Assert.Equal("# unsaved\n", File.ReadAllText(Path.Combine(_dir, "unsaved.md"))); // only the copy in work was used
    }

    [Fact]
    public void CommandLine_RequiresExeOutAndManifest()
    {
        Assert.Contains("required", Assert.Throws<SnapException>(() => Folio.Snap.Program.ParseArgs(["--exe", "f.exe"])).Message, StringComparison.Ordinal);
        Assert.Contains("Unknown", Assert.Throws<SnapException>(() => Folio.Snap.Program.ParseArgs(["--fast"])).Message, StringComparison.Ordinal);
        Assert.Contains("whole number", Assert.Throws<SnapException>(() => Folio.Snap.Program.ParseArgs(["--step-timeout", "0"])).Message, StringComparison.Ordinal);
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
    public void SimulatedInstallRoot_IsOptionalAndMustBeAbsolute()
    {
        Assert.Null(Parse("""{ "version": 1, "shots": [ { "name": "one" } ] }""").SimulatedInstallRoot);
        Assert.Equal(
            @"C:\Users\Ada\AppData\Local\FolioApp",
            Parse("""{ "version": 1, "simulatedInstallRoot": "C:\\Users\\Ada\\AppData\\Local\\FolioApp", "shots": [ { "name": "one" } ] }""").SimulatedInstallRoot);
        Assert.Contains("absolute", Fails("""{ "version": 1, "simulatedInstallRoot": "FolioApp", "shots": [ { "name": "one" } ] }"""), StringComparison.Ordinal);
    }

    [Fact]
    public void SimulatedFirstRun_IsOffByDefaultAndNeedsASimulatedInstall()
    {
        Assert.False(Parse("""{ "version": 1, "shots": [ { "name": "one" } ] }""").SimulatedFirstRun);
        Assert.True(Parse("""{ "version": 1, "simulatedInstallRoot": "C:\\Users\\Ada\\AppData\\Local\\FolioApp", "simulatedFirstRun": true, "shots": [ { "name": "one" } ] }""").SimulatedFirstRun);
        Assert.Contains("simulatedInstallRoot", Fails("""{ "version": 1, "simulatedFirstRun": true, "shots": [ { "name": "one" } ] }"""), StringComparison.Ordinal);
    }

    [Fact]
    public void SimulatedDefaultApps_IsOptionalAndIsOtherOrFolio()
    {
        Assert.Null(Parse("""{ "version": 1, "shots": [ { "name": "one" } ] }""").SimulatedDefaultApps);
        Assert.Equal("other", Parse("""{ "version": 1, "simulatedDefaultApps": "other", "shots": [ { "name": "one" } ] }""").SimulatedDefaultApps);
        Assert.Equal("folio", Parse("""{ "version": 1, "simulatedDefaultApps": "folio", "shots": [ { "name": "one" } ] }""").SimulatedDefaultApps);
        Assert.Contains("simulatedDefaultApps", Fails("""{ "version": 1, "simulatedDefaultApps": "brave", "shots": [ { "name": "one" } ] }"""), StringComparison.Ordinal);
    }

    [Fact]
    public void SimulatedUpdate_IsOptionalAVersionWithAnOptionalHoldPercent()
    {
        Assert.Null(Parse("""{ "version": 1, "shots": [ { "name": "one" } ] }""").SimulatedUpdate);
        Assert.Equal(("9.9.9", (int?)null), Parse("""{ "version": 1, "simulatedUpdate": "9.9.9", "shots": [ { "name": "one" } ] }""").SimulatedUpdate);
        Assert.Equal(("9.9.9", (int?)37), Parse("""{ "version": 1, "simulatedUpdate": "9.9.9@37", "shots": [ { "name": "one" } ] }""").SimulatedUpdate);
        Assert.Equal(("1.0", (int?)0), Parse("""{ "version": 1, "simulatedUpdate": "1.0@0", "shots": [ { "name": "one" } ] }""").SimulatedUpdate);
        foreach (string bad in new[] { "", "v1", "9.9.9@", "9.9.9@101", "9.9.9@-1", "9..9", "9.9.9@3@4" })
        {
            Assert.Contains("simulatedUpdate", Fails($$"""{ "version": 1, "simulatedUpdate": "{{bad}}", "shots": [ { "name": "one" } ] }"""), StringComparison.Ordinal);
        }
    }

    [Fact]
    public void The_latex_manifest_parses_and_installs_the_engine_only_where_a_pdf_is_compiled()
    {
        // folio-7kw.4, ADR 0203: the consent shot runs with no engine; the PDF and error-panel shots copy it in (latexEngine).
        SnapManifest parsed = SnapManifest.Load(Path.Combine(RepoRoot(), "tools", "Folio.Snap", "m8-latex.snap.json"));
        Assert.Equal(["latex-consent-bar", "latex-pdf-split", "latex-error-panel"], parsed.Shots.Select(s => s.Name));
        Assert.Equal([false, true, true], parsed.Shots.Select(s => s.LatexEngine));
        Assert.All(parsed.Shots, s => Assert.True(s.NeedsOwnProcess));
        Assert.All(parsed.Shots, s => Assert.EndsWith(".tex", s.Inputs.Single().SourcePath!, StringComparison.Ordinal));
    }

    [Fact]
    public void InboxItems_NeedTheClaudeSessionsSetting_AndAreValidated()
    {
        // folio-zsd: a shot may play a Claude session that adds items to the Inbox.
        SnapManifest parsed = Parse(
            """
            { "version": 1, "shots": [ { "name": "inbox", "files": [ { "path": "a.md" } ],
              "settings": { "connections.claudeSessions": true },
              "inboxItems": [ { "id": "q1", "title": "Open https://example.com/a", "body": "Run `dotnet test`", "options": ["Yes"], "kind": "task", "priority": "high" },
                              { "id": "q2", "title": "Second" } ] } ] }
            """);
        SnapShot shot = Assert.Single(parsed.Shots);
        Assert.True(shot.NeedsOwnProcess);
        Assert.Equal(["q1", "q2"], shot.InboxItems.Select(i => i.Id));
        Assert.Equal((Folio.Core.SessionBridge.InboxItemKind.Task, Folio.Core.SessionBridge.InboxPriority.High), (shot.InboxItems[0].Kind, shot.InboxItems[0].Priority));
        Assert.Equal(["Yes"], shot.InboxItems[0].Options);
        Assert.Equal((Folio.Core.SessionBridge.InboxItemKind.Question, Folio.Core.SessionBridge.InboxPriority.Medium), (shot.InboxItems[1].Kind, shot.InboxItems[1].Priority));

        Assert.Contains("connections.claudeSessions", Fails("""{ "version": 1, "shots": [ { "name": "a", "files": [ { "path": "a.md" } ], "inboxItems": [ { "id": "q", "title": "T" } ] } ] }"""), StringComparison.Ordinal);
        string on = "\"settings\": { \"connections.claudeSessions\": true },";
        Assert.Contains("own id", Fails($$"""{ "version": 1, "shots": [ { "name": "a", "files": [ { "path": "a.md" } ], {{on}} "inboxItems": [ { "id": "q", "title": "T" }, { "id": "q", "title": "U" } ] } ] }"""), StringComparison.Ordinal);
        Assert.Contains("kind", Fails($$"""{ "version": 1, "shots": [ { "name": "a", "files": [ { "path": "a.md" } ], {{on}} "inboxItems": [ { "id": "q", "title": "T", "kind": "alert" } ] } ] }"""), StringComparison.Ordinal);
        Assert.Contains("1 to 10", Fails($$"""{ "version": 1, "shots": [ { "name": "a", "files": [ { "path": "a.md" } ], {{on}} "inboxItems": [] } ] }"""), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Comments_AreValidated_AndStoredForTheShotsFile()
    {
        // folio-d64.6.3: a shot may start with review comments in its data directory.
        SnapManifest parsed = Parse(
            """
            { "version": 1, "shots": [ { "name": "c", "files": [ { "path": "a.md" } ],
              "comments": [ { "quote": "second line", "text": "Shorter", "replies": [ { "agent": "claude-code", "text": "Done" }, { "text": "Thanks" } ], "resolved": true } ] } ] }
            """);
        SnapShot shot = Assert.Single(parsed.Shots);
        Assert.True(shot.NeedsOwnProcess);

        string folder = Path.Combine(Path.GetTempPath(), "folio-snap-comments-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        try
        {
            CancellationToken ct = TestContext.Current.CancellationToken;
            string file = Path.Combine(folder, "a.md");
            await File.WriteAllTextAsync(file, "first\r\nthe second line\r\n", ct);
            await CommentSeeder.SeedAsync(shot.Comments, [file], Path.Combine(folder, "data"), "shot 'c'", ct);
            var store = Folio.Core.Comments.CommentStore.For(Folio.Core.Paths.AppPaths.FromEnvironment(Path.Combine(folder, "data")));
            Folio.Core.Comments.ReviewComment stored = Assert.Single((await store.ListAsync(file, ct)).Comments);
            Assert.Equal(("second line", 2, "Shorter", false), (stored.Anchor.Quote, stored.Anchor.StartLine, stored.Text, stored.IsOpen));
            Assert.Equal([Folio.Core.Comments.CommentAuthor.Agent("claude-code"), Folio.Core.Comments.CommentAuthor.You], stored.Replies.Select(r => r.Author));
            await Assert.ThrowsAsync<SnapException>(() => CommentSeeder.SeedAsync([shot.Comments[0] with { Quote = "not there" }], [file], Path.Combine(folder, "data"), "shot 'c'", ct));
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }

        static string One(string comment, string files = """ "files": [ { "path": "a.md" } ], """) => $$"""{ "version": 1, "shots": [ { "name": "a", {{files}} "comments": [ {{comment}} ] } ] }""";
        Assert.Contains("1 to 20", Fails(One(string.Empty)), StringComparison.Ordinal);
        Assert.Contains("one line", Fails(One("""{ "quote": "a\nb", "text": "T" }""")), StringComparison.Ordinal);
        Assert.Contains("not one of the shot's files", Fails(One("""{ "file": "b.md", "quote": "a", "text": "T" }""")), StringComparison.Ordinal);
        Assert.Contains("needs a text", Fails(One("""{ "quote": "a", "text": " " }""")), StringComparison.Ordinal);
    }
}
