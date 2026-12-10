$msi = "D:\youyoutool\dist\youyp-sniper-1.0.0.msi"
$installer = New-Object -ComObject WindowsInstaller.Installer
$db = $installer.GetType().InvokeMember("OpenDatabase", "InvokeMethod", $null, $installer, @($msi, 0))
function Q($sql, $n) {
  $v = $db.GetType().InvokeMember("OpenView", "InvokeMethod", $null, $db, @($sql))
  $v.GetType().InvokeMember("Execute", "InvokeMethod", $null, $v, $null) | Out-Null
  while ($true) {
    $r = $v.GetType().InvokeMember("Fetch", "InvokeMethod", $null, $v, $null)
    if ($r -eq $null) { break }
    $vals = @()
    for ($i = 1; $i -le $n; $i++) { $vals += [string]$r.GetType().InvokeMember("StringData", "GetProperty", $null, $r, @($i)) }
    Write-Output ($vals -join " = ")
  }
  $v.GetType().InvokeMember("Close", "InvokeMethod", $null, $v, $null) | Out-Null
}
Write-Output "--- Property ---"
Q "SELECT Property, Value FROM Property" 2
$s = $installer.GetType().InvokeMember("SummaryInformation", "GetProperty", $null, $db, @(0))
Write-Output ("--- Template: " + $s.GetType().InvokeMember("Property", "GetProperty", $null, $s, @(7)))
