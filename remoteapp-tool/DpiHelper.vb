Imports System.Collections.Generic
Imports System.Drawing
Imports System.Drawing.Drawing2D
Imports System.Reflection
Imports System.Runtime.CompilerServices
Imports System.Runtime.InteropServices
Imports System.Windows.Forms

Module DpiHelper
    Private ReadOnly ConfiguredForms As New ConditionalWeakTable(Of Form, Object)
    Private ReadOnly PendingLoadForms As New ConditionalWeakTable(Of Form, Object)

    ' SHGetStockIconInfo constants (Vista+; gracefully falls back on Windows XP)
    Private Const SHGSI_ICON As UInteger = &H100UI
    Private Const SHGSI_SMALLICON As UInteger = &H1UI
    Private Const SHGSI_LARGEICON As UInteger = &H0UI

    Private Const SIID_DOCASSOC As UInteger = 1UI
    Private Const SIID_FOLDEROPEN As UInteger = 4UI
    Private Const SIID_IMAGEFILES As UInteger = 72UI

    <StructLayout(LayoutKind.Sequential, CharSet:=CharSet.Unicode)>
    Private Structure SHSTOCKICONINFO
        Public cbSize As UInteger
        Public hIcon As IntPtr
        Public iSysImageIndex As Integer
        Public iIcon As Integer
        <MarshalAs(UnmanagedType.ByValTStr, SizeConst:=260)>
        Public szPath As String
    End Structure

    <DllImport("shell32.dll", CharSet:=CharSet.Unicode)>
    Private Function SHGetStockIconInfo(siid As UInteger, uFlags As UInteger, ByRef psii As SHSTOCKICONINFO) As Integer
    End Function

    <DllImport("user32.dll", SetLastError:=True)>
    Private Function DestroyIcon(hIcon As IntPtr) As Boolean
    End Function

    <DllImport("kernel32.dll", CharSet:=CharSet.Unicode, SetLastError:=True)>
    Private Function GetModuleHandle(lpModuleName As String) As IntPtr
    End Function

    <DllImport("kernel32.dll", CharSet:=CharSet.Ansi, SetLastError:=True)>
    Private Function GetProcAddress(hModule As IntPtr, procName As String) As IntPtr
    End Function

    <UnmanagedFunctionPointer(CallingConvention.Winapi)>
    Private Delegate Function GetDpiForWindowDelegate(hwnd As IntPtr) As UInteger

    Private ReadOnly GetDpiForWindowFn As GetDpiForWindowDelegate = LoadGetDpiForWindow()

    Private Function LoadGetDpiForWindow() As GetDpiForWindowDelegate
        Try
            Dim hUser32 As IntPtr = GetModuleHandle("user32.dll")
            If hUser32 <> IntPtr.Zero Then
                Dim proc As IntPtr = GetProcAddress(hUser32, "GetDpiForWindow")
                If proc <> IntPtr.Zero Then
                    Return DirectCast(Marshal.GetDelegateForFunctionPointer(proc, GetType(GetDpiForWindowDelegate)), GetDpiForWindowDelegate)
                End If
            End If
        Catch
        End Try
        Return Nothing
    End Function

    Public Function GetDpi(control As Control) As Integer
        Try
            If control IsNot Nothing AndAlso control.IsHandleCreated AndAlso GetDpiForWindowFn IsNot Nothing Then
                Dim d As UInteger = GetDpiForWindowFn(control.Handle)
                If d >= 96UI Then Return CInt(d)
            End If
        Catch
        End Try
        Try
            If control IsNot Nothing Then
                Using g As Graphics = control.CreateGraphics()
                    If g.DpiX >= 96.0F Then Return CInt(Math.Round(g.DpiX))
                End Using
            End If
        Catch
        End Try
        Return 96
    End Function

    Public Function Scale(control As Control, valueAt96Dpi As Integer) As Integer
        Dim dpi As Integer = GetDpi(control)
        Return CInt(Math.Round(valueAt96Dpi * (dpi / 96.0F)))
    End Function

    Public Function ScaleSize(control As Control, widthAt96Dpi As Integer, heightAt96Dpi As Integer) As Size
        Return New Size(Scale(control, widthAt96Dpi), Scale(control, heightAt96Dpi))
    End Function

    Private Function TryGetStockBitmap(siid As UInteger, targetSize As Size) As Bitmap
        Try
            Dim info As New SHSTOCKICONINFO()
            info.cbSize = CUInt(Marshal.SizeOf(GetType(SHSTOCKICONINFO)))
            Dim sizeFlag As UInteger = If(targetSize.Width > 20, SHGSI_LARGEICON, SHGSI_SMALLICON)
            Dim hr As Integer = SHGetStockIconInfo(siid, SHGSI_ICON Or sizeFlag, info)
            If hr <> 0 OrElse info.hIcon = IntPtr.Zero Then Return Nothing
            Try
                Using ico As Icon = Icon.FromHandle(info.hIcon)
                    Using srcBmp As Bitmap = ico.ToBitmap()
                        Return ResizeBitmap(srcBmp, targetSize)
                    End Using
                End Using
            Finally
                DestroyIcon(info.hIcon)
            End Try
        Catch
            ' Windows XP or restricted shell: fall back seamlessly to bundled icon
            Return Nothing
        End Try
    End Function

    Private Function ResizeBitmap(src As Image, targetSize As Size) As Bitmap
        Dim bmp As New Bitmap(targetSize.Width, targetSize.Height, Imaging.PixelFormat.Format32bppArgb)
        Using g As Graphics = Graphics.FromImage(bmp)
            g.InterpolationMode = InterpolationMode.HighQualityBicubic
            g.SmoothingMode = SmoothingMode.HighQuality
            g.PixelOffsetMode = PixelOffsetMode.HighQuality
            g.CompositingQuality = CompositingQuality.HighQuality
            g.DrawImage(src, New Rectangle(0, 0, targetSize.Width, targetSize.Height))
        End Using
        Return bmp
    End Function

    ' Idempotent per-form High-DPI, native OS icons, modern dialog buttons, and spacious layout polish.
    ' Defers automatically to Form.Load when called before Show()/ShowDialog() so handle & monitor DPI are live.
    Public Sub ConfigureDpiScaling(form As Form)
        If Not form.IsHandleCreated Then
            Dim pending As Object = Nothing
            If Not PendingLoadForms.TryGetValue(form, pending) Then
                PendingLoadForms.Add(form, New Object())
                AddHandler form.Load,
                    Sub(sender, e)
                        ApplyDpiAndLayoutNow(form)
                    End Sub
            End If
            Return
        End If

        ApplyDpiAndLayoutNow(form)
    End Sub

    Private Function IsLocallyVisible(form As Form, ctrl As Control) As Boolean
        If form.Visible Then Return ctrl.Visible
        Return True
    End Function

    Private Sub ApplyDpiAndLayoutNow(form As Form)
        Dim dummy As Object = Nothing
        Dim firstRun As Boolean = Not ConfiguredForms.TryGetValue(form, dummy)
        If firstRun Then
            ConfiguredForms.Add(form, New Object())
            Dim dpi As Integer = GetDpi(form)

            ' Relax 96-DPI MaximumSize before layout adjustments so forms never clip at >100% DPI.
            If dpi > 96 AndAlso form.MaximumSize <> Size.Empty Then
                Dim maxW As Integer = If(form.MaximumSize.Width > 0, Math.Max(form.MaximumSize.Width, Scale(form, form.MaximumSize.Width)), 0)
                Dim maxH As Integer = If(form.MaximumSize.Height > 0, Math.Max(form.MaximumSize.Height, Scale(form, form.MaximumSize.Height)), 0)
                form.MaximumSize = New Size(maxW, maxH)
            End If

            ScaleAndUpgradeImageLists(form)
            ConfigureControls(form, form)
        End If

        FixLocalizedLayout(form, firstRun)
    End Sub

    Private Sub ScaleAndUpgradeImageLists(form As Form)
        Dim dpi As Integer = GetDpi(form)
        Dim scaledLists As New HashSet(Of ImageList)

        For Each field As FieldInfo In form.GetType().GetFields(BindingFlags.Instance Or BindingFlags.Public Or BindingFlags.NonPublic)
            If GetType(ImageList).IsAssignableFrom(field.FieldType) Then
                ' Keep dynamic app-icon SmallIcons untouched so ListView item icon indices remain stable.
                If String.Equals(field.Name, "SmallIcons", StringComparison.OrdinalIgnoreCase) Then Continue For
                Dim imgList = TryCast(field.GetValue(form), ImageList)
                If imgList IsNot Nothing AndAlso Not scaledLists.Contains(imgList) Then
                    scaledLists.Add(imgList)
                    UpgradeImageList(form, imgList, dpi)
                End If
            End If
        Next

        If scaledLists.Count > 0 Then
            RefreshImageListConsumers(form, scaledLists)
        End If
    End Sub

    Private Sub UpgradeImageList(form As Form, imgList As ImageList, dpi As Integer)
        Dim origSize As Size = imgList.ImageSize
        Dim targetSize As Size = ScaleSize(form, origSize.Width, origSize.Height)

        Dim snapshots As New List(Of Tuple(Of String, Bitmap))
        Dim anyUpgraded As Boolean = (targetSize <> origSize)

        For i As Integer = 0 To imgList.Images.Count - 1
            Dim key As String = imgList.Images.Keys(i)
            Dim stockBmp As Bitmap = TryMapLegacyKeyToStockIcon(key, targetSize)
            If stockBmp IsNot Nothing Then
                snapshots.Add(Tuple.Create(key, stockBmp))
                anyUpgraded = True
            Else
                snapshots.Add(Tuple.Create(key, ResizeBitmap(imgList.Images(i), targetSize)))
            End If
        Next

        If Not anyUpgraded Then Return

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

    Private Function TryMapLegacyKeyToStockIcon(key As String, targetSize As Size) As Bitmap
        If String.IsNullOrEmpty(key) Then Return Nothing
        Select Case key.ToLowerInvariant()
            Case "folder_16x16.png"
                Return TryGetStockBitmap(SIID_FOLDEROPEN, targetSize)
            Case "pictures (1).ico", "pictures.ico"
                Return TryGetStockBitmap(SIID_IMAGEFILES, targetSize)
            Case "doc_file_document_manager_paper_phone.ico"
                Return TryGetStockBitmap(SIID_DOCASSOC, targetSize)
            Case Else
                Return Nothing
        End Select
    End Function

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

            RefreshImageListConsumers(child, scaledLists)
        Next
    End Sub

    Private Function IsStandardDialogActionButton(btn As Button) As Boolean
        If btn Is Nothing OrElse String.IsNullOrEmpty(btn.Name) Then Return False
        Select Case btn.Name
            Case "SaveButton", "CancelEditButton", "OKButton", "CloseButton"
                Return True
            Case Else
                Return False
        End Select
    End Function

    Private Sub ConfigureControls(form As Form, parent As Control)
        Dim dpi As Integer = GetDpi(form)
        For Each child As Control In parent.Controls
            Dim btn = TryCast(child, Button)
            If btn IsNot Nothing AndAlso btn.FlatStyle = FlatStyle.Standard Then
                If Not btn.UseVisualStyleBackColor AndAlso btn.BackColor = Color.WhiteSmoke Then
                    btn.UseVisualStyleBackColor = True
                End If

                ' Standard Windows dialog buttons (Save / Cancel / OK / Close) are clean text-only
                If IsStandardDialogActionButton(btn) AndAlso Not String.IsNullOrEmpty(btn.Text) Then
                    btn.ImageList = Nothing
                    btn.Image = Nothing
                    btn.TextAlign = ContentAlignment.MiddleCenter
                End If
            End If

            ' Prevent fixed-width CheckBoxes with icons/text (e.g. EditAfterSave, CreateRAWebIcon) from wrapping and clipping vertically
            Dim chk = TryCast(child, CheckBox)
            If chk IsNot Nothing AndAlso Not chk.AutoSize AndAlso Not String.IsNullOrEmpty(chk.Text) Then
                Dim pref As Size = chk.GetPreferredSize(Size.Empty)
                Dim needW As Integer = pref.Width + Scale(form, 8)
                Dim needH As Integer = pref.Height + Scale(form, 4)
                If chk.Width < needW Then chk.Width = needW
                If chk.Height < needH Then chk.Height = needH
            End If

            ' Scale ListView TileSize when DPI > 96
            Dim lv = TryCast(child, ListView)
            If lv IsNot Nothing AndAlso dpi > 96 AndAlso lv.TileSize <> Size.Empty Then
                lv.TileSize = ScaleSize(lv, lv.TileSize.Width, lv.TileSize.Height)
            End If

            ' Scale ToolStrip / MenuStrip cleanly and apply clean modern menu renderer (no legacy XP bar or Office 2003 check box)
            Dim strip = TryCast(child, ToolStrip)
            If strip IsNot Nothing Then
                strip.Renderer = New ModernMenuRenderer()
                If TypeOf strip Is MenuStrip Then
                    If Not strip.AutoSize Then strip.AutoSize = True
                    strip.ImageScalingSize = ScaleSize(strip, 16, 16)
                Else
                    Dim logicalSize = strip.ImageScalingSize
                    strip.ImageScalingSize = ScaleSize(strip, logicalSize.Width, logicalSize.Height)
                End If
            End If

            ConfigureControls(form, child)
        Next
    End Sub

    ' Ensures localized labels, inputs, group boxes, buttons, and dialog bounds have comfortable breathing room.
    Private Sub FixLocalizedLayout(form As Form, firstRun As Boolean)
        Dim gap As Integer = Scale(form, 10)
        Dim margin As Integer = Scale(form, 14)

        form.SuspendLayout()
        Try
            ' 1. Expand multi-line fixed-width labels whose wrapped localized text exceeds Designer height
            ExpandMultilineLabels(form, form)

            ' 2. Align labels/checkboxes cleanly before their adjacent inputs without overlapping
            AlignContainerControls(form, form, gap)

            ' 3. Size push buttons cleanly and keep right edges inside their parent container
            EnsureButtonFit(form, form, gap)

            ' 4. Give GroupBox rows & TabControl/bottom buttons comfortable breathing room (only once per form)
            If firstRun Then
                RelaxStackedGroupBoxes(form)
                EnsureTabControlClearance(form, gap)
            End If

            ' 5. Fit form ClientSize cleanly around content (neither clipped nor bloated with empty bottom space)
            Dim hasFillChild As Boolean = False
            Dim maxBottom As Integer = 0
            Dim maxRight As Integer = 0
            For Each child As Control In form.Controls
                If Not IsLocallyVisible(form, child) Then Continue For
                If child.Dock = DockStyle.Fill OrElse
                   ((child.Anchor And AnchorStyles.Top) <> 0 AndAlso (child.Anchor And AnchorStyles.Bottom) <> 0) Then
                    hasFillChild = True
                End If
                If child.Bottom > maxBottom Then maxBottom = child.Bottom
                If child.Right > maxRight Then maxRight = child.Right
            Next

            ' Safety guard: never collapse a form if child controls were not yet realized/visible
            If maxBottom <= Scale(form, 40) OrElse maxRight <= Scale(form, 40) Then Return

            ' Also ensure same-row controls (e.g. CommandLineOptionCombo + TSWeb label) never collide horizontally
            Dim minWideForRows As Integer = ComputeMinWidthForMultiControlRows(form, form, gap) + margin * 2
            Dim desiredH As Integer = maxBottom + margin
            Dim desiredW As Integer = Math.Max(Math.Max(form.ClientSize.Width, maxRight + margin), minWideForRows)

            ' For non-resizable/fixed-height dialogs (no vertically stretching ListView), fit height snugly.
            Dim targetH As Integer = If(hasFillChild, Math.Max(form.ClientSize.Height, desiredH), desiredH)
            Dim targetW As Integer = desiredW

            If targetH <> form.ClientSize.Height OrElse targetW <> form.ClientSize.Width Then
                Dim savedAnchors As New Dictionary(Of Control, AnchorStyles)
                For Each child As Control In form.Controls
                    savedAnchors(child) = child.Anchor
                    child.Anchor = child.Anchor And (Not AnchorStyles.Bottom)
                Next

                Dim chromeW As Integer = form.Width - form.ClientSize.Width
                Dim chromeH As Integer = form.Height - form.ClientSize.Height
                Dim neededWinW As Integer = targetW + chromeW
                Dim neededWinH As Integer = targetH + chromeH

                If form.MaximumSize.Width > 0 AndAlso form.MaximumSize.Width < neededWinW Then
                    form.MaximumSize = New Size(neededWinW, form.MaximumSize.Height)
                End If
                If form.MaximumSize.Height > 0 Then
                    form.MaximumSize = New Size(form.MaximumSize.Width, Math.Max(neededWinH, form.MaximumSize.Height))
                End If

                ' Temporarily clear MinimumSize when shrinking excess whitespace, then restore a safe MinimumSize
                Dim prevMin As Size = form.MinimumSize
                form.MinimumSize = Size.Empty
                form.ClientSize = New Size(targetW, targetH)

                If prevMin <> Size.Empty Then
                    Dim minW As Integer = Math.Min(neededWinW, Math.Max(prevMin.Width, Scale(form, 400)))
                    Dim minH As Integer = If(hasFillChild, Math.Max(Scale(form, 240), prevMin.Height), neededWinH)
                    form.MinimumSize = New Size(minW, minH)
                    If form.MaximumSize.Height > 0 AndAlso Not hasFillChild Then
                        form.MaximumSize = New Size(form.MaximumSize.Width, neededWinH)
                    End If
                End If

                For Each kv In savedAnchors
                    kv.Key.Anchor = kv.Value
                Next
            End If
        Finally
            form.ResumeLayout(True)
        End Try
    End Sub

    ' Ensures TabControls have sufficient height for their tab pages and bottom buttons sit cleanly below them.
    Private Sub EnsureTabControlClearance(form As Form, gap As Integer)
        Dim padBottom As Integer = Scale(form, 12)
        For Each child As Control In form.Controls
            Dim tc = TryCast(child, TabControl)
            If tc Is Nothing Then Continue For
            tc.Anchor = tc.Anchor Or AnchorStyles.Right

            ' Inactive TabPages defer AutoSize layout until first selected; align each page on first activation.
            Dim alignedPages As New HashSet(Of TabPage)
            AddHandler tc.SelectedIndexChanged,
                Sub(sender, e)
                    Dim page As TabPage = tc.SelectedTab
                    If page IsNot Nothing AndAlso Not alignedPages.Contains(page) Then
                        alignedPages.Add(page)
                        page.PerformLayout()
                        AlignContainerControls(form, page, gap)
                    End If
                End Sub

            Dim maxPageBottom As Integer = 0
            For Each page As TabPage In tc.TabPages
                For Each pc As Control In page.Controls
                    If pc.Bottom > maxPageBottom Then maxPageBottom = pc.Bottom
                Next
            Next
            If maxPageBottom > 0 Then
                Dim chromeH As Integer = tc.Height - tc.DisplayRectangle.Height
                Dim neededH As Integer = maxPageBottom + padBottom + Math.Max(chromeH, Scale(form, 26))
                If neededH > tc.Height Then tc.Height = neededH
            End If

            ' Keep any action buttons positioned cleanly below the TabControl
            For Each sib As Control In form.Controls
                If TypeOf sib Is Button AndAlso sib.Top >= tc.Top Then
                    Dim minBtnTop As Integer = tc.Bottom + gap
                    If sib.Top < minBtnTop Then sib.Top = minBtnTop
                End If
            Next
        Next
    End Sub

    ' Ensures right-anchored controls on multi-control rows (e.g. CommandLineOptionCombo + Label10 + TSWAbox) never collide.
    Private Function ComputeMinWidthForMultiControlRows(form As Form, container As Control, gap As Integer) As Integer
        Dim minNeeded As Integer = 0
        Dim tolY As Integer = Scale(form, 12)
        For Each child As Control In container.Controls
            If Not IsLocallyVisible(form, child) Then Continue For
            Dim isRightOnly As Boolean = (child.Anchor And AnchorStyles.Right) <> 0 AndAlso (child.Anchor And AnchorStyles.Left) = 0
            If isRightOnly Then
                For Each other As Control In container.Controls
                    If other Is child OrElse Not IsLocallyVisible(form, other) Then Continue For
                    Dim otherRightOnly As Boolean = (other.Anchor And AnchorStyles.Right) <> 0 AndAlso (other.Anchor And AnchorStyles.Left) = 0
                    If otherRightOnly Then Continue For
                    If Math.Abs((child.Top + child.Height \ 2) - (other.Top + other.Height \ 2)) <= tolY Then
                        Dim overlap As Integer = (other.Right + gap * 2) - child.Left
                        If overlap > 0 Then
                            Dim reqFormW As Integer = form.ClientSize.Width + overlap
                            If reqFormW > minNeeded Then minNeeded = reqFormW
                        End If
                    End If
                Next
            End If
            If child.HasChildren AndAlso Not (TypeOf child Is ToolStrip) Then
                Dim subMin As Integer = ComputeMinWidthForMultiControlRows(form, child, gap)
                If subMin > minNeeded Then minNeeded = subMin
            End If
        Next
        Return minNeeded
    End Function

    ' Adds comfortable vertical breathing room inside stacked GroupBoxes and shifts controls below them.
    Private Sub RelaxStackedGroupBoxes(form As Form)
        Dim groupBoxes As New List(Of GroupBox)
        For Each child As Control In form.Controls
            If TypeOf child Is GroupBox AndAlso IsLocallyVisible(form, child) Then
                groupBoxes.Add(DirectCast(child, GroupBox))
            End If
        Next
        If groupBoxes.Count = 0 Then Return

        groupBoxes.Sort(Function(a, b) a.Top.CompareTo(b.Top))
        Dim rowExtra As Integer = Scale(form, 5)
        Dim innerPadBottom As Integer = Scale(form, 12)
        Dim innerPadRight As Integer = Scale(form, 10)
        Dim groupGap As Integer = Scale(form, 12)

        For Each gb As GroupBox In groupBoxes
            ' Group children into horizontal rows by approximate Top coordinate
            Dim children As New List(Of Control)
            For Each c As Control In gb.Controls
                If IsLocallyVisible(form, c) Then children.Add(c)
            Next
            If children.Count = 0 Then Continue For

            children.Sort(Function(a, b) a.Top.CompareTo(b.Top))
            Dim rows As New List(Of List(Of Control))
            Dim tolY As Integer = Scale(form, 12)
            For Each c As Control In children
                If rows.Count = 0 OrElse Math.Abs(c.Top - rows(rows.Count - 1)(0).Top) > tolY Then
                    Dim r As New List(Of Control)
                    r.Add(c)
                    rows.Add(r)
                Else
                    rows(rows.Count - 1).Add(c)
                End If
            Next

            ' Add extra breathing space between rows 1, 2, ...
            For rowIdx As Integer = 1 To rows.Count - 1
                Dim shiftY As Integer = rowIdx * rowExtra
                For Each c As Control In rows(rowIdx)
                    c.Top += shiftY
                Next
            Next

            ' Clamp any overflowing child right edge inside GroupBox client area
            Dim maxChildBottom As Integer = 0
            For Each c As Control In children
                If (c.Anchor And AnchorStyles.Left) <> 0 AndAlso (c.Anchor And AnchorStyles.Right) <> 0 Then
                    Dim maxW As Integer = gb.ClientSize.Width - c.Left - innerPadRight
                    If maxW > Scale(form, 40) AndAlso c.Width > maxW Then
                        c.Width = maxW
                    End If
                End If
                If c.Bottom > maxChildBottom Then maxChildBottom = c.Bottom
            Next

            Dim neededH As Integer = maxChildBottom + innerPadBottom
            Dim deltaH As Integer = neededH - gb.Height
            If deltaH > 0 Then
                Dim oldBottom As Integer = gb.Bottom
                gb.Height = neededH
                ' Shift all sibling controls below this GroupBox down by deltaH
                For Each sibling As Control In form.Controls
                    If sibling IsNot gb AndAlso sibling.Top >= oldBottom - Scale(form, 4) Then
                        sibling.Top += deltaH
                    End If
                Next
            End If
        Next

        ' Ensure clean vertical gap between consecutive GroupBoxes and any bottom action buttons
        For i As Integer = 1 To groupBoxes.Count - 1
            Dim prevGb = groupBoxes(i - 1)
            Dim currGb = groupBoxes(i)
            Dim minTop As Integer = prevGb.Bottom + groupGap
            If currGb.Top < minTop Then
                Dim shift As Integer = minTop - currGb.Top
                For Each sibling As Control In form.Controls
                    If sibling.Top >= currGb.Top Then sibling.Top += shift
                Next
            End If
        Next

        Dim lastGb = groupBoxes(groupBoxes.Count - 1)
        For Each sibling As Control In form.Controls
            If TypeOf sibling Is Button AndAlso sibling.Top >= lastGb.Top Then
                Dim minBtnTop As Integer = lastGb.Bottom + groupGap
                If sibling.Top < minBtnTop Then
                    sibling.Top = minBtnTop
                End If
            End If
        Next
    End Sub

    Private Sub ExpandMultilineLabels(form As Form, container As Control)
        For Each child As Control In container.Controls
            Dim lbl = TryCast(child, Label)
            If lbl IsNot Nothing AndAlso Not lbl.AutoSize AndAlso lbl.Width > Scale(form, 120) AndAlso Not String.IsNullOrEmpty(lbl.Text) Then
                Dim measured As Size = TextRenderer.MeasureText(lbl.Text, lbl.Font, New Size(lbl.Width, Integer.MaxValue), TextFormatFlags.WordBreak)
                Dim neededH As Integer = measured.Height + Scale(form, 4)
                If neededH > lbl.Height Then
                    lbl.Height = neededH
                End If
            End If
            If child.HasChildren AndAlso Not (TypeOf child Is ToolStrip) Then
                ExpandMultilineLabels(form, child)
            End If
        Next
    End Sub

    Private Sub AlignContainerControls(form As Form, container As Control, gap As Integer)
        Dim prompts As New List(Of Control)
        Dim inputs As New List(Of Control)
        For Each c As Control In container.Controls
            If TypeOf c Is Label Then
                Dim lbl = DirectCast(c, Label)
                If lbl.AutoSize Then prompts.Add(lbl)
            ElseIf TypeOf c Is CheckBox Then
                Dim chk = DirectCast(c, CheckBox)
                If chk.AutoSize Then prompts.Add(chk)
            ElseIf TypeOf c Is TextBox OrElse TypeOf c Is ComboBox OrElse TypeOf c Is NumericUpDown Then
                inputs.Add(c)
            End If
        Next

        Dim leftInputMaxRight As Integer = 0
        Dim tolY As Integer = Scale(form, 12)
        Dim leftMarginLimit As Integer = Scale(form, 48)
        Dim hasCheckboxRowInputs As Boolean = False
        Dim checkboxRowMaxRight As Integer = 0
        Dim checkboxRowInputs As New List(Of Control)

        For Each pr As Control In prompts
            Dim isRightAnchored As Boolean = (pr.Anchor And AnchorStyles.Right) <> 0 AndAlso (pr.Anchor And AnchorStyles.Left) = 0
            ' Pick the closest input to the right on the same row so mid-row labels (e.g. "Port:") only pair with their own box
            Dim closestInp As Control = Nothing
            Dim bestDist As Integer = Integer.MaxValue
            For Each inp As Control In inputs
                Dim sameRow As Boolean = Math.Abs((pr.Top + pr.Height \ 2) - (inp.Top + inp.Height \ 2)) <= tolY
                If Not sameRow Then Continue For
                If pr.Left < inp.Left Then
                    Dim dist As Integer = inp.Left - pr.Left
                    If dist < bestDist Then
                        bestDist = dist
                        closestInp = inp
                    End If
                End If
            Next
            If closestInp Is Nothing Then Continue For

            If isRightAnchored Then
                If pr.Right + gap > closestInp.Left Then
                    Dim newLeft As Integer = closestInp.Left - pr.Width - gap
                    If newLeft >= gap Then pr.Left = newLeft
                End If
            ElseIf TypeOf pr Is CheckBox Then
                If pr.Left <= leftMarginLimit AndAlso bestDist < Scale(form, 260) Then
                    hasCheckboxRowInputs = True
                    If Not checkboxRowInputs.Contains(closestInp) Then checkboxRowInputs.Add(closestInp)
                    Dim req As Integer = Math.Max(closestInp.Left, pr.Right + gap)
                    If req > checkboxRowMaxRight Then checkboxRowMaxRight = req
                End If
            ElseIf pr.Left <= leftMarginLimit Then
                ' True left-column label -> track uniform left edge for left-column inputs only
                If bestDist < Scale(form, 220) AndAlso pr.Right + gap > closestInp.Left Then
                    If pr.Right + gap > leftInputMaxRight Then leftInputMaxRight = pr.Right + gap
                End If
            Else
                ' Mid-row label (e.g. "Port:") -> only nudge its paired input if overlapping
                If pr.Right + gap > closestInp.Left Then
                    Dim newLeft As Integer = closestInp.Left - pr.Width - gap
                    If newLeft > Scale(form, 120) Then pr.Left = newLeft
                End If
            End If
        Next

        If leftInputMaxRight > 0 Then
            Dim containerPadRight As Integer = Scale(form, 12)
            For Each inp As Control In inputs
                Dim isRightOnly As Boolean = (inp.Anchor And AnchorStyles.Right) <> 0 AndAlso (inp.Anchor And AnchorStyles.Left) = 0
                If isRightOnly Then Continue For
                ' Only shift left-column inputs (not mid-row inputs like ServerPort far to the right)
                If inp.Left < leftInputMaxRight AndAlso inp.Left > Scale(form, 20) AndAlso inp.Left < Scale(form, 240) Then
                    Dim oldRight As Integer = inp.Right
                    Dim delta As Integer = leftInputMaxRight - inp.Left
                    inp.Left = leftInputMaxRight
                    ' Shrink width to preserve right edge (prevents colliding with mid-row controls like "Port:" or container border)
                    Dim maxRightBound As Integer = container.ClientSize.Width - containerPadRight
                    For Each sib As Control In container.Controls
                        If sib Is inp OrElse Not IsLocallyVisible(form, sib) Then Continue For
                        If Math.Abs((sib.Top + sib.Height \ 2) - (inp.Top + inp.Height \ 2)) <= tolY AndAlso sib.Left > inp.Left Then
                            If sib.Left - gap < maxRightBound Then maxRightBound = sib.Left - gap
                        End If
                    Next
                    If inp.Right > maxRightBound AndAlso maxRightBound - inp.Left >= Scale(form, 50) Then
                        inp.Width = maxRightBound - inp.Left
                    ElseIf (inp.Anchor And AnchorStyles.Right) <> 0 AndAlso inp.Width - delta >= Scale(form, 50) Then
                        inp.Width -= delta
                    End If
                End If
            Next
        End If

        If hasCheckboxRowInputs AndAlso checkboxRowInputs.Count >= 2 Then
            For Each inp As Control In checkboxRowInputs
                If inp.Left < checkboxRowMaxRight Then
                    Dim delta As Integer = checkboxRowMaxRight - inp.Left
                    inp.Left = checkboxRowMaxRight
                    For Each pr As Control In prompts
                        If TypeOf pr Is Label AndAlso pr.Left > inp.Left - delta AndAlso
                           Math.Abs((pr.Top + pr.Height \ 2) - (inp.Top + inp.Height \ 2)) <= tolY Then
                            pr.Left += delta
                        End If
                    Next
                End If
            Next
        End If

        ' On TabPages / Panels, prevent same-row sibling controls (e.g. MSI Options checkboxes/radios/parens) from overlapping
        If TypeOf container Is TabPage OrElse TypeOf container Is Panel Then
            Dim smallGap As Integer = Scale(form, 5)
            Dim rowCtrls As New List(Of Control)
            For Each c As Control In container.Controls
                If IsLocallyVisible(form, c) Then rowCtrls.Add(c)
            Next
            rowCtrls.Sort(Function(a, b) a.Left.CompareTo(b.Left))
            For i As Integer = 1 To rowCtrls.Count - 1
                Dim curr = rowCtrls(i)
                Dim isRightOnly As Boolean = (curr.Anchor And AnchorStyles.Right) <> 0 AndAlso (curr.Anchor And AnchorStyles.Left) = 0
                If isRightOnly Then Continue For
                For j As Integer = i - 1 To 0 Step -1
                    Dim prev = rowCtrls(j)
                    If Math.Abs((prev.Top + prev.Height \ 2) - (curr.Top + curr.Height \ 2)) <= tolY Then
                        If prev.Right + smallGap > curr.Left Then
                            Dim shift As Integer = (prev.Right + smallGap) - curr.Left
                            curr.Left += shift
                            If TypeOf curr Is TextBox AndAlso curr.Width - shift >= Scale(form, 60) Then
                                curr.Width -= shift
                            End If
                        End If
                        Exit For
                    End If
                Next
            Next
            If TypeOf container Is Panel Then
                Dim maxR As Integer = 0
                For Each c As Control In rowCtrls
                    If c.Right > maxR Then maxR = c.Right
                Next
                If maxR + smallGap > container.Width Then container.Width = maxR + smallGap
            End If
        End If

        For Each child As Control In container.Controls
            If child.HasChildren AndAlso Not (TypeOf child Is ToolStrip) Then
                AlignContainerControls(form, child, gap)
            End If
        Next
    End Sub

    Private Sub EnsureButtonFit(form As Form, container As Control, gap As Integer)
        Dim buttons As New List(Of Button)
        Dim stdBtnMinW As Integer = Scale(form, 80)
        Dim stdBtnMinH As Integer = Scale(form, 29)
        Dim innerPadRight As Integer = Scale(form, 10)

        For Each c As Control In container.Controls
            If TypeOf c Is Button Then
                Dim btn = DirectCast(c, Button)
                If Not String.IsNullOrEmpty(btn.Text) AndAlso btn.FlatStyle = FlatStyle.Standard Then
                    Dim pref As Size = btn.GetPreferredSize(Size.Empty)
                    Dim minW As Integer = pref.Width + Scale(form, 12)
                    Dim minH As Integer = Math.Max(btn.Height, pref.Height + Scale(form, 4))
                    If IsStandardDialogActionButton(btn) Then
                        minW = Math.Max(minW, stdBtnMinW)
                        minH = Math.Max(minH, stdBtnMinH)
                    End If

                    Dim oldRight As Integer = btn.Right
                    If btn.Width < minW Then
                        btn.Width = minW
                        If (btn.Anchor And AnchorStyles.Right) <> 0 AndAlso (btn.Anchor And AnchorStyles.Left) = 0 Then
                            btn.Left = Math.Max(gap, oldRight - btn.Width)
                        End If
                    End If
                    If btn.Height < minH Then btn.Height = minH

                    ' Clamp inside parent container right edge
                    If TypeOf container Is GroupBox AndAlso (btn.Anchor And AnchorStyles.Left) <> 0 AndAlso (btn.Anchor And AnchorStyles.Right) <> 0 Then
                        Dim maxW As Integer = container.ClientSize.Width - btn.Left - innerPadRight
                        If maxW > Scale(form, 40) AndAlso btn.Width > maxW Then btn.Width = maxW
                    End If

                    buttons.Add(btn)
                End If
            End If
            If c.HasChildren AndAlso Not (TypeOf c Is ToolStrip) Then
                EnsureButtonFit(form, c, gap)
            End If
        Next

        If buttons.Count >= 2 Then
            Dim tolY As Integer = Scale(form, 10)
            ' Separate left-anchored sibling buttons left-to-right (e.g. Save settings + Reset to default)
            Dim leftBtns As New List(Of Button)
            Dim rightBtns As New List(Of Button)
            For Each b As Button In buttons
                If (b.Anchor And AnchorStyles.Right) <> 0 AndAlso (b.Anchor And AnchorStyles.Left) = 0 Then
                    rightBtns.Add(b)
                Else
                    leftBtns.Add(b)
                End If
            Next

            leftBtns.Sort(Function(a, b) a.Left.CompareTo(b.Left))
            For i As Integer = 1 To leftBtns.Count - 1
                Dim prevBtn = leftBtns(i - 1)
                Dim currBtn = leftBtns(i)
                If Math.Abs(prevBtn.Top - currBtn.Top) <= tolY Then
                    If prevBtn.Right + gap > currBtn.Left Then
                        currBtn.Left = prevBtn.Right + gap
                    End If
                End If
            Next

            rightBtns.Sort(Function(a, b) b.Right.CompareTo(a.Right))
            For i As Integer = 1 To rightBtns.Count - 1
                Dim rightBtn = rightBtns(i - 1)
                Dim leftBtn = rightBtns(i)
                If Math.Abs(rightBtn.Top - leftBtn.Top) <= tolY Then
                    If leftBtn.Right + gap > rightBtn.Left Then
                        leftBtn.Left = Math.Max(gap, rightBtn.Left - leftBtn.Width - gap)
                    End If
                End If
            Next
        End If
    End Sub

    Private NotInheritable Class ModernMenuColorTable
        Inherits ProfessionalColorTable

        Public Overrides ReadOnly Property MenuStripGradientBegin As Color
            Get
                Return SystemColors.Window
            End Get
        End Property
        Public Overrides ReadOnly Property MenuStripGradientEnd As Color
            Get
                Return SystemColors.Window
            End Get
        End Property
        Public Overrides ReadOnly Property ToolStripDropDownBackground As Color
            Get
                Return SystemColors.Window
            End Get
        End Property
        Public Overrides ReadOnly Property ImageMarginGradientBegin As Color
            Get
                Return SystemColors.Window
            End Get
        End Property
        Public Overrides ReadOnly Property ImageMarginGradientMiddle As Color
            Get
                Return SystemColors.Window
            End Get
        End Property
        Public Overrides ReadOnly Property ImageMarginGradientEnd As Color
            Get
                Return SystemColors.Window
            End Get
        End Property
        Public Overrides ReadOnly Property MenuBorder As Color
            Get
                Return Color.FromArgb(212, 212, 212)
            End Get
        End Property
        Public Overrides ReadOnly Property MenuItemBorder As Color
            Get
                Return Color.FromArgb(180, 218, 250)
            End Get
        End Property
        Public Overrides ReadOnly Property MenuItemSelected As Color
            Get
                Return Color.FromArgb(229, 243, 255)
            End Get
        End Property
        Public Overrides ReadOnly Property MenuItemSelectedGradientBegin As Color
            Get
                Return Color.FromArgb(229, 243, 255)
            End Get
        End Property
        Public Overrides ReadOnly Property MenuItemSelectedGradientEnd As Color
            Get
                Return Color.FromArgb(229, 243, 255)
            End Get
        End Property
        Public Overrides ReadOnly Property MenuItemPressedGradientBegin As Color
            Get
                Return Color.FromArgb(204, 232, 255)
            End Get
        End Property
        Public Overrides ReadOnly Property MenuItemPressedGradientEnd As Color
            Get
                Return Color.FromArgb(204, 232, 255)
            End Get
        End Property
        Public Overrides ReadOnly Property SeparatorDark As Color
            Get
                Return Color.FromArgb(225, 225, 225)
            End Get
        End Property
    End Class

    Private NotInheritable Class ModernMenuRenderer
        Inherits ToolStripProfessionalRenderer

        Public Sub New()
            MyBase.New(New ModernMenuColorTable())
            Me.RoundedEdges = False
        End Sub

        Protected Overrides Sub OnRenderItemCheck(e As ToolStripItemImageRenderEventArgs)
            Dim r As Rectangle = e.ImageRectangle
            If r.Width <= 0 OrElse r.Height <= 0 Then Return
            Dim prevMode As SmoothingMode = e.Graphics.SmoothingMode
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias
            Try
                Dim cx As Single = r.Left + r.Width / 2.0F
                Dim cy As Single = r.Top + r.Height / 2.0F
                Dim s As Single = Math.Min(r.Width, r.Height) * 0.28F
                Using pen As New Pen(SystemColors.ControlText, Math.Max(1.5F, s * 0.35F))
                    pen.StartCap = LineCap.Round
                    pen.EndCap = LineCap.Round
                    pen.LineJoin = LineJoin.Round
                    e.Graphics.DrawLines(pen, New PointF() {
                        New PointF(cx - s * 1.1F, cy + s * 0.05F),
                        New PointF(cx - s * 0.25F, cy + s * 0.9F),
                        New PointF(cx + s * 1.25F, cy - s * 0.85F)
                    })
                End Using
            Finally
                e.Graphics.SmoothingMode = prevMode
            End Try
        End Sub
    End Class
End Module
