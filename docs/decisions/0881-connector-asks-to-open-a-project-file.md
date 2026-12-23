# 0881. A connector may ask Folio to open a project file

- **Status:** Proposed (the message format is for Minuit to check; it becomes Accepted (revisit) when folio-15c4 is built)
- **Date:** 2026-12-23

## Context

- Minuit shows projects and issues in a web page. The owner wants two ways from there to a document in Folio (q78, 2026-12-23): a Copy path button in
  Minuit, which needs nothing from Folio, and a button that asks Folio to open the file. This ADR is about the second.
- The security review ([open-from-minuit-security.md](../design/open-from-minuit-security.md)) compared the ways and gave eight rules (its section 5).
  This ADR turns them into a protocol. A `folio:` link was rejected there.
- A connector is a separate program that talks to Folio through a versioned protocol, and Folio's code names no specific tool (ADR 0841). "Minuit" below is an example.
- Folio's pipe admits only the same Windows user at the same elevation (ADR 0041). Such a program can already open files with `folio <path>`, so it gains
  nothing here. The rules are for the case that somebody else makes the connector ask.

## Decision

### 1. How a connector asks

`folio ask-open [--data-dir PATH]` reads **one line** of JSON from standard input, writes **one line** of JSON to standard output and exits. Nothing from the request is
ever on a command line. It never starts Folio. UTF-8, one object, at most 16 KiB. Unknown, duplicate and missing fields are refused.

```json
{"type":"file.askOpen","protocol":1,"client":"Minuit","project":"C:\\Dev\\Folio","path":"docs/ARCHITECTURE.md","line":120}
```

| Field | Rule |
| --- | --- |
| `type`, `protocol` | exactly `file.askOpen` and `1` |
| `client` | the name the connector gives itself, 1 to 40 characters, single-line display text with the character rules of ADR 0840; shown, never trusted |
| `project` | the project's folder: a full local path that `DisplayPaths` accepts, at most 1024 characters |
| `path` | the file, relative to `project`, with `/` between names, at most 1024 characters. Refused: an empty name, `.`, `..`, a leading `/`, `\`, `:`, and whatever `DisplayPaths` refuses in the joined path |
| `line` | optional, from 1 |

### 2. What it answers

```json
{"type":"file.asked","protocol":1}
{"type":"file.refused","protocol":1,"code":"off"}
```

| `code` | Meaning | Exit code |
| --- | --- | --- |
| (`file.asked`) | Folio took the request. **It does not say that a file opened** | 0 |
| `invalid` | the request breaks a rule of section 1 | 2 |
| `notRunning` | no Folio with a window is running | 3 |
| `off` | the switch in Settings is off, or this Folio is too old | 4 |
| `busy` | too soon after another request, a question is open, or the quiet time after a No | 5 |

Folio answers **before it looks at the disk**. So neither the answer nor the time it takes says whether a folder or file exists, is allowed, or is already open. A person who says
No is not reported either; later requests get `busy` for a while, for every folder alike.

### 3. What Folio does with it, in this order

1. **Switch:** `connections.openRequests`, off by default, in Settings > Connections: "Programs may ask to open a project file". The Inbox's switch does not include it.
2. **Rate:** at most one request a second is taken, one question is open at a time in the whole app, and for 30 seconds after a No none is taken. Nothing is queued.
3. **Form:** the rules of section 1, without touching the disk. Then the answer is sent.
4. **Folder:** it is on a fixed or removable drive of this computer (not a mapped network drive), holds a `.git` or `.beads` entry itself, and is not a drive's root, the user's
   profile folder or a folder above that. No program such as `git` is started to find out.
5. **File:** an ordinary file, still inside the folder after every link on the way is followed. A link is read, not followed blindly: one that leads to another computer or
   out of the folder ends the request without contacting that place. Anything under `.git` or `.beads` is refused.
6. **Kind:** Folio shows it (Markdown, HTML, LaTeX, plain text and the other text kinds), and it is not one of the files that usually hold secrets
   (`HistoryExclusions`, with the person's own patterns).
7. **Permission:** the folder is on the list of allowed folders, or the person is asked now (section 4).
8. **Checks 5 and 6 again** after an answer, because time has passed.
9. **Open:** the tab opens, or is selected if the file is open. `line` is revealed in a new or unchanged tab.

A request that ends at step 4, 5 or 6 opens nothing and asks nothing. Folio's window shows a short notice, at most one at a time: "*Minuit* asked for a file that Folio does not open this way."

### 4. The question

> **A program asks to open a file.** It calls itself "Minuit".
> Folder: `C:\Dev\Folio` · File: `docs/ARCHITECTURE.md`
> **[No]** [Open only this file] [Allow for this folder]

- No is the default and what Escape does. The other two work only 0.7 seconds after the question appears and have no access key, as in ADR 0857.
- It is a bar in Folio's window, not a dialog, so nothing comes forward and nothing takes the keyboard (ADR 0714). The taskbar button may flash. It is
  announced to screen readers. Unanswered, it goes away after 2 minutes, which counts as a No.
- "Allow for this folder" stores the folder **and** the program's name in `connections.openRequestFolders` (at most 100). Settings shows, removes and resets them.
  The name is only a label: another program of the same user could use it, and could open files anyway.

### 5. How the file is shown

- **An HTML document opens with its scripts off.** The person can turn them on in the document as usual. If it is already open, its state stays as it is.
- A LaTeX document is not compiled because of the request.
- Nothing is saved, changed or closed. The file is added to recent files like any other.

### 6. What the connector must do

These rules cannot be checked by Folio; a connector that has a web page must keep them.

- **Prove that the click came from its own page:** a secret only that page has, and a check of `Origin` and `Host` on every request.
- **Not offer the action to remote pages, and not accept it from them.** If the page is also served through a tunnel, the tunnel is served on a port of its own where the
  action does not exist. The sender's address proves nothing there.
- **Treat the relative path as hostile text.** It comes from issues and documents that others write. Pass it on as data, on standard input.
- **Not ask for a mirror** of a project that lives on somebody else's computer.
- Show `file.asked` as "Asked Folio", never as "Opened".

## Consequences

- One small command and one capability; the Inbox protocol (ADR 0840) is unchanged. On the pipe it is a new capability `openRequests` with one request type,
  answered with `error unknownType` by older builds, which `folio ask-open` reports as `off`.
- Tests for every rule: form, each refusal, links (file, folder, to another computer), order of answer and disk access, rate and quiet time, the question's default and delay, HTML
  with scripts off, nothing takes the focus, settings.
- **Open point:** another Windows user on the same computer can reach a web page that a connector serves on `127.0.0.1`. Folio cannot see that. The
  connector must not give its secret to a page that has not shown it belongs to the owner. Until it can, the action should be used only on a computer with one user.
- **Left over:** a program of the same user could swap a file between the check and the opening. It gains nothing it could not do itself.
- Work: folio-15c4 (Folio); Minuit builds its side after it has checked this format.

## Platforms

- **Logic:** checks, rate limit and codec in Core; the question and the settings list in ViewModels; the shell draws the bar and wires standard input and output.
- **Platform services:** the instance channel (named pipe today), the drive kind and link reading, the taskbar flash; each behind an interface.
- **macOS:** the same command and messages over the Unix socket. `DisplayPaths` must accept `/` paths first (folio-kgc.16); "not a mapped network drive" becomes "a local
  volume"; the Dock icon may bounce once instead of the flash. A sandboxed app would also need the person's permission for the folder.
- **iOS companion:** not applicable: it has no project folders, and pages on a phone must not offer the action.
- **Data and protocol:** plain JSON with a version. `path` always uses `/`. `project` is the platform's own full path; folders are compared by the platform's case rule (ADR 0847).
- **Web layer:** none.
- **Linux (later):** as macOS, with case-sensitive paths.

## Alternatives considered

- **A `folio:` link, or running `folio <path>`:** see the security review, section 3.
- **A message of `folio bridge`:** it would give every Claude session the ability, under a permission the person gave for messages.
- **A tool of `folio mcp`:** that serves a model working for the person, and it answers whether files exist and which are open.
- **Saying why a file was not opened:** helpful, but it lets a caller explore the disk. The person sees the reason in Folio.
- **Asking about each file:** people stop reading a question they see every day.
- **Letting the connector give a full path:** the folder is what the person allows, so the request must name it.

## References

- [open-from-minuit-security.md](../design/open-from-minuit-security.md), [minuit-integration.md](../design/minuit-integration.md)
- ADR 0041, 0711, 0714, 0833 (secret files), 0840, 0841, 0844, 0847, 0857. Beads: folio-15c4, folio-je2h, folio-kgc.16.
