# PS3 Quick Disc Decryptor on Windows and Linux

PS3QDD 2.0 uses Avalonia and .NET 8. The desktop interface uses C# and AXAML. The shared decryption library and test project use VB.NET. WinForms is the legacy Windows edition.

## Open in Visual Studio

1. Install the **.NET 8 SDK**. The **.NET desktop development** workload provides the Visual Studio desktop tooling. Run `dotnet --list-sdks` to check your SDK installation.
2. Open `Source/PS3QuickDiscDecryptor (Cross-Platform).sln` and use **Build → Build Solution**. NuGet restores Avalonia. Keep the projects together under `Source` because the Avalonia project links to icons and Windows packaging files in the legacy project directory.
3. Set **PS3QuickDiscDecryptor (Cross-Platform)** as the startup project and press **F5**. The Windows backend requires the [Visual C++ 2010 SP1 Redistributable (x86)](https://learn.microsoft.com/en-us/cpp/windows/latest-supported-vc-redist?view=msvc-170#visual-studio-2010-vc-100-sp1-no-longer-supported).

Building, running and testing use the normal .NET tooling. The Visual Studio Installer Linux workload is unnecessary.

### Preview the interface

Install [Avalonia for Visual Studio](https://marketplace.visualstudio.com/items?itemName=AvaloniaTeam.AvaloniaVS) through **Extensions → Manage Extensions** and restart Visual Studio. Build the solution, open `MainWindow.axaml` in the Cross-Platform project and enable the preview pane if it is hidden. Edit the AXAML to update the live preview. Use **F5** to exercise controls, dialogs and file pickers.

The extension is optional. Its trial or licensing prompt concerns the IDE tooling. The application uses the [open-source Avalonia framework](https://github.com/AvaloniaUI/Avalonia).

See [Avalonia's live preview instructions](https://docs.avaloniaui.net/docs/app-development/xaml-preview-and-design-settings).

| File | Purpose |
| --- | --- |
| `MainWindow.axaml` | Controls and layout |
| `MainWindow.axaml.cs` | Window behavior, event handlers and dialogs |
| `App.axaml`, `DesktopPalette.axaml` | Application styles and theme colors |
| `DecryptionBatch.vb` in Core | Batch planning, output publication and optional input cleanup |

## Run the tests

In Visual Studio, open **Test → Test Explorer** and select **Run All**. From the repository root on Windows or Linux, run:

```text
dotnet test "Source/PS3QuickDiscDecryptor (Cross-Platform).sln" -c Release
```

The test suite uses disposable fixtures. Check the preview and native desktop behavior separately on the target operating system.

## Run from source on Linux

Install the **.NET 8 SDK** and open a terminal in an X11 desktop session or a Wayland session with XWayland. From the repository root, run:

```bash
dotnet run --project "Source/PS3QuickDiscDecryptor (Cross-Platform)" -c Release
```

To exercise decryption from a source build, use a PS3Dec companion from a Linux release package or build one using the maintainer steps below. The published app already includes it.

## Publish release files

`Source/Publish-Avalonia.ps1` prepares files for distribution. Run it from the repository root in PowerShell:

```powershell
.\Source\Publish-Avalonia.ps1 -Runtime win-x64
.\Source\Publish-Avalonia.ps1 -All
```

The default target is `win-x64`. **-All** targets `win-x64`, `win-x86`, `win-arm64`, `linux-x64` and `linux-arm64`. Every run writes to a new directory under `Source/publish`. Add **-SingleFile** to bundle application dependencies into the executable. Keep PS3Dec and the other companion files and folders from the publish directory with it. Add **-NoPause** for automation.

### Linux release packages

Run the **Package Linux** workflow from GitHub Actions to build the x64 and Arm64 archives. Each job builds PS3Dec from pinned source and bundles it as `ps3dec` next to `PS3QuickDiscDecryptor`. Download the `.tar.gz` files from the workflow artifacts and use them as assets for the same release. The tar archives preserve executable permissions.

To publish locally on a matching Linux host with Git, CMake, GCC and PowerShell installed, run:

```powershell
./Source/Publish-Avalonia.ps1 -Runtime linux-x64 -NoPause
```

For cross-publishing or using **-All** from Windows, supply **-LinuxBackendDirectory** with `linux-x64` and `linux-arm64` subdirectories prepared by `Source/Build-Linux-PS3Dec.sh`. On each matching Linux host, run the script with the RID and its output directory:

```bash
bash Source/Build-Linux-PS3Dec.sh linux-x64 ./backends/linux-x64
```

Use the GitHub workflow for release archives prepared on Linux. If you archive a cross-published folder elsewhere, preserve execute permissions on both `PS3QuickDiscDecryptor` and `ps3dec`.

End users extract the archive and launch `PS3QuickDiscDecryptor`. The app uses the PS3Dec executable in the same folder automatically. Install the matching .NET 8 Runtime if needed. The **PS3Dec executable** field is available for users who choose to override the bundled tool.

## Settings and logs

- Relative paths resolve from the application folder. The default log is `PS3 Quick Disc Decryptor.log` in that folder, which must be writable to record a log.
- Use **Save current settings** to keep preferences between launches. Enable **Restore size and position** as well if you want to restore the window geometry. **Restore default settings** resets the options.
- **Compact mode** keeps capturing PS3Dec output while the console is hidden. The personalization controls remain available during a batch.
- **Abort** finishes the current disc. Closing the window during a batch asks for confirmation before stopping the tool and waiting for cleanup.
