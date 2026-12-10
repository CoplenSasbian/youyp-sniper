$env:INSTALL_DEST = 'D:\youyoutool\dist\testdest2'
if (Test-Path 'D:\youyoutool\dist\testdest2') { Remove-Item 'D:\youyoutool\dist\testdest2' -Recurse -Force }
$cmd = '/c ""D:\youyoutool\dist\setup-src\install.bat" > "D:\youyoutool\dist\dryrun2.log" 2>&1"'
$p = Start-Process -FilePath "$env:ComSpec" -ArgumentList $cmd -Wait -PassThru -WindowStyle Hidden
Write-Output ("exit=" + $p.ExitCode)
Write-Output "--- files ---"
Get-ChildItem -LiteralPath 'D:\youyoutool\dist\testdest2' -Recurse -ErrorAction SilentlyContinue | Select-Object -First 14 | ForEach-Object { Write-Output ("  " + $_.Name) }
Write-Output "--- log ---"
Get-Content -LiteralPath 'D:\youyoutool\dist\dryrun2.log' -ErrorAction SilentlyContinue | Select-Object -Last 5
