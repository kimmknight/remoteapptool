Imports RemoteAppLib

Public Class RemoteAppEditWindow

    Private RemoteApp As New RemoteApp
    Private IsCreating As Boolean

    Public Function EditRemoteApp(SelectedRemoteApp As RemoteApp) As RemoteApp
        IsCreating = False
        RemoteApp = SelectedRemoteApp
        ApplyLanguage()
        Me.Text = Localization.TF("RemoteAppEditWindow.PropertiesTitle", "Properties of {0}", RemoteApp.Name)
        Me.Size = Me.MinimumSize
        Me.LoadValues()
        Dim dlgResult = Me.ShowDialog()
        Me.Dispose()
        Return RemoteApp
    End Function

    Public Function CreateRemoteApp(Optional Advanced As Boolean = False) As RemoteApp
        IsCreating = True
        ApplyLanguage()
        Me.Text = Localization.T("RemoteAppEditWindow.NewTitle", "New RemoteApp")
        Me.Size = Me.MinimumSize
        Me.CommandLineOptionCombo.SelectedIndex = 1
        Me.TSWAbox.SelectedIndex = 0
        Me.FTAButton.Enabled = False

        If Advanced Then

            Me.ShowDialog()
        Else
            If DoBrowsePath() = True Then

                SaveAndCloseOrWindow()

            End If
        End If

        Me.Dispose()
        Return RemoteApp
    End Function

    Private Sub ApplyLanguage()
        Localization.Apply(Me)
        If System.IO.File.Exists("tips.txt") Then HelpSystem.SetupTips(Me)

        ' These fixed choices are stored by index; keep their order unchanged.
        TSWAbox.Items(0) = Localization.T("Common.No", "No")
        TSWAbox.Items(1) = Localization.T("Common.Yes", "Yes")
        CommandLineOptionCombo.Items(0) = Localization.T("RemoteAppEditWindow.CommandLineDisabled", "Disabled")
        CommandLineOptionCombo.Items(1) = Localization.T("RemoteAppEditWindow.CommandLineOptional", "Optional")
        CommandLineOptionCombo.Items(2) = Localization.T("RemoteAppEditWindow.CommandLineEnforced", "Enforced")

        For Each dialog As OpenFileDialog In {FileBrowserPath, FileBrowserIcon, FileBrowserVPath}
            dialog.Title = Localization.T("Common.BrowseDialog", "Browse...")
        Next
        Dim programFilter As String = Localization.T("Common.ProgramFilter", "Programs|*.exe;*.com;*.cmd;*.bat|All files|*.*")
        FileBrowserPath.Filter = programFilter
        FileBrowserVPath.Filter = programFilter
        FileBrowserIcon.Filter = Localization.T("Common.IconFilter", "Icons|*.exe;*.dll;*.ico|All files|*.*")
    End Sub

    Sub LoadValues()

        Me.ShortNameText.Text = RemoteApp.Name
        Me.CommandLineOptionCombo.SelectedIndex = RemoteApp.CommandLineOption

        Me.FullNameText.Text = RemoteApp.FullName
        Me.PathText.Text = RemoteApp.Path
        Me.CommandLineText.Text = RemoteApp.CommandLine
        Me.CommandLineOptionCombo.SelectedIndex = RemoteApp.CommandLineOption
        Me.IconPathText.Text = RemoteApp.IconPath
        Me.IconIndexText.Text = RemoteApp.IconIndex
        Dim TSWA As Integer = 0
        If RemoteApp.TSWA = True Then TSWA = 1
        Me.TSWAbox.SelectedIndex = TSWA

        Dim TheIcon = ReturnIcon(Me.IconPathText.Text, Val(Me.IconIndexText.Text), True)
        If Not TheIcon Is Nothing Then
            Me.Icon = TheIcon
        Else
            Me.Icon = RemoteAppMainWindow.Icon
        End If
    End Sub

    Private Sub CancelEditButton_Click(sender As Object, e As EventArgs) Handles CancelEditButton.Click
        Me.Close()
    End Sub

    Private Sub IconResetButton_Click(sender As Object, e As EventArgs) Handles IconResetButton.Click
        Me.IconPathText.Text = Me.PathText.Text
        Me.IconIndexText.Text = 0
    End Sub

    Private Sub BrowseIconPath_Click(sender As Object, e As EventArgs) Handles BrowseIconPath.Click
        IconPick()
    End Sub

    Private Sub IconPick()
        Dim StartPath As String = GetSysDir() & "\shell32.dll"
        Dim StartIndex As Integer = Val(Me.IconIndexText.Text)
        If My.Computer.FileSystem.FileExists(IconPathText.Text) Then StartPath = IconPathText.Text
        Dim PickedIcon = RemoteAppIconPicker.PickIcon(StartPath, StartIndex)
        If Not PickedIcon.IconPath Is Nothing Then
            Me.IconPathText.Text = PickedIcon.IconPath
            Me.IconIndexText.Text = PickedIcon.IconIndex
        End If
    End Sub

    Private Sub BrowsePath_Click(sender As Object, e As EventArgs) Handles BrowsePath.Click
        DoBrowsePath()
    End Sub

    Private Function DoBrowsePath() As Boolean

        DoBrowsePath = False

        If My.Computer.FileSystem.FileExists(PathText.Text) Then FileBrowserPath.InitialDirectory = My.Computer.FileSystem.GetParentPath(PathText.Text)
        If FileBrowserPath.ShowDialog() = Windows.Forms.DialogResult.OK Then
            Dim FilePath = FileBrowserPath.FileName
            Me.PathText.Text = FilePath
            RemoteApp.Path = FilePath
            If Me.IconPathText.Text = "" Then RemoteApp.IconPath = FilePath
            If FilePath.ToLowerInvariant().EndsWith(".exe") Then
                Dim title = GetEXETitle(FilePath)
                If Me.ShortNameText.Text = "" Then RemoteApp.Name = FixShortAppName(title)
                If Me.FullNameText.Text = "" Then RemoteApp.FullName = title
            End If
            LoadValues()
            DoBrowsePath = True
        End If
    End Function

    Private Sub SaveRemoteApp(ShortName As String, FullName As String, Path As String, VPath As String, CommandLine As String, CommandLineSetting As Integer, IconPath As String, IconIndex As Integer, ShowInTSWA As Integer)

        Dim SysApps As New SystemRemoteApps

        If RemoteApp.Name IsNot Nothing AndAlso Not IsCreating AndAlso RemoteApp.Name <> ShortName Then
            SysApps.RenameApp(RemoteApp.Name, ShortName)
        End If

        RemoteApp.Name = ShortName
        RemoteApp.FullName = FullName
        RemoteApp.Path = Path
        RemoteApp.VPath = VPath
        RemoteApp.IconPath = IconPath
        RemoteApp.IconIndex = IconIndex
        RemoteApp.CommandLine = CommandLine
        RemoteApp.CommandLineOption = CommandLineSetting
        RemoteApp.TSWA = ShowInTSWA

        SysApps.SaveApp(RemoteApp)

    End Sub

    Private Function DoesAppExist(AppName As String) As Boolean
        Dim AppExists = False

        Dim sra As New SystemRemoteApps
        Dim AppCol As New RemoteAppCollection

        AppCol = sra.GetAll

        For Each App As RemoteApp In AppCol
            If App.Name = AppName Then AppExists = True
        Next

        Return AppExists
    End Function

    Private Sub SaveButton_Click(sender As Object, e As EventArgs) Handles SaveButton.Click
        SaveAndClose()
    End Sub

    Private Sub SaveAndCloseOrWindow()
        If Not SaveAndClose() Then Me.ShowDialog()
    End Sub

    Private Function SaveAndClose() As Boolean
        Dim errorMessage As String
        If Me.ShortNameText.Text = "" Then
            errorMessage = Localization.T("RemoteAppEditWindow.NameRequired", "Name must not be blank.")
        ElseIf Me.FullNameText.Text = "" Then
            errorMessage = Localization.T("RemoteAppEditWindow.FullNameRequired", "Full name must not be blank.")
        ElseIf Me.PathText.Text = "" Then
            errorMessage = Localization.T("RemoteAppEditWindow.PathRequired", "Path must not be blank.")
        ElseIf (IsCreating OrElse Me.ShortNameText.Text <> RemoteApp.Name) AndAlso DoesAppExist(Me.ShortNameText.Text) Then
            errorMessage = Localization.T("RemoteAppEditWindow.DuplicateName", "A RemoteApp with the same name already exists.")
        Else
            SaveRemoteApp(Me.ShortNameText.Text.Trim, Me.FullNameText.Text, Me.PathText.Text, Me.PathText.Text, Me.CommandLineText.Text, Me.CommandLineOptionCombo.SelectedIndex, Me.IconPathText.Text, Val(IconIndexText.Text), Me.TSWAbox.SelectedIndex)
            Me.Close()
            Return True
        End If

        MessageBox.Show(errorMessage, Localization.T("Common.Error", "Error"), MessageBoxButtons.OK, MessageBoxIcon.Stop)
        Return False
    End Function

    Private Sub IconIndexText_TextChanged(sender As Object, e As EventArgs) Handles IconIndexText.TextChanged
        ValidateInteger(IconIndexText)
    End Sub

    Private Sub FTAButton_Click(sender As Object, e As EventArgs) Handles FTAButton.Click

        RemoteAppFileTypeAssociation.EditFileTypes(RemoteApp)

    End Sub

    Private Sub ShortNameText_TextChanged(sender As Object, e As EventArgs) Handles ShortNameText.TextChanged
        ValidateAppName(Me.ShortNameText)
    End Sub

End Class
