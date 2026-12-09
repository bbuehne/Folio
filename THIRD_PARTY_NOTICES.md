# Third-Party Notices

Folio is MIT licensed. This file lists every third-party component bundled with
or shipped in the app, with its license.

## License rule

Only permissively licensed dependencies may be bundled: MIT, Apache-2.0, BSD
(2/3-clause), ISC, MPL-2.0, or similarly permissive licenses. No GPL or AGPL
component may be shipped in the app. Build-time and test-only tools are listed
too when practical. Any new dependency must be added to the table below in the
same change that introduces it.

| Component | Version | License | Used by | Source URL |
|-----------|---------|---------|---------|------------|
| CommunityToolkit.Mvvm | 8.4.2 | MIT | Folio.ViewModels (ObservableObject, source generators) | https://github.com/CommunityToolkit/dotnet |
| Microsoft.Extensions.Logging (+ .Abstractions, and transitive Microsoft.Extensions.* DI/Options/Primitives) | 10.0.14 | MIT | Folio.Core logging | https://github.com/dotnet/runtime |
| monaco-editor | 0.58.0 | MIT | Folio.Web editor page (raw editor, ADR 0121). Its license and ThirdPartyNotices.txt ship in `web\licenses\monaco-editor\` | https://github.com/microsoft/monaco-editor |
| Embedded in the monaco-editor bundle: marked 14.0.0 (MIT), DOMPurify 3.4.17 (MPL-2.0 OR Apache-2.0, used under Apache-2.0), @vscode/diff 0.0.2-145 (MIT), and the VS Code components listed in Monaco's ThirdPartyNotices.txt | as pinned by monaco-editor 0.58.0 | see each | Folio.Web editor page | https://github.com/microsoft/monaco-editor/blob/main/ThirdPartyNotices.txt |
| Microsoft.Web.WebView2 (Core, Wpf, WebView2Loader.dll) | 1.0.4370.26 | BSD-3-Clause (LICENSE.txt in the NuGet package; Copyright Microsoft Corporation) | Folio.App.Wpf (editor page hosting). The WebView2 Runtime itself is installed separately and is not redistributed | https://aka.ms/webview |

## Development and test only (not shipped)

| Component | Version | License | Used by | Source URL |
|-----------|---------|---------|---------|------------|
| xunit.v3.mtp-v2 | 4.0.4 | Apache-2.0 | .NET tests | https://github.com/xunit/xunit |
| FlaUI.Core / FlaUI.UIA3 | 5.0.0 | MIT | UI tests | https://github.com/FlaUI/FlaUI |
| vite | 8.4.2 | MIT | web build | https://github.com/vitejs/vite |
| vitest | 5.1.2 | MIT | web tests | https://github.com/vitest-dev/vitest |
| happy-dom | 21.0.4 | MIT | web tests | https://github.com/capricorn86/happy-dom |
| ts-json-schema-generator | 2.10.0 | MIT | bridge schema generation (gen:bridge) | https://github.com/vega/ts-json-schema-generator |
| ajv | 8.20.0 | MIT | bridge schema validation in web tests | https://github.com/ajv-validator/ajv |
| @playwright/test | 1.65.2 | Apache-2.0 | web e2e | https://github.com/microsoft/playwright |
| typescript | 6.0.3 | Apache-2.0 | web build | https://github.com/microsoft/TypeScript |
| eslint, @eslint/js | 10.16.0, 10.0.1 | MIT | web lint | https://github.com/eslint/eslint |
| typescript-eslint | 8.75.0 | MIT | web lint | https://github.com/typescript-eslint/typescript-eslint |
| globals | 17.15.0 | MIT | web lint | https://github.com/sindresorhus/globals |
| @types/node | 24.19.4 | MIT | web build | https://github.com/DefinitelyTyped/DefinitelyTyped |

Transitive dev dependencies in `src/Folio.Web/pnpm-lock.yaml` (142 packages at M0) are MIT, Apache-2.0, BSD-2/3-Clause, ISC, MPL-2.0 (lightningcss) and BlueOak-1.0.0 (minimatch); none ship.
