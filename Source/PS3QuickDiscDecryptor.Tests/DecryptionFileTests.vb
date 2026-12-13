Option Strict On
Option Explicit On
Option Infer Off

Imports System.Buffers.Binary
Imports System.IO
Imports System.IO.Compression
Imports System.Text

Imports DiscUtils.Iso9660

Imports PS3QuickDiscDecryptor.Core

Imports Xunit

''' <summary>Exercises malformed and conflicting files through the same code used by the application.</summary>
<Trait("Category", "General")>
Public NotInheritable Class DecryptionFileTests
    Implements IDisposable

    ''' <summary>The inert hexadecimal text used by validation fixtures.</summary>
    Private Const SampleKey As String = "0123456789abcdefABCDEF0123456789"
    ''' <summary>The private directory for one instance of the test fixture.</summary>
    Private ReadOnly workspace As DirectoryInfo = Directory.CreateTempSubdirectory("PS3QDD-tests-")

    ''' <summary>Verifies that invalid key text is rejected.</summary>
    ''' <param name="key">The malformed text supplied to the key reader.</param>
    <Theory>
    <InlineData("")>
    <InlineData("  ")>
    <InlineData("0123456789abcdefABCDEF012345678")>
    <InlineData("0123456789abcdefABCDEF01234567890")>
    <InlineData("0123456789abcdefABCDEF012345678G")>
    <InlineData("０123456789abcdefABCDEF0123456789")>
    <InlineData("0123456789abcdef BCDEF0123456789")>
    <InlineData("0x0123456789abcdefABCDEF01234567")>
    Public Sub ReadKeyRejectsInvalidLengthAndNonAsciiHex(key As String)
        Dim input As FileInfo = Me.WriteText("bad.dkey", key)
        Assert.Throws(Of InvalidDataException)(Function() DecryptionFiles.ReadKey(input))
    End Sub

    ''' <summary>Verifies that extra data is rejected even when it follows more than one read buffer of whitespace.</summary>
    <Fact>
    Public Sub ReadKeyRejectsDataAfterTrailingWhitespaceAcrossBuffers()
        Dim input As FileInfo = Me.WriteText("extra-data.dkey", SampleKey & New String(" "c, 5000) & "A")
        Assert.Throws(Of InvalidDataException)(Function() DecryptionFiles.ReadKey(input))
    End Sub

    ''' <summary>Verifies that a supported byte-order mark and surrounding whitespace are accepted.</summary>
    <Fact>
    Public Sub ReadKeyPreservesBomAndPaddingCompatibilityForExistingFiles()
        Dim input As New FileInfo(Path.Combine(Me.workspace.FullName, "legacy.dkey"))
        File.WriteAllText(input.FullName, vbCrLf & vbTab & SampleKey & " " & vbCrLf, Encoding.Unicode)
        Assert.Equal(SampleKey, DecryptionFiles.ReadKey(input))
    End Sub

    ''' <summary>Verifies that only the expected root directory satisfies image validation.</summary>
    ''' <param name="entryPath">The ISO entry path used in the fixture.</param>
    ''' <param name="expected">Whether the assembled image should pass validation.</param>
    <Theory>
    <InlineData("PS3_GAME/CHILD/PAYLOAD.BIN", True)>
    <InlineData("PS3_GAME_EXTRA/PAYLOAD.BIN", False)>
    <InlineData("NESTED/PS3_GAME/PAYLOAD.BIN", False)>
    <InlineData("PS3_GAME", False)>
    Public Sub IsoValidationRequiresAnExactRootDirectory(entryPath As String, expected As Boolean)
        Dim input As New FileInfo(Path.Combine(Me.workspace.FullName, "synthetic.iso"))
        Dim builder As New CDBuilder()
        builder.AddFile(entryPath.Replace("/"c, "\"c), {CByte(0)})
        builder.Build(input.FullName)
        Assert.Equal(expected, DecryptionFiles.IsPs3Iso(input))
    End Sub

    ''' <summary>Verifies that validation faults release the input stream.</summary>
    <Fact>
    Public Sub TruncatedIsoThrowsAndDoesNotKeepTheInputOpen()
        Dim input As FileInfo = Me.WriteText("truncated.iso", "CD001")
        Assert.ThrowsAny(Of IOException)(Function() DecryptionFiles.IsPs3Iso(input))
        Using exclusive As FileStream = input.Open(FileMode.Open, FileAccess.ReadWrite, FileShare.None)
            Assert.Equal(5L, exclusive.Length)
        End Using
    End Sub

    ''' <summary>Verifies that archives with an invalid file count are rejected.</summary>
    ''' <param name="payloadCount">The number of entries to add to the fixture.</param>
    <Theory>
    <InlineData(0)>
    <InlineData(2)>
    Public Sub ZipRequiresExactlyOnePayload(payloadCount As Integer)
        Dim input As New FileInfo(Path.Combine(Me.workspace.FullName, "input.zip"))
        Using archive As ZipArchive = ZipFile.Open(input.FullName, ZipArchiveMode.Create)
            archive.CreateEntry("nested/")
            For index As Integer = 1 To payloadCount
                AddPayload(archive, $"nested/disc-{index}.iso", 5)
            Next
        End Using

        Dim target As New DirectoryInfo(Path.Combine(Me.workspace.FullName, "disc"))
        Assert.Throws(Of InvalidDataException)(Function() DecryptionFiles.ExtractSingleFile(input, target, Function(directory) Long.MaxValue))
        Assert.False(Directory.Exists(target.FullName))
    End Sub

    ''' <summary>Verifies that malformed archive headers leave no extracted payload.</summary>
    <Fact>
    Public Sub CorruptZipFailsBeforeCreatingAnyOutput()
        Dim input As FileInfo = Me.WriteText("not-an-archive.zip", "invalid ZIP")
        Dim target As New DirectoryInfo(Path.Combine(Me.workspace.FullName, "disc"))
        Assert.Throws(Of InvalidDataException)(Function() DecryptionFiles.ExtractSingleFile(input, target, Function(directory) Long.MaxValue))
        Assert.False(Directory.Exists(target.FullName))
    End Sub

    ''' <summary>Verifies uniform filename validation across platforms.</summary>
    ''' <param name="entryName">The invalid Windows file name stored as ZIP metadata.</param>
    <Theory>
    <InlineData("AUX.iso")>
    <InlineData("COM¹.dkey")>
    <InlineData("disc.iso:stream")>
    <InlineData("disc.iso ")>
    <InlineData("disc.iso.")>
    <InlineData("disc?.iso")>
    Public Sub ZipRejectsInvalidWindowsFileNamesOnEveryPlatform(entryName As String)
        Dim input As FileInfo = Me.WriteZip(entryName, 1)
        Dim target As New DirectoryInfo(Path.Combine(Me.workspace.FullName, "disc"))
        Assert.Throws(Of InvalidDataException)(Function() DecryptionFiles.ExtractSingleFile(input, target, Function(directory) Long.MaxValue))
        Assert.False(Directory.Exists(target.FullName))
    End Sub

    ''' <summary>Verifies that the space check uses the uncompressed payload length.</summary>
    <Fact>
    Public Sub ZipChecksTheUncompressedLengthBeforeCreatingAnyOutput()
        Const payloadSize As Integer = 262144
        Dim input As FileInfo = Me.WriteZip("disc.iso", payloadSize)
        Dim target As New DirectoryInfo(Path.Combine(Me.workspace.FullName, "disc"))
        Assert.True(input.Length < payloadSize - 1)

        Assert.Throws(Of IOException)(Function() DecryptionFiles.ExtractSingleFile(input, target, Function(directory) payloadSize - 1))
        Assert.False(Directory.Exists(target.FullName))
    End Sub

    ''' <summary>Verifies that an inconsistent uncompressed length is rejected.</summary>
    ''' <param name="sizeDelta">The amount added to the recorded size.</param>
    <Theory>
    <InlineData(-1)>
    <InlineData(1)>
    Public Sub ZipRejectsAnUncompressedSizeThatDisagreesWithThePayload(sizeDelta As Integer)
        Const payloadSize As Integer = 65536
        Dim input As FileInfo = Me.WriteZip("disc.iso", payloadSize)
        Dim bytes As Byte() = File.ReadAllBytes(input.FullName)
        Dim sizeField As Integer = GetZipCentralDirectoryOffset(bytes) + 24
        BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(sizeField, 4), payloadSize + sizeDelta)
        File.WriteAllBytes(input.FullName, bytes)

        Dim target As New DirectoryInfo(Path.Combine(Me.workspace.FullName, "disc"))
        Assert.Throws(Of InvalidDataException)(Function() DecryptionFiles.ExtractSingleFile(input, target, Function(directory) Long.MaxValue))
        Assert.True(New FileInfo(Path.Combine(target.FullName, "payload")).Length <= payloadSize + sizeDelta)
    End Sub

    ''' <summary>Verifies that extraction detects a mismatched checksum independently of payload length.</summary>
    <Fact>
    Public Sub ZipRejectsAnInvalidCrcEvenWhenThePayloadLengthMatches()
        Dim input As FileInfo = Me.WriteZip("disc.iso", 512)
        Dim bytes As Byte() = File.ReadAllBytes(input.FullName)
        Dim crcField As Integer = GetZipCentralDirectoryOffset(bytes) + 16
        bytes(crcField) = bytes(crcField) Xor CByte(1)
        File.WriteAllBytes(input.FullName, bytes)

        Dim target As New DirectoryInfo(Path.Combine(Me.workspace.FullName, "disc"))
        Assert.Throws(Of InvalidDataException)(Function() DecryptionFiles.ExtractSingleFile(input, target, Function(directory) Long.MaxValue))
    End Sub

    ''' <summary>Verifies private extraction and acceptance when the available space exactly matches the payload length.</summary>
    <Fact>
    Public Sub ZipPathCannotEscapeItsPrivateDirectoryAndExactFreeSpaceIsAccepted()
        Dim input As FileInfo = Me.WriteZip("..\../disc.iso", 512)
        Dim target As New DirectoryInfo(Path.Combine(Me.workspace.FullName, "disc"))
        Dim outside As FileInfo = Me.WriteText("disc.iso", "Keep this file.")

        Dim originalName As String = Nothing
        Dim extracted As FileInfo = DecryptionFiles.ExtractSingleFile(input, target, Function(directory) 512, originalName)
        Assert.Equal(Path.Combine(target.FullName, "payload"), extracted.FullName)
        Assert.False(File.Exists(Path.Combine(target.FullName, originalName)))
        Assert.Equal("disc.iso", originalName)
        Assert.Equal(outside.FullName, DecryptionFiles.GetOutputPath(Me.workspace, originalName))
        Assert.Equal(512L, extracted.Length)
        Assert.Equal("Keep this file.", File.ReadAllText(outside.FullName))
    End Sub

    ''' <summary>Verifies that extraction refuses to overwrite a file at the temporary path.</summary>
    <Fact>
    Public Sub ZipDoesNotOverwriteAnExistingTemporaryPayload()
        Dim input As FileInfo = Me.WriteZip("disc.iso", 512)
        Dim existing As FileInfo = Me.WriteText("payload", "Keep this file.")
        Assert.Throws(Of IOException)(Function() DecryptionFiles.ExtractSingleFile(input, Me.workspace, Function(directory) Long.MaxValue))
        Assert.Equal("Keep this file.", File.ReadAllText(existing.FullName))
    End Sub

    ''' <summary>Verifies that output names must identify a direct child of the configured directory.</summary>
    ''' <param name="fileName">The invalid proposed output name.</param>
    <Theory>
    <InlineData("../disc.iso")>
    <InlineData("folder\disc.iso")>
    <InlineData("C:disc.iso")>
    Public Sub FinalOutputRejectsNamesThatAreNotASingleLeaf(fileName As String)
        Assert.Throws(Of InvalidDataException)(Function() DecryptionFiles.GetOutputPath(Me.workspace, fileName))
    End Sub

    ''' <summary>Verifies that publication requires a nonempty staged result.</summary>
    ''' <param name="createEmptyFile">Whether to create an empty stage instead of leaving it missing.</param>
    <Theory>
    <InlineData(False)>
    <InlineData(True)>
    Public Sub PublishingRefusesMissingOrEmptyProcessOutput(createEmptyFile As Boolean)
        Dim staged As New FileInfo(Path.Combine(Me.workspace.FullName, "staged.iso"))
        If createEmptyFile Then
            File.WriteAllBytes(staged.FullName, Array.Empty(Of Byte)())
        End If
        Dim destination As String = Path.Combine(Me.workspace.FullName, "disc.iso")

        Assert.Throws(Of IOException)(Sub() DecryptionFiles.PublishOutput(staged, destination))
        Assert.False(File.Exists(destination))
    End Sub

    ''' <summary>Verifies that publication does not overwrite an existing destination.</summary>
    <Fact>
    Public Sub PublishingCannotOverwriteAnInputOrAConcurrentResultsFile()
        Dim staged As FileInfo = Me.WriteText("staged.iso", "Decrypted payload")
        Dim destination As FileInfo = Me.WriteText("disc.iso", "Original payload")

        Assert.Throws(Of IOException)(Sub() DecryptionFiles.PublishOutput(staged, destination.FullName))
        Assert.Equal("Original payload", File.ReadAllText(destination.FullName))
    End Sub

    ''' <summary>Verifies that every planned use must succeed before a shared key is eligible for deletion.</summary>
    <Fact>
    Public Sub SharedKeyCannotBeDeletedAfterOnlyOneOfItsPlannedUsesSucceeds()
        Dim sharedKey As New FileInfo(Path.Combine(Me.workspace.FullName, "shared.dkey"))
        Dim unrelatedKey As New FileInfo(Path.Combine(Me.workspace.FullName, "other.dkey"))
        Dim usage As New KeyUsage({sharedKey, sharedKey, unrelatedKey})

        Assert.False(usage.RecordSuccess(sharedKey))
        Assert.True(usage.RecordSuccess(unrelatedKey))
        Assert.True(usage.RecordSuccess(sharedKey))
    End Sub

    ''' <summary>Writes text to a fixture file.</summary>
    ''' <param name="name">The file name under the test workspace.</param>
    ''' <param name="content">The text to write.</param>
    ''' <returns>The written fixture.</returns>
    Private Function WriteText(name As String, content As String) As FileInfo
        Dim file As New FileInfo(Path.Combine(Me.workspace.FullName, name))
        System.IO.File.WriteAllText(file.FullName, content)
        Return file
    End Function

    ''' <summary>Creates a ZIP archive with one payload.</summary>
    ''' <param name="entryName">The entry name stored in the archive.</param>
    ''' <param name="payloadSize">The payload size in bytes.</param>
    ''' <returns>The created archive.</returns>
    Private Function WriteZip(entryName As String, payloadSize As Integer) As FileInfo
        Dim file As New FileInfo(Path.Combine(Me.workspace.FullName, "input.zip"))
        Using archive As ZipArchive = ZipFile.Open(file.FullName, ZipArchiveMode.Create)
            AddPayload(archive, entryName, payloadSize)
        End Using
        Return file
    End Function

    ''' <summary>Writes a synthetic payload to a ZIP entry.</summary>
    ''' <param name="archive">The archive receiving the payload.</param>
    ''' <param name="name">The name of the new entry.</param>
    ''' <param name="size">The number of bytes to write.</param>
    Private Shared Sub AddPayload(archive As ZipArchive, name As String, size As Integer)
        Using output As Stream = archive.CreateEntry(name, CompressionLevel.Optimal).Open()
            Dim bytes(size - 1) As Byte
            output.Write(bytes)
        End Using
    End Sub

    ''' <summary>Locates the central directory entry in the small test archive.</summary>
    ''' <param name="bytes">The bytes of the synthetic ZIP archive.</param>
    ''' <returns>The offset of the directory entry.</returns>
    Private Shared Function GetZipCentralDirectoryOffset(bytes As Byte()) As Integer
        Const endRecordLength As Integer = 22
        Return BinaryPrimitives.ReadInt32LittleEndian(bytes.AsSpan(bytes.Length - endRecordLength + 16, 4))
    End Function

    ''' <summary>Deletes the private test workspace after the test completes.</summary>
    Public Sub Dispose() Implements IDisposable.Dispose
        Me.workspace.Delete(recursive:=True)
    End Sub

End Class
