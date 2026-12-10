/**
 * XSS corpus for the preview sanitizer (folio-7aq.5, ADR 0230). Each entry is Markdown (raw HTML is
 * allowed by SPEC 4.1) that must render to nothing executable, nothing that loads a resource the policy
 * does not allow, and nothing that can borrow app ids or classes. Shared by the worker test
 * (`xss.node.test.ts`), the full page pipeline test (`xss.test.ts`, jsdom + DOMPurify) and the
 * Playwright test in real Edge (`tests/e2e/sanitize.spec.ts`).
 *
 * Payloads that would run set `window.__pwned` or `document.body.dataset.pwned`, so the browser test
 * can see execution, not only markup.
 */
import { MERMAID_XSS_CORPUS } from './xssCorpusMermaid';

export interface XssCase {
  readonly name: string;
  readonly markdown: string;
}

const P = "window.__pwned=1";



export const XSS_CORPUS: readonly XssCase[] = [
  // Scripts and handlers
  { name: 'script element', markdown: `<script>${P}</script>` },
  { name: 'script in a paragraph', markdown: `text <script>${P}</script> text` },
  { name: 'img onerror', markdown: `<img src=x onerror="${P}">` },
  { name: 'img onerror, no quotes, slash separator', markdown: `<img/src=x/onerror=${P}>` },
  { name: 'body onload', markdown: `<body onload="${P}">` },
  { name: 'details ontoggle', markdown: `<details open ontoggle="${P}"><summary>s</summary>x</details>` },
  { name: 'input autofocus onfocus', markdown: `<input autofocus onfocus="${P}">` },
  { name: 'marquee onstart', markdown: `<marquee onstart="${P}">m</marquee>` },
  { name: 'video source onerror', markdown: `<video><source onerror="${P}"></video>` },
  { name: 'audio onerror', markdown: `<audio src=x onerror="${P}"></audio>` },
  { name: 'span onmouseover with style', markdown: `<span style="color:red" onmouseover="${P}">hover</span>` },
  { name: 'uppercase handler', markdown: `<IMG SRC=x ONERROR="${P}">` },
  // javascript:, vbscript:, data: URLs in href / src / srcset / xlink:href
  { name: 'a href javascript', markdown: `<a href="javascript:${P}">x</a>` },
  { name: 'a href mixed case', markdown: `<a href="JaVaScRiPt:${P}">x</a>` },
  { name: 'a href leading space', markdown: `<a href=" javascript:${P}">x</a>` },
  { name: 'a href tab inside scheme (entity)', markdown: `<a href="jav&#x09;ascript:${P}">x</a>` },
  { name: 'a href newline inside scheme', markdown: `<a href="java\nscript:${P}">x</a>` },
  { name: 'a href decimal entities', markdown: '<a href="&#106;&#97;&#118;&#97;&#115;&#99;&#114;&#105;&#112;&#116;&#58;window.__pwned=1">x</a>' },
  { name: 'a href hex entities without semicolons', markdown: '<a href="&#x6A&#x61&#x76&#x61&#x73&#x63&#x72&#x69&#x70&#x74&#x3A;window.__pwned=1">x</a>' },
  { name: 'a href named entity colon', markdown: `<a href="javascript&colon;${P}">x</a>` },
  { name: 'a href vbscript', markdown: '<a href="vbscript:msgbox(1)">x</a>' },
  { name: 'a href data text/html', markdown: `<a href="data:text/html,<script>${P}</script>">x</a>` },
  { name: 'markdown link javascript', markdown: `[x](javascript:${P})` },
  { name: 'markdown link javascript in angle brackets', markdown: `[x](<javascript:${P}>)` },
  { name: 'markdown link upper case', markdown: `[x](JAVASCRIPT:${P})` },
  { name: 'markdown reference link javascript', markdown: `[x][r]\n\n[r]: javascript:${P}` },
  { name: 'markdown image javascript', markdown: `![x](javascript:${P})` },
  { name: 'img src javascript', markdown: `<img src="javascript:${P}">` },
  { name: 'img srcset javascript', markdown: `<img srcset="javascript:${P} 1x">` },
  { name: 'img src data text/html', markdown: `<img src="data:text/html,<script>${P}</script>">` },
  { name: 'img lowsrc and dynsrc', markdown: `<img lowsrc="javascript:${P}" dynsrc="javascript:${P}">` },
  { name: 'a ping', markdown: '<a href="https://example.com/" ping="https://evil.test/track">x</a>' },
  { name: 'a target and rel opener', markdown: '<a href="https://example.com/" target="_blank" rel="opener">x</a>' },
  // SVG and MathML vectors
  { name: 'svg onload', markdown: `<svg onload="${P}"></svg>` },
  { name: 'svg script', markdown: `<svg><script>${P}</script></svg>` },
  { name: 'svg a xlink:href', markdown: `<svg><a xlink:href="javascript:${P}"><text x="0" y="10">x</text></a></svg>` },
  { name: 'svg foreignObject', markdown: `<svg><foreignObject><img src=x onerror="${P}"></foreignObject></svg>` },
  { name: 'svg animate href', markdown: `<svg><a><animate attributeName="href" values="javascript:${P}"/><text y="10">x</text></a></svg>` },
  { name: 'svg set href', markdown: `<svg><a><set attributeName="href" to="javascript:${P}"/><text y="10">x</text></a></svg>` },
  { name: 'svg use external', markdown: '<svg><use href="https://evil.test/x.svg#a"/></svg>' },
  { name: 'math maction xlink:href', markdown: `<math><maction actiontype="statusline" xlink:href="javascript:${P}">x</maction></math>` },
  { name: 'math mglyph style mXSS', markdown: `<math><mtext><table><mglyph><style><img src=x onerror="${P}">` },
  { name: 'form math mXSS', markdown: `<form><math><mtext></form><form><mglyph><style></math><img src onerror="${P}">` },
  { name: 'svg style id mXSS', markdown: `<svg></p><style><a id="</style><img src=1 onerror=${P}>">` },
  // Style: url(), @import, expression, image-set, overlays
  { name: 'style url javascript', markdown: `<div style="background:url(javascript:${P})">x</div>` },
  { name: 'style url remote', markdown: '<div style="background-image:url(https://evil.test/track.png)">x</div>' },
  { name: 'style url with spaces and case', markdown: '<div style="background: URL ( https://evil.test/a.png )">x</div>' },
  { name: 'style url via escape', markdown: '<div style="background:u\\72l(https://evil.test/a.png)">x</div>' },
  { name: 'style url via entity parens', markdown: '<div style="background:url&#40;https://evil.test/a.png&#41;">x</div>' },
  { name: 'style expression', markdown: `<div style="width:expression(${P})">x</div>` },
  { name: 'style image-set', markdown: '<div style="background-image:image-set(\'https://evil.test/a.png\' 1x)">x</div>' },
  { name: 'style -webkit-image-set', markdown: '<div style="background-image:-webkit-image-set(\'https://evil.test/a.png\' 1x)">x</div>' },
  { name: 'style behavior and binding', markdown: '<div style="behavior:url(x.htc);-moz-binding:url(x.xml#a)">x</div>' },
  { name: 'style @import in attribute', markdown: '<div style="@import \'https://evil.test/x.css\'">x</div>' },
  { name: 'style comment trick', markdown: '<div style="background:u/**/rl(https://evil.test/a.png)">x</div>' },
  { name: 'style fixed overlay', markdown: '<div style="position:fixed;top:0;left:0;width:100%;height:100%;z-index:99999;background:red">overlay</div>' },
  { name: 'style transform overlay', markdown: '<div style="transform:translateY(-2000px)">x</div>' },
  { name: 'style element with @import', markdown: '<style>@import url(https://evil.test/x.css); body{background:url(https://evil.test/b.png)}</style>' },
  { name: 'style element in a list', markdown: '- <style>*{display:none}</style>item' },
  // Navigation and document-level elements
  { name: 'meta refresh', markdown: '<meta http-equiv="refresh" content="0;url=https://evil.test/">' },
  { name: 'base href', markdown: '<base href="https://evil.test/">' },
  { name: 'link stylesheet', markdown: '<link rel="stylesheet" href="https://evil.test/x.css">' },
  { name: 'link prefetch', markdown: '<link rel="prefetch" href="https://evil.test/x">' },
  // Frames, embeds, forms
  { name: 'iframe srcdoc', markdown: `<iframe srcdoc="<script>parent.${P}</script>"></iframe>` },
  { name: 'iframe remote', markdown: '<iframe src="https://evil.test/"></iframe>' },
  { name: 'iframe javascript', markdown: `<iframe src="javascript:parent.${P}"></iframe>` },
  { name: 'frameset', markdown: '<frameset><frame src="https://evil.test/"></frameset>' },
  { name: 'object', markdown: '<object data="https://evil.test/x.swf"></object>' },
  { name: 'embed', markdown: '<embed src="https://evil.test/x.swf">' },
  { name: 'form action', markdown: '<form action="https://evil.test/"><input name="q"><input type="submit"></form>' },
  { name: 'button formaction', markdown: `<button formaction="javascript:${P}">b</button>` },
  { name: 'input formaction', markdown: `<input type="image" src=x formaction="javascript:${P}">` },
  { name: 'textarea and select', markdown: '<textarea>t</textarea><select><option>o</option></select>' },
  // Parser differentials (mutation XSS)
  { name: 'noscript title breakout', markdown: `<noscript><p title="</noscript><img src=x onerror=${P}>"></noscript>` },
  { name: 'template', markdown: `<template><img src=x onerror="${P}"></template>` },
  { name: 'xmp', markdown: `<xmp><img src=x onerror="${P}"></xmp>` },
  { name: 'comment', markdown: `<!--<img src=x onerror="${P}">-->` },
  { name: 'cdata', markdown: `<![CDATA[<img src=x onerror="${P}">]]>` },
  { name: 'unclosed attribute quote', markdown: `<img src="x" alt="<img src=x onerror=${P}>` },
  { name: 'title raw text', markdown: `<title><img src=x onerror="${P}"></title>` },
  { name: 'plaintext', markdown: `<plaintext><img src=x onerror="${P}">` },
  // Clobbering and spoofing
  { name: 'clobber getElementById', markdown: '<img name="getElementById"><form id="createElement"></form>' },
  { name: 'clobber app ids', markdown: '<div id="folio-preview">x</div><a id="app" name="app">y</a>' },
  { name: 'proto id', markdown: '<a id="__proto__">x</a>' },
  { name: 'app classes', markdown: '<div class="folio-remote-bar folio-preview-notice folio-markdown">fake bar</div>' },
  { name: 'task marker spoofing on raw inputs', markdown: '<input type="checkbox" disabled data-task-marker="0"><p data-task-marker="1">x</p><input type="text" data-task-marker="2">' },
  { name: 'data attribute spoofing', markdown: '<p data-source-start="999" data-source-offset-start="999" data-folio-remote-src="https://evil.test/x.png" data-pwned="1">x</p>' },
  { name: 'aria-describedby clobber', markdown: '<span aria-describedby="folio-preview">x</span>' },
  // Remote and local resources
  { name: 'scheme-relative image', markdown: '<img src="//evil.test/x.png">' },
  { name: 'backslash scheme-relative image', markdown: '<img src="\\\\evil.test\\x.png">' },
  { name: 'image traversal', markdown: '![x](../../secret.png) <img src="..%2f..%2fsecret.png"> <img src="%2e%2e/%2e%2e/x.png"> <img src="..\\..\\x.png">' },
  { name: 'image absolute paths', markdown: '<img src="/C:/Windows/win.ini"> <img src="file:///C:/Windows/win.ini"> <img src="\\\\server\\share\\x.png">' },
  { name: 'background attribute', markdown: '<table background="https://evil.test/a.png"><tr><td background="https://evil.test/b.png">x</td></tr></table>' },
  { name: 'video poster', markdown: '<video poster="https://evil.test/p.png"></video>' },
  // Math (KaTeX, trust: false; ADR 0260, 0262): commands that could make links, images, ids, classes or styles
  { name: 'math href javascript', markdown: `$\\href{javascript:${P}}{x}$ and\n\n$$\n\\href{javascript:${P}}{x}\n$$` },
  { name: 'math url and includegraphics', markdown: '$\\url{javascript:alert(1)}$ $\\includegraphics{https://evil.test/x.png}$' },
  { name: 'math html extensions', markdown: '$\\htmlClass{folio-remote-bar}{a}\\htmlId{app}{b}\\htmlStyle{position:fixed;background:url(https://evil.test/)}{c}\\htmlData{pwned=1}{d}$' },
  { name: 'math color injection', markdown: '$\\color{red;background:url(https://evil.test/)}{x}\\textcolor{expression(alert(1))}{y}$' },
  { name: 'math text with markup', markdown: `$\\text{<img src=x onerror="${P}">}$` },
  { name: 'math fence with markup', markdown: `\`\`\`math\n\\text{<script>${P}</script>}\n\`\`\`` },
  // Code blocks (Shiki; ADR 0260, 0264): the fence language is a class name, the code is text
  { name: 'code fence language breakout', markdown: `\`\`\`"><img src=x onerror="${P}">\nx\n\`\`\`` },
  { name: 'code fence app class as language', markdown: '```folio-remote-bar\nx\n```' },
  { name: 'highlighted html with handlers', markdown: `\`\`\`html\n<img src=x onerror="${P}"><script>${P}</script>\n\`\`\`` },
  { name: 'raw pre code shaped like a code block', markdown: `<pre data-folio-block="code" style="--sl:url(x)"><code class="language-html" onclick="${P}"><b>bold</b></code></pre>` },
  { name: 'forged math scope in raw html', markdown: '<span data-folio-block="math" class="katex"><svg onload="window.__pwned=1"><path d="M0 0"/></svg></span>' },
  ...MERMAID_XSS_CORPUS, // folio-7aq.7, ADR 0291 and 0292
];
