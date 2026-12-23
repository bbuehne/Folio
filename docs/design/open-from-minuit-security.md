# Security review: opening a project file in Folio from Minuit

- **Status:** Decided 2026-12-23 (owner answer q78): both Copy path and the connector. The connector's message format is [ADR 0881](../decisions/0881-connector-asks-to-open-a-project-file.md). Nothing is built yet.
- **Date:** 2026-12-23
- **Question:** Minuit shows projects and issues in a web page. Should a click there open a document in Folio, and how?
- **Related:** [minuit-integration.md](minuit-integration.md), ADR 0041 (instance pipe), 0403 to 0405 and 0857 (HTML documents), 0711 (display commands),
  0714 (never take the focus), 0841 (connectors)

## 1. Recommendation

1. **Do not register a `folio:` link.** Every web page, e-mail and document could use it, and Folio cannot see who did.
2. **Start with a Copy path button in Minuit.** It needs no change in Folio: Ctrl+O, paste, Enter. There is nothing to attack.
3. **If that is too slow in daily use, let Minuit ask Folio as a connector,** with the rules in section 5. The most important part of the work is then in Minuit:
   making sure that the click came from its own page on this computer.

## 2. What is at stake

Opening a file is not harmless, although Folio never changes one:

- **HTML documents run their scripts** by default, shut off from Folio and, unless allowed, from the internet. A stranger who can choose the file can choose
  one that was downloaded a moment ago.
- **A path can name another computer.** Only looking whether `\\server\share\x.md` exists contacts that computer, and Windows may sign in to it.
- **It is shown.** A private file can appear while someone shares the screen, and it is added to recent files and, for text files, to local history.
- **It interrupts.** A window that comes forward takes the keyboard; repeated requests are a nuisance.

What already holds: Folio's pipe admits only the same user at the same elevation, and programs of that user can already open files (`folio <path>`, `folio mcp`). So
**a local program gets no new power** from any option here. The question is whether a **web page or another person** gets some through it.

## 3. The options

| | A. `folio:` link | B. Minuit runs `folio <path>` | C. Minuit asks as a connector | D. Copy path |
| --- | --- | --- | --- | --- |
| **Who can trigger it** | any page, mail, chat or document on the computer | whoever can make Minuit's server act | the same as B, but limited by Folio | only the person |
| **Does Folio know who asks** | no | no | yes, the connector's name (as it calls itself) | not needed |
| **Which files** | any the link names, unless Folio limits it | any | only files in project folders the person allowed | what the person pastes |
| **What the person sees** | the browser's question at best, then Folio's | nothing | Folio's question once for each project | nothing extra |
| **Can be switched off** | in Settings, for all callers at once | not in Folio | Settings > Connections | - |
| **Works in remote pages** | the link does nothing useful there and shows local paths | must be refused by Minuit | must be refused by Minuit | shows local paths unless left out |
| **Work** | small in Folio, but risky | small in Minuit | medium in both | very small in Minuit |

### A. A `folio:` link

- Windows starts the registered program with the address and says nothing about where it came from. Browsers usually ask first, but offer to stop asking for a site, and
  other programs may not ask at all.
- The address becomes a command line. An address with quotes in it, handed over by a careless program, could add options to Folio's start.
- Folio would have to ask every time, because it cannot tell Minuit from a stranger. People stop reading a question they see every day.
- **Signed links** (Minuit signs path and time with a key shared with Folio) would tell them apart. But the scheme stays open to everyone's input, and there is a key to keep and
  replace. Option C reaches the same without either.

### B. Minuit runs Folio itself

Possible today without any change in Folio, and that is its weakness: if Minuit's server can be tricked, nothing in Folio stands behind it. Not recommended.

### C. Minuit asks through a connector

Folio keeps the last word: the person allows Minuit, and allows each project. What is left is the way from the click to Minuit's server (section 4).

## 4. The part that lies in Minuit (B and C)

Minuit serves its page on this computer, and can serve it through a tunnel to other places. A request that **does** something in Folio needs more than a page that shows things. Minuit's
session has checked this section and plans its side accordingly:

- **Other web pages can send requests to `127.0.0.1`.** The request must carry a secret that only Minuit's own page has, and the server must check where it comes from
  (`Origin`) and which name it was called by (`Host`).
- **Requests through the tunnel also arrive from this computer,** so the sender's address proves nothing. The safest is that the tunnel cannot reach the action at all, for example because it
  is served on another port that the tunnel does not know. Leaving the button out of remote pages is right, but not a protection.
- **Local means the same computer, not the same person.** Another Windows user can reach a page served on `127.0.0.1` too. The secret must not be given to a page that did not prove it is the owner's.

## 5. Rules for Folio if C is built

1. A new capability "ask to open a project file", off by default, listed and switchable in Settings > Connections. The Inbox's permission does not include it.
2. The request names a **project folder and a path inside it**, not a free path. Checked first without touching the disk (`DisplayPaths`: a local drive, no network, device
   or stream names), then: the file exists, is an ordinary file, and is still inside the folder after links are followed.
3. **Folio asks once for each project folder:** "Minuit wants to open files in *folder*", with Allow for this folder, Open only this file, and No. No is the default, and the
   buttons work only after a moment, as in ADR 0857. The list of allowed folders is in Settings.
4. Only kinds of file Folio shows. **HTML documents open with scripts off.** Files that usually hold secrets, such as `.env`, are refused.
5. Folio is not started by it, and nothing takes the keyboard (ADR 0714): the tab opens, and the taskbar button may flash.
6. One question at a time; after No, 30 quiet seconds. At most one file a second.
7. The answer is only "asked" or "refused". It never says whether a file exists, or which are open.
8. An ADR, and tests for each rule, before it is released.

## 6. Not checked

- What each browser asks before it opens a link of an unknown kind, and what Windows passes on, is general knowledge here, not tested. It matters only for option A.
- Minuit's code was not read here. Its own session compared section 4 with the code.
- On a Mac the same reasoning holds. On an iPhone or iPad there are no project files to open.

## 7. Decision

Both (q78, 2026-12-23): Copy path in Minuit, and the connector with the rules above, worked out in ADR 0881.
