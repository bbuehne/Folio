# Building Folio for Mac

Folio for Mac (`src/Folio.App.Maui`, ADR 0850) is an early version for people who build it themselves. There is no download yet.

## What it does

Open, edit, preview and save Markdown and text files, in tabs and several windows. Unsaved text comes back after a quit or a crash.
HTML and LaTeX files open as text. The sidebar, history, the settings window, export and printing are not in it yet.

Text from an input method (Chinese, Japanese, Korean) is not supported: the first word can arrive wrong.

## What you need

- A Mac with Apple silicon, and Xcode 27.2 with its license accepted.
- The .NET SDK that `global.json` names, with the MAUI workload for Mac Catalyst: `dotnet workload install maui-maccatalyst`.
- Node.js and pnpm as for the web layer (`src/Folio.Web/package.json`).

## Build and run

```bash
cd src/Folio.Web
pnpm install --frozen-lockfile
pnpm run build:webkit
cd ../..
dotnet build src/Folio.App.Maui
open src/Folio.App.Maui/bin/Debug/net10.0-maccatalyst/maccatalyst-arm64/Folio.app
```

The project is not in `Folio.slnx`, so the Windows build and its CI do not need the workload.

## Try it without touching your own data

Folio keeps its data in `~/Library/Application Support/Folio` and its logs in `~/Library/Logs/Folio`. For tests give it another folder:

```bash
open --env FOLIO_DATA_DIR=/tmp/folio-try -a "$PWD/src/Folio.App.Maui/bin/Debug/net10.0-maccatalyst/maccatalyst-arm64/Folio.app"
```

UI automation must send key presses. Text inserted by a tool loses letters in the Catalyst web view (ADR 0850).
