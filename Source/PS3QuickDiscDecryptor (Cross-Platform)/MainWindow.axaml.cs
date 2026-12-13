using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text.Json;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using Avalonia.Styling;
using PS3QuickDiscDecryptor.Core;

namespace PS3QuickDiscDecryptor.Desktop;

/// <summary>Presents decryption options, runs batches and reports their progress.</summary>
public sealed partial class MainWindow : Window
{
    /// <summary>Schedules periodic updates of the captured output in the UI.</summary>
    private readonly DispatcherTimer outputTimer = new() { Interval = TimeSpan.FromMilliseconds(150) };
    /// <summary>Stores captured output for the active batch.</summary>
    private BatchOutput batchOutput = new();
    /// <summary>Signals that the current disc should finish before the batch stops.</summary>
    private CancellationTokenSource? abort;
    /// <summary>Signals that the active process should be interrupted before closing.</summary>
    private CancellationTokenSource? stop;
    /// <summary>Stores the last usable window position and size.</summary>
    private WindowGeometry? lastGeometry;
    /// <summary>Indicates that the controls have been populated and can handle changes.</summary>
    private bool initialized;
    /// <summary>Indicates whether native taskbar progress can still be updated.</summary>
    private bool taskbarAvailable = true;
    /// <summary>Prevents a second closing prompt while one is already open.</summary>
    private bool closePromptOpen;
    /// <summary>Tracks the pending decision to stop a batch and close the window.</summary>
    private Task<bool>? stopConfirmation;
    /// <summary>Indicates that the window should close as soon as the active batch stops.</summary>
    private bool closing;
    /// <summary>Allows the final close request to proceed without another prompt.</summary>
    private bool closeApproved;
    /// <summary>Indicates that a log has already been opened during this application session.</summary>
    private bool wroteLog;
    /// <summary>Indicates that the console is hidden and the window height is constrained.</summary>
    private bool isCompact;
    /// <summary>Stores the client height to restore after leaving compact mode.</summary>
    private double normalHeight;
    /// <summary>Stores the minimum width declared in the window layout.</summary>
    private readonly double minimumWindowWidth;
    /// <summary>Coalesces height updates scheduled by layout changes.</summary>
    private bool heightUpdatePending;
    /// <summary>Stores the window state to restore after leaving compact mode.</summary>
    private WindowState stateBeforeCompact = WindowState.Normal;

    /// <summary>Initializes the window, loads settings and subscribes to window events.</summary>
    public MainWindow()
    {
        InitializeComponent();
        normalHeight = Height;
        minimumWindowWidth = MinWidth;
        if (Design.IsDesignMode)
        {
            ApplySettings(new Settings());
            ConsoleOutput.Text = "PS3Dec output will appear here during decryption.";
            return;
        }

        Version version = typeof(MainWindow).Assembly.GetName().Version!;
        Title = $"PS3 Quick Disc Decryptor (PS3QDD) v{version.ToString(version.Build == 0 ? 2 : 3)} ({IntPtr.Size * 8}-bit)";
        Settings settings = new();
        string? loadError = null;
        try
        {
            settings = Settings.Load();
            ApplySettings(settings);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or ArgumentException)
        {
            settings = new Settings();
            ApplySettings(settings);
            loadError = ex.Message;
        }

        PlatformServices.TrackTitleBarTheme(this);
        outputTimer.Tick += (_, _) => RenderOutput();
        Opened += async (_, _) =>
        {
            RestoreWindowGeometry(settings);
            if (loadError is not null)
                await ShowMessage("Settings", $"Could not load settings. {loadError}");
        };
        Closing += OnClosing;
        EnableFolderDrop(ImagesPath);
        EnableFolderDrop(KeysPath);
        EnableFolderDrop(OutputPath);
        PositionChanged += (_, _) => CaptureGeometry();
        Resized += (_, _) => CaptureGeometry();
        SettingsPanel.SizeChanged += (_, _) => QueueHeightUpdate();
        Footer.SizeChanged += (_, _) => QueueHeightUpdate();
    }

    /// <summary>Restores saved geometry when the window opens on an available screen.</summary>
    /// <param name="settings">The options loaded for this session.</param>
    private void RestoreWindowGeometry(Settings settings)
    {
        if (settings.RememberGeometry && settings.Geometry is { } geometry)
        {
            PixelPoint position = new(geometry.X, geometry.Y);
            if (double.IsFinite(geometry.Width) && geometry.Width >= minimumWindowWidth &&
                Screens.All.Any(screen => screen.WorkingArea.Contains(position)))
            {
                Width = Math.Max(geometry.Width, MinWidth);
                Position = position;

                // Older settings saved only the compact height. Use the normal default for those sessions.
                double? savedNormalHeight = isCompact ? geometry.NormalHeight : geometry.Height;
                if (savedNormalHeight is double height && double.IsFinite(height) && height > 0)
                    normalHeight = height;
            }
        }

        UpdateHeightLimits();
        if (!isCompact)
            Height = Math.Max(normalHeight, MinHeight);
        CaptureGeometry();
    }

    /// <summary>Populates the controls and applies the saved theme and layout.</summary>
    /// <param name="settings">The options to display.</param>
    private void ApplySettings(Settings settings)
    {
        ImagesPath.Text = Settings.DisplayPath(settings.Images);
        KeysPath.Text = Settings.DisplayPath(settings.Keys);
        OutputPath.Text = Settings.DisplayPath(settings.Output);
        ExecutablePath.Text = Settings.DisplayPath(settings.Executable);
        DeleteImages.IsChecked = settings.DeleteImages;
        DeleteKeys.IsChecked = settings.DeleteKeys;
        RememberGeometry.IsChecked = settings.RememberGeometry;
        RememberSettings.IsChecked = settings.Remember;
        LogPath.Text = Settings.LogPath;
        ThemeChoice.SelectedIndex = settings.DarkTheme ? 1 : 0;
        ApplyTheme(settings.DarkTheme);
        LogEnabled.IsChecked = settings.LogEnabled;
        LogAppend.IsChecked = settings.LogAppend;
        bool wasInitialized = initialized;
        initialized = true;
        CompactMode.IsChecked = settings.Compact;
        if (!wasInitialized)
            SetCompact(settings.Compact);
    }

    /// <summary>Captures the current options from the window.</summary>
    /// <returns>A snapshot of the options to use or save.</returns>
    private Settings ReadSettings() => new()
    {
        Images = ImagesPath.Text ?? "",
        Keys = KeysPath.Text ?? "",
        Output = OutputPath.Text ?? "",
        Executable = ExecutablePath.Text ?? "",
        DarkTheme = ThemeChoice.SelectedIndex == 1,
        DeleteImages = DeleteImages.IsChecked == true,
        DeleteKeys = DeleteKeys.IsChecked == true,
        Compact = CompactMode.IsChecked == true,
        RememberGeometry = RememberGeometry.IsChecked == true,
        Remember = RememberSettings.IsChecked == true,
        LogEnabled = LogEnabled.IsChecked == true,
        LogAppend = LogAppend.IsChecked == true,
        Geometry = RememberGeometry.IsChecked == true ? lastGeometry : null
    };

    /// <summary>Records the current window size and position while the window is in its normal state.</summary>
    private void CaptureGeometry()
    {
        Size size = ClientSize;
        if (WindowState != WindowState.Normal || size.Width <= 0 || size.Height <= 0)
            return;

        if (!isCompact)
            normalHeight = size.Height;
        lastGeometry = new WindowGeometry(Position.X, Position.Y, size.Width, size.Height,
            isCompact ? normalHeight : null);
    }

    /// <summary>Applies the layout for the selected compact mode state.</summary>
    /// <param name="sender">The compact mode check box.</param>
    /// <param name="args">The routed event data.</param>
    private void CompactModeChanged(object? sender, RoutedEventArgs args)
    {
        if (initialized)
            SetCompact(CompactMode.IsChecked == true);
    }

    /// <summary>Hides or restores the console while preserving the previous normal window size.</summary>
    /// <param name="compact">Whether compact mode is enabled.</param>
    private void SetCompact(bool compact)
    {
        if (isCompact == compact)
            return;

        if (compact)
        {
            CaptureGeometry();
            stateBeforeCompact = WindowState;
        }

        double heightToRestore = normalHeight;
        isCompact = compact;
        ConsolePanel.IsVisible = !compact;
        if (compact && WindowState is WindowState.Maximized or WindowState.FullScreen)
            WindowState = WindowState.Normal;

        CanMaximize = !compact;
        UpdateHeightLimits();

        if (!compact)
        {
            Height = Math.Max(heightToRestore, MinHeight);
            if (stateBeforeCompact is WindowState.Maximized or WindowState.FullScreen)
                WindowState = stateBeforeCompact;
            RenderOutput();
        }
    }

    /// <summary>Schedules a single update of the height limits after layout changes.</summary>
    private void QueueHeightUpdate()
    {
        if (heightUpdatePending)
            return;

        heightUpdatePending = true;
        Dispatcher.UIThread.Post(() =>
        {
            heightUpdatePending = false;
            if (IsVisible)
                UpdateHeightLimits();
        }, DispatcherPriority.Loaded);
    }

    /// <summary>Calculates the window size constraints from the visible controls.</summary>
    private void UpdateHeightLimits()
    {
        Thickness margin = MainLayout.Margin;
        InterfaceOptions.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        MinWidth = Math.Max(minimumWindowWidth, Math.Ceiling(InterfaceOptions.DesiredSize.Width + margin.Left + margin.Right));
        double width = ClientSize.Width > 0 ? ClientSize.Width : Width;
        Size available = new(Math.Max(MinWidth, width) - margin.Left - margin.Right, double.PositiveInfinity);
        SettingsPanel.Measure(available);
        Footer.Measure(available);

        double compactHeight = Math.Ceiling(SettingsPanel.DesiredSize.Height + Footer.DesiredSize.Height +
            margin.Top + margin.Bottom);
        double minimumHeight = isCompact ? compactHeight : compactHeight + ConsolePanel.MinHeight +
            ConsolePanel.Margin.Top + ConsolePanel.Margin.Bottom;

        // Change the constraints in order so the native window never sees a minimum above its maximum.
        if (minimumHeight > MaxHeight)
            MaxHeight = double.PositiveInfinity;
        MinHeight = minimumHeight;
        MaxHeight = isCompact ? compactHeight : double.PositiveInfinity;
        if (isCompact && WindowState == WindowState.Normal)
            Height = compactHeight;
    }

    /// <summary>Applies the theme selected in the theme picker.</summary>
    /// <param name="sender">The theme selector.</param>
    /// <param name="args">The selection change data.</param>
    private void ThemeChanged(object? sender, SelectionChangedEventArgs args)
    {
        if (initialized)
            ApplyTheme(ThemeChoice.SelectedIndex == 1);
    }

    /// <summary>Sets the requested theme variant for the window.</summary>
    /// <param name="dark">Whether to use the dark theme.</param>
    private void ApplyTheme(bool dark) =>
        RequestedThemeVariant = dark ? ThemeVariant.Dark : ThemeVariant.Light;

    /// <summary>Opens the project repository in the default browser.</summary>
    /// <param name="sender">The GitHub button.</param>
    /// <param name="args">The routed event data.</param>
    private async void OpenRepository(object? sender, RoutedEventArgs args)
    {
        const string repository = "https://github.com/ElektroStudios/PS3-Quick-Disc-Decryptor";
        try
        {
            using Process? browser = Process.Start(new ProcessStartInfo(repository) { UseShellExecute = true });
        }
        catch (Exception ex) when (ex is Win32Exception or InvalidOperationException or PlatformNotSupportedException)
        {
            await ShowMessage("GitHub", $"Could not open the repository in your browser.{Environment.NewLine}{repository}{Environment.NewLine}{ex.Message}");
        }
    }

    /// <summary>Registers a path field as a drop target for one local directory.</summary>
    /// <param name="target">The text box that receives the dropped path.</param>
    private static void EnableFolderDrop(TextBox target)
    {
        DragDrop.SetAllowDrop(target, true);
        target.AddHandler(DragDrop.DragOverEvent, HandleFolderDrag, handledEventsToo: true);
        target.AddHandler(DragDrop.DropEvent, HandleFolderDrag, handledEventsToo: true);
    }

    /// <summary>Validates an incoming directory drop and applies its path when dropped.</summary>
    /// <param name="sender">The path field receiving the drag.</param>
    /// <param name="args">The drag-over or drop data supplied by the platform.</param>
    private static void HandleFolderDrag(object? sender, DragEventArgs args)
    {
        if (sender is TextBox { IsEffectivelyEnabled: true, IsReadOnly: false } target &&
            (args.DragEffects & DragDropEffects.Copy) != 0 &&
            args.DataTransfer.TryGetFiles() is [var item] &&
            item.TryGetLocalPath() is { } path && Directory.Exists(path))
        {
            args.DragEffects = DragDropEffects.Copy;
            if (args.RoutedEvent == DragDrop.DropEvent)
                target.Text = Settings.DisplayPath(path);
        }
        else
        {
            args.DragEffects = DragDropEffects.None;
        }

        args.Handled = true;
    }

    /// <summary>Selects the folder containing encrypted images.</summary>
    /// <param name="sender">The image folder browse button.</param>
    /// <param name="args">The routed event data.</param>
    private async void BrowseImages(object? sender, RoutedEventArgs args) =>
        await Browse(ImagesPath, "Select encrypted PS3 disc images folder", folder: true);

    /// <summary>Selects the folder containing companion keys.</summary>
    /// <param name="sender">The key folder browse button.</param>
    /// <param name="args">The routed event data.</param>
    private async void BrowseKeys(object? sender, RoutedEventArgs args) =>
        await Browse(KeysPath, "Select decryption keys folder", folder: true);

    /// <summary>Selects the destination folder for decrypted images.</summary>
    /// <param name="sender">The output folder browse button.</param>
    /// <param name="args">The routed event data.</param>
    private async void BrowseOutput(object? sender, RoutedEventArgs args) =>
        await Browse(OutputPath, "Select output folder", folder: true);

    /// <summary>Selects the PS3Dec executable.</summary>
    /// <param name="sender">The executable browse button.</param>
    /// <param name="args">The routed event data.</param>
    private async void BrowseExecutable(object? sender, RoutedEventArgs args) =>
        await Browse(ExecutablePath, "Select PS3Dec executable", folder: false);

    /// <summary>Shows the native picker and updates the path field after a selection.</summary>
    /// <param name="target">The path field to update.</param>
    /// <param name="title">The picker title.</param>
    /// <param name="folder">Whether to show a folder picker instead of a file picker.</param>
    /// <returns>A task that completes after the picker or an error dialog closes.</returns>
    private async Task Browse(TextBox target, string title, bool folder)
    {
        try
        {
            if (folder ? !StorageProvider.CanPickFolder : !StorageProvider.CanOpen)
                throw new NotSupportedException("The desktop file picker is unavailable. Enter the local path directly.");

            string? existing = string.IsNullOrWhiteSpace(target.Text)
                ? null : Settings.ResolvePath(target.Text, "starting path");
            string? start = folder ? existing : Path.GetDirectoryName(existing);
            IStorageFolder? suggested = !string.IsNullOrEmpty(start) && Directory.Exists(start)
                ? await StorageProvider.TryGetFolderFromPathAsync(Path.GetFullPath(start))
                : null;
            IReadOnlyList<IStorageItem> items = folder
                ? await StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions
                    { Title = title, SuggestedStartLocation = suggested })
                : await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
                {
                    Title = title,
                    SuggestedStartLocation = suggested,
                    FileTypeFilter = OperatingSystem.IsWindows()
                        ? [new FilePickerFileType("Executables") { Patterns = ["*.exe"] }, FilePickerFileTypes.All]
                        : [FilePickerFileTypes.All]
                });

            if (items.Count > 0)
                target.Text = Settings.DisplayPath(items[0].TryGetLocalPath()
                    ?? throw new IOException("The selected item has no local filesystem path."));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or
                                   InvalidOperationException or NotSupportedException)
        {
            await ShowMessage(title, ex.Message);
        }
    }

    /// <summary>Restores the default settings and informs the user.</summary>
    /// <param name="sender">The restore defaults button.</param>
    /// <param name="args">The routed event data.</param>
    private async void RestoreDefaults(object? sender, RoutedEventArgs args)
    {
        ApplySettings(new Settings());
        await ShowMessage("Settings", "The default settings have been restored.");
    }

    /// <summary>Runs the selected batch and restores the controls after reporting the result.</summary>
    /// <param name="sender">The Start Decryption button.</param>
    /// <param name="args">The routed event data.</param>
    private async void StartBatch(object? sender, RoutedEventArgs args)
    {
        Settings settings = ReadSettings();
        using CancellationTokenSource requestedAbort = new();
        using CancellationTokenSource requestedStop = new();
        abort = requestedAbort;
        stop = requestedStop;
        SetBatchControls(active: true);
        BatchProgress.Value = 0;
        batchOutput = new BatchOutput();
        ConsoleOutput.Text = "";
        outputTimer.Start();
        List<string> warnings = [];
        bool appendLog = wroteLog || settings.LogAppend;
        string summary;

        try
        {
            // Only confirmed shutdown can cancel the queued worker. Abort is handled between discs.
            summary = await Task.Run(
                () => RunBatch(settings, appendLog, warnings, requestedAbort.Token, requestedStop.Token),
                requestedStop.Token);
        }
        catch (OperationCanceledException) when (requestedStop.IsCancellationRequested)
        {
            summary = "Decryption stopped while closing the program.";
        }
        catch (Exception ex)
        {
            summary = $"Decryption procedure failed.{Environment.NewLine}{ex.GetBaseException().Message}";
        }
        finally
        {
            outputTimer.Stop();
            RenderOutput();
            UpdateTaskbar(0, 0);
            abort = null;
            stop = null;
            SetBatchControls(active: false);
        }

        StatusText.Text = summary;
        if (closing)
        {
            Close();
            return;
        }

        if (closePromptOpen)
            return;

        string paragraphBreak = Environment.NewLine + Environment.NewLine;
        string message = warnings.Count == 0 ? summary : summary + paragraphBreak + string.Join(paragraphBreak, warnings);
        await ShowMessage("Decryption", message);
    }

    /// <summary>Updates the controls that configure or manage the active batch.</summary>
    /// <param name="active">Whether a batch is running.</param>
    private void SetBatchControls(bool active)
    {
        ResourceOptions.IsEnabled = !active;
        CleanupOptions.IsEnabled = !active;
        LoggingOptions.IsEnabled = !active;
        RestoreButton.IsEnabled = !active;
        StartButton.IsEnabled = !active;
        AbortButton.IsEnabled = active;
    }

    /// <summary>Validates the batch paths and processes the matching discs while logging progress.</summary>
    /// <param name="settings">The options captured before the batch started.</param>
    /// <param name="appendLog">Whether to append to the existing log.</param>
    /// <param name="warnings">The buffer that receives warning text for the final report.</param>
    /// <param name="finishDisc">Requests that the current disc finish before the batch stops.</param>
    /// <param name="stopNow">Requests interruption of the active process and batch.</param>
    /// <returns>The summary of the batch outcome.</returns>
    /// <exception cref="OperationCanceledException">Immediate interruption was requested.</exception>
    private string RunBatch(Settings settings, bool appendLog, List<string> warnings,
        CancellationToken finishDisc, CancellationToken stopNow)
    {
        TextWriter? writer = null;
        try
        {
            if (settings.LogEnabled)
            {
                try
                {
                    writer = Settings.OpenLog(appendLog);
                    wroteLog = true;
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    Warn($"Could not open the log file. {ex.Message}");
                }
            }

            Report("Starting a new decryption procedure...");
            string executable = Settings.ResolvePath(settings.Executable, "PS3Dec executable");
            using FileStream executableHandle = File.Open(executable, FileMode.Open, FileAccess.Read, FileShare.Read);
            if (OperatingSystem.IsLinux() &&
                (File.GetUnixFileMode(executable) & (UnixFileMode.UserExecute | UnixFileMode.GroupExecute | UnixFileMode.OtherExecute)) == 0)
                throw new IOException("The selected PS3Dec file is not executable. Grant execute permission and select the native Linux build.");

            (int matched, int failed) = DecryptionBatch.Run(new DirectoryInfo(Settings.ResolvePath(settings.Images, "Encrypted PS3 disc images")),
                new DirectoryInfo(Settings.ResolvePath(settings.Keys, "Decryption keys")),
                new DirectoryInfo(Settings.ResolvePath(settings.Output, "Output directory")),
                settings.DeleteImages, settings.DeleteKeys, PlatformServices.AvailableSpace,
                (input, key, output) => NativeProcess.Run(executable, input, key, output,
                    batchOutput.Write, stopNow).GetAwaiter().GetResult(),
                message => Report(message), message => Warn(message), (total, done) =>
                {
                    batchOutput.Write(string.Empty);
                    Dispatcher.UIThread.Post(() =>
                    {
                        BatchProgress.Maximum = total;
                        BatchProgress.Value = done;
                        UpdateTaskbar(total, done);
                    });
                }, ReportMissingKeys, finishDisc, stopNow);
            string summary = finishDisc.IsCancellationRequested ? "Decryption procedure aborted on demand."
                : failed != 0 ? $"Decryption failed for {failed} of {matched} matched disc(s)."
                : "Decryption procedure completed.";
            Report(summary, warning: failed != 0);
            return summary;
        }
        catch (OperationCanceledException) when (stopNow.IsCancellationRequested)
        {
            Report("Decryption stopped while closing the program.");
            throw;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or
                                   InvalidDataException or Win32Exception)
        {
            Report($"Decryption procedure failed. {ex.Message}", warning: true);
            throw;
        }
        finally
        {
            try
            {
                writer?.Dispose();
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                Warn($"Could not close the log file. {ex.Message}", log: false);
            }
        }

        void ReportMissingKeys(string message)
        {
            Report(message, warning: true);
            Dispatcher.UIThread.InvokeAsync(async () =>
            {
                if (stopConfirmation is { } pending && await pending)
                    return;

                if (!closing && !finishDisc.IsCancellationRequested)
                    await ShowMessage("Missing decryption keys", message);
            }).GetAwaiter().GetResult();
        }

        void Warn(string message, bool log = true)
        {
            warnings.Add(message);
            Report(message, warning: true, log);
        }

        void Report(string message, bool warning = false, bool log = true)
        {
            batchOutput.Write(message);
            Dispatcher.UIThread.Post(() =>
            {
                if (abort?.IsCancellationRequested != true && !closing)
                {
                    int lineEnd = message.AsSpan().IndexOfAny('\r', '\n');
                    StatusText.Text = lineEnd < 0 ? message : message[..lineEnd];
                }
            });

            if (!log || writer is null)
                return;
            try
            {
                writer.WriteLine($"[{DateTime.Now:G}] | {(warning ? "Warning" : "Information"),-11} | {message}");
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                TextWriter failedWriter = writer;
                writer = null;
                Warn($"Could not write to the log file. {ex.Message}", log: false);
                try
                {
                    failedWriter.Dispose();
                }
                catch (Exception disposeError) when (disposeError is IOException or UnauthorizedAccessException)
                {
                    Warn($"Could not close the log file. {disposeError.Message}", log: false);
                }
            }
        }
    }

    /// <summary>Copies newly captured output into the console view.</summary>
    private void RenderOutput()
    {
        if (isCompact || batchOutput.ReadChanges() is not string output)
            return;

        ConsoleOutput.Text = output;
        ConsoleOutput.CaretIndex = output.Length;
    }

    /// <summary>Updates native Windows taskbar progress when available.</summary>
    /// <param name="total">The total matched count, or zero to clear the indicator.</param>
    /// <param name="done">The number of attempts completed.</param>
    private void UpdateTaskbar(int total, int done)
    {
        if (!taskbarAvailable)
            return;

        try
        {
            PlatformServices.TaskbarProgress(this, total, done);
        }
        catch (Exception ex) when (ex is COMException or InvalidCastException)
        {
            taskbarAvailable = false;
            batchOutput.Write($"Windows taskbar progress is unavailable. {ex.Message}");
        }
    }

    /// <summary>Requests that the batch stop after the current disc.</summary>
    /// <param name="sender">The Abort button.</param>
    /// <param name="args">The routed event data.</param>
    private void AbortBatch(object? sender, RoutedEventArgs args)
    {
        AbortButton.IsEnabled = false;
        abort?.Cancel();
        StatusText.Text = "Aborting. The current disc will finish before the batch stops.";
    }

    /// <summary>Confirms interruption of an active batch and saves the chosen settings before closing.</summary>
    /// <param name="sender">The main window.</param>
    /// <param name="args">The closing event and its cancellation state.</param>
    private async void OnClosing(object? sender, WindowClosingEventArgs args)
    {
        if (closeApproved)
            return;

        args.Cancel = true;
        if (closePromptOpen)
            return;

        closePromptOpen = true;
        try
        {
            if (stop is not null)
            {
                if (closing)
                    return;

                stopConfirmation = ShowMessage("Decryption in progress",
                    "Do you want to stop decryption and close the program?", confirm: true);
                bool confirmed = await stopConfirmation;
                stopConfirmation = null;
                if (!confirmed)
                    return;

                if (stop is not null)
                {
                    closing = true;
                    AbortButton.IsEnabled = false;
                    StatusText.Text = "Stopping the current disc and closing...";
                    stop.Cancel();
                    return;
                }
            }

            CaptureGeometry();
            try
            {
                ReadSettings().Save();
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
            {
                await ShowMessage("Settings", $"Could not save settings. {ex.Message}");
            }

            closeApproved = true;
            Dispatcher.UIThread.Post(Close);
        }
        finally
        {
            closePromptOpen = false;
        }
    }

    /// <summary>Shows an owned message or confirmation dialog.</summary>
    /// <param name="title">The dialog title.</param>
    /// <param name="message">The message to display.</param>
    /// <param name="confirm">Whether to show Yes and No instead of OK.</param>
    /// <returns>A task whose result is true when the user confirms or acknowledges the message.</returns>
    private Task<bool> ShowMessage(string title, string message, bool confirm = false)
    {
        Window dialog = new()
        {
            Title = title,
            RequestedThemeVariant = RequestedThemeVariant,
            Width = 480,
            MaxHeight = 480,
            SizeToContent = SizeToContent.Height,
            CanResize = false,
            WindowStartupLocation = WindowStartupLocation.CenterOwner
        };
        dialog.Classes.Add("message-dialog");
        Button accept = CreateDialogButton(dialog, confirm ? "_Yes" : "_OK", result: true, isDefault: !confirm);
        StackPanel buttons = new() { Orientation = Orientation.Horizontal, Spacing = 8, HorizontalAlignment = HorizontalAlignment.Right };
        buttons.Children.Add(accept);
        if (confirm)
            buttons.Children.Add(CreateDialogButton(dialog, "_No", result: false, isDefault: true));

        Grid layout = new() { RowDefinitions = new RowDefinitions("*,Auto") };
        SelectableTextBlock messageText = new()
        {
            Text = message,
            TextWrapping = Avalonia.Media.TextWrapping.Wrap
        };
        ScrollViewer messageView = new()
        {
            Margin = new Thickness(18),
            MaxHeight = 335,
            Content = messageText
        };
        Border footer = new() { Padding = new Thickness(18, 12), Child = buttons };
        footer.Classes.Add("dialog-footer");
        layout.Children.Add(messageView);
        Grid.SetRow(footer, 1);
        layout.Children.Add(footer);
        dialog.Content = layout;
        dialog.Opened += (_, _) => messageText.Focus();
        PlatformServices.TrackTitleBarTheme(dialog);
        return dialog.ShowDialog<bool>(this);
    }

    /// <summary>Creates a dialog button that closes its owner with the specified result.</summary>
    /// <param name="dialog">The dialog to close.</param>
    /// <param name="label">The button label and optional access key.</param>
    /// <param name="result">The result returned by the dialog.</param>
    /// <param name="isDefault">Whether Enter activates the button by default.</param>
    /// <returns>The configured dialog button.</returns>
    private static Button CreateDialogButton(Window dialog, string label, bool result, bool isDefault)
    {
        Button button = new()
        {
            Content = label,
            MinWidth = 84,
            HorizontalContentAlignment = HorizontalAlignment.Center,
            VerticalContentAlignment = VerticalAlignment.Center,
            IsDefault = isDefault,
            IsCancel = !result
        };
        button.Click += (_, _) => dialog.Close(result);
        return button;
    }
}
