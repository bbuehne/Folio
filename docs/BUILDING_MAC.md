# Building Folio for Mac

Folio for Mac (`src/Folio.App.Maui`, ADR 0850) is an early version for people who build it themselves. There is no download yet.

## What it does

Open, edit, preview and save Markdown and text files, in tabs and several windows. Unsaved text comes back after a quit or a crash.
LaTeX files have a PDF view; Folio asks before it downloads the LaTeX engine (ADR 0894). HTML files have a rendered view, which never loads anything from the internet. File > Open Folder... shows a folder in a sidebar, and Command+P goes to a file in it (ADR 0886). What the menus offer, and what they leave out, is in ADR 0888. View > Local History shows the versions Folio kept of a file (ADR 0890). Folio > Settings... changes the settings that work on the Mac (ADR 0891). File > Export to HTML, Export to PDF and Print work for Markdown, HTML and LaTeX files, except that a LaTeX file has no HTML export (ADR 0892). View > Show Command Palette lists the commands and their keys (ADR 0893). Help > User Guide opens the [guide for the Mac](USER_GUIDE_MAC.md), and Help > Getting Started its [short version](GETTING_STARTED_MAC.md) (ADR 0895).

Text from an input method (Chinese, Japanese, Korean) is not supported: the first word can arrive wrong.

## What you need

- A Mac with Apple silicon, and Xcode 27.2 with its license accepted.
- The .NET SDK that `global.json` names, with the MAUI workload for Mac Catalyst:
  `dotnet workload install maui-maccatalyst --version 10.0.405.1`. The next version, 10.0.405.2, needs Xcode 27.3.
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

The project is not in `Folio.slnx`, so the Windows build does not need the workload. The CI job "Mac app" builds it and starts it
once with `tools/mac/check-start.sh`. Then `swift tools/mac/check-network.swift <Folio.app> <empty work folder>` checks that a page in
the HTML view reaches nothing on the network (ADR 0820), and `swift tools/mac/check-bridge.swift <Folio.app> <empty work folder>` that a
session reaches Folio (ADR 0902).

## Try it without touching your own data

Folio keeps its data in `~/Library/Application Support/Folio` and its logs in `~/Library/Logs/Folio`. For tests give it another folder:

```bash
open --env FOLIO_DATA_DIR=/tmp/folio-try -a "$PWD/src/Folio.App.Maui/bin/Debug/net10.0-maccatalyst/maccatalyst-arm64/Folio.app"
```

UI automation must send key presses. Text inserted by a tool loses letters in the Catalyst web view (ADR 0850).
