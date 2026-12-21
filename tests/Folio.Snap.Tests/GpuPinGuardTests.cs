using Folio.GpuPin;
using Xunit;

namespace Folio.Snap.Tests;

/// <summary>The integrated-GPU pin decision on fake machines (folio-wax, ADR 0852). Nothing here reads the registry.</summary>
public sealed class GpuPinGuardTests
{
    private const string Root = @"C:\Program Files (x86)\Microsoft\EdgeWebView\Application";
    private const string Pin = "SpecificAdapter=1002&13C0&7E591462;GpuPreference=1073741824;";
    private const string OtherPin = "SpecificAdapter=10DE&2684&12345678;GpuPreference=1073741824;";

    private static string ExePath(string version) => $@"{Root}\{version}\msedgewebview2.exe";

    private static GpuPinInputs Machine(
        bool ci = false,
        bool skip = false,
        string[]? folders = null,
        params (string Version, string Data)[] pins) =>
        new(ci, skip, folders ?? ["143.0.1.1", "144.0.2.2", "EBWebView", "Download"], Root,
            pins.ToDictionary(p => ExePath(p.Version), p => p.Data, StringComparer.OrdinalIgnoreCase));

    [Fact]
    public void Ci_is_allowed_even_when_the_pin_lapsed() =>
        Assert.True(GpuPinGuard.Evaluate(Machine(ci: true, pins: ("143.0.1.1", Pin))).Allowed);

    [Fact]
    public void A_machine_without_any_msedgewebview2_entry_is_allowed()
    {
        GpuPinInputs inputs = Machine() with
        {
            Preferences = new Dictionary<string, string> { [@"C:\Windows\notepad.exe"] = "GpuPreference=1;" },
        };
        Assert.True(GpuPinGuard.Evaluate(inputs).Allowed);
    }

    [Fact]
    public void The_newest_runtime_having_the_same_pin_is_allowed() =>
        Assert.True(GpuPinGuard.Evaluate(Machine(pins: [("143.0.1.1", Pin), ("144.0.2.2", Pin)])).Allowed);

    [Fact]
    public void Only_the_newest_runtime_pinned_is_allowed() =>
        Assert.True(GpuPinGuard.Evaluate(Machine(pins: ("144.0.2.2", Pin))).Allowed);

    [Fact]
    public void An_older_entry_without_one_for_the_newest_runtime_is_refused_with_versions_and_the_fix()
    {
        GpuPinDecision decision = GpuPinGuard.Evaluate(Machine(pins: ("143.0.1.1", Pin)));

        Assert.False(decision.Allowed);
        Assert.Contains("144.0.2.2", decision.Message);
        Assert.Contains("143.0.1.1", decision.Message);
        Assert.Contains("Settings > System > Display > Graphics > Add desktop app", decision.Message);
        Assert.Contains(ExePath("144.0.2.2"), decision.Message);
        Assert.Contains(GpuPinGuard.SkipVariable, decision.Message);
    }

    [Fact]
    public void Versions_compare_numerically_not_as_text() =>
        Assert.False(GpuPinGuard.Evaluate(Machine(folders: ["99.0.0.1", "100.0.0.1"], pins: ("99.0.0.1", Pin))).Allowed);

    [Fact]
    public void A_different_adapter_on_the_newest_runtime_is_refused()
    {
        GpuPinDecision decision = GpuPinGuard.Evaluate(Machine(pins: [("143.0.1.1", Pin), ("144.0.2.2", OtherPin)]));

        Assert.False(decision.Allowed);
        Assert.Contains("wrong GPU", decision.Message);
        Assert.Contains("10DE&2684&12345678", decision.Message);
        Assert.Contains("1002&13C0&7E591462", decision.Message);
    }

    [Fact]
    public void The_newest_entry_is_compared_with_the_most_recent_older_one()
    {
        // 142 used another GPU long ago; 143 and 144 agree.
        Assert.True(GpuPinGuard.Evaluate(Machine(
            folders: ["142.0.0.1", "143.0.1.1", "144.0.2.2"],
            pins: [("142.0.0.1", OtherPin), ("143.0.1.1", Pin), ("144.0.2.2", Pin)])).Allowed);
    }

    [Fact]
    public void A_newest_entry_without_an_adapter_when_the_older_one_names_one_is_refused() =>
        Assert.False(GpuPinGuard.Evaluate(Machine(pins: [("143.0.1.1", Pin), ("144.0.2.2", "GpuPreference=1073741824;")])).Allowed);

    [Fact]
    public void The_override_variable_allows_a_lapsed_pin() =>
        Assert.True(GpuPinGuard.Evaluate(Machine(skip: true, pins: ("143.0.1.1", Pin))).Allowed);

    [Fact]
    public void No_versioned_runtime_folder_cannot_be_compared_and_is_allowed() =>
        Assert.True(GpuPinGuard.Evaluate(Machine(folders: ["EBWebView"], pins: ("143.0.1.1", Pin))).Allowed);

    [Fact]
    public void A_stale_entry_for_a_removed_older_folder_still_counts_as_the_pin_that_lapsed() =>
        Assert.False(GpuPinGuard.Evaluate(Machine(folders: ["144.0.2.2"], pins: ("141.0.0.1", Pin))).Allowed);
}
