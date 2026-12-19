using Folio.Core.Preview;
using Xunit;

namespace Folio.Core.Tests.Preview;

/// <summary>
/// When a scripted page counts as finished for printing (folio-o6j, ADR 0849): <see cref="PrintSettle"/> with fake samples and
/// times, and <see cref="PrintReadiness.Parse"/> of the probe's untrusted answer.
/// </summary>
public class PrintSettleTests
{
    private static readonly DateTimeOffset T0 = new(2026, 12, 18, 12, 0, 0, TimeSpan.Zero);

    private static readonly PrintReadiness Quiet = new(Complete: true, PendingImages: 0, FontsLoaded: true, Elements: 40, Width: 800, Height: 2400, TextLength: 5000);

    private static DateTimeOffset At(int milliseconds) => T0 + TimeSpan.FromMilliseconds(milliseconds);

    [Fact]
    public void A_quiet_complete_page_settles_once_its_shape_held_for_the_quiet_time()
    {
        var settle = new PrintSettle(T0);

        Assert.Equal(PrintSettleState.Waiting, settle.Observe(At(0), true, Quiet, 0));
        Assert.Equal(PrintSettleState.Waiting, settle.Observe(At(200), true, Quiet, 0));
        Assert.Equal(PrintSettleState.Waiting, settle.Observe(At(400), true, Quiet, 0));
        Assert.Equal(PrintSettleState.Settled, settle.Observe(At(600), true, Quiet, 0));
        Assert.Equal(PrintSettleState.Settled, settle.State);
        Assert.Equal(PrintSettleState.Settled, settle.Observe(At(800), true, Quiet with { Elements = 99 }, 3)); // final
    }

    [Theory]
    [InlineData("elements")]
    [InlineData("width")]
    [InlineData("height")]
    [InlineData("text")]
    public void Any_change_of_shape_starts_the_quiet_time_again(string what)
    {
        var settle = new PrintSettle(T0);
        PrintReadiness changed = what switch
        {
            "elements" => Quiet with { Elements = 41 },
            "width" => Quiet with { Width = 801 },
            "height" => Quiet with { Height = 2500 },
            _ => Quiet with { TextLength = 5001 },
        };

        settle.Observe(At(0), true, Quiet, 0);
        settle.Observe(At(400), true, changed, 0);
        Assert.Equal(PrintSettleState.Waiting, settle.Observe(At(600), true, changed, 0));
        Assert.Equal(PrintSettleState.Settled, settle.Observe(At(900), true, changed, 0));
    }

    [Fact]
    public void Pending_images_fonts_requests_or_an_incomplete_document_hold_it()
    {
        PrintReadiness[] holding =
        [
            Quiet with { PendingImages = 1 },
            Quiet with { FontsLoaded = false },
            Quiet with { Complete = false },
        ];
        foreach (PrintReadiness sample in holding)
        {
            var settle = new PrintSettle(T0);
            for (int ms = 0; ms <= 2000; ms += 200)
            {
                Assert.Equal(PrintSettleState.Waiting, settle.Observe(At(ms), true, sample, 0));
            }
        }

        var requests = new PrintSettle(T0);
        for (int ms = 0; ms <= 2000; ms += 200)
        {
            Assert.Equal(PrintSettleState.Waiting, requests.Observe(At(ms), true, Quiet, 2));
        }

        // Once the request is answered and the shape has stayed the same all along, it settles at once.
        Assert.Equal(PrintSettleState.Settled, requests.Observe(At(2200), true, Quiet, 0));
    }

    [Fact]
    public void A_page_that_keeps_changing_ends_still_changing_at_the_cap()
    {
        var settle = new PrintSettle(T0);
        int ms = 0;
        PrintSettleState state = PrintSettleState.Waiting;
        for (int i = 0; state == PrintSettleState.Waiting; i++, ms += 200)
        {
            state = settle.Observe(At(ms), true, Quiet with { Elements = 40 + i }, 0);
            Assert.True(ms <= PrintSettle.Limit.TotalMilliseconds, "the cap holds");
        }

        Assert.Equal(PrintSettleState.StillChanging, state);
        Assert.Equal(PrintSettle.Limit.TotalMilliseconds, ms - 200);
    }

    [Fact]
    public void A_view_that_never_shows_the_current_text_ends_not_loaded()
    {
        var settle = new PrintSettle(T0);
        Assert.Equal(PrintSettleState.Waiting, settle.Observe(At(9800), false, null, 0));
        Assert.Equal(PrintSettleState.NotLoaded, settle.Observe(At(10000), false, null, 0));
    }

    [Fact]
    public void A_view_still_loading_at_the_cap_is_not_loaded_even_after_an_earlier_load()
    {
        var settle = new PrintSettle(T0);
        settle.Observe(At(0), true, Quiet with { Complete = false }, 0);
        Assert.Equal(PrintSettleState.NotLoaded, settle.Observe(At(10000), false, null, 0));
    }

    [Fact]
    public void A_load_or_an_unreadable_answer_restarts_the_quiet_time()
    {
        var settle = new PrintSettle(T0);
        settle.Observe(At(0), true, Quiet, 0);
        settle.Observe(At(200), false, null, 0); // a reload started
        settle.Observe(At(400), true, Quiet, 0);
        Assert.Equal(PrintSettleState.Waiting, settle.Observe(At(800), true, Quiet, 0));
        settle.Observe(At(1000), true, null, 0); // a forged or unreadable answer
        settle.Observe(At(1200), true, Quiet, 0);
        Assert.Equal(PrintSettleState.Waiting, settle.Observe(At(1600), true, Quiet, 0));
        Assert.Equal(PrintSettleState.Settled, settle.Observe(At(1700), true, Quiet, 0));
    }

    [Fact]
    public void The_thresholds_are_the_adrs()
    {
        Assert.Equal(TimeSpan.FromMilliseconds(200), PrintSettle.SampleInterval);
        Assert.Equal(TimeSpan.FromMilliseconds(500), PrintSettle.QuietTime);
        Assert.Equal(TimeSpan.FromSeconds(10), PrintSettle.Limit);
    }

    [Fact]
    public void The_probes_answer_is_read()
    {
        PrintReadiness? read = PrintReadiness.Parse("""{"ready":"complete","images":0,"fonts":"loaded","elements":40,"width":800,"height":2400,"text":5000}""");
        Assert.Equal(Quiet, read);

        PrintReadiness? loading = PrintReadiness.Parse("""{"ready":"interactive","images":3,"fonts":"loading","elements":1,"width":0,"height":0,"text":0}""");
        Assert.Equal(new PrintReadiness(false, 3, false, 1, 0, 0, 0), loading);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("null")]
    [InlineData("true")]
    [InlineData("[]")]
    [InlineData("\"complete\"")]
    [InlineData("{")]
    [InlineData("""{"images":0,"fonts":"loaded","elements":40,"width":800,"height":2400,"text":5000}""")] // no ready
    [InlineData("""{"ready":1,"images":0,"fonts":"loaded","elements":40,"width":800,"height":2400,"text":5000}""")]
    [InlineData("""{"ready":"complete","images":"0","fonts":"loaded","elements":40,"width":800,"height":2400,"text":5000}""")]
    [InlineData("""{"ready":"complete","images":-1,"fonts":"loaded","elements":40,"width":800,"height":2400,"text":5000}""")]
    [InlineData("""{"ready":"complete","images":0.5,"fonts":"loaded","elements":40,"width":800,"height":2400,"text":5000}""")]
    [InlineData("""{"ready":"complete","images":0,"fonts":"loaded","elements":1e300,"width":800,"height":2400,"text":5000}""")]
    [InlineData("""{"ready":"complete","images":0,"fonts":"loaded","elements":40,"width":800,"height":2400,"text":2199023255553}""")] // above the cap
    [InlineData("""{"ready":"complete","images":0,"fonts":null,"elements":40,"width":800,"height":2400,"text":5000}""")]
    public void Malformed_or_forged_answers_are_not_understood(string? json)
    {
        Assert.Null(PrintReadiness.Parse(json));
    }

    [Fact]
    public void A_huge_answer_is_not_read()
    {
        string padded = """{"ready":"complete","images":0,"fonts":"loaded","elements":40,"width":800,"height":2400,"text":5000,"x":""" + "\"" + new string('a', 5000) + "\"}";
        Assert.Null(PrintReadiness.Parse(padded));
    }

    [Fact]
    public void The_probe_is_a_constant_that_reads_only_the_fixed_fields()
    {
        string probe = UserContentScripts.ReadPrintReadiness;
        foreach (string field in new[] { "ready:", "images:", "fonts:", "elements:", "width:", "height:", "text:" })
        {
            Assert.Contains(field, probe, StringComparison.Ordinal);
        }

        Assert.DoesNotContain("fetch", probe, StringComparison.Ordinal);
        Assert.DoesNotContain("postMessage", probe, StringComparison.Ordinal);
        Assert.Equal("folio-print", UserContentScripts.PrintWorldName);
    }
}
