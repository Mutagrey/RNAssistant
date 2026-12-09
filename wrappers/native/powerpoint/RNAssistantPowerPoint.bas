Attribute VB_Name = "RNAssistantPowerPoint"
Option Explicit

#If VBA7 Then
Private Declare PtrSafe Function LoadLibraryExW Lib "kernel32" (ByVal fileName As LongPtr, ByVal reserved As LongPtr, ByVal flags As Long) As LongPtr
Private Declare PtrSafe Function GetModuleHandleW Lib "kernel32" (ByVal moduleName As LongPtr) As LongPtr
Private Declare PtrSafe Function GetModuleFileNameW Lib "kernel32" (ByVal handle As LongPtr, ByVal buffer As LongPtr, ByVal capacity As Long) As Long
Private Declare PtrSafe Function FindWindowW Lib "user32" (ByVal lpClassName As LongPtr, ByVal lpWindowName As LongPtr) As LongPtr
Private Declare PtrSafe Function Host_ShowPanelEx Lib "RNAssistant.NativeHostCli.dll" (ByVal officeHwnd As LongPtr, ByVal rootPath As LongPtr, ByVal hostKind As Long) As Long
Private Declare PtrSafe Function Host_ClosePanel Lib "RNAssistant.NativeHostCli.dll" () As Long
Private Declare PtrSafe Function Host_SetPanelVisible Lib "RNAssistant.NativeHostCli.dll" (ByVal visible As Long) As Long
Private Declare PtrSafe Function Host_GetLastErrorMessage Lib "RNAssistant.NativeHostCli.dll" (ByVal buffer As LongPtr, ByVal bufferChars As Long) As Long
#End If

Public Sub RNAssistant_Open()
    ShowPanelCore
End Sub

Public Sub ShowAiPanel()
    ShowPanelCore
End Sub

Public Sub RNAssistant_Close()
    On Error GoTo Failed
    EnsureHostLoaded ResolvePortableRoot(AddInFolder())
    ReportHostResult Host_ClosePanel()
    Exit Sub
Failed:
    MsgBox Err.Description, vbExclamation, "RN Assistant"
End Sub

Public Sub CloseAiPanel()
    RNAssistant_Close
End Sub

Public Sub RNAssistant_Hide()
    On Error GoTo Failed
    EnsureHostLoaded ResolvePortableRoot(AddInFolder())
    ReportHostResult Host_SetPanelVisible(0)
    Exit Sub
Failed:
    MsgBox Err.Description, vbExclamation, "RN Assistant"
End Sub

Public Sub RNAssistant_RibbonOpen(ByVal control As IRibbonControl)
    ShowPanelCore
End Sub

Public Sub RNAssistant_RibbonClose(ByVal control As IRibbonControl)
    RNAssistant_Close
End Sub

Private Sub ShowPanelCore()
    On Error GoTo Failed
    Dim rootPath As String
    Dim officeHwnd As LongPtr
    rootPath = ResolvePortableRoot(AddInFolder())
    officeHwnd = CurrentHwnd()
    If officeHwnd = 0 Then Err.Raise vbObjectError + 3000, , "PowerPoint HWND not found."
    EnsureHostLoaded rootPath
    ReportHostResult Host_ShowPanelEx(officeHwnd, StrPtr(rootPath), 3)
    Exit Sub
Failed:
    MsgBox Err.Description, vbExclamation, "RN Assistant"
End Sub

Private Function AddInFolder() As String
    Dim fullName As String
    fullName = Application.AddIns("RNAssistantPowerPoint.ppam").FullName
    AddInFolder = ParentFolder(fullName)
End Function

Private Function CurrentHwnd() As LongPtr
    On Error Resume Next
    CurrentHwnd = Application.HWND
    On Error GoTo 0
    If CurrentHwnd = 0 Then CurrentHwnd = FindWindowW(StrPtr("PPTFrameClass"), 0)
End Function

Private Function ResolvePortableRoot(ByVal containerFolder As String) As String
    If DllExists(containerFolder) Then
        ResolvePortableRoot = containerFolder
    ElseIf DllExists(ParentFolder(containerFolder)) Then
        ResolvePortableRoot = ParentFolder(containerFolder)
    Else
        ResolvePortableRoot = containerFolder
    End If
End Function

Private Sub EnsureHostLoaded(ByVal rootPath As String)
    Const HostName As String = "RNAssistant.NativeHostCli.dll"
    Const SearchDllLoadDir As Long = &H100
    Const SearchSystem32 As Long = &H800
    Dim filePath As String, loadedPath As String
    Dim handle As LongPtr, length As Long, loadError As Long
    If Right$(rootPath, 1) = "\" Then rootPath = Left$(rootPath, Len(rootPath) - 1)
    filePath = rootPath & "\lib\" & HostName
    If Mid$(filePath, 2, 2) <> ":\" And Left$(filePath, 2) <> "\\" Then _
        Err.Raise vbObjectError + 4100, , "Expected an absolute DLL path: " & filePath

    ' Keep the module loaded for the lifetime of the Office process and VBA Declare bindings.
    handle = GetModuleHandleW(StrPtr(HostName))
    If handle = 0 Then
        handle = LoadLibraryExW(StrPtr(filePath), 0, SearchDllLoadDir Or SearchSystem32)
        loadError = Err.LastDllError
        If handle = 0 Then Err.Raise vbObjectError + 4101, , "Cannot load " & filePath & " (Win32 " & loadError & ")"
    End If
    loadedPath = String$(32768, vbNullChar)
    length = GetModuleFileNameW(handle, StrPtr(loadedPath), Len(loadedPath))
    If length = 0 Or length >= Len(loadedPath) Then Err.Raise vbObjectError + 4102, , "Cannot verify loaded DLL path."
    If StrComp(Left$(loadedPath, length), filePath, vbTextCompare) <> 0 Then _
        Err.Raise vbObjectError + 4103, , "Another RN Assistant DLL is loaded. Restart Office to change folders."
End Sub

Private Function DllExists(ByVal folder As String) As Boolean
    If Len(folder) > 0 Then DllExists = Len(Dir$(folder & "\lib\RNAssistant.NativeHostCli.dll")) > 0
End Function

Private Function ParentFolder(ByVal path As String) As String
    Dim p As Long
    p = InStrRev(path, "\")
    If p > 1 Then ParentFolder = Left$(path, p - 1)
End Function

Private Sub ReportHostResult(ByVal result As Long)
    If result <> 0 Then MsgBox "Native host error " & result & ":" & vbCrLf & LastHostError(), vbExclamation, "RN Assistant"
End Sub

Private Function LastHostError() As String
    Dim buffer As String
    Dim chars As Long
    buffer = String$(4096, vbNullChar)
    chars = Host_GetLastErrorMessage(StrPtr(buffer), Len(buffer))
    If chars > 0 Then LastHostError = Left$(buffer, chars)
End Function
