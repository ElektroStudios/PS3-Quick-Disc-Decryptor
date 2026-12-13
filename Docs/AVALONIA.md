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

To decrypt a batch, set **PS3Dec executable** to a native PS3Dec r5-compatible binary. Follow the [upstream compilation instructions](https://github.com/al3xtjames/PS3Dec#compilation) if you need to build it. If needed, grant execute permission with `chmod +x /path/to/PS3Dec`.

## Publish release files

`Source/Publish-Avalonia.ps1` prepares files for distribution. Run it from the repository root in PowerShell:

```powershell
.\Source\Publish-Avalonia.ps1 -Runtime win-x64
.\Source\Publish-Avalonia.ps1 -All
```

The default target is `win-x64`. **-All** produces separate packages for `win-x64`, `win-x86`, `win-arm64`, `linux-x64` and `linux-arm64`. Every run writes to a new directory under `Source/publish`. Add **-SingleFile** to bundle application dependencies into the executable. Keep companion files and folders from the publish directory with it. Add **-NoPause** for automation.

For a Linux x64 folder publication without PowerShell, run:

```bash
dotnet publish "Source/PS3QuickDiscDecryptor (Cross-Platform)" -c Release -r linux-x64 --self-contained false -o publish/linux-x64
```

Ship the contents of the selected publish directory together. These packages require the matching .NET 8 Runtime. Windows includes the existing PS3Dec companion. Linux users configure their native PS3Dec executable separately.

## Settings and logs

- Relative paths resolve from the application folder. The default log is `PS3 Quick Disc Decryptor.log` in that folder, which must be writable to record a log.
- Use **Save current settings** to keep preferences between launches. Enable **Restore size and position** as well if you want to restore the window geometry. **Restore default settings** resets the options.
- **Compact mode** keeps capturing PS3Dec output while the console is hidden. The personalization controls remain available during a batch.
- **Abort** finishes the current disc. Closing the window during a batch asks for confirmation before stopping the tool and waiting for cleanup.
