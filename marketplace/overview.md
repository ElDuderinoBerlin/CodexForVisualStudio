# Codex Workbench for Visual Studio

Use the local Codex CLI from Visual Studio 2022 and 2026. Codex Workbench brings docked chat, solution context, agents, approvals, and image and text attachments into the IDE.

- Review changes in a native inline diff with red deleted lines, green added lines, and Keep, Undo, and Redo controls for files and individual change blocks.
- Review shell changes made during a Codex turn in a Git worktree, including after stopping a turn.
- Preview a local text file and add its contents or a selection to the chat draft.
- Run Git snapshots and supervise the local Codex App Server through the bundled self-contained .NET 11 worker.

The extension uses the current Windows user's Codex sign-in or provider configuration. Install the Codex CLI locally and make Git available for shell diffs.

## Screenshots

### Codex chat

![Docked Codex chat with a completed edit and the follow-up composer](https://raw.githubusercontent.com/ElDuderinoBerlin/CodexWorkbench/cd61581c3531274fa9616801c0a13bfae50dc9ee/images/codex.chat.png)

### Visual Studio commands

![Visual Studio View menu with New Codex Agent and other Codex Workbench commands](https://raw.githubusercontent.com/ElDuderinoBerlin/CodexWorkbench/cd61581c3531274fa9616801c0a13bfae50dc9ee/images/codex.menu.png)

### Model and reasoning selection

![Codex model picker with reasoning effort and speed options](https://raw.githubusercontent.com/ElDuderinoBerlin/CodexWorkbench/cd61581c3531274fa9616801c0a13bfae50dc9ee/images/codex.models.png)

### Settings

![Codex settings for language, code review, the composer, and diagnostic logging](https://raw.githubusercontent.com/ElDuderinoBerlin/CodexWorkbench/cd61581c3531274fa9616801c0a13bfae50dc9ee/images/codex.settings.png)

**Fork maintainer:** [Martin Martinsson](https://github.com/ElDuderinoBerlin)

**Original author:** [Rodrigo Jager](https://rodrigojager.com/) · [Original project](https://github.com/rodrigojager/codex-visual-studio-extension)

[Fork source and setup](https://github.com/ElDuderinoBerlin/CodexWorkbench) · [Releases](https://github.com/ElDuderinoBerlin/CodexWorkbench/releases)
