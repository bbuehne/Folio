# Folio and Minuit: what integration could look like

- **Status:** Notes for the owner's planning with the Minuit orchestrator (2026-12-18). Nothing decided or built.
- **Sources:** Minuit's own answers (Minuit session, 2026-12-18); Minuit repository github.com/bbuehne/Minuit (`docs/design.md`).
- **Related:** [claude-session-bridge.md](claude-session-bridge.md) (section 10, project affiliation), [cc-docket-needs.md](cc-docket-needs.md),
  [ADR 0841](../decisions/0841-extensions-are-out-of-process-connectors.md) (connectors), [ADR 0842](../decisions/0842-platform-targets.md) (ports)

## 1. What Minuit is (as Minuit describes it)

A read-only, near-real-time web app and installable PWA (FastAPI + Jinja + HTMX, Python, uv) that watches beads (`bd`) issue trackers.

- Projects are listed in `%USERPROFILE%\.minuit\config.toml`, one entry per repository path (the folder that holds `.beads`), also keyed by
  beads' `project_id`; `/minuit register` (its companion Claude Code mod) adds one.
- Never writes to anyone's beads (every `bd` call is `--readonly`), except its own team mirrors under `~/.minuit/mirrors`.
- Serves `127.0.0.1:8765` only; remote use through Cloudflare Tunnel + Access.
- Shows per project: overview cards (ready/blocked/in-progress, stale warnings, roadmap), board, issue detail with history,
  dependency explorer, insights; plus a cross-project feed of changes (agents included, via heartbeats from its mod), People, Search.

**Interfaces (all read-only):** HTTP JSON (`/api/projects`, `/api/status`, `/api/projects/{slug}/events`,
`/api/projects/{slug}/issues/{id}`, `/graph/{id}`, `/raw`, `/healthz`); Server-Sent Events at `/api/stream`; an MCP connector at
`/mcp` (projects, project, search_issues, issue, people, insights). Files it reads: `~/.minuit/heartbeats/<project_id>.jsonl`,
`~/.minuit/roadmaps/<project_id>.toml`. No inbox, no writes. Local requests need no auth.

**Roadmap:** M1-M10 done. Open: `minuit-83b`, showing what waits on the owner per project from the docket server (design question with
the owner); `minuit-dln`, ops only.

## 2. The five ideas, with both sides' view

| # | Idea | Minuit's view | Folio's notes |
| --- | --- | --- | --- |
| 1 | Minuit's project status inside Folio | Realistic: read `/api/projects` + `/api/stream`, or the `/mcp` tools. Folio's Inbox inside Minuit: skip, both can read the docket server. | Under ADR 0841 Folio's code names no tool, so this is a small **`folio-minuit` connector** program (read Minuit's API and SSE, speak a Folio protocol). It needs a new capability beyond the inbox: **project cards** (name, root, counts, warnings, link back). Agreed: no relay of docket items between the two. |
| 2 | Open a project's docs in Folio from Minuit | Useful, but Minuit is a web page: needs a URL scheme Folio registers (e.g. `folio://open?path=...`); Folio must check the path and probably confirm, since the link may come from a remote page; only works on the PC running Folio. Minuit links, it does not render repo files. | A `folio:` protocol handler is **security-sensitive**: any web page can fire it. Rules if built: only open existing local files under a registered/known project root or an allowlist; never execute, never pass arguments to anything but Folio's open path; confirm in a non-activating prompt for anything not already open; registered per user by the installer (like the file associations, ADR 0720), never on this PC by tests. |
| 3 | Shared project identity | **The most valuable of the five.** Proposal: the git top-level folder as a full absolute path, normalized (Windows: full path, drive letter upper-case, backslashes, no trailing slash), falling back to the folder that holds `.beads`. Minuit asked the docket server the same about its `repoRoot`. | Matches Folio's proposal (concept section 10: root folder = git root, else working folder) and CC-Docket's `repoRoot`. Needs one written normalization rule shared by Folio, CC-Docket, the docket server and Minuit, plus the case rule for macOS/Linux (ADR 0842: Folio's path-identity audit, folio-ltg.4). |
| 4 | Folio's activity as a link target from Minuit | Plausible through the same URL scheme (`folio://activity?root=...`); low priority. | Same security rules as 2; opens the Activity panel for a project root. |
| 5 | Folio serving Minuit's plans | Nothing concrete; Minuit renders its own views and stays read-only. | Nothing to do. |

## 3. What this suggests (for the owner to decide)

1. **First, agree the project identity** across Folio, CC-Docket, the docket server and Minuit (idea 3): one normalized root-path rule and
   its case rule. It costs little and every later integration depends on it.
2. **Then a read-only Minuit connector for Folio** (idea 1): project cards in Folio beside the documents of the same root.
3. **A `folio:` URL scheme** (ideas 2 and 4) only with the safety rules above and a security ADR first.

## 4. Not verified

- Minuit's API shapes beyond the endpoint names; whether its SSE stream is suitable for a connector to hold open.
- How the shared identity behaves for nested repositories, worktrees (Folio's agents use `.claude/worktrees/...`), and drive-letter vs UNC
  paths.

## 5. Update 2026-12-23: both orchestrators' joint recommendation

Not decided by the owner and not built. Since section 1 was written, Minuit released 0.1.0 and follows ADR 0847.

1. **First: issue ids in documents.** Folio marks ids such as `folio-d64.6` in the rendered view (the editor later), shows title and state on
   hover, and opens the issue in Minuit on click. **Then: a one-line project status** with a link. No relay of docket items.
2. The connector lives in Minuit's repository and Minuit runs it. It is off by default on both sides, uses a stdio relay from Folio, never starts
   Folio, and reconnects quietly.
3. Per project root it names literal id prefixes (no regular expressions), then answers batched lookups. Folio sends the root and the ids, never
   the document's path or text. Answers are plain untrusted text: title, state from a fixed set, label, link, "as of" time.
4. Folio marks only ids that a lookup confirmed, after the document has rendered. Marks are never in the file, a copy, a print or an export. Without
   an answer the document stays plain. Minuit counted 326 different ids in `docs/PROGRESS.md`, so a lookup needs a cap of about 500, or parts.
5. In Folio this needs its own ADR and a new capability, and comes after review comments (folio-d64.6). It does not wait for the macOS port.
6. A `folio:` link stays out. If wanted, compare it with asking through the connector, behind a security ADR.

**For the owner to decide:** whether and when to build it, the privacy text, and whether Minuit should be able to open files in Folio.

### Changed later the same day: it must also work on the Mac, and perhaps iOS

The Minuit session reports this as the owner's requirement. A connector on the same PC cannot meet it, so points 2 and 3 above are replaced;
the rest stands. Still a discussion, nothing approved.

- Folio gets a **list** (id, title, state, "as of" time, optional link), keeps a copy and looks ids up on the device.
- **Possible sources:** the repository's own `.beads/issues.jsonl` (no network, as fresh as the last export or pull), or a list that Minuit
  publishes to Eponine and Folio fetches over HTTPS (fresher, works on iOS; issue titles leave the PC). Folio's lean: the file first.
- A fetching client inside Folio needs an amendment of [ADR 0841](../decisions/0841-extensions-are-out-of-process-connectors.md), a neutral format,
  a read-only key separate from the Inbox's, and new privacy text. Off by default.
- **Project:** beads' `project_id` where Folio can read it, else the person picks the project; an id that fits several projects stays plain.

## 6. The owner's answers (2026-12-23)

- **Issue ids:** yes, with both sources, each chosen in Settings. The repository's file is built ([ADR 0880](../decisions/0880-issue-ids-in-documents.md)).
  Eponine's list is built too ([ADR 0882](../decisions/0882-issue-lists-from-eponine.md), folio-7f1.2); Minuit does not publish lists yet.
- **Opening a project file from Minuit:** a security review first ([open-from-minuit-security.md](open-from-minuit-security.md), folio-je2h). The owner then chose both ways
  (q78): Copy path in Minuit, and the connector. Folio's side of the connector is built ([ADR 0881](../decisions/0881-connector-asks-to-open-a-project-file.md), folio-15c4).
