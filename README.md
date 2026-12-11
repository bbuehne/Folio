# Folio

![Folio](assets/brand/readme-banner.png)

Folio is a fast, Windows-native viewer and editor for Markdown, HTML and LaTeX (plus plain text and common code/data files), built with .NET 10, WPF and WebView2. It offers a raw text view and a high-fidelity rendered view, and it is designed to be a live window onto files that AI agents are writing: it notices background changes immediately and lets you reload safely. See [SPEC.md](SPEC.md) for the product specification and [docs/](docs/) for architecture and plans. The full README will be written in milestone M8.

To let Claude Code (or another MCP client) open files in Folio and read their render errors, see [docs/MCP.md](docs/MCP.md): `claude mcp add folio -- folio mcp`.
