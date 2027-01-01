# Review only: minimises windows and switches Do not disturb off through the notification centre.
Add-Type -AssemblyName UIAutomationClient, UIAutomationTypes, System.Windows.Forms, System.Drawing
Add-Type 'using System.Runtime.InteropServices; public class K { [DllImport("user32.dll")] public static extern void keybd_event(byte k, byte s, uint f, System.IntPtr e); [DllImport("user32.dll")] public static extern bool SetCursorPos(int x, int y); [DllImport("user32.dll")] public static extern void mouse_event(uint f, int x, int y, uint d, System.IntPtr e); }'
Get-Process explorer | Stop-Process -Force; Start-Sleep 5
if (-not (Get-Process explorer -ErrorAction SilentlyContinue)) { Start-Process explorer; Start-Sleep 4 }
function WinN { foreach ($a in @(0x5B,0),@(0x4E,0),@(0x4E,2),@(0x5B,2)) { [K]::keybd_event($a[0],0,$a[1],0) } }
(New-Object -ComObject Shell.Application).MinimizeAll()
Start-Sleep 1; WinN; Start-Sleep 3
[K]::SetCursorPos(981, 388); Start-Sleep -Milliseconds 300; [K]::mouse_event(2,0,0,0,0); [K]::mouse_event(4,0,0,0,0)
Start-Sleep 1
$s = [Windows.Forms.Screen]::PrimaryScreen.Bounds
$bmp = New-Object Drawing.Bitmap $s.Width, $s.Height
[Drawing.Graphics]::FromImage($bmp).CopyFromScreen(0, 0, 0, 0, $s.Size)
$bmp.Save("$($args[0])\0-centre.png")
WinN; Start-Sleep 1
