Imports System.IO
Imports System.Drawing
Imports System.Collections.Generic
Imports System.Runtime.InteropServices

Friend Module NativeIconMethods
    ' A count query passes null output buffers; a single-icon query passes one slot per size.
    <DllImport("shell32.dll", EntryPoint:="ExtractIconExW", CharSet:=CharSet.Unicode, ExactSpelling:=True)>
    Friend Function CountIcons(filePath As String, iconIndex As Integer,
                               largeIcons As IntPtr, smallIcons As IntPtr, iconCount As UInteger) As UInteger
    End Function

    <DllImport("shell32.dll", EntryPoint:="ExtractIconExW", CharSet:=CharSet.Unicode, ExactSpelling:=True)>
    Friend Function ExtractIconPair(filePath As String, iconIndex As Integer,
                                    ByRef largeIcon As IntPtr, ByRef smallIcon As IntPtr, iconCount As UInteger) As UInteger
    End Function

    <DllImport("shell32.dll", EntryPoint:="ExtractIconW", CharSet:=CharSet.Unicode, ExactSpelling:=True)>
    Friend Function ExtractIcon(hInst As IntPtr, filePath As String, iconIndex As UInteger) As IntPtr
    End Function

    <DllImport("user32.dll", ExactSpelling:=True)>
    Private Function DrawIconEx(hdc As IntPtr, xLeft As Integer, yTop As Integer,
                                hIcon As IntPtr, cxWidth As Integer, cyWidth As Integer,
                                animationStep As UInteger, flickerFreeBrush As IntPtr, flags As UInteger) As Integer
    End Function

    <DllImport("user32.dll", ExactSpelling:=True)>
    Friend Function DestroyIcon(hIcon As IntPtr) As Integer
    End Function

    Friend Function CloneIconFromHandle(handle As IntPtr) As Icon
        Using borrowedIcon As Icon = Icon.FromHandle(handle)
            Return DirectCast(borrowedIcon.Clone(), Icon)
        End Using
    End Function
End Module

Public Class IconExtractor
    Private m_hIcons() As IntPtr

    Public Function ExtractIcons(ByVal filePath As String, ByVal hInst As IntPtr) As List(Of Icon)
        Dim listIcons As New List(Of Icon)

        Try
            Dim iconCount = NativeIconMethods.CountIcons(filePath, -1, IntPtr.Zero, IntPtr.Zero, 0UI)
            If iconCount = 0UI OrElse iconCount = UInteger.MaxValue Then
                Throw New Exception("No icons found in " & filePath)
            End If

            Dim numIcons = CInt(iconCount)
            ReDim m_hIcons(numIcons - 1)
            For currentIcon As Integer = 0 To numIcons - 1
                Dim handle = NativeIconMethods.ExtractIcon(hInst, filePath, CUInt(currentIcon))
                ' ExtractIconW returns 1 when the file is not a supported icon source.
                If handle <> IntPtr.Zero AndAlso handle <> New IntPtr(1) Then
                    m_hIcons(currentIcon) = handle
                    listIcons.Add(NativeIconMethods.CloneIconFromHandle(handle))
                End If
            Next
        Catch ex As Exception
            MessageBox.Show(ex.ToString())
        Finally
            If m_hIcons IsNot Nothing Then
                For Each handle In m_hIcons
                    If handle <> IntPtr.Zero Then NativeIconMethods.DestroyIcon(handle)
                Next
                m_hIcons = Nothing
            End If
        End Try

        Return listIcons
    End Function
End Class

Module IconModule

    Public Sub TestIconLib()
        Dim testIcon As New IconLib.MultiIcon
    End Sub

    Public Function IconFromFilePath(filePath As String) As Icon
        Dim result As Icon = Nothing
        Try
            result = Icon.ExtractAssociatedIcon(filePath)
        Catch
        End Try
        Return result
    End Function

    Public Function ExtractToIco(IconSourcePath As String, IconSourceIndex As Integer, IcoDestPath As String) As Boolean
        Dim success = False
        Dim IconLoadError As Boolean = False
        If My.Computer.FileSystem.FileExists(IconSourcePath) = True Then
            Dim mIcon As New IconLib.MultiIcon
            Try
                mIcon.Load(IconSourcePath)
            Catch Ex As Exception
                IconLoadError = True
            End Try

            If Not IconLoadError Then
                Dim sIcon As IconLib.SingleIcon
                If IconSourceIndex = 0 Then
                    sIcon = mIcon.FirstOrDefault
                Else
                    sIcon = mIcon.Item(IconSourceIndex)
                End If

                Try
                    sIcon.Save(IcoDestPath)
                    FixBitmapIcoHeights(IcoDestPath)
                    success = True
                Catch Ex As Exception

                End Try
            End If
        End If

        Return success
    End Function

    ' Fixes Issue #167: IconLib writes BITMAPINFOHEADER.biHeight (2x icon height for XOR+AND masks)
    ' directly into ICONDIRENTRY.bHeight for DIB/BMP icon frames instead of biHeight / 2.
    Private Sub FixBitmapIcoHeights(icoPath As String)
        Try
            Dim bytes As Byte() = File.ReadAllBytes(icoPath)
            If bytes.Length < 6 Then Return
            Dim idType As UShort = BitConverter.ToUInt16(bytes, 2)
            Dim count As UShort = BitConverter.ToUInt16(bytes, 4)
            If idType <> 1US OrElse count = 0US Then Return

            Dim modified As Boolean = False
            For i As Integer = 0 To CInt(count) - 1
                Dim entryOff As Integer = 6 + i * 16
                If entryOff + 16 > bytes.Length Then Exit For

                Dim bHeight As Byte = bytes(entryOff + 1)
                Dim bytesInRes As UInteger = BitConverter.ToUInt32(bytes, entryOff + 8)
                Dim imageOff As UInteger = BitConverter.ToUInt32(bytes, entryOff + 12)
                If bytesInRes < 40UI OrElse CLng(imageOff) + 40L > bytes.Length Then Continue For

                Dim off As Integer = CInt(imageOff)
                ' Skip PNG-encoded icon frames (\x89PNG)
                If bytes(off) = &H89 AndAlso bytes(off + 1) = &H50 AndAlso bytes(off + 2) = &H4E AndAlso bytes(off + 3) = &H47 Then
                    Continue For
                End If

                Dim biSize As UInteger = BitConverter.ToUInt32(bytes, off)
                If biSize <> 40UI Then Continue For

                Dim biHeight As Integer = Math.Abs(BitConverter.ToInt32(bytes, off + 8))
                If biHeight >= 2 AndAlso (biHeight Mod 2 = 0) Then
                    Dim actualHeight As Integer = biHeight \ 2
                    Dim expectedByte As Byte = If(actualHeight >= 256, CByte(0), CByte(actualHeight))
                    Dim doubledByte As Byte = If(biHeight >= 256, CByte(0), CByte(biHeight))
                    If bHeight = doubledByte AndAlso bHeight <> expectedByte Then
                        bytes(entryOff + 1) = expectedByte
                        modified = True
                    End If
                End If
            Next

            If modified Then File.WriteAllBytes(icoPath, bytes)
        Catch
        End Try
    End Sub

    Public Function ReturnIcon(ByVal Path As String, ByVal Index As Integer, Optional ByVal small As Boolean = False) As Icon
        Dim result = TryExtractIcon(Path, Index, small)
        If result Is Nothing AndAlso Index <> 0 Then
            result = TryExtractIcon(Path, 0, small)
        End If
        If result Is Nothing Then
            result = TryExtractIcon(IO.Path.Combine(GetSysDir(), "user32.dll"), 0, small)
        End If

        Return If(result, DirectCast(SystemIcons.Application.Clone(), Icon))
    End Function

    Private Function TryExtractIcon(filePath As String, iconIndex As Integer, small As Boolean) As Icon
        If String.IsNullOrEmpty(filePath) Then Return Nothing

        Dim largeIcon As IntPtr = IntPtr.Zero
        Dim smallIcon As IntPtr = IntPtr.Zero
        Try
            NativeIconMethods.ExtractIconPair(filePath, iconIndex, largeIcon, smallIcon, 1UI)
            Dim handle = If(small, smallIcon, largeIcon)
            If handle = IntPtr.Zero Then Return Nothing

            Return NativeIconMethods.CloneIconFromHandle(handle)
        Finally
            If smallIcon <> IntPtr.Zero AndAlso smallIcon <> largeIcon Then NativeIconMethods.DestroyIcon(smallIcon)
            If largeIcon <> IntPtr.Zero Then NativeIconMethods.DestroyIcon(largeIcon)
        End Try
    End Function
End Module
