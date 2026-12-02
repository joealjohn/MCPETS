Option Explicit

Dim shell, fileSystem, baseFolder, executable, buildScript
Set shell = CreateObject("WScript.Shell")
Set fileSystem = CreateObject("Scripting.FileSystemObject")

baseFolder = fileSystem.GetParentFolderName(WScript.ScriptFullName)
executable = fileSystem.BuildPath(baseFolder, "MCArcticFoxPet-Deluxe.exe")
buildScript = fileSystem.BuildPath(baseFolder, "Build.ps1")

If fileSystem.FileExists(executable) Then
    shell.Run Chr(34) & executable & Chr(34), 0, False
Else
    shell.Run "powershell.exe -NoLogo -NoProfile -ExecutionPolicy Bypass -WindowStyle Hidden -File " & Chr(34) & buildScript & Chr(34) & " -Launch", 0, False
End If
