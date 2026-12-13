Option Strict On
Option Explicit On
Option Infer Off

Imports System.Diagnostics
Imports System.IO
Imports System.Threading.Tasks

Imports PS3QuickDiscDecryptor.Core

Imports Xunit

''' <summary>Checks process behavior under error output and console-window failure conditions.</summary>
<Trait("Category", "General")>
Public NotInheritable Class DecryptorProcessTests

    ''' <summary>Verifies that an oversized error stream drains without losing the initial diagnostic.</summary>
    ''' <returns>A task that completes after the process has terminated.</returns>
    <Fact>
    Public Async Function CompactModeDrainsMoreThanAPipeBufferAndRetainsFailureDetails() As Task
        Const marker As String = "START OF ERROR"
        Dim startInfo As ProcessStartInfo = ShellCommand(
            $"[Console]::Error.Write('{marker}' + ('x' * 262144)); exit 7",
            $"printf '%s' '{marker}' >&2; head -c 262144 /dev/zero | tr '\000' x >&2; exit 7")

        Using process As Process = Process.Start(startInfo)
            Try
                Dim pending As Task(Of String) = Task.Run(Function() DecryptorProcess.ReadErrorAndWait(process), TestContext.Current.CancellationToken)
                Dim errors As String = Await pending.WaitAsync(TimeSpan.FromSeconds(15), TestContext.Current.CancellationToken).ConfigureAwait(False)
                Assert.Equal(7, process.ExitCode)
                Assert.StartsWith(marker, errors)
                Assert.Equal(65536, errors.Length)
            Finally
                If Not process.HasExited Then
                    process.Kill(entireProcessTree:=True)
                    process.WaitForExit()
                End If
            End Try
        End Using
    End Function

    ''' <summary>Verifies that polling returns after the child exits without a native window.</summary>
    <Fact>
    Public Sub ConsolePollingReturnsWhenTheProcessExitsWithoutAWindow()
        Using process As Process = Process.Start(ShellCommand("exit 7", "exit 7"))
            Assert.True(process.WaitForExit(15000))
            Assert.Equal(IntPtr.Zero, DecryptorProcess.WaitForMainWindow(process, TimeSpan.FromSeconds(3)))
            Assert.Equal(7, process.ExitCode)
        End Using
    End Sub

    ''' <summary>Verifies that waiting for a console window does not terminate the child.</summary>
    <Fact>
    Public Sub ConsolePollingTimesOutWithoutKillingAProcessThatHasNoWindow()
        Using process As Process = Process.Start(ShellCommand("Start-Sleep -Seconds 30", "exec sleep 30"))
            Try
                Assert.Equal(IntPtr.Zero, DecryptorProcess.WaitForMainWindow(process, TimeSpan.FromMilliseconds(150)))
                Assert.False(process.HasExited)
            Finally
                If Not process.HasExited Then
                    process.Kill(entireProcessTree:=True)
                    process.WaitForExit()
                End If
            End Try
        End Using
    End Sub

    ''' <summary>Verifies that direct invocation keeps arguments separate from shell syntax.</summary>
    <Fact>
    Public Sub DirectArgumentsPreservePathsWithSpacesAndCommandShellCharacters()
        Const input As String = "C:\Disc Images\100% (A&B)!.iso"
        Const output As String = "C:\Results\100% (A&B)!.iso"
        Const key As String = "0123456789abcdefABCDEF0123456789"
        Dim startInfo As ProcessStartInfo = DecryptorProcess.CreateDirectStartInfo("PS3Dec.exe", key, input, output)

        Assert.Equal({"d", "key", key, input, output}, startInfo.ArgumentList)
        Assert.False(startInfo.UseShellExecute)
    End Sub

    ''' <summary>Builds a shell invocation for the current test platform.</summary>
    ''' <param name="windowsCommand">The command used in the Windows test.</param>
    ''' <param name="unixCommand">The command used in the Unix test.</param>
    ''' <returns>The launch configuration for the synthetic process.</returns>
    Private Shared Function ShellCommand(windowsCommand As String, unixCommand As String) As ProcessStartInfo
        Dim startInfo As New ProcessStartInfo() With {
            .CreateNoWindow = True,
            .RedirectStandardError = True
        }
        If OperatingSystem.IsWindows() Then
            startInfo.FileName = Path.Combine(Environment.SystemDirectory, "WindowsPowerShell", "v1.0", "powershell.exe")
            startInfo.ArgumentList.Add("-NoProfile")
            startInfo.ArgumentList.Add("-NonInteractive")
            startInfo.ArgumentList.Add("-Command")
            startInfo.ArgumentList.Add(windowsCommand)
        Else
            startInfo.FileName = "/bin/sh"
            startInfo.ArgumentList.Add("-c")
            startInfo.ArgumentList.Add(unixCommand)
        End If
        Return startInfo
    End Function

End Class
