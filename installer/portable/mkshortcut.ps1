param([string]$Dest)
$exe = Join-Path $Dest 'uuyp-sniper.exe'
if (-not (Test-Path -LiteralPath $exe)) { Write-Output "mkshortcut: exe missing"; exit 1 }
$sh = New-Object -ComObject WScript.Shell
foreach ($dir in @([Environment]::GetFolderPath('Programs'), [Environment]::GetFolderPath('Desktop'))) {
  $lnk = Join-Path $dir 'YouypSniper.lnk'
  $s = $sh.CreateShortcut($lnk)
  $s.TargetPath = $exe
  $s.WorkingDirectory = $Dest
  $s.IconLocation = $exe
  $s.Save()
}
$key = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall\YouypSniper'
New-Item -Path $key -Force | Out-Null
Set-ItemProperty -Path $key -Name DisplayName -Value 'YouypSniper'
Set-ItemProperty -Path $key -Name Publisher -Value 'youyp-sniper'
Set-ItemProperty -Path $key -Name DisplayVersion -Value '1.0.6'
Set-ItemProperty -Path $key -Name InstallLocation -Value $Dest
Set-ItemProperty -Path $key -Name DisplayIcon -Value $exe
Set-ItemProperty -Path $key -Name UninstallString -Value ('"' + (Join-Path $Dest 'uninstall.bat') + '"')
Set-ItemProperty -Path $key -Name NoModify -Value 1 -Type DWord
Set-ItemProperty -Path $key -Name NoRepair -Value 1 -Type DWord
exit 0
