Option Strict On
Option Explicit On
Option Infer Off

Imports System.IO
Imports System.IO.Compression
Imports System.IO.Hashing
Imports System.Text

Imports DiscUtils.Iso9660

''' <summary>Validates and prepares disc and key files for PS3Dec.</summary>
Public Module DecryptionFiles

    ''' <summary>Reads a 16-byte key represented by 32 ASCII hexadecimal digits.</summary>
    ''' <param name="file">The file containing the key text.</param>
    ''' <returns>The 32 hexadecimal characters from the file.</returns>
    ''' <exception cref="InvalidDataException">The file does not contain exactly 32 hexadecimal characters apart from surrounding whitespace.</exception>
    Public Function ReadKey(file As FileInfo) As String
        Const keyLength As Integer = 32
        Dim key As New StringBuilder(keyLength)

        Using reader As New StreamReader(file.FullName, Encoding.Default)
            Dim value As Integer = reader.Read()
            While value <> -1 AndAlso Char.IsWhiteSpace(ChrW(value))
                value = reader.Read()
            End While

            While key.Length < keyLength
                If value = -1 OrElse Char.IsWhiteSpace(ChrW(value)) Then
                    Throw New InvalidDataException("A decryption key must contain exactly 32 hexadecimal digits.")
                End If
                If Not Char.IsAsciiHexDigit(ChrW(value)) Then
                    Throw New InvalidDataException("A decryption key must contain only ASCII hexadecimal digits.")
                End If
                key.Append(ChrW(value))
                value = reader.Read()
            End While

            While value <> -1
                If Not Char.IsWhiteSpace(ChrW(value)) Then
                    Throw New InvalidDataException("Unexpected data after the 32 hexadecimal digits of the decryption key.")
                End If
                value = reader.Read()
            End While
        End Using

        Return key.ToString()
    End Function

    ''' <summary>Checks the logical block size and required root directory of an ISO image.</summary>
    ''' <param name="file">The ISO image to inspect.</param>
    ''' <returns>True if the image has the expected block size and PS3_GAME root directory.</returns>
    Public Function IsPs3Iso(file As FileInfo) As Boolean
        Using stream As FileStream = file.OpenRead(),
              image As New CDReader(stream, joliet:=False)
            Return image.ClusterSize = 2048 AndAlso
                   image.Root.GetDirectories("PS3_GAME", SearchOption.TopDirectoryOnly).Length <> 0
        End Using
    End Function

    ''' <summary>Extracts the sole ZIP payload under a fixed name and returns the original leaf as metadata.</summary>
    ''' <param name="file">The ZIP archive to read.</param>
    ''' <param name="destination">The private directory for the temporary payload.</param>
    ''' <param name="getAvailableSpace">Gets the available bytes on the destination volume.</param>
    ''' <param name="originalName">Receives the validated original entry name on success.</param>
    ''' <returns>The payload written under an application-controlled temporary name.</returns>
    ''' <exception cref="InvalidDataException">The archive does not contain one valid payload or its integrity check fails.</exception>
    ''' <exception cref="IOException">The destination has insufficient space or cannot be written safely.</exception>
    Public Function ExtractSingleFile(file As FileInfo, destination As DirectoryInfo,
                                      getAvailableSpace As Func(Of DirectoryInfo, Long),
                                      Optional ByRef originalName As String = Nothing) As FileInfo
        Using archive As ZipArchive = ZipFile.OpenRead(file.FullName)
            Dim payload As ZipArchiveEntry = Nothing
            Dim fileName As String = Nothing
            For Each entry As ZipArchiveEntry In archive.Entries
                Dim name As String = entry.FullName.Replace("\"c, "/"c)
                If name.EndsWith("/"c) AndAlso entry.Length = 0 Then
                    Continue For
                End If
                If payload IsNot Nothing Then
                    Throw New InvalidDataException("The ZIP archive contains more than one file.")
                End If
                payload = entry
                fileName = name.Substring(name.LastIndexOf("/"c) + 1)
            Next
            If payload Is Nothing Then
                Throw New InvalidDataException("The ZIP archive contains no files.")
            End If

            ValidateArchiveFileName(fileName)
            Dim length As Long = payload.Length
            If length < 0 Then
                Throw New InvalidDataException("The ZIP entry reports an invalid uncompressed size.")
            End If
            If getAvailableSpace(destination) < length Then
                Throw New IOException($"The temporary drive needs {length:N0} bytes of free space to extract the ZIP archive.")
            End If

            destination.Create()
            Dim extracted As New FileInfo(Path.Combine(destination.FullName, "payload"))
            Using input As Stream = payload.Open(),
                  output As FileStream = extracted.Open(FileMode.CreateNew, FileAccess.Write, FileShare.None)
                CopyZipPayload(input, output, length, payload.Crc32)
            End Using
            originalName = fileName
            Return extracted
        End Using
    End Function

    ''' <summary>Rejects names that cannot safely identify a regular file on Windows.</summary>
    ''' <param name="fileName">The file name to validate.</param>
    ''' <exception cref="InvalidDataException">The name contains invalid characters or identifies a reserved Windows device.</exception>
    Private Sub ValidateArchiveFileName(fileName As String)
        Const invalidCharacters As String = "<>:""/\|?*"
        If fileName.Length = 0 OrElse fileName.EndsWith("."c) OrElse fileName.EndsWith(" "c) Then
            Throw New InvalidDataException("The ZIP entry has an invalid file name.")
        End If
        For Each character As Char In fileName
            If AscW(character) >= 0 AndAlso AscW(character) < 32 OrElse invalidCharacters.Contains(character) Then
                Throw New InvalidDataException("The ZIP entry has an invalid file name.")
            End If
        Next

        Dim dotIndex As Integer = fileName.IndexOf("."c)
        Dim baseName As String = If(dotIndex < 0, fileName, fileName.Substring(0, dotIndex)).TrimEnd(" "c)
        Select Case baseName.ToUpperInvariant()
            Case "CON", "PRN", "AUX", "NUL", "CONIN$", "CONOUT$"
                Throw New InvalidDataException("The ZIP entry uses a reserved device name.")
        End Select
        If baseName.Length = 4 AndAlso "123456789¹²³".Contains(baseName(3)) AndAlso
           (baseName.StartsWith("COM", StringComparison.OrdinalIgnoreCase) OrElse
            baseName.StartsWith("LPT", StringComparison.OrdinalIgnoreCase)) Then
            Throw New InvalidDataException("The ZIP entry uses a reserved device name.")
        End If
    End Sub

    ''' <summary>Copies the declared payload length and verifies its CRC before use.</summary>
    ''' <param name="input">The decompressed entry stream.</param>
    ''' <param name="output">The stream that receives the payload.</param>
    ''' <param name="length">The expected number of uncompressed bytes.</param>
    ''' <param name="expectedCrc">The CRC-32 value recorded in the archive.</param>
    ''' <exception cref="InvalidDataException">The stream length or computed CRC differs from the expected value.</exception>
    Private Sub CopyZipPayload(input As Stream, output As Stream, length As Long, expectedCrc As UInteger)
        Dim buffer(81919) As Byte
        Dim checksum As New Crc32()
        Dim remaining As Long = length
        While remaining > 0
            Dim read As Integer = input.Read(buffer, 0, CInt(Math.Min(remaining, buffer.Length)))
            If read = 0 Then
                Throw New InvalidDataException("The ZIP entry ended before its declared uncompressed size.")
            End If
            checksum.Append(buffer.AsSpan(0, read))
            output.Write(buffer, 0, read)
            remaining -= read
        End While
        If input.ReadByte() <> -1 Then
            Throw New InvalidDataException("The ZIP entry exceeds its declared uncompressed size.")
        End If
        If checksum.GetCurrentHashAsUInt32() <> expectedCrc Then
            Throw New InvalidDataException("The ZIP entry failed its CRC check.")
        End If
    End Sub

    ''' <summary>Resolves a validated output name to a direct child of the configured output directory.</summary>
    ''' <param name="directory">The destination directory for published images.</param>
    ''' <param name="fileName">The proposed output file name.</param>
    ''' <returns>The full path of a direct child in the destination directory.</returns>
    ''' <exception cref="InvalidDataException">The file name is invalid or does not resolve to a direct child.</exception>
    Public Function GetOutputPath(directory As DirectoryInfo, fileName As String) As String
        ValidateArchiveFileName(fileName)
        Dim parent As String = Path.TrimEndingDirectorySeparator(directory.FullName)
        Dim candidate As String = Path.GetFullPath(Path.Combine(parent, fileName))
        If Not String.Equals(Path.GetDirectoryName(candidate), parent, StringComparison.Ordinal) Then
            Throw New InvalidDataException("The decrypted file must be written in the configured output directory.")
        End If
        Return candidate
    End Function

    ''' <summary>Publishes a nonempty result without overwriting an existing file.</summary>
    ''' <param name="staged">The staged process output.</param>
    ''' <param name="destination">The final path, which must be unoccupied.</param>
    ''' <exception cref="IOException">The staged output is missing or empty, or the final file cannot be moved without overwriting.</exception>
    Public Sub PublishOutput(staged As FileInfo, destination As String)
        staged.Refresh()
        If Not staged.Exists OrElse staged.Length = 0 Then
            Throw New IOException("PS3Dec.exe did not produce a nonempty decrypted ISO.")
        End If
        File.Move(staged.FullName, destination)
    End Sub

End Module
