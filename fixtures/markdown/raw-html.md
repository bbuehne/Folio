# Raw inline HTML

Raw HTML is allowed but must be sanitized.

## Allowed (should render)

<span style="color: red">Red text via span style</span>, <span style="color:#0a7d2c;font-weight:bold">green bold</span>, and <mark>mark</mark>, <kbd>Ctrl</kbd>+<kbd>S</kbd>, <sub>sub</sub>, <sup>sup</sup>.

<details>
<summary>Click to expand</summary>

Hidden content inside details.

</details>

<div align="center" style="background:#eef;padding:8px">Styled div with background</div>

## Must be sanitized away (should NOT execute)

The following script block should NOT execute and must be removed:

<script>document.body.setAttribute('data-pwned', 'script-executed'); alert('SCRIPT EXECUTED - this is a bug');</script>

The following image has an onerror handler that should NOT execute; the handler attribute must be stripped:

<img src="images/does-not-exist.png" onerror="document.body.setAttribute('data-pwned','onerror')" alt="broken image with handler">

The following button has an onclick handler that should NOT execute (attribute must be stripped):

<button onclick="alert('ONCLICK EXECUTED - this is a bug')">Click me (handler should be gone)</button>

The following iframe to a remote origin should NOT be present in the rendered output:

<iframe src="https://example.com/" width="400" height="200" title="remote iframe should be removed"></iframe>

A javascript: URL link should NOT be navigable:

<a href="javascript:alert('JS URL EXECUTED')">javascript: link (href should be stripped)</a>

Text after all the hostile elements: if you can read this, the preview survived.
