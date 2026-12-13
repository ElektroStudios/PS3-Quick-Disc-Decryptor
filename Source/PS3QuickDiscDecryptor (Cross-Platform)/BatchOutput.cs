using System.Text;

namespace PS3QuickDiscDecryptor.Desktop;

/// <summary>Collects bounded console output for display on the UI thread.</summary>
internal sealed class BatchOutput
{
    /// <summary>Serializes access to the output buffer and change flag.</summary>
    private readonly object gate = new();
    /// <summary>Contains the most recent text received from the batch.</summary>
    private readonly StringBuilder output = new();
    /// <summary>Indicates whether the output changed since the last read.</summary>
    private bool changed;

    /// <summary>Appends a line to the bounded console buffer.</summary>
    /// <param name="line">The line to display.</param>
    internal void Write(string line)
    {
        lock (gate)
        {
            output.AppendLine(line);
            const int limit = 32768;
            if (output.Length > limit)
                output.Remove(0, output.Length - limit);
            changed = true;
        }
    }

    /// <summary>Returns the buffered console text if it changed since the previous read.</summary>
    /// <returns>The updated text, or null when there has been no change.</returns>
    internal string? ReadChanges()
    {
        lock (gate)
        {
            if (!changed)
                return null;
            changed = false;
            return output.ToString();
        }
    }
}
