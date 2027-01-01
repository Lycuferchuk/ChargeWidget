# Review only: minimises windows and switches Do not disturb off through the notification centre.
Add-Type -AssemblyName UIAutomationClient, UIAutomationTypes, System.Windows.Forms, System.Drawing
Add-Type 'using System.Runtime.InteropServices; public class K { [DllImport("user32.dll")] public static extern void keybd_event(byte k, byte s, uint f, System.IntPtr e); }'
function WinN { foreach ($a in @(0x5B,0),@(0x4E,0),@(0x4E,2),@(0x5B,2)) { [K]::keybd_event($a[0],0,$a[1],0) } }
(New-Object -ComObject Shell.Application).MinimizeAll()
Start-Sleep 1; WinN; Start-Sleep 3
$root = [Windows.Automation.AutomationElement]::RootElement
$all = $root.FindAll('Children', [Windows.Automation.Condition]::TrueCondition)
foreach ($w in $all) {
  if ($w.Current.ClassName -match 'Chrome|Cascadia|Progman') { continue }
  foreach ($b in $w.FindAll('Descendants', (New-Object Windows.Automation.PropertyCondition([Windows.Automation.AutomationElement]::ControlTypeProperty, [Windows.Automation.ControlType]::Button)))) {
    Write-Host "UIA $($w.Current.Name) | $($b.Current.Name) | $($b.Current.AutomationId)"
    if ($b.Current.Name -match 'disturb' -and $w.Current.Name -match 'Notification') {
      $p = $null
      if ($b.TryGetCurrentPattern([Windows.Automation.TogglePattern]::Pattern, [ref]$p)) { Write-Host "state $($p.Current.ToggleState)"; if ($p.Current.ToggleState -eq 'On') { $p.Toggle() }; Write-Host "now $($p.Current.ToggleState)" }
      elseif ($b.TryGetCurrentPattern([Windows.Automation.InvokePattern]::Pattern, [ref]$p)) { $p.Invoke(); Write-Host 'invoked' }
    }
  }
}
Start-Sleep 1
$s = [Windows.Forms.Screen]::PrimaryScreen.Bounds
$bmp = New-Object Drawing.Bitmap $s.Width, $s.Height
[Drawing.Graphics]::FromImage($bmp).CopyFromScreen(0, 0, 0, 0, $s.Size)
$bmp.Save("$($args[0])\0-centre.png")
WinN; Start-Sleep 1
