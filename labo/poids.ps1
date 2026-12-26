# Quelle partie du verre coûte à Windows (dwm), quand un curseur clignote ailleurs, puis quand rien ne bouge.
Add-Type 'using System; using System.Runtime.InteropServices; public static class U { [DllImport("user32")] public static extern bool SetCursorPos(int x, int y); [DllImport("user32")] public static extern void mouse_event(uint f, int x, int y, int d, IntPtr e); }'
Add-Type -AssemblyName System.Windows.Forms, System.Drawing
function Pese($nom, $s) { $q = Get-Process dwm; $z = $q.TotalProcessorTime; $h = [Diagnostics.Stopwatch]::StartNew(); Start-Sleep $s; $q.Refresh(); "{0} {1,6:0.0} %" -f $nom, (($q.TotalProcessorTime - $z).TotalMilliseconds / $h.ElapsedMilliseconds * 100) }
function Clic($x, $y) { [U]::SetCursorPos($x, $y) | Out-Null; Start-Sleep -Milliseconds 200; [U]::mouse_event(2, 0, 0, 0, [IntPtr]::Zero); [U]::mouse_event(4, 0, 0, 0, [IntPtr]::Zero) }
function Image($n) { $b = New-Object Drawing.Bitmap 1920, 1080; $g = [Drawing.Graphics]::FromImage($b); $g.CopyFromScreen(0, 0, 0, 0, $b.Size); $b.Save("$PWD\$n.jpg", [Drawing.Imaging.ImageFormat]::Jpeg) }
try { Set-DisplayResolution -Width 1920 -Height 1080 -Force } catch { "Resolution inchangee : $_" }; Start-Sleep 2
$pers = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize'; Set-ItemProperty $pers EnableTransparency 1; Set-ItemProperty $pers AppsUseLightTheme 0
$dir = "$env:APPDATA\Docks"; New-Item -ItemType Directory -Force $dir | Out-Null; $n = Start-Process notepad -PassThru; Start-Sleep 3
foreach ($v in @($args | % { $_ })) {
  1..2 | % { Get-Process Docks -ErrorAction SilentlyContinue | Stop-Process -Force; Start-Sleep 1 }; Remove-Item "$dir\*" -Recurse -Force; Set-Content "$dir\settings.json" '{"Liquid":true,"MainDocks":true}'
  $env:DOCKS_LAB = $v; $p = Start-Process "$PWD\apres\Docks.exe" -PassThru; Start-Sleep 11; Clic 400 400; Start-Sleep 2; $c = Pese 'curseur' 5; Image ($v -replace ',', '-'); Clic 1300 960; Start-Sleep 2; "RESULTAT {0,-34} {1} ; {2}" -f $v, $c, (Pese 'immobile' 4)
}
