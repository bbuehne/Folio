using Folio.App.Wpf.Services;
using Folio.App.Wpf.Tests.Infrastructure;

namespace Folio.App.Wpf.Tests;

/// <summary>
/// The startup warm-up of the framework images (folio-8gx.11, ADR 0816): it covers the WPF images the shell's first layouts
/// run in, and afterwards their pages are in the process's working set, so the UI thread's first use of that code takes no
/// page fault. Whether a fault would have been a disk read depends on the machine's cache, so the test checks residency.
/// </summary>
public sealed class FrameworkImageWarmupTests
{
    [Fact]
    public async Task The_warm_up_pages_in_the_WPF_framework_images_off_the_calling_thread()
    {
        FrameworkImageWarmup.Result result = await FrameworkImageWarmup.StartAsync();

        Assert.Contains("PresentationFramework.dll", result.Modules, StringComparer.OrdinalIgnoreCase);
        Assert.Contains("PresentationCore.dll", result.Modules, StringComparer.OrdinalIgnoreCase);
        Assert.Contains("WindowsBase.dll", result.Modules, StringComparer.OrdinalIgnoreCase);
        Assert.InRange(result.Bytes, 1, FrameworkImageWarmup.MaxBytes);

        (string _, nint imageBase, long imageSize) = FrameworkImageWarmup.FrameworkModules()
            .Single(m => string.Equals(m.Name, "PresentationFramework.dll", StringComparison.OrdinalIgnoreCase));
        int pages = 0, resident = 0;
        foreach ((nint regionBase, long regionSize) in FrameworkImageWarmup.ReadableRegions(imageBase, imageSize))
        {
            for (long offset = 0; offset < regionSize; offset += 4096)
            {
                pages++;
                if (NativeStack.IsResident((ulong)(regionBase + (nint)offset))) resident++;
            }
        }

        TestContext.Current.TestOutputHelper?.WriteLine(
            $"{result.Modules.Count} images, {result.Bytes / (1024 * 1024)} MB in {result.Elapsed.TotalMilliseconds:0} ms; " +
            $"PresentationFramework {resident} of {pages} readable pages resident");
        // Windows may trim a few pages between the warm-up and this check; nearly all must be there.
        Assert.True(pages > 1000, $"only {pages} readable pages in PresentationFramework.dll");
        Assert.True(resident >= pages * 0.95, $"{resident} of {pages} PresentationFramework pages resident after the warm-up");
    }

    [Fact]
    public void Readable_regions_stay_inside_each_framework_image()
    {
        foreach ((string name, nint imageBase, long imageSize) in FrameworkImageWarmup.FrameworkModules())
        {
            long covered = 0;
            foreach ((nint regionBase, long regionSize) in FrameworkImageWarmup.ReadableRegions(imageBase, imageSize))
            {
                Assert.True(regionBase >= imageBase && regionBase + regionSize <= imageBase + imageSize, $"{name}: region outside the image");
                covered += regionSize;
            }

            Assert.True(covered > 0 && covered <= imageSize, $"{name}: {covered} of {imageSize} bytes readable");
        }
    }
}
