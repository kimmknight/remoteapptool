Imports System.Drawing
Imports System.Windows.Forms

Module DpiHelper
    Public Function Scale(control As Control, valueAt96Dpi As Integer) As Integer
        Dim dpi = control.DeviceDpi
        If dpi <= 0 Then dpi = 96
        Return CInt(valueAt96Dpi * (dpi / 96.0F))
    End Function

    Public Function ScaleSize(control As Control, widthAt96Dpi As Integer, heightAt96Dpi As Integer) As Size
        Return New Size(Scale(control, widthAt96Dpi), Scale(control, heightAt96Dpi))
    End Function

    ' Call once after InitializeComponent, while ToolStrip image sizes are still in logical pixels.
    Public Sub ConfigureDpiScaling(form As Form)
        ConfigureToolStrips(form, form)
    End Sub

    Private Sub ConfigureToolStrips(form As Form, parent As Control)
        For Each child As Control In parent.Controls
            Dim strip = TryCast(child, ToolStrip)
            If strip IsNot Nothing Then
                If TypeOf strip Is MenuStrip AndAlso Not strip.AutoSize Then
                    strip.AutoSize = True
                End If
                Dim logicalSize = strip.ImageScalingSize
                Dim updateImageSize As EventHandler =
                    Sub(sender, e)
                        strip.ImageScalingSize = ScaleSize(strip, logicalSize.Width, logicalSize.Height)
                    End Sub

                If form.IsHandleCreated Then
                    updateImageSize(form, EventArgs.Empty)
                Else
                    AddHandler form.Load, updateImageSize
                End If
                AddHandler strip.DpiChangedAfterParent, updateImageSize
            End If

            ConfigureToolStrips(form, child)
        Next
    End Sub
End Module
