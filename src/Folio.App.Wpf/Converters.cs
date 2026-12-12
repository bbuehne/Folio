using System.Globalization;
using System.Windows;
using System.Windows.Data;

namespace Folio.App.Wpf;

/// <summary>True (or any non-null, non-false value) to <see cref="Visibility.Visible"/>, else Collapsed. ConverterParameter "Invert" flips it.</summary>
public sealed class VisibleWhenConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        bool visible = value switch
        {
            null => false,
            bool b => b,
            int count => count > 0,
            string s => s.Length > 0,
            _ => true,
        };
        if (parameter is "Invert")
        {
            visible = !visible;
        }

        return visible ? Visibility.Visible : Visibility.Collapsed;
    }

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}

/// <summary>
/// The banner's "Show changes" button wording: "Show diff" when the buffer has unsaved changes (the notice is
/// <see cref="Folio.Core.Changes.ExternalChangeKind.Diverged"/>), else "Show changes" (SPEC 5.4). ConverterParameter
/// "Name" gives the accessible name (no access key marker); otherwise the label with an underscore access key.
/// </summary>
public sealed class ShowChangesLabelConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        string text = value is Folio.Core.Changes.ExternalChangeKind.Diverged ? "Show diff" : "Show changes";
        return parameter is "Name" ? text : "_" + text;
    }

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}

/// <summary>
/// An <see cref="Folio.Core.Changes.ExternalChangeNotice"/> to Visible when it offers the action named by ConverterParameter
/// (a <see cref="Folio.Core.Changes.ExternalChangeActions"/> name), else Collapsed. The banner shows exactly the buttons the
/// notice offers (SPEC 5.4); it does not use the command's enabled state for this, because a button must not vanish while a
/// confirmation dialog disables the window or while its own command runs.
/// </summary>
public sealed class OffersActionConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        value is Folio.Core.Changes.ExternalChangeNotice notice
        && parameter is string name
        && Enum.TryParse(name, out Folio.Core.Changes.ExternalChangeActions action)
        && notice.Allows(action)
            ? Visibility.Visible
            : Visibility.Collapsed;

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}

/// <summary>
/// True when the bound enum value's name equals ConverterParameter (menu check marks for the view mode, the settings window's
/// radio buttons). Back: a radio button turned on gives that enum value; turned off gives nothing (the one turned on writes).
/// </summary>
public sealed class EnumEqualsConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        value is not null && parameter is string name && string.Equals(value.ToString(), name, StringComparison.Ordinal);

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        value is true && parameter is string name && targetType.IsEnum
            ? Enum.Parse(targetType, name, ignoreCase: false)
            : Binding.DoNothing;
}
