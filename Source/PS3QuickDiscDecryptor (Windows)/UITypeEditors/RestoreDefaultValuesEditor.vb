Option Strict On
Option Explicit On
Option Infer Off

Imports System.ComponentModel
Imports System.Drawing.Design

''' <summary>Exposes the restore-defaults action in the Windows settings grid.</summary>
Friend NotInheritable Class RestoreDefaultValuesEditor : Inherits UITypeEditor

    ''' <summary>Initializes a new instance of the <see cref="RestoreDefaultValuesEditor"/> class.</summary>
    Public Sub New()
        MyBase.New()
    End Sub

    ''' <summary>Identifies the editor as modal.</summary>
    ''' <param name="context">The property context supplied by the settings grid.</param>
    ''' <returns>The modal editor style.</returns>
    Public Overrides Function GetEditStyle(context As ITypeDescriptorContext) As UITypeEditorEditStyle
        Return UITypeEditorEditStyle.Modal
    End Function

    ''' <summary>Restores the defaults and refreshes the settings grid.</summary>
    ''' <param name="context">The property context supplied by the settings grid.</param>
    ''' <param name="provider">The service provider supplied by the host.</param>
    ''' <param name="value">The current property value.</param>
    ''' <returns>The value returned by the base editor after the settings are reset.</returns>
    Public Overrides Function EditValue(context As ITypeDescriptorContext, provider As IServiceProvider, value As Object) As Object
        Form1.Settings.SetDefaultValues()
        Form1.PropertyGrid_Settings.Refresh()
        Form1.ShowMessageBoxInUIThread(Form1, My.Application.Info.Title, "The default values for the program settings have been restored.", MessageBoxIcon.Information)
        Return MyBase.EditValue(context, provider, value)
    End Function

End Class