Imports System.Globalization
Imports System.Reflection
Imports System.Resources
Imports System.Runtime.CompilerServices
Imports System.Threading
Imports System.Windows.Forms

Public Module Localization
    Private ReadOnly StartupUICulture As CultureInfo = CultureInfo.CurrentUICulture
    Private ReadOnly ResMgr As New ResourceManager("RemoteApp_Tool.Strings", GetType(Localization).Assembly)
    Private ReadOnly FormToolTips As New ConditionalWeakTable(Of Form, ToolTip)

    Public Function T(key As String, Optional fallback As String = "") As String
        Try
            Return If(ResMgr.GetString(key, CultureInfo.CurrentUICulture), fallback)
        Catch ex As MissingManifestResourceException
            Return fallback
        Catch ex As MissingSatelliteAssemblyException
            Return fallback
        End Try
    End Function

    Public Function TF(key As String, fallbackFormat As String, ParamArray args() As Object) As String
        Return String.Format(CultureInfo.CurrentCulture, T(key, fallbackFormat), args)
    End Function

    Public Sub SetLanguage(cultureName As String)
        Dim culture As CultureInfo = If(String.IsNullOrEmpty(cultureName), StartupUICulture,
                                        CultureInfo.GetCultureInfo(cultureName))
        Thread.CurrentThread.CurrentUICulture = culture
        ' Set DefaultThreadCurrentUICulture via reflection so the assembly stays strictly .NET 4.0 (WinXP+) compatible
        Dim prop As PropertyInfo = GetType(CultureInfo).GetProperty("DefaultThreadCurrentUICulture", BindingFlags.Public Or BindingFlags.Static)
        If prop IsNot Nothing AndAlso prop.CanWrite Then
            prop.SetValue(Nothing, culture, Nothing)
        End If
    End Sub

    Public Sub Apply(form As Form)
        Dim formKey As String = form.Name
        form.Text = T(formKey & ".Title", form.Text)

        ' A user-provided tips.txt takes precedence over built-in tips.
        Dim tips As ToolTip = Nothing
        If Not System.IO.File.Exists("tips.txt") Then
            tips = FormToolTips.GetValue(form, AddressOf CreateToolTips)
        End If

        For Each child As Control In form.Controls
            ApplyControl(child, formKey, tips)
        Next

        For Each field As FieldInfo In form.GetType().GetFields(BindingFlags.Instance Or BindingFlags.Public Or BindingFlags.NonPublic)
            If GetType(ContextMenuStrip).IsAssignableFrom(field.FieldType) Then
                Dim menu As ContextMenuStrip = TryCast(field.GetValue(form), ContextMenuStrip)
                If menu IsNot Nothing Then ApplyItems(menu.Items, formKey)
            End If
        Next

        DpiHelper.ConfigureDpiScaling(form)
    End Sub

    Private Function CreateToolTips(form As Form) As ToolTip
        Dim tips As New ToolTip With {
            .AutoPopDelay = 10000,
            .InitialDelay = 500,
            .ReshowDelay = 500
        }
        AddHandler form.Disposed, Sub(sender, e) tips.Dispose()
        Return tips
    End Function

    Private Sub ApplyControl(control As Control, formKey As String, tips As ToolTip)
        If control.Name.Length > 0 Then
            Dim key As String = formKey & "." & control.Name

            If Not (TypeOf control Is TextBoxBase OrElse TypeOf control Is ComboBox OrElse
                    TypeOf control Is UpDownBase OrElse TypeOf control Is ListView OrElse
                    TypeOf control Is ListBox OrElse TypeOf control Is PictureBox) Then
                Dim caption As String = T(key, Nothing)
                If caption IsNot Nothing Then control.Text = caption
            End If

            If tips IsNot Nothing Then
                Dim tip As String = T(key & ".ToolTip", Nothing)
                If tip IsNot Nothing Then tips.SetToolTip(control, tip)
            End If

            Dim list As ListView = TryCast(control, ListView)
            If list IsNot Nothing Then
                For i As Integer = 0 To list.Columns.Count - 1
                    Dim column As ColumnHeader = list.Columns(i)
                    column.Text = T(key & ".Col." & i.ToString(CultureInfo.InvariantCulture), column.Text)
                Next
            End If
        End If

        Dim strip As ToolStrip = TryCast(control, ToolStrip)
        If strip IsNot Nothing Then ApplyItems(strip.Items, formKey)

        For Each child As Control In control.Controls
            ApplyControl(child, formKey, tips)
        Next
    End Sub

    Private Sub ApplyItems(items As ToolStripItemCollection, formKey As String)
        For Each item As ToolStripItem In items
            If Not String.IsNullOrEmpty(item.Name) AndAlso Not (TypeOf item Is ToolStripControlHost) Then
                Dim key As String = formKey & "." & item.Name
                Dim caption As String = T(key, Nothing)
                If caption IsNot Nothing Then item.Text = caption
                Dim tip As String = T(key & ".ToolTip", Nothing)
                If tip IsNot Nothing Then item.ToolTipText = tip
            End If
            Dim dropDown As ToolStripDropDownItem = TryCast(item, ToolStripDropDownItem)
            If dropDown IsNot Nothing AndAlso dropDown.HasDropDownItems Then
                ApplyItems(dropDown.DropDownItems, formKey)
            End If
        Next
    End Sub
End Module
