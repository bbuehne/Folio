using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using Folio.App.Wpf.Controls;
using Folio.App.Wpf.Tests.Infrastructure;
using Xunit;

namespace Folio.App.Wpf.Tests;

/// <summary>
/// The view-mode buttons take the theme's ToggleButton style (M2 gate, seen in the dark Folio.Snap shots): an implicit
/// style matches its exact type only, so the ModeToggleButton subclass kept the classic light look in dark mode.
/// </summary>
public sealed class ModeToggleButtonStyleTests
{
    [Fact]
    public void A_mode_button_uses_the_ToggleButton_style_in_scope_and_follows_a_change_of_it()
    {
        Sta.Run(() =>
        {
            var themed = new Style(typeof(ToggleButton));
            var button = new ModeToggleButton { Content = "Raw" };
            var panel = new StackPanel { Children = { button } };
            panel.Resources[typeof(ToggleButton)] = themed;

            Assert.Same(themed, button.Style);

            // A theme change swaps the dictionary entry; the dynamic reference follows it.
            var other = new Style(typeof(ToggleButton));
            panel.Resources[typeof(ToggleButton)] = other;
            Assert.Same(other, button.Style);
        });
    }
}
