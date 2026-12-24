# Essai provisoire : par quel réglage Windows change-t-il l'icône des dossiers ?
param([string]$Cas)
Add-Type -AssemblyName System.Drawing, System.Windows.Forms; New-Item -ItemType Directory -Force captures | Out-Null
Add-Type 'using System; using System.Runtime.InteropServices; public static class N { [DllImport("shell32")] public static extern void SHChangeNotify(int w, uint f, IntPtr a, IntPtr b); [DllImport("user32")] public static extern bool SetProcessDPIAware(); }'
# Icône toute bleue (0,80,255)
$tailles = 16, 20, 24, 32, 40, 48, 64, 96, 256; $pngs = foreach ($n in $tailles) { $b = New-Object Drawing.Bitmap $n, $n; $g = [Drawing.Graphics]::FromImage($b); $g.Clear([Drawing.Color]::FromArgb(255, 0, 80, 255)); $g.Dispose(); $m = New-Object IO.MemoryStream; $b.Save($m, [Drawing.Imaging.ImageFormat]::Png); , $m.ToArray() }
$ico = "$env:APPDATA\essai.ico"; $w = New-Object IO.BinaryWriter ([IO.File]::Create($ico)); $w.Write([int16]0); $w.Write([int16]1); $w.Write([int16]$tailles.Count); $at = 6 + 16 * $tailles.Count
for ($i = 0; $i -lt $tailles.Count; $i++) { $w.Write([byte]($tailles[$i] % 256)); $w.Write([byte]($tailles[$i] % 256)); $w.Write([int16]0); $w.Write([int16]1); $w.Write([int16]32); $w.Write([int]$pngs[$i].Length); $w.Write([int]$at); $at += $pngs[$i].Length }; foreach ($x in $pngs) { $w.Write([byte[]]$x) }; $w.Close()
$d = "$env:TEMP\Dossiers"; New-Item -ItemType Directory -Force "$d\Vide", "$d\Plein" | Out-Null; $b = New-Object Drawing.Bitmap 400, 300; $g = [Drawing.Graphics]::FromImage($b); $g.Clear([Drawing.Color]::Tomato); $b.Save("$d\Plein\photo.png")
@("vide|$d\Vide", "plein|$d\Plein", "bureau|$([Environment]::GetFolderPath('Desktop'))", "documents|$([Environment]::GetFolderPath('MyDocuments'))", "images|$([Environment]::GetFolderPath('MyPictures'))", "musique|$([Environment]::GetFolderPath('MyMusic'))", "videos|$([Environment]::GetFolderPath('MyVideos'))", "telechargements|$env:USERPROFILE\Downloads") | Set-Content "$env:TEMP\liste.txt" -Encoding UTF8
function Voir($quand) { "  -- $quand"; powershell -NoProfile -ExecutionPolicy Bypass -File "$PSScriptRoot\teinte.ps1" "$env:TEMP\liste.txt" }
function Photo($nom) { Start-Process explorer "`"$d`""; Start-Sleep 5; $f = @((New-Object -ComObject Shell.Application).Windows())[0]; if ($f) { $f.Document.CurrentViewMode = 1; $f.Document.IconSize = 96; Start-Sleep 2 }; $b = New-Object Drawing.Bitmap ([Windows.Forms.Screen]::PrimaryScreen.Bounds.Width), ([Windows.Forms.Screen]::PrimaryScreen.Bounds.Height); [Drawing.Graphics]::FromImage($b).CopyFromScreen(0, 0, 0, 0, $b.Size); $b.Save("$pwd\captures\S-$Cas-$nom.png"); if ($f) { $f.Quit() } }
function Cle($k, $v, $x) { New-Item -Path $k -Force -ErrorAction SilentlyContinue | Out-Null; New-ItemProperty -Path $k -Name $v -Value $x -PropertyType String -Force | Out-Null }
$guids = 'B4BFCC3A-DB2C-424C-B029-7FE99A87C641', 'FDD39AD0-238F-46AF-ADB4-6C85480369C7', '374DE290-123F-4565-9164-39C4925E467B', '33E28130-4E1E-4676-835A-98395C3BC3BB', '4BD8D571-6D19-48D3-BE97-422220080E43', '18989B1D-99B5-455B-841C-AB7C74E4DDFC'
$espaces = 'B4BFCC3A-DB2C-424C-B029-7FE99A87C641', 'd3162b92-9365-467a-956b-92703aca08af', '088e3905-0323-4b02-9826-5d99428e115f', '24ad3ad4-a569-4530-98e1-ab02f9417aa8', '3dfdf296-dbec-4fb4-81d1-6a3438bcf4de', 'f86fa3ab-70d2-4fc7-9c99-fcbf05467f3a'

$E = 'Software\Microsoft\Windows\CurrentVersion\Explorer'
switch ($Cas) {
  'hklm-dur' { 3, 4 | % { Cle "HKLM:\$E\Shell Icons" "$_" "$ico,0" } }
  'hkcu-dur' { 3, 4 | % { Cle "HKCU:\$E\Shell Icons" "$_" "$ico,0" } }
  'classes-dur' { foreach ($c in 'Directory', 'Folder') { Cle "HKCU:\Software\Classes\$c\DefaultIcon" '(default)' "$ico,0" } }
  'hklm-classes' { foreach ($c in 'Directory', 'Folder') { "  $c était : $((Get-ItemProperty "HKLM:\Software\Classes\$c\DefaultIcon").'(default)')"; Cle "HKLM:\Software\Classes\$c\DefaultIcon" '(default)' "$ico,0" } }
  'hklm-sans-index' { 3, 4 | % { Cle "HKLM:\$E\Shell Icons" "$_" $ico } }
  'tout' { 3, 4 | % { Cle "HKLM:\$E\Shell Icons" "$_" "$ico,0"; Cle "HKCU:\$E\Shell Icons" "$_" "$ico,0" }; foreach ($c in 'Directory', 'Folder') { Cle "HKLM:\Software\Classes\$c\DefaultIcon" '(default)' "$ico,0"; Cle "HKCU:\Software\Classes\$c\DefaultIcon" '(default)' "$ico,0" } }
}
Set-ItemProperty 'HKLM:\SOFTWARE\Microsoft\Windows NT\CurrentVersion\Winlogon' AutoRestartShell 0
[N]::SHChangeNotify(0x8000000, 0x1000, [IntPtr]::Zero, [IntPtr]::Zero); Start-Sleep 2
Stop-Process -Name explorer, dllhost, SearchHost, StartMenuExperienceHost, ShellExperienceHost, ShellHost -Force -ErrorAction SilentlyContinue; Start-Sleep 2; "  Explorateur : $(@(Get-Process explorer -ErrorAction SilentlyContinue).Count)"
Get-ChildItem "$env:LOCALAPPDATA\Microsoft\Windows\Explorer\iconcache*", "$env:LOCALAPPDATA\Microsoft\Windows\Explorer\thumbcache*", "$env:LOCALAPPDATA\IconCache.db" -Force -ErrorAction SilentlyContinue | % { try { Remove-Item $_.FullName -Force -ErrorAction Stop } catch { "  gardé : $($_.TargetObject) $($_.Exception.Message)" } }
Voir 'sans Explorateur, cache vidé'; Start-Process explorer; Start-Sleep 6; Voir 'Explorateur revenu'; Photo 'fin'
