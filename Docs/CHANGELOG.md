# PS3 Quick Disc Decryptor Change Log 📋

## v2.0 *(current)* 🆕

- The new Avalonia edition runs on Windows and Linux. Windows and Linux release packages include PS3Dec r5.
- The redesigned main window puts folder selection, cleanup options, and logging controls directly on screen. It also adds a Dark theme.
- Drop a folder directly onto **Encrypted PS3 disc images**, **Decryption keys**, or **Output directory**.
- A disc that fails, including one whose output file already exists, no longer stops the rest of the batch. At the end, one report lists the failed discs and their reasons. You can select and copy the error details.

> [!NOTE]
> 
> The Windows Forms edition remains available as legacy version 1.3.3, with no further maintenance updates.

## v1.3.3 🔄
#### 🌟 Improvements:
 -  Added a VB.NET xUnit v3 regression test project covering malformed inputs, disk space, output collisions, key reuse and process failures.
#### 🛠️ Fixes:
 -  ZIP extraction now checks uncompressed size and CRC, rejects invalid file names and isolates each disc and key in its own temporary directory.
 -  Temporary ZIP payloads use a fixed file name. The final ISO name is validated and confined to the configured output directory.
 -  Output space is checked on the destination volume. Decrypted images are published only after PS3Dec succeeds and never overwrite existing files.
 -  Encrypted inputs are deleted only after a result is published. Shared keys are retained until every disc that needs them succeeds.
 -  Fixed a compact-mode deadlock on large PS3Dec error output and a regular-mode hang when the console window is unavailable.
 -  Failed discs are reported in the batch result. Closing during decryption waits for the worker to clean up temporary files.
 -  Status updates are dispatched on the UI thread, and the file-size formatter uses the actual native buffer capacity.

## v1.3.2 🔄
#### 🛠️ Fixes:
 -  Widow size and location were not restored when the program is minimized and gets closed.

## v1.3.1 🔄
#### 🛠️ Fixes:
 -  A mistake in PS3 ISO validation (removed volume name check).

## v1.3 🔄
#### 🚀 New Features:
 -  Added support for zip archives (for both PS3 disc images and decryption key files).
#### 🌟 Improvements:
 -  Additional PS3Dec process error information when compact mode is enabled.
 -  Implemented checks for the required disk space needed for unzipping and decrypting

## v1.2 🔄
#### 🌟 Improvements:
 -  Added basic PS3 disc image file (*.iso) validation.
 -  Added progress on Windows task bar.
#### 🛠️ Fixes:
 -  The status label disappear when the text exceeds the control bounds.

## v1.1 🔄
#### 🚀 New Features:
 -  Added new program settings:
   -  Delete decryption keys after use
   -  Compact Mode
   -  Remember size and position
   -  Remember current settings
   -  Restore default settings

 -  Added basic logging features, configurable through these new program settings:
   -  Log file
   -  Enabled
   -  Append mode

#### 🌟 Improvements:
 -  Program settings had been categorized.
 -  The program window is now resizable.
 -  Changed UI font size to 11pt (previously to this change: 12pt).
 -  Improved decryption key validation.
 -  Improved names and descriptions for program settings.
 -  Added some XML documentation in source-code.

## v1.0 🔄
Initial Release.
