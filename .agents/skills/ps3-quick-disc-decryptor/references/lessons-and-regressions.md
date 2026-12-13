# Regressions to preserve

- The original ZIP scratch path depended on the archive entry name and was flagged by Sonar. Current extraction uses a fixed scratch name, preserves the logical leaf separately and independently validates the publication path. Preserve the actual filename-to-filesystem boundary and verify analyzer results separately.
- A valid result may already occupy the destination when decryption starts or while staging is in progress. Preserve that file in both cases. Avoid interpreting process exit alone as successful publication.
- Report partial key matches before the first tool invocation. Keep them out of the final warning list. The final dialog needs one block per failure and selectable text. Include multiple errors and a report longer than the old 4096-character cap in UI checks when relevant.
- Turning Compact mode on and off must restore the actual prior normal height and prevent vertical expansion while compact. Cover both the default size and a manually resized window. Switching modes during a batch must preserve PS3Dec output and keep personalization available.
- WinForms once hung on large stderr and when a native console window was unavailable. Avalonia has a separate direct process path with concurrent output capture. Apply WinForms console-host checks only to the legacy edition.

## Audit boundaries

- Core checks the staged file for nonzero length and checks directory metadata for links. Input cleanup compares the current file's length and timestamps with the discovery snapshot. These are safeguards, not proof of byte-for-byte result integrity or durable file identity. Review time-of-check/time-of-use windows when changing these paths.
- Free-space checks are estimates at a point in time. Keep low-space, concurrent writers, partial results and reporting failures in scope when modifying staging or cleanup behavior.
- Distinguish tool exit, immediate cancellation, publication and ordinary Abort. Verify failures before publication and exceptions after publication separately. Do not claim identical host behavior from a cross-build.
