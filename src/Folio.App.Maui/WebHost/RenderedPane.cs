namespace Folio.App.Maui.WebHost;

/// <summary>
/// A rendered view that is not in the editor page, because what it shows is the user's and gets no bridge: an HTML file
/// (<see cref="HtmlPane"/>) or the PDF of a LaTeX file (<see cref="PdfPane"/>). Main thread.
/// </summary>
internal abstract class RenderedPane : Grid, IDisposable
{
    public abstract void Show();

    public abstract void Hide();

    public abstract void TakeKeyboard();

    public abstract void Dispose();
}
