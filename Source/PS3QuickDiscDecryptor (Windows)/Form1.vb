Option Strict On
Option Explicit On
Option Infer Off

Imports System.ComponentModel
Imports System.IO
Imports System.Runtime.InteropServices
Imports System.Text
Imports System.Threading

Imports DevCase.Win32
Imports DevCase.Win32.Enums

Imports PS3QuickDiscDecryptor.Core

Imports Microsoft.WindowsAPICodePack.Taskbar

''' <summary>Manages the WinForms interface for selecting and decrypting PS3 disc images.</summary>
Friend NotInheritable Class Form1

#Region " Private Fields "

    ''' <summary>The options shown in the settings grid and consumed by the batch worker.</summary>
    Friend Shared ReadOnly Settings As New ProgramSettings()

    ''' <summary>The active log writer, when logging is enabled and initialized.</summary>
    Private Shared logFileWriter As TextWriter

    ''' <summary>The encrypted disc files discovered for the current batch.</summary>
    Private isos As IEnumerable(Of FileInfo)
    ''' <summary>The companion key files discovered for the current batch.</summary>
    Private keys As IEnumerable(Of FileInfo)
    ''' <summary>The validated disc and key pairs scheduled for processing.</summary>
    Private isoAndKeyPairs As IDictionary(Of FileInfo, FileInfo)

    ''' <summary>
    ''' CMD process to embed its window in the UI, and where PS3Dec.exe will run.
    ''' <para></para>
    ''' This is only used when <see cref="Global.ProgramSettings.CompactMode"/> is False.
    ''' </summary>
    Private cmdProcess As Process

    ''' <summary>Synchronizes access to the child process references.</summary>
    Private ReadOnly processLock As New Object()

    ''' <summary>
    ''' PS3Dec.exe process. This is only used when <see cref="Global.ProgramSettings.CompactMode"/> is True.
    ''' </summary>
    Private ps3DecProcess As Process

    ''' <summary>
    ''' Open file handle that prevents PS3Dec.exe file from being deleted, moved or modified from disk.
    ''' </summary>
    Private ps3DecOpenHandle As FileStream

    ''' <summary>
    ''' Flag to request user cancellation of the asynchronous decryption procedure.
    ''' </summary>
    Private cancelRequested As Boolean

    ''' <summary>Closes the form after the worker finishes cleaning up the interrupted disc.</summary>
    Private closeAfterDecryption As Boolean

    ''' <summary>
    ''' Keeps track of the row height where the <see cref="Form1.TextBox_PS3Dec_Output"/> control is,
    ''' for toggling between compact and regular view mode.
    ''' </summary>
    Private lastCmdRowHeight As Integer

#End Region

#Region " Constructors "

    ''' <summary>Initializes a new instance of the <see cref="Form1"/> class.</summary>
    Public Sub New()
        ' This call is required by the designer.
        Me.InitializeComponent()

        ' Add any initialization after the InitializeComponent() call.
        Me.Opacity = 0
    End Sub

#End Region

#Region " Event-Handlers "

    ''' <summary>Binds the settings grid and applies the versioned window title.</summary>
    ''' <param name="sender">The form raising the event.</param>
    ''' <param name="e">The event data.</param>
    Private Sub Form1_Load(sender As Object, e As EventArgs) _
    Handles MyBase.Load

        Me.PropertyGrid_Settings.SelectedObject = Form1.Settings
        Me.Text = $"{My.Application.Info.Title} (PS3QDD) v{My.Application.Info.Version} | By ElektroStudios"
    End Sub

    ''' <summary>Restores the saved options and initializes the user interface.</summary>
    ''' <param name="sender">The form raising the event.</param>
    ''' <param name="e">The event data.</param>
    Private Sub Form1_Shown(sender As Object, e As EventArgs) _
    Handles MyBase.Shown
        Me.MinimumSize = Me.Size
        Me.LoadUserSettings()
        Me.Opacity = 100

        Me.InitializeLogger()
        Me.UpdateStatus("Program has been initialized.", writeToLogFile:=True, TraceEventType.Information)
        Me.UpdateStatus("Program is ready. Press the ""Start Decryption"" button and you will see the decryption status here.", writeToLogFile:=False)
    End Sub

    ''' <summary>Requests confirmation before interrupting an active process and saves settings on close.</summary>
    ''' <param name="sender">The form raising the event.</param>
    ''' <param name="e">The close reason and cancellation state.</param>
    Private Sub Form1_FormClosing(sender As Object, e As FormClosingEventArgs) _
    Handles MyBase.FormClosing

        If e.CloseReason = CloseReason.UserClosing AndAlso Me.BackgroundWorker1.IsBusy Then
            Dim question As DialogResult =
                MessageBox.Show(Me, "Decryption is in progress. Do you want to stop it and close the program?",
                                My.Application.Info.Title, MessageBoxButtons.YesNo, MessageBoxIcon.Exclamation)
            e.Cancel = True
            If question = DialogResult.Yes Then
                Volatile.Write(Me.closeAfterDecryption, True)
                Volatile.Write(Me.cancelRequested, True)
                Me.Button_Abort.Enabled = False
                SyncLock Me.processLock
                    Dim running As Process = If(Me.cmdProcess, Me.ps3DecProcess)
                    If running IsNot Nothing AndAlso Not running.HasExited Then
                        Try
                            running.Kill(entireProcessTree:=True)
                        Catch ex As Win32Exception
                            Me.UpdateStatus($"Could not stop PS3Dec.exe: {ex.Message}", writeToLogFile:=True, TraceEventType.Warning)
                        Catch ex As InvalidOperationException
                            ' The process exited before it could be stopped.
                        End Try
                    End If
                End SyncLock
            End If
        End If

        If Not e.Cancel Then
            Me.SaveUserSettings()
            Me.UpdateStatus("Program is being closed...", writeToLogFile:=True)
            Me.DeinitializeLogger()
        End If
    End Sub

    ''' <summary>Starts an asynchronous batch and disables options that affect it.</summary>
    ''' <param name="sender">The Start Decryption button.</param>
    ''' <param name="e">The event data.</param>
    Private Sub Button_StartDecryption_Click(sender As Object, e As EventArgs) _
    Handles Button_StartDecryption.Click

        If Not Me.BackgroundWorker1.IsBusy Then
            Me.PropertyGrid_Settings.Enabled = False
            Me.Button_StartDecryption.Enabled = False
            Me.Button_Abort.Enabled = True

            Me.BackgroundWorker1.RunWorkerAsync()
        End If
    End Sub

    ''' <summary>Requests that the batch stop after the current disc finishes.</summary>
    ''' <param name="sender">The Abort button.</param>
    ''' <param name="e">The event data.</param>
    Private Sub Button_Abort_Click(sender As Object, e As EventArgs) _
    Handles Button_Abort.Click

        If Me.BackgroundWorker1.IsBusy Then
            Dim btn As Button = DirectCast(sender, Button)
            btn.Enabled = False
            Volatile.Write(Me.cancelRequested, True)

            Me.UpdateStatus("Aborting, please wait until the current disc gets decrypted...", writeToLogFile:=False)
        End If
    End Sub

    ''' <summary>Updates the console layout when compact mode hides or restores it.</summary>
    ''' <param name="sender">The console host text box.</param>
    ''' <param name="e">The event data.</param>
    Private Sub TextBox_PS3Dec_Output_VisibleChanged(sender As Object, e As EventArgs) _
    Handles TextBox_PS3Dec_Output.VisibleChanged

        If Me.MinimumSize = Size.Empty Then
            ' Prevents continuing if the main form was not shown once.
            Return
        End If

        Dim tb As TextBox = DirectCast(sender, TextBox)

        Dim table As TableLayoutPanel = Me.TableLayoutPanel1
        Dim rowIndex As Integer = table.GetRow(tb)
        Dim rowStyle As RowStyle = table.RowStyles(rowIndex)

        table.SuspendLayout()
        If Form1.Settings.CompactMode Then
            rowStyle.Height = 0 ' percent
            Dim rowHeight As Integer = table.GetRowHeights()(rowIndex)
            Me.MinimumSize = New Size(Me.MinimumSize.Width, Me.MinimumSize.Height - rowHeight)
            Me.Height -= rowHeight
            Me.lastCmdRowHeight = rowHeight
        Else
            rowStyle.Height = 40 ' percent
            Dim tbHeight As Integer = tb.Height
            Me.MinimumSize = New Size(Me.MinimumSize.Width, Me.MinimumSize.Height + Me.lastCmdRowHeight)
        End If
        table.ResumeLayout(performLayout:=True)
    End Sub

    ''' <summary>Resizes the embedded native console to fit its host control.</summary>
    ''' <param name="sender">The layout panel that was resized.</param>
    ''' <param name="e">The event data.</param>
    Private Sub TableLayoutPanel1_Resize(sender As Object, e As EventArgs) _
    Handles TableLayoutPanel1.Resize

        If Form1.Settings.CompactMode Then
            Return
        End If

        Dim hWnd As IntPtr
        SyncLock Me.processLock
            If Me.cmdProcess Is Nothing OrElse Me.cmdProcess.HasExited Then
                Return
            End If
            hWnd = Me.cmdProcess.MainWindowHandle
        End SyncLock
        If hWnd = IntPtr.Zero Then
            Exit Sub
        End If

        Dim tb As TextBox = Me.TextBox_PS3Dec_Output
        If Not NativeMethods.User32.MoveWindow(hWnd, 0, 0, tb.Width, tb.Height, repaint:=True) Then
            ' Ignore.
        End If
    End Sub

    ''' <summary>Validates batch inputs, processes the matched files and records the outcome.</summary>
    ''' <param name="sender">The background worker.</param>
    ''' <param name="e">The worker input and resulting batch outcome.</param>
    Private Sub BackgroundWorker1_DoWork(sender As Object, e As DoWorkEventArgs) _
    Handles BackgroundWorker1.DoWork

        Me.UpdateStatus($"Starting a new decryption procedure...", writeToLogFile:=True)
        Me.ResetProgressBar()

        If Not Me.FetchISOs() OrElse
           Not Me.FetchDecryptionKeys() OrElse
           Not Me.BuildisoAndKeyPairs() OrElse
           Not Me.ValidatePS3DecExe() Then

            e.Cancel = True
            Exit Sub
        End If

        Dim totalIsoCount As Integer = Me.isoAndKeyPairs.Count
        Dim currentIsoIndex As Integer = 0
        Me.UpdateProgressBar(totalIsoCount, 0)

        Dim failedDiscs As Integer = 0
        Dim keyUsage As New KeyUsage(Me.isoAndKeyPairs.Values)
        For Each pair As KeyValuePair(Of FileInfo, FileInfo) In Me.isoAndKeyPairs
            If Volatile.Read(Me.cancelRequested) Then
                Exit For
            End If

            currentIsoIndex += 1
            If Me.ProcessDecryption(pair, currentIsoIndex, totalIsoCount) Then
                Me.CanDeleteEncryptedISO(pair.Key)
                If keyUsage.RecordSuccess(pair.Value) Then
                    Me.CanDeleteDecryptionKey(pair.Value)
                End If
            Else
                failedDiscs += 1
            End If
            Me.UpdateProgressBar(totalIsoCount, currentIsoIndex)
        Next
        e.Cancel = Volatile.Read(Me.cancelRequested)
        e.Result = failedDiscs
    End Sub

    ''' <summary>Releases the PS3Dec file handle and reports the batch result.</summary>
    ''' <param name="sender">The completed background worker.</param>
    ''' <param name="e">The result, cancellation state or failure supplied by the worker.</param>
    Private Sub BackgroundWorker1_RunWorkerCompleted(sender As Object, e As RunWorkerCompletedEventArgs) _
    Handles BackgroundWorker1.RunWorkerCompleted

        If Me.closeAfterDecryption Then
            Me.UpdateStatus("Decryption stopped while closing the program.", writeToLogFile:=True)
        ElseIf e.Error IsNot Nothing Then
            Me.UpdateStatus("Decryption procedure failed.", writeToLogFile:=True, TraceEventType.Error)
            Form1.ShowMessageBoxInUIThread(Me, "Decryption failed", e.Error.GetBaseException().Message, MessageBoxIcon.Error)
        ElseIf e.Cancelled AndAlso Me.cancelRequested Then
            Me.UpdateStatus("Decryption procedure aborted on demand.", writeToLogFile:=False)
            Form1.ShowMessageBoxInUIThread(Me, My.Application.Info.Title, "Decryption procedure aborted on demand.", MessageBoxIcon.Information)
        ElseIf e.Cancelled Then
            Me.UpdateStatus("Decryption procedure cancelled due to an error.", writeToLogFile:=True, TraceEventType.Stop)
        ElseIf CInt(e.Result) > 0 Then
            Dim message As String = $"Decryption failed for {CInt(e.Result)} of {Me.isoAndKeyPairs.Count} matched disc(s)."
            Me.UpdateStatus(message, writeToLogFile:=True, TraceEventType.Warning)
            Form1.ShowMessageBoxInUIThread(Me, My.Application.Info.Title, message, MessageBoxIcon.Warning)
        Else
            Me.UpdateStatus("Decryption procedure completed.", writeToLogFile:=False)
            Form1.ShowMessageBoxInUIThread(Me, My.Application.Info.Title, "Decryption procedure completed.", MessageBoxIcon.Information)
        End If

        Try
            Me.ps3DecOpenHandle?.Close()
            Me.ps3DecOpenHandle = Nothing
        Catch ex As Exception
            Me.UpdateStatus($"Error releasing PS3Dec.exe file handle. Error message: {ex.Message}", writeToLogFile:=True, TraceEventType.Warning)
            ' Form1.ShowMessageBoxInUIThread(Me, "Error releasing PS3Dec.exe file handle", ex.Message, MessageBoxIcon.Warning)
        End Try

        Me.isos = Nothing
        Me.keys = Nothing
        Me.isoAndKeyPairs = Nothing
        Me.cancelRequested = False

        Me.PropertyGrid_Settings.Enabled = True
        Me.Button_StartDecryption.Enabled = True
        Me.Button_Abort.Enabled = False
        If Me.closeAfterDecryption Then
            Me.Close()
        End If
    End Sub

#End Region

#Region " Private Methods "

    ''' <summary>
    ''' Fetches the encrypted PS3 *.iso / *.zip files.
    ''' </summary>
    ''' <returns><see langword="True"/> if successful, <see langword="False"/> otherwise.</returns>
    Private Function FetchISOs() As Boolean

        Me.UpdateStatus("Fetching encrypted PS3 disc images...", writeToLogFile:=True)
        Try
            Me.isos = Form1.Settings.EncryptedPS3DiscsDir?.
                                     GetFiles("*.*", SearchOption.TopDirectoryOnly).
                                     Where(Function(x) x.Extension.Equals(".iso", StringComparison.OrdinalIgnoreCase) OrElse
                                                       x.Extension.Equals(".zip", StringComparison.OrdinalIgnoreCase))

        Catch ex As Exception
            Form1.ShowMessageBoxInUIThread(Me, "Error fetching encrypted PS3 disc images", ex.Message, MessageBoxIcon.Error)
            Return False
        End Try

        If Me.isos Is Nothing OrElse Not Me.isos.Any() Then
            Form1.ShowMessageBoxInUIThread(Me, "Error fetching encrypted PS3 disc images", $"Can't find any ISO or ZIP file in the specified directory: '{Form1.Settings.EncryptedPS3DiscsDir}'", MessageBoxIcon.Error)
            Return False
        End If

        Return True
    End Function

    ''' <summary>
    ''' Fetches the decryption key (*.dkey or *.txt) files.
    ''' </summary>
    ''' <returns><see langword="True"/> if successful, <see langword="False"/> otherwise.</returns>
    Private Function FetchDecryptionKeys() As Boolean

        Me.UpdateStatus("Fetching decryption keys...", writeToLogFile:=True)
        Try
            Me.keys = Form1.Settings.DecryptionKeysDir?.
                                     GetFiles("*.*", SearchOption.TopDirectoryOnly).
                                     Where(Function(x) x.Extension.Equals(".dkey", StringComparison.OrdinalIgnoreCase) OrElse
                                                       x.Extension.Equals(".txt", StringComparison.OrdinalIgnoreCase) OrElse
                                                       x.Extension.Equals(".zip", StringComparison.OrdinalIgnoreCase))
        Catch ex As Exception
            Form1.ShowMessageBoxInUIThread(Me, "Error fetching decryption keys", ex.Message, MessageBoxIcon.Error)
            Return False
        End Try

        If Me.keys Is Nothing OrElse Not Me.keys.Any() Then
            Form1.ShowMessageBoxInUIThread(Me, "Error fetching decryption keys", $"Can't find any decryption key files in the specified directory: {Form1.Settings.DecryptionKeysDir}", MessageBoxIcon.Error)
            Return False
        End If

        Return True
    End Function

    ''' <summary>
    ''' Creates a <see cref="Dictionary(Of FileInfo, Fileinfo)"/> with 
    ''' <see langword="Key"/> = Encrypted ISO, and <see langword="Value"/> = Decryption key. 
    ''' </summary>
    ''' <returns><see langword="True"/> if successful, <see langword="False"/> otherwise.</returns>
    Private Function BuildisoAndKeyPairs() As Boolean

        Me.UpdateStatus("Matching encrypted PS3 ISOs with decryption keys...", writeToLogFile:=True)
        Try
            Me.isoAndKeyPairs = New Dictionary(Of FileInfo, FileInfo)
            For Each iso As FileInfo In Me.isos
                Dim match As FileInfo =
                    (From dkey As FileInfo In Me.keys
                     Where Path.GetFileNameWithoutExtension(dkey.Name).Equals(Path.GetFileNameWithoutExtension(iso.Name), StringComparison.OrdinalIgnoreCase)
                    ).SingleOrDefault()

                If match IsNot Nothing Then
                    Me.isoAndKeyPairs.Add(iso, match)
                End If
            Next iso

        Catch ex As Exception
            Form1.ShowMessageBoxInUIThread(Me, "Error matching encrypted PS3 ISOs with decryption keys", ex.Message, MessageBoxIcon.Error)
            Return False
        End Try

        Dim isosCount As Integer = Me.isos.Count()
        Dim diffCount As Integer = isosCount - Me.isoAndKeyPairs.Count
        If diffCount = isosCount Then
            Form1.ShowMessageBoxInUIThread(Me, "Missing decryption key matches", $"The program could not find any matching decryption keys for the available PS3 ISOs.", MessageBoxIcon.Error)
            Return False
        ElseIf diffCount <> 0 Then
            Form1.ShowMessageBoxInUIThread(Me, "Missing decryption key matches", $"The program could not find matching decryption keys for {diffCount} out of {isosCount} PS3 ISOs.{Environment.NewLine & Environment.NewLine}The program will proceed now decrypting the remaining ISOs.", MessageBoxIcon.Warning)
        End If

        Return True
    End Function

    ''' <summary>
    ''' Validates the PS3Dec.exe file.
    ''' </summary>
    ''' <returns><see langword="True"/> if successful, <see langword="False"/> otherwise.</returns>
    Private Function ValidatePS3DecExe() As Boolean

        Me.UpdateStatus("Acquiring PS3Dec.exe file handle...", writeToLogFile:=True)
        Try
            Me.ps3DecOpenHandle = Form1.Settings.PS3DecExeFile.Open(FileMode.Open, FileAccess.Read, FileShare.Read)
        Catch ex As Exception
            Form1.ShowMessageBoxInUIThread(Me, "Error acquiring PS3Dec.exe file handle", ex.Message, MessageBoxIcon.Error)
            Return False
        End Try

        Return True
    End Function

    ''' <summary>Prepares, decrypts and publishes one disc before allowing its inputs to be deleted.</summary>
    ''' <param name="pair">The disc and its matching key file.</param>
    ''' <param name="currentIsoIndex">The one-based index of the current attempt.</param>
    ''' <param name="totalIsoCount">The total number of matched discs.</param>
    ''' <returns>True if the decrypted image was published successfully.</returns>
    Private Function ProcessDecryption(pair As KeyValuePair(Of FileInfo, FileInfo), currentIsoIndex As Integer, totalIsoCount As Integer) As Boolean
        Dim percentage As Integer = CInt(currentIsoIndex / totalIsoCount * 100)
        Dim status As String = $"{percentage}% ({currentIsoIndex}/{totalIsoCount}) | {pair.Key.Name}"
        Dim scratch As DirectoryInfo = Nothing
        Dim staging As DirectoryInfo = Nothing

        Try
            If IsZip(pair.Key) OrElse IsZip(pair.Value) Then
                scratch = Directory.CreateTempSubdirectory("PS3QDD-")
            End If

            Me.UpdateStatus($"{status} | Reading decryption key...", writeToLogFile:=True)
            Dim keyFile As FileInfo = PrepareInput(pair.Value, scratch, "key")
            Dim key As String = DecryptionFiles.ReadKey(keyFile)

            Me.UpdateStatus($"{status} | Validating encrypted PS3 ISO...", writeToLogFile:=True)
            Dim isoName As String = Nothing
            Dim isoFile As FileInfo = PrepareInput(pair.Key, scratch, "disc", isoName)
            If Not DecryptionFiles.IsPs3Iso(isoFile) Then
                Throw New InvalidDataException($"The ISO file is not a PS3 disc image: {isoName}")
            End If

            Dim outputDirectory As DirectoryInfo = Form1.Settings.OutputDir
            outputDirectory.Create()
            Dim outputPath As String = DecryptionFiles.GetOutputPath(outputDirectory, isoName)
            If Path.Exists(outputPath) Then
                Throw New IOException($"The output path already exists: {outputPath}")
            End If

            Dim size As String = Me.FormatFileSize(isoFile.Length, StrFormatByteSizeFlags.RoundToNearest)
            If GetAvailableSpace(outputDirectory) < isoFile.Length Then
                Throw New IOException($"The output volume needs {size} of free space to write the decrypted ISO.")
            End If

            staging = outputDirectory.CreateSubdirectory($".ps3qdd-{Guid.NewGuid():N}")
            Dim stagedOutput As New FileInfo(Path.Combine(staging.FullName, "disc.iso"))
            Me.UpdateStatus($"{status} | Writing decrypted PS3 ISO ({size}) to output directory...", writeToLogFile:=True)
            Me.ExecutePS3Dec(isoFile, key, stagedOutput)
            DecryptionFiles.PublishOutput(stagedOutput, outputPath)
            Me.UpdateStatus($"{status} | Decryption completed.", writeToLogFile:=True)
            Return True

        Catch ex As Exception
            Dim message As String = $"Disc: {pair.Key.FullName}{Environment.NewLine}Key file: {pair.Value.FullName}{Environment.NewLine}{ex.Message}"
            If Volatile.Read(Me.closeAfterDecryption) Then
                Form1.WriteLogEntry(TraceEventType.Warning, message)
            Else
                Form1.ShowMessageBoxInUIThread(Me, "Error decrypting PS3 ISO", message, MessageBoxIcon.Error)
            End If
            Return False

        Finally
            If staging IsNot Nothing Then
                Me.RemoveWorkingDirectory(staging)
            End If
            If scratch IsNot Nothing Then
                Me.RemoveWorkingDirectory(scratch)
            End If
        End Try
    End Function

    ''' <summary>Identifies ZIP inputs using the same extension rules as discovery.</summary>
    ''' <param name="file">The input file to identify.</param>
    ''' <returns>True if the file has a ZIP extension.</returns>
    Private Shared Function IsZip(file As FileInfo) As Boolean
        Return file.Extension.Equals(".zip", StringComparison.OrdinalIgnoreCase)
    End Function

    ''' <summary>Extracts ZIP inputs into separate disc and key directories.</summary>
    ''' <param name="file">The raw input or ZIP archive.</param>
    ''' <param name="scratch">The private workspace required for ZIP inputs.</param>
    ''' <param name="slot">The application-defined subdirectory for this input role.</param>
    ''' <param name="originalName">Receives the original file name separately from the temporary path.</param>
    ''' <returns>The raw input file or the extracted payload.</returns>
    Private Shared Function PrepareInput(file As FileInfo, scratch As DirectoryInfo, slot As String,
                                         Optional ByRef originalName As String = Nothing) As FileInfo
        If Not IsZip(file) Then
            originalName = file.Name
            Return file
        End If

        Dim destination As DirectoryInfo = scratch.CreateSubdirectory(slot)
        Return DecryptionFiles.ExtractSingleFile(file, destination, AddressOf GetAvailableSpace, originalName)
    End Function

    ''' <summary>Removes the private working directory for one disc.</summary>
    ''' <param name="directory">The operation-owned working directory to remove.</param>
    Private Sub RemoveWorkingDirectory(directory As DirectoryInfo)
        Try
            directory.Delete(recursive:=True)
        Catch ex As IOException
            Form1.WriteLogEntry(TraceEventType.Warning, $"Could not remove temporary directory '{directory.FullName}': {ex.Message}")
        Catch ex As UnauthorizedAccessException
            Form1.WriteLogEntry(TraceEventType.Warning, $"Could not remove temporary directory '{directory.FullName}': {ex.Message}")
        End Try
    End Sub

    ''' <summary>Runs PS3Dec and propagates process failures before publishing output.</summary>
    ''' <param name="isoFile">The encrypted image passed to PS3Dec.</param>
    ''' <param name="key">The hexadecimal key passed to PS3Dec.</param>
    ''' <param name="output">The path for the staged decrypted image.</param>
    ''' <exception cref="OperationCanceledException">Closing was requested before PS3Dec could start.</exception>
    ''' <exception cref="IOException">PS3Dec reported an unsuccessful exit.</exception>
    Private Sub ExecutePS3Dec(isoFile As FileInfo, key As String, output As FileInfo)
        Dim executable As String = Form1.Settings.PS3DecExeFile.FullName
        Dim compact As Boolean = Form1.Settings.CompactMode
        Dim startInfo As ProcessStartInfo
        If compact Then
            startInfo = DecryptorProcess.CreateDirectStartInfo(executable, key, isoFile.FullName, output.FullName)
        Else
            startInfo = New ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "cmd.exe")) With {
                .WindowStyle = ProcessWindowStyle.Minimized,
                .Arguments = "/D /V:OFF /S /C ""(TIMEOUT /T 1 /NOBREAK)>NUL & ""%PS3QDD_EXE%"" d key ""%PS3QDD_KEY%"" ""%PS3QDD_INPUT%"" ""%PS3QDD_OUTPUT%"""""
            }
            startInfo.Environment("PS3QDD_EXE") = executable
            startInfo.Environment("PS3QDD_KEY") = key
            startInfo.Environment("PS3QDD_INPUT") = isoFile.FullName
            startInfo.Environment("PS3QDD_OUTPUT") = output.FullName
        End If

        Using process As New Process() With {.StartInfo = startInfo}
            SyncLock Me.processLock
                If Volatile.Read(Me.closeAfterDecryption) Then
                    Throw New OperationCanceledException()
                End If
                process.Start()
                If compact Then
                    Me.ps3DecProcess = process
                Else
                    Me.cmdProcess = process
                End If
            End SyncLock

            Dim errors As String = Nothing
            Try
                If compact Then
                    errors = DecryptorProcess.ReadErrorAndWait(process)
                Else
                    Try
                        Dim window As IntPtr = DecryptorProcess.WaitForMainWindow(process, TimeSpan.FromSeconds(3))
                        If window <> IntPtr.Zero Then
                            Me.EmbedConsole(window, process.Id)
                        End If
                    Finally
                        process.WaitForExit()
                    End Try
                End If

                If process.ExitCode <> 0 Then
                    Dim message As String = $"PS3Dec.exe exited with code {process.ExitCode}."
                    If Not String.IsNullOrWhiteSpace(errors) Then
                        message &= Environment.NewLine & errors.Trim()
                    End If
                    Throw New IOException(message)
                End If
            Finally
                SyncLock Me.processLock
                    Me.cmdProcess = Nothing
                    Me.ps3DecProcess = Nothing
                End SyncLock
            End Try
        End Using
    End Sub

    ''' <summary>Attaches the console window when the system exposes its handle.</summary>
    ''' <param name="window">The borrowed handle of the child process window.</param>
    ''' <param name="processId">The identifier of the process that must own the window.</param>
    Private Sub EmbedConsole(window As IntPtr, processId As Integer)
        Dim tb As TextBox = Me.TextBox_PS3Dec_Output
        tb.Invoke(Sub()
                      tb.Enabled = False
                      tb.ResetText()
                      Try
                          Marshal.SetLastPInvokeError(0)
                          If NativeMethods.User32.SetParent(window, tb.Handle) = IntPtr.Zero Then
                              Dim errorCode As Integer = Marshal.GetLastPInvokeError()
                              If errorCode <> 0 Then
                                  Throw New Win32Exception(errorCode)
                              End If
                          End If
                          If Not NativeMethods.User32.MoveWindow(window, 0, 0, tb.Width, tb.Height, repaint:=True) Then
                              Throw New Win32Exception(Marshal.GetLastWin32Error())
                          End If
                      Catch ex As Win32Exception
                          tb.Enabled = True
                          tb.Text = $"Can't embed the CMD window for process {processId}: {ex.Message}"
                      Finally
                          NativeMethods.User32.EnableWindow(window, enable:=False)
                      End Try
                  End Sub)
    End Sub

    ''' <summary>Removes a successfully decrypted input when automatic disc deletion is enabled.</summary>
    ''' <param name="iso">The encrypted input eligible for deletion.</param>
    Private Sub CanDeleteEncryptedISO(iso As FileInfo)
        If Form1.Settings.DeleteDecryptedISOs Then
            Me.UpdateStatus($"Deleting encrypted PS3 ISO: {iso.Name}...", writeToLogFile:=True)
            Try
                iso.Delete()
            Catch ex As Exception
                Me.UpdateStatus($"Error deleting encrypted PS3 ISO. Error message: {ex.Message}", writeToLogFile:=True, TraceEventType.Warning)
                ' Form1.ShowMessageBoxInUIThread(Me, "Error deleting encrypted PS3 ISO", ex.Message, MessageBoxIcon.Warning)
            End Try
        End If
    End Sub

    ''' <summary>Removes a key after all its planned discs succeed when automatic key deletion is enabled.</summary>
    ''' <param name="key">The key file eligible for deletion.</param>
    Private Sub CanDeleteDecryptionKey(key As FileInfo)
        If Form1.Settings.DeleteKeysAfterUse Then
            Me.UpdateStatus($"Deleting decryption key: {key.Name}...", writeToLogFile:=True)
            Try
                key.Delete()
            Catch ex As Exception
                Me.UpdateStatus($"Error deleting decryption key. Error message: {ex.Message}", writeToLogFile:=True, TraceEventType.Warning)
                ' Form1.ShowMessageBoxInUIThread(Me, "Error deleting decryption key", ex.Message, MessageBoxIcon.Warning)
            End Try
        End If
    End Sub

    ''' <summary>Updates the status label on the UI thread and optionally logs the message.</summary>
    ''' <param name="statusText">The message to show.</param>
    ''' <param name="writeToLogFile">Whether to also write the message to the log.</param>
    ''' <param name="eventType">The severity recorded in the log.</param>
    Private Sub UpdateStatus(statusText As String, writeToLogFile As Boolean, Optional eventType As TraceEventType = TraceEventType.Information)
        If Me.InvokeRequired Then
            Me.Invoke(Sub() Me.ToolStripStatusLabel1.Text = statusText)
        Else
            Me.ToolStripStatusLabel1.Text = statusText
        End If
        If writeToLogFile Then
            Form1.WriteLogEntry(eventType, statusText)
        End If
    End Sub

    ''' <summary>Opens the configured log and writes its session header when logging is enabled.</summary>
    Private Sub InitializeLogger()
        If Not Form1.Settings.LogEnabled Then
            Return
        End If

        Dim writer As New StreamWriter(Form1.Settings.LogFile.FullName, append:=Form1.Settings.LogAppendMode, encoding:=Encoding.UTF8, bufferSize:=1024) With {.AutoFlush = True}
        Form1.logFileWriter = TextWriter.Synchronized(writer)
        Form1.logFileWriter.WriteLine(String.Format("          Log Date: {0}          ", Date.Now.Date.ToShortDateString()))
        Form1.logFileWriter.WriteLine("=========================================")
        Form1.logFileWriter.WriteLine()
    End Sub

    ''' <summary>Writes a timestamped entry to the active log.</summary>
    ''' <param name="eventType">The severity recorded for the entry.</param>
    ''' <param name="message">The text to record.</param>
    Private Shared Sub WriteLogEntry(eventType As TraceEventType, message As String)
        If Not Form1.Settings.LogEnabled OrElse Form1.logFileWriter Is Nothing Then
            Return
        End If

        Dim localDate As String = Date.Now.Date.ToShortDateString()
        Dim localTime As String = Date.Now.ToLongTimeString()
        Const entryFormat As String = "[{1}] | {2,-11} | {3}" ' {0}=Date, {1}=Time, {2}=Event, {3}=Message.

        Form1.logFileWriter.WriteLine(String.Format(entryFormat, localDate, localTime, eventType.ToString(), message))
    End Sub

    ''' <summary>Closes the active log and clears the session writer.</summary>
    Private Sub DeinitializeLogger()
        If Form1.logFileWriter Is Nothing Then
            Return
        End If

        Try
            Using writer As TextWriter = Form1.logFileWriter
                writer.WriteLine("End of log session.")
                writer.WriteLine()
            End Using
        Catch ex As IOException
            ' The application is closing even if the log cannot be written.
        Finally
            Form1.logFileWriter = Nothing
        End Try
    End Sub

    ''' <summary>Clears batch progress in the window and on the Windows taskbar.</summary>
    Private Sub ResetProgressBar()
        Me.UpdateProgressBar(1, 0)
        TaskbarManager.Instance.SetProgressState(TaskbarProgressBarState.Normal)
        TaskbarManager.Instance.SetProgressValue(0, 0)
    End Sub

    ''' <summary>Updates batch progress in the window and on the Windows taskbar.</summary>
    ''' <param name="maxValue">The total number of matched files.</param>
    ''' <param name="currentValue">The number of files processed so far.</param>
    Private Sub UpdateProgressBar(maxValue As Integer, currentValue As Integer)
        Me.ProgressBar_Decryption.Invoke(Sub()
                                             Me.ProgressBar_Decryption.Maximum = maxValue
                                             Me.ProgressBar_Decryption.Value = currentValue
                                         End Sub)
        TaskbarManager.Instance.SetProgressValue(currentValue, maxValue)
    End Sub

    ''' <summary>Shows a message box on the form's UI thread and records the message.</summary>
    ''' <param name="f">The owner form.</param>
    ''' <param name="title">The caption of the message box.</param>
    ''' <param name="message">The message to display.</param>
    ''' <param name="icon">The icon that indicates severity.</param>
    Friend Shared Sub ShowMessageBoxInUIThread(f As Form, title As String, message As String, icon As MessageBoxIcon)
        f.Invoke(Sub() MessageBox.Show(f, message, title, MessageBoxButtons.OK, icon))

        Select Case icon
            Case MessageBoxIcon.Error
                Form1.WriteLogEntry(TraceEventType.Critical, message)

            Case MessageBoxIcon.Warning
                Form1.WriteLogEntry(TraceEventType.Warning, message)

            Case Else
                Form1.WriteLogEntry(TraceEventType.Information, message)
        End Select
    End Sub

    ''' <summary>Persists the configured options when saving is enabled, or resets the persisted options.</summary>
    Private Sub SaveUserSettings()
        Try
            If Form1.Settings.SaveSettingsOnExit Then
                Me.UpdateStatus($"Saving user settings...", writeToLogFile:=False)
                My.Settings.EncryptedPS3DiscsDir = Form1.Settings.EncryptedPS3DiscsDir.FullName
                My.Settings.DecryptionKeysDir = Form1.Settings.DecryptionKeysDir.FullName
                My.Settings.PS3DecExePath = Form1.Settings.PS3DecExeFile.FullName
                My.Settings.OutputDir = Form1.Settings.OutputDir.FullName
                My.Settings.DeleteDecryptedISOs = Form1.Settings.DeleteDecryptedISOs
                My.Settings.DeleteKeysAfterUse = Form1.Settings.DeleteKeysAfterUse
                My.Settings.CompactMode = Form1.Settings.CompactMode
                My.Settings.RememberSizeAndPosition = Form1.Settings.RememberSizeAndPosition
                If My.Settings.RememberSizeAndPosition AndAlso Me.WindowState <> FormWindowState.Minimized Then
                    My.Settings.WindowPosition = Me.Location
                    My.Settings.WindowSize = Me.Size
                End If
                My.Settings.LogEnabled = Form1.Settings.LogEnabled
                My.Settings.LogAppendMode = Form1.Settings.LogAppendMode
                My.Settings.SaveSettingsOnExit = Form1.Settings.SaveSettingsOnExit
                My.Settings.Save()
            Else
                My.Settings.Reset()
            End If
        Catch ex As Exception
            Form1.ShowMessageBoxInUIThread(Me, My.Application.Info.Title, $"Error saving user settings: {ex.Message}", MessageBoxIcon.Error)
        End Try
    End Sub

    ''' <summary>Restores previously saved settings and optional window geometry.</summary>
    Private Sub LoadUserSettings()

        Try
            If My.Settings.SaveSettingsOnExit Then
                Me.UpdateStatus($"Loading user settings...", writeToLogFile:=False)
                Dim dirPath As String = My.Application.Info.DirectoryPath
                Form1.Settings.EncryptedPS3DiscsDir = New DirectoryInfo(My.Settings.EncryptedPS3DiscsDir.Replace(dirPath, ".", StringComparison.Ordinal))
                Form1.Settings.DecryptionKeysDir = New DirectoryInfo(My.Settings.DecryptionKeysDir.Replace(dirPath, ".", StringComparison.Ordinal))
                Form1.Settings.PS3DecExeFile = New FileInfo(My.Settings.PS3DecExePath.Replace(dirPath, ".", StringComparison.Ordinal))
                Form1.Settings.OutputDir = New DirectoryInfo(My.Settings.OutputDir.Replace(dirPath, ".", StringComparison.Ordinal))
                Form1.Settings.DeleteDecryptedISOs = My.Settings.DeleteDecryptedISOs
                Form1.Settings.DeleteKeysAfterUse = My.Settings.DeleteKeysAfterUse
                Form1.Settings.CompactMode = My.Settings.CompactMode
                Form1.Settings.RememberSizeAndPosition = My.Settings.RememberSizeAndPosition
                If Form1.Settings.RememberSizeAndPosition Then
                    Me.Location = My.Settings.WindowPosition
                    Me.Size = My.Settings.WindowSize
                End If
                Form1.Settings.LogEnabled = My.Settings.LogEnabled
                Form1.Settings.LogAppendMode = My.Settings.LogAppendMode
                Form1.Settings.SaveSettingsOnExit = My.Settings.SaveSettingsOnExit
            End If
        Catch ex As Exception
            Form1.ShowMessageBoxInUIThread(Me, My.Application.Info.Title, $"Error loading user settings: {ex.Message}", MessageBoxIcon.Error)
        End Try
    End Sub


    ''' <summary>Queries the caller's free space on the volume that contains the actual directory.</summary>
    ''' <param name="directory">The directory on the volume to query.</param>
    ''' <returns>The number of bytes available to the caller.</returns>
    ''' <exception cref="Win32Exception">The filesystem query failed.</exception>
    Private Shared Function GetAvailableSpace(directory As DirectoryInfo) As Long
        Dim available As Long
        Dim directoryPath As String = directory.FullName
        If Not Path.EndsInDirectorySeparator(directoryPath) Then
            directoryPath &= Path.DirectorySeparatorChar
        End If
        If Not GetDiskFreeSpaceEx(directoryPath, available, IntPtr.Zero, IntPtr.Zero) Then
            Throw New Win32Exception(Marshal.GetLastWin32Error())
        End If
        Return available
    End Function

    ''' <summary>Retrieves the available bytes for a directory on its containing volume.</summary>
    ''' <param name="directoryName">The directory on the volume to query.</param>
    ''' <param name="availableBytes">Receives the number of bytes available to the caller.</param>
    ''' <param name="totalBytes">An optional pointer to receive the total number of bytes.</param>
    ''' <param name="totalFreeBytes">An optional pointer to receive the total number of free bytes.</param>
    ''' <returns>True when the query succeeds.</returns>
    <DllImport("kernel32.dll", EntryPoint:="GetDiskFreeSpaceExW", CharSet:=CharSet.Unicode, ExactSpelling:=True, SetLastError:=True)>
    Private Shared Function GetDiskFreeSpaceEx(directoryName As String, ByRef availableBytes As Long,
                                               totalBytes As IntPtr, totalFreeBytes As IntPtr) As <MarshalAs(UnmanagedType.Bool)> Boolean
    End Function

    ''' <summary>Formats a byte count with the Windows Shell's human-readable size format.</summary>
    ''' <param name="bytes">The nonnegative byte count to format.</param>
    ''' <param name="flags">The rounding or truncation rule used for the displayed digits.</param>
    ''' <returns>The formatted size string.</returns>
    Private Function FormatFileSize(bytes As Long, flags As StrFormatByteSizeFlags) As String

        Dim buffer As New StringBuilder(16)
        Dim result As Integer = NativeMethods.StrFormatByteSizeEx(CULng(bytes), flags, buffer, CUInt(buffer.Capacity))
        If result <> 0 Then ' HResult.S_OK
            Marshal.ThrowExceptionForHR(result)
        End If

        Return buffer.ToString()

    End Function

#End Region

End Class
