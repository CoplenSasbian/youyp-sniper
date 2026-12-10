' YouypSniper: 创建快捷方式 + 卸载登记（不依赖临时目录与 PowerShell）
Dim dest, exe, sh, fso, dirs, i, lnk, key
If WScript.Arguments.Count < 1 Then WScript.Quit 2
dest = WScript.Arguments(0)
Set fso = CreateObject("Scripting.FileSystemObject")
exe = fso.BuildPath(dest, "uuyp-sniper.exe")
If Not fso.FileExists(exe) Then WScript.Quit 1
Set sh = CreateObject("WScript.Shell")
dirs = Array(sh.SpecialFolders("Programs"), sh.SpecialFolders("Desktop"))
For i = 0 To UBound(dirs)
  On Error Resume Next
  Set lnk = sh.CreateShortcut(fso.BuildPath(dirs(i), "YouypSniper.lnk"))
  If Err.Number = 0 Then
    lnk.TargetPath = exe
    lnk.WorkingDirectory = dest
    lnk.IconLocation = exe
    lnk.Save
  End If
  Err.Clear
  On Error GoTo 0
Next
key = "HKCU\Software\Microsoft\Windows\CurrentVersion\Uninstall\YouypSniper\"
On Error Resume Next
sh.RegWrite key & "DisplayName", "YouypSniper", "REG_SZ"
sh.RegWrite key & "Publisher", "youyp-sniper", "REG_SZ"
sh.RegWrite key & "DisplayVersion", "1.0.7", "REG_SZ"
sh.RegWrite key & "InstallLocation", dest, "REG_SZ"
sh.RegWrite key & "DisplayIcon", exe, "REG_SZ"
sh.RegWrite key & "UninstallString", Chr(34) & fso.BuildPath(dest, "uninstall.bat") & Chr(34), "REG_SZ"
sh.RegWrite key & "NoModify", 1, "REG_DWORD"
sh.RegWrite key & "NoRepair", 1, "REG_DWORD"
On Error GoTo 0
WScript.Quit 0
