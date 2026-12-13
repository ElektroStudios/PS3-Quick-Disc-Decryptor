using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using Avalonia.Controls;
using Avalonia.Styling;
using Avalonia.Threading;

namespace PS3QuickDiscDecryptor.Desktop;

/// <summary>Adapts platform-specific services used by the desktop window.</summary>
internal static class PlatformServices
{
    /// <summary>Queries the available bytes on the volume containing a directory.</summary>
    /// <param name="directory">The directory on the volume to query.</param>
    /// <returns>The available byte count.</returns>
    /// <exception cref="Win32Exception">The Windows filesystem query failed.</exception>
    internal static long AvailableSpace(DirectoryInfo directory)
    {
        // On Unix, DriveInfo queries the supplied directory, including nested mount points.
        if (!OperatingSystem.IsWindows())
            return new DriveInfo(directory.FullName).AvailableFreeSpace;

        if (!GetDiskFreeSpaceEx(directory.FullName + Path.DirectorySeparatorChar, out long available, 0, 0))
            throw new Win32Exception(Marshal.GetLastPInvokeError());

        return available;
    }

    /// <summary>Queries free space for a directory on Windows.</summary>
    /// <param name="path">The directory on the filesystem volume.</param>
    /// <param name="available">Receives the bytes available to the caller.</param>
    /// <param name="totalBytes">An optional pointer for the total capacity.</param>
    /// <param name="freeBytes">An optional pointer for the total free capacity.</param>
    /// <returns>True if the native query succeeded.</returns>
    [DllImport("kernel32.dll", EntryPoint = "GetDiskFreeSpaceExW", CharSet = CharSet.Unicode,
        ExactSpelling = true, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetDiskFreeSpaceEx(string path, out long available, nint totalBytes, nint freeBytes);

    /// <summary>Keeps the Windows 10 native caption in sync with the effective Avalonia theme.</summary>
    /// <param name="window">The window whose caption should be updated.</param>
    internal static void TrackTitleBarTheme(Window window)
    {
        // Avalonia already owns the native frame theme on Windows 11.
        if (!OperatingSystem.IsWindowsVersionAtLeast(10, 0, 17763) ||
            OperatingSystem.IsWindowsVersionAtLeast(10, 0, 22000))
            return;

        UpdateTitleBar(window, refresh: false);
        window.Opened += (_, _) => UpdateTitleBar(window, refresh: true);
        bool pending = false;
        window.ActualThemeVariantChanged += (_, _) =>
        {
            if (!window.IsVisible || pending)
                return;

            pending = true;
            Dispatcher.UIThread.Post(() =>
            {
                pending = false;
                if (window.IsVisible)
                    UpdateTitleBar(window, refresh: true);
            }, DispatcherPriority.Render);
        };
    }

    /// <summary>Applies the effective theme to the native caption and optionally repaints it.</summary>
    /// <param name="window">The window whose title bar should be updated.</param>
    /// <param name="refresh">Whether to request an immediate nonclient repaint.</param>
    private static void UpdateTitleBar(Window window, bool refresh)
    {
        if (window.TryGetPlatformHandle()?.Handle is not nint handle || handle == 0)
            return;

        int enabled = window.ActualThemeVariant == ThemeVariant.Dark ? 1 : 0;
        int result = DwmSetWindowAttribute(handle, 20, in enabled, sizeof(int));
        if (result < 0)
            result = DwmSetWindowAttribute(handle, 19, in enabled, sizeof(int));

        if (result < 0)
        {
            Debug.WriteLine($"Unable to set the Windows title bar theme (0x{result:X8}).");
            return;
        }

        if (!refresh || window.WindowState == WindowState.Minimized)
            return;

        // Windows 10 can cache the caption until its activation appearance changes.
        // Invalidate both appearances and leave the caption in the actual active state.
        const uint nonClientActivate = 0x0086;
        bool active = GetActiveWindow() == handle;
        _ = SendMessageW(handle, nonClientActivate, active ? 0u : 1u, 0);
        _ = SendMessageW(handle, nonClientActivate, active ? 1u : 0u, 0);

        const uint invalidate = 1u << 0;
        const uint noErase = 1u << 5;
        const uint noChildren = 1u << 6;
        const uint updateNow = 1u << 8;
        const uint frame = 1u << 10;
        if (!RedrawWindow(handle, 0, 0, invalidate | noErase | noChildren | updateNow | frame))
            Debug.WriteLine("Unable to repaint the Windows title bar.");
    }

    /// <summary>Sets an integer attribute of a Desktop Window Manager window.</summary>
    /// <param name="window">The native window handle.</param>
    /// <param name="attribute">The DWM attribute identifier.</param>
    /// <param name="value">The new attribute value.</param>
    /// <param name="size">The size of the value in bytes.</param>
    /// <returns>An HRESULT describing the operation.</returns>
    [DllImport("dwmapi.dll", ExactSpelling = true)]
    private static extern int DwmSetWindowAttribute(nint window, uint attribute, in int value, uint size);

    /// <summary>Gets the active window for the calling thread.</summary>
    /// <returns>The active native window handle, or zero if none is active.</returns>
    [DllImport("user32.dll", ExactSpelling = true)]
    private static extern nint GetActiveWindow();

    /// <summary>Sends a message synchronously to a native window.</summary>
    /// <param name="window">The destination window handle.</param>
    /// <param name="message">The message identifier.</param>
    /// <param name="wParam">The first message-specific argument.</param>
    /// <param name="lParam">The second message-specific argument.</param>
    /// <returns>The result defined by the particular message.</returns>
    [DllImport("user32.dll", ExactSpelling = true)]
    private static extern nint SendMessageW(nint window, uint message, nuint wParam, nint lParam);

    /// <summary>Requests repainting of a native window or one of its regions.</summary>
    /// <param name="window">The native window handle.</param>
    /// <param name="updateRect">An optional pointer to an update rectangle.</param>
    /// <param name="updateRegion">An optional region handle.</param>
    /// <param name="flags">The redraw and invalidation options.</param>
    /// <returns>True if the repaint request succeeded.</returns>
    [DllImport("user32.dll", ExactSpelling = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool RedrawWindow(nint window, nint updateRect, nint updateRegion, uint flags);

    /// <summary>Sets or resets the Windows taskbar progress indicator.</summary>
    /// <param name="window">The window whose taskbar entry should be updated.</param>
    /// <param name="total">The total number of items, or zero to hide the indicator.</param>
    /// <param name="done">The number of items processed so far.</param>
    internal static void TaskbarProgress(Window window, int total, int done)
    {
        if (!OperatingSystem.IsWindows() || window.TryGetPlatformHandle()?.Handle is not nint handle || handle == 0)
            return;

        object comObject = new TaskbarList();
        try
        {
            ITaskbarList3 taskbar = (ITaskbarList3)comObject;
            taskbar.HrInit();
            taskbar.SetProgressState(handle, total == 0 ? 0u : 2u);
            if (total != 0)
                taskbar.SetProgressValue(handle, (ulong)done, (ulong)total);
        }
        finally
        {
            Marshal.ReleaseComObject(comObject);
        }
    }

    /// <summary>Identifies the Windows Shell taskbar COM class.</summary>
    [ComImport, Guid("56FDF344-FD6D-11d0-958A-006097C9A090")]
    private class TaskbarList { }

    /// <summary>Defines the initial slots of the Windows Shell taskbar COM interface through progress state.</summary>
    [ComImport, Guid("EA1AFB91-9E28-4B86-90E9-9E9F8A5EEFAF"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface ITaskbarList3
    {
        /// <summary>Initializes the taskbar COM interface.</summary>
        void HrInit();
        /// <summary>Registers a window as a taskbar entry.</summary>
        /// <param name="hwnd">The native window handle.</param>
        void AddTab(nint hwnd);
        /// <summary>Removes a registered window from the taskbar.</summary>
        /// <param name="hwnd">The native window handle.</param>
        void DeleteTab(nint hwnd);
        /// <summary>Marks a taskbar entry as active.</summary>
        /// <param name="hwnd">The native window handle.</param>
        void ActivateTab(nint hwnd);
        /// <summary>Marks a taskbar entry as active without visually selecting its button.</summary>
        /// <param name="hwnd">The native window handle.</param>
        void SetActiveAlt(nint hwnd);
        /// <summary>Notifies the taskbar when a window enters or exits fullscreen mode.</summary>
        /// <param name="hwnd">The native window handle.</param>
        /// <param name="fullscreen">Whether the window is fullscreen.</param>
        void MarkFullscreenWindow(nint hwnd, [MarshalAs(UnmanagedType.Bool)] bool fullscreen);
        /// <summary>Updates the taskbar progress value.</summary>
        /// <param name="hwnd">The native window handle.</param>
        /// <param name="completed">The number of completed items.</param>
        /// <param name="total">The total number of items.</param>
        void SetProgressValue(nint hwnd, ulong completed, ulong total);
        /// <summary>Updates the state of the taskbar progress indicator.</summary>
        /// <param name="hwnd">The native window handle.</param>
        /// <param name="flags">The taskbar progress state.</param>
        void SetProgressState(nint hwnd, uint flags);
    }
}
