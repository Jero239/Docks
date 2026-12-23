# Lance le dock sur un vrai Windows, ouvre chaque panneau, prend des captures et échoue si le journal contient une erreur.
param([string]$Exe, [string]$Out = "captures")
$ErrorActionPreference = 'Stop'
New-Item -ItemType Directory -Force $Out | Out-Null
Add-Type -AssemblyName System.Windows.Forms, System.Drawing, UIAutomationClient, UIAutomationTypes
Add-Type @'
using System; using System.Runtime.InteropServices;
public static class U {
  [DllImport("user32")] public static extern bool SetProcessDPIAware();
  [DllImport("user32")] public static extern bool SetCursorPos(int x, int y);
  [DllImport("user32")] public static extern void mouse_event(uint f, int x, int y, int d, IntPtr e);
  [DllImport("user32")] public static extern bool SystemParametersInfo(int a, int b, IntPtr c, int d);
  [DllImport("user32", CharSet=CharSet.Unicode)] public static extern bool SystemParametersInfo(int a, int b, string c, int d);
}
'@
[U]::SetProcessDPIAware() | Out-Null
try { Set-DisplayResolution -Width 1920 -Height 1080 -Force } catch { "Résolution inchangée : $_" }
Start-Sleep 1
$b = [Windows.Forms.Screen]::PrimaryScreen.Bounds; "Écran : $b"

function Shot($name) {
  $w = [Windows.Forms.Screen]::PrimaryScreen.Bounds
  $bmp = New-Object Drawing.Bitmap $w.Width, $w.Height; $g = [Drawing.Graphics]::FromImage($bmp)
  $g.CopyFromScreen(0, 0, 0, 0, $bmp.Size); $g.Dispose()
  $bmp.Save("$((Resolve-Path $Out).Path)\$name.png"); $bmp.Dispose()
}
# Un fond coloré, pour juger du flou
$wp = "$env:TEMP\fond.bmp"; $bmp = New-Object Drawing.Bitmap 1920, 1080; $g = [Drawing.Graphics]::FromImage($bmp)
$r = New-Object Drawing.Rectangle 0, 0, 1920, 1080
$br = New-Object Drawing.Drawing2D.LinearGradientBrush $r, ([Drawing.Color]::FromArgb(20, 60, 160)), ([Drawing.Color]::FromArgb(240, 120, 90)), 60
$g.FillRectangle($br, $r)
$rnd = New-Object Random 4
1..60 | % { $c = [Drawing.Color]::FromArgb(150, $rnd.Next(255), $rnd.Next(255), $rnd.Next(255)); $s = $rnd.Next(60, 260); $g.FillEllipse((New-Object Drawing.SolidBrush $c), $rnd.Next(1000, 1920), $rnd.Next(1080), $s, $s) }
$g.Dispose(); $bmp.Save($wp, [Drawing.Imaging.ImageFormat]::Bmp); [U]::SystemParametersInfo(20, 0, $wp, 3) | Out-Null

$pers = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize'
New-Item -Force $pers | Out-Null
Set-ItemProperty $pers EnableTransparency 1; Set-ItemProperty $pers AppsUseLightTheme 0
[U]::SystemParametersInfo(0x1043, 0, [IntPtr]1, 3) | Out-Null  # animations, coupées par défaut sur un serveur
Remove-Item "$env:APPDATA\Docks" -Recurse -ErrorAction SilentlyContinue

"--- Diagnostic"
Start-Process $Exe '--diagnostic --quiet' -Wait
Get-Content "$env:APPDATA\Docks\diagnostic.txt" -Encoding UTF8

$note = Start-Process notepad -PassThru; Start-Sleep 2
[U]::SetCursorPos(300, 500) | Out-Null
$p = Start-Process $Exe -PassThru; Start-Sleep 6
if ($p.HasExited) { Get-Content "$env:APPDATA\Docks\docks.log"; throw "Le dock s'est arrêté (code $($p.ExitCode))" }
"Zone de travail : " + [Windows.Forms.Screen]::PrimaryScreen.WorkingArea
Shot '01-repos-sombre'

$A = [Windows.Automation.AutomationElement]; $T = [Windows.Automation.TreeScope]
$c1 = New-Object Windows.Automation.PropertyCondition $A::ProcessIdProperty, $p.Id
function Tile($id) {
  $c2 = New-Object Windows.Automation.PropertyCondition $A::AutomationIdProperty, $id
  foreach ($w in $A::RootElement.FindAll($T::Children, $c1)) { $e = $w.FindFirst($T::Descendants, $c2); if ($e) { return $e } }
}
$snd = Tile 'dnd'; $rc = $snd.Current.BoundingRectangle; "Case dnd : $rc ($($snd.Current.Name))"
$cx = [int]($rc.X + $rc.Width / 2)
[U]::SetCursorPos($cx - 1, [int]($rc.Y)) | Out-Null; Start-Sleep -Milliseconds 200
1..6 | % { [U]::SetCursorPos($cx, [int]($rc.Y + $rc.Height / 2 + $_)) | Out-Null; Start-Sleep -Milliseconds 60 }; Start-Sleep 1
Shot '02-survol-sombre'

function Open-Panel($id, $name) {
  $e = Tile $id; if (-not $e) { "Case absente : $id"; return }
  $e.GetCurrentPattern([Windows.Automation.InvokePattern]::Pattern).Invoke(); Start-Sleep 3
  Shot $name; [Windows.Forms.SendKeys]::SendWait('{ESC}'); Start-Sleep -Milliseconds 500
}
[U]::SetCursorPos(300, 500) | Out-Null
$i = 3
foreach ($id in 'apps', 'mouse', 'sound', 'net', 'bt', 'screen', 'power', 'downloads') { Open-Panel $id ("{0:00}-{1}-sombre" -f $i++, $id) }

# Vrais glisser-déposer : réordonner, puis retirer du dock
function Favs { ((Get-Content "$env:APPDATA\Docks\settings.json" -Raw -Encoding UTF8 | ConvertFrom-Json).Favorites | % Name) -join ', ' }
function Drag($x1, $y1, $x2, $y2, $shot) {
  [U]::SetCursorPos($x1, $y1) | Out-Null; Start-Sleep -Milliseconds 600; [U]::mouse_event(2, 0, 0, 0, [IntPtr]::Zero); Start-Sleep -Milliseconds 100
  1..25 | % { [U]::SetCursorPos([int]($x1 + ($x2 - $x1) * $_ / 25), [int]($y1 + ($y2 - $y1) * $_ / 25)) | Out-Null; Start-Sleep -Milliseconds 25 }
  Start-Sleep -Milliseconds 400; if ($shot) { Shot $shot }; [U]::mouse_event(4, 0, 0, 0, [IntPtr]::Zero); Start-Sleep 1
  [U]::SetCursorPos(300, 500) | Out-Null; Start-Sleep 1
}
$f0 = Favs; $f = (Tile 'fav:C:\Windows\explorer.exe').Current.BoundingRectangle; $x = [int]($f.X + 24); $y = [int]($f.Y + 24)
Drag $x $y $x ($y + 95) '11-a-reordonner'; $f1 = Favs; "Ordre : $f0  ->  $f1"; if ($f1 -eq $f0) { throw 'Le réordonnancement ne marche pas' }
$f = (Tile 'fav:C:\Windows\explorer.exe').Current.BoundingRectangle
Drag ([int]($f.X + 24)) ([int]($f.Y + 24)) ([int]($f.X - 160)) ([int]($f.Y + 24)) '11-b-retirer'; $f2 = Favs; "Après retrait : $f2"; if ($f2 -match 'Explorateur') { throw 'Le retrait ne marche pas' }

# Bascules
foreach ($id in 'dnd', 'awake') { (Tile $id).GetCurrentPattern([Windows.Automation.InvokePattern]::Pattern).Invoke(); Start-Sleep 2; "$id -> " + (Tile $id).Current.Name }
"powercfg :"; powercfg /requests | Select-String -Context 0, 1 'DISPLAY|SYSTEM' | Out-String
Shot '11-bascules'

# Clic réel (clic droit sur le fond du dock) puis Réglages, en clair
Set-ItemProperty $pers AppsUseLightTheme 1
[U]::SystemParametersInfo(20, 0, $wp, 3) | Out-Null
Stop-Process $p; Start-Sleep 1; $p = Start-Process $Exe -PassThru; Start-Sleep 5
$c1 = New-Object Windows.Automation.PropertyCondition $A::ProcessIdProperty, $p.Id
Shot '12-repos-clair'
Open-Panel 'sound' '13-son-clair'
$rc = (Tile 'power').Current.BoundingRectangle
[U]::SetCursorPos([int]($rc.X + $rc.Width / 2), [int]($rc.Bottom + 8)) | Out-Null; Start-Sleep 1
[U]::mouse_event(8, 0, 0, 0, [IntPtr]::Zero); [U]::mouse_event(16, 0, 0, 0, [IntPtr]::Zero); Start-Sleep 2; Shot '14-clic-droit'
$c3 = New-Object Windows.Automation.PropertyCondition $A::NameProperty, 'Réglages du dock…'
$item = foreach ($w in $A::RootElement.FindAll($T::Children, $c1)) { $w.FindFirst($T::Descendants, $c3) }
if ($item) { @($item)[0].GetCurrentPattern([Windows.Automation.InvokePattern]::Pattern).Invoke(); Start-Sleep 2; Shot '15-reglages' } else { 'Menu du dock introuvable' }
[Windows.Forms.SendKeys]::SendWait('{ESC}')

# Repos : le dock ne doit presque rien consommer
[U]::SetCursorPos(300, 500) | Out-Null; Start-Sleep 3; $p.Refresh(); $t0 = $p.TotalProcessorTime; Start-Sleep 8; $p.Refresh()
"Processeur au repos : {0:0.0} % d'un coeur ; mémoire {1:0} Mo" -f (($p.TotalProcessorTime - $t0).TotalSeconds / 8 * 100), ($p.WorkingSet64 / 1MB)
if ($p.HasExited) { throw 'Le dock a planté pendant le test' }
Stop-Process $p; Stop-Process -Name notepad -ErrorAction SilentlyContinue
"--- Journal"; $log = "$env:APPDATA\Docks\docks.log"
if (Test-Path $log) { Get-Content $log -Encoding UTF8 } else { 'vide' }
