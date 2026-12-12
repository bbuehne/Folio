# Security policy

## Supported versions

Folio is in beta. Only the latest release gets security fixes.

| Version | Supported |
|---|---|
| Latest release (0.9.x) | Yes |
| Anything older | No |

## Reporting a vulnerability

**Please do not report security problems in a public issue, a discussion or a pull request.**

Use GitHub's private reporting instead:

1. Open the **Security** tab of this repository.
2. Choose **Report a vulnerability**.
3. Describe the problem.

This sends a private security advisory that only the maintainers can see. If you cannot find the button, open a normal issue that says only "I would like to report a security problem privately", with no details, and a maintainer will arrange a private channel.

Please include:
- The Folio version (Settings, Updates and about) and your Windows build.
- What you did, what you expected and what happened.
- A sample file or steps that reproduce it, if you can.
- What an attacker could gain, as far as you can tell.

## What to expect

This is a small project run by volunteers. We aim to acknowledge a report within a few days and to tell you what we plan to do. We cannot promise a fix date. We will credit you in the advisory and the changelog if you want that.

Please give us reasonable time to fix a problem before you tell anyone else.

## What counts

Things we especially want to hear about:
- A way for a document (Markdown or HTML) to reach the host bridge, run code outside its page, read local files it should not, or load content from the network when remote content is off.
- A way for a file to make Folio write to, overwrite or delete a file without an explicit save.
- A way for another local user or process to use Folio's named pipe or the MCP server to act as you.
- A crash or hang that can be triggered by a crafted file.
- Problems in the installer or update check.

Folio is designed so that Markdown output is sanitized, HTML documents run in an isolated WebView2 with no connection to Folio, and the bridge accepts messages only from Folio's own pages. A hole in any of these is a security bug. See [docs/ARCHITECTURE.md](docs/ARCHITECTURE.md) and the decision records in [docs/decisions/](docs/decisions/).

## Known and out of scope

- **Releases are not code-signed yet.** Windows SmartScreen warns when you run the installer. This is known and described in the README.
- HTML documents run their own scripts by default, inside the isolated view. That is intended. Turn scripts off in Settings if you open untrusted HTML.
- Social engineering, physical access to your PC, and problems in Windows, WebView2 or .NET themselves. Report those to their vendors.
