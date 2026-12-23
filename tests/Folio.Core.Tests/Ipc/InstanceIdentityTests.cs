using Folio.Core.Ipc;
using Folio.Core.Paths;
using Xunit;

namespace Folio.Core.Tests.Ipc;

public sealed class InstanceIdentityTests
{
    private const string Sid = "S-1-5-21-1111111111-2222222222-3333333333-1001";

    private static AppPaths Default() => AppPaths.Resolve(mac: false, null, _ => null, folder => folder switch
    {
        Environment.SpecialFolder.ApplicationData => @"C:\Users\u\AppData\Roaming",
        Environment.SpecialFolder.LocalApplicationData => @"C:\Users\u\AppData\Local",
        _ => throw new ArgumentOutOfRangeException(nameof(folder)),
    });

    private static AppPaths Override(string dir) => IpcTestSupport.PathsFor(IpcTestSupport.Native(dir));

    [Fact]
    public void Create_IsDeterministic()
    {
        InstanceIdentity a = InstanceIdentity.Create(Sid, Override(@"D:\data"), elevated: false, sessionId: 1);
        InstanceIdentity b = InstanceIdentity.Create(Sid, Override(@"D:\data"), elevated: false, sessionId: 1);

        Assert.Equal(a.Id, b.Id);
        Assert.Equal(a.PipeName, b.PipeName);
    }

    [Fact]
    public void Id_Is32LowercaseHex_AndNamesDeriveFromIt()
    {
        InstanceIdentity id = InstanceIdentity.Create(Sid, Default(), elevated: false, sessionId: 1);

        Assert.Matches("^[0-9a-f]{32}$", id.Id);
        Assert.Equal("Folio." + id.Id, id.PipeName);
        Assert.Equal("Folio." + id.Id, id.MutexName);
        Assert.DoesNotContain('\\', id.MutexName);
        Assert.Equal(id.Id, id.ToString());
    }

    [Fact]
    public void DifferentDataDirectories_NeverCollide()
    {
        var ids = new HashSet<string>(StringComparer.Ordinal)
        {
            InstanceIdentity.Create(Sid, Default(), false, 1).Id,
            InstanceIdentity.Create(Sid, Override(@"D:\a"), false, 1).Id,
            InstanceIdentity.Create(Sid, Override(@"D:\b"), false, 1).Id,
            InstanceIdentity.Create(Sid, Override(@"D:\a\b"), false, 1).Id,
            InstanceIdentity.Create(Sid, Override(@"E:\a"), false, 1).Id,
        };

        Assert.Equal(5, ids.Count);
    }

    [Fact]
    public void SameDirectorySpelledDifferently_IsTheSameInstance()
    {
        string reference = InstanceIdentity.Create(Sid, Override(@"D:\Data\Folio"), false, 1).Id;

        Assert.Equal(reference, InstanceIdentity.Create(Sid, Override(@"d:\data\folio\"), false, 1).Id);
        Assert.Equal(reference, InstanceIdentity.Create(Sid, Override(@"D:/Data/Folio"), false, 1).Id);
        Assert.Equal(reference, InstanceIdentity.Create(Sid, Override(@"D:\Data\x\..\Folio"), false, 1).Id);
    }

    [Fact]
    public void UserElevationAndSession_EachChangeTheIdentity()
    {
        AppPaths paths = Override(@"D:\data");
        string baseline = InstanceIdentity.Create(Sid, paths, false, 1).Id;

        Assert.NotEqual(baseline, InstanceIdentity.Create("S-1-5-21-1111111111-2222222222-3333333333-1002", paths, false, 1).Id);
        Assert.NotEqual(baseline, InstanceIdentity.Create(Sid, paths, true, 1).Id);
        Assert.NotEqual(baseline, InstanceIdentity.Create(Sid, paths, false, 2).Id);
    }

    [Fact]
    public void SidCase_DoesNotMatter()
    {
        AppPaths paths = Override(@"D:\data");

        Assert.Equal(
            InstanceIdentity.Create(Sid, paths, false, 1).Id,
            InstanceIdentity.Create(Sid.ToLowerInvariant(), paths, false, 1).Id);
    }

    [Fact]
    public void BlankSid_Throws()
    {
        Assert.Throws<ArgumentException>(() => InstanceIdentity.Create(" ", Default(), false, 1));
    }

    [Fact]
    public void ForCurrentProcess_IsStable_AndSeparatesDataDirectories()
    {
        string dir = IpcTestSupport.NewDataDir();

        InstanceIdentity first = InstanceIdentity.ForCurrentProcess(Override(dir));
        InstanceIdentity again = InstanceIdentity.ForCurrentProcess(Override(dir));
        InstanceIdentity other = InstanceIdentity.ForCurrentProcess(Override(IpcTestSupport.NewDataDir()));
        InstanceIdentity real = InstanceIdentity.ForCurrentProcess(AppPaths.FromEnvironment(null));

        Assert.Equal(first.Id, again.Id);
        Assert.NotEqual(first.Id, other.Id);
        Assert.NotEqual(first.Id, real.Id);
    }
}
