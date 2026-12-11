using System.IO;
using System.Text;
using System.Windows;
using Folio.App.Wpf.Dialogs;
using Folio.ViewModels.Shell;
using Microsoft.Win32;

namespace Folio.App.Wpf.Services;

/// <summary>
/// <see cref="IDialogService"/> for WPF: the themed <see cref="ShellDialog"/> for prompts with custom buttons, the
/// common file dialogs from <c>Microsoft.Win32</c>, and <see cref="MessageBox"/> for errors. Dialogs are modal over
/// the window the user used last. Each method completes when the user has answered (the modal loop pumps messages).
/// </summary>
internal sealed class DialogService(Func<Window?> owner) : IDialogService
{
    public Task<UnsavedChangesChoice> PromptUnsavedChangesAsync(IReadOnlyList<UnsavedDocument> documents)
    {
        ArgumentNullException.ThrowIfNull(documents);
        string message = documents.Count == 1
            ? $"Do you want to save the changes to \"{documents[0].Title}\"?"
            : $"Do you want to save the changes to these {documents.Count} documents?";
        IReadOnlyList<string>? items = documents.Count == 1
            ? null
            : [.. documents.Select(d => d.FilePath is null ? d.Title : $"{d.Title}  ({d.FilePath})")];

        object result = ShellDialog.Show(
            owner(),
            "Unsaved changes",
            message + Environment.NewLine + "Your changes are lost if you don't save them.",
            items,
            [
                new DialogButton(documents.Count == 1 ? "_Save" : "_Save all", "SaveButton", UnsavedChangesChoice.Save, IsDefault: true),
                new DialogButton("Do_n't save", "DontSaveButton", UnsavedChangesChoice.DontSave),
                new DialogButton("Cancel", "CancelButton", UnsavedChangesChoice.Cancel, IsCancel: true),
            ]);
        return Task.FromResult((UnsavedChangesChoice)result);
    }

    public Task<IReadOnlyList<string>> PickOpenFilesAsync(OpenFileRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        var dialog = new OpenFileDialog
        {
            Title = "Open",
            Multiselect = true,
            Filter = BuildFilter(request.Filters),
            CheckFileExists = true,
        };
        if (request.InitialDirectory is { } dir && Directory.Exists(dir))
        {
            dialog.InitialDirectory = dir;
        }

        bool ok = owner() is { IsLoaded: true } window ? dialog.ShowDialog(window) == true : dialog.ShowDialog() == true;
        return Task.FromResult<IReadOnlyList<string>>(ok ? dialog.FileNames : []);
    }

    public Task<string?> PickSaveFileAsync(SaveFileRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (ShellActivation.NoActivate)
        {
            // The common dialog always activates and cannot be driven by UI tests; in no-activate mode (tests and automation
            // with an overridden data dir, ADR 0114) the shell's own dialog asks for the full path instead (ADR 0603).
            return Task.FromResult(PromptForSavePath(request));
        }

        var dialog = new SaveFileDialog
        {
            Title = request.Title ?? "Save As",
            FileName = request.SuggestedFileName,
            Filter = BuildFilter(request.Filters),
            OverwritePrompt = true,
            AddExtension = true,
            DefaultExt = request.Filters.FirstOrDefault()?.Extensions.FirstOrDefault(e => e != "*") ?? string.Empty,
        };
        if (request.InitialDirectory is { } dir && Directory.Exists(dir))
        {
            dialog.InitialDirectory = dir;
        }

        bool ok = owner() is { IsLoaded: true } window ? dialog.ShowDialog(window) == true : dialog.ShowDialog() == true;
        return Task.FromResult(ok ? dialog.FileName : null);
    }

    /// <summary>
    /// The no-activate stand-in for the Save dialog (ADR 0603): a text prompt for a full path, pre-filled with the suggested
    /// name in the initial folder, checked like the common dialog checks it (full path, existing folder, the first filter's
    /// extension added when there is none), and the same overwrite question.
    /// </summary>
    private string? PromptForSavePath(SaveFileRequest request)
    {
        string defaultExtension = request.Filters.FirstOrDefault()?.Extensions.FirstOrDefault(e => e != "*") ?? string.Empty;
        string initial = request.InitialDirectory is { } dir && Directory.Exists(dir)
            ? Path.Combine(dir, request.SuggestedFileName)
            : request.SuggestedFileName;
        string Complete(string text)
        {
            string path = text.Trim().Trim('"');
            return defaultExtension.Length > 0 && Path.GetExtension(path).Length == 0 ? $"{path}.{defaultExtension}" : path;
        }

        string? Validate(string text)
        {
            string path = Complete(text);
            if (!Path.IsPathFullyQualified(path))
            {
                return "Enter a full path, for example C:\\Users\\me\\Documents\\notes.html.";
            }

            return Directory.Exists(Path.GetDirectoryName(path)) ? null : "That folder does not exist.";
        }

        string? answer = ShellDialog.ShowTextPrompt(
            owner(),
            request.Title ?? "Save As",
            "File name (full path):",
            new DialogTextInput(initial, initial.Length, Validate),
            "_Save");
        if (answer is null)
        {
            return null;
        }

        string target = Complete(answer);
        if (File.Exists(target))
        {
            object replace = ShellDialog.Show(
                owner(),
                request.Title ?? "Save As",
                $"{Path.GetFileName(target)} already exists. Do you want to replace it?",
                null,
                [
                    new DialogButton("_Replace", "ConfirmButton", true),
                    new DialogButton("Cancel", "CancelButton", false, IsDefault: true, IsCancel: true),
                ]);
            if (replace is not true)
            {
                return null;
            }
        }

        return target;
    }

    public Task<bool> ConfirmAsync(ConfirmRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        object result = ShellDialog.Show(
            owner(),
            request.Title,
            request.Message,
            null,
            [
                new DialogButton(request.ConfirmText, "ConfirmButton", true),
                new DialogButton("Cancel", "CancelButton", false, IsDefault: true, IsCancel: true),
            ]);
        return Task.FromResult((bool)result);
    }

    public Task<string?> PickChoiceAsync(ChoiceRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        List<DialogButton> buttons =
        [
            .. request.Options.Select((o, i) => new DialogButton(o.Label, "Choice_" + o.Id, o.Id, IsDefault: i == 0)),
            new DialogButton("Cancel", "CancelButton", string.Empty, IsCancel: true),
        ];
        object result = ShellDialog.Show(owner(), request.Title, request.Message, null, buttons, stackButtons: true);
        return Task.FromResult<string?>(result is string { Length: > 0 } id ? id : null);
    }

    public Task ShowErrorAsync(string title, string message)
    {
        if (ShellActivation.IsQuiet)
        {
            // MessageBox always activates; the shell's own dialog can be shown without taking the foreground (ADR 0114, and
            // the quiet start of a primary folio mcp started, folio-cat).
            ShellDialog.Show(owner(), title, message, null, [new DialogButton("OK", "OkButton", true, IsDefault: true, IsCancel: true)]);
            return Task.CompletedTask;
        }

        if (owner() is { IsLoaded: true } window)
        {
            MessageBox.Show(window, message, title, MessageBoxButton.OK, MessageBoxImage.Error);
        }
        else
        {
            MessageBox.Show(message, title, MessageBoxButton.OK, MessageBoxImage.Error);
        }

        return Task.CompletedTask;
    }

    /// <summary>"Markdown (*.md;*.markdown)|*.md;*.markdown|All files (*.*)|*.*". The extension "*" means all files.</summary>
    internal static string BuildFilter(IReadOnlyList<FileTypeFilter> filters)
    {
        if (filters.Count == 0)
        {
            return "All files (*.*)|*.*";
        }

        var builder = new StringBuilder();
        foreach (FileTypeFilter filter in filters)
        {
            string patterns = string.Join(';', filter.Extensions.Select(e => e == "*" ? "*.*" : "*." + e));
            if (builder.Length > 0)
            {
                builder.Append('|');
            }

            builder.Append(filter.Name).Append(" (").Append(patterns).Append(")|").Append(patterns);
        }

        return builder.ToString();
    }
}
