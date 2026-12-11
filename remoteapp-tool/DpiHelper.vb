Imports System.Collections.Generic
Imports System.Drawing
Imports System.Drawing.Drawing2D
Imports System.Reflection
Imports System.Runtime.CompilerServices
Imports System.Windows.Forms

Module DpiHelper
    Private ReadOnly ConfiguredForms As New ConditionalWeakTable(Of Form, Object)

    Public Function Scale(control As Control, valueAt96Dpi As Integer) As Integer
        Dim dpi = control.DeviceDpi
        If dpi <= 0 Then dpi = 96
        Return CInt(Math.Round(valueAt96Dpi * (dpi / 96.0F)))
    End Function

    Public Function ScaleSize(control As Control, widthAt96Dpi As Integer, heightAt96Dpi As Integer) As Size
        Return New Size(Scale(control, widthAt96Dpi), Scale(control, heightAt96Dpi))
    End Function

    ' Idempotent per-form High-DPI and Windows 11 visual polish setup.
    ' Safe to call from Form.Load or Localization.Apply; executes once per form instance.
    Public Sub ConfigureDpiScaling(form As Form)
        Dim dummy As Object = Nothing
        If ConfiguredForms.TryGetValue(form, dummy) Then Return
        ConfiguredForms.Add(form, New Object())

        ' Prevent fixed 96-DPI MaximumSize height (e.g. RemoteAppEditWindow) from clamping at >100% DPI.
        If form.DeviceDpi > 96 AndAlso form.MaximumSize <> Size.Empty Then
            Dim maxW As Integer = If(form.MaximumSize.Width > 0, Math.Max(form.MaximumSize.Width, Scale(form, form.MaximumSize.Width)), 0)
            Dim maxH As Integer = If(form.MaximumSize.Height > 0, Math.Max(form.MaximumSize.Height, Scale(form, form.MaximumSize.Height)), 0)
            form.MaximumSize = New Size(maxW, maxH)
        End If

        ScaleImageLists(form)
        ConfigureControls(form, form)
    End Sub

    Private Sub ScaleImageLists(form As Form)
        Dim dpi = form.DeviceDpi
        If dpi <= 96 Then Return

        Dim scaledLists As New HashSet(Of ImageList)
        For Each field As FieldInfo In form.GetType().GetFields(BindingFlags.Instance Or BindingFlags.Public Or BindingFlags.NonPublic)
            If GetType(ImageList).IsAssignableFrom(field.FieldType) Then
                Dim imgList = TryCast(field.GetValue(form), ImageList)
                If imgList IsNot Nothing AndAlso Not scaledLists.Contains(imgList) Then
                    scaledLists.Add(imgList)
                    RescaleImageList(form, imgList)
                End If
            End If
        Next

        If scaledLists.Count > 0 Then
            RefreshImageListConsumers(form, scaledLists)
        End If
    End Sub

    Private Sub RescaleImageList(form As Form, imgList As ImageList)
        Dim origSize As Size = imgList.ImageSize
        Dim targetSize As Size = ScaleSize(form, origSize.Width, origSize.Height)
        If targetSize = origSize Then Return

        ' Capture originals (bitmaps + keys) before changing ImageSize, which clears ImageList.Images.
        Dim snapshots As New List(Of Tuple(Of String, Bitmap))
        For i As Integer = 0 To imgList.Images.Count - 1
            Dim key As String = imgList.Images.Keys(i)
            Dim src As Image = imgList.Images(i)
            Dim scaled As New Bitmap(targetSize.Width, targetSize.Height, Imaging.PixelFormat.Format32bppArgb)
            Using g As Graphics = Graphics.FromImage(scaled)
                g.InterpolationMode = InterpolationMode.HighQualityBicubic
                g.SmoothingMode = SmoothingMode.HighQuality
                g.PixelOffsetMode = PixelOffsetMode.HighQuality
                g.CompositingQuality = CompositingQuality.HighQuality
                g.DrawImage(src, New Rectangle(0, 0, targetSize.Width, targetSize.Height))
            End Using
            snapshots.Add(Tuple.Create(key, scaled))
        Next

        imgList.ColorDepth = ColorDepth.Depth32Bit
        imgList.ImageSize = targetSize
        For Each item In snapshots
            If String.IsNullOrEmpty(item.Item1) Then
                imgList.Images.Add(item.Item2)
            Else
                imgList.Images.Add(item.Item1, item.Item2)
            End If
        Next
    End Sub

    Private Sub RefreshImageListConsumers(parent As Control, scaledLists As HashSet(Of ImageList))
        For Each child As Control In parent.Controls
            Dim btn = TryCast(child, Button)
            If btn IsNot Nothing AndAlso btn.ImageList IsNot Nothing AndAlso scaledLists.Contains(btn.ImageList) Then
                Dim idx As Integer = btn.ImageIndex
                Dim key As String = btn.ImageKey
                btn.ImageList = btn.ImageList
                If Not String.IsNullOrEmpty(key) Then
                    btn.ImageKey = key
                ElseIf idx >= 0 Then
                    btn.ImageIndex = idx
                End If
                btn.Invalidate()
            End If

            Dim lv = TryCast(child, ListView)
            If lv IsNot Nothing Then
                If lv.LargeImageList IsNot Nothing AndAlso scaledLists.Contains(lv.LargeImageList) Then
                    lv.LargeImageList = lv.LargeImageList
                End If
                If lv.SmallImageList IsNot Nothing AndAlso scaledLists.Contains(lv.SmallImageList) Then
                    lv.SmallImageList = lv.SmallImageList
                End If
            End If

            RefreshImageListConsumers(child, scaledLists)
        Next
    End Sub

    Private Sub ConfigureControls(form As Form, parent As Control)
        For Each child As Control In parent.Controls
            ' Use native Windows 10/11 themed button visuals instead of legacy flat WhiteSmoke boxes
            Dim btn = TryCast(child, Button)
            If btn IsNot Nothing AndAlso btn.FlatStyle = FlatStyle.Standard AndAlso
               Not btn.UseVisualStyleBackColor AndAlso btn.BackColor = Color.WhiteSmoke Then
                btn.UseVisualStyleBackColor = True
            End If

            ' Scale ListView TileSize when DPI > 96
            Dim lv = TryCast(child, ListView)
            If lv IsNot Nothing AndAlso form.DeviceDpi > 96 AndAlso lv.TileSize <> Size.Empty Then
                lv.TileSize = ScaleSize(lv, lv.TileSize.Width, lv.TileSize.Height)
            End If

            ' Scale ToolStrip / MenuStrip icons and prevent fixed-height MenuStrip clipping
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

            ConfigureControls(form, child)
        Next
    End Sub
End Module
