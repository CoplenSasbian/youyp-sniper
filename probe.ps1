$msi = "D:\youyoutool\dist\youyp-sniper-1.0.0.msi"
$target = "D:\youyoutool\dist\extract"
if (Test-Path -LiteralPath $target) { Remove-Item -LiteralPath $target -Recurse -Force }
New-Item -ItemType Directory -Path $target -Force | Out-Null
$log = "D:\youyoutool\dist\extract.log"
$args = @("/a", '"' + $msi + '"', "/qn", "TARGETDIR=" + $target, "/l*v", '"' + $log + '"')
$p = Start-Process -FilePath "msiexec.exe" -ArgumentList $args -Wait -PassThru -WindowStyle Hidden
Write-Output ("exit=" + $p.ExitCode)
Get-ChildItem -LiteralPath $target -Recurse -ErrorAction SilentlyContinue | Select-Object -First 12 | ForEach-Object { Write-Output ("  " + $_.FullName.Replace($target, "")) }
if (Test-Path $log) { Write-Output "--- log tail ---"; Get-Content $log -Tail 6 | ForEach-Object { Write-Output ($_ -replace "\s+", " ").Substring(0, [Math]::Min(150, $_.Length)) } }
