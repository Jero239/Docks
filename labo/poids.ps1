# Ce que coûte le verre à Windows (dwm) : un curseur qui clignote ailleurs, derrière, rien, puis le menu Démarrer et le panneau.
Add-Type 'using System; using System.Runtime.InteropServices; public static class U { [DllImport("user32")] public static extern void keybd_event(byte k, byte s, uint f, IntPtr x); [DllImport("user32")] public static extern bool MoveWindow(IntPtr h, int x, int y, int w, int t, bool r); [DllImport("user32")] public static extern bool SetCursorPos(int x, int y); [DllImport("user32")] public static extern void mouse_event(uint f, int x, int y, int d, IntPtr e); }'
Add-Type -AssemblyName System.Windows.Forms, System.Drawing, UIAutomationClient, UIAutomationTypes; $A = [Windows.Automation.AutomationElement]; $T = [Windows.Automation.TreeScope]
function Pese($nom, $s) { $q = Get-Process dwm; $z = $q.TotalProcessorTime; $h = [Diagnostics.Stopwatch]::StartNew(); Start-Sleep $s; $q.Refresh(); "RESULTAT {0} {1,-22} {2,6:0.0} %" -f $script:nom, $nom, (($q.TotalProcessorTime - $z).TotalMilliseconds / $h.ElapsedMilliseconds * 100) }
function Clic($x, $y) { [U]::SetCursorPos($x, $y) | Out-Null; Start-Sleep -Milliseconds 200; [U]::mouse_event(2, 0, 0, 0, [IntPtr]::Zero); [U]::mouse_event(4, 0, 0, 0, [IntPtr]::Zero) }
function Touche($k) { [U]::keybd_event($k, 0, 0, [IntPtr]::Zero); Start-Sleep -Milliseconds 60; [U]::keybd_event($k, 0, 2, [IntPtr]::Zero) }
function Image($n) { $b = New-Object Drawing.Bitmap 1920, 1080; $g = [Drawing.Graphics]::FromImage($b); $g.CopyFromScreen(0, 0, 0, 0, $b.Size); $b.Save("$PWD\$n.jpg", [Drawing.Imaging.ImageFormat]::Jpeg) }
try { Set-DisplayResolution -Width 1920 -Height 1080 -Force } catch { "Resolution inchangee : $_" }; Start-Sleep 2
$pers = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize'; Set-ItemProperty $pers EnableTransparency 1
$dir = "$env:APPDATA\Docks"; New-Item -ItemType Directory -Force $dir | Out-Null; $n = Start-Process notepad -PassThru; Start-Sleep 3; $n.Refresh()
foreach ($c in @('false', 0), @('true', 0), @('true', 1)) {
  $nom = "liquid $($c[0]) clair $($c[1])"; Set-ItemProperty $pers AppsUseLightTheme $c[1]; [void][U]::MoveWindow($n.MainWindowHandle, 100, 80, 1200, 700, $true)
  1..2 | % { Get-Process Docks -ErrorAction SilentlyContinue | Stop-Process -Force; Start-Sleep 1 }; Remove-Item "$dir\*" -Recurse -Force; Set-Content "$dir\settings.json" "{`"Liquid`":$($c[0]),`"MainDocks`":true}"
  $p = Start-Process "$PWD\apres\Docks.exe" -PassThru; Start-Sleep 11; Clic 400 400; Start-Sleep 2; Pese 'curseur ailleurs' 5; Image "$($c[0])-$($c[1])-dock"
  [void][U]::MoveWindow($n.MainWindowHandle, 0, 0, 1920, 1080, $true); Clic 400 400; Start-Sleep 2; Pese 'curseur derriere' 5; [void][U]::MoveWindow($n.MainWindowHandle, 100, 80, 1200, 700, $true)
  Clic 1300 960; Start-Sleep 2; Pese 'immobile' 4; Touche 0x5B; Start-Sleep 4; Pese 'menu' 4; Image "$($c[0])-$($c[1])-menu"; Touche 0x1B; Start-Sleep 2
  $c1 = New-Object Windows.Automation.PropertyCondition $A::ProcessIdProperty, $p.Id; $id = { param($x) foreach ($w in $A::RootElement.FindAll($T::Children, $c1)) { $e = $w.FindFirst($T::Descendants, (New-Object Windows.Automation.PropertyCondition $A::AutomationIdProperty, $x)); if ($e) { return $e } } }
  $r = (& $id 'settings').Current.BoundingRectangle; $h = [Diagnostics.Stopwatch]::StartNew(); Clic ([int]($r.X + $r.Width / 2)) ([int]($r.Y + $r.Height / 2))
  while (-not (& $id 'cc-dark') -and $h.ElapsedMilliseconds -lt 20000) { Start-Sleep -Milliseconds 50 }; "RESULTAT $nom panneau ouvert en $($h.ElapsedMilliseconds) ms"; [U]::SetCursorPos(300, 960) | Out-Null; Start-Sleep 2; Image "$($c[0])-$($c[1])-panneau"
  if (Test-Path "$dir\docks.log") { Get-Content "$dir\docks.log" -Encoding UTF8 | % { "RESULTAT $_" } }
}
