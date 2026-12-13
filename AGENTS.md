# PS3 Quick Disc Decryptor

## Mandatory project skill
Use `ps3-quick-disc-decryptor` for all work on this repository: implementation, review, bug fixes, tests, refactoring, UI, documentation, build and release preparation.
Select exactly one local copy, using native discovery when available:
- OpenAI Codex and compatible agents: `.agents/skills/ps3-quick-disc-decryptor/SKILL.md`.
- Claude Code: `.claude/skills/ps3-quick-disc-decryptor/SKILL.md`.
- Other agents: use their supported discovery mechanism or the `.agents/skills/` copy.
If the preferred copy is unavailable, use the identical alternative. Never load both copies. Resolve references relative to the selected skill. Report missing instructions instead of inventing compliance.

## Non-negotiable requirements
- Read the complete coding standards, repository reference, safety boundary and relevant task references before changing code. Explicit current user instructions and verified project contracts take precedence over general defaults.
- Use the .NET 8 Avalonia/C# and AXAML edition for current desktop work. Keep the portable VB.NET Core and xUnit v3 tests shared, and limit WinForms changes to explicit legacy maintenance. Preserve frameworks and package versions during unrelated work.
- Preserve original inputs and existing results on failures. No overwrite; stage results privately, validate, publish before any authorized cleanup. Never use real collections or key material as test fixtures. Work only with authorized data; do not extend functionality to obtain protected content, acquire keys or bypass access controls.
- Treat ZIP entry names as untrusted metadata. Use application-controlled fixed temporary filenames in unique private directories, validate final output names independently and require direct-child containment and no overwrite. Read the archive security and regression references; do not restore the historical entry-name-to-write-path flow or suppress its Sonar finding as a substitute for remediation.
- Keep ordinary Abort distinct from closing while active. Own and clean up only processes and temporary directories belonging to the current operation. Preserve UI thread affinity and native handle ownership.
- Prefer regression tests that expose actual defects, not tests of framework APIs alone. Respect static-only requests; when build/test is required, report real results and blockers, distinguishing portable Core checks from Windows integration.
- Preserve unrelated work. Do not commit, push, publish, release or change version without explicit authorization. Technical skill copies must stay byte-identical. Private NOTES.md is not a technical instruction and must never be staged or included in public delivery. Do not alter .gitignore for it.
