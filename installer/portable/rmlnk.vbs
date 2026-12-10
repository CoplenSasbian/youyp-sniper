' YouypSniper: 删除快捷方式与卸载登记
Dim sh, fso, dirs, i, key
Set sh = CreateObject("WScript.Shell")
Set fso = CreateObject("Scripting.FileSystemObject")
dirs = Array(sh.SpecialFolders("Programs"), sh.SpecialFolders("Desktop"))
For i = 0 To UBound(dirs)
  On Error Resume Next
  fso.DeleteFile fso.BuildPath(dirs(i), "YouypSniper.lnk"), True
  Err.Clear
  On Error GoTo 0
Next
On Error Resume Next
sh.RegDelete "HKCU\Software\Microsoft\Windows\CurrentVersion\Uninstall\YouypSniper\"
On Error GoTo 0
WScript.Quit 0
