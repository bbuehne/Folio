# Relative links and images

## Relative image (should load)

![Local sample](images/sample.png)

Same image via `./` prefix: ![Local sample dot slash](./images/sample.png)

Image with spaces encoded: ![Spaced](images/does%20not%20exist.png) (missing on purpose; should show a broken-image state, not crash).

## Remote image (should be BLOCKED by default)

![Remote image should be blocked](https://example.com/remote-image.png)

Click "load remote content for this document" in the bar to load it (it will 404 or load whatever example.com serves; the test is the blocking bar).

## Relative links

- [Sibling markdown file](kitchen-sink.md)
- [Same file anchor](#relative-image-should-load)
- [Heading in another file](headings-outline.md#deep-heading-level-4)
- [Parent-relative file](../README.md)
- [Data file](data/cars.csv)
- [Missing file](no-such-file.md)
- [External site](https://example.com)
- [Mail link](mailto:someone@example.com)
