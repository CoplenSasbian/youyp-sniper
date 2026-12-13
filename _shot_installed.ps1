param([string]$Exe,[string]$Png,[int]$WaitMs = 9000)
Add-Type -AssemblyName System.Windows.Forms
Add-Type -AssemblyName System.Drawing
$sig = @'
using System;
using System.Runtime.InteropServices;
public class DpiS { [DllImport("user32.dll")] public static extern bool SetProcessDPIAware(); }
'@
Add-Type -TypeDefinition $sig
[DpiS]::SetProcessDPIAware() | Out-Null
$p = Start-Process -FilePath $Exe -PassThru
Start-Sleep -Milliseconds $WaitMs
$sc = [System.Windows.Forms.Screen]::PrimaryScreen.Bounds
$bmp = New-Object System.Drawing.Bitmap $sc.Width, $sc.Height
$g = [System.Drawing.Graphics]::FromImage($bmp)
$g.CopyFromScreen($sc.Location, [System.Drawing.Point]::Empty, $sc.Size)
$bmp.Save($Png, [System.Drawing.Imaging.ImageFormat]::Png)
$g.Dispose(); $bmp.Dispose()
'窗口标题=' + $p.MainWindowTitle
Stop-Process -Id $p.Id -Force -EA SilentlyContinue