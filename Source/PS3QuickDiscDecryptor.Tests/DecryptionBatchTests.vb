#Region " Option Statements "

Option Strict On
Option Explicit On
Option Infer Off

#End Region

#Region " Imports "

Imports System.IO
Imports System.IO.Compression
Imports System.Threading

Imports DiscUtils.Iso9660

Imports PS3QuickDiscDecryptor.Core

Imports Xunit

#End Region

#Region " DecryptionBatchTests "

''' <summary>Exercises the portable batch with temporary inert inputs and a fake tool.</summary>
Public NotInheritable Class DecryptionBatchTests

    ''' <summary>Publishes an archived ISO under its logical name and cleans opted-in originals.</summary>
    <Fact>
    Public Sub BatchPublishesArchiveAndCleansOriginalsAfterSuccess()
        Dim root As DirectoryInfo = Directory.CreateTempSubdirectory("PS3QDD-test-")
        Try
            Dim images As DirectoryInfo = root.CreateSubdirectory("images")
            Dim keys As DirectoryInfo = root.CreateSubdirectory("keys")
            Dim output As DirectoryInfo = root.CreateSubdirectory("output")
            Dim image As String = BuildImage(root, "fixture.iso")
            Dim archivePath As String = Path.Combine(images.FullName, "DISC.ZIP")
            Using archive As ZipArchive = ZipFile.Open(archivePath, ZipArchiveMode.Create)
                archive.CreateEntryFromFile(image, "nested/Disc.iso")
            End Using
            Dim key As String = WriteKey(keys, "disc.TXT")
            Dim existing As String = Path.Combine(output.FullName, "sentinel.iso")
            File.WriteAllText(existing, "original")

            Dim result As (Matched As Integer, Failed As Integer) =
                RunBatch(images, keys, output, AddressOf CopyImage, CancellationToken.None, CancellationToken.None)

            Assert.Equal((1, 0), result)
            Assert.True(Enumerable.SequenceEqual(Of Byte)(File.ReadAllBytes(image), File.ReadAllBytes(Path.Combine(output.FullName, "Disc.iso"))))
            Assert.Equal("original", File.ReadAllText(existing))
            Assert.False(File.Exists(archivePath))
            Assert.False(File.Exists(key))
            Assert.Equal(0, output.GetDirectories().Length)
        Finally
            root.Delete(recursive:=True)
        End Try
    End Sub

    ''' <summary>Reports unmatched discs before processing and reserves batch warnings for processing failures.</summary>
    <Fact>
    Public Sub MissingKeysAreReportedBeforeAnyDiscIsProcessed()
        Dim root As DirectoryInfo = Directory.CreateTempSubdirectory("PS3QDD-test-")
        Try
            Dim images As DirectoryInfo = root.CreateSubdirectory("images")
            Dim keys As DirectoryInfo = root.CreateSubdirectory("keys")
            Dim output As DirectoryInfo = root.CreateSubdirectory("output")
            BuildImage(images, "matched.iso")
            BuildImage(images, "unmatched.iso")
            WriteKey(keys, "matched.txt")
            Dim notices As New List(Of String)()
            Dim warnings As New List(Of String)()

            Dim result As (Matched As Integer, Failed As Integer) =
                DecryptionBatch.Run(images, keys, output, False, False,
                                    Function(directory As DirectoryInfo) Long.MaxValue,
                                    Sub(input As FileInfo, key As String, staged As FileInfo)
                                        Assert.Equal("matched.iso", input.Name)
                                        Assert.Contains("No matching decryption key for 1 of 2 disc(s)", Assert.Single(notices), StringComparison.Ordinal)
                                        CopyImage(input, key, staged)
                                    End Sub,
                                    Sub(message As String) Return, AddressOf warnings.Add,
                                    Sub(total As Integer, done As Integer) Return, AddressOf notices.Add,
                                    CancellationToken.None, CancellationToken.None)

            Assert.Equal((1, 0), result)
            Assert.Empty(warnings)
            Assert.Equal("matched.iso", Assert.Single(output.GetFiles()).Name)
        Finally
            root.Delete(recursive:=True)
        End Try
    End Sub

    ''' <summary>Finishes the active disc after Abort and keeps the remaining inputs.</summary>
    <Fact>
    Public Sub AbortFinishesCurrentDiscAndRetainsOtherInputs()
        Dim root As DirectoryInfo = Directory.CreateTempSubdirectory("PS3QDD-test-")
        Try
            Using abort As New CancellationTokenSource()
                Dim images As DirectoryInfo = root.CreateSubdirectory("images")
                Dim keys As DirectoryInfo = root.CreateSubdirectory("keys")
                Dim output As DirectoryInfo = root.CreateSubdirectory("output")
                BuildImage(images, "a.iso")
                Dim pending As String = BuildImage(images, "b.iso")
                WriteKey(keys, "a.txt")
                Dim pendingKey As String = WriteKey(keys, "b.txt")
                Dim result As (Matched As Integer, Failed As Integer) =
                    RunBatch(images, keys, output,
                             Sub(input As FileInfo, key As String, staged As FileInfo)
                                 CopyImage(input, key, staged)
                                 abort.Cancel()
                             End Sub, abort.Token, CancellationToken.None)

                Assert.Equal((2, 0), result)
                Assert.Equal("a.iso", Assert.Single(output.GetFiles()).Name)
                Assert.True(File.Exists(pending))
                Assert.True(File.Exists(pendingKey))
            End Using
        Finally
            root.Delete(recursive:=True)
        End Try
    End Sub

    ''' <summary>Discards staged output and keeps sources when close interrupts before publication.</summary>
    <Fact>
    Public Sub ClosingDiscardsStagingAndKeepsOriginals()
        Dim root As DirectoryInfo = Directory.CreateTempSubdirectory("PS3QDD-test-")
        Try
            Using stopping As New CancellationTokenSource()
                Dim images As DirectoryInfo = root.CreateSubdirectory("images")
                Dim keys As DirectoryInfo = root.CreateSubdirectory("keys")
                Dim output As DirectoryInfo = root.CreateSubdirectory("output")
                Dim inputPath As String = BuildImage(images, "a.iso")
                Dim keyPath As String = WriteKey(keys, "a.txt")

                Assert.Throws(Of OperationCanceledException)(
                    Sub()
                        RunBatch(images, keys, output,
                                 Sub(input As FileInfo, key As String, staged As FileInfo)
                                     CopyImage(input, key, staged)
                                     stopping.Cancel()
                                 End Sub, CancellationToken.None, stopping.Token)
                    End Sub)

                Assert.Equal(0, output.GetFileSystemInfos().Length)
                Assert.True(File.Exists(inputPath))
                Assert.True(File.Exists(keyPath))
            End Using
        Finally
            root.Delete(recursive:=True)
        End Try
    End Sub

    ''' <summary>Preserves the destination and inputs if a file already has the final name.</summary>
    <Fact>
    Public Sub ExistingOutputPreventsToolLaunchAndInputCleanup()
        Dim root As DirectoryInfo = Directory.CreateTempSubdirectory("PS3QDD-test-")
        Try
            Dim images As DirectoryInfo = root.CreateSubdirectory("images")
            Dim keys As DirectoryInfo = root.CreateSubdirectory("keys")
            Dim output As DirectoryInfo = root.CreateSubdirectory("output")
            Dim imagePath As String = BuildImage(images, "disc.iso")
            Dim keyPath As String = WriteKey(keys, "disc.dkey")
            Dim destination As String = Path.Combine(output.FullName, "disc.iso")
            File.WriteAllText(destination, "existing output")
            Dim warnings As New List(Of String)()

            Dim result As (Matched As Integer, Failed As Integer) =
                DecryptionBatch.Run(images, keys, output, True, True,
                                    Function(directory As DirectoryInfo) Long.MaxValue,
                                    Sub(input As FileInfo, key As String, staged As FileInfo)
                                        Throw New InvalidOperationException("The tool should not be launched.")
                                    End Sub,
                                    Sub(message As String) Return, AddressOf warnings.Add,
                                    Sub(total As Integer, done As Integer) Return,
                                    CancellationToken.None, CancellationToken.None)

            Assert.Equal((1, 1), result)
            Assert.Equal("existing output", File.ReadAllText(destination))
            Assert.True(File.Exists(imagePath))
            Assert.True(File.Exists(keyPath))
            Assert.Equal(0, output.GetDirectories().Length)
            Dim expected As String = String.Join(Environment.NewLine,
                                                 "Could not decrypt: disc.iso",
                                                 "Reason: The output path already exists.",
                                                 $"Output: {destination}",
                                                 $"Disc image: {imagePath}",
                                                 $"Key file: {keyPath}")
            Assert.Equal(expected, Assert.Single(warnings))
        Finally
            root.Delete(recursive:=True)
        End Try
    End Sub

    ''' <summary>Rejects two companion files with the same disc name before launching the tool.</summary>
    <Fact>
    Public Sub AmbiguousKeysPreventToolLaunchAndInputCleanup()
        Dim root As DirectoryInfo = Directory.CreateTempSubdirectory("PS3QDD-test-")
        Try
            Dim images As DirectoryInfo = root.CreateSubdirectory("images")
            Dim keys As DirectoryInfo = root.CreateSubdirectory("keys")
            Dim output As DirectoryInfo = root.CreateSubdirectory("output")
            Dim imagePath As String = BuildImage(images, "disc.iso")
            Dim firstKey As String = WriteKey(keys, "disc.dkey")
            Dim secondKey As String = WriteKey(keys, "DISC.txt")

            Dim failure As InvalidDataException = Assert.Throws(Of InvalidDataException)(
                Sub()
                    RunBatch(images, keys, output,
                             Sub(input As FileInfo, key As String, staged As FileInfo)
                                 Throw New InvalidOperationException("The tool should not be launched.")
                             End Sub, CancellationToken.None, CancellationToken.None)
                End Sub)

            Assert.Contains("More than one decryption key", failure.Message, StringComparison.Ordinal)
            Assert.True(File.Exists(imagePath))
            Assert.True(File.Exists(firstKey))
            Assert.True(File.Exists(secondKey))
            Assert.Equal(0, output.GetFileSystemInfos().Length)
        Finally
            root.Delete(recursive:=True)
        End Try
    End Sub

    ''' <summary>Verifies that missing batch arguments are rejected before any batch work starts.</summary>
    ''' <param name="missing">The required argument to omit.</param>
    <Theory>
    <InlineData("images")>
    <InlineData("keys")>
    <InlineData("output")>
    <InlineData("availableSpace")>
    <InlineData("execute")>
    <InlineData("status")>
    <InlineData("warning")>
    <InlineData("progress")>
    Public Sub MissingArgumentsFailBeforeStartingBatch(missing As String)
        Dim directory As New DirectoryInfo(Path.GetTempPath())
        Dim availableSpace As Func(Of DirectoryInfo, Long) = Function(path As DirectoryInfo) Long.MaxValue
        Dim execute As Action(Of FileInfo, String, FileInfo) = AddressOf CopyImage
        Dim status As Action(Of String) =
            Sub(message As String)
                Throw New InvalidOperationException("The batch must not start with a missing argument.")
            End Sub
        Dim warning As Action(Of String) = Sub(message As String) Return
        Dim progress As Action(Of Integer, Integer) = Sub(total As Integer, done As Integer) Return

        Dim failure As ArgumentNullException = Assert.Throws(Of ArgumentNullException)(
            Sub()
                DecryptionBatch.Run(If(missing.Equals("images", StringComparison.Ordinal), Nothing, directory),
                                    If(missing.Equals("keys", StringComparison.Ordinal), Nothing, directory),
                                    If(missing.Equals("output", StringComparison.Ordinal), Nothing, directory),
                                    False, False,
                                    If(missing.Equals("availableSpace", StringComparison.Ordinal), Nothing, availableSpace),
                                    If(missing.Equals("execute", StringComparison.Ordinal), Nothing, execute),
                                    If(missing.Equals("status", StringComparison.Ordinal), Nothing, status),
                                    If(missing.Equals("warning", StringComparison.Ordinal), Nothing, warning),
                                    If(missing.Equals("progress", StringComparison.Ordinal), Nothing, progress),
                                    CancellationToken.None, CancellationToken.None)
            End Sub)

        Assert.Equal(missing, failure.ParamName)
    End Sub

    ''' <summary>Builds a structurally valid synthetic disc in the requested directory.</summary>
    ''' <param name="directory">The directory for the fixture image.</param>
    ''' <param name="name">The file name for the fixture.</param>
    ''' <returns>The full path of the synthetic ISO image.</returns>
    Private Shared Function BuildImage(directory As DirectoryInfo, name As String) As String
        Dim pathName As String = Path.Combine(directory.FullName, name)
        Dim builder As New CDBuilder()
        builder.AddFile("PS3_GAME\FIXTURE.BIN", {CByte(0), CByte(1)})
        builder.Build(pathName)
        Return pathName
    End Function

    ''' <summary>Writes an inert hexadecimal placeholder for format validation.</summary>
    ''' <param name="directory">The directory for the fixture key.</param>
    ''' <param name="name">The file name for the fixture.</param>
    ''' <returns>The full path of the placeholder key.</returns>
    Private Shared Function WriteKey(directory As DirectoryInfo, name As String) As String
        Dim pathName As String = Path.Combine(directory.FullName, name)
        File.WriteAllText(pathName, New String("0"c, 32))
        Return pathName
    End Function

    ''' <summary>Simulates successful tool output using the original fixture bytes.</summary>
    ''' <param name="input">The source fixture.</param>
    ''' <param name="key">The unused placeholder key supplied by the batch.</param>
    ''' <param name="staged">The staged destination for the copied image.</param>
    Private Shared Sub CopyImage(input As FileInfo, key As String, staged As FileInfo)
        File.Copy(input.FullName, staged.FullName)
    End Sub

    ''' <summary>Runs the production batch with fixture-specific dependencies.</summary>
    ''' <param name="images">The fixture disc directory.</param>
    ''' <param name="keys">The fixture key directory.</param>
    ''' <param name="output">The fixture output directory.</param>
    ''' <param name="execute">The simulated external decryption operation.</param>
    ''' <param name="abort">Requests that the current disc finish before the batch stops.</param>
    ''' <param name="stopping">Requests immediate interruption.</param>
    ''' <returns>The matched and failed counts reported by the batch.</returns>
    Private Shared Function RunBatch(images As DirectoryInfo, keys As DirectoryInfo, output As DirectoryInfo,
                                     execute As Action(Of FileInfo, String, FileInfo),
                                     abort As CancellationToken, stopping As CancellationToken) As (Matched As Integer, Failed As Integer)
        Return DecryptionBatch.Run(images, keys, output, True, True,
                                   Function(directory As DirectoryInfo) Long.MaxValue,
                                   execute, Sub(message As String) Return,
                                   Sub(message As String) Throw New InvalidOperationException(message),
                                   Sub(total As Integer, done As Integer) Return, abort, stopping)
    End Function

End Class

#End Region
