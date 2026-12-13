using System.Diagnostics;
using System.Text;
using PS3QuickDiscDecryptor.Core;

namespace PS3QuickDiscDecryptor.Desktop;

/// <summary>Runs the configured native tool and drains both output pipes concurrently.</summary>
internal static class NativeProcess
{
    /// <summary>Runs PS3Dec, drains its output and stops the process if cancellation is requested.</summary>
    /// <param name="executable">The path of the backend executable.</param>
    /// <param name="input">The encrypted disc image.</param>
    /// <param name="key">The hexadecimal key passed to the backend.</param>
    /// <param name="output">The staged destination for the decrypted image.</param>
    /// <param name="writeOutput">Receives output lines after key text has been redacted.</param>
    /// <param name="stop">Requests immediate interruption of the process.</param>
    /// <returns>A task that completes after the process and output readers finish.</returns>
    /// <exception cref="IOException">The backend could not be started or reported a nonzero exit code.</exception>
    /// <exception cref="OperationCanceledException">The backend was interrupted.</exception>
    internal static async Task Run(string executable, FileInfo input, string key, FileInfo output,
        Action<string> writeOutput, CancellationToken stop)
    {
        stop.ThrowIfCancellationRequested();
        ProcessStartInfo start = DecryptorProcess.CreateDirectStartInfo(executable, key, input.FullName, output.FullName);
        start.UseShellExecute = false;
        start.RedirectStandardOutput = true;
        start.WorkingDirectory = Path.GetDirectoryName(executable)!;

        using Process process = Process.Start(start) ?? throw new IOException("Could not start PS3Dec.");
        StringBuilder errors = new();
        Task stdout = Drain(process.StandardOutput, key, writeOutput, stop);
        Task stderr = Drain(process.StandardError, key, line =>
        {
            if (errors.Length < 4096)
                errors.AppendLine(line[..Math.Min(line.Length, 4096 - errors.Length)]);
            writeOutput(line);
        }, stop);

        try
        {
            await process.WaitForExitAsync(stop).ConfigureAwait(false);
            await Task.WhenAll(stdout, stderr).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (stop.IsCancellationRequested)
        {
            try
            {
                if (!process.HasExited)
                    process.Kill(entireProcessTree: true);
            }
            catch (InvalidOperationException) when (process.HasExited)
            {
                // The process finished before the kill request reached it.
            }
            finally
            {
                // Keep staging owned until the process exits, even though shutdown was requested.
                await process.WaitForExitAsync(CancellationToken.None).ConfigureAwait(false);
                try
                {
                    await Task.WhenAll(stdout, stderr).ConfigureAwait(false);
                }
                catch (OperationCanceledException) when (stop.IsCancellationRequested)
                {
                    // Both pumps have stopped and the child has exited.
                }
            }
            throw;
        }

        if (process.ExitCode != 0)
            throw new IOException($"PS3Dec exited with code {process.ExitCode}.{Environment.NewLine}{errors}".TrimEnd());
    }

    /// <summary>Reads bounded lines from one redirected stream and redacts key material.</summary>
    /// <param name="reader">The redirected output reader.</param>
    /// <param name="key">The hexadecimal key to redact from output.</param>
    /// <param name="write">Receives the resulting lines.</param>
    /// <param name="stop">Requests interruption of the read.</param>
    /// <returns>A task that completes after the stream has been consumed.</returns>
    private static async Task Drain(StreamReader reader, string key, Action<string> write,
        CancellationToken stop)
    {
        char[] buffer = new char[4096];
        StringBuilder line = new();
        bool truncated = false;
        int count;
        while ((count = await reader.ReadAsync(buffer.AsMemory(), stop).ConfigureAwait(false)) != 0)
        {
            for (int i = 0; i < count; i++)
            {
                char character = buffer[i];
                if (character is '\n' or '\r')
                {
                    Publish();
                }
                else if (line.Length < 4096)
                {
                    line.Append(character);
                }
                else
                {
                    truncated = true;
                }
            }
        }

        Publish();

        void Publish()
        {
            if (line.Length == 0)
                return;
            string text = line.ToString();
            if (truncated)
                write("[Long output line omitted]");
            else if (text.StartsWith("Decryption key:", StringComparison.OrdinalIgnoreCase))
                write("Decryption key: [redacted]");
            else
                write(text.Replace(key, "[redacted]", StringComparison.OrdinalIgnoreCase));
            line.Clear();
            truncated = false;
        }
    }
}
