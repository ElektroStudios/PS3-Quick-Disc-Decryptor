---
name: ps3-quick-disc-decryptor
description: Maintain PS3 Quick Disc Decryptor on Windows and Linux. Use for the Avalonia C#/AXAML desktop app, shared VB.NET decryption code, filesystem and process changes, xUnit v3 verification, documentation, release packaging, and explicitly requested legacy WinForms maintenance.
---
# PS3 Quick Disc Decryptor engineering protocol

Use this skill for every repository task. Start desktop work with the Cross-Platform solution and treat WinForms as legacy. Read the first three references for every task and the remaining references that apply to the change. Verify current behavior against the source before applying guidance from an earlier release.

## References
- [references/coding-standards.md](references/coding-standards.md) — Complete standing engineering conventions; apply actual target restrictions.
- [references/repository-and-standards.md](references/repository-and-standards.md) — Current architecture, packages, version and encoding.
- [references/safe-data-boundaries.md](references/safe-data-boundaries.md) — Mandatory data integrity and authorization constraints.
- [references/archive-and-file-integrity.md](references/archive-and-file-integrity.md) — ZIP validation, filesystem boundaries and staged publication.
- [references/batch-and-process-lifecycle.md](references/batch-and-process-lifecycle.md) — Batch planning, ownership, cancellation and subprocess diagnostics.
- [references/ui-settings-and-interop.md](references/ui-settings-and-interop.md) — Avalonia layout, settings, console, dialogs and platform services.
- [references/testing-and-verification.md](references/testing-and-verification.md) — Regression fixtures and actual verification procedure.
- [references/lessons-and-regressions.md](references/lessons-and-regressions.md) — Confirmed history and unresolved static candidates.
- [references/delivery-and-release.md](references/delivery-and-release.md) — Version, CI and delivery constraints.

## Mandatory archive-security invariant
Archive entry names are untrusted metadata, not temporary filesystem destinations. Preserve the fixed temporary filename: use application-controlled names in unique operation-owned directories, retain original naming metadata separately, and independently validate the final output path as a direct child of the configured output directory. Read [references/archive-and-file-integrity.md](references/archive-and-file-integrity.md), [references/testing-and-verification.md](references/testing-and-verification.md) and [references/lessons-and-regressions.md](references/lessons-and-regressions.md) before any archive, naming or output-path change. Verify the current implementation at each file creation, publication and cleanup boundary.

## Workflow
1. Inspect current source, project files, callers, Git status and relevant history. Use the actual project paths from the current source tree.
2. Define scope, invariants, failure conditions and required authorization before edits. Keep public behavior and standalone Core separation unless the task explicitly changes them.
3. For each changed path, trace failure, cancellation, publication, cleanup, process and UI ownership. Prefer focused changes; never operate on real user collections during development.
4. Add independent regression tests for the actual fault, including negative and boundary cases. Do not reimplement the production algorithm as the oracle or weaken a test to hide a defect.
5. Run authorized checks using the actual project and target. Report exact commands, outcomes, skipped tests and Windows-only limitations; no claim of execution for static analysis.
6. Deliver requested changed-only files with exact relative paths, preserve unrelated work and keep both technical skill copies synchronized.
