# Repository architecture

| Area | Entry point or implementation |
| --- | --- |
| Current desktop edition | `Source/PS3QuickDiscDecryptor (Cross-Platform).sln` and the C# project of the same name |
| Avalonia UI | `MainWindow.axaml`, `MainWindow.axaml.cs`, `App.axaml`, `DesktopPalette.axaml` and `ButtonIcons.axaml` |
| Desktop services | `Program.cs`, `Settings.cs`, `NativeProcess.cs`, `BatchOutput.cs` and `PlatformServices.cs` |
| Shared decryption | `Source/PS3QuickDiscDecryptor.Core` with `DecryptionBatch`, `DecryptionFiles`, `DecryptorProcess` and `KeyUsage` |
| Verification | `Source/PS3QuickDiscDecryptor.Tests`, included in the Cross-Platform solution |
| Legacy WinForms | `Source/PS3QuickDiscDecryptor (Windows).sln` and the VB.NET project of the same name |
| Release packaging | `Source/Publish-Avalonia.ps1` |

- The 2.0 desktop edition targets `net8.0` and uses Avalonia 11.3.23 with Fluent. Windows and Linux RID builds use Win32 or X11 respectively. Without a Windows or Linux RID, the project uses `Avalonia.Desktop`. The current publish script targets Windows and Linux.
- Portable VB.NET Core targets `net8.0` and uses `DiscUtils.Iso9660` 0.16.13 and `System.IO.Hashing` 8.0.0. Keep it independent of either UI. The test project uses xUnit v3 3.2.2, Visual Studio runner 3.1.5 and Microsoft.NET.Test.Sdk 17.14.1.
- WinForms remains at 1.3.3 on `net8.0-windows7.0`. Use `Form1.vb`, `ProgramSettings.vb` and the form designer only for work on that edition. Avalonia links to the legacy project directory for icons, default folder placeholders and the Windows PS3Dec companion. Preserve those paths when reorganizing either project.
- Treat project files as authoritative for targets, packages and assembly metadata. Preserve each file's encoding, BOM and line endings. Follow the relevant C#, AXAML or VB.NET conventions without restyling unrelated files.
