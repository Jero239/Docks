param([string]$Cas)
Add-Type -AssemblyName System.Drawing, System.Windows.Forms; New-Item -ItemType Directory -Force captures | Out-Null
Add-Type 'using System; using System.Runtime.InteropServices; public static class N { [DllImport("shell32")] public static extern void SHChangeNotify(int w, uint f, IntPtr a, IntPtr b); [DllImport("shell32", EntryPoint="SHChangeNotify", CharSet=CharSet.Unicode)] public static extern void Chemin(int w, uint f, [MarshalAs(UnmanagedType.LPWStr)] string a, IntPtr b); [DllImport("shell32", CharSet=CharSet.Unicode)] public static extern void SHUpdateImage(string h, int i, uint f, int n); [DllImport("shell32", CharSet=CharSet.Unicode)] public static extern int Shell_GetCachedImageIndex(string p, int i, uint f); [DllImport("user32", CharSet=CharSet.Unicode)] public static extern IntPtr FindWindowEx(IntPtr p, IntPtr a, string c, string n); [DllImport("user32")] public static extern IntPtr SendMessage(IntPtr h, uint m, IntPtr w, IntPtr l); [DllImport("user32", CharSet=CharSet.Unicode)] public static extern IntPtr SendMessageTimeout(IntPtr h, uint m, IntPtr w, string l, uint f, uint t, out IntPtr r); [DllImport("user32")] public static extern bool SetProcessDPIAware(); }'
# Icône toute bleue (0,80,255)
$tailles = 16, 20, 24, 32, 40, 48, 64, 96, 256; $pngs = foreach ($n in $tailles) { $b = New-Object Drawing.Bitmap $n, $n; $g = [Drawing.Graphics]::FromImage($b); $g.Clear([Drawing.Color]::FromArgb(255, 0, 80, 255)); $g.Dispose(); $m = New-Object IO.MemoryStream; $b.Save($m, [Drawing.Imaging.ImageFormat]::Png); , $m.ToArray() }
$ico = "$env:APPDATA\essai.ico"; $w = New-Object IO.BinaryWriter ([IO.File]::Create($ico)); $w.Write([int16]0); $w.Write([int16]1); $w.Write([int16]$tailles.Count); $at = 6 + 16 * $tailles.Count
for ($i = 0; $i -lt $tailles.Count; $i++) { $w.Write([byte]($tailles[$i] % 256)); $w.Write([byte]($tailles[$i] % 256)); $w.Write([int16]0); $w.Write([int16]1); $w.Write([int16]32); $w.Write([int]$pngs[$i].Length); $w.Write([int]$at); $at += $pngs[$i].Length }; foreach ($x in $pngs) { $w.Write([byte[]]$x) }; $w.Close()
$bur = [Environment]::GetFolderPath('Desktop'); New-Item -ItemType Directory -Force "$bur\Projet" | Out-Null; Start-Sleep 4
function Photo($nom) { $b = New-Object Drawing.Bitmap 1920, 1080; [Drawing.Graphics]::FromImage($b).CopyFromScreen(0, 0, 0, 0, $b.Size); $b.Save("$pwd\captures\S-$Cas-$nom.png"); $n = 0; $j = 0; foreach ($x in 0..149) { foreach ($y in 0..349) { $q = $b.GetPixel(2 * $x, 2 * $y); if ($q.R -lt 30 -and [math]::Abs($q.G - 80) -lt 15 -and $q.B -gt 245) { $n++ }; if ($q.R -gt 240 -and $q.G -gt 190 -and $q.B -lt 150 -and $q.B -gt 60) { $j++ } } }; "  bureau : $nom bleu $n jaune $j" }
function Defview { $v = [IntPtr]::Zero; $pm = [N]::FindWindowEx([IntPtr]::Zero, [IntPtr]::Zero, 'Progman', $null); $v = [N]::FindWindowEx($pm, [IntPtr]::Zero, 'SHELLDLL_DefView', $null); $w = [IntPtr]::Zero; while ($v -eq [IntPtr]::Zero -and ($w = [N]::FindWindowEx([IntPtr]::Zero, $w, 'WorkerW', $null)) -ne [IntPtr]::Zero) { $v = [N]::FindWindowEx($w, [IntPtr]::Zero, 'SHELLDLL_DefView', $null) }; $v }
Photo '0-avant'
$r = 'HKLM:\Software\Microsoft\Windows\CurrentVersion\Explorer\Shell Icons'; New-Item $r -Force | Out-Null; 3, 4 | % { New-ItemProperty $r -Name "$_" -Value "$ico,0" -PropertyType ExpandString -Force | Out-Null }
$z = [IntPtr]::Zero; $x = $z; [N]::SHChangeNotify(0x8000000, 0x1000, $z, $z); Start-Sleep 3; Photo '1-prevenu'
$dv = Defview; "  bureau : fenêtre $dv"
switch ($Cas) {
  'rien' { Start-Sleep 5 }
  'element' { [N]::Chemin(0x2000, 0x1005, "$bur\Projet", $z) }
  'dossier' { [N]::Chemin(0x1000, 0x1005, $bur, $z) }
  'image' { foreach ($f in "$env:WINDIR\System32\shell32.dll", "$env:WINDIR\System32\imageres.dll", $ico) { foreach ($i in 3, 4, 0, -4, -3) { $k = [N]::Shell_GetCachedImageIndex($f, $i, 0); "  bureau : index $f $i = $k"; if ($k -ge 0) { [N]::SHUpdateImage($f, $i, 0, $k) } } }; [N]::SHChangeNotify(0x8000, 0x1003, $z, $z) }
  'taille' { $k = 'HKCU:\Control Panel\Desktop\WindowMetrics'; foreach ($t in '33', '32') { Set-ItemProperty $k 'Shell Icon Size' $t; [void][N]::SendMessageTimeout([IntPtr]0xffff, 0x1A, [IntPtr]0x2A, 'WindowMetrics', 2, 3000, [ref]$x); Start-Sleep 1 }; Remove-ItemProperty $k 'Shell Icon Size' }
  'vue' { $sw = (New-Object -ComObject Shell.Application).Windows(); $h = 0; $m = $sw.GetType().InvokeMember('FindWindowSW', 'InvokeMethod', $null, $sw, @(0, $null, 8, 0, 1)); "  bureau : vue $m"; $m.Document.CurrentViewMode; $m.Document.IconSize; $s = $m.Document.IconSize; $m.Document.IconSize = $s + 16; Start-Sleep 1; $m.Document.IconSize = $s }
  'commande' { [void][N]::SendMessage($dv, 0x111, [IntPtr]0x7103, $z); Start-Sleep 2; Photo '1b-7103'; [void][N]::SendMessage($dv, 0x111, [IntPtr]41504, $z) }
  'contexte' { & "$env:WINDIR\System32\ie4uinit.exe" -show; Start-Sleep 2; Photo '1b-ie4uinit'; & "$env:WINDIR\System32\ie4uinit.exe" -ClearIconCache }
}
Start-Sleep 3; Photo '2-methode'
[N]::SHChangeNotify(0x8000000, 0x1000, $z, $z); [N]::Chemin(0x2000, 0x1005, "$bur\Projet", $z); Start-Sleep 3; Photo '3-element-aussi'
New-Item -ItemType Directory "$bur\Neuf" | Out-Null; Start-Sleep 3; Photo '4-nouveau-dossier'
