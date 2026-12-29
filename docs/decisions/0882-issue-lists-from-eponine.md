# 0882. Issue lists from Eponine: Folio's own read-only connection

- **Status:** Accepted (revisit)
- **Date:** 2026-12-23
- **Decided by:** the owner that both sources exist (q75) and the privacy text (q81); the rest by the orchestrator
- **Task:** folio-7f1.2. Builds on ADR 0880 (issue ids), 0842 (platforms), 0407 (remote addresses). **Amends ADR 0841**, points 1 and 2.

## Context

ADR 0880 explains issue ids from a file in the repository. A document outside a repository, or on a phone, has no such file. Eponine, a server the person runs, keeps
issue lists that a tracker such as Minuit publishes: ids, titles and states of one project. A program reads them with a key that can do nothing else (`lists:read`).

ADR 0841 says integrations are separate programs and Folio's code knows no specific tool. A connector for this would be a process whose only work is one HTTPS request
an hour, and a phone cannot run one.

## Decision

**Amendment of ADR 0841.** Folio itself may read data from a service when all of these hold: it only reads, the data is shown and never acted on, the format is
versioned and documented by the service, it is off until the person connects it, and it uses a key that can do nothing else. Everything that writes, asks or answers
stays a connector.

**Privacy text**, approved by the owner and shown word for word beside the Connect button: "Folio downloads the list of issue numbers, titles and states for your project
from Eponine, over the internet, with a key that can only read these lists. Folio tells Eponine which project it wants. It never sends your documents, their names, or
which issues you look at. A copy of the list stays on this computer so that ids also work offline; switching this off deletes it." A change that makes a sentence of it
untrue needs the owner.

**Connecting.** The person types the server's address. Folio asks the server for a code (`POST /v1/device`, kind `client`, scope `lists:read`, label "Folio"), shows it, and
the person approves it on the server's own page in their browser. Nobody copies a key. The page's address must be on the server that was typed.

**The key**

- It is kept behind `ISecretStore`; on Windows a file encrypted for the Windows account (DPAPI). It is never in `settings.json`, a log, a message or a crash report.
- **The server's address is kept with it, not in `settings.json`.** Programs may edit the settings; none may send the key elsewhere by doing so.
- HTTPS only; plain HTTP only for this computer itself. Redirects are not followed, cookies are not kept.
- Disconnect deletes the key and the copies here. The key itself ends on Eponine's page of keys, and the window says so.

**Which project.** The nearest `.beads/metadata.json` above the document, by the rules for the list's file (ADR 0880), gives `project_id`. A document without one uses the list
the person chose by name, setting `issues.otherDocuments` (empty: none). A project that Eponine has no list for gets none, never another project's. Folio first reads which lists there are and
asks only for one that is there, so the id of an unknown repository is not sent.

**When.** A list is asked for when a document that needs it is shown, then every 10 minutes while one is. `If-None-Match` makes an unchanged one cheap. Apart from the names of the lists for the
Settings window, there is no request without a shown Markdown document or notebook, and none while the source is another. Folio does not listen to Eponine's event stream: a standing connection for titles is not worth it.

**The copy.** One file for each project in Folio's local data. It is used at once and offline. It is deleted when the source is switched off, at Disconnect, when Eponine no longer has the
list, and 30 days after the last successful check, Eponine's own limit.

**What is shown.** The card names Eponine and the list. When the list is more than two hours old it says "Not updated since". States that Folio does not know are shown as the
word itself, at most 30 characters. No link is taken from a list.

**Limits.** 2 MiB and 5,000 issues for a list, 100 lists, 20 seconds for a request. Titles and names are cleaned like those of the file. Unknown fields are ignored; an unknown `format` is refused.

## Consequences

- The server sees the computer's IP address and when it asks, like any web server.
- A change of an issue can take 10 minutes to show.
- Someone with the Windows account can read the key; it opens titles only.
- Other services would each need this ADR's five conditions and the owner's word on their privacy text.

## Platforms

- **Logic:** Core (client, format, copies, project id), ViewModels (`EponineIssues`, the settings card). The shell gives the secret store and opens the browser.
- **Platform services:** secrets, new, behind `ISecretStore`; DPAPI on Windows.
- **macOS:** the Keychain behind the same interface; the rest is the same.
- **iOS companion (iPhone, iPad):** the reason for this source. Keychain; the list is chosen by name.
- **Data and protocol:** the copies are JSON with UTC times, named by a hash of the project id. Eponine's API is version 1. `issues.marks` gains the optional `stateText`.
- **Web layer:** one more line of text.
- **Linux (later):** the Secret Service behind the same interface.

## Alternatives considered

- **A connector process:** see Context.
- **Pasting a key:** it passes the clipboard and its history, and a key with more rights could be pasted.
- **Windows Credential Manager:** other programs list it, and tests could not keep to their own data folder.
- **Sending ids to be explained:** would tell the server what is read.

## References

- <https://github.com/bbuehne/eponine> (README, issue lists), <https://learn.microsoft.com/dotnet/standard/security/how-to-use-data-protection>

## Amendment 2026-12-23: the Keychain

`KeychainSecretStore` keeps the secrets of a Mac or an iPhone as generic passwords of one service. The shell names the service, one for each data folder, so a test run does not see the person's secrets.

- A Mac Catalyst or iOS app uses its own part of the Keychain, where a secret is readable only on this device and while it is unlocked. It needs a signed app: not tried, there is no such app yet.
- A plain macOS process uses the login keychain, a file, for which macOS ignores that rule (`kSecAttrAccessible`, SecItem.h): a secret is
  readable while that keychain is unlocked, usually as long as the person is logged in, and goes with the file into a backup. macOS may ask the person before another program, or a build with another signature, reads
  a secret, and `Read` waits for the answer. The shell should not call it on the UI thread.
- The tests use a keychain file of their own and cover reading, replacing and deleting. They forbid macOS to ask
  for a password on the screen, so a locked keychain fails the test. What a refused write does is not covered.

## Amendment 2026-12-28: two writers at the same time (folio-kgc.46)

In a keychain file macOS finds an entry and changes it in two steps. When another writer replaces the entry in between, the update fails with -67701 (`errSecInvalidRecord`), or finds
nothing and the add after it finds a duplicate. On a Mac with macOS 27.2.1 this failed the test with 16 writers.

- **In one process** a lock lets one `Write` or `Delete` at a time through, whichever store it comes from. `Read` does not wait for it.
- **Between processes** those two cases, and no other error, start again from the update: four tries in all, 20 ms apart, then the `IOException` as before.
- **Not known:** whether that is enough for two processes that share a keychain file. In a small trial outside Folio the second one's updates mostly failed with -25299, which is not tried again. Today
  `Write` has one caller, and a Mac Catalyst app uses its own part of the Keychain instead of a file; there this was not tried.
