using Folio.ViewModels.Settings;

namespace Folio.ViewModels.Welcome;

/// <summary>
/// One opt-in choice on the Welcome window (folio-096, design 2.3 "same words everywhere"). Its label, description and tag
/// are read from <see cref="SettingsCatalog"/> by settings key, so the Welcome window and the Settings window never word
/// the same setting two ways.
/// </summary>
public sealed class WelcomeChoice
{
    /// <summary>Reads the choice for <paramref name="settingsKey"/> from the catalogue.</summary>
    /// <exception cref="InvalidOperationException">The catalogue has no row for the key.</exception>
    public WelcomeChoice(string settingsKey)
    {
        SettingInfo info = SettingsCatalog.Rows.FirstOrDefault(r => r.Key == settingsKey)
            ?? throw new InvalidOperationException($"SettingsCatalog has no row for '{settingsKey}'.");
        SettingsKey = settingsKey;
        Label = info.Label;
        Description = info.Description;
        TagText = info.Tag == SettingTag.None ? null : SettingRowViewModel.TagLabel(info.Tag);
        GroupHeading = SettingsCatalog.Groups.First(g => g.Id == info.GroupId).Heading;
    }

    /// <summary>The settings.json key this choice sets.</summary>
    public string SettingsKey { get; }

    /// <summary>The catalogue label.</summary>
    public string Label { get; }

    /// <summary>The catalogue description.</summary>
    public string Description { get; }

    /// <summary>"Changes Windows" or "Uses the internet", or null with no tag.</summary>
    public string? TagText { get; }

    /// <summary>True when <see cref="TagText"/> is set.</summary>
    public bool HasTag => TagText is not null;

    /// <summary>The catalogue's group heading for the row (for example "Open with Folio").</summary>
    public string GroupHeading { get; }
}
