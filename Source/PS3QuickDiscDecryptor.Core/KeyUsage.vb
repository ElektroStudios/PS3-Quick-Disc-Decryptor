Option Strict On
Option Explicit On
Option Infer Off

Imports System.IO

''' <summary>Tracks the planned discs that must succeed before a shared key can be deleted.</summary>
Friend NotInheritable Class KeyUsage

    Private ReadOnly remainingUses As New Dictionary(Of FileInfo, Integer)()

    ''' <summary>Counts all planned uses, including discs that may fail or be skipped on cancellation.</summary>
    Friend Sub New(keys As IEnumerable(Of FileInfo))
        For Each key As FileInfo In keys
            Dim count As Integer
            Me.remainingUses.TryGetValue(key, count)
            Me.remainingUses(key) = count + 1
        Next
    End Sub

    ''' <summary>Records a successful decryption and indicates whether the key has no pending uses.</summary>
    Friend Function RecordSuccess(key As FileInfo) As Boolean
        Dim remaining As Integer = Me.remainingUses(key) - 1
        Me.remainingUses(key) = remaining
        Return remaining = 0
    End Function

End Class
