Option Strict On
Option Explicit On
Option Infer Off

Imports System.ComponentModel
Imports System.Drawing.Design
Imports System.IO

''' <summary>Edits a directory setting with the Windows folder picker.</summary>
Friend Class FolderDialogEditor : Inherits UITypeEditor

    ''' <summary>Initializes a new instance of the <see cref="FolderDialogEditor"/> class.</summary>
    Public Sub New()
        MyBase.New()
    End Sub

    ''' <summary>Identifies the editor as modal.</summary>
    ''' <param name="context">The property context supplied by the settings grid.</param>
    ''' <returns>The modal editor style.</returns>
    Public Overrides Function GetEditStyle(context As ITypeDescriptorContext) As UITypeEditorEditStyle
        Return UITypeEditorEditStyle.Modal
    End Function

    ''' <summary>Shows the folder picker and returns the selected directory in the same representation as the current value.</summary>
    ''' <param name="context">The property context supplied by the settings grid.</param>
    ''' <param name="provider">The service provider supplied by the host.</param>
    ''' <param name="value">The current property value.</param>
    ''' <returns>The selected directory, or the original value if the dialog was canceled.</returns>
    Public Overrides Function EditValue(context As ITypeDescriptorContext, provider As IServiceProvider, value As Object) As Object

        Dim dlg As New FolderBrowserDialog With {
            .AutoUpgradeEnabled = True,
            .Description = "Select a directory...",
            .ShowNewFolderButton = True
        }

        If dlg.ShowDialog() = DialogResult.OK Then
#Disable Warning IDE0046 ' Convert to conditional expression
            If TypeOf value Is DirectoryInfo Then
                Return New DirectoryInfo(dlg.SelectedPath)
            Else
                Return dlg.SelectedPath
            End If
#Enable Warning IDE0046 ' Convert to conditional expression

        Else
            Return value

        End If

        Return MyBase.EditValue(context, provider, value)
    End Function

End Class
