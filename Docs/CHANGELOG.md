# PS3 Quick Disc Decryptor Change Log 📋

## v2.0 *(current)* 🆕

### Desktop app

- The new Avalonia edition runs on Windows and Linux. Windows packages include PS3Dec r5. On Linux, select a compatible native PS3Dec executable. The Windows Forms edition remains available as legacy version 1.3.3.
- Choose a Light or Dark theme and save your preferences. Enable **Restore size and position** with **Save current settings** to restore the window on the next launch.
- Switch to Compact mode at any time, including during decryption. It hides the console and limits the window height. Switching back restores the previous height and displays the PS3Dec output captured in the meantime.
- Type paths, browse for them, or drop one folder onto any of the three directory fields. Paths under the application folder display relative to it.

### Batch feedback

- If some images have no matching key, the app tells you before processing begins. After you acknowledge the warning, it processes the matched images.
- The live console separates discs with blank lines. The final report puts each error in a separate block with the reason and relevant paths. Select and copy the details directly from the dialog.

## v1.3.3 🔄
#### 🌟 Improvements:
    • Added a VB.NET xUnit v3 regression test project covering malformed inputs, disk space, output collisions, key reuse and process failures.
#### 🛠️ Fixes:
    • ZIP extraction now checks uncompressed size and CRC, rejects invalid file names and isolates each disc and key in its own temporary directory.
    • Temporary ZIP payloads use a fixed file name. The final ISO name is validated and confined to the configured output directory.
    • Output space is checked on the destination volume. Decrypted images are published only after PS3Dec succeeds and never overwrite existing files.
    • Encrypted inputs are deleted only after a result is published. Shared keys are retained until every disc that needs them succeeds.
    • Fixed a compact-mode deadlock on large PS3Dec error output and a regular-mode hang when the console window is unavailable.
    • Failed discs are reported in the batch result. Closing during decryption waits for the worker to clean up temporary files.
    • Status updates are dispatched on the UI thread, and the file-size formatter uses the actual native buffer capacity.

## v1.3.2 🔄
#### 🛠️ Fixes:
    • Widow size and location were not restored when the program is minimized and gets closed.

## v1.3.1 🔄
#### 🛠️ Fixes:
    • A mistake in PS3 ISO validation (removed volume name check).

## v1.3 🔄
#### 🚀 New Features:
    • Added support for zip archives (for both PS3 disc images and decryption key files).
#### 🌟 Improvements:
    • Additional PS3Dec process error information when compact mode is enabled.
    • Implemented checks for the required disk space needed for unzipping and decrypting

## v1.2 🔄
#### 🌟 Improvements:
    • Added basic PS3 disc image file (*.iso) validation.
    • Added progress on Windows task bar.
#### 🛠️ Fixes:
    • The status label disappear when the text exceeds the control bounds.

## v1.1 🔄
#### 🚀 New Features:
    • Added new program settings:
      • Delete decryption keys after use
      • Compact Mode
      • Remember size and position
      • Remember current settings
      • Restore default settings

    • Added basic logging features, configurable through these new program settings:
      • Log file
      • Enabled
      • Append mode

#### 🌟 Improvements:
    • Program settings had been categorized.
    • The program window is now resizable.
    • Changed UI font size to 11pt (previously to this change: 12pt).
    • Improved decryption key validation.
    • Improved names and descriptions for program settings.
    • Added some XML documentation in source-code.

## v1.0 🔄
Initial Release.
