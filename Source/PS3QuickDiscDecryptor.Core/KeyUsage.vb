Option Strict On
Option Explicit On
Option Infer Off

Imports System.IO

''' <summary>Tracks the planned discs that must succeed before a shared key can be deleted.</summary>
Public NotInheritable Class KeyUsage

    ''' <summary>The outstanding successful uses required for each planned key.</summary>
    Private ReadOnly remainingUses As New Dictionary(Of FileInfo, Integer)()

    ''' <summary>Initializes a new instance of the <see cref="KeyUsage"/> class.</summary>
    ''' <param name="keys">The planned key uses, including repeated uses of the same file.</param>
    Public Sub New(keys As IEnumerable(Of FileInfo))
        For Each key As FileInfo In keys
            Dim count As Integer
            Me.remainingUses.TryGetValue(key, count)
            Me.remainingUses(key) = count + 1
        Next
    End Sub

    ''' <summary>Records a successful decryption and indicates whether the key has no pending uses.</summary>
    ''' <param name="key">The planned key used by the successfully processed disc.</param>
    ''' <returns>True when the last planned use of the key has succeeded.</returns>
    Public Function RecordSuccess(key As FileInfo) As Boolean
        Dim remaining As Integer = Me.remainingUses(key) - 1
        Me.remainingUses(key) = remaining
        Return remaining = 0
    End Function

End Class
