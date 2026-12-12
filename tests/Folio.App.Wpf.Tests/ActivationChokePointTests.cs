using System.IO;
using System.Text.RegularExpressions;
using System.Windows;
using Folio.App.Wpf.Services;
using Folio.App.Wpf.Tests.Infrastructure;
using Xunit;

namespace Folio.App.Wpf.Tests;

/// <summary>
/// The single choke point for activation (folio-8gx.7, ADR 0114 amendment): every call in the shell that could give a Folio
/// window the foreground goes through <see cref="ShellActivation"/>, which skips it in no-activate mode and during a quiet
/// start. The decisions are tested with the activation passed in, so nothing here can take the foreground; a source check keeps
/// new code from calling the activating APIs directly.
/// </summary>
public sealed class ActivationChokePointTests
{
    private static readonly Regex Forbidden = new(@"\bActivate\(\)|AllowSetForegroundWindow\(|MessageBox\.Show\(|SetForegroundWindow\(", RegexOptions.CultureInvariant);

    [Fact]
    public void A_quiet_shell_never_activates_a_window()
    {
        Sta.Run(() =>
        {
            var window = new Window();
            int activations = 0;

            Assert.False(ShellActivation.TryActivate(window, quiet: true, _ => activations++));
            Assert.Equal(0, activations);

            Assert.True(ShellActivation.TryActivate(window, quiet: false, w => { Assert.Same(window, w); activations++; }));
            Assert.Equal(1, activations); // a normal start brings the window forward as before
            window.Close();
        });
    }

    [Fact]
    public void A_quiet_second_launch_never_lets_the_primary_take_the_foreground()
    {
        int asked = 0;

        Assert.Equal(ShellActivation.ForegroundGrant.Skipped, ShellActivation.AllowForegroundFor(42, quiet: true, _ => { asked++; return true; }));
        Assert.Equal(0, asked);

        // Normal mode: a launch from Explorer still lets the primary come forward (ADR 0041).
        Assert.Equal(ShellActivation.ForegroundGrant.Granted, ShellActivation.AllowForegroundFor(42, quiet: false, pid => { Assert.Equal(42, pid); return true; }));
        Assert.Equal(ShellActivation.ForegroundGrant.Failed, ShellActivation.AllowForegroundFor(42, quiet: false, _ => false));
    }

    [Theory]
    [InlineData(ShellActivation.WmActivateAppMessage, 1, "WM_ACTIVATEAPP (Folio became the foreground application)")]
    [InlineData(ShellActivation.WmActivateAppMessage, 0, null)] // another application took over: not an activation
    [InlineData(ShellActivation.WmActivateMessage, 1, "WM_ACTIVATE (WA_ACTIVE)")]
    [InlineData(ShellActivation.WmActivateMessage, 2, "WM_ACTIVATE (WA_CLICKACTIVE)")]
    [InlineData(ShellActivation.WmActivateMessage, 0x10001, "WM_ACTIVATE (WA_ACTIVE)")] // minimized flag in the high word
    [InlineData(ShellActivation.WmActivateMessage, 0, null)] // WA_INACTIVE
    [InlineData(0x0007, 0, null)] // WM_SETFOCUS alone is not reported
    public void Activations_of_a_no_activate_window_are_described_for_the_log(int message, int wParam, string? expected)
    {
        Assert.Equal(expected, ShellActivation.DescribeActivation(message, wParam));
    }

    /// <summary>
    /// Window.Activate, AllowSetForegroundWindow and MessageBox.Show (which always activates) are called only by
    /// ShellActivation (and declared in NativeMethods). Comments are ignored.
    /// </summary>
    [Fact]
    public void Only_ShellActivation_calls_the_activating_APIs()
    {
        string shell = Path.Combine(RepoRoot(), "src", "Folio.App.Wpf");
        Regex forbidden = Forbidden;
        string[] allowed = ["ShellActivation.cs", "NativeMethods.cs"];
        var offenders = new List<string>();
        foreach (string file in Directory.EnumerateFiles(shell, "*.cs", SearchOption.AllDirectories))
        {
            string relative = Path.GetRelativePath(shell, file);
            if (relative.StartsWith("bin" + Path.DirectorySeparatorChar, StringComparison.Ordinal)
                || relative.StartsWith("obj" + Path.DirectorySeparatorChar, StringComparison.Ordinal)
                || allowed.Contains(Path.GetFileName(file)))
            {
                continue;
            }

            string[] lines = File.ReadAllLines(file);
            for (int i = 0; i < lines.Length; i++)
            {
                string code = StripComment(lines[i]);
                if (forbidden.IsMatch(code))
                {
                    offenders.Add($"{relative}:{i + 1}: {lines[i].Trim()}");
                }
            }
        }

        Assert.True(offenders.Count == 0, "Activate the window through ShellActivation (folio-8gx.7):" + Environment.NewLine + string.Join(Environment.NewLine, offenders));
    }

    [Theory]
    [InlineData("window.Activate();", true)]
    [InlineData("existing.Activate();", true)]
    [InlineData("Activate();", true)]
    [InlineData("MessageBox.Show(message, title);", true)]
    [InlineData("NativeMethods.AllowSetForegroundWindow(pid);", true)]
    [InlineData("_ = ShellActivation.TryActivate(window);", false)]
    [InlineData("Model.App.NotifyWindowActivated(Model.Window);", false)]
    [InlineData("base.OnActivated(e);", false)]
    [InlineData("// window.Activate(); in a comment", false)]
    public void The_source_check_recognises_direct_activation(string line, bool flagged)
    {
        Regex forbidden = Forbidden;
        Assert.Equal(flagged, forbidden.IsMatch(StripComment(line)));
    }

    private static string StripComment(string line)
    {
        int comment = line.IndexOf("//", StringComparison.Ordinal);
        return comment >= 0 ? line[..comment] : line;
    }

    private static string RepoRoot()
    {
        for (DirectoryInfo? d = new(AppContext.BaseDirectory); d is not null; d = d.Parent)
        {
            if (File.Exists(Path.Combine(d.FullName, "Folio.slnx"))) return d.FullName;
        }

        throw new InvalidOperationException("Folio.slnx not found above the test assembly.");
    }
}
