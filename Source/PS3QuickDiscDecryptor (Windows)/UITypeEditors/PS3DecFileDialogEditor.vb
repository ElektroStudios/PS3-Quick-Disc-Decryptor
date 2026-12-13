Option Strict On
Option Explicit On
Option Infer Off

Imports System.ComponentModel
Imports System.Drawing.Design
Imports System.IO

''' <summary>Edits the PS3Dec executable setting with the Windows file picker.</summary>
Friend NotInheritable Class PS3DecFileDialogEditor : Inherits UITypeEditor

    ''' <summary>Initializes a new instance of the <see cref="PS3DecFileDialogEditor"/> class.</summary>
    Public Sub New()
        MyBase.New()
    End Sub

    ''' <summary>Identifies the editor as modal.</summary>
    ''' <param name="context">The property context supplied by the settings grid.</param>
    ''' <returns>The modal editor style.</returns>
    Public Overrides Function GetEditStyle(context As ITypeDescriptorContext) As UITypeEditorEditStyle
        Return UITypeEditorEditStyle.Modal
    End Function

    ''' <summary>Shows the executable picker and returns the selected file.</summary>
    ''' <param name="context">The property context supplied by the settings grid.</param>
    ''' <param name="provider">The service provider supplied by the host.</param>
    ''' <param name="value">The current property value.</param>
    ''' <returns>The selected file, or the base editor result if the dialog was canceled.</returns>
    Public Overrides Function EditValue(context As ITypeDescriptorContext, provider As IServiceProvider, value As Object) As Object

        Using dlg As New OpenFileDialog() With {
            .Title = "Select the 'PS3Dec.exe' executable file...",
            .AutoUpgradeEnabled = True,
            .DereferenceLinks = True,
            .RestoreDirectory = True,
            .ShowHelp = False,
            .Multiselect = False,
            .Filter = "|PS3Dec.exe"
        }

            If dlg.ShowDialog() = DialogResult.OK Then
#Disable Warning IDE0046 ' Convert to conditional expression
                If TypeOf value Is FileInfo Then
                    Return New FileInfo(dlg.FileName)
                Else
                    Return dlg.FileName
                End If
#Enable Warning IDE0046 ' Convert to conditional expression
            End If
        End Using

        Return MyBase.EditValue(context, provider, value)

    End Function

End Class
