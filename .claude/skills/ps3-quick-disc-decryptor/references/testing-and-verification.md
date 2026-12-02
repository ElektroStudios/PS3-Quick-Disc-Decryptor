# Regression tests and verification

At the inspected pre-follow-up revision, tests are xUnit v3 3.2.2 on net8.0, referencing the actual Core project. `DecryptionFileTests.vb`: 10 Fact, 6 Theory with 24 InlineData; `DecryptorProcessTests.vb`: 4 Fact. Total 38 estimated cases, matching the historical report. These counts are not fresh test execution.

The owner's historical request is explicit: prioritize tests that proactively discover bugs over happy-path-only suites. Compile and execute when asked, correct real defects, and report exact corrections/reasons. Do not test your own copied implementation or assert a constant against itself. A positive control is useful where it proves a negative test is discriminating.

Existing coverage includes malformed companion-file contents, whitespace/BOM compatibility with inert fixtures, root-only ISO structure, truncated ISO releasing streams, archive entry count, invalid names, length/CRC corruption, flattened paths, exact space boundary, no overwrite, missing/empty staged output, shared-input retention, large stderr capture, console polling after fast exit/timeout, and structured argument preservation. No real external tool or user data is required.

- Use unique temp roots and deterministic cleanup. Build synthetic archives and small inert filesystem images, never include genuine media or keys. Keep expected CRC/length and corruption fixtures independent. Verify no preexisting file was modified, not merely an exception type.
- Use harmless platform-specific child processes (existing Windows PowerShell or Unix shell fixtures); bound waits and terminate only the child owned by the test. Verify exit codes and retained output, including large stderr. Respect runner cancellation and await behavior. Do not run arbitrary shell text derived from user input.
- Add tests for source/destination identity collisions, failure after publish, cancellation races, duplicate success accounting, partial archive cleanup, disk-space change and logging failures as relevant. Current Core tests do not exercise Form1 orchestration, native APIs, settings, actual external process integration or real Windows console embedding.
## Dedicated archive path-security regressions
- Exercise production extraction and final naming with synthetic ZIP fixtures inside disposable roots, including nested and mixed separators, parent-directory components, absolute/drive-relative/UNC names, reserved Windows devices, alternate data streams, trailing dots/spaces, and malformed names. Assert the intended acceptance or rejection at each boundary; harmless nested names may be flattened as metadata without controlling the temporary destination. Do not prescribe rejection of all nested entries as a compatibility change.
- For valid inputs with distinct archive names, verify that the temporary leaf is the same application-controlled filename for the same input role, within different owned directories. Verify that final names retain the intended original logical names, not the scratch leaf. Test the final output path independently, including similarly prefixed sibling directories, existing destination files, invalid leaf names and case/separator variants.
- Verify filesystem effects, not only exceptions or string predicates: use inert sentinel files inside and outside the intended destination (all within a disposable test root), check that no unexpected file is created or modified, that no existing output is overwritten, that partial files cannot be published, and that cleanup never touches unrelated paths. On Windows include controlled reparse-point/identity-change tests when supported; disclose skipped native scenarios.
- Preserve the original length/CRC/space tests and independent expectations. Ensure at least one valid fixture succeeds so blanket rejection cannot satisfy the regression suite. Exercise the actual write/publish code, not a copy of the sanitizer. Where a mutation check is useful, reintroduce only the historical dependency on archive metadata in a disposable copy using harmless fixtures and verify the corresponding fixed-name regression fails.
- The subsequent conversation reports 41 passing cases and a clean Release build after the fixed-name change. These are historical claims, not newly executed tests; inspect actual current test files and TRX before giving updated counts or coverage. SonarCloud remediation must be verified separately against the resulting analysis for the relevant revision; do not suppress the issue or claim that 41 passing tests prove its closure.

- For static-only requests, do not restore/build/run; report what was inspected. Otherwise use actual project files; on an appropriate .NET 8 SDK environment (PowerShell commands from repository root):

```powershell
$tests = 'Source/PS3QuickDiscDecryptor.Tests/PS3QuickDiscDecryptor.Tests.vbproj'
dotnet restore $tests
if ($LASTEXITCODE -ne 0) { throw 'Test restore failed.' }
dotnet build $tests -c Release --no-restore
if ($LASTEXITCODE -ne 0) { throw 'Test build failed.' }
dotnet test $tests -c Release --no-build --logger 'trx;LogFileName=core-tests.trx'
if ($LASTEXITCODE -ne 0) { throw 'Test execution failed.' }
```

Windows full solution check, only when authorized and environment has the required Windows targeting/tooling:

```powershell
$solution = 'Source/PS3 Quick Disc Decryptor.sln'
dotnet restore $solution
if ($LASTEXITCODE -ne 0) { throw 'Solution restore failed.' }
dotnet build $solution -c Release --no-restore
if ($LASTEXITCODE -ne 0) { throw 'Solution build failed.' }
dotnet test $tests -c Release --no-build --logger 'trx;LogFileName=windows-core-tests.trx'
if ($LASTEXITCODE -ne 0) { throw 'Test execution failed.' }
```

- Inspect TRX totals, actual failures/skips, warnings and environment. Portable Core success is not a Windows UI test. A cross-targeted GUI compile is not execution or a real publish check. For GUI changes verify designer, regular/compact transitions, controls, cancellation, minimized settings and native resources in a disposable Windows environment with inert substitutes. Never start the normal application against real collections as a smoke test.
- Historical conversation reports 38 passing cases, zero build warnings/errors, and three detected mutations on Linux .NET 8; it explicitly excludes Windows UI and real external process integration. Those claims were not reproduced in this skill creation. Repeat mutation checks in a disposable copy if needed, restore originals and report only actual outcomes.
