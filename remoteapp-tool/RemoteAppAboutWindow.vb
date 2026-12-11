Imports System
Imports System.Reflection

Public Class RemoteAppAboutWindow

    Public Sub ShowAbout()
        Localization.Apply(Me)
        Me.Text = Localization.TF("RemoteAppAboutWindow.AboutTitle", "About {0}", My.Application.Info.Title)
        Me.TitleLabel.Text = My.Application.Info.Title
        Me.VersionLabel.Text = Localization.TF("RemoteAppAboutWindow.Version", "Version {0}", My.Application.Info.Version.ToString())
        Me.CopyrightLabel.Text = My.Application.Info.CompanyName.ToString
        Me.ShowDialog()
    End Sub

    Private Sub SiteLinkLabel_LinkClicked(sender As Object, e As LinkLabelLinkClickedEventArgs) Handles SiteLinkLabel.LinkClicked
        System.Diagnostics.Process.Start(SiteLinkLabel.Text)
    End Sub

    Private Sub IconLibLinkLabel_LinkClicked(sender As Object, e As LinkLabelLinkClickedEventArgs) Handles IconLibLinkLabel.LinkClicked
        System.Diagnostics.Process.Start(IconLibLinkLabel.Text)
    End Sub

End Class
