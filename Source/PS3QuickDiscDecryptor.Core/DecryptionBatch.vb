#Region " Option Statements "

Option Strict On
Option Explicit On
Option Infer Off

#End Region

#Region " Imports "

Imports System.IO

#End Region

#Region " DecryptionBatch "

''' <summary>Processes the matching discs in a batch without requiring a desktop framework.</summary>
Public Module DecryptionBatch

    ''' <summary>Finds inputs and returns the numbers of matched and failed discs.</summary>
    ''' <param name="images">The directory containing the input disc images.</param>
    ''' <param name="keys">The directory containing the key files.</param>
    ''' <param name="output">The destination directory for published images.</param>
    ''' <param name="deleteImages">Whether to delete each successfully processed disc input.</param>
    ''' <param name="deleteKeys">Whether to delete a key once every disc that uses it succeeds.</param>
    ''' <param name="availableSpace">Gets the number of available bytes on the volume containing a directory.</param>
    ''' <param name="execute">Invokes PS3Dec for the input image, key text and staged output, and throws on failure.</param>
    ''' <param name="status">Reports the operation currently in progress.</param>
    ''' <param name="warning">Reports nonfatal validation, decryption and cleanup failures.</param>
    ''' <param name="progress">Reports the matched count and the number of attempted discs.</param>
    ''' <param name="abort">Requests that the batch stop after the current disc.</param>
    ''' <param name="stopNow">Requests immediate interruption, such as when closing the application.</param>
    ''' <returns>The number of matched discs and the number of failed attempts.</returns>
    ''' <exception cref="ArgumentNullException">A required directory or callback is null.</exception>
    ''' <exception cref="InvalidDataException">No supported inputs or matches were found, or a disc matches multiple keys.</exception>
    ''' <exception cref="OperationCanceledException">Immediate interruption was requested.</exception>
    Public Function Run(images As DirectoryInfo, keys As DirectoryInfo, output As DirectoryInfo,
                        deleteImages As Boolean, deleteKeys As Boolean, availableSpace As Func(Of DirectoryInfo, Long),
                        execute As Action(Of FileInfo, String, FileInfo), status As Action(Of String),
                        warning As Action(Of String), progress As Action(Of Integer, Integer),
                        abort As Threading.CancellationToken, stopNow As Threading.CancellationToken) As (Matched As Integer, Failed As Integer)
        Return Run(images, keys, output, deleteImages, deleteKeys, availableSpace, execute, status, warning, progress,
                   warning, abort, stopNow)
    End Function

    ''' <summary>Finds inputs and returns the numbers of matched and failed discs.</summary>
    ''' <param name="images">The directory containing the input disc images.</param>
    ''' <param name="keys">The directory containing the key files.</param>
    ''' <param name="output">The destination directory for published images.</param>
    ''' <param name="deleteImages">Whether to delete each successfully processed disc input.</param>
    ''' <param name="deleteKeys">Whether to delete a key once every disc that uses it succeeds.</param>
    ''' <param name="availableSpace">Gets the number of available bytes on the volume containing a directory.</param>
    ''' <param name="execute">Invokes PS3Dec for the input image, key text and staged output, and throws on failure.</param>
    ''' <param name="status">Reports the operation currently in progress.</param>
    ''' <param name="warning">Reports nonfatal validation, decryption and cleanup failures.</param>
    ''' <param name="progress">Reports the matched count and the number of attempted discs.</param>
    ''' <param name="missingKeys">Reports partial matches before processing the first disc.</param>
    ''' <param name="abort">Requests that the batch stop after the current disc.</param>
    ''' <param name="stopNow">Requests immediate interruption, such as when closing the application.</param>
    ''' <returns>The number of matched discs and the number of failed attempts.</returns>
    ''' <exception cref="ArgumentNullException">A required directory or callback is null.</exception>
    ''' <exception cref="InvalidDataException">No supported inputs or matches were found, or a disc matches multiple keys.</exception>
    ''' <exception cref="OperationCanceledException">Immediate interruption was requested.</exception>
    Public Function Run(images As DirectoryInfo, keys As DirectoryInfo, output As DirectoryInfo,
                        deleteImages As Boolean, deleteKeys As Boolean, availableSpace As Func(Of DirectoryInfo, Long),
                        execute As Action(Of FileInfo, String, FileInfo), status As Action(Of String),
                        warning As Action(Of String), progress As Action(Of Integer, Integer),
                        missingKeys As Action(Of String), abort As Threading.CancellationToken, stopNow As Threading.CancellationToken) As (Matched As Integer, Failed As Integer)
        ArgumentNullException.ThrowIfNull(images)
        ArgumentNullException.ThrowIfNull(keys)
        ArgumentNullException.ThrowIfNull(output)
        ArgumentNullException.ThrowIfNull(availableSpace)
        ArgumentNullException.ThrowIfNull(execute)
        ArgumentNullException.ThrowIfNull(status)
        ArgumentNullException.ThrowIfNull(warning)
        ArgumentNullException.ThrowIfNull(progress)
        ArgumentNullException.ThrowIfNull(missingKeys)
        stopNow.ThrowIfCancellationRequested()
        status("Fetching encrypted PS3 disc images...")
        Dim discs As List(Of FileInfo) = FindInputs(images, ".iso")
        status("Fetching decryption keys...")
        Dim keyFiles As List(Of FileInfo) = FindInputs(keys, ".dkey", ".txt")
        status("Matching encrypted PS3 discs with decryption keys...")

        Dim keysByName As New Dictionary(Of String, List(Of FileInfo))(StringComparer.OrdinalIgnoreCase)
        For Each key As FileInfo In keyFiles
            Dim name As String = Path.GetFileNameWithoutExtension(key.Name)
            Dim matches As List(Of FileInfo) = Nothing
            If Not keysByName.TryGetValue(name, matches) Then
                matches = New List(Of FileInfo)()
                keysByName.Add(name, matches)
            End If
            matches.Add(key)
        Next

        Dim pairs As New List(Of (Disc As FileInfo, Key As FileInfo))()
        Dim usedKeys As New List(Of FileInfo)()
        For Each disc As FileInfo In discs
            Dim matches As List(Of FileInfo) = Nothing
            If keysByName.TryGetValue(Path.GetFileNameWithoutExtension(disc.Name), matches) Then
                If matches.Count <> 1 Then
                    Throw New InvalidDataException($"More than one decryption key matches '{disc.Name}'.")
                End If
                pairs.Add((disc, matches(0)))
                usedKeys.Add(matches(0))
            End If
        Next
        If pairs.Count = 0 Then
            Throw New InvalidDataException("No disc images have matching decryption keys.")
        End If
        If discs.Count <> pairs.Count Then
            missingKeys($"No matching decryption key for {discs.Count - pairs.Count} of {discs.Count} disc(s). The remaining discs will be processed.")
        End If

        Dim keyUsage As New KeyUsage(usedKeys)
        Dim failed As Integer = 0
        Dim completed As Integer = 0
        progress(pairs.Count, completed)
        For Each pair As (Disc As FileInfo, Key As FileInfo) In pairs
            stopNow.ThrowIfCancellationRequested()
            If abort.IsCancellationRequested Then
                Exit For
            End If

            Dim prefix As String = $"{CInt((completed + 1) / pairs.Count * 100)}% ({completed + 1}/{pairs.Count}) | {pair.Disc.Name}"
            Try
                ProcessDisc(pair.Disc, pair.Key, output, availableSpace, execute, status, warning, prefix, stopNow)
                status($"{prefix} | Decryption completed.")
                If deleteImages Then
                    RemoveInput(pair.Disc, warning)
                End If
                If keyUsage.RecordSuccess(pair.Key) AndAlso deleteKeys Then
                    RemoveInput(pair.Key, warning)
                End If
            Catch ex As Exception When TypeOf ex Is IOException OrElse TypeOf ex Is UnauthorizedAccessException OrElse
                                       TypeOf ex Is InvalidDataException OrElse TypeOf ex Is ComponentModel.Win32Exception
                stopNow.ThrowIfCancellationRequested()
                warning(String.Join(Environment.NewLine,
                                    $"Could not decrypt: {pair.Disc.Name}",
                                    $"Reason: {ex.Message}",
                                    $"Disc image: {pair.Disc.FullName}",
                                    $"Key file: {pair.Key.FullName}"))
                failed += 1
            End Try
            completed += 1
            progress(pairs.Count, completed)
        Next

        Return (pairs.Count, failed)
    End Function

    ''' <summary>Finds top-level ZIP files and files with the requested raw extensions.</summary>
    ''' <param name="directory">The directory to enumerate without descending into subdirectories.</param>
    ''' <param name="extensions">The raw extensions accepted in addition to ZIP.</param>
    ''' <returns>The candidate files in ordinal name order.</returns>
    ''' <exception cref="InvalidDataException">No supported files were found.</exception>
    Private Function FindInputs(directory As DirectoryInfo, ParamArray extensions As String()) As List(Of FileInfo)
        Dim accepted As New HashSet(Of String)(extensions, StringComparer.OrdinalIgnoreCase) From {".zip"}
        Dim files As New List(Of FileInfo)()
        For Each file As FileInfo In directory.EnumerateFiles()
#If DEBUG Then
            Threading.Thread.CurrentThread.Join(0) ' Pumps pending messages to prevent ContextSwitchDeadlock during long-running file system enumerations.
#End If
            If accepted.Contains(file.Extension) Then
                files.Add(file)
            End If
        Next
        If files.Count = 0 Then
            Throw New InvalidDataException($"No supported input files were found in '{directory.FullName}'.")
        End If
        files.Sort(Function(left As FileInfo, right As FileInfo) StringComparer.Ordinal.Compare(left.Name, right.Name))
        Return files
    End Function

    ''' <summary>Prepares one matched pair and publishes its output without overwriting existing files.</summary>
    ''' <param name="disc">The encrypted disc image or ZIP archive.</param>
    ''' <param name="keyFile">The companion key file or ZIP archive.</param>
    ''' <param name="output">The destination directory for the decrypted image.</param>
    ''' <param name="availableSpace">Gets the available bytes for a directory.</param>
    ''' <param name="execute">Invokes the external tool and throws on failure.</param>
    ''' <param name="status">Reports progress for the disc.</param>
    ''' <param name="warning">Reports cleanup problems.</param>
    ''' <param name="prefix">The status prefix identifying the current disc and its position in the batch.</param>
    ''' <param name="stopNow">Requests immediate interruption before starting or publishing the result.</param>
    ''' <exception cref="InvalidDataException">An input archive, key or disc image is invalid.</exception>
    ''' <exception cref="IOException">The result cannot be staged or published safely.</exception>
    ''' <exception cref="OperationCanceledException">Immediate interruption was requested.</exception>
    Private Sub ProcessDisc(disc As FileInfo, keyFile As FileInfo, output As DirectoryInfo,
                            availableSpace As Func(Of DirectoryInfo, Long),
                            execute As Action(Of FileInfo, String, FileInfo), status As Action(Of String),
                            warning As Action(Of String), prefix As String, stopNow As Threading.CancellationToken)
        Dim scratch As DirectoryInfo = Nothing
        Dim stage As DirectoryInfo = Nothing
        Try
            If IsZip(disc) OrElse IsZip(keyFile) Then
                scratch = Directory.CreateTempSubdirectory("PS3QDD-")
            End If

            status($"{prefix} | Reading decryption key...")
            Dim unused As String = Nothing
            Dim key As String = DecryptionFiles.ReadKey(PrepareInput(keyFile, scratch, "key", availableSpace, unused))
            status($"{prefix} | Validating encrypted PS3 ISO...")
            Dim name As String = Nothing
            Dim input As FileInfo = PrepareInput(disc, scratch, "disc", availableSpace, name)
            If Not DecryptionFiles.IsPs3Iso(input) Then
                Throw New InvalidDataException($"The ISO file is not a PS3 disc image: {name}")
            End If

            stopNow.ThrowIfCancellationRequested()
            output.Create()
            EnsureRegularDirectory(output)
            Dim outputPath As String = DecryptionFiles.GetOutputPath(output, name)
            If Path.Exists(outputPath) Then
                Throw New IOException($"The output path already exists.{Environment.NewLine}Output: {outputPath}")
            End If
            Dim size As String = $"{input.Length / (1024.0 * 1024.0):N2} MiB"
            If availableSpace(output) < input.Length Then
                Throw New IOException($"The output volume needs {size} of free space to write the decrypted ISO.")
            End If

            stage = output.CreateSubdirectory($".ps3qdd-{Guid.NewGuid():N}")
            Dim staged As New FileInfo(Path.Combine(stage.FullName, "disc.iso"))
            status($"{prefix} | Writing decrypted PS3 ISO ({size})...")
            execute(input, key, staged)
            stopNow.ThrowIfCancellationRequested()
            EnsureRegularDirectory(output)
            EnsureRegularDirectory(stage)
            If File.GetAttributes(staged.FullName).HasFlag(FileAttributes.ReparsePoint) Then
                Throw New IOException("PS3Dec returned a symbolic link as its output.")
            End If
            DecryptionFiles.PublishOutput(staged, outputPath)
        Finally
            If stage IsNot Nothing Then
                RemoveWorkingDirectory(stage, warning)
            End If
            If scratch IsNot Nothing Then
                RemoveWorkingDirectory(scratch, warning)
            End If
        End Try
    End Sub

    ''' <summary>Checks whether the input extension identifies a ZIP archive.</summary>
    ''' <param name="file">The input file.</param>
    ''' <returns>Whether the input has a ZIP extension.</returns>
    Private Function IsZip(file As FileInfo) As Boolean
        Return file.Extension.Equals(".zip", StringComparison.OrdinalIgnoreCase)
    End Function

    ''' <summary>Extracts ZIP inputs under a fixed file name, retaining the original leaf separately.</summary>
    ''' <param name="file">The raw input file or ZIP archive.</param>
    ''' <param name="scratch">The private working directory, required only for a ZIP input.</param>
    ''' <param name="slot">The application-defined subdirectory for this input role.</param>
    ''' <param name="availableSpace">Gets the available bytes on the volume containing a directory.</param>
    ''' <param name="name">Receives the original file name, independently of the temporary path.</param>
    ''' <returns>The raw input file or the extracted payload.</returns>
    Private Function PrepareInput(file As FileInfo, scratch As DirectoryInfo, slot As String,
                                  availableSpace As Func(Of DirectoryInfo, Long), ByRef name As String) As FileInfo
        If Not IsZip(file) Then
            name = file.Name
            Return file
        End If

        Return DecryptionFiles.ExtractSingleFile(file, scratch.CreateSubdirectory(slot), availableSpace, name)
    End Function

    ''' <summary>Removes an operation-owned directory and reports cleanup failures.</summary>
    ''' <param name="directory">The operation-owned working directory to remove.</param>
    ''' <param name="warning">Receives cleanup warnings.</param>
    Private Sub RemoveWorkingDirectory(directory As DirectoryInfo, warning As Action(Of String))
        Try
            EnsureRegularDirectory(directory)
            directory.Delete(recursive:=True)
        Catch ex As Exception When TypeOf ex Is IOException OrElse TypeOf ex Is UnauthorizedAccessException
            warning($"Could not remove temporary directory '{directory.FullName}'. {ex.Message}")
        End Try
    End Sub

    ''' <summary>Rejects unexpected links before writing or deleting through a directory.</summary>
    ''' <param name="directory">The directory to check.</param>
    ''' <exception cref="IOException">A checked directory is missing or is a link.</exception>
    Private Sub EnsureRegularDirectory(directory As DirectoryInfo)
        directory.Refresh()
        If Not directory.Exists OrElse directory.Attributes.HasFlag(FileAttributes.ReparsePoint) Then
            Throw New IOException($"The path is missing or is not a regular directory: '{directory.FullName}'.")
        End If
    End Sub

    ''' <summary>Deletes an opted-in input only if it still matches the enumerated snapshot.</summary>
    ''' <param name="snapshot">The input file snapshot recorded at discovery.</param>
    ''' <param name="warning">Reports a replacement or deletion failure.</param>
    Private Sub RemoveInput(snapshot As FileInfo, warning As Action(Of String))
        Try
            Dim current As New FileInfo(snapshot.FullName)
            If current.Attributes.HasFlag(FileAttributes.ReparsePoint) OrElse
               snapshot.Length <> current.Length OrElse snapshot.LastWriteTimeUtc <> current.LastWriteTimeUtc OrElse
               snapshot.CreationTimeUtc <> current.CreationTimeUtc Then
                Throw New IOException("The input changed after the batch started.")
            End If
            current.Delete()
        Catch ex As Exception When TypeOf ex Is IOException OrElse TypeOf ex Is UnauthorizedAccessException
            warning($"Could not delete '{snapshot.FullName}'. {ex.Message}")
        End Try
    End Sub

End Module

#End Region
