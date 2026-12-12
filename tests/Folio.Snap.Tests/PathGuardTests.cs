using Folio.Snap;
using Xunit;

namespace Folio.Snap.Tests;

/// <summary>The user-name path guard and the temporary drive (folio-a3w).</summary>
public sealed class PathGuardTests
{
    [Fact]
    public void Find_reports_a_path_with_the_user_name_in_any_case()
    {
        string? found = PathGuard.Find("Barry", [@"S:\data\roaming", @"c:\users\BARRY\appdata\local\temp\x\inputs\a.md"]);
        Assert.Equal(@"c:\users\BARRY\appdata\local\temp\x\inputs\a.md", found);
    }

    [Fact]
    public void Find_accepts_paths_under_a_mapped_drive()
    {
        Assert.Null(PathGuard.Find("Barry", [@"S:\data-settings-about-dark\roaming\settings.json", @"S:\inputs\alerts.md"]));
    }

    [Fact]
    public void Find_with_no_user_name_finds_nothing()
    {
        Assert.Null(PathGuard.Find("", [@"C:\Users\Barry\x"]));
    }

    [Fact]
    public void Verify_throws_naming_the_path_and_the_step()
    {
        var guard = new PathGuard("Barry");
        guard.Register(@"S:\inputs\a.md");
        guard.Verify("shot 'a' (light)");

        guard.Register(@"C:\Users\Barry\AppData\Local\Temp\folio-snap\1\inputs\b.md");
        SnapException ex = Assert.Throws<SnapException>(() => guard.Verify("shot 'b' (dark)"));
        Assert.Contains("shot 'b' (dark)", ex.Message, StringComparison.Ordinal);
        Assert.Contains(@"C:\Users\Barry\AppData", ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void ChooseLetter_takes_the_first_free_letter_in_preference_order()
    {
        Assert.Equal('S', SnapDrive.ChooseLetter(_ => false));
        Assert.Equal('Q', SnapDrive.ChooseLetter(c => c is 'S' or 'R'));
        Assert.Equal('Z', SnapDrive.ChooseLetter(c => "SRQPONMLKJIHG".Contains(c, StringComparison.Ordinal)));
    }

    [Fact]
    public void ChooseLetter_fails_loudly_when_every_letter_is_taken()
    {
        Assert.Throws<SnapException>(() => SnapDrive.ChooseLetter(_ => true));
    }

    [Fact]
    public void Create_maps_a_letter_to_the_folder_and_Dispose_removes_it()
    {
        string folder = Path.Combine(Path.GetTempPath(), "folio-snap-test-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        char letter;
        try
        {
            using (SnapDrive drive = SnapDrive.Create(folder))
            {
                letter = drive.Letter;
                File.WriteAllText(Path.Combine(drive.Root, "probe.txt"), "x");
                Assert.True(File.Exists(Path.Combine(folder, "probe.txt")));
                Assert.Equal(Path.Combine(folder, "a"), drive.ToReal(drive.Root + "a"));
                Assert.True(SnapDrive.IsLetterInUse(letter));
            }

            Assert.False(SnapDrive.IsLetterInUse(letter));
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }
}
