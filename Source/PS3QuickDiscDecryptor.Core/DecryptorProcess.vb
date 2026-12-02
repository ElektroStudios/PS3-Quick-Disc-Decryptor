Option Strict On
Option Explicit On
Option Infer Off

Imports System.Diagnostics

''' <summary>Builds PS3Dec arguments and waits for process output.</summary>
Friend Module DecryptorProcess

    ''' <summary>Creates a direct PS3Dec invocation for use without a console window.</summary>
    Friend Function CreateDirectStartInfo(executable As String, key As String, input As String,
                                         output As String) As ProcessStartInfo
        Dim startInfo As New ProcessStartInfo(executable) With {
            .CreateNoWindow = True,
            .RedirectStandardError = True
        }
        startInfo.ArgumentList.Add("d")
        startInfo.ArgumentList.Add("key")
        startInfo.ArgumentList.Add(key)
        startInfo.ArgumentList.Add(input)
        startInfo.ArgumentList.Add(output)
        Return startInfo
    End Function

    ''' <summary>Drains standard error while PS3Dec runs so a full pipe cannot block it.</summary>
    Friend Function ReadErrorAndWait(process As Process) As String
        Dim errors As New System.Text.StringBuilder()
        Dim buffer(4095) As Char
        Dim count As Integer = process.StandardError.Read(buffer, 0, buffer.Length)
        While count > 0
            Dim remaining As Integer = 65536 - errors.Length
            errors.Append(buffer, 0, Math.Min(count, remaining))
            count = process.StandardError.Read(buffer, 0, buffer.Length)
        End While
        process.WaitForExit()
        Return errors.ToString()
    End Function

    ''' <summary>Waits briefly for a console window while allowing fast exits and headless hosts.</summary>
    Friend Function WaitForMainWindow(process As Process, timeout As TimeSpan) As IntPtr
        Dim elapsed As Stopwatch = Stopwatch.StartNew()
        While Not process.HasExited
            process.Refresh()
            Dim window As IntPtr = process.MainWindowHandle
            If window <> IntPtr.Zero Then
                Return window
            End If
            Dim remaining As TimeSpan = timeout - elapsed.Elapsed
            If remaining <= TimeSpan.Zero OrElse process.WaitForExit(CInt(Math.Clamp(remaining.TotalMilliseconds, 1, 100))) Then
                Exit While
            End If
        End While
        Return IntPtr.Zero
    End Function

End Module
