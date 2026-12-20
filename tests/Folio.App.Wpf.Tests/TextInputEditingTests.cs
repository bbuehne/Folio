using System.Windows.Controls;
using System.Windows.Input;
using Folio.App.Wpf.Shell;
using Folio.Core.Bridge.Protocol;
using Xunit;

namespace Folio.App.Wpf.Tests;

/// <summary>
/// Edit > Undo to Select All on the shell's own text boxes (folio-tdo, ADR 0851): each command is WPF's
/// <see cref="ApplicationCommands"/> counterpart, run on the text box with the box's own enablement (no Cut in a read-only box, no
/// Copy without a selection, nothing copied out of a password box), and the box the keyboard was in is kept while focus is in the
/// menu but dropped when it goes anywhere else (a web view, the tree). The window-level focus events are exercised by the FlaUI
/// test; these run the routing on real controls on an STA thread.
/// </summary>
public sealed class TextInputEditingTests
{
    [Theory]
    [InlineData(EditCommand.Undo, "Undo")]
    [InlineData(EditCommand.Redo, "Redo")]
    [InlineData(EditCommand.Cut, "Cut")]
    [InlineData(EditCommand.Copy, "Copy")]
    [InlineData(EditCommand.Paste, "Paste")]
    [InlineData(EditCommand.SelectAll, "SelectAll")]
    public void Each_command_is_the_application_command_of_the_same_name(EditCommand command, string name) =>
        Assert.Equal(name, WpfTextInputEditing.RoutedCommandFor(command).Name);

    [Fact]
    public void Select_all_and_copy_follow_the_text_box_and_a_read_only_box_cannot_cut()
    {
        Sta.Run(() =>
        {
            var box = new TextBox { Text = "hello world" };
            Assert.False(WpfTextInputEditing.CanExecute(box, EditCommand.Copy)); // nothing selected
            WpfTextInputEditing.Execute(box, EditCommand.SelectAll);
            Assert.Equal("hello world", box.SelectedText);
            Assert.True(WpfTextInputEditing.CanExecute(box, EditCommand.Copy));
            Assert.True(WpfTextInputEditing.CanExecute(box, EditCommand.Cut));

            box.IsReadOnly = true;
            Assert.False(WpfTextInputEditing.CanExecute(box, EditCommand.Cut));
            Assert.False(WpfTextInputEditing.CanExecute(box, EditCommand.Paste));
            Assert.True(WpfTextInputEditing.CanExecute(box, EditCommand.Copy));
        });
    }

    [Fact]
    public void A_box_with_nothing_to_undo_offers_no_undo_or_redo_and_running_them_changes_nothing()
    {
        Sta.Run(() =>
        {
            var box = new TextBox { Text = "keep" };
            Assert.False(WpfTextInputEditing.CanExecute(box, EditCommand.Undo));
            Assert.False(WpfTextInputEditing.CanExecute(box, EditCommand.Redo));
            WpfTextInputEditing.Execute(box, EditCommand.Undo);
            WpfTextInputEditing.Execute(box, EditCommand.Redo);
            Assert.Equal("keep", box.Text);
        });
    }

    [Fact]
    public void A_password_box_never_copies_or_cuts()
    {
        Sta.Run(() =>
        {
            var box = new PasswordBox { Password = "secret" };
            WpfTextInputEditing.Execute(box, EditCommand.SelectAll);
            Assert.False(WpfTextInputEditing.CanExecute(box, EditCommand.Copy));
            Assert.False(WpfTextInputEditing.CanExecute(box, EditCommand.Cut));
        });
    }

    [Fact]
    public void The_tracked_box_is_kept_through_the_menu_and_dropped_elsewhere()
    {
        Sta.Run(() =>
        {
            var box = new TextBox();
            var other = new TextBox();
            var password = new PasswordBox();
            Assert.Same(box, WpfTextInputEditing.Track(null, box));
            Assert.Same(other, WpfTextInputEditing.Track(box, other));
            Assert.Same(password, WpfTextInputEditing.Track(box, password));
            Assert.Same(box, WpfTextInputEditing.Track(box, new MenuItem())); // Alt or a click opened Edit
            Assert.Same(box, WpfTextInputEditing.Track(box, new Menu()));
            Assert.Null(WpfTextInputEditing.Track(box, null)); // the keyboard went into a web view's window
            Assert.Null(WpfTextInputEditing.Track(box, new Button())); // or anywhere else in the shell
            Assert.Null(WpfTextInputEditing.Track(null, new MenuItem()));
        });
    }
}
