# Tests and verification

Run the current solution commands from the repository root with a .NET 8 SDK:

```text
dotnet build "Source/PS3QuickDiscDecryptor (Cross-Platform).sln" -c Release
dotnet test "Source/PS3QuickDiscDecryptor (Cross-Platform).sln" -c Release --no-build
```

- The portable VB.NET xUnit v3 project exercises the actual Core. Prefer independent fixtures and tests that expose the specific regression. Use disposable files, synthetic ISOs and archives, inert keys, injected storage queries and harmless child processes. Inspect actual test totals, failures and skips.
- Test preflight ordering, ambiguous and missing matches, failure without publication, retained shared keys, no-overwrite publication, Abort between discs and immediate cancellation separately. Verify filesystem effects and cleanup ownership, including existing sentinel files.
- For archive changes, cover zero and multiple payloads, uncompressed length and CRC failures, exact and insufficient free space, and valid nested metadata with a fixed scratch leaf. Test final-leaf validation and canonical direct-child containment independently, including mixed separators, Windows device names, trailing dots/spaces, existing outputs and similarly prefixed sibling folders. Keep all test paths within disposable roots.
- For Avalonia changes, verify both themes, resizing, Compact mode transitions and console capture during a batch. Check folder drops and enabled/disabled states, keyboard navigation, selectable diagnostics and copy behavior. Use a graphical session on the target OS for native pickers, drag and drop, theme changes and taskbar behavior. A build verifies compilation, and a headless check verifies only the interactions it exercises.
- For explicit legacy work, build `Source/PS3QuickDiscDecryptor (Windows).sln` with Windows targeting and verify native HWND behavior on Windows. The portable suite does not verify that integration.
- For publishing changes, inspect the files for the exact target RID and distinguish framework-dependent folder output from single-file output. Record scope and limitations. For static-only requests, follow the requested scope and report inspection results.
