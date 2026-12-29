/**
 * Whether no element of the page has the keyboard, so a bar that is dismissed gives it back to the view. In the Mac's web view a
 * click on a button takes the keyboard from the page and gives it to nobody; the arrow keys then scroll nothing.
 */
export function nobodyHasKeyboard(doc: Document): boolean {
  return doc.activeElement === null || doc.activeElement === doc.body;
}
