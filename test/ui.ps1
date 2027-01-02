# Lance le dock sur un vrai Windows, ouvre chaque panneau, prend des captures et échoue si le journal contient une erreur.
# -Partie 1 : panneau Paramètres et réglages ; 2 : applications et favoris ; 3 : notifications, jeu, raccourci, musique, mise à jour ; 4 : notifications de Windows, page Alléger Windows ; 5 : captures d'écran ; 6 : presse-papiers, couleur et texte ; 7 : barre de Windows et aperçus ; 8 : modes et étagère ; 9 : vidéo ; 0 : tout.
# -Maj : un Docks.exe de numéro plus élevé, pour essayer la mise à jour. -Essai : la version d'essai, pour passer de l'une à l'autre.
param([string]$Exe, [string]$Out = "captures", [int]$Partie = 0, [string]$Maj, [string]$Essai)
if ($Partie -in 0, 5, 9, 12, 23) { $env:DOCKS_VIGNETTES = 600 } # elles attendent la fin des essais ; leur départ s'essaie à part
$ErrorActionPreference = 'Stop'
New-Item -ItemType Directory -Force $Out | Out-Null
Add-Type -AssemblyName System.Windows.Forms, System.Drawing, UIAutomationClient, UIAutomationTypes
Add-Type @'
using System; using System.Runtime.InteropServices;
public static class U {
  [DllImport("user32")] public static extern bool SetProcessDPIAware();
  [DllImport("user32")] public static extern bool SetCursorPos(int x, int y);
  [DllImport("user32")] public static extern void mouse_event(uint f, int x, int y, int d, IntPtr e);
  [DllImport("user32")] public static extern void keybd_event(byte k, byte s, uint f, IntPtr e);
  [DllImport("user32")] public static extern bool SystemParametersInfo(int a, int b, IntPtr c, int d);
  [DllImport("user32", CharSet=CharSet.Unicode)] public static extern bool SystemParametersInfo(int a, int b, string c, int d);
}
'@
# Batterie de la souris : trames de référence, dans les deux langages (aucune souris ici)
$mb = [Reflection.Assembly]::LoadFrom((Resolve-Path $Exe).Path).GetType('Docks.MouseBattery')
function Frame($hex, $len) { $f = New-Object byte[] $len; $i = 0; foreach ($h in $hex -split ' ') { $f[$i++] = [Convert]::ToByte($h, 16) }; , $f }
function Valid($hex, $len, $new) { $mb.GetMethod('IsValidReply').Invoke($null, @([byte[]](Frame $hex $len), [int]$len, [bool]$new)) }
$q = [BitConverter]::ToString($mb.GetMethod('BuildQuery').Invoke($null, @($true)), 0, 8)
if ($q -ne '08-7D-72-02-00-01-07-01') { throw "Trame A9 Pro Max incorrecte : $q" }
if (-not (Valid '08 72 00 02 00 07 01 5B CB 10' 64 $true)) { throw 'Réponse 91 % / 4299 mV refusée' }
if (Valid '08 72 01 02 00 07 01 00 00 00' 64 $true) { throw 'Souris endormie prise pour une réponse' }
if (Valid '08 72 00 02 00 07 01 00 00 00' 64 $true) { throw 'Réponse vide acceptée' }
if (-not (Valid '08 04 00 00 00 02 50 00 0F A0' 17 $false)) { throw 'Ancien langage refusé' }
'ok : trames de la batterie'
# Alertes de batterie : une seule fois par palier, réarmées par la charge
$ba = $mb.Assembly.GetType('Docks.BatteryAlert'); $al = [Activator]::CreateInstance($ba, $true)
$got = foreach ($v in '45', '21', '20', '19', '21', '18', '10', '9', '12', '40c', '99c', '100c', '100c', '60', '20') { $m = $ba.GetMethod('Next').Invoke($al, @([int]($v -replace 'c'), ($v -like '*c'))); if ($m) { "$v=$m" } }
if (($got -join ' ') -ne '20=20 10=10 100c=100 20=20') { throw "Alertes de batterie : $($got -join ' ')" }
$di = $mb.Assembly.GetType('Docks.Disks').GetMethod('Low'); $known = [Collections.Generic.List[string]]::new()
$got = foreach ($v in 200, 14, 13, 17, 12, 30, 9) { [int]$di.Invoke($null, [object[]]@('C:', [long]($v * 1GB), [long](500GB), $known.PSObject.BaseObject)) }
if (($got -join '') -ne '0100001') { throw "Alertes de disque : $($got -join '')" }
'ok : alertes de batterie et de disque'
# Versions en ligne : réponse de GitHub, et empreinte du fichier
$up = $mb.Assembly.GetType('Docks.Updater'); $np_ = [Reflection.BindingFlags]'NonPublic,Static'
function Online($tag, $url, $sha) {
  $j = '{"tag_name":"' + $tag + '","assets":[{"name":"autre.txt"},{"name":"Docks.zip","browser_download_url":"' + $url + '","digest":"' + $sha + '"}]}'
  $x = [object[]]@([IO.MemoryStream]::new([Text.Encoding]::UTF8.GetBytes($j)).PSObject.BaseObject, [Version]'1.1.0.0', $null, $null, $null); [int]$up.GetMethod('Parse', $np_).Invoke($null, $x)
}
$u0 = 'https://github.com/jero239/docks/releases/download/v1.2.0/Docks.zip'; $s0 = 'sha256:' + '0' * 64
$got = (Online 'v1.2.0' $u0 $s0), (Online 'v1.1.0' $u0 $s0), (Online 'v1.2.0' 'https://exemple.com/Docks.zip' $s0), (Online 'v1.2.0' $u0 ''), (Online 'nightly' $u0 $s0), (Online 'v1.1.0-essai.2' $u0 $s0)
if (($got -join '') -ne '100001') { throw "Versions en ligne : $($got -join '')" }
$src = "$env:TEMP\source.zip"; Set-Content $src 'essai'; $h = (Get-FileHash $src).Hash; $dn = $up.GetMethod('Download', $np_)
$dn.Invoke($null, [object[]]@("file:///$($src -replace '\\', '/')", $h, "$env:TEMP\recu.zip")); $bad = $false
try { $dn.Invoke($null, [object[]]@("file:///$($src -replace '\\', '/')", ('0' * 64), "$env:TEMP\recu.zip")) } catch { $bad = $true }
if (-not $bad) { throw 'Fichier modifié accepté' }
'ok : versions en ligne'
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

$run = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Run'
if ($Partie -in 0, 4) {
  # Machine de test : la lecture des notifications y est coupée au départ, alors que Windows 11 la permet.
  $cs = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\CapabilityAccessManager\ConsentStore\userNotificationListener'; New-Item "$cs\NonPackaged" -Force | Out-Null; Set-ItemProperty $cs Value Allow; Set-ItemProperty "$cs\NonPackaged" Value Allow
  if (-not (Test-Path $run)) { New-Item $run -Force | Out-Null }; 1..16 | % { Set-ItemProperty $run ('Essai {0:00}' -f $_) '"C:\Windows\System32\notepad.exe" /x' }
}
$pg = $mb.Assembly.GetType('Docks.Lighten').GetMethod('Program')
$got = foreach ($v in '"C:\Program Files (x86)\Steam\steam.exe" -silent', 'C:\Program Files\A b\x.exe /q', '"C:\U\Discord\Update.exe" --processStart Discord.exe', 'outil') { $pg.Invoke($null, @($v)) }
if (($got -join ' ') -ne 'steam.exe x.exe Discord.exe outil') { throw "Programmes au démarrage : $($got -join ' ')" }
"--- Diagnostic"
Start-Process $Exe '--diagnostic --quiet' -Wait
Get-Content "$env:APPDATA\Docks\diagnostic.txt" -Encoding UTF8

if ($Partie -ne 16) { $env:DOCKS_DOSSIERS = "1" } # sans la notification qui propose les dossiers façon Mac
if ($Partie -in 0, 1, 9, 14, 15, 16) { $env:DOCKS_FINDER = "0" } # ces parties se servent de l'Explorateur ; la partie 17 essaie le Finder à sa place
if ($Partie -notin 14, 24) { $env:DOCKS_BARRE = "1" } # la barre de Windows reste, sauf dans la partie qui essaie les docks principaux
if ($Partie -in 1, 3) { $env:DOCKS_APPLIS = "$env:TEMP\applis.txt"; $l = "$env:WINDIR\explorer.exe;0.8;0", "$env:ProgramFiles\Google\Chrome\Application\chrome.exe;0.45;0", "$env:ProgramFiles\Mozilla Firefox\firefox.exe;1;1"; if ($Partie -eq 3) { $l += 'notepad', 'taskmgr', 'write', 'calc', 'mspaint' | % { "$env:WINDIR\System32\$_.exe;0.6;0" } }; Set-Content $env:DOCKS_APPLIS $l -Encoding UTF8 } # des applis qui font du son
if ($Partie -in 0, 8, 11) { $env:DOCKS_ECRAN = "$env:TEMP\ecran.txt"; Set-Content $env:DOCKS_ECRAN 80 } # un écran réglable, que cette machine n'a pas
if ($Partie -in 0, 11) { # des taux de change qui ne bougent pas
  $x = "$env:TEMP\taux.xml"; Set-Content $x '<E xmlns="http://www.ecb.int/vocabulary/2002-08-01/eurofxref"><Cube><Cube time="2026-12-24"><Cube currency="USD" rate="1.1"/><Cube currency="GBP" rate="0.85"/><Cube currency="JPY" rate="170.5"/><Cube currency="CHF" rate="0.93"/><Cube currency="CAD" rate="1.6"/></Cube></Cube></E>'; $env:DOCKS_TAUX = "file:///$($x.Replace('\', '/'))"
}
if ($Partie -in 0, 12) { # un faux Voicemeeter, fermé au départ : le vrai installe un pilote
  $env:DOCKS_VOICEMEETER = "$env:TEMP\vm"; New-Item -ItemType Directory -Force $env:DOCKS_VOICEMEETER | Out-Null; Set-Content "$env:DOCKS_VOICEMEETER\ouvert.txt" 0
  gcc -shared -O1 -o "$env:DOCKS_VOICEMEETER\VoicemeeterRemote64.dll" "$PSScriptRoot\voicemeeter\faux.c"; if ($LASTEXITCODE -ne 0) { throw 'Faux Voicemeeter non compilé' }
}
# Ce que prennent la barre de Windows et le dock, comme dans le Gestionnaire des tâches (mémoire privée), et leur processeur
function Pese($quand, $s) {
  $l = 'Docks', 'explorer', 'StartMenuExperienceHost', 'SearchHost', 'ShellExperienceHost', 'ShellHost', 'TextInputHost', 'dwm'; $a = @{}; Get-Process $l -ErrorAction SilentlyContinue | % { $a[$_.Id] = $_.TotalProcessorTime }; Start-Sleep $s
  "Poids, $quand :"; $pm = @{}; Get-CimInstance Win32_PerfFormattedData_PerfProc_Process | % { $pm[[int]$_.IDProcess] = $_.WorkingSetPrivate }
  Get-Process $l -ErrorAction SilentlyContinue | ? { $a.ContainsKey($_.Id) } | % { "  {0,-24} {1,5:0} Mo ; {2:0.00} % d'un coeur ; {3} fils ; {4} objets" -f $_.Name, ($pm[$_.Id] / 1MB), (($_.TotalProcessorTime - $a[$_.Id]).TotalSeconds / $s * 100), $_.Threads.Count, $_.HandleCount }
}
if ($Partie -eq 14) { # trois jeux Steam : une icône perdue mais un programme, une icône perdue et rien d'autre qu'une image, une icône encore là
  $st = "$env:TEMP\Steam"; $menu = "$env:APPDATA\Microsoft\Windows\Start Menu\Programs\Steam"; New-Item -ItemType Directory -Force $menu, "$st\steamapps\common\Budget Roulette\bin", "$st\appcache\librarycache\900002" | Out-Null; New-Item -Force 'HKCU:\Software\Valve\Steam' | Out-Null; Set-ItemProperty 'HKCU:\Software\Valve\Steam' SteamPath ($st -replace '\\', '/')
  $grand = (Get-ChildItem "$env:ProgramFiles\Google\Chrome\Application\chrome.exe", "${env:ProgramFiles(x86)}\Microsoft\Edge\Application\msedge.exe" -ErrorAction SilentlyContinue)[0].FullName; Copy-Item $grand "$st\steamapps\common\Budget Roulette\bin\BudgetRoulette.exe"; Copy-Item "$env:WINDIR\System32\notepad.exe" "$st\steamapps\common\Budget Roulette\UnityCrashHandler64.exe"
  Set-Content "$st\steamapps\appmanifest_900001.acf" "`"AppState`"`n{`n`t`"appid`"`t`t`"900001`"`n`t`"name`"`t`t`"Budget Roulette`"`n`t`"installdir`"`t`t`"Budget Roulette`"`n}"
  Add-Type -AssemblyName System.Drawing; $im = New-Object Drawing.Bitmap 32, 32; $g = [Drawing.Graphics]::FromImage($im); $g.Clear([Drawing.Color]::Crimson); $im.Save("$st\appcache\librarycache\900002\0123456789abcdef0123456789abcdef01234567.jpg", [Drawing.Imaging.ImageFormat]::Jpeg)
  $n = 0; foreach ($j in @('Budget Roulette', 'C:\perdu.ico'), @('Data Center Tycoon', 'C:\perdu.ico'), @('Encore La', "$PWD\src\app.ico")) { $n++; Set-Content "$menu\$($j[0]).url" "[InternetShortcut]`r`nURL=steam://rungameid/90000$n`r`nIconFile=$($j[1])`r`nIconIndex=0" }
}
if ($Partie -eq 14) { Start-Sleep 5; Pese 'sans le dock' 20; $pr = @(Get-ChildItem 'HKCU:\Control Panel\NotifyIconSettings' -ErrorAction SilentlyContinue | ? { (Get-ItemProperty $_.PSPath).IsPromoted -eq 1 }).Count; "Icônes gardées sur la barre : $pr" }
if ($Partie -in 22, 30, 31) {
  # Un faux service de paroles : un titre en rythme, un trouvé seulement par la recherche, un sans rythme, un instrumental ; les autres n'existent pas. « panne.txt » le fait tomber.
  Remove-Item "$env:TEMP\panne.txt", "$env:TEMP\demandes.txt" -ErrorAction SilentlyContinue; $env:DOCKS_PAROLES = 'http://localhost:8098'; $env:DOCKS_CARTE = 1; $env:DOCKS_APPLIS = "$env:TEMP\applis.txt"; Set-Content $env:DOCKS_APPLIS "$env:TEMP\Lecteur.exe;0.6;0" -Encoding UTF8; $faux = "$env:TEMP\paroles.ps1"; Set-Content $faux -Encoding UTF8 @'
$vers = 'La ville dort encore un peu', 'Et moi je compte les fenêtres', 'Une lumière au bout du quai', 'Le premier train va disparaître', 'Je garde un peu de ton été dans la poche de mon manteau, avec le bruit de la mer', 'On ira plus loin', 'On ira plus haut', 'Même si la pluie nous rattrape', '', 'Et quand le jour se lève enfin', 'Tu chantes encore dans ma tête', 'On ira plus loin', 'On ira plus haut', 'Rien ne presse', 'La ville dort encore un peu'
$lrc = '[ar:Une artiste]'; $s = 6; foreach ($v in $vers) { $lrc += "`n[{0:00}:{1:00}.50] {2}" -f [Math]::Floor($s / 60), ($s % 60), $v; $s += $(if ($v) { 3 } else { 7 }) }
$l = New-Object Net.HttpListener; $l.Prefixes.Add('http://localhost:8098/'); $l.Start()
while ($true) {
  $c = $l.GetContext(); $u = [Uri]::UnescapeDataString($c.Request.RawUrl); Add-Content "$env:TEMP\demandes.txt" $u -Encoding UTF8; $r = $null
  if ($u -like '/api/get*track_name=Un titre&artist_name=Une artiste&duration=70*') { $r = @{ duration = 70.0; instrumental = $false; plainLyrics = 'x'; syncedLyrics = $lrc } }
  if ($u -like '/api/get*track_name=Mélodie*') { $r = @{ duration = 70.0; instrumental = $false; plainLyrics = 'x'; syncedLyrics = $lrc } }
  if ($u -like '/api/search*') { $r = @(); if ($u -like '*track_name=La vidéo&artist_name=Une artiste*') { $r = @(@{ duration = 200.0; syncedLyrics = "[00:01.00] Trop longue" }, @{ duration = 66.0; syncedLyrics = "[00:01.00] La bonne version`n[00:20.00] La suite" }) }; if ($u -like '*Sans rythme*') { $r = @(@{ duration = 70.0; instrumental = $false; plainLyrics = ($vers -join "`n"); syncedLyrics = $null }) }; if ($u -like '*Muette*') { $r = @(@{ duration = 70.0; instrumental = $true; plainLyrics = $null; syncedLyrics = $null }) } }
  if ($u -like '/api/get*track_name=Mot à mot*') { $r = @{ duration = 70.0; syncedLyrics = "[00:02.00] <00:02.00> Je <00:02.60> tiens <00:03.20> longtemps <00:06.20>`n[00:09.00] La suite" } }
  $c.Response.StatusCode = if (Test-Path "$env:TEMP\panne.txt") { 500 } elseif ($null -eq $r) { 404 } else { 200 }
  $b = [Text.Encoding]::UTF8.GetBytes((ConvertTo-Json $r -Depth 4)); $c.Response.ContentType = 'application/json; charset=utf-8'; $c.Response.OutputStream.Write($b, 0, $b.Length); $c.Response.Close()
}
'@
  Start-Process pwsh -WindowStyle Hidden -ArgumentList '-NoProfile', '-File', $faux
}
if ($Partie -in 30, 31) {
  # La machine n'a pas de son : un rythme régulier. Et un faux Spotify : son premier accès ne vaut que pour une demande, il faut donc le renouveler.
  $env:DOCKS_RYTHME = 100; $env:DOCKS_SPOTIFY = 'http://localhost:8099'; Remove-Item "$env:TEMP\spotify.txt" -ErrorAction SilentlyContinue; $faux = "$env:TEMP\spotify.ps1"; Set-Content $faux -Encoding UTF8 @'
Add-Type -AssemblyName System.Drawing; $n = 0; $vu = @{}; $l = New-Object Net.HttpListener; $l.Prefixes.Add('http://localhost:8099/'); $l.Start()
function Titre($x, $i) { @{ name = $x; artists = @(@{ name = 'Un groupe' }, @{ name = 'Une voix' }); album = @{ images = @(@{ url = "http://localhost:8099/image/$i"; width = 300 }) } } }
while ($true) {
  $c = $l.GetContext(); $u = $c.Request.RawUrl; $corps = (New-Object IO.StreamReader $c.Request.InputStream).ReadToEnd(); $acces = "$($c.Request.Headers['Authorization'])"; Add-Content "$env:TEMP\spotify.txt" "$($c.Request.HttpMethod) $u | $corps | $acces" -Encoding UTF8; $r = $null; $code = 200; $b = $null
  if ($u -like '/authorize*') { $q = [Web.HttpUtility]::ParseQueryString($c.Request.Url.Query); $c.Response.Redirect("$($q['redirect_uri'])?code=un-code&state=$($q['state'])"); $c.Response.Close(); continue }
  if ($u -eq '/api/token') { $n++; $r = @{ access_token = "acces-$n"; refresh_token = "retour-$n"; expires_in = 3600; token_type = 'Bearer' } }
  elseif ($u -like '/v1/*' -and ($acces -ne "Bearer acces-$n" -or ($n -eq 1 -and $vu[$acces]))) { $code = 401; $r = @{ error = 'périmé' } }
  elseif ($u -eq '/v1/me/player/queue') { $vu[$acces] = 1; $r = @{ queue = @((Titre 'Demain matin' 1), (Titre 'Les grandes marées, version longue' 2), (Titre 'Néon' 3), (Titre 'Dernier bus' 4), (Titre 'Trop loin dans la file' 5)) } }
  elseif ($u -like '/v1/me/player/recently-played*') { $r = @{ items = @(@{ track = (Titre 'Hier soir' 6) }, @{ track = (Titre 'Avant-hier' 7) }) } }
  elseif ($u -like '/image/*') { $i = [int]($u -split '/')[-1]; $im = New-Object Drawing.Bitmap 300, 300; $g = [Drawing.Graphics]::FromImage($im); $g.Clear([Drawing.Color]::FromArgb((40 * $i) % 255, (90 * $i) % 255, (150 * $i) % 255)); $g.FillEllipse([Drawing.Brushes]::White, 90, 90, 120, 120); $m = New-Object IO.MemoryStream; $im.Save($m, [Drawing.Imaging.ImageFormat]::Png); $b = $m.ToArray() }
  else { $code = 404 }
  if ($null -eq $b) { $b = [Text.Encoding]::UTF8.GetBytes((ConvertTo-Json $r -Depth 6)); $c.Response.ContentType = 'application/json; charset=utf-8' }; $c.Response.StatusCode = $code; $c.Response.OutputStream.Write($b, 0, $b.Length); $c.Response.Close()
}
'@
  Start-Process pwsh -WindowStyle Hidden -ArgumentList '-NoProfile', '-File', $faux
}
if ($Partie -eq 21) {
  # Une semaine déjà comptée, plus un jour trop vieux pour elle, le mois d'il y a trois mois, et un de plus d'un an ; et on est « parti » au bout de 20 s au lieu de 5 min
  Add-Type -AssemblyName System.Security.Cryptography.ProtectedData, System.Windows.Forms; $env:DOCKS_ABSENT = 20; $w32 = "$env:WINDIR\System32"; New-Item -ItemType Directory -Force "$env:APPDATA\Docks" | Out-Null
  $jours = foreach ($i in 7..0) { $h = @(9, 2.2, 3.4, 1.1, 0, 4.6, 5.3, 1.5)[7 - $i]; if ($h) { @{ Day = (Get-Date).AddDays(-$i).ToString('yyyy-MM-dd'); Apps = @(@{ Name = 'Roblox Player'; Path = "$w32\mspaint.exe"; Seconds = $h * 1800 }, @{ Name = 'Discord'; Path = "${env:ProgramFiles(x86)}\Microsoft\Edge\Application\msedge.exe"; Seconds = $h * 900 }) + @(1..8 | % { @{ Name = "Appli $_"; Path = "$w32\cmd.exe"; Seconds = $h * 900 / (9 + $_) } }) } } }
  $jours = @($jours) + @(@(3, 40), @(14, 99) | % { @{ Day = (Get-Date -Day 1).AddMonths(-$_[0]).ToString('yyyy-MM'); Apps = @(@{ Name = 'Roblox Player'; Path = "$w32\mspaint.exe"; Seconds = $_[1] * 3600 }, @{ Name = 'Vieux jeu'; Path = "$w32\calc.exe"; Seconds = 7200 }) } })
  [IO.File]::WriteAllBytes("$env:APPDATA\Docks\temps.bin", [Security.Cryptography.ProtectedData]::Protect([Text.Encoding]::UTF8.GetBytes((ConvertTo-Json @($jours) -Depth 5)), $null, 'CurrentUser'))
}
$note = Start-Process notepad -PassThru; Start-Sleep 2
[U]::SetCursorPos(300, 500) | Out-Null
$p = Start-Process $Exe -PassThru; Start-Sleep 6
if ($p.HasExited) { Get-Content "$env:APPDATA\Docks\docks.log"; throw "Le dock s'est arrêté (code $($p.ExitCode))" }
$t0 = Get-Date; while ([Windows.Forms.Screen]::PrimaryScreen.WorkingArea.Width -eq 1920 -and ((Get-Date) - $t0).TotalSeconds -lt 20) { Start-Sleep -Milliseconds 300 }; $ms = [int]((Get-Date) - $t0).TotalMilliseconds; if ($ms -gt 300) { "Machine lente : dock là $ms ms plus tard"; Start-Sleep 3 }
"Zone de travail : " + [Windows.Forms.Screen]::PrimaryScreen.WorkingArea
Shot '01-repos-sombre'

$A = [Windows.Automation.AutomationElement]; $T = [Windows.Automation.TreeScope]
$c1 = New-Object Windows.Automation.PropertyCondition $A::ProcessIdProperty, $p.Id
function Tile($id) {
  $c2 = New-Object Windows.Automation.PropertyCondition $A::AutomationIdProperty, $id
  foreach ($w in $A::RootElement.FindAll($T::Children, $c1)) { $e = $w.FindFirst($T::Descendants, $c2); if ($e) { return $e } }
}

# Un faux lecteur de musique (test/lecteur.cs) ; Boutons donne ceux qu'il a reçus depuis la dernière fois.
function Lecteur($titre, [switch]$couleurs) {
  Add-Type -AssemblyName System.Drawing; $img = New-Object Drawing.Bitmap 600, 600; $g = [Drawing.Graphics]::FromImage($img); $g.Clear([Drawing.Color]::MidnightBlue); $g.FillEllipse([Drawing.Brushes]::Gold, 120, 120, 360, 360); if ($couleurs) { $z = New-Object Drawing.Rectangle 0, 0, 600, 600; $g.FillRectangle((New-Object Drawing.Drawing2D.LinearGradientBrush $z, ([Drawing.Color]::FromArgb(250, 120, 70)), ([Drawing.Color]::FromArgb(60, 30, 120)), 70), $z); $g.FillEllipse((New-Object Drawing.SolidBrush ([Drawing.Color]::FromArgb(255, 214, 120))), 330, 90, 170, 170); foreach ($q in 0..4) { $g.FillPie((New-Object Drawing.SolidBrush ([Drawing.Color]::FromArgb(40 + 8 * $q, 20 + 14 * $q, 90 + 12 * $q))), (-200 + 160 * $q), (330 + 25 * $q), 420, 520, 180, 180) } }; $img.Save("$env:TEMP\pochette.png")
  $f = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319"; $m = "$env:WINDIR\System32\WinMetadata"; & "$f\csc.exe" /nologo /target:winexe /codepage:65001 "/out:$env:TEMP\Lecteur.exe" "/r:$f\System.Runtime.dll" "/r:$f\System.Threading.Tasks.dll" "/r:$f\System.Runtime.InteropServices.WindowsRuntime.dll" "/r:$m\Windows.Foundation.winmd" "/r:$m\Windows.Media.winmd" "/r:$m\Windows.Storage.winmd" "$PSScriptRoot\lecteur.cs" | Out-Host
  $plus = ''; if ($titre) { $plus = " `"$env:TEMP\titre.txt`" `"$env:TEMP\position.txt`""; Set-Content "$env:TEMP\titre.txt" $titre -Encoding UTF8 }; Remove-Item "$env:TEMP\pause", "$env:TEMP\boutons.txt" -ErrorAction SilentlyContinue; Start-Process "$env:TEMP\Lecteur.exe" "`"$env:TEMP\pochette.png`" `"$env:TEMP\pause`" `"$env:TEMP\boutons.txt`"$plus" -PassThru -WindowStyle Hidden
}
function Boutons { Start-Sleep 1; $b = "$(Get-Content "$env:TEMP\boutons.txt" -ErrorAction SilentlyContinue)".Trim(); Remove-Item "$env:TEMP\boutons.txt" -ErrorAction SilentlyContinue; "Boutons reçus : $b" | Out-Host; $b }
# Les autres boutons de la souris : le milieu, ceux de côté (1 et 2), et la molette
function Presse($x, $y, $quoi) {
  [U]::SetCursorPos([int]$x, [int]$y) | Out-Null; Start-Sleep -Milliseconds 400
  if ($quoi -eq 'milieu') { [U]::mouse_event(0x20, 0, 0, 0, [IntPtr]::Zero); Start-Sleep -Milliseconds 60; [U]::mouse_event(0x40, 0, 0, 0, [IntPtr]::Zero) }
  elseif ($quoi -like 'cran*') { [U]::mouse_event(0x800, 0, 0, $(if ($quoi -eq 'cran+') { 120 } else { -120 }), [IntPtr]::Zero) }
  else { [U]::mouse_event(0x80, 0, 0, $quoi, [IntPtr]::Zero); Start-Sleep -Milliseconds 60; [U]::mouse_event(0x100, 0, 0, $quoi, [IntPtr]::Zero) }
  Start-Sleep -Milliseconds 700
}
# De vrais clics, comme à la souris
function Click-At($x, $y, $right) {
  [U]::SetCursorPos([int]$x, [int]$y) | Out-Null; Start-Sleep -Milliseconds 350
  if ($right) { [U]::mouse_event(8, 0, 0, 0, [IntPtr]::Zero); Start-Sleep -Milliseconds 60; [U]::mouse_event(16, 0, 0, 0, [IntPtr]::Zero) }
  else { [U]::mouse_event(2, 0, 0, 0, [IntPtr]::Zero); Start-Sleep -Milliseconds 60; [U]::mouse_event(4, 0, 0, 0, [IntPtr]::Zero) }
  Start-Sleep -Milliseconds 700
}
function Center($e) { $r = $e.Current.BoundingRectangle; @(($r.X + $r.Width / 2), ($r.Y + $r.Height / 2)) }
# On vise la position au repos : quand le dock est agrandi, les cases se déplacent avec la souris.
function Click-Tile($id) { [U]::SetCursorPos(300, 500) | Out-Null; Start-Sleep -Milliseconds 500; $t0 = Get-Date; while (-not ($e = Tile $id)) { if (((Get-Date) - $t0).TotalSeconds -gt 6) { Shot 'echec-case'; Charge | Out-Host; throw "Case absente : $id" }; Start-Sleep -Milliseconds 200 }; $ms = [int]((Get-Date) - $t0).TotalMilliseconds; if ($ms -gt 1000) { "  $id s'est fait attendre : $ms ms" | Out-Host }; $c = Center $e; Click-At $c[0] $c[1] }
function Named($name) {
  # Interrupteurs seulement : une case du dock peut porter le même nom.
  $c2 = New-Object Windows.Automation.AndCondition (New-Object Windows.Automation.PropertyCondition $A::NameProperty, $name), (New-Object Windows.Automation.PropertyCondition $A::ControlTypeProperty, ([Windows.Automation.ControlType]::CheckBox))
  foreach ($w in $A::RootElement.FindAll($T::Children, $c1)) { $e = $w.FindFirst($T::Descendants, $c2); if ($e) { return $e } }
}
function Click-Named($name) {
  $e = Named $name; if (-not $e) { throw "Élément introuvable : $name" }
  $si = $null; if ($e.TryGetCurrentPattern([Windows.Automation.ScrollItemPattern]::Pattern, [ref]$si)) { $si.ScrollIntoView() }
  $c = Center $e; Click-At $c[0] $c[1]
}
function Click-Reglage($n) { $t0 = Get-Date; while (-not ($e = Named $n)) { if (((Get-Date) - $t0).TotalSeconds -gt 6) { Shot 'echec-reglage'; Charge | Out-Host; throw "Réglage absent : $n" }; Start-Sleep -Milliseconds 200 }; $ms = [int]((Get-Date) - $t0).TotalMilliseconds; if ($ms -gt 1000) { "  $n s'est fait attendre : $ms ms" | Out-Host }; $e.SetFocus(); Start-Sleep -Milliseconds 700; Click-Named $n } # même plus bas dans la page
function Outside { Click-At 700 980 }
# En cas d'échec : la machine était-elle occupée, et par quoi ?
function Charge { $p0 = @{}; Get-Process | ? CPU | % { $p0[$_.Id] = $_.CPU }; Start-Sleep 1; "Charge : $((Get-Process | ? { $_.CPU } | % { [pscustomobject]@{ N = $_.ProcessName; C = $_.CPU - [double]$p0[$_.Id] } } | Sort-Object C -Descending | Select-Object -First 6 | % { "$($_.N) $([int]($_.C * 100)) %" }) -join ', ') ; $env:NUMBER_OF_PROCESSORS cœurs" }
function Check($what, $ok) { if (-not $ok) { Shot 'echec'; Charge; if (Test-Path "$env:APPDATA\Docks\docks.log") { Get-Content "$env:APPDATA\Docks\docks.log" -Encoding UTF8 }; throw "ÉCHEC : $what" }; "ok : $what" }
function Panels-Open { @($A::RootElement.FindAll($T::Children, $c1)).Count - 1 }
function State($id) { (Tile $id).Current.ItemStatus }
$t1 = New-Object Windows.Automation.PropertyCondition $A::ControlTypeProperty, ([Windows.Automation.ControlType]::Button)
# Pendant qu'une fenêtre se ferme, Windows en oublie parfois d'autres dans sa liste : on regarde de nouveau, 6 s au plus.
function Click-Row($like) { $t0 = Get-Date; do { foreach ($w in $A::RootElement.FindAll($T::Children, $c1)) { foreach ($e in $w.FindAll($T::Descendants, $t1)) { if ($e.Current.Name -like $like) { $c = Center $e; Click-At $c[0] $c[1]; return } } }; Start-Sleep -Milliseconds 200 } while (((Get-Date) - $t0).TotalSeconds -lt 6); Shot 'echec-ligne'; throw "Ligne introuvable : $like" }
# La grande fenêtre des réglages, sur une rubrique ; elle reste ouverte jusqu'à ce qu'on la ferme
function Ouvrir($id) { Start-Sleep 1 <# un panneau qui se ferme se lit encore #>; foreach ($i in 1..3) { if (Tile 'cc-settings') { Start-Sleep -Milliseconds 400; if (Tile 'cc-settings') { break } }; if ($i -gt 1) { '  Paramètres pas ouvert : nouvel essai' | Out-Host }; Click-Tile 'settings'; Start-Sleep 1 }; Click-Tile 'cc-settings'; Start-Sleep 1; Click-Tile "set-$id"; Start-Sleep 1 }
function Fermer { foreach ($i in 1..3) { Click-Tile 'set-close'; Start-Sleep -Milliseconds 500; if (-not (Tile 'set-close')) { return } }; 'La fenêtre des réglages ne se ferme pas' | Out-Host }
function Click-Named-Button($n, [switch]$montrer) { foreach ($w in $A::RootElement.FindAll($T::Children, $c1)) { $e = $w.FindFirst($T::Descendants, (New-Object Windows.Automation.AndCondition $t1, (New-Object Windows.Automation.PropertyCondition $A::NameProperty, $n))); if ($e) { if ($montrer) { $e.SetFocus(); Start-Sleep -Milliseconds 700 }; $c = Center $e; Click-At $c[0] $c[1]; return } }; throw "Bouton introuvable : $n" }
function Toast-On { [bool]$A::RootElement.FindFirst($T::Children, (New-Object Windows.Automation.AndCondition $c1, (New-Object Windows.Automation.PropertyCondition $A::AutomationIdProperty, 'notif'))) }
function Toast-Text { $e = $A::RootElement.FindFirst($T::Children, (New-Object Windows.Automation.AndCondition $c1, (New-Object Windows.Automation.PropertyCondition $A::AutomationIdProperty, 'notif'))); if ($e) { $e.Current.Name } }
function Wait-Toast($like) { 1..60 | % { $x = Toast-Text; if ($x -like $like) { return $true }; Start-Sleep -Milliseconds 300 }; "Dernière notification : $(Toast-Text)" | Out-Host; $false }
function Keys { $k = $args; foreach ($x in $k) { [U]::keybd_event($x, 0, 0, [IntPtr]::Zero); Start-Sleep -Milliseconds 40 }; [array]::Reverse($k); foreach ($x in $k) { [U]::keybd_event($x, 0, 2, [IntPtr]::Zero); Start-Sleep -Milliseconds 40 }; Start-Sleep 1 }
function Regler($nom, $v) {
  $t0 = Get-Date; do { $e = @(foreach ($w in $A::RootElement.FindAll($T::Children, $c1)) { $w.FindFirst($T::Descendants, (New-Object Windows.Automation.AndCondition (New-Object Windows.Automation.PropertyCondition $A::NameProperty, $nom), (New-Object Windows.Automation.PropertyCondition $A::ControlTypeProperty, ([Windows.Automation.ControlType]::Slider)))) }
  ) -ne $null; if (-not $e) { Start-Sleep -Milliseconds 300 } } while (-not $e -and ((Get-Date) - $t0).TotalSeconds -lt 10)
  @($e)[0].GetCurrentPattern([Windows.Automation.RangeValuePattern]::Pattern).SetValue($v); Start-Sleep 1
}
function Curseur($nom) { @(foreach ($w in $A::RootElement.FindAll($T::Children, $c1)) { $w.FindFirst($T::Descendants, (New-Object Windows.Automation.AndCondition (New-Object Windows.Automation.PropertyCondition $A::NameProperty, $nom), (New-Object Windows.Automation.PropertyCondition $A::ControlTypeProperty, ([Windows.Automation.ControlType]::Slider)))) }) -ne $null | Select-Object -First 1 }
function Opacity($v) {
  Regler 'Opacité du fond' $v
  Check "opacité $v enregistrée" ([Math]::Abs((Get-Content "$env:APPDATA\Docks\settings.json" -Raw | ConvertFrom-Json).Opacity - $v) -lt .011)
}
function Win($id) { $A::RootElement.FindAll($T::Children, (New-Object Windows.Automation.AndCondition $c1, (New-Object Windows.Automation.PropertyCondition $A::AutomationIdProperty, $id))) }
Add-Type 'using System; using System.Diagnostics; using System.Runtime.InteropServices; using System.Threading; public static class Slide { [StructLayout(LayoutKind.Sequential)] public struct R { public int L, T, Rr, Bb; } [DllImport("user32")] static extern bool GetWindowRect(IntPtr h, out R r); public static volatile int Far; public static volatile bool Gone; public static void Watch(IntPtr h) { Far = 0; Gone = false; var th = new Thread(() => { R r; var t = Stopwatch.StartNew(); while (t.ElapsedMilliseconds < 20000) { if (!GetWindowRect(h, out r)) { Gone = true; return; } if (r.L > Far) Far = r.L; Thread.Sleep(4); } }); th.IsBackground = true; th.Start(); } }'
# Filme une fenêtre pendant qu'elle bouge : ses positions, quand elle se réduit ou disparaît, et des images de l'écran
if ($Partie -eq 14) {
@"
using System; using System.Collections.Generic; using System.Diagnostics; using System.Drawing; using System.IO; using System.Linq; using System.Runtime.InteropServices; using System.Threading;
static class Film {
  [StructLayout(LayoutKind.Sequential)] struct R { public int L, T, Rr, Bb; } [DllImport("user32")] static extern bool GetWindowRect(IntPtr h, out R r); [DllImport("user32")] static extern bool IsIconic(IntPtr h); [DllImport("user32")] static extern bool IsWindow(IntPtr h); [DllImport("user32")] static extern short GetAsyncKeyState(int k);
  [DllImport("user32", CharSet = CharSet.Unicode)] static extern IntPtr FindWindow(string c, string n); [DllImport("user32")] static extern bool IsWindowVisible(IntPtr h); [DllImport("user32")] static extern int GetWindowLong(IntPtr h, int i); [DllImport("user32")] static extern bool GetLayeredWindowAttributes(IntPtr h, out uint k, out byte a, out uint f);
  // Se voit-elle vraiment ? Le dock garde les fenêtres de Windows transparentes.
  static bool Bare(string c) { var h = FindWindow(c, null); uint k, f; byte a; return h != IntPtr.Zero && IsWindowVisible(h) && !((GetWindowLong(h, -20) & 0x80000) != 0 && GetLayeredWindowAttributes(h, out k, out a, out f) && (f & 2) != 0 && a <= 1); }
  static long click = -1, small = -1, gone = -1, ours = -1; static int popup, bar;
  static void Main(string[] a) {
    var h = new IntPtr(long.Parse(a[0])); int ms = int.Parse(a[1]); var t = Stopwatch.StartNew(); var all = new List<Bitmap>(); var at = new List<long>(); var path = new List<string>();
    var shoot = new Thread(() => { while (t.ElapsedMilliseconds < ms && all.Count < 40) { if (click < 0) { Thread.Sleep(3); continue; } var b = new Bitmap(1920, 1080); using (var g = Graphics.FromImage(b)) g.CopyFromScreen(0, 0, 0, 0, b.Size); all.Add(b); at.Add(t.ElapsedMilliseconds - click); Thread.Sleep(12); } }); shoot.Start();
    while (t.ElapsedMilliseconds < ms) {
      long now = t.ElapsedMilliseconds; if (click < 0 && GetAsyncKeyState(1) < 0) click = now; if (small < 0 && IsIconic(h)) small = now; if (gone < 0 && !IsWindow(h)) gone = now;
      if (a.Length > 4 && click >= 0) { if (Bare("TopLevelWindowForOverflowXamlIsland")) popup++; if (Bare("Shell_TrayWnd") || Bare("Shell_SecondaryTrayWnd")) bar++; if (ours < 0 && IsWindowVisible(FindWindow(null, "Applis en arrière-plan"))) ours = now; }
      R r; if (gone < 0 && !IsIconic(h) && GetWindowRect(h, out r)) { var x = r.L + "," + r.T + "," + r.Rr + "," + r.Bb; if (path.Count == 0 || path[path.Count - 1] != x) path.Add(x); } Thread.Sleep(4); }
    shoot.Join(); int n = Math.Min(16, all.Count); using (var s = new Bitmap(4 * 640, 4 * 360)) { using (var g = Graphics.FromImage(s)) for (int i = 0; i < n; i++) g.DrawImage(all[i], 640 * (i % 4), 360 * (i / 4), 640, 360); s.Save(a[2]); }
    if (a.Length > 4) {
      R w; int moved = -1; long late = ours < 0 ? -1 : ours - click; int first = at.FindIndex(x => ours >= 0 && x > late + 450); // le fondu d'entrée est fini, même sur une machine chargée, où il commence 250 ms après
      if (first >= 0 && first < all.Count - 1 && GetWindowRect(FindWindow(null, "Applis en arrière-plan"), out w)) { moved = 0; Bitmap p = all[first], q = all[all.Count - 1]; for (int y = Math.Max(0, w.T); y < Math.Min(1080, w.Bb); y++) for (int x = Math.Max(0, w.L); x < Math.Min(1920, w.Rr); x++) { Color c = p.GetPixel(x, y), d = q.GetPixel(x, y); if (Math.Abs(c.R - d.R) + Math.Abs(c.G - d.G) + Math.Abs(c.B - d.B) > 60) moved++; } }
      File.WriteAllText(a[4], late + " " + popup + " " + bar + " " + moved); }
    File.WriteAllLines(a[3], new[] { (small < 0 ? -1 : small - click).ToString(), (gone < 0 ? -1 : gone - click).ToString(), string.Join(" ", at.Take(n).Select(x => x.ToString()).ToArray()) }.Concat(path).ToArray()); } }
"@ | Set-Content "$env:TEMP\film.cs"
& "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe" /nologo /codepage:65001 "/out:$env:TEMP\Film.exe" /r:System.Drawing.dll "$env:TEMP\film.cs"
}
function Filmer($h, $nom, $quoi) {
  [U]::SetCursorPos(300, 500) | Out-Null; Remove-Item "$env:TEMP\film.txt" -ErrorAction SilentlyContinue; $f = Start-Process "$env:TEMP\Film.exe" "$h 4500 `"$((Resolve-Path $Out).Path)\$nom.png`" `"$env:TEMP\film.txt`"" -PassThru -WindowStyle Hidden; Start-Sleep 1; & $quoi; $f.WaitForExit()
  $l = @(Get-Content "$env:TEMP\film.txt"); $script:petite = [int]$l[0]; $script:fermee = [int]$l[1]; $script:chemin = @($l | Select-Object -Skip 3); "$nom : réduite à $petite ms, fermée à $fermee ms ; images à $($l[2]) ms ; $($chemin.Count) positions, de $($chemin[0]) à $($chemin[-1])"
}
function Glide($x0, $y0, $x1, $y1) {
  [U]::SetCursorPos($x0, $y0) | Out-Null; Start-Sleep -Milliseconds 250; [U]::mouse_event(2, 0, 0, 0, [IntPtr]::Zero); Start-Sleep -Milliseconds 80
  1..20 | % { [U]::SetCursorPos([int]($x0 + ($x1 - $x0) * $_ / 20), [int]($y0 + ($y1 - $y0) * $_ / 20)) | Out-Null; Start-Sleep -Milliseconds 25 }
  if ($args[0]) { Shot $args[0] }; Start-Sleep -Milliseconds 150; [U]::mouse_event(4, 0, 0, 0, [IntPtr]::Zero); Start-Sleep -Milliseconds 500
}
function Drag($x1, $y1, $x2, $y2, $shot) {
  [U]::SetCursorPos($x1, $y1) | Out-Null; Start-Sleep -Milliseconds 600; [U]::mouse_event(2, 0, 0, 0, [IntPtr]::Zero); Start-Sleep -Milliseconds 100
  1..25 | % { [U]::SetCursorPos([int]($x1 + ($x2 - $x1) * $_ / 25), [int]($y1 + ($y2 - $y1) * $_ / 25)) | Out-Null; Start-Sleep -Milliseconds 25 }
  Start-Sleep -Milliseconds 400; if ($shot) { Shot $shot }; [U]::mouse_event(4, 0, 0, 0, [IntPtr]::Zero); Start-Sleep 1
  [U]::SetCursorPos(300, 500) | Out-Null; Start-Sleep 1
}
# Un outil de la fenêtre Outils
function Outil($id) { Click-Tile 'tools'; Start-Sleep 1; Click-Tile "tool-$id" }
# L'Explorateur ouvert sur un fichier déjà choisi, au premier plan
Add-Type 'using System; using System.Text; using System.Runtime.InteropServices; public static class Ex { [DllImport("user32")] public static extern bool SetForegroundWindow(IntPtr h); [DllImport("user32")] public static extern IntPtr GetForegroundWindow(); [DllImport("user32")] public static extern bool ShowWindow(IntPtr h, int c); [DllImport("user32", CharSet=CharSet.Unicode)] public static extern IntPtr SendMessage(IntPtr h, uint m, IntPtr w, string l); [DllImport("user32")] public static extern bool PostMessage(IntPtr h, uint m, IntPtr w, IntPtr l); [DllImport("user32")] public static extern bool IsWindow(IntPtr h); [DllImport("user32", CharSet=CharSet.Unicode)] static extern int GetClassName(IntPtr h, StringBuilder s, int n); [StructLayout(LayoutKind.Sequential)] struct P { public int X, Y; } [DllImport("user32")] static extern IntPtr WindowFromPoint(P p); [DllImport("user32")] static extern IntPtr GetAncestor(IntPtr h, uint f); [DllImport("user32")] static extern uint GetWindowThreadProcessId(IntPtr h, out int p); public static IntPtr Dessous(int x, int y) { return GetAncestor(WindowFromPoint(new P { X = x, Y = y }), 2); } public static int Programme(IntPtr h) { int p; GetWindowThreadProcessId(h, out p); return p; } public static string Classe(IntPtr h) { var s = new StringBuilder(200); GetClassName(h, s, 200); return s.ToString(); } }'
function Mettre-Devant($h) { [U]::keybd_event(0x11, 0, 0, [IntPtr]::Zero); [void][Ex]::SetForegroundWindow($h); [U]::keybd_event(0x11, 0, 2, [IntPtr]::Zero); Start-Sleep -Milliseconds 700 }
function Dossiers { @($A::RootElement.FindAll($T::Children, (New-Object Windows.Automation.PropertyCondition $A::ClassNameProperty, 'CabinetWClass'))) }
function Explorer-Sur($f) { Start-Process explorer "`"$(Split-Path $f)`""; 1..30 | % { if (-not (Dossiers).Count) { Start-Sleep -Milliseconds 500 } }; Start-Sleep 4; $script:ex = [IntPtr]@(Dossiers)[0].Current.NativeWindowHandle; Mettre-Devant $ex
  $n = [IO.Path]::GetFileNameWithoutExtension($f); $e = @(Dossiers)[0].FindAll($T::Descendants, (New-Object Windows.Automation.PropertyCondition $A::ControlTypeProperty, ([Windows.Automation.ControlType]::ListItem))) | ? { $_.Current.Name -like "$n*" } | Select-Object -First 1; $r = $e.Current.BoundingRectangle; "  Clic sur $($e.Current.Name), $r" | Out-Host; Click-At ([int]$r.X + 50) ([int]($r.Y + $r.Height / 2)); Start-Sleep 1 }
function Dans-Apercu($id) { $w = @(Win 'glance')[0]; if ($w) { $w.FindFirst($T::Descendants, (New-Object Windows.Automation.PropertyCondition $A::AutomationIdProperty, $id)) } }
function Suivant($touche = 0x28) { $n0 = Apercu; $t0 = Get-Date; Keys $touche; while ((Apercu) -eq $n0 -and ((Get-Date) - $t0).TotalSeconds -lt 10) { Start-Sleep -Milliseconds 200 }; "Flèche : $(Apercu), $([int]((Get-Date) - $t0).TotalMilliseconds) ms" | Out-Host; if ((Apercu) -eq $n0) { "Rien n'a bougé : clavier sur $($A::FocusedElement.Current.Name), fenêtre devant $([Ex]::GetForegroundWindow())" | Out-Host; Get-Content "$env:APPDATA\Docks\docks.log" -Encoding UTF8 -Tail 15 | Out-Host }; Start-Sleep -Milliseconds 500 } # le premier PDF peut tarder
function Apercu { $e = Dans-Apercu 'glance-name'; if ($e) { $e.Current.Name } }
$all = 'apps', 'clock', 'bell', 'mouse', 'tools', 'downloads', 'trash'
$names = @{ apps = 'Applications'; clock = 'Heure et météo'; bell = 'Notifications'; mouse = 'Batterie de la souris'; tools = 'Outils'; pick = 'Pipette'; tray = 'Étagère'; downloads = 'Téléchargements'; trash = 'Corbeille'; net = 'Internet'; bt = 'Bluetooth'; screen = 'Luminosité'; dnd = 'Ne pas déranger'; awake = "Garder l'écran allumé"; sound = 'Son'; perf = 'Performances'; power = 'Veille et arrêt' }

if ($Partie -in 0, 1) {
# 1. Panneau Paramètres, et le détail de chaque partie
Check 'fermé au départ' ((Panels-Open) -eq 0)
Click-Tile 'settings'; Start-Sleep 4; [U]::SetCursorPos(300, 500) | Out-Null; Start-Sleep 1; Shot '02-parametres'; Check 'le panneau s''ouvre' ([bool](Tile 'cc-net')); Check 'connexion par câble : Ethernet' ((Tile 'cc-net').Current.Name -eq 'Ethernet')
$n = 3
$ronds = 'dnd', 'mic', 'dark', 'awake', 'phone', 'dictate', 'displays', 'off' | % { (Tile "cc-$_").Current.BoundingRectangle }; "Ronds : $(@($ronds | % { "$([int]$_.Width)x$([int]$_.Height)" }) -join ' ')"; Check 'les petits blocs sont ronds, tous pareils' (-not ($ronds | ? { [Math]::Abs($_.Width - $_.Height) -gt 1 -or [Math]::Abs($_.Width - $ronds[0].Width) -gt 1 })); Check 'ils gardent leur nom' ((Tile 'cc-displays').Current.Name -like 'Écrans*' -and (Tile 'cc-dictate').Current.Name -like 'Dictée*')
foreach ($id in 'net-open', 'bt-open', 'screen', 'outs', 'mixer', 'power', 'displays', 'phone') {
  Click-Tile "cc-$id"; Start-Sleep 1; Shot ("{0:00}-{1}" -f $n++, $id); Check "détail $id ouvert" ([bool](Tile 'cc-back') -and -not (Tile 'cc-net'))
  Click-Tile 'cc-back'; Check "retour depuis $id" ([bool](Tile 'cc-net'))
}
Click-Tile 'cc-displays'; Start-Sleep 1; Check 'un seul écran : principal, et rien d''autre à choisir' ((State 'displays-1') -eq 'activé' -and -not (Tile 'displays-4').Current.IsEnabled); Click-Tile 'cc-back'; Start-Sleep 1
Click-Tile 'cc-dnd'; Start-Sleep 1; Check 'ne pas déranger activé' ((State 'cc-dnd') -eq 'activé')
Click-Tile 'cc-awake'; Check 'écran gardé allumé' ((State 'cc-awake') -eq 'activé'); Check 'Windows confirme' ([bool]((powercfg /requests | Out-String) -match 'Docks.exe'))
Shot '09-actifs'
Click-Tile 'cc-dnd'; Start-Sleep 1; Check 'ne pas déranger désactivé' ((State 'cc-dnd') -eq 'désactivé')
Click-Tile 'cc-awake'; Check 'écran libéré' (-not ((powercfg /requests | Out-String) -match 'Docks.exe'))
Outside; Check 'un clic ailleurs ferme le panneau' ((Panels-Open) -eq 0)

# 2. Mode sombre
Click-Tile 'settings'; Start-Sleep 1; Click-Tile 'cc-dark'; Start-Sleep 2
Check 'passage en clair' ((Get-ItemProperty $pers).AppsUseLightTheme -eq 1); Shot '10-clair'
Outside

# 3. Désactiver puis réactiver chaque élément : la case doit disparaître, puis revenir
Ouvrir 'items'; Shot 'S11-reglages'
foreach ($id in $all) {
  Click-Named $names[$id]; Start-Sleep -Milliseconds 700; Check "$id masqué" (-not (Tile $id))
  Click-Named $names[$id]; Start-Sleep -Milliseconds 700; Check "$id de retour" ([bool](Tile $id))
}
# Sans la case Paramètres, le panneau reste à portée : clic droit sur le dock, ou le raccourci
Click-Named 'Paramètres'; Fermer; Check 'la case Paramètres s''enlève' (-not (Tile 'settings')); Shot '1C-sans-parametres'
$c = Center (Tile 'bell'); Click-At $c[0] $c[1] $true; Start-Sleep 1; foreach ($w in $A::RootElement.FindAll($T::Children, $c1)) { $e = $w.FindFirst($T::Descendants, (New-Object Windows.Automation.PropertyCondition $A::NameProperty, 'Presse-papiers…')); if ($e) { $m = Center $e; [U]::SetCursorPos([int]$m[0], [int]$m[1]) | Out-Null } }; Start-Sleep 1; Shot '1D-menu-dock'; Click-Row 'Paramètres…'; Start-Sleep 2; Check 'le clic droit ouvre Paramètres' ([bool](Tile 'cc-net')); Outside
# Les fenêtres en clair
Outil 'files'; Start-Sleep 3; Shot 'S1F-fichiers-clair'; Click-Tile 'files-close'; Outil 'notes'; Start-Sleep 2; [Windows.Forms.SendKeys]::SendWait('Courses{ENTER}pain'); Start-Sleep 1; Shot 'S1G-notes-clair'; Click-Tile 'notes-close'; Start-Sleep 1; Remove-Item "$env:APPDATA\Docks\notes*" -Recurse -ErrorAction SilentlyContinue
Keys 0x11 0x12 0x44; Start-Sleep 1; Shot '1E-raccourci-sans-case'; Check 'le raccourci aussi' ([bool](Tile 'cc-net')); Keys 0x11 0x12 0x44; Check 'et il le referme' (-not (Tile 'cc-net'))
Keys 0x11 0x12 0x44; Start-Sleep 1; Ouvrir 'items'; Click-Named 'Paramètres'; Start-Sleep -Milliseconds 700; Check 'la case Paramètres revient' ([bool](Tile 'settings'))
# Rangées dans Outils au départ ; on peut leur redonner leur propre case
foreach ($id in 'pick', 'tray') {
  Check "$id rangé dans Outils" (-not (Tile $id)); Click-Named $names[$id]; Start-Sleep -Milliseconds 700; Check "$id dans le dock" ([bool](Tile $id))
  Click-Named $names[$id]; Start-Sleep -Milliseconds 700; Check "$id de nouveau rangé" (-not (Tile $id))
}
foreach ($id in 'net', 'bt', 'dnd', 'awake', 'screen', 'sound', 'power') { Click-Reglage $names[$id] }
Fermer; Click-Tile 'settings'; Start-Sleep 1; Shot '12-tout-masque'
foreach ($id in 'net', 'bt', 'dnd', 'awake', 'screen', 'sound', 'perf', 'power') { Check "$id masqué dans Paramètres" (-not (Tile "cc-$id")) }
Ouvrir 'items'; foreach ($id in 'net', 'bt', 'dnd', 'awake', 'screen', 'sound', 'perf', 'power') { Click-Reglage $names[$id] }
Fermer; Click-Tile 'settings'; Start-Sleep 1
foreach ($id in 'net', 'bt', 'dnd', 'awake', 'screen', 'sound', 'perf', 'power') { Check "$id de retour dans Paramètres" ([bool](Tile "cc-$id")) }

# Le crayon : déplacer, changer de taille, enlever, ajouter. Les cases font 78 points, avec 8 entre elles.
function Bloc($id) { @(((Get-Content "$env:APPDATA\Docks\settings.json" -Raw -Encoding UTF8 | ConvertFrom-Json).Panel | ? { $_.Id -eq $id }) | % { "$($_.X),$($_.Y) $($_.W)x$($_.H)" }) -join ' ' }
function Coin($id) { $r = (Tile "cc-less-$id").Current.BoundingRectangle; @([int]($r.X + 6), [int]($r.Y + 6)) }
function Appli($nom) { "$(@(Get-Content $env:DOCKS_APPLIS -Encoding UTF8 | ? { $_ -like "*$nom*" }) -replace '^.*?;', '')" }
function Nomme($like) { foreach ($w in $A::RootElement.FindAll($T::Children, $c1)) { foreach ($e in $w.FindAll($T::Descendants, $t1)) { if ($e.Current.Name -like $like) { return $e.Current.BoundingRectangle } } } }
$r = Nomme 'Couper *Chrome*'; Drag ([int]($r.X + 18)) ([int]($r.Y - 6)) ([int]($r.X + 18)) ([int]($r.Y - 46)) '1P-son-appli'; "Chrome : $(Appli 'chrome')"; Check 'le son d''une appli se règle' ([double]::Parse((Appli 'chrome').Split(';')[0], [Globalization.CultureInfo]::InvariantCulture) -gt .55); Click-At ([int]($r.X + 18)) ([int]($r.Y + 18)); Start-Sleep 1; Check 'un clic sur son icône la coupe' ((Appli 'chrome') -like '*;1'); Click-At ([int]($r.X + 18)) ([int]($r.Y + 18)); Start-Sleep 1; Check 'un autre la remet' ((Appli 'chrome') -like '*;0')
Click-Tile 'cc-edit'; Start-Sleep 1; Click-Tile 'cc-reset'; Start-Sleep 1; [U]::SetCursorPos(300, 500) | Out-Null; Start-Sleep 1; Shot '1F-modifier'; Check 'le crayon permet de modifier' ((Tile 'cc-less-net') -and (Tile 'cc-done') -and (Tile 'cc-add-perf')); "Au départ : dnd $(Bloc 'dnd'), awake $(Bloc 'awake'), mixer $(Bloc 'mixer')"
$c = Coin 'dnd'; Drag ($c[0] + 30) ($c[1] + 40) ($c[0] + 30 + 3 * 86) ($c[1] + 40) '1G-deplacer'; "Déplacé : dnd $(Bloc 'dnd'), awake $(Bloc 'awake')"; Check 'un bloc se déplace' ((Bloc 'dnd') -eq '3,3 1x1'); Check 'celui qu''il recouvre se pousse' ((Bloc 'awake') -ne '3,3 1x1' -and [bool](Bloc 'awake'))
$c = Coin 'net'; Drag ($c[0] + 60) ($c[1] + 40) ($c[0] + 60) ($c[1] + 40 + 3 * 86) '1H-pousser'; "Internet : $(Bloc 'net')"; Shot '1I-pousses'; $l = (Get-Content "$env:APPDATA\Docks\settings.json" -Raw -Encoding UTF8 | ConvertFrom-Json).Panel; $cases = @($l | % { $b = $_; foreach ($x in $b.X..($b.X + $b.W - 1)) { foreach ($y in $b.Y..($b.Y + $b.H - 1)) { "$x,$y" } } }); Check 'rien ne se chevauche ni ne sort' ($cases.Count -eq @($cases | Select-Object -Unique).Count -and -not ($cases | ? { [int]$_.Split(',')[0] -gt 3 }))
Click-Tile 'cc-reset'; Start-Sleep 1; $c = Coin 'dnd'; Click-At ($c[0] + 68) ($c[1] + 68); Start-Sleep 1; "Agrandi : $(Bloc 'dnd')"; Check 'un clic sur le coin agrandit' ((Bloc 'dnd') -eq '0,3 2x1')
$c = Coin 'music'; Drag ($c[0] + 164 - 10) ($c[1] + 164 - 10) ($c[0] + 164 - 10) ($c[1] + 70) '1J-tirer'; "Musique : $(Bloc 'music')"
Click-Tile 'cc-less-mixer'; Start-Sleep 1; Check 'un bloc s''enlève' (-not (Bloc 'mixer') -and (Tile 'cc-add-mixer')); Click-Tile 'cc-less-music'; Start-Sleep 1; Check 'la musique aussi, et son réglage suit' ((Get-Content "$env:APPDATA\Docks\settings.json" -Raw -Encoding UTF8 | ConvertFrom-Json).Music -in 1, 3)
Click-Tile 'cc-add-perf'; Start-Sleep 1; Click-Tile 'cc-add-shot'; Start-Sleep 1; [U]::SetCursorPos(300, 500) | Out-Null; Shot '1K-ajoutes'; Check 'des blocs s''ajoutent' ((Bloc 'perf') -and (Bloc 'shot')); Click-Tile 'cc-done'; Start-Sleep 1; [U]::SetCursorPos(300, 500) | Out-Null; Start-Sleep 1; Shot '1L-termine'; Check 'puis servent' ((Tile 'cc-perf') -and (Tile 'cc-shot') -and (Tile 'cc-edit') -and -not (Tile 'cc-mixer')); $avant = Bloc 'dnd'; Outside
Stop-Process $p; Start-Sleep 1; $p = Start-Process $Exe -PassThru; Start-Sleep 7; $c1 = New-Object Windows.Automation.PropertyCondition $A::ProcessIdProperty, $p.Id; Click-Tile 'settings'; Start-Sleep 2; Check 'gardé après une relance' ((Bloc 'dnd') -eq $avant -and (Tile 'cc-perf') -and -not (Tile 'cc-mixer'))
$c = Center (Tile 'cc-awake'); Click-At $c[0] $c[1] $true; Start-Sleep 1; Shot '1M-clic-droit'; Check 'clic droit : le détail' ([bool](Tile 'cc-back')); Click-Tile 'cc-back'; Start-Sleep 1
Click-Tile 'cc-edit'; Start-Sleep 1; Click-Tile 'cc-reset'; Start-Sleep 1; Click-Tile 'cc-done'; Start-Sleep 1; Check 'la disposition de départ revient' ((Tile 'cc-mixer') -and (Bloc 'music') -eq '2,0 2x2')
# Chaque côté se tire ; celui d'en face ne bouge pas, et les autres blocs font de la place
Click-Tile 'cc-edit'; Start-Sleep 1
$c = Coin 'bt'; Drag ($c[0] + 3) ($c[1] + 39) ($c[0] - 80) ($c[1] + 39) '1Q-tirer-a-gauche'; "Bluetooth : $(Bloc 'bt')"; Check 'par la gauche' ((Bloc 'bt') -like '1,* 3x1')
Click-Tile 'cc-reset'; Start-Sleep 1; $c = Coin 'dnd'; Drag ($c[0] + 75) ($c[1] + 39) ($c[0] + 75 + 172) ($c[1] + 39); "Silence : $(Bloc 'dnd')"; Check 'par la droite' ((Bloc 'dnd') -like '0,* 3x1')
Click-Tile 'cc-reset'; Start-Sleep 1; $c = Coin 'outs'; Drag ($c[0] + 82) ($c[1] + 3) ($c[0] + 82) ($c[1] - 83); "Sortie : $(Bloc 'outs')"; Check 'par le haut' ((Bloc 'outs') -like '2,* 2x2')
Click-Tile 'cc-reset'; Start-Sleep 1; $c = Coin 'mixer'; Drag ($c[0] + 160) ($c[1] + 161) ($c[0] + 160) ($c[1] + 161 + 172) '1R-tirer-en-bas'; "Mélangeur : $(Bloc 'mixer')"; Check 'par le bas, plus loin que le panneau' ((Bloc 'mixer') -like '0,* 4x4')
Click-Tile 'cc-reset'; Start-Sleep 1; $haut = (Coin 'net')[1]; $c = Coin 'net'; Drag ($c[0] + 158) ($c[1] + 72) ($c[0] + 158 + 86) ($c[1] + 72 + 86) '1S-tirer-le-coin'; "Internet : $(Bloc 'net')"; Check 'par le coin, dans les deux sens' ((Bloc 'net') -eq '0,0 3x2'); Check 'le haut du panneau ne bouge pas' ([math]::Abs((Coin 'net')[1] - $haut) -le 3)
$l = (Get-Content "$env:APPDATA\Docks\settings.json" -Raw -Encoding UTF8 | ConvertFrom-Json).Panel; $cases = @($l | % { $b = $_; foreach ($x in $b.X..($b.X + $b.W - 1)) { foreach ($y in $b.Y..($b.Y + $b.H - 1)) { "$x,$y" } } }); Check 'toujours rien qui se chevauche' ($cases.Count -eq @($cases | Select-Object -Unique).Count)
$c = Coin 'net'; Drag ($c[0] + 3) ($c[1] + 80) ($c[0] + 3 + 172) ($c[1] + 80); "Internet : $(Bloc 'net')"; Check 'rétrécir par la gauche garde la droite' ((Bloc 'net') -eq '2,0 1x2')
Click-Tile 'cc-reset'; Start-Sleep 1; $c = Coin 'sound'; Drag ($c[0] + 39) ($c[1] + 161) ($c[0] + 39) ($c[1] + 70); Check 'le son ne devient pas trop petit' ((Bloc 'sound') -like '* 1x2'); Click-Tile 'cc-done'; Start-Sleep 1
# Les blocs à toutes les tailles
function Poser($blocs) {
  Stop-Process $p; Start-Sleep 1; $f = "$env:APPDATA\Docks\settings.json"; $j = ($blocs | % { $v = $_ -split ' '; '{"H":' + $v[4] + ',"Id":"' + $v[0] + '","W":' + $v[3] + ',"X":' + $v[1] + ',"Y":' + $v[2] + '}' }) -join ','
  [IO.File]::WriteAllText($f, ([regex]'"Panel":\[[^\]]*\]').Replace([IO.File]::ReadAllText($f), '"Panel":[' + $j + ']')); $script:p = Start-Process $Exe -PassThru; Start-Sleep 6; $script:c1 = New-Object Windows.Automation.PropertyCondition $A::ProcessIdProperty, $script:p.Id; Click-Tile 'settings'; [U]::SetCursorPos(300, 500) | Out-Null; Start-Sleep 3
}
Poser 'net 0 0 2 2', 'dnd 2 0 2 2', 'screen 0 2 2 1', 'sound 2 2 2 1', 'mic 0 3 2 1', 'dark 2 3 2 2', 'awake 0 4 1 2', 'mute 1 4 1 1', 'outs 1 5 3 1', 'modes 0 6 1 3', 'perf 1 6 3 2', 'bt 1 8 3 1'; Shot '1T-tailles'; Check 'gardées telles quelles' ((Bloc 'modes') -eq '0,6 1x3' -and (Tile 'cc-perf'))
$r = (Curseur 'Luminosité').Current.BoundingRectangle; Click-At ([int]($r.X + $r.Width * .6)) ([int]($r.Y + $r.Height / 2)); Start-Sleep 1; $v = (Curseur 'Luminosité').GetCurrentPattern([Windows.Automation.RangeValuePattern]::Pattern).Current.Value; "Couché : $v"; Shot '1U-couche'; Check 'un curseur couché se règle' ([math]::Abs($v - .6) -lt .03); Regler 'Luminosité' 1
Poser 'mixer 0 0 4 3', 'screen 0 3 3 2', 'lock 3 3 1 2', 'outs 0 5 2 2', 'modes 2 5 2 2', 'perf 0 7 2 1', 'shot 2 7 2 2', 'pick 0 8 2 1'; Shot '1V-tailles'
Poser 'mixer 0 0 2 3', 'sound 2 0 2 2', 'modes 2 2 2 3', 'net 0 3 2 3', 'dark 2 5 1 1', 'bt 3 5 1 1', 'perf 0 6 4 3'; Shot '1W-tailles'
$lect = Lecteur; foreach ($z in '1 1', '2 1', '3 1', '1 2', '2 2', '3 2', '4 2', '2 3', '3 3', '4 3', '4 4') { Poser "music 0 0 $z"; Shot "1X-musique-$($z -replace ' ', 'x')" }; Stop-Process -Id $lect.Id -Force -ErrorAction SilentlyContinue
Click-Tile 'cc-edit'; Start-Sleep 1; Click-Tile 'cc-reset'; Start-Sleep 1; Click-Tile 'cc-done'; Start-Sleep 1
Click-Tile 'cc-dark'; Start-Sleep 2; Click-Tile 'cc-edit'; [U]::SetCursorPos(300, 500) | Out-Null; Start-Sleep 1; Shot '1N-modifier-sombre'; Click-Tile 'cc-done'; [U]::SetCursorPos(300, 500) | Out-Null; Start-Sleep 1; Shot '1O-sombre'; Click-Tile 'cc-dark'; Start-Sleep 2
Outside; Start-Sleep 1

# 4. Opacité du fond
Set-ItemProperty $pers AppsUseLightTheme 0
Ouvrir 'look'
# Cette machine n'a pas de carte graphique : le réglage du flou doit y être grisé, avec son explication
$fl = foreach ($w in $A::RootElement.FindAll($T::Children, $c1)) { $w.FindFirst($T::Descendants, (New-Object Windows.Automation.AndCondition (New-Object Windows.Automation.PropertyCondition $A::NameProperty, 'Flou'), (New-Object Windows.Automation.PropertyCondition $A::ControlTypeProperty, ([Windows.Automation.ControlType]::Slider)))) }
$fl = @(@($fl) -ne $null)[0]; Check 'réglage du flou présent' ([bool]$fl); "flou réglable ici : $($fl.Current.IsEnabled)"
Opacity 0; Shot 'S17-opacite-0'; Opacity 1; Shot 'S18-opacite-100'; Opacity .53

Fermer; Start-Sleep 1

}
if ($Partie -in 0, 2) {
# 6. Applications ouvertes et favoris
Click-Tile 'mouse'; Start-Sleep 1; Shot '13-souris'; Outside
Click-Tile 'apps'; Start-Sleep 4; $plus = @(foreach ($w in $A::RootElement.FindAll($T::Children, $c1)) { $w.FindAll($T::Descendants, (New-Object Windows.Automation.PropertyCondition $A::ControlTypeProperty, ([Windows.Automation.ControlType]::Button))) } ) | ? { $_.Current.Name -like 'Garder dans le dock*' } | Select-Object -First 1
function Favs { ((Get-Content "$env:APPDATA\Docks\settings.json" -Raw -Encoding UTF8 | ConvertFrom-Json).Favorites | % Name) -join ', ' }
$f0 = Favs; $c = Center $plus; Click-At $c[0] $c[1]; Start-Sleep 1; $f1 = Favs; "Favoris : $f0  ->  $f1"; Check 'le bouton + ajoute un favori' ($f1 -ne $f0); Outside

# Toutes les cases se rangent en les glissant, même d'un groupe à l'autre
function Ids { $l = foreach ($w in $A::RootElement.FindAll($T::Children, $c1)) { foreach ($e in $w.FindAll($T::Descendants, (New-Object Windows.Automation.PropertyCondition $A::ControlTypeProperty, ([Windows.Automation.ControlType]::Button)))) { if ($e.Current.AutomationId -match '^(fav:|run:|apps$|clock$|bell$|mouse$|settings$|tools$|pick$|tray$|downloads$|trash$)') { [pscustomobject]@{ Id = $e.Current.AutomationId; Y = $e.Current.BoundingRectangle.Y } } } }; @($l | sort Y | % Id) }
function Vers($id, $sur, $dy, $shot) { $c = Center (Tile $id); $d = Center (Tile $sur); Drag ([int]$c[0]) ([int]$c[1]) ([int]$c[0]) ([int]$d[1] + $dy) $shot; "Ordre : $((Ids) -join ' ')" | Out-Host }
$avant = Ids; "Ordre : $($avant -join ' ')"; Check 'toutes les cases sont lues' ($avant.Count -ge 11)
Vers 'trash' 'apps' -10 '1A-ranger'; Check 'la corbeille passe tout en haut' ((Ids)[0] -eq 'trash')
Vers 'bell' 'fav:shell:AppsFolder\Docks.Finder' -10; $l = Ids; Check 'les notifications passent au milieu des applis' ($l.IndexOf('bell') -eq $l.IndexOf('fav:shell:AppsFolder\Docks.Finder') - 1)
$r = @(Ids) -like 'run:*' | Select-Object -First 1; Vers $r 'downloads' 15; Check 'une appli ouverte passe tout en bas' ((Ids)[-1] -eq $r); Shot '1B-range'
$l = Ids; Stop-Process $p; Start-Sleep 1; $p = Start-Process $Exe -PassThru; Start-Sleep 8; $c1 = New-Object Windows.Automation.PropertyCondition $A::ProcessIdProperty, $p.Id; "Ordre : $((Ids) -join ' ')"; Check 'l''ordre reste après un redémarrage' (((Ids) -join ' ') -eq ($l -join ' '))
Ouvrir 'dock'; Click-Row 'Remettre l''ordre de départ'; Start-Sleep 1; Fermer; "Ordre : $((Ids) -join ' ')"; Check 'l''ordre de départ revient' (((Ids) -join ' ') -eq ($avant -join ' '))
# Emplacements bloqués : plus rien ne bouge ni ne part en glissant, mais un clic marche toujours
$c = Center (Tile 'bell'); Click-At $c[0] $c[1] $true; Click-Row 'Bloquer les emplacements'; Check 'le verrou est gardé' ([bool]((Get-Content "$env:APPDATA\Docks\settings.json" -Raw -Encoding UTF8 | ConvertFrom-Json).Locked))
$l = Ids; Vers 'trash' 'apps' -10; Check 'bloqué : la corbeille ne bouge pas' (((Ids) -join ' ') -eq ($l -join ' '))
$c = Center (Tile 'fav:shell:AppsFolder\Docks.Finder'); Drag ([int]$c[0]) ([int]$c[1]) ([int]$c[0] - 200) ([int]$c[1]); Start-Sleep 2; Check 'bloqué : une appli ne se retire pas en glissant' ([bool](Tile 'fav:shell:AppsFolder\Docks.Finder')); Check 'et ne s''ouvre pas non plus' (@(Win 'files').Count -eq 0 -and @(Dossiers).Count -eq 0)
Click-Tile 'mouse'; Check 'un clic marche toujours' ((Panels-Open) -gt 0); Outside
$c = Center (Tile 'fav:shell:AppsFolder\Docks.Finder'); Click-At $c[0] $c[1] $true; Start-Sleep 1; Shot '1F-debloquer'; Click-Row 'Débloquer les emplacements'
$f0 = Favs; $c = Center (Tile 'fav:shell:AppsFolder\Docks.Finder'); Drag ([int]$c[0]) ([int]$c[1]) ([int]$c[0]) ([int]$c[1] + 95); $f1 = Favs; Check 'réordonner' ($f1 -ne $f0)
$c = Center (Tile 'fav:shell:AppsFolder\Docks.Finder'); Drag ([int]$c[0]) ([int]$c[1]) ([int]$c[0] - 200) ([int]$c[1]); Check 'retirer en glissant' ((Favs) -notmatch 'Finder|Explorateur')

# Une appli retirée ne revient pas, même ouverte
function Runs { foreach ($w in $A::RootElement.FindAll($T::Children, $c1)) { foreach ($e in $w.FindAll($T::Descendants, [Windows.Automation.Condition]::TrueCondition)) { if ($e.Current.AutomationId -like 'run:*') { $e.Current.AutomationId } } } }
function Drag-Out($id) { $c = Center (Tile $id); Drag ([int]$c[0]) ([int]$c[1]) ([int]$c[0] - 200) ([int]$c[1]) }
Start-Process explorer.exe $env:WINDIR; $t0 = Get-Date; while (@(Win 'files').Count -eq 0 -and ((Get-Date) - $t0).TotalSeconds -lt 30) { Start-Sleep -Milliseconds 300 }; Start-Sleep 5; "Applis ouvertes affichées : $((Runs) -join ', ') ; Finder : $(@(Win 'files').Count)"
Check 'Finder retiré et ouvert : pas affiché' (@(Win 'files').Count -eq 1 -and -not ((Runs) -match 'explorer|Finder')); Click-Tile 'files-close'; Start-Sleep 1
$np = @(Runs) -match 'notepad' | Select-Object -First 1; Check 'le Bloc-notes ouvert est affiché' ([bool]$np)
Drag-Out $np; Start-Sleep 5; Check 'Bloc-notes retiré en glissant' (-not ((Runs) -match 'notepad')); Check 'le Bloc-notes tourne toujours' ([bool](Get-Process notepad -ErrorAction SilentlyContinue))
Ouvrir 'dock'; Shot 'S14-reglages-retirees'
Click-Row 'Remettre *Notepad*'; Start-Sleep 5; Check 'Bloc-notes réaffiché' ([bool]((Runs) -match 'notepad')); Fermer

# Une application mise à jour change de dossier, puis d'icône : le dock suit
$maj = "$env:LOCALAPPDATA\EssaiMaj"; Remove-Item $maj -Recurse -ErrorAction SilentlyContinue
function Fabriquer($version, $couleur) {
  $d = "$maj\app-$version"; New-Item -ItemType Directory -Force $d | Out-Null; $i = New-Object Drawing.Bitmap 256, 256; $x = [Drawing.Graphics]::FromImage($i); $x.Clear([Drawing.Color]::FromName($couleur)); $x.Dispose()
  $m = New-Object IO.MemoryStream; $i.Save($m, [Drawing.Imaging.ImageFormat]::Png); $o = [Collections.Generic.List[byte]]::new(); $o.AddRange([byte[]](0, 0, 1, 0, 1, 0, 0, 0, 0, 0, 1, 0, 32, 0)); $o.AddRange([BitConverter]::GetBytes([int]$m.Length)); $o.AddRange([BitConverter]::GetBytes(22)); $o.AddRange($m.ToArray()); [IO.File]::WriteAllBytes("$maj\i.ico", $o.ToArray())
  Set-Content "$maj\e.cs" 'using System.Windows.Forms; static class P { static void Main() { Application.Run(new Form { Text = "Essai", StartPosition = FormStartPosition.Manual, Left = 200, Top = 600, Width = 300, Height = 200 }); } }'
  & "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe" /nologo /target:winexe "/win32icon:$maj\i.ico" "/out:$d\EssaiMaj.exe" /r:System.Windows.Forms.dll "$maj\e.cs" | Out-Host }
function Case-Essai { foreach ($w in $A::RootElement.FindAll($T::Children, $c1)) { foreach ($e in $w.FindAll($T::Descendants, $t1)) { if ($e.Current.AutomationId -like '*EssaiMaj.exe') { return $e } } } }
function Couleur { [U]::SetCursorPos(300, 500) | Out-Null; Start-Sleep -Milliseconds 700; $k = Case-Essai; if (-not $k) { return 'absente' }; $c = Center $k; if ([double]::IsNaN($c[0]) -or [double]::IsInfinity($c[0])) { return 'absente' }; $b = New-Object Drawing.Bitmap 1, 1; [Drawing.Graphics]::FromImage($b).CopyFromScreen([int]$c[0], [int]$c[1], 0, 0, $b.Size); $q = $b.GetPixel(0, 0); if ($q.R -gt 200 -and $q.B -lt 60) { 'rouge' } elseif ($q.B -gt 200 -and $q.R -lt 60) { 'bleue' } elseif ($q.G -gt 100 -and $q.R -lt 60) { 'verte' } else { "$q" } }
function Voir-Couleur($quoi, $voulue) { $t0 = Get-Date; while (($v = Couleur) -ne $voulue -and ((Get-Date) - $t0).TotalSeconds -lt 50) { Start-Sleep 1 }; "Icône $v après $([int]((Get-Date) - $t0).TotalSeconds) s"; Check $quoi ($v -eq $voulue) }
Fabriquer '1.0.1' 'Red'; $es = Start-Process "$maj\app-1.0.1\EssaiMaj.exe" -PassThru; Start-Sleep 5; Voir-Couleur 'une application rouge s''ouvre' 'rouge'
$c = Center (Case-Essai); Click-At $c[0] $c[1] $true; Click-Row 'Garder dans le dock'; Start-Sleep 1; Stop-Process $es; Start-Sleep 2; Voir-Couleur 'elle reste, fermée' 'rouge'
Fabriquer '1.0.2' 'Blue'; Voir-Couleur 'mise à jour dans un nouveau dossier : la nouvelle icône vient' 'bleue'; Check 'et la case mène au nouveau programme' ((Case-Essai).Current.AutomationId -like '*app-1.0.2*')
Fabriquer '1.0.2' 'Green'; Voir-Couleur 'remplacée sur place : l''icône change aussi' 'verte'; $es = Start-Process "$maj\app-1.0.2\EssaiMaj.exe" -PassThru; Start-Sleep 4; Check 'ouverte, elle garde sa case' (@(@(Runs) -like '*EssaiMaj*').Count -eq 0 -and [bool](Case-Essai)); Stop-Process $es; Start-Sleep 2
Remove-Item "$maj\app-1.0.2" -Recurse; Voir-Couleur 'dossier disparu : le programme est retrouvé à côté' 'rouge'
$c = Center (Case-Essai); Click-At $c[0] $c[1] $true; Click-Row 'Retirer du dock'; Start-Sleep 1

# Mise à jour depuis la version précédente : le Finder, déjà retiré, ne doit pas réapparaître
Stop-Process $p; Start-Sleep 1
$sf = "$env:APPDATA\Docks\settings.json"; $j = Get-Content $sf -Raw -Encoding UTF8 | ConvertFrom-Json; $j.PSObject.Properties.Remove('HiddenApps'); $j.PSObject.Properties.Remove('Tools'); $j.Hidden = @(); $j | Add-Member Order @('trash', 'apps', 's1', 'settings', 's2', 'pick', 'tray', 'downloads') -Force
Remove-Item "$env:APPDATA\Docks\settings.garde.json", "$sf.avant" -ErrorAction SilentlyContinue # à l'époque, ces copies n'existaient pas
[IO.File]::WriteAllText($sf, ($j | ConvertTo-Json -Depth 5)); $p = Start-Process $Exe -PassThru; Start-Sleep 8
$c1 = New-Object Windows.Automation.PropertyCondition $A::ProcessIdProperty, $p.Id
Check 'après mise à jour, Finder toujours absent' ([bool](Tile 'settings') -and -not (Tile 'fav:shell:AppsFolder\Docks.Finder') -and -not ((Runs) -match 'explorer|Finder')); Check 'le Bloc-notes reste affiché' ([bool]((Runs) -match 'notepad')); Shot '16-mise-a-jour'
$l = Ids; "Ordre : $($l -join ' ')"; Check 'la case Outils prend la place de la pipette et de l''étagère' ($l.IndexOf('tools') -eq $l.IndexOf('downloads') - 1 -and -not ($l -contains 'pick') -and -not ($l -contains 'tray')); Check 'l''ordre choisi reste' ($l[0] -eq 'trash')

# Dock caché : le rebond d'une appli qu'on lance ne doit pas dépasser du bord
$edge = foreach ($w in $A::RootElement.FindAll($T::Children, $c1)) { $w.FindFirst($T::Descendants, (New-Object Windows.Automation.PropertyCondition $A::NameProperty, 'Microsoft Edge')) }; $edge = @(@($edge) -ne $null)[0]; Check 'Edge est dans le dock' ([bool]$edge); $c = Center $edge
Ouvrir 'dock'; Click-Named 'Masquer automatiquement'; Fermer; [U]::SetCursorPos(300, 500) | Out-Null; Start-Sleep 2; $x0 = $edge.Current.BoundingRectangle.X; Check 'le dock se cache' ($x0 -ge 1920)
[U]::SetCursorPos(1919, [int]$c[1]) | Out-Null; Start-Sleep 1; Click-At ([int]$c[0]) ([int]$c[1]); [U]::SetCursorPos(300, 500) | Out-Null; Start-Sleep -Milliseconds 600
$min = 9999; $n = 0; $t0 = Get-Date; while (((Get-Date) - $t0).TotalSeconds -lt 3) { $x = $edge.Current.BoundingRectangle.X; if ($x -lt $min) { $min = $x }; $n++; Start-Sleep -Milliseconds 5 }
"Icône cachée : au repos $x0, au plus à gauche $min ($n mesures)"; Check 'rien ne dépasse pendant le lancement' ($min -ge 1920)

}
if ($Partie -in 0, 4) {
# 6. Notifications de Windows, envoyées par une vraie application (PowerShell)
Add-Type @"
using System; using System.Runtime.InteropServices;
public static class B { [StructLayout(LayoutKind.Sequential)] public struct R { public int L, T, Rr, Bb; }
  [DllImport("user32", CharSet=CharSet.Unicode)] public static extern IntPtr FindWindow(string c, string n); [DllImport("user32")] public static extern bool GetWindowRect(IntPtr h, out R r); }
"@
function Banner { $h = [B]::FindWindow('Windows.UI.Core.CoreWindow', 'New notification'); if ($h -eq [IntPtr]::Zero) { return $null }; $r = New-Object B+R; [void][B]::GetWindowRect($h, [ref]$r); $r }
$envoi = "$env:TEMP\envoi.ps1"; Set-Content $envoi -Encoding UTF8 @'
param($xml)
[void][Windows.UI.Notifications.ToastNotificationManager, Windows.UI.Notifications, ContentType = WindowsRuntime]; [void][Windows.Data.Xml.Dom.XmlDocument, Windows.Data.Xml.Dom.XmlDocument, ContentType = WindowsRuntime]
$d = New-Object Windows.Data.Xml.Dom.XmlDocument; $d.LoadXml([IO.File]::ReadAllText($xml))
[Windows.UI.Notifications.ToastNotificationManager]::CreateToastNotifier('{1AC14E77-02E7-4E5D-B744-2EB1AE5198B7}\WindowsPowerShell\v1.0\powershell.exe').Show((New-Object Windows.UI.Notifications.ToastNotification $d))
'@
function Send($title, $text, $template = 'ToastGeneric') { [IO.File]::WriteAllText("$env:TEMP\t.xml", "<toast><visual><binding template='$template'><text id='1'>$title</text><text id='2'>$text</text></binding></visual></toast>"); powershell -NoProfile -ExecutionPolicy Bypass -File $envoi "$env:TEMP\t.xml" | Out-Host }
Send 'Camille' 'On se retrouve à 21 h pour la partie ? Je ramène les manettes et de quoi manger.'; $ok = Wait-Toast 'Camille. On se retrouve*'
$r = Banner; "Bannière de Windows : $(if ($r) { "$($r.L),$($r.T) - $($r.Rr),$($r.Bb)" } else { 'introuvable' })"; Shot '27-windows-1'; Check 'notification de Windows reprise par le dock' $ok
Send 'Ancien modèle' 'Deuxième message' 'ToastText02'; Send 'Troisième' 'Encore un message'; Start-Sleep 2; Shot '28-windows-empilees'
$nb = @($A::RootElement.FindAll($T::Children, (New-Object Windows.Automation.AndCondition $c1, (New-Object Windows.Automation.PropertyCondition $A::AutomationIdProperty, 'notif')))).Count; "Notifications affichées ensemble : $nb"; Check 'elles s''empilent' ($nb -ge 2)
$r = Banner; if ($r) { Check 'la bannière de Windows est hors de l''écran' ($r.L -ge 1920) }
Start-Sleep 12; Check 'elles partent' (-not (Toast-On))
# L'historique : ce qui est passé, et ce qui arrive en « Ne pas déranger » sans s'afficher
function Past { @(foreach ($w in $A::RootElement.FindAll($T::Children, $c1)) { foreach ($e in $w.FindAll($T::Descendants, (New-Object Windows.Automation.PropertyCondition $A::AutomationIdProperty, 'past'))) { $e.Current.Name } }) }
"Case : $((Tile 'bell').Current.Name)"; Check 'la case annonce celles qu''on n''a pas ouvertes' ((Tile 'bell').Current.Name -eq 'Notifications (3)')
Click-Tile 'settings'; Start-Sleep 1; Click-Tile 'cc-dnd'; Outside; Start-Sleep 5; Send 'Pendant ce temps' 'Un message en mode Ne pas déranger'; Start-Sleep 4; Check 'rien ne s''affiche en Ne pas déranger' (-not (Toast-On))
Click-Tile 'bell'; [U]::SetCursorPos(300, 500) | Out-Null; Start-Sleep 1; Shot '2B-historique'; $h = Past; "Historique : $($h -join ' / ')"; Check 'tout est dans l''historique, la dernière en haut' ($h.Count -eq 4 -and $h[0] -like 'Pendant ce temps*' -and $h[3] -like 'Camille*'); Outside; Start-Sleep 2; Check 'la case redevient calme' ((Tile 'bell').Current.Name -eq 'Notifications')
Click-Tile 'settings'; Start-Sleep 1; Click-Tile 'cc-dnd'; Outside; Start-Sleep 5
# Pastille : les notifications d'une application ouverte, jusqu'à ce qu'on la regarde
Start-Process conhost.exe -ArgumentList 'powershell.exe', '-NoExit', '-NoProfile', '-Command', '"$Host.UI.RawUI.WindowTitle = ''Atelier''"'; 1..20 | % { if (-not $pw) { Start-Sleep -Milliseconds 500; $pw = Get-Process | ? { $_.MainWindowTitle -eq 'Atelier' } | Select-Object -First 1 } }; Start-Sleep 3; $pwh = $pw.MainWindowHandle; "Fenêtre : $($pw.ProcessName)"; Mettre-Devant (Get-Process -Id $note.Id).MainWindowHandle; Start-Sleep 2
function Case-Ps { foreach ($w in $A::RootElement.FindAll($T::Children, $c1)) { foreach ($e in $w.FindAll($T::Descendants, [Windows.Automation.Condition]::TrueCondition)) { if ($e.Current.AutomationId -like 'run:*powershell*') { return $e } } } }
"Case : $((Case-Ps).Current.Name), fenêtre $pwh"; Send 'Pour la pastille' 'Un'; Send 'Pour la pastille' 'Deux'; Start-Sleep 4; $n1 = (Case-Ps).Current.ItemStatus; Shot '2C-pastille-notifications'; Mettre-Devant $pwh; Start-Sleep 3; $cps = $null; 1..10 | % { if (-not $cps) { $cps = Case-Ps; if (-not $cps) { Start-Sleep -Milliseconds 200 } } }; Check 'sa case est toujours là' ([bool]$cps); $n2 = "$($cps.Current.ItemStatus)"
"Pastille : '$n1' puis '$n2'"; Check 'la pastille compte les notifications' ([int]"0$n1" -ge 2); Check 'elle s''efface quand on regarde l''application' ($n2 -eq ''); if ($pw) { Stop-Process -Id $pw.Id -Force }; Start-Sleep 10
Ouvrir 'notifs'; Shot 'S29-reglages-notifs'; Click-Row 'Celles de Windows*'; Fermer
Send 'Déplacée' 'Bannière de Windows, en haut à droite'; Start-Sleep 4; $r = Banner; "Bannière déplacée : $(if ($r) { "$($r.L),$($r.T) - $($r.Rr),$($r.Bb)" })"; Shot '30-windows-deplacee'; Check 'pas de doublon' (-not (Toast-On))
if ($r) { Check 'la bannière est en haut à droite' ($r.T -lt 60 -and $r.Rr -le 1920 -and $r.Rr -gt 1700) }
Ouvrir 'notifs'; Click-Row 'Dans le style*'; Fermer; Start-Sleep 5

# 7. Alléger Windows, avec assez d'applications au démarrage pour devoir faire défiler
Ouvrir 'light'; [U]::SetCursorPos(300, 500) | Out-Null; Start-Sleep 5; Shot 'S32-alleger'
$txt = foreach ($w in $A::RootElement.FindAll($T::Children, $c1)) { $w.FindAll($T::Descendants, (New-Object Windows.Automation.PropertyCondition $A::ControlTypeProperty, ([Windows.Automation.ControlType]::Text))) | % { $_.Current.Name } }
"Mesures : $(@($txt) -match 'Mo ·|Ne tourne pas' -join ' / ')"; Check 'la mémoire est mesurée' ([bool](@($txt) -match '^[1-9]\d* Mo · '))
function Run-State { ((Get-ItemProperty 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run' -ErrorAction SilentlyContinue).'Essai 01')[0] }
Click-Named 'Essai 01'; Check 'application coupée au démarrage' ((Run-State) -eq 3); Click-Named 'Essai 01'; Check 'puis remise' ((Run-State) -eq 2)
Check 'sans rien supprimer' ([bool](Get-ItemProperty $run).'Essai 01')
$adv = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced'
Click-Named 'Widgets (météo, actualités)'; Check 'widgets coupés' ((Get-ItemProperty $adv).TaskbarDa -eq 0); Click-Named 'Widgets (météo, actualités)'; Check 'widgets remis' ((Get-ItemProperty $adv).TaskbarDa -eq 1)
# La barre de défilement
$sb = foreach ($w in $A::RootElement.FindAll($T::Children, $c1)) { $w.FindFirst($T::Descendants, (New-Object Windows.Automation.PropertyCondition $A::ControlTypeProperty, ([Windows.Automation.ControlType]::ScrollBar))) }
$sb = @(@($sb) -ne $null)[0]; Check 'barre de défilement présente' ([bool]$sb); $th = $sb.FindFirst($T::Descendants, (New-Object Windows.Automation.PropertyCondition $A::ControlTypeProperty, ([Windows.Automation.ControlType]::Thumb)))
$v = { $sb.GetCurrentPattern([Windows.Automation.RangeValuePattern]::Pattern).Current.Value }; $v0 = & $v; $c = Center $th; "Rond : $($th.Current.BoundingRectangle), barre : $($sb.Current.BoundingRectangle)"
[U]::SetCursorPos([int]$c[0], [int]$c[1]) | Out-Null; Start-Sleep -Milliseconds 300; [U]::mouse_event(2, 0, 0, 0, [IntPtr]::Zero); 1..10 | % { [U]::SetCursorPos([int]$c[0], [int]($c[1] + 20 * $_)) | Out-Null; Start-Sleep -Milliseconds 40 }; Shot '33-defilement'; [U]::mouse_event(4, 0, 0, 0, [IntPtr]::Zero); Start-Sleep -Milliseconds 300
"Défilement : $v0 -> $(& $v)"; Check 'la barre fait défiler' ((& $v) -gt $v0 + 5); Fermer
}
if ($Partie -in 0, 5) {
# 8. Captures d'écran
$cap = [Environment]::GetFolderPath('MyPictures') + '\Screenshots'
function Open-Last { $w = @(Win 'capture') | Sort-Object { $_.Current.BoundingRectangle.Y } | Select-Object -Last 1; $c = Center ($w.FindFirst($T::Descendants, (New-Object Windows.Automation.PropertyCondition $A::NameProperty, 'Ouvrir'))); Click-At $c[0] $c[1] }
function Files { @(Get-ChildItem $cap -Filter *.png -ErrorAction SilentlyContinue | Sort-Object LastWriteTime) }
function Size($f) { $i = [Drawing.Image]::FromFile($f.FullName); "$($i.Width)x$($i.Height)"; $i.Dispose() }
Keys 0x5B 0x10 0x53; Check 'Win + Maj + S : l''écran se fige' (@(Win 'snip').Count -eq 1); Shot '40-choix-fenetre'
Keys 0x1B; Check 'Échap annule' (@(Win 'snip').Count -eq 0 -and @(Files).Count -eq 0)
Keys 0x5B 0x10 0x53; Glide 1200 300 1600 600 '41-choix-zone'; Start-Sleep 2; Shot '42-rangee'
Check 'le sélecteur se ferme' (@(Win 'snip').Count -eq 0); Check 'une capture enregistrée' (@(Files).Count -eq 1); $f1 = @(Files)[0]; "Fichier : $($f1.Name), $(Size $f1)"; Check 'à la bonne taille' ((Size $f1) -eq '400x300')
Check 'copiée aussi' ([Windows.Forms.Clipboard]::ContainsImage()); Check 'rangée en bas à droite' (@(Win 'capture').Count -eq 1)
Keys 0x5B 0x10 0x53; Click-At 600 400; Start-Sleep 2; Check 'un clic prend une fenêtre' (@(Files).Count -eq 2); "Fenêtre : $(Size @(Files)[-1])"
Keys 0x5B 0x10 0x53; Keys 0x0D; Start-Sleep 2; Check 'Entrée prend tout l''écran' ((Size @(Files)[-1]) -eq '1920x1080')
Copy-Item $f1.FullName "$cap\Impr ecran.png"; Start-Sleep 3; Check 'une capture faite autrement est rangée aussi' (@(Win 'capture').Count -eq 4); Shot '43-quatre'

# Glisser la dernière capture sur le bureau
$bur = [Environment]::GetFolderPath('Desktop'); $w = @(Win 'capture') | Sort-Object { $_.Current.BoundingRectangle.Y } | Select-Object -Last 1; $q = $w.Current.BoundingRectangle
[Slide]::Watch([IntPtr]$w.Current.NativeWindowHandle); Glide ([int]($q.X + 100)) ([int]($q.Y + 60)) 1400 960 '44-glisser'; Start-Sleep 2; Check 'déposée sur le bureau' (Test-Path "$bur\Impr ecran.png"); Check 'le fichier d''origine reste' (Test-Path "$cap\Impr ecran.png")
"Capture déposée : de $($q.X) à $([Slide]::Far)"; Check 'une fois déposée, elle glisse à droite et disparaît' ([Slide]::Gone -and [Slide]::Far -gt $q.X + 60 -and @(Win 'capture').Count -eq 3)
$w = @(Win 'capture') | Sort-Object { $_.Current.BoundingRectangle.Y } | Select-Object -Last 1; $q = $w.Current.BoundingRectangle; [Slide]::Watch([IntPtr]$w.Current.NativeWindowHandle)
$x = $w.FindFirst($T::Descendants, (New-Object Windows.Automation.PropertyCondition $A::NameProperty, "Retirer d'ici")); $c = Center $x; [U]::SetCursorPos([int]$c[0], [int]$c[1]) | Out-Null; Start-Sleep 2; Shot '59-survol-croix'; Click-At ([int]$c[0]) ([int]$c[1]); Start-Sleep 1
"Croix : de $($q.X) à $([Slide]::Far)"; Check 'la croix la fait glisser aussi' ([Slide]::Gone -and [Slide]::Far -gt $q.X + 60 -and @(Win 'capture').Count -eq 2)
Remove-Item "$cap\Impr ecran.png"; Start-Sleep 1; Copy-Item $f1.FullName "$cap\Impr ecran.png"; Start-Sleep 3; Check 'une nouvelle capture prend la place' (@(Win 'capture').Count -eq 3)
# La pousser vers la droite pour la renvoyer
function Derniere { @(Win 'capture') | Sort-Object { $_.Current.BoundingRectangle.Y } | Select-Object -Last 1 }
$w = Derniere; $q = $w.Current.BoundingRectangle; [Slide]::Watch([IntPtr]$w.Current.NativeWindowHandle); $x0 = [int]($q.X + 90); $y0 = [int]($q.Y + 60)
Glide $x0 $y0 ($x0 + 40) $y0; Start-Sleep 1; "Petite poussée : de $($q.X) à $([Slide]::Far), revenue à $((Derniere).Current.BoundingRectangle.X)"; Check 'à peine poussée, elle suit puis revient' ([Slide]::Far -gt $q.X + 25 -and @(Win 'capture').Count -eq 3 -and [math]::Abs((Derniere).Current.BoundingRectangle.X - $q.X) -le 1)
Glide $x0 $y0 ($x0 + 130) ($y0 + 8) '5A-pousser'; Start-Sleep 1; "Poussée : jusqu'à $([Slide]::Far)"; Check 'poussée plus loin, elle glisse dehors' ([Slide]::Gone -and [Slide]::Far -gt $q.X + 150 -and @(Win 'capture').Count -eq 2); Check 'son fichier reste' (Test-Path "$cap\Impr ecran.png"); Check 'l''éditeur ne s''est pas ouvert' (@(Win 'editor').Count -eq 0)
$q = (Derniere).Current.BoundingRectangle; $avant = @(Get-ChildItem $bur -Filter *.png).Count; [U]::SetCursorPos([int]($q.X + 60), [int]($q.Y + 60)) | Out-Null; Start-Sleep -Milliseconds 250; [U]::mouse_event(2, 0, 0, 0, [IntPtr]::Zero); foreach ($d in 10, 20, 30, 40) { [U]::SetCursorPos([int]($q.X + 60 + $d), [int]($q.Y + 60)) | Out-Null; Start-Sleep -Milliseconds 40 }
1..25 | % { [U]::SetCursorPos([int]($q.X + 100 + (1250 - $q.X - 100) * $_ / 25), [int]($q.Y + 60 + (930 - $q.Y - 60) * $_ / 25)) | Out-Null; Start-Sleep -Milliseconds 25 }; Start-Sleep -Milliseconds 200; [U]::mouse_event(4, 0, 0, 0, [IntPtr]::Zero); Start-Sleep 2
Check 'partie à droite puis ramenée vers le bureau : le fichier est déposé' (@(Get-ChildItem $bur -Filter *.png).Count -eq $avant + 1 -and @(Win 'capture').Count -eq 1)
Remove-Item "$cap\Impr ecran.png"; Start-Sleep 1; foreach ($n in 'Autre', 'Impr ecran') { Copy-Item $f1.FullName "$cap\$n.png"; Start-Sleep 3 }; Check 'de nouveau trois captures' (@(Win 'capture').Count -eq 3)

# L'ouvrir et l'annoter
Open-Last; Start-Sleep 2; $ed = @(Win 'editor')[0]; Check 'l''éditeur s''ouvre' ([bool]$ed); $z = $ed.Current.BoundingRectangle; "Éditeur : $z"
$cx = [int]($z.X + $z.Width / 2); $cy = [int]($z.Y + $z.Height / 2 + 40)
Glide ($cx - 300) ($cy - 150) ($cx - 100) ($cy - 60)
Click-Tile 'tool-arrow'; Glide ($cx - 250) ($cy + 120) ($cx - 60) ($cy + 20)
Click-Tile 'tool-box'; Glide ($cx - 40) ($cy - 160) ($cx + 120) ($cy - 60)
Click-Tile 'tool-marker'; Glide ($cx - 40) ($cy + 150) ($cx + 200) ($cy + 150)
Click-Tile 'tool-blur'; Glide ($cx + 60) ($cy - 20) ($cx + 300) ($cy + 110)
Click-Tile 'tool-text'; Click-At ($cx - 330) ($cy + 160); [Windows.Forms.SendKeys]::SendWait('Bonjour'); Start-Sleep -Milliseconds 500; Shot '45-ecrire'; Keys 0x0D; [U]::SetCursorPos(300, 1000) | Out-Null; Start-Sleep -Milliseconds 500; Shot '46-editeur'
Keys 0x11 0x53; Start-Sleep 2; $m = "$cap\Impr ecran (modifié).png"; Check 'version modifiée enregistrée' (Test-Path $m); Check 'même taille que l''original' ((Size (Get-Item $m)) -eq '400x300')
$i0 = [Drawing.Bitmap]::FromFile($f1.FullName); $i1 = [Drawing.Bitmap]::FromFile($m); $diff = 0; $jump0 = 0; $jump1 = 0
foreach ($y in 0..29) { foreach ($x in 0..39) { if ($i0.GetPixel($x * 10, $y * 10) -ne $i1.GetPixel($x * 10, $y * 10)) { $diff++ } } }; "Points changés : $diff / 1200"; $i0.Dispose(); $i1.Dispose(); Check 'les annotations sont dans le fichier' ($diff -gt 60)
Click-Tile 'tool-crop'; Glide ($cx - 200) ($cy - 100) ($cx + 100) ($cy + 50); Shot '47-recadre'
Add-Type 'using System; using System.Runtime.InteropServices; public static class Z { [DllImport("user32")] static extern IntPtr GetWindow(IntPtr h, int c); [DllImport("user32")] static extern bool IsWindowVisible(IntPtr h); public static bool Glass(IntPtr h) { IntPtr o = GetWindow(h, 4), n = GetWindow(h, 2); while (n != IntPtr.Zero && n != o && !IsWindowVisible(n)) n = GetWindow(n, 2); return o != IntPtr.Zero && n == o; } }'
$eh = [IntPtr]$ed.Current.NativeWindowHandle; Check 'le verre est juste sous l''éditeur' ([Z]::Glass($eh)); Click-At 600 170; Open-Last; Start-Sleep 1; Check 'rouvrir la même capture ramène l''éditeur' (@(Win 'editor').Count -eq 1); Check 'et le verre suit' ([Z]::Glass($eh))
Click-Row 'Agrandir'; Start-Sleep 1; $g = @(Win 'editor')[0].Current.BoundingRectangle; $wa = [Windows.Forms.Screen]::PrimaryScreen.WorkingArea; "Agrandi : $g ; place libre : $wa"; Check 'agrandi sans couvrir le dock' ($g.X -eq $wa.X -and $g.Y -eq $wa.Y -and $g.Width -eq $wa.Width -and $g.Height -eq $wa.Height); Shot '56-editeur-agrandi'
Click-Row 'Agrandir'; Start-Sleep 1; Check 'puis remis à sa taille' (@(Win 'editor')[0].Current.BoundingRectangle -eq $z)
Ouvrir 'look'; Opacity 0; Shot 'S57-opacite-reglages'; Fermer; [U]::SetCursorPos(300, 1000) | Out-Null; Start-Sleep 1; Shot '58-opacite-0-partout'; Click-At ([int]$z.X + 160) ([int]$z.Y + 16)
Keys 0x1B; Start-Sleep 1; Shot '48-fermer'; Check 'il demande avant de perdre les changements' ([bool]@(Win 'editor')[0]); Click-Row 'Ne pas enregistrer'; Start-Sleep 1; Check 'il se ferme' (@(Win 'editor').Count -eq 0)

# Liste des applications : le rond de la barre de défilement
Click-Tile 'apps'; Start-Sleep 3; [U]::SetCursorPos(300, 1000) | Out-Null; Start-Sleep 2; Shot '49-applications'
$w = @($A::RootElement.FindAll($T::Children, $c1) | ? { $_.FindFirst($T::Descendants, (New-Object Windows.Automation.PropertyCondition $A::NameProperty, 'Rechercher')) })[0].Current.BoundingRectangle; "Liste : $w"; [U]::SetCursorPos([int]($w.X + $w.Width / 2), [int]($w.Y + 200)) | Out-Null; [U]::mouse_event(0x800, 0, 0, -360, [IntPtr]::Zero); Start-Sleep -Milliseconds 400; Shot '49B-defile'; [U]::SetCursorPos([int]($w.Right - 14), [int]($w.Y + 200)) | Out-Null; Start-Sleep -Milliseconds 600; Shot '49C-barre-survolee'; Outside
# Téléchargements : grandes vignettes, à glisser.
$dl = "$env:USERPROFILE\Downloads"; New-Item -ItemType Directory -Force $dl | Out-Null
Copy-Item $f1.FullName "$dl\photo.png"; Set-Content "$dl\Guide du jeu avec un nom assez long.txt" 'x'; Set-Content "$dl\En cours.crdownload" 'x'; Compress-Archive "$dl\photo.png" "$dl\base.zip" -Force; New-Item -ItemType Directory -Force "$dl\Dossier" | Out-Null; 1..9 | % { Copy-Item $wp "$dl\fond $_.bmp"; (Get-Item "$dl\fond $_.bmp").LastWriteTime = (Get-Date).AddDays(-[int]($_ / 3)) }
Click-Tile 'downloads'; Start-Sleep 4; [U]::SetCursorPos(300, 1000) | Out-Null; Start-Sleep -Milliseconds 500; Shot '51-telechargements'
$e = foreach ($w in $A::RootElement.FindAll($T::Children, $c1)) { $w.FindFirst($T::Descendants, (New-Object Windows.Automation.PropertyCondition $A::NameProperty, 'photo.png')) }; $e = @(@($e) -ne $null)[0]; Check 'l''image est dans la liste' ([bool]$e)
$noms = @(Get-ChildItem $dl | % Name); $vus = @(foreach ($w in $A::RootElement.FindAll($T::Children, $c1)) { $w.FindAll($T::Descendants, (New-Object Windows.Automation.PropertyCondition $A::ControlTypeProperty, ([Windows.Automation.ControlType]::Button))) | % { $_.Current.Name } | ? { $_ -in $noms } }); "Téléchargements affichés : $($vus -join ', ')"; Check 'seulement les 12 plus récents' ($vus.Count -eq 12); Check 'un téléchargement en cours n''est pas montré' ($vus -notcontains 'En cours.crdownload'); $c = Center $e
function Cases { @(foreach ($w in $A::RootElement.FindAll($T::Children, $c1)) { $w.FindAll($T::Descendants, (New-Object Windows.Automation.PropertyCondition $A::ControlTypeProperty, ([Windows.Automation.ControlType]::Button))) | ? { $_.Current.Name -in $noms } | % { $_.Current.BoundingRectangle } }) }
$k = Cases; $gx = @($k | Group-Object { [int]$_.X }); $gy = @($k | Group-Object { [int]$_.Y }); "Grille : colonnes $($gx.Name -join ', ') ; lignes $($gy.Name -join ', ')"; Check 'quatre colonnes et trois lignes bien droites' ($gx.Count -eq 4 -and $gy.Count -eq 3); Check 'toutes les cases ont la même taille' (@($k | Group-Object { "$([int]$_.Width)x$([int]$_.Height)" }).Count -eq 1)
Glide ([int]$c[0]) ([int]$c[1]) 1000 960 '52-glisser-telechargement'; Start-Sleep 2; Check 'fichier déposé sur le bureau' (Test-Path "$bur\photo.png"); Outside
Click-Tile 'downloads'; Start-Sleep -Milliseconds 400; Shot '53-telechargements-aussitot'; Copy-Item $wp "$dl\Arrive pendant ce temps.bmp"; (Get-Item "$dl\Arrive pendant ce temps.bmp").LastWriteTime = Get-Date; $noms += 'Arrive pendant ce temps.bmp'; Start-Sleep 3
$vus = @(foreach ($w in $A::RootElement.FindAll($T::Children, $c1)) { $w.FindAll($T::Descendants, (New-Object Windows.Automation.PropertyCondition $A::ControlTypeProperty, ([Windows.Automation.ControlType]::Button))) | % { $_.Current.Name } | ? { $_ -in $noms } }); "Puis : $($vus -join ', ')"; Check 'un nouveau fichier arrive sans rouvrir le menu' ($vus[0] -eq 'Arrive pendant ce temps.bmp'); Check 'le fichier déplacé n''y est plus' ($vus -notcontains 'photo.png' -or (Test-Path "$dl\photo.png")); Outside
# Coller une capture la fait partir ; coller autre chose, non
Copy-Item $f1.FullName "$cap\A coller.png"; Start-Sleep 3; $n0 = @(Win 'capture').Count; [Windows.Forms.Clipboard]::SetText('rien à voir'); Click-At 700 500; Keys 0x11 0x56; Start-Sleep 3; Check 'coller du texte ne range rien' (@(Win 'capture').Count -eq $n0)
$im = [Drawing.Image]::FromFile($f1.FullName); [Windows.Forms.Clipboard]::SetImage($im); $im.Dispose(); $w = Derniere; $q = $w.Current.BoundingRectangle; [Slide]::Watch([IntPtr]$w.Current.NativeWindowHandle); Keys 0x11 0x56; Start-Sleep 4; "Captures : $n0 puis $(@(Win 'capture').Count) ; glissée de $($q.X) à $([Slide]::Far)"; Check 'coller une capture la fait partir' (@(Win 'capture').Count -eq $n0 - 1); Check 'en glissant à droite' ([Slide]::Gone -and [Slide]::Far -gt $q.X + 60)
# Icônes sans fond
Ouvrir 'look'; Click-Named 'Fond derrière les icônes'; Start-Sleep 1; Shot '50-sans-fond'; Click-Named 'Fond derrière les icônes'
Click-Tile 'set-keys'; Click-Reglage "Captures d'écran (Win + Maj + S)"; Start-Sleep 1; Check 'réglage coupé : plus de captures rangées' (@(Win 'capture').Count -eq 0); Click-Reglage "Captures d'écran (Win + Maj + S)"
# Sans qu'on y touche, elles s'en vont seules ; la souris dessus les retient
Regler 'Captures et vidéos affichées' 5; Shot '5G-duree-captures'; Fermer; [U]::SetCursorPos(300, 500) | Out-Null
Copy-Item $f1.FullName "$cap\Seule.png"; Start-Sleep 3; Check 'elle se range' (@(Win 'capture').Count -eq 1); $b = (Derniere).Current.BoundingRectangle; [Slide]::Watch([IntPtr](Derniere).Current.NativeWindowHandle); Start-Sleep 6
"Partie seule : jusqu'à $([Slide]::Far)"; Check 'sans rien faire, elle part au bout du temps choisi' (@(Win 'capture').Count -eq 0); Check 'en glissant à droite, elle aussi' ([Slide]::Gone -and [Slide]::Far -gt $b.X + 60); Check 'son fichier reste, lui' (Test-Path "$cap\Seule.png")
Copy-Item $f1.FullName "$cap\Tenue.png"; Start-Sleep 2; $c = Center (Derniere); [U]::SetCursorPos([int]$c[0], [int]$c[1]) | Out-Null; Start-Sleep 9; Check 'la souris dessus la retient' (@(Win 'capture').Count -eq 1); [U]::SetCursorPos(300, 500) | Out-Null; Start-Sleep 8; Check 'puis elle part' (@(Win 'capture').Count -eq 0)
# Notification qui repart vers la droite
Ouvrir 'notifs'; Click-Row 'Voir un exemple*'; Fermer; [U]::SetCursorPos(300, 1000) | Out-Null
Add-Type 'using System; using System.Runtime.InteropServices; public static class G { [StructLayout(LayoutKind.Sequential)] public struct R { public int L, T, Rr, Bb; } [DllImport("user32")] static extern bool GetWindowRect(IntPtr h, out R r); public static int Far(IntPtr h) { R r; int m = 0; var t = System.Diagnostics.Stopwatch.StartNew(); while (t.ElapsedMilliseconds < 15000 && GetWindowRect(h, out r)) { m = Math.Max(m, r.L); System.Threading.Thread.Sleep(5); } return m; } }'
$n = @(Win 'notif')[0]; Start-Sleep 1; $x0 = $n.Current.BoundingRectangle.X; $max = [G]::Far([IntPtr]$n.Current.NativeWindowHandle); "Notification : de $x0 à $max"; Check 'elle glisse vers la droite' ($max -gt $x0 + 60); Check 'puis disparaît' (-not (Toast-On))
}
if ($Partie -in 0, 6) {
# 9. Presse-papiers : gardé d'un démarrage à l'autre, collé depuis la liste
Add-Type -AssemblyName System.Windows.Forms; Add-Type -AssemblyName System.Drawing
$dir = "$env:APPDATA\Docks\clips"; $CB = [Windows.Forms.Clipboard]
function Clip-Rows { @(foreach ($w in $A::RootElement.FindAll($T::Children, $c1)) { foreach ($e in $w.FindAll($T::Descendants, (New-Object Windows.Automation.PropertyCondition $A::AutomationIdProperty, 'clip'))) { $e } }) }
function Clip-Names { @(Clip-Rows | % { $_.Current.Name }) }
function Stored { @(Get-ChildItem $dir -Filter *.clip -ErrorAction SilentlyContinue).Count }
function Copy-Text($s) { $CB::SetText($s); Start-Sleep -Milliseconds 700 }
$n0 = Stored; "Déjà gardé au départ : $n0"
# Le texte du Bloc-notes, demandé directement à sa zone de saisie
Add-Type @"
using System; using System.Text; using System.Runtime.InteropServices;
public static class NP { delegate bool E(IntPtr h, IntPtr l); [DllImport("user32")] static extern IntPtr WindowFromPoint(long p); [DllImport("user32", CharSet=CharSet.Unicode)] static extern IntPtr SendMessage(IntPtr h, int m, IntPtr w, StringBuilder s);
  [DllImport("user32", CharSet=CharSet.Unicode)] static extern int GetClassName(IntPtr h, StringBuilder s, int n);
  public static IntPtr At(int x, int y) { return WindowFromPoint(((long)y << 32) | (uint)x); }
  public static string Class(IntPtr h) { var s = new StringBuilder(200); GetClassName(h, s, 200); return s.ToString(); }
  public static string Text(IntPtr h) { var s = new StringBuilder(20000); SendMessage(h, 13, (IntPtr)20000, s); return s.ToString(); } }
"@
$zone = [NP]::At(700, 500); "Zone de saisie : $([NP]::Class($zone))"; Check 'le Bloc-notes est prêt' ([NP]::Class($zone) -like '*Edit*'); function Note { [NP]::Text($zone) }

Copy-Text 'Premier texte copié'; Copy-Text "Deuxième texte copié,`r`nsur deux lignes"
$bmp = New-Object Drawing.Bitmap 640, 360; $g = [Drawing.Graphics]::FromImage($bmp); $g.Clear([Drawing.Color]::SteelBlue); $g.FillEllipse([Drawing.Brushes]::Gold, 200, 60, 240, 240); $CB::SetImage($bmp); Start-Sleep 1
$file = "$env:TEMP\Facture de décembre.txt"; Set-Content $file 'x'; $l = New-Object Collections.Specialized.StringCollection; [void]$l.Add($file); $CB::SetFileDropList($l); Start-Sleep 1
Check 'quatre copies gardées' ((Stored) -eq $n0 + 4)
$o = New-Object Windows.Forms.DataObject; $o.SetText('motdepasse-secret'); $o.SetData('ExcludeClipboardContentFromMonitorProcessing', (New-Object IO.MemoryStream (, [byte[]](1, 0, 0, 0)))); $CB::SetDataObject($o, $true); Start-Sleep 1
$o = New-Object Windows.Forms.DataObject; $o.SetText('motdepasse-secret'); $o.SetData('CanIncludeInClipboardHistory', (New-Object IO.MemoryStream (, [byte[]](0, 0, 0, 0)))); $CB::SetDataObject($o, $true); Start-Sleep 1
Check 'un mot de passe signalé n''est pas gardé' ((Stored) -eq $n0 + 4)
Copy-Text 'Premier texte copié'; Check 'copié de nouveau : pas de doublon' ((Stored) -eq $n0 + 4); Copy-Text "Deuxième texte copié,`r`nsur deux lignes"
$clair = Get-ChildItem $dir -Filter *.clip | ? { $b = [IO.File]::ReadAllBytes($_.FullName); [Text.Encoding]::Unicode.GetString($b).Contains('Premier') -or [Text.Encoding]::UTF8.GetString($b).Contains('Premier') -or [Text.Encoding]::UTF8.GetString($b).Contains('Facture') }
Check 'rien n''est lisible sur le disque' (-not $clair)

Click-At 700 500; Keys 0x5B 0x56; Start-Sleep 1; "Liste : $((Clip-Names) -join ' | ')"; Shot '60-presse-papiers'
Check 'Win + V ouvre la liste' ((Clip-Rows).Count -eq $n0 + 4); Check 'la dernière copie est en tête' (@(Clip-Names)[0] -like 'Deuxième*'); Check 'et sélectionnée' ((Clip-Rows)[0].Current.HasKeyboardFocus)
Check 'le secret n''y est pas' (-not ((Clip-Names) -like '*secret*'))
Keys 0x5B 0x56; Check 'Win + V la referme' ((Clip-Rows).Count -eq 0)
Keys 0x5B 0x56; Start-Sleep 1; Keys 0x28; Keys 0x0D; Start-Sleep 1; "Bloc-notes : $(Note)"; Check 'flèche et Entrée : la première copie est collée' ((Note) -like '*Premier texte copié*'); Check 'la liste s''est fermée' ((Clip-Rows).Count -eq 0)
Keys 0x5B 0x56; Start-Sleep 1; $e = Clip-Rows | ? { $_.Current.Name -like 'Deuxième*' } | Select-Object -First 1; $c = Center $e; Click-At $c[0] $c[1]; Start-Sleep 1; "Bloc-notes : $(Note)"
Check 'un clic colle l''autre à la suite' ((Note) -like "*Premier texte copiéDeuxième texte copié,*sur deux lignes*"); Check 'aucun doublon' ((Stored) -eq $n0 + 4)

# Glisser une copie jusqu'à une autre application
@"
using System; using System.IO; using System.Drawing; using System.Windows.Forms;
static class P { [STAThread] static void Main(string[] a) {
  var f = new Form { Text = "Depot", StartPosition = FormStartPosition.Manual, Left = 900, Top = 60, Width = 980, Height = 900, AllowDrop = true, BackColor = Color.SteelBlue };
  f.DragEnter += (s, e) => { e.Effect = DragDropEffects.Copy; f.BackColor = Color.SeaGreen; }; f.DragLeave += (s, e) => f.BackColor = Color.SteelBlue;
  f.DragDrop += (s, e) => { f.BackColor = Color.SteelBlue; var d = e.Data; File.WriteAllText(a[0], d.GetDataPresent(DataFormats.FileDrop) ? "fichier:" + string.Join("|", (string[])d.GetData(DataFormats.FileDrop)) : "texte:" + d.GetData(DataFormats.UnicodeText)); }; Application.Run(f); } }
"@ | Set-Content "$env:TEMP\depot.cs"
& "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe" /nologo /target:winexe "/out:$env:TEMP\Depot.exe" /r:System.Windows.Forms.dll /r:System.Drawing.dll "$env:TEMP\depot.cs"
$dep = Start-Process "$env:TEMP\Depot.exe" "`"$env:TEMP\depot.txt`"" -PassThru; Start-Sleep 3; $avant = $CB::GetText()
function Deposer($like, $shot, $x = 1250, $y = 500) { Remove-Item "$env:TEMP\depot.txt" -ErrorAction SilentlyContinue; if ((Clip-Rows).Count -eq 0) { Keys 0x5B 0x56; Start-Sleep 1 }; $c = Center (Clip-Rows | ? { $_.Current.Name -like $like } | Select-Object -First 1); Drag ([int]$c[0]) ([int]$c[1]) $x $y $shot; Get-Content "$env:TEMP\depot.txt" -Raw -Encoding UTF8 -ErrorAction SilentlyContinue }
$recu = Deposer 'Deuxième*' '66-glisser-texte'; "Déposé : $recu"; Check 'un texte glissé arrive entier' ($recu -like "texte:Deuxième texte copié,*sur deux lignes*"); Check 'la liste s''est effacée' ((Clip-Rows).Count -eq 0)
$recu = Deposer 'Image 640*' '67-glisser-image'; "Déposé : $recu"; $f = "$recu" -replace '^fichier:', ''; $ok = $false; if ($f -and (Test-Path $f)) { $i = [Drawing.Bitmap]::FromFile($f); $ok = $i.Width -eq 640 -and $i.GetPixel(320, 180).R -gt 200; $i.Dispose() }; Check 'une image glissée arrive comme un fichier PNG' ($ok -and $f -like '*.png')
$recu = Deposer 'Facture*' '68-glisser-fichier'; "Déposé : $recu"; Check 'un fichier glissé arrive' ($recu -eq "fichier:$file")
Check 'le presse-papiers n''a pas changé' ($CB::GetText() -eq $avant); Check 'ni la liste' ((Stored) -eq $n0 + 4)
Stop-Process $dep; Start-Sleep 1; Click-At 700 500; Keys 0x5B 0x56; Start-Sleep 1; $c = Center (Clip-Rows)[0]; Drag ([int]$c[0]) ([int]$c[1]) ([int]$c[0]) ([int]$c[1] + 40); Check 'relâchée dans la liste : elle reste ouverte, rien n''est collé' ((Clip-Rows).Count -eq $n0 + 4); Keys 0x1B; Check 'et se ferme' ((Clip-Rows).Count -eq 0); Click-At 700 500

# Redémarrage : Windows vide le presse-papiers, le dock le remplit de nouveau
function Restart-Dock { Stop-Process $p; Start-Sleep 1; $CB::Clear(); Check 'presse-papiers vidé' (-not $CB::ContainsText()) | Out-Host; $script:p = Start-Process $Exe -PassThru; Start-Sleep 8; $script:c1 = New-Object Windows.Automation.PropertyCondition $A::ProcessIdProperty, $script:p.Id }
Restart-Dock; Check 'après redémarrage, Ctrl + V a de nouveau la dernière copie' ($CB::GetText() -eq "Deuxième texte copié,`r`nsur deux lignes")
Click-At 700 500; Keys 0x11 0x56; Check 'et colle' (([regex]::Matches((Note), 'Deuxième')).Count -eq 2)
Keys 0x5B 0x56; Start-Sleep 1; Check 'toute la liste est revenue' ((Clip-Rows).Count -eq $n0 + 4); Shot '61-apres-redemarrage'
$e = Clip-Rows | ? { $_.Current.Name -like 'Image 640*' } | Select-Object -First 1; Check 'l''image y est' ([bool]$e); $c = Center $e; Click-At $c[0] $c[1]; Start-Sleep 1; $i = $CB::GetImage(); Check 'l''image revient entière' ($i -and $i.Width -eq 640 -and $i.GetPixel(320, 180).R -gt 200 -and $i.GetPixel(5, 5).B -gt 150)
Keys 0x5B 0x56; Start-Sleep 1; $e = Clip-Rows | ? { $_.Current.Name -like 'Facture*' } | Select-Object -First 1; $c = Center $e; Click-At $c[0] $c[1]; Start-Sleep 1; Check 'le fichier revient' ($CB::GetFileDropList()[0] -eq $file)

# Retirer, couper, effacer
Keys 0x5B 0x56; Start-Sleep 1; Keys 0x2E; Check 'Suppr retire la copie' ((Stored) -eq $n0 + 3 -and (Clip-Rows).Count -eq $n0 + 3); Check 'et vide le presse-papiers' (-not $CB::ContainsFileDropList()); Keys 0x1B
Ouvrir 'keys'; Click-Reglage 'Garder ce que je copie (Win + V)'; Fermer; Copy-Text 'Copié pendant que c''est coupé'; Check 'coupé : plus rien n''est gardé' ((Stored) -eq $n0 + 3)
Keys 0x5B 0x56; Check 'coupé : Win + V n''ouvre plus la liste' ((Clip-Rows).Count -eq 0); Keys 0x1B; Outside
Ouvrir 'keys'; Click-Reglage 'Garder ce que je copie (Win + V)'; Fermer; Keys 0x5B 0x56; Start-Sleep 1; Check 'remis : la liste revient' ((Clip-Rows).Count -ge $n0 + 3)
Keys 0x1B

# Épingler, chercher, tout effacer
function Side($row, $name) { $y = (Center $row)[1]; $b = foreach ($w in $A::RootElement.FindAll($T::Children, $c1)) { foreach ($e in $w.FindAll($T::Descendants, (New-Object Windows.Automation.PropertyCondition $A::NameProperty, $name))) { if ([Math]::Abs((Center $e)[1] - $y) -lt 12) { $e } } }; $c = Center @($b)[0]; Click-At $c[0] $c[1] }
function Row-Of($like) { Clip-Rows | ? { $_.Current.Name -like $like } | Select-Object -First 1 }
Copy-Text 'Mon adresse : 12 rue des Lilas'; Copy-Text 'Encore une copie'; Copy-Text 'La plus récente'
Click-At 700 500; Keys 0x5B 0x56; Start-Sleep 1; Side (Row-Of 'Mon adresse*') 'Épingler'; Start-Sleep 1; "Liste : $((Clip-Names) -join ' | ')"; Shot '64-epingle'
Check 'la copie épinglée passe en haut' (@(Clip-Names)[0] -like 'Mon adresse*'); Check 'gardée comme épinglée' (@(Get-ChildItem $dir -Filter *.pin).Count -eq 1)
$tot = (Clip-Rows).Count; [Windows.Forms.SendKeys]::SendWait('encore'); Start-Sleep 1; Shot '65-recherche'; Check 'écrire cherche dans la liste' ((Clip-Rows).Count -eq 1 -and @(Clip-Names)[0] -eq 'Encore une copie')
Keys 0x0D; Start-Sleep 1; Check 'Entrée colle ce qui est trouvé' ((Note) -like '*Encore une copie*')
Restart-Dock; Check 'c''est bien la dernière copie qui revient, pas l''épinglée' ($CB::GetText() -eq 'Encore une copie'); Click-At 700 500; Keys 0x5B 0x56; Start-Sleep 1; Check 'l''épingle survit au redémarrage' (@(Clip-Names)[0] -like 'Mon adresse*' -and (Clip-Rows).Count -eq $tot)
Click-Row 'Tout effacer'; Shot '62-tout-effacer'; Click-Row 'Effacer'; Start-Sleep 1; Keys 0x5B 0x56; Start-Sleep 1; Check 'tout effacer garde l''épinglée' ((Stored) -eq 0 -and (Clip-Rows).Count -eq 1)
Side (Row-Of 'Mon adresse*') 'Ne plus épingler'; Start-Sleep 1; Check 'plus épinglée' ((Stored) -eq 1); Click-Row 'Tout effacer'; Click-Row 'Effacer'; Start-Sleep 1; Keys 0x5B 0x56; Start-Sleep 1; Shot '63-vide'; Check 'liste vide' ((Clip-Rows).Count -eq 0 -and (Panels-Open) -gt 0); Keys 0x1B

# 10. Barre du sélecteur : couleur et texte
function Dock-Id($id) { [bool](Tile $id) }
$px = New-Object Drawing.Bitmap 1, 1; [Drawing.Graphics]::FromImage($px).CopyFromScreen(1500, 960, 0, 0, (New-Object Drawing.Size 1, 1)); $q = $px.GetPixel(0, 0); $code = '#{0:X2}{1:X2}{2:X2}' -f $q.R, $q.G, $q.B
Keys 0x5B 0x10 0x53; Check 'la barre propose image, texte et couleur' ((Dock-Id 'snip-image') -and (Dock-Id 'snip-text') -and (Dock-Id 'snip-color')); Shot '66-barre'
$c = Center (Tile 'snip-color'); Click-At $c[0] $c[1]; [U]::SetCursorPos(1500, 960) | Out-Null; Start-Sleep -Milliseconds 500; Shot '67-pipette'; Click-At 1500 960; Start-Sleep 1
"Couleur : attendue $code, copiée $($CB::GetText())"; Check 'la pipette copie le code de la couleur' ($CB::GetText() -eq $code); Check 'et le dit' ((Toast-Text) -like "*$code*"); Shot '68-couleur'
# La fenêtre Outils : chaque bouton ouvre le bon outil
Click-Tile 'tools'; Start-Sleep 1; [U]::SetCursorPos(300, 500) | Out-Null; Start-Sleep 1; Shot '6B-outils'; foreach ($id in 'pick', 'clips', 'notes', 'tray', 'memory', 'widgets', 'find') { Check "outil $id présent" (Dock-Id "tool-$id") }; foreach ($id in 'shot', 'scroll', 'video', 'text') { Check "outil $id retiré" (-not (Dock-Id "tool-$id")) }; Outside
Outil 'find'; foreach ($i in 1..30) { if (Dock-Id 'find') { break }; Start-Sleep -Milliseconds 200 }; Check 'l''outil Rechercher ouvre la recherche' (Dock-Id 'find'); Keys 0x1B; Start-Sleep 1
Outil 'clips'; Start-Sleep 1; Shot '6C-outils-copies'; Check 'l''outil Presse-papiers montre les copies' (@(Clip-Rows).Count -gt 0); Click-Tile 'cc-back'; Start-Sleep 1; Check 'retour aux outils' (Dock-Id 'tool-pick'); Outside
# La pipette, depuis Outils
Copy-Text 'avant'; Outil 'pick'; Start-Sleep 1; Check 'la pipette ouvre la loupe' (@(Win 'snip').Count -ge 1); Check 'sans la barre de capture' (-not (Dock-Id 'snip-color')); [U]::SetCursorPos(1500, 960) | Out-Null; Start-Sleep -Milliseconds 500; Shot '6A-pipette-dock'
Keys 0x1B; Start-Sleep 1; Check 'Échap annule la pipette' (@(Win 'snip').Count -eq 0 -and $CB::GetText() -eq 'avant')
Outil 'pick'; Start-Sleep 1; Click-At 1500 960; Start-Sleep 1; Check 'la pipette du dock copie le code' ($CB::GetText() -eq $code)
$langues = powershell -NoProfile -Command "[void][Windows.Media.Ocr.OcrEngine, Windows.Foundation, ContentType = WindowsRuntime]; ([Windows.Media.Ocr.OcrEngine]::AvailableRecognizerLanguages | % LanguageTag) -join ','"; "Langues de lecture : $langues"
$bmp = New-Object Drawing.Bitmap 700, 220; $g = [Drawing.Graphics]::FromImage($bmp); $g.Clear([Drawing.Color]::White); $g.TextRenderingHint = 'AntiAlias'; $f = New-Object Drawing.Font 'Segoe UI', 16; $g.DrawString("Bonjour tout le monde`nErreur 1234 dans le jeu", $f, [Drawing.Brushes]::Black, 40, 50)
$cap = "$env:USERPROFILE\Pictures\Screenshots"; New-Item -ItemType Directory -Force $cap | Out-Null; $bmp.Save("$cap\texte.png"); Start-Sleep 3; Shot '69-carte'; Click-Row 'Copier le texte'; Start-Sleep 3; "Lu : $($CB::GetText())"; Shot '70-texte'
if ($langues) {
  Check 'le texte de l''image est copié' ($CB::GetText() -match 'Bonjour tout le monde\r?\n.*1234'); Check 'et le dit aussi' ((Toast-Text) -like '*Texte copié*' -or (Toast-Text) -like "*$code*")
  Copy-Text 'avant'; Keys 0x5B 0x10 0x53; $c = Center (Tile 'snip-text'); Click-At $c[0] $c[1]; Click-At 700 500; Start-Sleep 3; "Lu dans le Bloc-notes : $($CB::GetText())"; Check 'le sélecteur lit le texte d''une fenêtre' ($CB::GetText() -match 'texte')
} else { Check 'sans langue installée, il l''explique' ([bool]$(foreach ($w in $A::RootElement.FindAll($T::Children, $c1)) { if ($w.Current.Name -like '*Lecture du texte indisponible*') { $true } })) }
}
if ($Partie -in 0, 7) {
# 11. Barre de Windows sans doublon, aperçu des fenêtres
function By-Id($id) { @(foreach ($w in $A::RootElement.FindAll($T::Children, $c1)) { if ($w.Current.AutomationId -eq $id) { $w }; foreach ($e in $w.FindAll($T::Descendants, (New-Object Windows.Automation.PropertyCondition $A::AutomationIdProperty, $id))) { $e } }) }
function Bar-Has($like) { $b = $A::RootElement.FindFirst($T::Children, (New-Object Windows.Automation.PropertyCondition $A::ClassNameProperty, 'Shell_TrayWnd')); $script:noms = @($b.FindAll($T::Descendants, $t1) | % { $_.Current.Name }); [bool]($noms -like $like) }
function Np-Tile { foreach ($w in $A::RootElement.FindAll($T::Children, $c1)) { foreach ($e in $w.FindAll($T::Descendants, [Windows.Automation.Condition]::TrueCondition)) { if ($e.Current.AutomationId -like 'run:*notepad*') { return $e } } } }
function Hover-Np { [U]::SetCursorPos(300, 1000) | Out-Null; Start-Sleep 1; $c = Center (Np-Tile); [U]::SetCursorPos([int]$c[0], [int]$c[1]) | Out-Null; Start-Sleep 2 }
Check 'le Bloc-notes est dans le dock' ([bool](Np-Tile)); $r = Bar-Has '*Notepad*'; "Barre de Windows : $($noms -join ' | ')"; Check 'il n''est plus dans la barre de Windows' (-not $r); Shot '71-barre-windows'
Ouvrir 'dock'; Click-Named 'Pas de doublon entre les barres'; Start-Sleep 2; $r = Bar-Has '*Notepad*'; "Barre de Windows, réglage coupé : $($noms -join ' | ')"; Check 'réglage coupé : il y revient' $r
Click-Named 'Pas de doublon entre les barres'; Fermer; Start-Sleep 2; Check 'réglage remis : il en repart' (-not (Bar-Has '*Notepad*'))
$n1 = Start-Process notepad -PassThru; Start-Sleep 4; Check 'une nouvelle fenêtre n''y vient pas' (-not (Bar-Has '*Notepad*'))
$h = (Get-Process -Id $n1.Id).MainWindowHandle; Add-Type 'using System; using System.Runtime.InteropServices; public static class W { [DllImport("user32")] public static extern bool ShowWindow(IntPtr h, int c); [DllImport("user32")] public static extern bool IsIconic(IntPtr h); [DllImport("user32")] public static extern IntPtr GetForegroundWindow(); }'
[W]::ShowWindow($h, 6) | Out-Null; Start-Sleep 2; [W]::ShowWindow($h, 9) | Out-Null; Start-Sleep 3; Check 'ni après avoir été réduite puis rouverte' (-not (Bar-Has '*Notepad*'))
# Une barre de Windows restée derrière les fenêtres revient devant
Add-Type 'using System; using System.Runtime.InteropServices; public static class Ba { [DllImport("user32")] public static extern IntPtr FindWindow(string c, string n); [DllImport("user32")] public static extern int GetWindowLong(IntPtr h, int i); [DllImport("user32")] public static extern bool SetWindowPos(IntPtr h, IntPtr a, int x, int y, int w, int g, uint f); }'
$bw = [Ba]::FindWindow('Shell_TrayWnd', [NullString]::Value); $haute = { ([Ba]::GetWindowLong($bw, -20) -band 8) -ne 0 }; Check 'la barre de Windows est devant' (& $haute); [void][Ba]::SetWindowPos($bw, [IntPtr]-2, 0, 0, 0, 0, 0x13); $avant = & $haute; Start-Sleep 8; "Barre passée derrière : $(-not $avant), revenue : $(& $haute)"; Check 'elle revient devant toute seule' (& $haute)
# Alt + Tab montre quand même toutes les fenêtres, et passe à la précédente
$h2 = (Get-Process notepad | ? { $_.MainWindowHandle -ne 0 -and $_.MainWindowHandle -ne $h } | Select-Object -First 1).MainWindowHandle; $c = Center ($A::FromHandle($h2)); Add-Type 'using System; using System.Runtime.InteropServices; public static class Fw { [DllImport("user32")] public static extern bool SetForegroundWindow(IntPtr h); [DllImport("user32")] public static extern short GetAsyncKeyState(int k); }'
foreach ($x in $h, $h2) { [U]::keybd_event(0x11, 0, 0, [IntPtr]::Zero); [void][Fw]::SetForegroundWindow($x); [U]::keybd_event(0x11, 0, 2, [IntPtr]::Zero); Start-Sleep 1 }; Check 'deux Bloc-notes, la deuxième devant' ([W]::GetForegroundWindow() -eq $h2)
[U]::keybd_event(0x12, 0, 0, [IntPtr]::Zero); Start-Sleep -Milliseconds 80; [U]::keybd_event(9, 0, 0, [IntPtr]::Zero); [U]::keybd_event(9, 0, 2, [IntPtr]::Zero); Start-Sleep 4; Shot '71B-alt-tab'; [U]::keybd_event(9, 0, 0, [IntPtr]::Zero); [U]::keybd_event(9, 0, 2, [IntPtr]::Zero); Start-Sleep -Milliseconds 200; [U]::keybd_event(0x1B, 0, 0, [IntPtr]::Zero); [U]::keybd_event(0x1B, 0, 2, [IntPtr]::Zero); [U]::keybd_event(0x12, 0, 2, [IntPtr]::Zero)
Start-Sleep 3; function Devant2($x) { [U]::keybd_event(0x11, 0, 0, [IntPtr]::Zero); [void][Fw]::SetForegroundWindow($x); [U]::keybd_event(0x11, 0, 2, [IntPtr]::Zero); Start-Sleep -Milliseconds 600 }
foreach ($i in 1..5) { $x, $y = if ($i % 2) { $h, $h2 } else { $h2, $h }; Start-Sleep -Milliseconds 1500; Devant2 $x; Devant2 $y; Keys 0x12 0x09; "Rapide $i : devant $([W]::GetForegroundWindow()), voulu $x"; Check "Alt + Tab très rapide $i : la fenêtre précédente" ([W]::GetForegroundWindow() -eq $x) }
Check 'Alt est bien relâché' (([Fw]::GetAsyncKeyState(0x12) -band 0x8000) -eq 0); Start-Sleep 2
foreach ($i in 1..4) { $but = if ($i % 2) { $h2 } else { $h }; Keys 0x12 0x09; Start-Sleep -Milliseconds 900; "Devant : $([W]::GetForegroundWindow()), voulu : $but"; Check "Alt + Tab $i : la fenêtre précédente" ([W]::GetForegroundWindow() -eq $but) }
Start-Sleep 4; Check 'ensuite la barre de Windows est de nouveau sans doublon' (-not (Bar-Has '*Notepad*'))

Hover-Np; Shot '72-apercu'; $p1 = By-Id 'peek-window'; "Aperçus : $(@($p1 | % { $_.Current.Name }) -join ' | ')"; Check 'l''aperçu montre les deux fenêtres' ($p1.Count -eq 2)
$c = Center $p1[0]; $bm = New-Object Drawing.Bitmap 60, 40; [Drawing.Graphics]::FromImage($bm).CopyFromScreen([int]$c[0] - 30, [int]$c[1], 0, 0, (New-Object Drawing.Size 60, 40)); $blancs = 0; foreach ($x in 0..59) { foreach ($y in 0..39) { $q = $bm.GetPixel($x, $y); if ($q.R -gt 240 -and $q.G -gt 240 -and $q.B -gt 240) { $blancs++ } } }; "Points blancs dans l'aperçu : $blancs / 2400"; Check 'avec la vraie image de la fenêtre' ($blancs -gt 1500)
[U]::SetCursorPos([int]$c[0], [int]$c[1]) | Out-Null; Start-Sleep 2; Check 'il reste quand la souris est dessus' ((By-Id 'peek-window').Count -eq 2); Shot '73-apercu-survol'
[W]::ShowWindow($h, 6) | Out-Null; Start-Sleep 1; Hover-Np; Shot '74-apercu-reduite'; $n1b = foreach ($e in By-Id 'peek-window') { $e }; Check 'la fenêtre réduite y est aussi' (@($n1b).Count -eq 2)
foreach ($i in 0, 1) { if (-not [W]::IsIconic($h)) { break }; if ($i) { Hover-Np }; $c = Center @(By-Id 'peek-window')[$i]; Click-At $c[0] ($c[1] + 20); Start-Sleep 1 }; Check 'un clic ouvre la fenêtre choisie' (-not [W]::IsIconic($h) -and [W]::GetForegroundWindow() -eq $h); Check 'et ferme l''aperçu' ((By-Id 'peek-window').Count -eq 0)
Hover-Np; $x = foreach ($w in $A::RootElement.FindAll($T::Children, $c1)) { foreach ($e in $w.FindAll($T::Descendants, (New-Object Windows.Automation.PropertyCondition $A::NameProperty, 'Fermer la fenêtre'))) { $e } }; $c = Center @($x)[0]; $k0 = @(Get-Process notepad).Count; Click-At $c[0] $c[1]; Start-Sleep 2; Check 'la croix ferme la fenêtre' (@(Get-Process notepad).Count -eq $k0 - 1); Check 'et l''aperçu se met à jour' ((By-Id 'peek-window').Count -le 1)
[U]::SetCursorPos(300, 1000) | Out-Null; Start-Sleep 1; Check 'il part quand la souris s''en va' ((By-Id 'peek-window').Count -eq 0)
# Quitter remet tout dans la barre de Windows
$c = Center (Tile 'settings'); Click-At ([int]$c[0]) ([int]$c[1]) $true; Click-Row 'Quitter Docks'; Start-Sleep 3; Check 'le dock est fermé' ($p.HasExited); $r = Bar-Has '*Notepad*'; "Barre de Windows, dock fermé : $($noms -join ' | ')"; Check 'dock fermé : le Bloc-notes revient dans la barre' $r
$p = Start-Process $Exe -PassThru; Start-Sleep 8; $c1 = New-Object Windows.Automation.PropertyCondition $A::ProcessIdProperty, $p.Id
}
if ($Partie -in 0, 8) {
# 12. Modes en un clic
function Conf { Get-Content "$env:APPDATA\Docks\settings.json" -Raw -Encoding UTF8 | ConvertFrom-Json }
Click-Tile 'settings'; Start-Sleep 3; [U]::SetCursorPos(300, 500) | Out-Null; Start-Sleep 1; Shot '80-modes'; Check 'trois modes dans Paramètres' ((Tile 'cc-mode-0') -and (Tile 'cc-mode-1') -and (Tile 'cc-mode-2'))
Check 'au départ, rien n''est activé' ((State 'cc-dnd') -eq 'désactivé' -and (State 'cc-awake') -eq 'désactivé')
Click-Tile 'cc-mode-0'; Start-Sleep 3; Shot '81-mode-jeu'; Check 'mode Jeu activé' ((State 'cc-mode-0') -eq 'activé'); Check 'il coupe les notifications' ((State 'cc-dnd') -eq 'activé'); Check 'et garde l''écran allumé' ((State 'cc-awake') -eq 'activé' -and [bool]((powercfg /requests | Out-String) -match 'Docks.exe'))
Click-Tile 'cc-mode-1'; Start-Sleep 3; Check 'passer au mode Travail quitte le mode Jeu' ((State 'cc-mode-0') -eq 'désactivé' -and (State 'cc-mode-1') -eq 'activé' -and (State 'cc-dnd') -eq 'désactivé' -and (State 'cc-awake') -eq 'désactivé')
# L'état affiché, et celui que donne Windows, plusieurs fois de suite
Add-Type @'
using System; using System.Runtime.InteropServices;
public static class Dnd {
  [ComImport, Guid("F53321FA-34F8-4B7F-B9A3-361877CB94CF")] class S { }
  [ComImport, Guid("6BFF4732-81EC-4FFB-AE67-B6C1BC29631F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)] interface I { void Get([MarshalAs(UnmanagedType.LPWStr)] out string id); }
  public static string Lire() { for (int i = 0; ; i++) try { string p; ((I)new S()).Get(out p); return p == null || p.EndsWith("Unrestricted") ? "désactivé" : "activé"; } catch (COMException) { if (i > 5) throw; System.Threading.Thread.Sleep(150); } } }
'@
foreach ($i in 1..5) {
  Click-Tile 'cc-mode-0'; Start-Sleep 2; $enJeu = "$(State 'cc-dnd') / $([Dnd]::Lire())"; Click-Tile 'cc-mode-0'; Start-Sleep 3; $apres = "$(State 'cc-dnd') / $([Dnd]::Lire())"
  "Mode Jeu, passage $i, affiché / Windows : $enJeu, puis $apres"; Check 'le mode Jeu coupe les notifications, affiché et en vrai' ($enJeu -eq 'activé / activé')
  Check 'un deuxième clic remet comme avant' ((State 'cc-mode-0') -eq 'désactivé' -and $apres -eq 'désactivé / désactivé' -and (State 'cc-awake') -eq 'désactivé')
}
$c = Center (Tile 'cc-mode-2'); Click-At $c[0] $c[1] $true; Start-Sleep 1; Shot '82-mode-nuit'; Click-Row 'Écran toujours allumé : Oui'; Start-Sleep 1; Check 'le mode Nuit se règle' ((Conf).Modes[2].Awake -eq $true); Click-Tile 'cc-back'; Start-Sleep 1
Click-Tile 'cc-mode-2'; Start-Sleep 3; Check 'et le nouveau réglage s''applique' ((State 'cc-awake') -eq 'activé'); Click-Tile 'cc-mode-2'; Start-Sleep 2; Check 'puis se retire' ((State 'cc-awake') -eq 'désactivé')
Outside; Ouvrir 'modes'; Shot 'S83-modes'; Click-Tile 'set-mode-1'; Start-Sleep 1; Shot 'S84-mode-travail'; Click-Row 'Ne pas déranger : Oui'; Start-Sleep 1; Check 'le mode Travail se règle' ((Conf).Modes[1].Dnd -eq $true); Click-Row 'Ne pas déranger : Non'; Start-Sleep 1; Fermer; Check 'la fenêtre se ferme' (@(Win 'prefs').Count -eq 0)

# Luminosité : baissée pendant un mode, elle remonte quand on le quitte
Click-Tile 'settings'; Start-Sleep 3; function Lum { [int](Get-Content $env:DOCKS_ECRAN -Raw) }; function Mode-Clic($n, $quoi, $voulu) { Click-Tile "cc-mode-$n"; $t0 = Get-Date; while ((Lum) -ne $voulu -and ((Get-Date) - $t0).TotalSeconds -lt 8) { Start-Sleep -Milliseconds 200 }; Start-Sleep 1; "Luminosité : $(Lum)"; Check $quoi ((Lum) -eq $voulu) }
Mode-Clic 0 'le mode Jeu ne touche pas à la luminosité' 80
Click-Tile 'cc-screen'; Start-Sleep 2; $cur = @(foreach ($w in $A::RootElement.FindAll($T::Children, $c1)) { $w.FindFirst($T::Descendants, (New-Object Windows.Automation.PropertyCondition $A::NameProperty, "Luminosité Écran d'essai")) }) -ne $null; $cur[0].GetCurrentPattern([Windows.Automation.RangeValuePattern]::Pattern).SetValue(25); $t0 = Get-Date; while ((Lum) -ne 25 -and ((Get-Date) - $t0).TotalSeconds -lt 8) { Start-Sleep -Milliseconds 200 }; "Baissée en $([int]((Get-Date) - $t0).TotalMilliseconds) ms"; Check 'baissée à la main pendant le jeu' ((Lum) -eq 25); Click-Tile 'cc-back'; Start-Sleep 2; $c = (Tile 'cc-screen').Current.BoundingRectangle; Drag ([int]($c.X + 18)) ([int]($c.Y - 20)) ([int]($c.X + 18)) ([int]($c.Y - 60)) '84-barre-debout'; "Tirée : $(Lum)"; Check 'la barre debout règle aussi' ((Lum) -gt 40 -and (Lum) -lt 90)
Mode-Clic 0 'mode Jeu quitté : la luminosité remonte' 80; Shot '85-luminosite-remontee'
# Un écran que Windows ne sait pas régler : un voile l'assombrit
Add-Type 'using System; using System.Runtime.InteropServices; public static class Vo { [DllImport("user32", CharSet=CharSet.Unicode)] static extern IntPtr FindWindow(string c, string n); [DllImport("user32")] static extern bool GetLayeredWindowAttributes(IntPtr h, out uint k, out byte a, out uint f); [DllImport("user32")] static extern bool IsWindowVisible(IntPtr h); public static int Noir() { var h = FindWindow(null, "Luminosit\u00e9"); if (h == IntPtr.Zero || !IsWindowVisible(h)) return 0; uint k, f; byte a; GetLayeredWindowAttributes(h, out k, out a, out f); return a * 100 / 255; } }'
function Voile-Barre { @(foreach ($w in $A::RootElement.FindAll($T::Children, $c1)) { $w.FindAll($T::Descendants, (New-Object Windows.Automation.PropertyCondition $A::ControlTypeProperty, ([Windows.Automation.ControlType]::Slider))) } ) | ? { $_.Current.Name -like 'Luminosité *' -and $_.Current.Name -notlike '*essai' } }
Click-Tile 'cc-screen'; Start-Sleep 2; $cur = @(Voile-Barre) | ? { $_.Current.Name -like 'Luminosité *' -and $_.Current.Name -notlike '*essai' }; "Curseurs : $(@($cur | % { $_.Current.Name }) -join ', ')"; Check 'un écran non réglable a aussi son curseur' (@($cur).Count -eq 1)
$rv = @($cur)[0].GetCurrentPattern([Windows.Automation.RangeValuePattern]::Pattern); $rv.SetValue(50); Start-Sleep -Milliseconds 300; "Curseur : $($rv.Current.Value)"; Start-Sleep 3; "Curseurs après : $(@(Voile-Barre | % { $_.GetCurrentPattern([Windows.Automation.RangeValuePattern]::Pattern).Current.Value }) -join ', ')"; "Voile : $([Vo]::Noir()) %"; Check 'il assombrit l''écran de moitié' ([Math]::Abs([Vo]::Noir() - 50) -le 1); Check 'le dock reste là' ([bool](Tile 'settings')); Click-Tile 'cc-back'; Start-Sleep 1; Click-Tile 'cc-dark'; Start-Sleep 2; Check 'on clique au travers' ((State 'cc-dark') -eq 'désactivé'); Click-Tile 'cc-dark'; Start-Sleep 1; Click-Tile 'cc-screen'; Start-Sleep 2; $rv = @(Voile-Barre)[0].GetCurrentPattern([Windows.Automation.RangeValuePattern]::Pattern); $rv.SetValue(100); Start-Sleep 2; Check 'à fond, plus de voile' ([Vo]::Noir() -eq 0); Click-Tile 'cc-back'; Start-Sleep 1
# La bulle de la luminosité : Maj avec les touches du volume, puis avec la molette sur Paramètres
$l0 = Lum; Outside; [U]::SetCursorPos(300, 500) | Out-Null; function Maj-Son($k, $n) { [U]::keybd_event(0x10, 0, 0, [IntPtr]::Zero); 1..$n | % { [U]::keybd_event($k, 0, 0, [IntPtr]::Zero); Start-Sleep -Milliseconds 40; [U]::keybd_event($k, 0, 2, [IntPtr]::Zero); Start-Sleep -Milliseconds 40 }; [U]::keybd_event(0x10, 0, 2, [IntPtr]::Zero) }
function Eclat { @(Win 'loud')[0] }; function Vient { $t0 = Get-Date; while (-not (Eclat) -and ((Get-Date) - $t0).TotalSeconds -lt 6) { Start-Sleep -Milliseconds 100 }; "  Bulle après $([int]((Get-Date) - $t0).TotalMilliseconds) ms" | Out-Host; Eclat }; Maj-Son 0xAE 1; Check 'la bulle de la luminosité vient' ([bool](Vient)); Maj-Son 0xAE 7; Start-Sleep -Milliseconds 500; $e = Eclat; "Bulle : $($e.Current.Name), $($e.Current.ItemStatus)"; Shot 'S85A-luminosite-bas'; Check 'Maj + volume moins : huit crans, un soleil' ($e.Current.Name -eq 'Luminosité' -and $e.Current.ItemStatus -eq '60 %'); Start-Sleep -Milliseconds 600; "Voile : $([Vo]::Noir()) %"; Check 'l''écran baisse vraiment' ([Math]::Abs([Vo]::Noir() - 32) -le 1)
Maj-Son 0xAF 2; Start-Sleep -Milliseconds 400; Check 'et remonte' ((Eclat).Current.ItemStatus -eq '70 %'); Shot 'S85B-luminosite-haut'; $r = (Eclat).Current.BoundingRectangle; [U]::SetCursorPos([int]($r.X + $r.Width / 2), [int]($r.Y + 60)) | Out-Null; Start-Sleep -Milliseconds 300; function Crans($n, $ms) { $v = @(); 1..$n | % { [U]::mouse_event(0x800, 0, 0, 120, [IntPtr]::Zero); Start-Sleep -Milliseconds $ms; $v += [int]((Eclat).Current.ItemStatus -replace '\D') }; "Crans : $($v -join ', ')" | Out-Host; ,$v }
$v = Crans 5 250; Check 'la molette sur la bulle la règle' ($v[-1] -ge 78 -and $v[-1] -le 80); Check 'chaque cran compte, une fois dessus' ($v[-1] - $v[0] -eq 8); $c = 80 - $v[-1]; if ($c) { [void](Crans 1 250) }; [U]::SetCursorPos(300, 500) | Out-Null; Start-Sleep 3; Check 'puis elle s''en va' (-not (Eclat))
$c = Center (Tile 'settings'); [U]::keybd_event(0x10, 0, 0, [IntPtr]::Zero); Presse $c[0] $c[1] 'cran-'; [U]::keybd_event(0x10, 0, 2, [IntPtr]::Zero); Check 'Maj + molette sur Paramètres' ((Vient).Current.ItemStatus -eq '75 %'); [U]::SetCursorPos(300, 500) | Out-Null; Maj-Son 0xAF 6; Start-Sleep 3; "Voile : $([Vo]::Noir()) %"; Check 'à fond, plus de voile non plus' ([Vo]::Noir() -eq 0); Check 'l''autre écran n''a pas bougé' ((Lum) -eq $l0); Click-Tile 'settings'; Start-Sleep 3
Mode-Clic 2 'le mode Nuit la baisse' 20; Mode-Clic 0 'passer de Nuit à Jeu la remonte' 80; Mode-Clic 2 'et de Jeu à Nuit la rebaisse' 20; Mode-Clic 2 'mode Nuit quitté : elle remonte' 80
Click-Tile 'cc-mode-2'; Click-Tile 'cc-mode-2'; Start-Sleep 4; Check 'deux clics rapides : elle remonte aussi' ((Lum) -eq 80 -and (State 'cc-mode-2') -eq 'désactivé'); Outside
# Le mode Nuit vient tout seul à son heure, et s'en va à l'autre
function Attendre-Lum($quoi, $voulu) { $t0 = Get-Date; while ((Lum) -ne $voulu -and ((Get-Date) - $t0).TotalSeconds -lt 15) { Start-Sleep -Milliseconds 200 }; "  $([math]::Round(((Get-Date) - $t0).TotalSeconds, 1)) s"; Start-Sleep 1; Check $quoi ((Lum) -eq $voulu) }
function Curseur($n) { $q1 = New-Object Windows.Automation.AndCondition (New-Object Windows.Automation.PropertyCondition $A::NameProperty, $n), (New-Object Windows.Automation.PropertyCondition $A::ControlTypeProperty, ([Windows.Automation.ControlType]::Slider)); foreach ($w in $A::RootElement.FindAll($T::Children, $c1)) { $e = $w.FindFirst($T::Descendants, $q1); if ($e) { return $e } }; throw "pas de curseur $n" }
function Heures($de, $a_) { $q = [math]::Floor((Get-Date).TimeOfDay.TotalMinutes / 15); foreach ($x in @(('À partir de', $de), ('Jusqu''à', $a_))) { (Curseur $x[0]).GetCurrentPattern([Windows.Automation.RangeValuePattern]::Pattern).SetValue(($q + $x[1] + 96) % 96) } }
Ouvrir 'modes'; Click-Tile 'set-mode-2'; Start-Sleep 1; Click-Row 'Mode sombre : Non'; Click-Reglage 'S''active tout seul'; Heures 8 40; Start-Sleep 5; Shot 'S85-tous-les-jours'; Check 'avant l''heure, rien' ((Lum) -eq 80 -and (Conf).Modes[2].From -ne $null); Heures -1 2; Attendre-Lum 'à l''heure, le mode Nuit vient' 20; Shot 'S85-nuit-venue'; Fermer
Click-Tile 'settings'; $t0 = Get-Date; while ((State 'cc-mode-2') -ne 'activé' -and ((Get-Date) - $t0).TotalSeconds -lt 8) { Start-Sleep -Milliseconds 100 }; "  Panneau prêt après $([int]((Get-Date) - $t0).TotalMilliseconds) ms"; Start-Sleep 1; Check 'il est allumé' ((State 'cc-mode-2') -eq 'activé'); Check 'et passe en clair' ((State 'cc-dark') -eq 'désactivé'); Mode-Clic 2 'quitté à la main : la luminosité remonte' 80; Check 'et le sombre revient' ((State 'cc-dark') -eq 'activé'); Start-Sleep 5; Check 'il ne revient pas de lui-même' ((Lum) -eq 80 -and (State 'cc-mode-2') -eq 'désactivé'); Outside
# (jamais l'heure de début où il vient d'être quitté à la main : là, il ne doit pas revenir)
Ouvrir 'modes'; Click-Tile 'set-mode-2'; Start-Sleep 1; Heures -3 2; Attendre-Lum 'une autre heure : il revient' 20; Heures -5 -3; Attendre-Lum 'l''heure passée : il s''en va' 80; Heures -3 2; Attendre-Lum 'le revoilà' 20; Fermer
Check 'ce qu''il y avait avant est gardé' (Test-Path "$env:APPDATA\Docks\mode.json"); Stop-Process -Id $p.Id -Force; Start-Sleep 1; $p = Start-Process $Exe -PassThru; Start-Sleep 14; $c1 = New-Object Windows.Automation.PropertyCondition $A::ProcessIdProperty, $p.Id
Click-Tile 'settings'; Start-Sleep 2; Check 'PC éteint pendant la nuit : il est encore là' ((State 'cc-mode-2') -eq 'activé' -and (Lum) -eq 20); Mode-Clic 2 'et la vraie luminosité n''est pas oubliée' 80; $t0 = Get-Date; while ((Test-Path "$env:APPDATA\Docks\mode.json") -and ((Get-Date) - $t0).TotalSeconds -lt 150) { if ($vu -ne ($x = Get-Content "$env:APPDATA\Docks\mode.json" -Raw -ErrorAction SilentlyContinue)) { $vu = $x; "  Reste à remettre : $x" }; Start-Sleep -Milliseconds 200 }; "  Tout remis après $([int]((Get-Date) - $t0).TotalSeconds) s" <# Ne pas déranger attend le service de Windows #>; Check 'plus rien à remettre' (-not (Test-Path "$env:APPDATA\Docks\mode.json")); Outside
Ouvrir 'modes'; Click-Tile 'set-mode-2'; Start-Sleep 1; Click-Reglage 'S''active tout seul'; Click-Row 'Mode sombre : Ne pas changer'; Start-Sleep 3; Fermer; Check 'éteint : plus d''heure' ((Conf).Modes[2].From -eq $null -and (Lum) -eq 80)
# Le mode Jeu vient tout seul avec un jeu, et s'en va avec lui
function Clair { (Get-ItemProperty 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize').AppsUseLightTheme -eq 1 }
function Attendre-Clair($quoi, $voulu) { $t0 = Get-Date; while ((Clair) -ne $voulu -and ((Get-Date) - $t0).TotalSeconds -lt 15) { Start-Sleep -Milliseconds 200 }; "  $([math]::Round(((Get-Date) - $t0).TotalSeconds, 1)) s"; Check $quoi ((Clair) -eq $voulu) }
function Partie-De($exe) { $g = Start-Process $exe -PassThru -WindowStyle Hidden -ArgumentList '-NoProfile', '-Command', 'Add-Type -AssemblyName System.Windows.Forms; $f = New-Object Windows.Forms.Form; $f.FormBorderStyle = 0; $f.StartPosition = 0; $f.Bounds = [Windows.Forms.Screen]::PrimaryScreen.Bounds; $f.BackColor = [Drawing.Color]::DarkGreen; [void]$f.ShowDialog()'; $t0 = Get-Date; do { Start-Sleep -Milliseconds 200; $g.Refresh() } until ($g.MainWindowHandle -ne 0 -or ((Get-Date) - $t0).TotalSeconds -gt 20); Click-At 700 500; $g }
Ouvrir 'modes'; Click-Tile 'set-mode-0'; Start-Sleep 1; Click-Row 'Mode sombre : Non'; Start-Sleep 1; Shot 'S86-jeu-automatique'; Fermer; Check 'sans jeu, rien ne change' (-not (Clair))
$g = Partie-De powershell; Attendre-Clair 'un jeu s''ouvre : le mode Jeu vient' $true
Keys 0x5B 0x44; Start-Sleep 5; Click-Tile 'settings'; Start-Sleep 2; Check 'jeu réduit : le mode reste' ((State 'cc-mode-0') -eq 'activé'); Outside; Stop-Process -Id $g.Id -Force; Attendre-Clair 'jeu fermé : il s''en va' $false
$g = Partie-De powershell; Attendre-Clair 'une autre partie : il revient' $true; Keys 0x5B 0x44; Start-Sleep 2; Click-Tile 'settings'; Start-Sleep 2; Click-Tile 'cc-mode-0'; Attendre-Clair 'quitté à la main' $false; Start-Sleep 5; Check 'il ne revient pas pendant cette partie' (-not (Clair) -and (State 'cc-mode-0') -eq 'désactivé'); Outside; Stop-Process -Id $g.Id -Force; Start-Sleep 3
Copy-Item "$env:WINDIR\System32\WindowsPowerShell\v1.0\powershell.exe" "$env:TEMP\vlc.exe"
$g = Partie-De "$env:TEMP\vlc.exe"; Start-Sleep 7; Check 'une vidéo en plein écran n''est pas un jeu' (-not (Clair)); Stop-Process -Id $g.Id -Force; Start-Sleep 2
Ouvrir 'modes'; Click-Tile 'set-mode-0'; Start-Sleep 1; Click-Reglage 'S''active dès qu''un jeu est ouvert'; Fermer; $g = Partie-De powershell; Start-Sleep 7; Check 'coupé : il ne vient plus' (-not (Clair)); Stop-Process -Id $g.Id -Force; Start-Sleep 2
Ouvrir 'modes'; Click-Tile 'set-mode-0'; Start-Sleep 1; Click-Reglage 'S''active dès qu''un jeu est ouvert'; Click-Row 'Mode sombre : Ne pas changer'; Fermer

# 12 bis. Mémoire : une application à fenêtre et une cachée, 400 Mo chacune
$g = "$env:TEMP\gourmand"; New-Item -ItemType Directory -Force $g | Out-Null
@'
using System; using System.Windows.Forms;
static class P { [STAThread] static void Main() { var a = new byte[400 << 20]; for (int i = 0; i < a.Length; i += 1024) a[i] = (byte)(i * 7); if (Application.ExecutablePath.Contains("Gourmand")) Application.Run(new Form { Text = "Gourmand", Left = 100, Top = 100 }); else Application.Run(); GC.KeepAlive(a); } }
'@ | Set-Content "$g\p.cs"
foreach ($n in 'Gourmand', 'Cachette') { & "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe" /nologo /target:winexe "/out:$g\$n.exe" /r:System.Windows.Forms.dll "$g\p.cs"; Start-Process "$g\$n.exe" }
Start-Sleep 5
function By-Name($n) { foreach ($w in $A::RootElement.FindAll($T::Children, $c1)) { $e = $w.FindFirst($T::Descendants, (New-Object Windows.Automation.PropertyCondition $A::NameProperty, $n)); if ($e) { return $e } } }
function Prive($n) { $c = Get-CimInstance Win32_PerfRawData_PerfProc_Process -Filter "Name='$n'"; [int]($c.WorkingSetPrivate / 1MB) }
Click-Tile 'tools'; Start-Sleep 1; Click-Tile 'tool-memory'; Start-Sleep 4; [U]::SetCursorPos(300, 500) | Out-Null; Start-Sleep 1; Shot '8A-memoire'; "Mémoire : $((Tile 'mem-used').Current.Name)"
Check 'les deux grosses applications sont listées' ((By-Name 'Fermer Gourmand') -and (By-Name 'Fermer Cachette')); Check 'rien de Windows sans fenêtre' (-not (By-Name 'Fermer Explorateur Windows') -and -not (By-Name 'Fermer Windows Explorer'))
$m0 = Prive 'Cachette'; Click-Tile 'mem-free'; Start-Sleep 5; $m1 = Prive 'Cachette'; Shot '8B-liberee'; "Cachette : $m0 Mo, puis $m1 Mo ; annoncé : $((Tile 'mem-said').Current.Name)"
Check 'elle prenait bien 400 Mo' ($m0 -ge 380); Check 'elle en rend' ($m1 -lt $m0 / 2); Check 'le gain est annoncé' ((Tile 'mem-said').Current.Name -like '* libérés'); Check 'rien n''est fermé' (@(Get-Process Gourmand, Cachette -ErrorAction SilentlyContinue).Count -eq 2)
$c = Center (By-Name 'Fermer Gourmand'); Click-At $c[0] $c[1]; Start-Sleep 5; Check 'la croix ferme l''application' (-not (Get-Process Gourmand -ErrorAction SilentlyContinue)); Check 'et sa ligne s''en va' (-not (By-Name 'Fermer Gourmand'))
# La ligne partie, le panneau rétrécit : on vise une fois qu'il ne bouge plus.
$c = Center (By-Name 'Fermer Cachette'); for ($i = 0; $i -lt 15; $i++) { Start-Sleep -Milliseconds 400; $d = Center (By-Name 'Fermer Cachette'); if ("$c" -eq "$d") { break }; "  la croix a bougé : $c puis $d"; $c = $d }; Click-At $c[0] $c[1]; Start-Sleep 1; Shot '8C-forcer'; for ($i = 0; $i -lt 10 -and -not (By-Name 'Forcer Cachette'); $i++) { Start-Sleep -Milliseconds 300 }; "« Forcer » lu après $i essais"; Check 'sans fenêtre, il faut confirmer' ([bool](By-Name 'Forcer Cachette')); Check 'et elle tourne encore' ([bool](Get-Process Cachette -ErrorAction SilentlyContinue))
$c = Center (By-Name 'Forcer Cachette'); Click-At $c[0] $c[1]; Start-Sleep 4; Check 'puis elle s''arrête' (-not (Get-Process Cachette -ErrorAction SilentlyContinue)); Shot '8D-apres'; Outside

# 13. Étagère
$dl = "$env:USERPROFILE\Downloads"; New-Item -ItemType Directory -Force $dl | Out-Null; $bur = [Environment]::GetFolderPath('Desktop'); 'Un', 'Deux', 'Trois' | % { Set-Content "$dl\$_.txt" $_ }
function File-In($name) { foreach ($w in $A::RootElement.FindAll($T::Children, $c1)) { $e = $w.FindFirst($T::Descendants, (New-Object Windows.Automation.PropertyCondition $A::NameProperty, $name)); if ($e) { return $e } } }
Outil 'tray'; Start-Sleep 1; Shot '85-etagere-vide'; Outside
# Une image glissée depuis une autre application : à gauche un vrai fichier, à droite une image sans fichier, comme dans un navigateur
@'
using System; using System.Drawing; using System.IO; using System.Text; using System.Windows.Forms;
static class P {
  [STAThread] static void Main(string[] a) {
    var f = new Form { Text = "Source", StartPosition = FormStartPosition.Manual, Left = 300, Top = 200, Width = 400, Height = 300 };
    f.MouseDown += (s, e) => { var d = new DataObject(); if (e.X < 190) d.SetData(DataFormats.FileDrop, new[] { a[0] }); else {
      var h = new byte[4 + 592]; h[0] = 1; Encoding.Unicode.GetBytes("..\\du:web.png").CopyTo(h, 4 + 72); d.SetData("FileGroupDescriptorW", new MemoryStream(h)); d.SetData("FileContents", new MemoryStream(File.ReadAllBytes(a[0]))); }
      f.DoDragDrop(d, DragDropEffects.Copy | DragDropEffects.Link); };
    Application.Run(f); } }
'@ | Set-Content "$g\s.cs"
& "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe" /nologo /target:winexe "/out:$g\Source.exe" /r:System.Windows.Forms.dll /r:System.Drawing.dll "$g\s.cs"
$img = New-Object Drawing.Bitmap 320, 200; $q = [Drawing.Graphics]::FromImage($img); $q.Clear([Drawing.Color]::Coral); $img.Save("$g\photo.png"); $src = Start-Process "$g\Source.exe" "`"$g\photo.png`"" -PassThru; Start-Sleep 3
Outil 'tray'; Start-Sleep 1; $c = Center (Tile 'cc-back'); Glide 380 380 ([int]$c[0]) ([int]$c[1] + 45) '8E-vers-etagere'; Start-Sleep 2; if (@((Conf).Tray | ? { $_ }).Count -eq 0) { 'Image pas arrivée : second essai'; Shot 'echec-etagere'; if (-not (Tile 'cc-back')) { Outil 'tray'; Start-Sleep 1; $c = Center (Tile 'cc-back') }; Glide 380 380 ([int]$c[0]) ([int]$c[1] + 45); Start-Sleep 2 }; Shot '8F-posee'
Check 'image posée directement dans la fenêtre de l''étagère' (@((Conf).Tray).Count -eq 1); Check 'qui reste ouverte et la montre' ([bool](Tile 'cc-back') -and [bool](By-Name 'photo.png')); Outside; Start-Sleep 1; Check 'un clic ailleurs la ferme' (-not (Tile 'cc-back'))
Click-Tile 'tools'; Start-Sleep 1; Check 'la fenêtre se ferme aussi si on clique sans rien apporter' ([bool](Tile 'tool-pick')); Click-At 380 480; Start-Sleep 1; Check 'fermée' (-not (Tile 'tool-pick'))
# Dock masqué : il doit rester sorti tant qu'on glisse au-dessus, d'une case à l'autre
$haut = Center (Tile 'apps'); $but = Center (Tile 'tools'); Ouvrir 'dock'; Click-Named 'Masquer automatiquement'; Fermer; [U]::SetCursorPos(300, 1000) | Out-Null; Start-Sleep 2
$cle = Tile 'tools'; $x0 = $cle.Current.BoundingRectangle.X; Check 'le dock est caché' ($x0 -ge 1920)
[U]::SetCursorPos(600, 380) | Out-Null; Start-Sleep -Milliseconds 300; [U]::mouse_event(2, 0, 0, 0, [IntPtr]::Zero); Start-Sleep -Milliseconds 100; 1..10 | % { [U]::SetCursorPos(600 + 131 * $_, 380) | Out-Null; Start-Sleep -Milliseconds 30 }; [U]::SetCursorPos(1919, 380) | Out-Null; Start-Sleep -Milliseconds 300; [U]::SetCursorPos(1918, 382) | Out-Null; Start-Sleep 1
$max = 0; 0..60 | % { [U]::SetCursorPos([int]$but[0], [int]($haut[1] + ($but[1] - $haut[1]) * $_ / 60)) | Out-Null; Start-Sleep -Milliseconds 50; $x = $cle.Current.BoundingRectangle.X; if ($x -gt $max) { $max = $x } }
Start-Sleep -Milliseconds 600; $x = $cle.Current.BoundingRectangle.X; if ($x -gt $max) { $max = $x }; Shot '8G-masque-glisser'; [U]::mouse_event(4, 0, 0, 0, [IntPtr]::Zero); Start-Sleep 1; "Case Outils : cachée à $x0, au plus à droite $max pendant le glisser"
Check 'le dock ne se referme pas pendant qu''on glisse' ($max -lt 1890); $l = @((Conf).Tray); "Étagère : $($l -join ' | ')"; Check 'image sans fichier posée aussi' ($l.Count -eq 2 -and $l[1] -like "$env:APPDATA\Docks\etagere\*.png"); Check 'elle est entière' ((Get-FileHash $l[1]).Hash -eq (Get-FileHash "$g\photo.png").Hash)
[U]::SetCursorPos(300, 1000) | Out-Null; Start-Sleep 4; Check 'puis le dock se range' ($cle.Current.BoundingRectangle.X -ge 1920)
$c = Center (Tile 'settings'); [U]::SetCursorPos(1919, [int]$c[1]) | Out-Null; Start-Sleep 1; "Bord touché : la case est à $($cle.Current.BoundingRectangle.X)"; Check 'et ressort quand la souris touche le bord' ($cle.Current.BoundingRectangle.X -lt 1890); Shot '8I-ressorti'; Click-At 1885 ([int]$c[1]); Start-Sleep 1; Click-Tile 'cc-settings'; Start-Sleep 1; Click-Tile 'set-dock'; Start-Sleep 1; Click-Named 'Masquer automatiquement'; Fermer; Start-Sleep 1
Outil 'tray'; Start-Sleep 2; Shot '8H-deux-images'; Click-Row 'Vider l''étagère'; Start-Sleep 1; Outside; Check 'étagère vidée' (@((Conf).Tray | ? { $_ }).Count -eq 0)
# Tenu sur une appli ouverte, ce qu'on glisse fait passer sa fenêtre devant, et on l'y dépose sans relâcher
Add-Type 'using System; using System.Runtime.InteropServices; public static class W2 { [DllImport("user32")] public static extern bool MoveWindow(IntPtr h, int x, int y, int w, int t, bool r); }'
$bn = Start-Process notepad -PassThru; Start-Sleep 4; $bn.Refresh(); $hn = $bn.MainWindowHandle; [void][W2]::MoveWindow($hn, 900, 200, 700, 500, $true); $src.Refresh(); $hs = $src.MainWindowHandle
$caseN = { foreach ($w in $A::RootElement.FindAll($T::Children, $c1)) { foreach ($e in $w.FindAll($T::Descendants, [Windows.Automation.Condition]::TrueCondition)) { if ($e.Current.AutomationId -like 'run:*notepad*') { return $e } } } }
foreach ($de in @(380, 'un fichier'), @(600, 'une image sans fichier')) {
  Mettre-Devant $hs; Check "$($de[1]) : la source est devant" ([Ex]::GetForegroundWindow() -eq $hs); $q = & $caseN; "Case du Bloc-notes : $($q.Current.AutomationId)"; $c = Center $q; $av = @((Conf).Favorites).Count
  [U]::SetCursorPos($de[0], 380) | Out-Null; Start-Sleep -Milliseconds 300; [U]::mouse_event(2, 0, 0, 0, [IntPtr]::Zero); Start-Sleep -Milliseconds 100
  1..20 | % { [U]::SetCursorPos([int]($de[0] + ($c[0] - $de[0]) * $_ / 20), [int](380 + ($c[1] - 380) * $_ / 20)) | Out-Null; Start-Sleep -Milliseconds 25 }
  Start-Sleep -Milliseconds 200; $tot = [Ex]::GetForegroundWindow() -eq $hn; Start-Sleep 1; Shot "8J-tenir-$($de[0])"; Check "$($de[1]) : pas tout de suite" (-not $tot); Check "$($de[1]) : tenu dessus, la fenêtre passe devant" ([Ex]::GetForegroundWindow() -eq $hn)
  1..20 | % { [U]::SetCursorPos([int]($c[0] + (1200 - $c[0]) * $_ / 20), [int]($c[1] + (450 - $c[1]) * $_ / 20)) | Out-Null; Start-Sleep -Milliseconds 25 }; [U]::mouse_event(4, 0, 0, 0, [IntPtr]::Zero); Start-Sleep 2
  $bn.Refresh(); if ($de[0] -eq 380) { "Bloc-notes : $($bn.MainWindowTitle)"; Check 'le fichier est déposé dans la fenêtre' ($bn.MainWindowTitle -like 'photo.png*') }; Check "$($de[1]) : rien n'est ajouté au dock" (@((Conf).Favorites).Count -eq $av)
}
Stop-Process $bn -ErrorAction SilentlyContinue; Start-Sleep 2
# Détachée du dock : une fenêtre à part, qui reste ouverte, se déplace et revient après un redémarrage
function Loose-At { (@(Win 'loose-tray')[0]).Current.BoundingRectangle }
Outil 'tray'; Start-Sleep 1; Click-Tile 'tray-off'; Start-Sleep 1; Shot 'S8A-detachee'; Check 'l''étagère se détache' (@(Win 'loose-tray').Count -eq 1 -and -not (Tile 'cc-back')); Outside; Check 'elle reste ouverte quand on clique ailleurs' (@(Win 'loose-tray').Count -eq 1)
$c = Center (@(Win 'loose-tray')[0]); Glide 380 380 ([int]$c[0]) ([int]$c[1]); Start-Sleep 2; $c = Center (@(Win 'loose-tray')[0]); Glide 600 380 ([int]$c[0]) ([int]$c[1]); Start-Sleep 2; Shot 'S8B-remplie'; Check 'fichier et image posés dedans' (@((Conf).Tray).Count -eq 2 -and [bool](By-Name 'photo.png'))
$c = Center (Tile 'loose-head'); $o = Loose-At; Glide ([int]$c[0]) ([int]$c[1]) 900 300; Start-Sleep 2; $r = Loose-At; "Étagère : $o, puis $r ; prise en $c"; Check 'on la déplace par son titre' ([math]::Abs($r.X - $o.X - 900 + $c[0]) -lt 40 -and [math]::Abs($r.Y - $o.Y - 300 + $c[1]) -lt 40)
Remove-Item "$bur\photo.png" -ErrorAction SilentlyContinue # laissé là si le premier glisser a manqué l'étagère
$c = Center (By-Name 'photo.png'); Glide ([int]$c[0]) ([int]$c[1]) 700 960; Start-Sleep 3; Check 'un fichier en ressort' ((Test-Path "$bur\photo.png") -and @((Conf).Tray).Count -eq 1); Shot 'S8C-ressortie'
Stop-Process $p; Start-Sleep 1; $p = Start-Process $Exe -PassThru; Start-Sleep 7; $c1 = New-Object Windows.Automation.PropertyCondition $A::ProcessIdProperty, $p.Id; Check 'gardée à sa place après un redémarrage' (@(Win 'loose-tray').Count -eq 1 -and (Loose-At).X -eq $r.X -and (Loose-At).Y -eq $r.Y)
Click-Tile 'loose-close'; Start-Sleep 1; Check 'la croix la ferme' (@(Win 'loose-tray').Count -eq 0 -and @((Conf).Tray).Count -eq 1); Outil 'tray'; Start-Sleep 1; Check 'Outils la rouvre' (@(Win 'loose-tray').Count -eq 1)
Click-Tile 'loose-dock'; Start-Sleep 1; Check 'remise dans le dock' (@(Win 'loose-tray').Count -eq 0); Outil 'tray'; Start-Sleep 1; Check 'elle s''ouvre de nouveau dans le dock' ([bool](Tile 'cc-back'))
foreach ($but in @(1000, 500), @(700, 300), @(1200, 600)) {
  if (@(Win 'loose-tray').Count) { Click-Tile 'loose-dock'; Start-Sleep 1; Outil 'tray'; Start-Sleep 1 }
  $c = Center (Tile 'tray-off'); Glide ([int]$c[0] - 200) ([int]$c[1]) $but[0] $but[1]; Start-Sleep 1; $r = Loose-At; "Étagère tirée vers $but : $r"; Shot 'S8D-tiree'; Check 'on peut aussi la tirer hors du dock' ([math]::Abs($r.X - $but[0] + 60) -lt 12 -and [math]::Abs($r.Y - $but[1] + 24) -lt 12)
}
Click-Row 'Vider l''étagère'; Start-Sleep 1; Click-Tile 'loose-dock'; Start-Sleep 1; Check 'rangée et vide' (@(Win 'loose-tray').Count -eq 0 -and @((Conf).Tray | ? { $_ }).Count -eq 0); Stop-Process $src

foreach ($n in 'Un.txt', 'Deux.txt', 'Trois.txt') { [U]::SetCursorPos(300, 1000) | Out-Null; Start-Sleep 1; $z = Center (Tile 'tools'); Click-Tile 'downloads'; Start-Sleep 2; $c = Center (File-In $n); Glide ([int]$c[0]) ([int]$c[1]) ([int]$z[0]) ([int]$z[1]); Start-Sleep 1; Outside }
Check 'trois fichiers posés sur l''étagère' (@((Conf).Tray).Count -eq 3); Check 'ils n''ont pas bougé' ((Test-Path "$dl\Un.txt") -and (Test-Path "$dl\Deux.txt") -and (Test-Path "$dl\Trois.txt"))
Click-Tile 'tools'; Start-Sleep 1; Shot '85-outils-etagere'; Check 'le nombre de fichiers est affiché' ((Tile 'tool-tray').Current.Name -eq 'Étagère (3)'); Click-Tile 'tool-tray'; Start-Sleep 2; [U]::SetCursorPos(300, 1000) | Out-Null; Start-Sleep 1; Shot '86-etagere'; $x = foreach ($w in $A::RootElement.FindAll($T::Children, $c1)) { foreach ($e in $w.FindAll($T::Descendants, (New-Object Windows.Automation.PropertyCondition $A::NameProperty, "Retirer de l'étagère"))) { $e } }
$c = Center @($x)[0]; Click-At $c[0] $c[1]; Start-Sleep 1; Check 'la croix en retire un' (@((Conf).Tray).Count -eq 2 -and (Test-Path "$dl\Un.txt"))
$c = Center (Tile 'tray-all'); Glide ([int]$c[0]) ([int]$c[1]) 1000 960 '87-glisser-ensemble'; Start-Sleep 3; Check 'les deux arrivent ensemble sur le bureau' ((Test-Path "$bur\Deux.txt") -and (Test-Path "$bur\Trois.txt")); Check 'et l''étagère se vide' (@((Conf).Tray | ? { $_ }).Count -eq 0); Shot '88-etagere-videe'; Outside
}
if ($Partie -in 0, 9, 23) {
# 14. Filmer une zone de l'écran
$vid = [Environment]::GetFolderPath('MyVideos') + '\Enregistrements'
function Movies { @(Get-ChildItem $vid -Recurse -Filter *.mp4 -Exclude '~clip*' -ErrorAction SilentlyContinue | Sort-Object LastWriteTime) }
function Has-Id($id) { [bool]$A::RootElement.FindFirst($T::Children, (New-Object Windows.Automation.AndCondition $c1, (New-Object Windows.Automation.PropertyCondition $A::AutomationIdProperty, $id))) }
function Start-Video { $c = Center (Tile 'settings'); Click-At ([int]$c[0]) ([int]$c[1]) $true; Click-Row "Capture d'écran*"; Start-Sleep 2; Click-Tile 'snip-video'; Start-Sleep 1 }
# Carte son virtuelle : la machine d'essai n'en a pas, et le son enregistré doit être vérifié aussi.
$ch = Start-Process choco -ArgumentList 'install vb-cable -y --no-progress --limit-output' -PassThru -WindowStyle Hidden -RedirectStandardOutput "$env:TEMP\son.txt"; if (-not $ch.WaitForExit(75000)) { 'Installation de la carte son trop longue'; Shot '89-carte-son'; Stop-Process -Id $ch.Id -Force }; 
$vb = 'C:\ProgramData\chocolatey\lib\vb-cable\tools'; $depot = New-Object Security.Cryptography.X509Certificates.X509Store 'TrustedPublisher', 'LocalMachine'; $depot.Open('ReadWrite')
Get-ChildItem $vb -Filter *.cat -ErrorAction SilentlyContinue | % { $q = (Get-AuthenticodeSignature $_.FullName).SignerCertificate; if ($q) { "Pilote : $($_.Name), $($q.Subject.Split(',')[0])"; $depot.Add($q) } }; $depot.Close()
if (Test-Path "$vb\VBCABLE_Setup_x64.exe") { $ch = Start-Process "$vb\VBCABLE_Setup_x64.exe" -ArgumentList '-i', '-h' -PassThru; if (-not $ch.WaitForExit(40000)) { Shot '89-carte-son'; Stop-Process -Id $ch.Id -Force } else { "Installateur : $($ch.ExitCode)" } }
Set-Service Audiosrv -StartupType Automatic; Start-Service Audiosrv -ErrorAction SilentlyContinue; Start-Sleep 5; Get-PnpDevice -Class MEDIA, AudioEndpoint -ErrorAction SilentlyContinue | % { "  $($_.Class) : $($_.FriendlyName), $($_.Status)" }; "  Service audio : $((Get-Service Audiosrv).Status)"
$carte = [bool](Get-CimInstance Win32_SoundDevice | ? { $_.Status -eq 'OK' }); "Carte son d'essai : $carte"; if (-not $carte) { Get-Content "$env:TEMP\son.txt" -Tail 8 }
# Un son pur de 440 Hz, en boucle
$n = 44100 * 2; $wav = New-Object IO.MemoryStream; $o = New-Object IO.BinaryWriter $wav; $o.Write([Text.Encoding]::ASCII.GetBytes('RIFF')); $o.Write([int](36 + $n * 2)); $o.Write([Text.Encoding]::ASCII.GetBytes('WAVEfmt ')); $o.Write([int]16); $o.Write([int16]1); $o.Write([int16]1); $o.Write([int]44100); $o.Write([int]88200); $o.Write([int16]2); $o.Write([int16]16); $o.Write([Text.Encoding]::ASCII.GetBytes('data')); $o.Write([int]($n * 2)); foreach ($i in 0..($n - 1)) { $o.Write([int16](12000 * [math]::Sin(2 * [math]::PI * 440 * $i / 44100))) }; [IO.File]::WriteAllBytes("$env:TEMP\la.wav", $wav.ToArray())
Add-Type -CompilerOptions '/unsafe' @'
using System; using System.Collections.Generic; using System.Runtime.InteropServices;
/// Relit le son d'un MP4 avec Media Foundation : pour chaque dixième de seconde, l'amplitude, et la fréquence de l'ensemble.
public static unsafe class Ecoute {
  [DllImport("mfplat")] static extern int MFStartup(uint v, uint f); [DllImport("mfplat")] static extern int MFCreateMediaType(out IntPtr t);
  [DllImport("mfreadwrite", CharSet = CharSet.Unicode)] static extern int MFCreateSourceReaderFromURL(string u, IntPtr a, out IntPtr r);
  static void* S(IntPtr o, int n) { return (*(void***)o)[n]; } static void C(int hr) { Marshal.ThrowExceptionForHR(hr); }
  public static int Haut; public static List<string> Accrocs; public static string Lire(string path) {
    IntPtr r, t; C(MFStartup(0x20070, 0)); C(MFCreateSourceReaderFromURL(path, IntPtr.Zero, out r)); C(MFCreateMediaType(out t)); Guid a = new Guid("48eba18e-f8c9-4687-bf11-0a74c9f96a8f"), b = new Guid("73647561-0000-0010-8000-00AA00389B71"), c = new Guid("f7e34c9a-42e8-4714-b74b-cb29d72c35e5"), d = new Guid("00000001-0000-0010-8000-00AA00389B71");
    C(((delegate* unmanaged[Stdcall]<IntPtr, Guid*, Guid*, int>)S(t, 24))(t, &a, &b)); C(((delegate* unmanaged[Stdcall]<IntPtr, Guid*, Guid*, int>)S(t, 24))(t, &c, &d)); C(((delegate* unmanaged[Stdcall]<IntPtr, uint, IntPtr, IntPtr, int>)S(r, 7))(r, 0xFFFFFFFD, IntPtr.Zero, t));
    var all = new List<short>();
    while (true) { uint i, f; long at; IntPtr s, m; C(((delegate* unmanaged[Stdcall]<IntPtr, uint, uint, uint*, uint*, long*, IntPtr*, int>)S(r, 9))(r, 0xFFFFFFFD, 0, &i, &f, &at, &s)); if (s != IntPtr.Zero) { C(((delegate* unmanaged[Stdcall]<IntPtr, IntPtr*, int>)S(s, 41))(s, &m)); byte* p; uint n; C(((delegate* unmanaged[Stdcall]<IntPtr, byte**, uint*, uint*, int>)S(m, 3))(m, &p, null, &n)); for (int k = 0; k + 3 < n; k += 4) all.Add(*(short*)(p + k)); Marshal.Release(m); Marshal.Release(s); } if ((f & 2) != 0) break; }
    Marshal.Release(t); Marshal.Release(r); // sans quoi la vidéo reste ouverte, et ne peut plus aller à la corbeille
    Haut = 0; for (int k = all.Count / 4; k < all.Count * 3 / 4; k++) Haut = Math.Max(Haut, Math.Abs((int)all[k]));
    int fort = 0, tranches = all.Count / 4800, passages = 0; for (int k = 0; k < tranches; k++) { int max = 0; for (int j = 0; j < 4800; j++) max = Math.Max(max, Math.Abs((int)all[k * 4800 + j])); if (max > 2000) fort++; } for (int k = 1; k < all.Count; k++) if (all[k - 1] < 0 && all[k] >= 0) passages++;
    // Un son pur obéit à une règle exacte d'un échantillon à l'autre : là où elle est rompue, il y a un accroc.
    double w = 2 * Math.Cos(2 * Math.PI * 440 / 48000); int dernier = -9999, zeros = 0; Accrocs = new List<string>(); for (int k = 1; k + 1 < all.Count; k++) { if (Math.Abs(all[k + 1] + all[k - 1] - w * all[k]) > 1500) { if (k - dernier > 480) { zeros = 0; for (int j = k; j < Math.Min(all.Count, k + 4800); j++) if (Math.Abs((int)all[j]) < 40) zeros++; Accrocs.Add(string.Format("{0:0.000}s sur {2:0.000}s ({1} muets)", k / 48000.0, zeros, all.Count / 48000.0)); } dernier = k; } }
    return string.Format("{0} {1} {2}", all.Count / 48000, tranches == 0 ? 0 : fort * 100 / tranches, all.Count == 0 ? 0 : (long)passages * 48000 / all.Count);
  }
}
'@
}
if ($Partie -in 0, 9) {
# Une fenêtre qui change de couleur chaque seconde (rouge, vert, bleu) et joue ce son : on saura ce que la vidéo contient.
$film = Start-Process powershell -PassThru -WindowStyle Hidden -ArgumentList '-NoProfile', '-Command', 'Add-Type -AssemblyName System.Windows.Forms, System.Drawing; $f = New-Object Windows.Forms.Form; $f.FormBorderStyle = 0; $f.StartPosition = 0; $f.SetBounds(300, 200, 640, 360); $f.TopMost = $true; $script:i = 0; $k = [Drawing.Color]::Red, [Drawing.Color]::Lime, [Drawing.Color]::Blue; $f.BackColor = $k[0]; $t = New-Object Windows.Forms.Timer; $t.Interval = 1000; $t.add_Tick({ $script:i++; $f.BackColor = $k[$script:i % 3] }); $t.Start(); $s = New-Object Media.SoundPlayer ($env:TEMP + ''\la.wav''); try { $s.PlayLooping() } catch { }; [Windows.Forms.Application]::Run($f)'
Start-Sleep 5; Start-Video; Shot '90-video-choix'; Glide 320 220 920 540; Start-Sleep 2; [U]::SetCursorPos(1000, 800) | Out-Null; Check 'la vidéo démarre' (Has-Id 'record'); $t0 = Get-Date; while ((Tile 'record-time').Current.Name -eq '0:00' -and ((Get-Date) - $t0).TotalSeconds -lt 15) { Start-Sleep -Milliseconds 100 }; "Première image $([math]::Round(((Get-Date) - $t0).TotalSeconds, 1)) s plus tard"; Shot '91-video-en-cours'; Start-Sleep 7
$cpu = (Get-Process -Id $p.Id).CPU; Start-Sleep 3; "Processeur pendant la vidéo : $([math]::Round(((Get-Process -Id $p.Id).CPU - $cpu) / 3 * 100)) % d'un cœur"
$dit = [int](((Tile 'record-time').Current.Name -split ':')[1]); Click-Tile 'record-stop'; Start-Sleep 4; [U]::SetCursorPos(300, 1000) | Out-Null; Start-Sleep 1; Shot '92-video-rangee'; $m = Movies; Check 'elle est enregistrée' ($m.Count -eq 1); Check 'la barre a disparu' (-not (Has-Id 'record')); Check 'elle est rangée en bas à droite' (Has-Id 'capture')
if ($m.Count) {
  "Vidéo : $($m[-1].Name), $([math]::Round($m[-1].Length / 1kb)) Ko"
  # Relue avec un outil indépendant (Media Foundation par WPF) : taille, durée, couleurs à deux instants.
  $lu = powershell -NoProfile -STA -Command "Add-Type -AssemblyName PresentationCore, WindowsBase; `$p = New-Object Windows.Media.MediaPlayer; `$p.ScrubbingEnabled = `$true; `$p.IsMuted = `$true; `$p.add_MediaFailed({ 'ERREUR ' + `$args[1].ErrorException.Message }); function W(`$s) { `$f = New-Object Windows.Threading.DispatcherFrame; `$t = New-Object Windows.Threading.DispatcherTimer; `$t.Interval = [TimeSpan]::FromSeconds(`$s); `$t.add_Tick({ `$t.Stop(); `$f.Continue = `$false }); `$t.Start(); [Windows.Threading.Dispatcher]::PushFrame(`$f) }; `$p.Open([Uri]'$($m[-1].FullName)'); W 3; for (`$i = 0; `$i -lt 20 -and -not `$p.NaturalDuration.HasTimeSpan; `$i++) { W 1 }; `$p.Pause(); 'TAILLE ' + `$p.NaturalVideoWidth + 'x' + `$p.NaturalVideoHeight; 'DUREE ' + [int]`$p.NaturalDuration.TimeSpan.TotalSeconds; 'SON ' + `$p.HasAudio; foreach (`$s in 1.0, 2.0, 3.0, 4.0) { `$p.Position = [TimeSpan]::FromSeconds(`$s); W 1; `$v = New-Object Windows.Media.DrawingVisual; `$d = `$v.RenderOpen(); `$d.DrawVideo(`$p, (New-Object Windows.Rect 0, 0, 60, 32)); `$d.Close(); `$r = New-Object Windows.Media.Imaging.RenderTargetBitmap 60, 32, 96, 96, ([Windows.Media.PixelFormats]::Pbgra32); `$r.Render(`$v); `$b = New-Object byte[] (60 * 32 * 4); `$r.CopyPixels(`$b, 240, 0); `$o = 16 * 240 + 30 * 4; 'COULEUR ' + `$b[`$o + 2] + ',' + `$b[`$o + 1] + ',' + `$b[`$o] }"
  $lu | % { "  $_" }; Check 'on peut la lire, à la bonne taille' ($lu -contains 'TAILLE 600x320'); $s = [int](("$($lu -like 'DUREE*')" -split ' ')[1]); "La barre disait $dit s"; Check 'et de la bonne durée' ($s -ge 9 -and $s -ge $dit -and $s -le $dit + 2)
  if ($carte) { $son = [Ecoute]::Lire($m[-1].FullName); "Son relu (secondes, % de temps audible, Hz) : $son"; "  Accrocs : $([Ecoute]::Accrocs.Count) : $([Ecoute]::Accrocs[0..14] -join ', ')"; $v = $son -split ' ' | % { [int]$_ }; Check 'le son du PC y est, sans trou' ([math]::Abs($v[0] - $s) -le 1 -and $v[1] -ge 97); Check 'et il est juste, sans accroc' ([math]::Abs($v[2] - 440) -le 12 -and [Ecoute]::Accrocs.Count -eq 0) }
  $vives = @($lu -like 'COULEUR*' | % { $v = $_.Substring(8) -split ',' | % { [int]$_ }; if (($v | Measure-Object -Maximum).Maximum -gt 180 -and @($v | ? { $_ -lt 80 }).Count -eq 2) { $_ } } | Select-Object -Unique); Check 'les couleurs filmées sont justes, et l''image bouge' ($vives.Count -ge 2)
}
$bur = [Environment]::GetFolderPath('Desktop'); $w = @(Win 'capture')[0]; $b = $w.Current.BoundingRectangle; Glide ([int]($b.X + $b.Width / 2)) ([int]($b.Y + 60)) 1200 960; Start-Sleep 4; Check 'glissée sur le bureau' (@(Get-ChildItem $bur -Filter *.mp4).Count -eq 1); Check 'puis elle s''en va' (-not (Has-Id 'capture'))
# Annuler, puis tout l'écran arrêté par le raccourci
Start-Video; Glide 320 220 920 540; Start-Sleep 3; $x = $A::RootElement.FindFirst($T::Descendants, (New-Object Windows.Automation.AndCondition $c1, (New-Object Windows.Automation.PropertyCondition $A::NameProperty, "Annuler l'enregistrement"))); $c = Center $x; Click-At $c[0] $c[1]; Start-Sleep 3; Check 'annulée : aucun fichier' ((Movies).Count -eq 1 -and -not (Has-Id 'capture') -and -not (Has-Id 'record'))
Start-Video; [U]::SetCursorPos(1000, 900) | Out-Null; Stop-Process -Id $film.Id -Force -ErrorAction SilentlyContinue; Keys 0x0D; Start-Sleep 5; Shot '93-video-ecran'; Keys 0x5B 0x10 0x53; Start-Sleep 5; $m = Movies; Check 'tout l''écran, arrêté par Win + Maj + S' ($m.Count -eq 2 -and -not (Has-Id 'record') -and -not (Has-Id 'snip')); if ($m.Count -eq 2) { "Écran entier : $([math]::Round($m[-1].Length / 1kb)) Ko" }; Shot '94-video-ecran-rangee'
if ($m.Count) {
  # Coup d'œil sur cette vidéo : elle se lit sans s'ouvrir
  Explorer-Sur $m[0].FullName; Keys 0x20; $t0 = Get-Date; while ((Dans-Apercu 'glance-time').Current.Name -notmatch '/ 0:' -and ((Get-Date) - $t0).TotalSeconds -lt 12) { Start-Sleep -Milliseconds 200 }; $avant1 = (Dans-Apercu 'glance-time').Current.Name; Shot 'S9C-coup-doeil-video'; Start-Sleep 2; $apres1 = (Dans-Apercu 'glance-time').Current.Name; "Coup d'œil : $(Apercu), $avant1 puis $apres1"
  Check 'le coup d''œil lit la vidéo' ($avant1 -match '/ 0:' -and $apres1 -ne $avant1); Keys 0x20; Check 'Espace le referme' (@(Win 'glance').Count -eq 0); [void][Ex]::PostMessage($ex, 0x10, [IntPtr]::Zero, [IntPtr]::Zero); Start-Sleep 1
}
# La barre d'enregistrement est absente des captures : rendue visible ici, juste pour la regarder.
Stop-Process -Id $p.Id -Force; Start-Sleep 1; $env:DOCKS_SHOW_BAR = '1'; $p = Start-Process $Exe -PassThru; Start-Sleep 8; $c1 = New-Object Windows.Automation.PropertyCondition $A::ProcessIdProperty, $p.Id; Start-Video; Glide 320 220 920 540; Start-Sleep 3; [U]::SetCursorPos(1300, 700) | Out-Null; Start-Sleep 1; Shot '95-barre'; Click-Tile 'record-stop'; Start-Sleep 4; Check 'troisième vidéo' ((Movies).Count -eq 3)

}
if ($Partie -in 0, 23) {
# Les dernières secondes, gardées après coup : deux écrans (le même, vu deux fois), son compris
Stop-Process -Id $p.Id -Force; Start-Sleep 1; $env:DOCKS_SHOW_BAR = $null; $env:DOCKS_ECRANS = '2'; $env:DOCKS_JEU = '8'; $p = Start-Process $Exe -PassThru; Start-Sleep 8; $c1 = New-Object Windows.Automation.PropertyCondition $A::ProcessIdProperty, $p.Id
$tmp = "$env:TEMP\Docks-dernieres-secondes"; function Journal { Get-Content "$env:APPDATA\Docks\docks.log" -Encoding UTF8 -ErrorAction SilentlyContinue | ? { $_ -like '*ernières secondes*' } }
Check 'éteint au départ' (-not (Test-Path $tmp)); Keys 0x11 0x12 0x52; Start-Sleep 2; $n0 = (Movies).Count; Check 'et le raccourci ne fait rien' ($n0 -eq $(if ($Partie) { 0 } else { 3 }))
$cpu = (Get-Process -Id $p.Id).CPU; Start-Sleep 5; "Processeur, éteint : $([math]::Round(((Get-Process -Id $p.Id).CPU - $cpu) / 5 * 100)) % d'un cœur"
Click-Tile 'tools'; Start-Sleep 1; Shot 'S96-outils'; Click-Tile 'tool-last'; Start-Sleep 2; Click-Reglage 'Enregistrer en continu'; Start-Sleep 2; Shot 'S97-reglage'; Fermer; [U]::SetCursorPos(1200, 900) | Out-Null
$film = Start-Process powershell -PassThru -WindowStyle Hidden -ArgumentList '-NoProfile', '-Command', 'Add-Type -AssemblyName System.Windows.Forms, System.Drawing; $f = New-Object Windows.Forms.Form; $f.FormBorderStyle = 0; $f.StartPosition = 0; $f.SetBounds(300, 200, 640, 360); $f.TopMost = $true; $script:i = 0; $k = [Drawing.Color]::Red, [Drawing.Color]::Lime, [Drawing.Color]::Blue; $f.BackColor = $k[0]; $t = New-Object Windows.Forms.Timer; $t.Interval = 1000; $t.add_Tick({ $script:i++; $f.BackColor = $k[$script:i % 3] }); $t.Start(); $s = New-Object Media.SoundPlayer ($env:TEMP + ''\la.wav''); try { $s.PlayLooping() } catch { }; [Windows.Forms.Application]::Run($f)'
Start-Sleep 20; Journal; Check 'il enregistre' (@(Get-ChildItem $tmp -Filter 'image-1-*' -ErrorAction SilentlyContinue).Count -ge 5 -and @(Get-ChildItem $tmp -Filter 'image-2-*').Count -ge 5)
$fils = @{}; (Get-Process -Id $p.Id).Threads | % { $fils[$_.Id] = $_.TotalProcessorTime }; $cpu = (Get-Process -Id $p.Id).CPU; Start-Sleep 10; "Processeur, deux écrans enregistrés : $([math]::Round(((Get-Process -Id $p.Id).CPU - $cpu) / 10 * 100)) % d'un cœur, mémoire $([math]::Round((Get-Process -Id $p.Id).PrivateMemorySize64 / 1mb)) Mo" ; "Fils les plus occupés : $((Get-Process -Id $p.Id).Threads | ? { $fils.ContainsKey($_.Id) } | % { [int](($_.TotalProcessorTime - $fils[$_.Id]).TotalSeconds * 10) } | Sort-Object -Descending | Select-Object -First 6) %"
Start-Sleep 20; $nb = @(Get-ChildItem $tmp).Count; $poids = [math]::Round((Get-ChildItem $tmp | Measure-Object Length -Sum).Sum / 1mb); "Gardé en attente : $nb morceaux, $poids Mo"; Check 'les vieux morceaux s''effacent' ($nb -le 120)
Keys 0x11 0x12 0x52; $t0 = Get-Date; while ((Movies).Count -lt $n0 + 2 -and ((Get-Date) - $t0).TotalSeconds -lt 15) { Start-Sleep -Milliseconds 200 }; Start-Sleep 3; Shot 'S98-gardees'; Journal; $m = @(Movies | ? { $_.Name -like 'Écran *' }); $m | % { "  $($_.Name), $([math]::Round($_.Length / 1mb, 1)) Mo" }; Check 'une vidéo par écran' ($m.Count -eq 2); Check 'rangées en bas à droite' (Has-Id 'capture')
@'
param($f); Add-Type -AssemblyName PresentationCore, WindowsBase; $p = New-Object Windows.Media.MediaPlayer; $p.ScrubbingEnabled = $true; $p.IsMuted = $true; $p.add_MediaFailed({ 'ERREUR ' + $args[1].ErrorException.Message }); function W($s) { $q = New-Object Windows.Threading.DispatcherFrame; $t = New-Object Windows.Threading.DispatcherTimer; $t.Interval = [TimeSpan]::FromSeconds($s); $t.add_Tick({ $t.Stop(); $q.Continue = $false }); $t.Start(); [Windows.Threading.Dispatcher]::PushFrame($q) }
$p.Open([Uri]$f); W 3; for ($i = 0; $i -lt 20 -and -not $p.NaturalDuration.HasTimeSpan; $i++) { W 1 }; $p.Pause(); "TAILLE $($p.NaturalVideoWidth)x$($p.NaturalVideoHeight)"; "DUREE $([int]$p.NaturalDuration.TimeSpan.TotalSeconds)"
foreach ($s in 1, 2, 3, 15, 16, 17, 27, 28, 29) { $p.Position = [TimeSpan]::FromSeconds($s); W 1; $v = New-Object Windows.Media.DrawingVisual; $d = $v.RenderOpen(); $d.DrawVideo($p, (New-Object Windows.Rect 0, 0, 192, 108)); $d.Close(); $r = New-Object Windows.Media.Imaging.RenderTargetBitmap 192, 108, 96, 96, ([Windows.Media.PixelFormats]::Pbgra32); $r.Render($v); $b = New-Object byte[] (192 * 108 * 4); $r.CopyPixels($b, 768, 0); $o = 38 * 768 + 62 * 4; "COULEUR $s $($b[$o + 2]),$($b[$o + 1]),$($b[$o])" }
'@ | Set-Content "$env:TEMP\relire.ps1" -Encoding UTF8
foreach ($v in $m) {
  $lu = powershell -NoProfile -STA -ExecutionPolicy Bypass -File "$env:TEMP\relire.ps1" $v.FullName; $lu | % { "  $_" }; Check 'lisible, écran entier' ($lu -contains 'TAILLE 1920x1080'); $s = [int](("$($lu -like 'DUREE*')" -split ' ')[1]); Check 'trente secondes' ($s -ge 29 -and $s -le 33)
  foreach ($groupe in (0..2), (3..5), (6..8)) { $trois = @($lu -like 'COULEUR*')[$groupe] | % { $c = ($_ -split ' ')[2] -split ',' | % { [int]$_ }; if (($c | Measure-Object -Maximum).Maximum -gt 180 -and @($c | ? { $_ -lt 80 }).Count -eq 2) { [array]::IndexOf([int[]]$c, [int]($c | Measure-Object -Maximum).Maximum) } } | Select-Object -Unique; Check "bonnes couleurs, au début, au milieu et à la fin" (@($trois).Count -ge 2) }
  if ($carte) { $son = [Ecoute]::Lire($v.FullName); $seul = [Ecoute]::Haut; "Son relu (secondes, % de temps audible, Hz) : $son ; accrocs : $([Ecoute]::Accrocs -join ', ')"; $q = $son -split ' ' | % { [int]$_ }; Check 'avec le son du PC' ([math]::Abs($q[0] - $s) -le 1 -and $q[1] -ge 97 -and [math]::Abs($q[2] - 440) -le 12); Check 'sans accroc' ([Ecoute]::Accrocs.Count -eq 0) }
}
# Avec le micro : le câble d'essai rend au micro ce que joue le PC, les deux doivent se mélanger proprement
if ($carte) {
  Check 'le micro n''est pas écouté au départ' (@(Get-ChildItem $tmp -Filter 'micro-*').Count -eq 0); Ouvrir 'keys'; Click-Reglage 'Avec mon micro'; Check 'micro refusé par Windows : le dock le dit' (Wait-Toast '*Micro non enregistré*'); Shot 'S9B-micro'; Fermer
  # Machine de test : le micro y est refusé au départ. Une fois permis, il vient tout seul.
  foreach ($r in 'HKLM:', 'HKCU:') { $cs = "$r\Software\Microsoft\Windows\CurrentVersion\CapabilityAccessManager\ConsentStore\microphone"; if (-not (Test-Path "$cs\NonPackaged")) { New-Item "$cs\NonPackaged" -Force | Out-Null }; Set-ItemProperty $cs Value Allow; Set-ItemProperty "$cs\NonPackaged" Value Allow }
  # Le service du son garde l'ancien refus : il faut le relancer, ce qui coupe aussi le son d'essai.
  Restart-Service Audiosrv -Force; Start-Sleep 2; $la = Start-Process powershell -PassThru -WindowStyle Hidden -ArgumentList '-NoProfile', '-Command', '$s = New-Object Media.SoundPlayer "$env:TEMP\la.wav"; $s.PlayLooping(); Start-Sleep 900'
  $t0 = Get-Date; while (@(Get-ChildItem $tmp -Filter 'micro-*').Count -eq 0 -and ((Get-Date) - $t0).TotalSeconds -lt 20) { Start-Sleep -Milliseconds 300 }; Check 'une fois permis, il vient tout seul' (@(Get-ChildItem $tmp -Filter 'micro-*').Count -gt 0)
  Start-Sleep 36
  $mi = Get-ChildItem $tmp -Filter 'micro-*' | Sort-Object LastWriteTime | Select-Object -Last 3 | Select-Object -First 1; $o = if ($mi) { [IO.File]::ReadAllBytes($mi.FullName) } else { @() }; $haut = 0; for ($i = 0; $i + 1 -lt $o.Count; $i += 400) { $haut = [math]::Max($haut, [math]::Abs([int][BitConverter]::ToInt16($o, $i))) }; "Micro : $($mi.Name), niveau $haut"; Check 'le micro est écouté' ($haut -gt 1500)
  $n0 = (Movies).Count; Keys 0x11 0x12 0x52; $t0 = Get-Date; while ((Movies).Count -lt $n0 + 2 -and ((Get-Date) - $t0).TotalSeconds -lt 15) { Start-Sleep -Milliseconds 200 }; Start-Sleep 3; $son = [Ecoute]::Lire((Movies)[-1].FullName); "Son et micro (secondes, % de temps audible, Hz) : $son, niveau $([Ecoute]::Haut) contre $seul sans micro ; accrocs : $([Ecoute]::Accrocs -join ', ')"; $q = $son -split ' ' | % { [int]$_ }
  # Le faux micro rejoue le même son que le PC : décalés d'un tiers, ils s'additionnent sans changer de niveau ; d'une moitié, ils s'annulent. Le micro à moitié, ni l'un ni l'autre ne peut arriver.
  $mele = [math]::Abs([Ecoute]::Haut - $seul) -gt 300; $net = [Ecoute]::Accrocs.Count -eq 0
  if (-not $mele -or $q[1] -lt 97) { Ouvrir 'keys'; (Named 'Avec mon micro').SetFocus(); Start-Sleep 1; Regler 'Volume du micro' .5; Fermer; $n0 = (Movies).Count; Keys 0x11 0x12 0x52; $t0 = Get-Date; while ((Movies).Count -lt $n0 + 2 -and ((Get-Date) - $t0).TotalSeconds -lt 15) { Start-Sleep -Milliseconds 200 }; Start-Sleep 3; $son = [Ecoute]::Lire((Movies)[-1].FullName); $q = $son -split ' ' | % { [int]$_ }; $net = [Ecoute]::Accrocs.Count -eq 0; "Micro à moitié : $son, niveau $([Ecoute]::Haut) contre $seul"; $mele = [math]::Abs([Ecoute]::Haut - $seul) -gt 300 }
  Check 'les deux sont dans la vidéo' ($q[1] -ge 97 -and [math]::Abs($q[2] - 440) -le 12 -and $mele); Check 'mélangés sans accroc' $net
  # Les volumes valent aussi pour les secondes déjà passées
  Ouvrir 'keys'; (Named 'Avec mon micro').SetFocus(); Start-Sleep 1; Shot 'S9C-volumes'; Regler 'Volume du micro' 0; Regler 'Volume du PC' .5; Shot 'S9D-volumes-regles'; Fermer
  $n0 = (Movies).Count; Keys 0x11 0x12 0x52; $t0 = Get-Date; while ((Movies).Count -lt $n0 + 2 -and ((Get-Date) - $t0).TotalSeconds -lt 15) { Start-Sleep -Milliseconds 200 }; Start-Sleep 3; $son = [Ecoute]::Lire((Movies)[-1].FullName); "Micro à 0, PC à moitié : $son, niveau $([Ecoute]::Haut) contre $seul"
  Check 'le volume de chacun se règle' ([math]::Abs([Ecoute]::Haut - $seul / 2) -lt $seul * .08); Ouvrir 'keys'; Regler 'Volume du micro' 1; Regler 'Volume du PC' 1; Fermer
  Ouvrir 'keys'; Click-Reglage 'Avec mon micro'; Start-Sleep 2; Fermer; Check 'coupé : plus de micro' (@(Get-ChildItem $tmp -Filter 'micro-*').Count -eq 0); Check 'et l''image continue' (@(Get-ChildItem $tmp -Filter 'image-1-*').Count -ge 20); Stop-Process $la
}
# En jeu : la vidéo se montre par-dessus, s'en va toute seule, et revient après
Stop-Process -Id $film.Id -Force -ErrorAction SilentlyContinue
function Rangees { @($A::RootElement.FindAll($T::Children, (New-Object Windows.Automation.AndCondition $c1, (New-Object Windows.Automation.PropertyCondition $A::AutomationIdProperty, 'capture'))) | ? { -not $_.Current.IsOffscreen }).Count }
function En-Jeu { $j = Start-Process powershell -PassThru -WindowStyle Hidden -ArgumentList '-NoProfile', '-Command', 'Add-Type -AssemblyName System.Windows.Forms; $f = New-Object Windows.Forms.Form; $f.FormBorderStyle = 0; $f.StartPosition = 0; $f.Bounds = [Windows.Forms.Screen]::PrimaryScreen.Bounds; $f.BackColor = [Drawing.Color]::DarkGreen; $f.TopMost = $true; [void]$f.ShowDialog()'; $t0 = Get-Date; do { Start-Sleep -Milliseconds 200; $j.Refresh() } until ($j.MainWindowHandle -ne 0 -or ((Get-Date) - $t0).TotalSeconds -gt 15); Click-At 700 500; $j }
<# la fenêtre des réglages se ferme : Windows peut en oublier d'autres #> $t0 = Get-Date; do { Start-Sleep -Milliseconds 500; $avant = Rangees } while (-not $avant -and ((Get-Date) - $t0).TotalSeconds -lt 8); Check 'des vidéos rangées avant le jeu' ($avant -gt 0); $jeu = En-Jeu; Start-Sleep 3; Check 'en jeu : le dock et les vidéos rangées sont cachés' (-not (Tile 'settings') -and (Rangees) -eq 0); $n0 = (Movies).Count
Keys 0x11 0x12 0x52; $t0 = Get-Date; while ((Rangees) -lt 2 -and ((Get-Date) - $t0).TotalSeconds -lt 15) { Start-Sleep -Milliseconds 200 }; "Montrée en $([math]::Round(((Get-Date) - $t0).TotalSeconds, 1)) s"; Start-Sleep 1; Shot 'S99-en-jeu'; Check 'en jeu : les deux nouvelles se montrent' ((Rangees) -eq 2 -and (Movies).Count -eq $n0 + 2); Check 'sans faire venir le dock' (-not (Tile 'settings'))
$t0 = Get-Date; while ((Rangees) -and ((Get-Date) - $t0).TotalSeconds -lt 15) { Start-Sleep -Milliseconds 200 }; $s = ((Get-Date) - $t0).TotalSeconds; "Parties après $([math]::Round($s, 1)) s"; Check 'puis s''en vont toutes seules' ($s -ge 4 -and $s -lt 12); Stop-Process -Id $jeu.Id -Force; Start-Sleep 3; Shot 'S9A-apres-jeu'; $t0 = Get-Date; do { $la4 = Rangees; $dock = [bool](Tile 'settings'); if ($la4 -eq [math]::Min(4, $avant + 2) -and $dock) { break }; Start-Sleep -Milliseconds 300 } while (((Get-Date) - $t0).TotalSeconds -lt 10); "Rangées : $avant puis $la4, dock : $dock, $([math]::Round(((Get-Date) - $t0).TotalSeconds, 1)) s"; Check 'après le jeu : tout revient' ($la4 -eq [math]::Min(4, $avant + 2) -and $dock)
Ouvrir 'keys'; Click-Reglage 'Montrer la vidéo pendant un jeu'; Fermer; $jeu = En-Jeu; Start-Sleep 3; $n0 = (Movies).Count; Keys 0x11 0x12 0x52; Start-Sleep 5; Check 'réglage coupé : gardées sans se montrer' ((Movies).Count -eq $n0 + 2 -and (Rangees) -eq 0); Stop-Process -Id $jeu.Id -Force; Start-Sleep 2; Ouvrir 'keys'; Click-Reglage 'Montrer la vidéo pendant un jeu'; Fermer
# L'appli Clips : rangés par jeu, regardés, coupés, allégés
function Texte($id) { $e = Tile $id; if ($e) { $e.Current.Name } }
function Attendre($quoi, $test) { $t0 = Get-Date; while (-not (& $test) -and ((Get-Date) - $t0).TotalSeconds -lt 20) { Start-Sleep -Milliseconds 200 }; Check $quoi ([bool](& $test)) }
function Ids($id) { @((@(Win 'reels')[0]).FindAll($T::Descendants, (New-Object Windows.Automation.PropertyCondition $A::AutomationIdProperty, $id))) }
function Lue($f) { $lu = powershell -NoProfile -STA -ExecutionPolicy Bypass -File "$env:TEMP\relire.ps1" $f; "  $($lu -join ' | ')" | Out-Host; [int](("$($lu -like 'DUREE*')" -split ' ')[1]) }
# Un dossier par date, dedans un dossier par capture, dedans une vidéo par écran
$jour = Get-Date -Format 'yyyy-MM-dd'; $caps = @(Get-ChildItem "$vid\$jour" -Directory); $caps | % { "  $jour\$($_.Name) : $((Get-ChildItem $_.FullName | % Name) -join ' ; ')" }; Check 'tout est dans le dossier de la date' (@(Movies | ? { $_.Directory.Parent.FullName -ne "$vid\$jour" }).Count -eq 0 -and @(Get-ChildItem $vid).Count -eq 1)
Check 'chaque capture a son dossier, avec les deux écrans' ($caps.Count -eq (Movies).Count / 2 -and $caps.Count -ge 4 -and @($caps | ? { (@(Get-ChildItem $_.FullName | % { $_.Name.Substring(0, 7) }) -join '|') -ne 'Écran 1|Écran 2' }).Count -eq 0); $enjeu = @($caps | ? { $_.Name -match '^\d\d\.\d\d\.\d\d .' }); Check 'celles du jeu portent son nom' ($enjeu.Count -eq 2)
# Deux vidéos rangées comme avant, d'une autre date : montrées ensemble elles aussi, sans les déplacer
$vieux = 1, 2 | % { "$vid\Écran $_, 2026-12-20 à 10.00.00.mp4" }; 0, 1 | % { Copy-Item (Get-ChildItem $caps[0].FullName)[$_].FullName $vieux[$_] }
Click-Tile 'reels'; Attendre 'l''appli les montre toutes' { (Ids 'reels-set').Count -eq $caps.Count + 1 }; [U]::SetCursorPos(300, 1040) | Out-Null; Start-Sleep 3; Shot 'SA1-clips'; $noms = @(Ids 'reels-game' | % { $_.Current.Name }); "Colonne : $($noms -join ', ')"; Check 'tout, le bureau et le jeu' ($noms.Count -eq 3 -and $noms[2] -eq $enjeu[0].Name.Substring(9)); $dates = @(Ids 'reels-date' | % { $_.Current.Name }); "Dates : $($dates -join ', ')"; Check 'triées par date' (($dates -join '|') -eq "Aujourd'hui|20 décembre$(if ((Get-Date).Year -ne 2026) { ' 2026' })" -and @(Ids 'reels-day').Count -eq 2)
$c = Center (Ids 'reels-day')[1]; Click-At $c[0] $c[1]; Attendre 'une date ne montre que les siennes' { (Ids 'reels-set').Count -eq 1 }; Start-Sleep 1; Shot 'SA1-date'; Remove-Item $vieux; Attendre 'effacées : retour à tout' { (Ids 'reels-set').Count -eq $caps.Count }
$c = Center (Ids 'reels-game')[2]; Click-At $c[0] $c[1]; Attendre 'un jeu ne montre que les siennes' { (Ids 'reels-set').Count -eq 2 }; $c = Center (Ids 'reels-game')[1]; Click-At $c[0] $c[1]; Start-Sleep 1
$e = (Ids 'reels-set')[-1]; $cap = $e.Current.HelpText; $c = Center $e; Click-At $c[0] $c[1]; Attendre 'une capture s''ouvre sur ses deux écrans' { (@(Ids 'reels-clip' | % { $_.Current.Name }) -join '|') -eq 'Écran 1|Écran 2' }; [U]::SetCursorPos(300, 1040) | Out-Null; Start-Sleep 2; Shot 'SA1-capture'; Click-Tile 'reels-up'; Attendre 'et se referme' { (Ids 'reels-set').Count -eq $caps.Count - 2 }; $c = Center (Ids 'reels-set')[-1]; Click-At $c[0] $c[1]; Start-Sleep 1
$e = (Ids 'reels-clip')[-1]; $src = $e.Current.HelpText; "Regardée : $src"; $c = Center $e; Click-At $c[0] $c[1]; Attendre 'la vidéo se lit' { (Texte 'reels-time') -match '^0:0[2-9] / 0:' }; [U]::SetCursorPos(300, 1040) | Out-Null; Start-Sleep 3; Shot 'SA2-lecteur'; Click-Tile 'reels-play'; Start-Sleep 1; $x = Texte 'reels-time'; Start-Sleep 2; Check 'et se met en pause' ((Texte 'reels-time') -eq $x); Check 'rien à enregistrer au départ' (-not (Tile 'reels-cut'))
$r = (Tile 'reels-strip').Current.BoundingRectangle; $my = [int]($r.Y + $r.Height / 2); Glide ([int]($r.X + 6)) $my ([int]($r.X + $r.Width * .25)) $my; Glide ([int]($r.Right - 6)) $my ([int]($r.X + $r.Width * .6)) $my; Start-Sleep 1; [U]::SetCursorPos(300, 1040) | Out-Null; Start-Sleep 1; Shot 'SA3-poignees'; $say = Texte 'reels-time'; "Choisi : $say"; $veut = [double]((($say -split '/ ')[1] -replace ' s', '') -replace ',', '.'); Check 'les poignées choisissent un morceau' ($veut -gt 6 -and $veut -lt 14)
$n0 = (Movies).Count; Click-Tile 'reels-cut'; $t0 = Get-Date; Start-Sleep -Milliseconds 700; Shot 'SA4-en-cours'; while (-not ($coupe = @(Movies | ? { $_.Name -like '*(coupe).mp4' })) -and ((Get-Date) - $t0).TotalSeconds -lt 90) { Start-Sleep -Milliseconds 300 }; "Coupée en $([math]::Round(((Get-Date) - $t0).TotalSeconds, 1)) s, $([math]::Round($coupe[0].Length / 1mb, 1)) Mo"; Check 'une nouvelle vidéo, l''ancienne reste' ((Movies).Count -eq $n0 + 1 -and (Test-Path $src))
$s = Lue $coupe[0].FullName; Check 'de la bonne durée' ([math]::Abs($s - $veut) -le 1.1); if ($carte) { $son = [Ecoute]::Lire($coupe[0].FullName); "Son de la coupe : $son"; $q = $son -split ' ' | % { [int]$_ }; Check 'avec son son' ($q[1] -ge 90 -and [math]::Abs($q[2] - 440) -le 12) }
Attendre 'elle s''ouvre aussitôt' { (Texte 'reels-name') -eq 'Coupe' }; Start-Sleep 2; Shot 'SA5-coupee'; Click-Tile 'reels-rename'; Start-Sleep 1; [Windows.Forms.SendKeys]::SendWait('^aBelle action'); Shot 'SA6-nom'; [Windows.Forms.SendKeys]::SendWait('{ENTER}'); Attendre 'renommée' { (Test-Path "$cap\Belle action.mp4") -and (Texte 'reels-name') -eq 'Belle action' }; Check 'l''ancien nom a disparu' (-not (Test-Path $coupe[0].FullName))
Click-Tile 'reels-back'; Attendre 'retour à la capture, la coupe avec' { (@(Ids 'reels-clip' | % { $_.Current.Name }) -join '|') -eq 'Écran 1|Écran 2|Belle action' }; $e = Ids 'reels-clip' | ? { $_.Current.HelpText -eq $src }; $c = Center $e; Click-At ([int]$c[0]) ([int]$c[1]) $true; Start-Sleep 1; Shot 'SA7-menu'; Click-Row 'Alléger pour Discord'; $t0 = Get-Date; while (-not ($mini = @(Movies | ? { $_.Name -like '*(Discord).mp4' })) -and ((Get-Date) - $t0).TotalSeconds -lt 120) { Start-Sleep -Milliseconds 300 }
"Allégée en $([math]::Round(((Get-Date) - $t0).TotalSeconds, 1)) s, $([math]::Round($mini[0].Length / 1mb, 1)) Mo"; Check 'sous les 10 Mo' ($mini[0].Length -gt 100kb -and $mini[0].Length -lt 10e6); $s = Lue $mini[0].FullName; Check 'entière' ($s -ge 29 -and $s -le 33); Start-Sleep 1; Check 'et déjà copiée' ("$([Windows.Forms.Clipboard]::GetFileDropList())" -eq $mini[0].FullName)
Click-Tile 'settings'; Start-Sleep 1; Click-Tile 'cc-dark'; Start-Sleep 2; Outside; Start-Sleep 1; Shot 'SA8-lecteur-clair'; Click-Tile 'reels-back'; Start-Sleep 2; [U]::SetCursorPos(300, 1040) | Out-Null; Start-Sleep 1; Shot 'SA9-clips-clair'; Click-Tile 'reels-up'; Start-Sleep 1; [U]::SetCursorPos(300, 1040) | Out-Null; Start-Sleep 1; Shot 'SA9-dates-clair'; $c = Center (Ids 'reels-set')[-1]; Click-At $c[0] $c[1]; Start-Sleep 1; Click-Tile 'settings'; Start-Sleep 1; Click-Tile 'cc-dark'; Start-Sleep 2; Outside; Start-Sleep 1
$c = Center (Ids 'reels-clip' | ? { $_.Current.HelpText -eq $mini[0].FullName }); Click-At $c[0] $c[1]; Start-Sleep 2; Click-Tile 'reels-drop'; Attendre 'à la corbeille' { -not (Test-Path $mini[0].FullName) }; Check 'sa capture reste' (Test-Path $src)
Click-Tile 'reels-up'; Start-Sleep 1; $c = Center (Ids 'reels-set')[-1]; Click-At ([int]$c[0]) ([int]$c[1]) $true; Start-Sleep 1; Shot 'SA9-menu-capture'; Click-Row 'Mettre à la corbeille'; Attendre 'une capture entière à la corbeille, dossier compris' { -not (Test-Path $cap) }; Check 'les autres restent' (@(Get-ChildItem "$vid\$jour" -Directory).Count -eq $caps.Count - 1); Attendre 'elle quitte la grille' { (Ids 'reels-set').Count -eq $caps.Count - 3 }; Click-Tile 'reels-close'; Start-Sleep 1; Check 'elle se ferme' (@(Win 'reels').Count -eq 0)
# Seulement en jeu : s'arrête sans jeu, repart avec
Ouvrir 'keys'; Click-Reglage 'Seulement pendant un jeu'; Start-Sleep 1; Shot 'SAA-reglage'; Fermer; Attendre 'sans jeu, il n''enregistre plus' { -not (Test-Path $tmp) }; $jeu = En-Jeu; Attendre 'un jeu : il repart' { @(Get-ChildItem $tmp -Filter 'image-1-*' -ErrorAction SilentlyContinue).Count -ge 2 }; Stop-Process -Id $jeu.Id -Force; Start-Sleep 2; Check 'le jeu quitté, il attend un peu' (Test-Path $tmp); Attendre 'puis s''arrête' { -not (Test-Path $tmp) }
Ouvrir 'keys'; Click-Reglage 'Seulement pendant un jeu'; Start-Sleep 2; Fermer; Check 'toujours : il repart' (Test-Path $tmp)
# Coupé : plus rien ne tourne, plus rien ne reste
Ouvrir 'keys'; Click-Reglage 'Enregistrer en continu'; Start-Sleep 3; Fermer; Check 'coupé : le dossier temporaire est vidé' (-not (Test-Path $tmp)); Stop-Process -Id $film.Id -Force -ErrorAction SilentlyContinue; $env:DOCKS_ECRANS = ''
}
if ($Partie -in 0, 10, 13) {
# 13. Heure, calendrier et météo ; dernières couleurs ; historique gardé
Add-Type -AssemblyName System.Windows.Forms; $fr = [Globalization.CultureInfo]::GetCultureInfo('fr-FR'); $CB = [Windows.Forms.Clipboard]
function By-Id($id) { @(foreach ($w in $A::RootElement.FindAll($T::Children, $c1)) { foreach ($e in $w.FindAll($T::Descendants, (New-Object Windows.Automation.PropertyCondition $A::AutomationIdProperty, $id))) { $e } }) }
function Texte($id) { $e = Tile $id; if ($e) { $e.Current.Name } }
function Attendre($quoi, $test) { $t0 = Get-Date; while (-not (& $test) -and ((Get-Date) - $t0).TotalSeconds -lt 12) { Start-Sleep -Milliseconds 200 }; Check $quoi ([bool](& $test)) }
# Un faux site de météo, pour toujours avoir le même temps
$faux = "$env:TEMP\meteo.ps1"; Set-Content $faux -Encoding UTF8 @'
$l = New-Object Net.HttpListener; $l.Prefixes.Add('http://localhost:8099/'); $l.Start()
while ($true) {
  $c = $l.GetContext(); $u = $c.Request.RawUrl; Add-Content "$env:TEMP\meteo.txt" $u; $d = 0..5 | % { '"' + (Get-Date).AddDays($_).ToString('yyyy-MM-dd') + '"' }
  $h = 0..47 | % { (Get-Date).Date.AddHours($_) }; $x = '"hourly":{"time":[' + (($h | % { '"' + $_.ToString('yyyy-MM-ddTHH:mm') + '"' }) -join ',') + '],"temperature_2m":[' + ((0..47 | % { 6 + $_ % 9 }) -join ',') + '],"weather_code":[' + ((0..47 | % { (0, 2, 3, 61, 80, 95)[$_ % 6] }) -join ',') + '],"is_day":[' + (($h | % { [int]($_.Hour -ge 8 -and $_.Hour -lt 18) }) -join ',') + ']},'
  $lever = '"' + (Get-Date).ToString('yyyy-MM-ddT') + '00:01"'; $coucher = '"' + (Get-Date).ToString('yyyy-MM-ddT') + '23:58"'
  $j = if ($u -like '/v1/search*') { '{"results":[{"id":1,"name":"Lyon","latitude":45.74846,"longitude":4.84671,"country":"France","admin1":"Auvergne-Rhône-Alpes"},{"id":2,"name":"Lyons","latitude":40.2,"longitude":-105.2,"country":"États-Unis","admin1":"Colorado"}]}' }
  else { '{"latitude":45.74,"utc_offset_seconds":' + [int][TimeZoneInfo]::Local.GetUtcOffset((Get-Date)).TotalSeconds + ',"current":{"time":"x","temperature_2m":12.4,"weather_code":61,"is_day":1,"apparent_temperature":9.6,"relative_humidity_2m":71,"wind_speed_10m":14.3},' + $x + '"daily":{"sunrise":[' + $lever + '],"sunset":[' + $coucher + '],"time":[' + ($d -join ',') + '],"weather_code":[61,2,0,75,95,45],"temperature_2m_max":[14.2,11.6,9,1.2,8,7],"temperature_2m_min":[6.5,4,-0.3,-4.4,3,2]}}' }
  $b = [Text.Encoding]::UTF8.GetBytes($j); $c.Response.ContentType = 'application/json; charset=utf-8'; $c.Response.OutputStream.Write($b, 0, $b.Length); $c.Response.Close()
}
'@
Remove-Item "$env:TEMP\meteo.txt" -ErrorAction SilentlyContinue; $site = Start-Process pwsh -PassThru -WindowStyle Hidden -ArgumentList '-NoProfile', '-File', $faux; $env:DOCKS_WEATHER = 'http://localhost:8099'; $env:DOCKS_BATTERY = '74,9'
function Relancer { Stop-Process $p; Start-Sleep 1; $script:p = Start-Process $Exe -PassThru; Start-Sleep 7; $script:c1 = New-Object Windows.Automation.PropertyCondition $A::ProcessIdProperty, $script:p.Id }
function Reglages { Get-Content "$env:APPDATA\Docks\settings.json" -Raw -Encoding UTF8 | ConvertFrom-Json }
$themes = 'Temps', 'Météo', 'Mon PC', 'Commandes', 'Fichiers', 'Perso'
function Theme($sujet) { Click-Tile "widgets-$sujet"; Start-Sleep -Milliseconds 600 }
. Relancer
}
if ($Partie -in 0, 10) {
Check 'la case de l''heure dit le jour' ((Tile 'clock').Current.Name -like "*$((Get-Date).ToString('d MMMM', $fr))*"); Check 'sans ville, rien n''est demandé' (-not (Test-Path "$env:TEMP\meteo.txt"))
Click-Tile 'clock'; [U]::SetCursorPos(300, 500) | Out-Null; Start-Sleep 1; Shot 'J1-heure'; "Heure : $(Texte 'day-time'), mois : $(Texte 'cal-title')"; Check 'l''heure est juste' ((Texte 'day-time') -in (Get-Date).ToString('HH:mm'), (Get-Date).AddMinutes(-1).ToString('HH:mm'))
$mois = { param($n) (Get-Date -Day 1).AddMonths($n).ToString('MMMM yyyy', $fr) }; Check 'le bon mois' ((Texte 'cal-title') -eq (& $mois 0))
Click-Tile 'cal-next'; Check 'mois suivant' ((Texte 'cal-title') -eq (& $mois 1)); Click-Tile 'cal-prev'; Click-Tile 'cal-prev'; Check 'mois précédent' ((Texte 'cal-title') -eq (& $mois -1)); Click-Tile 'cal-today'; Check 'retour à aujourd''hui' ((Texte 'cal-title') -eq (& $mois 0))
Click-Row 'Choisir ma ville*'; Start-Sleep 1; [Windows.Forms.SendKeys]::SendWait('lyon'); Attendre 'les villes trouvées' { (By-Id 'city-found').Count -eq 2 }; Shot 'J2-villes'; $c = Center (By-Id 'city-found')[0]; Click-At $c[0] $c[1]
Attendre 'la météo s''affiche' { (Texte 'weather-temp') -eq '12°' }; [U]::SetCursorPos(300, 500) | Out-Null; Start-Sleep 1; Shot 'J3-meteo'; $q = Get-Content "$env:TEMP\meteo.txt"; "Demandes : $($q -join ' ; ')"; Check 'pour cette ville seulement' (@($q -like '*latitude=45.7485&longitude=4.8467&*').Count -eq 1)
Outside; Start-Sleep 2; Check 'et dans la case' ((Tile 'clock').Current.Name -like '*Lyon, 12°'); Click-Tile 'settings'; Start-Sleep 1; Click-Tile 'cc-dark'; Start-Sleep 1; Outside; Click-Tile 'clock'; [U]::SetCursorPos(300, 500) | Out-Null; Start-Sleep 1; Shot 'J4-meteo-theme'; Outside; Click-Tile 'settings'; Start-Sleep 1; Click-Tile 'cc-dark'; Start-Sleep 1; Outside
# Une vraie réponse, pour information : le site peut être en panne sans que ce soit la faute du dock.
try { $v = Invoke-RestMethod 'https://api.open-meteo.com/v1/forecast?latitude=45.7485&longitude=4.8467&current=temperature_2m,weather_code,is_day,apparent_temperature,relative_humidity_2m,wind_speed_10m&hourly=temperature_2m,weather_code,is_day&daily=weather_code,temperature_2m_max,temperature_2m_min,sunrise,sunset&timezone=auto&forecast_days=6' -TimeoutSec 15; "Vraie météo : $($v.current.temperature_2m)°, code $($v.current.weather_code), $($v.daily.time.Count) jours" } catch { "Vraie météo injoignable : $_" }

# Widgets du bureau : posés depuis Outils, derrière les fenêtres, devant le bureau, déplacés, gardés, retirés
Add-Type @'
using System; using System.Runtime.InteropServices;
public static class Bu {
  [StructLayout(LayoutKind.Sequential)] public struct P { public int X, Y; }
  [DllImport("user32")] static extern IntPtr WindowFromPoint(P p); [DllImport("user32")] static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
  [DllImport("user32")] static extern IntPtr GetForegroundWindow(); public static int Devant() { uint p; GetWindowThreadProcessId(GetForegroundWindow(), out p); return (int)p; }
  public static int Qui(int x, int y) { uint p; GetWindowThreadProcessId(WindowFromPoint(new P { X = x, Y = y }), out p); return (int)p; }
}
'@
function Visible($id) { $w = @(Win $id)[0]; if (-not $w) { return $false }; $c = Center $w; [Bu]::Qui([int]$c[0], [int]$c[1]) -eq $p.Id }
$ids = 'clock', 'weather', 'calendar', 'perf', 'battery', 'music'
Keys 0x5B 0x44; Start-Sleep 1; Outil 'widgets'; Start-Sleep 3; [U]::SetCursorPos(300, 500) | Out-Null; Start-Sleep 1; Shot 'S1-choix'
Theme 'Temps'; foreach ($n in 'clock', 'calendar') { Click-Tile "widget-$n" }; Check 'coché une fois posé' ((State 'widget-clock') -eq 'activé'); Theme 'Mon PC'; foreach ($n in 'battery', 'perf') { Click-Tile "widget-$n" }; Theme 'Météo'; Click-Tile 'widget-weather-big'; Theme 'Commandes'; Click-Tile 'widget-music-big'
Fermer; Start-Sleep 5; [U]::SetCursorPos(300, 1000) | Out-Null; Start-Sleep 1; Shot 'S3-bureau'
foreach ($n in $ids) { "$n : $((@(Win "desk-$n")[0]).Current.BoundingRectangle)"; Check "widget $n visible sur le bureau" (Visible "desk-$n") }
$r = @($ids | % { (@(Win "desk-$_")[0]).Current.BoundingRectangle }); $touche = $false; for ($i = 0; $i -lt 6; $i++) { for ($j = $i + 1; $j -lt 6; $j++) { $x = [Windows.Rect]::Intersect($r[$i], $r[$j]); if (-not $x.IsEmpty -and $x.Width * $x.Height -gt 0) { $touche = $true } } }; Check 'ils ne se chevauchent pas' (-not $touche)
# Rien ne se superpose : les widgets s'effacent sous un panneau, et le menu Démarrer et un panneau ne restent pas ouverts ensemble
function Devant { (Get-Process -Id ([Bu]::Devant())).Name }
Click-Tile 'settings'; [U]::SetCursorPos(300, 500) | Out-Null; Start-Sleep 2; Shot 'S3A-panneau-widgets'; Keys 0x5B; Start-Sleep 2; Shot 'S3B-demarrer'; "Devant : $(Devant)"; Check 'le menu Démarrer referme le panneau' (-not (Tile 'cc-net') -and (Devant) -match 'StartMenu|Search')
Click-Tile 'settings'; [U]::SetCursorPos(300, 500) | Out-Null; Start-Sleep 2; Shot 'S3C-parametres'; "Devant : $(Devant)"; Check 'Paramètres referme le menu Démarrer' ([bool](Tile 'cc-net') -and (Devant) -eq 'Docks'); Outside; Start-Sleep 1; foreach ($n in $ids) { Check "$n revient après le panneau" (Visible "desk-$n") }
$np = Start-Process notepad -PassThru -WindowStyle Maximized; Start-Sleep 3; Shot 'S4-derriere'; foreach ($n in $ids) { Check "$n reste derrière une fenêtre" (-not (Visible "desk-$n")) }
Keys 0x5B 0x44; Start-Sleep 2; Shot 'S5-afficher-bureau'; foreach ($n in $ids) { Check "$n visible avec Afficher le bureau" (Visible "desk-$n") }
Keys 0x5B 0x44; Start-Sleep 2; foreach ($n in $ids) { Check "$n repasse derrière" (-not (Visible "desk-$n")) }; Get-Process notepad | Stop-Process; Start-Sleep 1; Keys 0x5B 0x44; Start-Sleep 1
$c = Center (@(Win 'desk-clock')[0]); Glide ([int]$c[0]) ([int]$c[1]) 500 400; Start-Sleep 1; $c = Center (@(Win 'desk-clock')[0]); "Heure déplacée : $c"; Check 'on le déplace en le glissant' ([math]::Abs($c[0] - 500) -lt 15 -and [math]::Abs($c[1] - 400) -lt 15)
$c = Center (@(Win 'desk-battery')[0]); Glide ([int]$c[0]) ([int]$c[1]) 676 407; Start-Sleep 1; $h = (@(Win 'desk-clock')[0]).Current.BoundingRectangle; $m = (@(Win 'desk-battery')[0]).Current.BoundingRectangle; "Côte à côte : $h et $m"; Check 'il s''aligne sur son voisin' ($m.Y -eq $h.Y -and $m.X - $h.Right -eq 12)
Click-At 500 400 $true; Start-Sleep 1; Shot 'S6-menu'; Click-Row 'Grand'; Start-Sleep 1; $h = (@(Win 'desk-clock')[0]).Current.BoundingRectangle; Check 'agrandi, sans couvrir son voisin' ($h.Width -gt 300 -and $h.Right -le $m.X)
$c = Center (@(Win 'desk-weather')[0]); Click-At $c[0] $c[1]; Start-Sleep 1; Check 'un clic sur la météo montre le détail' ((Texte 'weather-temp') -eq '12°'); Shot 'S7-detail'; Outside
$bord = (@(Win 'desk-perf')[0]).Current.BoundingRectangle.Right; $c = Center (@(Win 'desk-perf')[0]); Click-At $c[0] $c[1] $true; Start-Sleep 1; Click-Row 'Grand'; Start-Sleep 1; $r = (@(Win 'desk-perf')[0]).Current.BoundingRectangle; Check 'près du dock, il grandit vers l''intérieur' ($r.Right -eq $bord -and $r.Width -gt 300); $c = Center (@(Win 'desk-calendar')[0]); Glide ([int]$c[0]) ([int]$c[1]) 500 700; Start-Sleep 1; Click-At 500 700 $true; Start-Sleep 1; Click-Row 'Grand'; Start-Sleep 5; [U]::SetCursorPos(300, 1000) | Out-Null; Start-Sleep 1; Shot 'S8-grands'
Click-Tile 'settings'; Start-Sleep 1; Click-Tile 'cc-dark'; Start-Sleep 2; Outside; Start-Sleep 1; Shot 'S9-autre-theme'; Click-Tile 'settings'; Start-Sleep 1; Click-Tile 'cc-dark'; Start-Sleep 2; Outside
$h = (@(Win 'desk-clock')[0]).Current.BoundingRectangle; . Relancer; Check 'gardés à leur place après un redémarrage' ((@(Win 'desk-clock')[0]).Current.BoundingRectangle -eq $h -and @((Reglages).Widgets).Count -eq 6); foreach ($n in $ids) { Check "$n revenu" (Visible "desk-$n") }
foreach ($n in $ids) { $c = Center (@(Win "desk-$n")[0]); Click-At $c[0] $c[1] $true; Start-Sleep 1; Click-Row 'Retirer'; Start-Sleep 1; Check "$n retiré" (@(Win "desk-$n").Count -eq 0) }; Check 'plus aucun dans les réglages' (@((Reglages).Widgets | ? { $_ }).Count -eq 0)

# Deux couleurs, puis on recopie la première
$codes = foreach ($at in @(1500, 960), @(1400, 700)) { $CB::Clear(); Outil 'pick'; Start-Sleep 1; Click-At $at[0] $at[1]; Start-Sleep 1; $CB::GetText() }; "Couleurs : $($codes -join ', ')"; Check 'deux couleurs différentes' ($codes[0] -match '^#[0-9A-F]{6}$' -and $codes[1] -match '^#[0-9A-F]{6}$' -and $codes[0] -ne $codes[1])
Click-Tile 'tools'; Start-Sleep 1; $c = Center (Tile 'tool-pick'); Click-At $c[0] $c[1] $true; Start-Sleep 1; Shot 'J5-liste'; Check 'clic droit sur la pipette : la liste des couleurs' ((By-Id 'color').Count -eq 2 -and -not (Tile 'tool-pick')); Click-Tile 'cc-back'; Start-Sleep 1; $l = By-Id 'color'; Shot 'J5-couleurs'; Check 'la dernière en premier' ($l.Count -eq 2 -and $l[0].Current.Name -eq $codes[1] -and $l[1].Current.Name -eq $codes[0])
$c = Center $l[1]; Click-At $c[0] $c[1]; Start-Sleep 1; Check 'un clic la recopie' ($CB::GetText() -eq $codes[0]); Start-Sleep 9

# Historique : une notification du dock, gardée après un redémarrage, puis effacée
Check 'une couleur copiée n''y est pas notée' ((Tile 'bell').Current.Name -eq 'Notifications')
Ouvrir 'notifs'; Click-Row 'Voir un exemple*'; Fermer; [U]::SetCursorPos(300, 500) | Out-Null; Start-Sleep 10; Check 'à revoir' ((Tile 'bell').Current.Name -eq 'Notifications (1)')
Stop-Process -Id $site.Id -Force; . Relancer; Check 'gardée après un redémarrage' ((Tile 'bell').Current.Name -eq 'Notifications (1)'); Click-Tile 'bell'; [U]::SetCursorPos(300, 500) | Out-Null; Start-Sleep 1; Shot 'J6-historique'; Check 'elle est dans la liste' ((By-Id 'past').Count -eq 1)
Check 'le fichier est chiffré' (-not ([Text.Encoding]::UTF8.GetString([IO.File]::ReadAllBytes("$env:APPDATA\Docks\notifications.bin")) -match 'Batterie'))
Click-Row 'Tout effacer'; Start-Sleep 1; Check 'tout effacer vide la liste' ((By-Id 'past').Count -eq 0); Outside; Click-Tile 'clock'; Start-Sleep 1; Shot 'J7-sans-reseau'; Check 'sans réseau, il le dit' ([bool](@(foreach ($w in $A::RootElement.FindAll($T::Children, $c1)) { $w.FindAll($T::Descendants, $t1) | % { $_.Current.Name } }) -like 'Météo indisponible*')); Outside
}
if ($Partie -in 0, 13) {
if ($Partie -eq 13) { Stop-Process -Name notepad -ErrorAction SilentlyContinue } # il recouvrirait des widgets
Click-Tile 'clock'; Start-Sleep 1; Click-Row 'Choisir ma ville*'; Start-Sleep 1; [Windows.Forms.SendKeys]::SendWait('lyon'); Attendre 'les villes trouvées' { (By-Id 'city-found').Count -eq 2 }; $c = Center (By-Id 'city-found')[0]; Click-At $c[0] $c[1]; Start-Sleep 2; Outside; Keys 0x5B 0x4D; Start-Sleep 1
# Tous les widgets, thème par thème : posés, visibles, sans se chevaucher, puis retirés d'un coup
function Bouton($id, $nom) { $w = @(Win "desk-$id")[0]; $e = $w.FindFirst($T::Descendants, (New-Object Windows.Automation.PropertyCondition $A::NameProperty, $nom)); if (-not $e) { throw "Bouton absent sur $id : $nom" }; $c = Center $e; Click-At $c[0] $c[1] }
function Ouvrir-Widget($id) { $c = (@(Win "desk-$id")[0]).Current.BoundingRectangle; Click-At ($c.X + 24) ($c.Y + 20); Start-Sleep 1 }
$total = 0; $num = 0
foreach ($sujet in $themes) {
  $num++; Outil 'widgets'; Start-Sleep 1; Theme $sujet; Start-Sleep 2; [U]::SetCursorPos(300, 500) | Out-Null; Shot "SG$num-choix"
  $noms = @(foreach ($w in $A::RootElement.FindAll($T::Children, $c1)) { foreach ($e in $w.FindAll($T::Descendants, $t1)) { if ($e.Current.AutomationId -like 'widget-*') { $e.Current.AutomationId } } })
  foreach ($n in $noms) { (Tile $n).GetCurrentPattern([Windows.Automation.InvokePattern]::Pattern).Invoke(); Start-Sleep -Milliseconds 250 }; Fermer; Start-Sleep 5; [U]::SetCursorPos(300, 1000) | Out-Null; Start-Sleep 1; Shot "SG$num-bureau"
  $w = @($A::RootElement.FindAll($T::Children, $c1) | ? { $_.Current.AutomationId -like 'desk-*' }); $total += $w.Count; "$sujet : $($w.Count) widgets ($(($w | % { $_.Current.AutomationId.Substring(5) }) -join ', '))"; Check "$sujet : tous posés" ($w.Count -eq $noms.Count)
  $r = @($w | % { $_.Current.BoundingRectangle }); $touche = 0; for ($i = 0; $i -lt $r.Count; $i++) { for ($j = $i + 1; $j -lt $r.Count; $j++) { $x = [Windows.Rect]::Intersect($r[$i], $r[$j]); if (-not $x.IsEmpty -and $x.Width * $x.Height -gt 0) { $touche++ } } }; Check "$sujet : aucun ne se chevauche" ($touche -eq 0); $q = @($r | % { "$($_.Height)" } | Select-Object -Unique); Check "$sujet : tous de la même hauteur ($($q -join ', '))" ($q.Count -eq 1)
  if ($sujet -eq 'Temps') {
    Bouton 'timer' 'Démarrer le minuteur'; Bouton 'watch' 'Démarrer le chronomètre'; Start-Sleep 3; "Minuteur $(Texte 'timer-left'), chronomètre $(Texte 'watch-time')"; Check 'le minuteur descend' ((Texte 'timer-left') -match '^09:5'); Check 'le chronomètre avance' ((Texte 'watch-time') -match '^00:0[2-9]')
    Ouvrir-Widget 'timer'; Shot 'SG1-minuteur'; Click-Named-Button '1 min'; Start-Sleep 2; Check 'un autre temps' ((Texte 'timer-left') -match '^00:5'); Bouton 'timer' 'Remettre à zéro'; Bouton 'watch' 'Remettre à zéro'; Ouvrir-Widget 'countdown'; Shot 'SG1-rebours'; Outside; Ouvrir-Widget 'world'; Shot 'SG1-villes'; Outside
    # Premier jour de la semaine : lundi, sinon celui qu'on choisit, dans tous les calendriers
    function Jours { @(@(Win 'desk-calendar')[0].FindAll($T::Descendants, (New-Object Windows.Automation.PropertyCondition $A::ControlTypeProperty, ([Windows.Automation.ControlType]::Text))) | % { $_.Current.Name }) }
    function Semaine($quoi, $lettres, $rang) { $m = (Get-Date -Day 1).Date; $d = $m.AddDays(-(([int]$m.DayOfWeek - $rang + 7) % 7)).Day; Attendre $quoi { $n = Jours; $i = (@($n | ? { $_ -match '^[LMJVSD]$' }) -join ''); $q = @($n | ? { $_ -match '^\d+$' })[0..41]; $i.StartsWith($lettres) -and "$d" -in $q[0], $q[1] }; "Jours : $((Jours) -join ' ')" }
    function Premier($j) { foreach ($w in $A::RootElement.FindAll($T::Children, $c1)) { foreach ($e in $w.FindAll($T::Descendants, $t1)) { if ($e.Current.Name -eq "Premier jour de la semaine : $j") { $e.SetFocus(); Start-Sleep 1 <# tout en bas de la page : la faire défiler #> } } }; Click-Row "Premier jour de la semaine : $j" }
    Semaine 'la semaine commence le lundi' 'LMMJVSD' 1; Ouvrir 'look'; Premier 'Dim'; Start-Sleep 1; Shot 'SG1-premier-jour'; Fermer; Keys 0x5B 0x4D; Start-Sleep 2; Semaine 'puis le dimanche' 'DLMMJVS' 0; Shot 'SG1-dimanche'
    Click-Tile 'clock'; Start-Sleep 1; Shot 'SG1-calendrier'; Outside; Ouvrir 'look'; Premier 'Lun'; Fermer; Keys 0x5B 0x4D; Start-Sleep 1
  }
  if ($sujet -eq 'Commandes') {
    foreach ($k in '7', '×', '8', '=') { Bouton 'calc' "Touche $k"; "Touche $k : $(@(foreach ($w in $A::RootElement.FindAll($T::Children, $c1)) { foreach ($e in $w.FindAll($T::Descendants, (New-Object Windows.Automation.PropertyCondition $A::AutomationIdProperty, 'calc-show'))) { "$($w.Current.AutomationId)=$($e.Current.Name)" } }) -join ', ')" }; "Calculatrice : $(Texte 'calc-show')"; Check 'la calculatrice compte' ((Texte 'calc-show') -eq '56'); Bouton 'quick' 'Garder l''écran allumé'; Check 'un bouton rapide agit' ((State 'quick-awake') -eq 'activé'); Bouton 'quick' 'Garder l''écran allumé'
    Bouton 'modes' 'Mode Travail'; Start-Sleep 2; Shot 'SG4-mode'; Bouton 'modes' 'Mode Travail'
    $c = (@(Win 'desk-quick')[0]).Current.BoundingRectangle; Click-At ($c.X + 8) ($c.Y + 8) $true; Start-Sleep 1; Click-Row 'Modifier…'; Start-Sleep 1; Click-Row 'Verrouiller'; Start-Sleep 1; Shot 'SG4-boutons'; $k = @((Reglages).Widgets | ? { $_.Kind -eq 'quick' -and $_.Keys })[0].Keys; "Boutons : $($k -join ', ')"; Check 'les boutons rapides se choisissent' ($k.Count -in 4, 7); Outside
  }
  if ($sujet -eq 'Fichiers') {
    # Modifier un widget : ses propres applis, sans toucher à celles du dock
    function Droit($id) { $c = (@(Win "desk-$id")[0]).Current.BoundingRectangle; Click-At ($c.X + 14) ($c.Y + 14) $true; Start-Sleep 1 }
    function Du-Widget { @((Reglages).Widgets | ? { $_.Kind -eq 'apps' -and $_.Apps }) }
    $dock = @((Reglages).Favorites).Count; Droit 'apps'; Shot 'SG5-menu'; Click-Row 'Modifier…'; Start-Sleep 1; Shot 'SG5-modifier'; $n = (By-Id 'edit-app').Count; "Applis du widget : $n"; Check 'la page montre ses applis' ($n -gt 0)
    $nom = (By-Id 'edit-app')[0].Current.Name.Replace('Changer ', ''); Click-Row "Retirer $nom"; Start-Sleep 1; Check 'une appli se retire du widget' ((By-Id 'edit-app').Count -eq $n - 1 -and @((Du-Widget)[0].Apps).Count -eq $n - 1); Check 'et reste dans le dock' (@((Reglages).Favorites).Count -eq $dock)
    Click-Row 'Ajouter une appli…'; Start-Sleep 3; [Windows.Forms.SendKeys]::SendWait('notepad'); Start-Sleep 2; Shot 'SG5-choisir'; [Windows.Forms.SendKeys]::SendWait('{ENTER}'); Start-Sleep 1; Shot 'SG5-ajoutee'; $l = @((Du-Widget)[0].Apps | % { $_.Name }); "Maintenant : $($l -join ', ')"; Check 'une autre s''ajoute' ($l.Count -eq $n -and $l[-1] -like 'Notepad*')
    Click-Row 'Reprendre celles du dock'; Start-Sleep 1; Check 'celles du dock reviennent' (@(Du-Widget).Count -eq 0); Outside
    # Bloqués : ils ne bougent plus
    $av = (@(Win 'desk-trash')[0]).Current.BoundingRectangle; Droit 'trash'; Click-Row 'Bloquer les widgets'; Start-Sleep 1; Glide ([int]$av.X + 14) ([int]$av.Y + 14) ([int]$av.X - 300) ([int]$av.Y + 200); Start-Sleep 1; "Avant : $av ; après : $((@(Win 'desk-trash')[0]).Current.BoundingRectangle)"; Check 'bloqué, un widget ne bouge plus' ((@(Win 'desk-trash')[0]).Current.BoundingRectangle -eq $av); Check 'et rien ne s''ouvre' (-not (Get-Process explorer | ? { $_.MainWindowTitle -like '*Recycle*' }))
    Get-Process explorer | ? { $_.MainWindowHandle -ne 0 } | % { [void]$_.CloseMainWindow() }; Start-Sleep 1; Keys 0x5B 0x4D; Start-Sleep 1; Droit 'trash'; Shot 'SG5-bloque'; $lignes = @(foreach ($w in $A::RootElement.FindAll($T::Children, $c1)) { $w.FindAll($T::Descendants, $t1) | % { $_.Current.Name } }); Check 'ni retiré par mégarde' ($lignes -notcontains 'Retirer'); Click-Row 'Débloquer les widgets'; Start-Sleep 1; Check 'puis débloqué' (-not (Reglages).WidgetsLocked)
  }
  if ($sujet -eq 'Perso') {
    Ouvrir-Widget 'todo'; [Windows.Forms.SendKeys]::SendWait('Acheter du pain{ENTER}'); [Windows.Forms.SendKeys]::SendWait('Appeler maman{ENTER}'); Start-Sleep 1; Shot 'SG6-taches'; Outside; Ouvrir-Widget 'note'; [Windows.Forms.SendKeys]::SendWait('Penser aux billets de train'); Start-Sleep 1; Shot 'SG6-note'; Outside; Start-Sleep 1
    Bouton 'todo' 'Fait : Acheter du pain'; Bouton 'water' 'Un verre d''eau'; Bouton 'water' 'Un verre d''eau'; Start-Sleep 1; [U]::SetCursorPos(300, 1000) | Out-Null; Start-Sleep 1; Shot 'SG6-remplis'; $j = Reglages; Check 'les tâches sont gardées' (@($j.Jobs).Count -eq 2 -and $j.Jobs[0].Done -and -not $j.Jobs[1].Done); Check 'la note aussi' ($j.Note -eq 'Penser aux billets de train'); Check 'les verres sont comptés' ($j.Water -eq 2)
  }
  Outil 'widgets'; Start-Sleep 1; Click-Named-Button 'Tout retirer'; Start-Sleep 1; Fermer; Check "$sujet : tous retirés" (@($A::RootElement.FindAll($T::Children, $c1) | ? { $_.Current.AutomationId -like 'desk-*' }).Count -eq 0)
}
"Widgets essayés : $total"
Stop-Process -Id $site.Id -Force -ErrorAction SilentlyContinue
}
if ($Partie -in 0, 12) {
# 15. Capture qui défile, sur une page de 6000 pixels dans un vrai navigateur ; une bande de couleur tous les 50 pixels dit si tout est à sa place
Add-Type -AssemblyName System.Windows.Forms; Add-Type -AssemblyName System.Drawing
$cap = [Environment]::GetFolderPath('MyPictures') + '\Screenshots'; function Files { @(Get-ChildItem $cap -Filter *.png -ErrorAction SilentlyContinue | Sort-Object LastWriteTime) }
$page = "$env:TEMP\page.html"; Set-Content $page -Encoding UTF8 @'
<!doctype html><meta charset="utf-8"><title>page</title><style>body{margin:0;height:6000px;position:relative;font:16px Segoe UI}div{position:absolute;left:0;width:60px;height:50px}p{position:absolute;left:90px;margin:0;white-space:nowrap}
header{position:fixed;top:0;left:0;right:0;height:60px;background:#234;color:#fff;z-index:2;font-size:28px;padding:10px;box-sizing:border-box}button{position:fixed;right:60px;bottom:40px;width:60px;height:60px;border-radius:30px;background:#e33;z-index:2}</style>
<header>Un en-tête qui reste en haut</header><button>↑</button><script>
let h='';for(let i=0;i<120;i++){h+=`<div style="top:${i*50}px;background:rgb(${i*2},${255-i*2},128)"></div>`;if(i<50||i>76)h+=`<p style="top:${i*50+12}px">Ligne ${i} : ${(i*7919).toString(2)} ${'lorem ipsum dolor '.repeat(i%5+1)}</p>`}
document.body.insertAdjacentHTML('beforeend',h);if(location.hash=='#bas')scrollTo(0,99999);setInterval(()=>document.title='page '+innerHeight+' '+Math.round(scrollY),200)</script>
'@
$env:DOCKS_SHOW_BAR = '1'; Stop-Process $p; Start-Sleep 1; $p = Start-Process $Exe -PassThru; Start-Sleep 6; $c1 = New-Object Windows.Automation.PropertyCondition $A::ProcessIdProperty, $p.Id
$edge = @("${env:ProgramFiles(x86)}\Microsoft\Edge\Application\msedge.exe", "$env:ProgramFiles\Microsoft\Edge\Application\msedge.exe") | ? { Test-Path $_ } | Select-Object -First 1
function Page($hash) {
  Get-Process msedge -ErrorAction SilentlyContinue | Stop-Process -Force; Start-Sleep 1
  Start-Process $edge -ArgumentList "--app=file:///$($page -replace '\\', '/')$hash", '--no-first-run', '--no-default-browser-check', "--user-data-dir=$env:TEMP\edge", '--window-position=100,60', '--window-size=1200,860', '--force-device-scale-factor=1'
  $t0 = Get-Date; do { Start-Sleep -Milliseconds 300; $w = Get-Process msedge -ErrorAction SilentlyContinue | ? { $_.MainWindowTitle -match '^page (\d+) (\d+)' } | Select-Object -First 1 } until ($w -or ((Get-Date) - $t0).TotalSeconds -gt 30)
  Start-Sleep 2; $w.Refresh(); [void]($w.MainWindowTitle -match '^page (\d+) (\d+)'); "Page ouverte : fenêtre de $($Matches[1]) pixels, à $($Matches[2])" | Out-Host; [int]$Matches[1]
}
function Defiler { $script:avant = (Files).Count; [U]::SetCursorPos(300, 1000) | Out-Null; Keys 0x5B 0x10 0x53; Start-Sleep 1; Click-Tile 'snip-scroll'; Glide 130 110 1150 880 }
function Attendre-Image { $t0 = Get-Date; while ((Files).Count -eq $script:avant -and ((Get-Date) - $t0).TotalSeconds -lt 60) { Start-Sleep -Milliseconds 300 }; "Fait en $([math]::Round(((Get-Date) - $t0).TotalSeconds, 1)) s" | Out-Host; Start-Sleep 1; if ((Files).Count -gt $script:avant) { (Files)[-1].FullName } }
# Les bandes vues à gauche de l'image, de haut en bas, et leur hauteur
function Bandes($f) {
  $i = [Drawing.Bitmap]::FromFile($f); $l = New-Object Collections.ArrayList; $k = $null; $n = 0
  for ($y = 0; $y -lt $i.Height; $y++) { $c = $i.GetPixel(5, $y); $b = if ($c.B -eq 128 -and $c.R + $c.G -eq 255) { $c.R / 2 } else { -1 }; if ($b -ne $k) { if ($null -ne $k) { [void]$l.Add("$($k):$n") }; $k = $b; $n = 0 }; $n++ }
  [void]$l.Add("$($k):$n"); "Image : $($i.Width) x $($i.Height)" | Out-Host; $script:haut = $i.Height; $i.Dispose(); $l
}
function Suivies($l) { $l = @($l | ? { $_ -notlike '-1:*' }); $m = @($l | Select-Object -Skip 1 | Select-Object -SkipLast 1); $k = [int]($l[0] -split ':')[0]; foreach ($x in $m) { $k++; if ($x -ne "$($k):50") { "Écart : $x au lieu de $($k):50" | Out-Host; return $false } }; $true }

$vue = Page ''; Defiler; Start-Sleep 2; Shot 'D1-en-cours'; foreach ($i in 1..15) { if (Tile 'scroll-stop') { break }; Start-Sleep -Milliseconds 200 }; Check 'la barre montre la hauteur' ([bool](Tile 'scroll-stop')); $f = Attendre-Image; Check 'une image est enregistrée' ([bool]$f)
$l = Bandes $f; "Bandes : $($l[0..3] -join ' ') … $($l[-3..-1] -join ' ')"; Check 'toute la page est là' ([math]::Abs($haut - (770 + 6000 - $vue)) -le 2); Check 'sans trou ni doublon' (Suivies $l); Shot 'D2-rangee'
Copy-Item $f "$Out\D3-page.png"; $i = [Drawing.Image]::FromFile($f); $r = New-Object Drawing.Bitmap 260, ([int](260 * $i.Height / $i.Width)); $g = [Drawing.Graphics]::FromImage($r); $g.InterpolationMode = 'HighQualityBicubic'; $g.DrawImage($i, 0, 0, $r.Width, $r.Height); $g.Dispose(); $i.Dispose(); $r.Save("$Out\D3-page.png"); $r.Dispose()
$c = Center (@(Win 'capture') | Select-Object -Last 1); Click-At $c[0] ($c[1] - 20); $t0 = Get-Date; while (-not (Tile 'roll') -and ((Get-Date) - $t0).TotalSeconds -lt 15) { Start-Sleep -Milliseconds 200 }; Start-Sleep 2; Shot 'D4-editeur'; [U]::SetCursorPos(690, 590) | Out-Null; Start-Sleep -Milliseconds 300; [U]::SetCursorPos(700, 600) | Out-Null; Start-Sleep -Milliseconds 300; 1..10 | % { [U]::mouse_event(0x800, 0, 0, -120, [IntPtr]::Zero); Start-Sleep -Milliseconds 30 }; Start-Sleep 1; Shot 'D5-editeur-plus-bas'; $v = (Tile 'roll').GetCurrentPattern([Windows.Automation.RangeValuePattern]::Pattern).Current; "Éditeur : $($v.Value) sur $($v.Maximum)"; Check 'la molette fait défiler l''éditeur' ($v.Value -ge 1100); Keys 0x1B; Start-Sleep 1

$vue = Page '#bas'; Defiler; $f = Attendre-Image; $l = Bandes $f; "Bandes : $($l[0..3] -join ' ') … $($l[-3..-1] -join ' ')"; Check 'depuis le bas, il remonte' ([math]::Abs($haut - (770 + 6000 - $vue)) -le 2); Check 'sans trou ni doublon non plus' (Suivies $l)
# S'arrêter : en bougeant la souris on garde, avec Échap on annule ; et là où rien ne défile, il le dit
$vue = Page ''; Defiler; Start-Sleep 3; [U]::SetCursorPos(900, 300) | Out-Null; $f = Attendre-Image; $l = Bandes $f; Check 'bouger la souris arrête, en gardant le début' ($haut -gt 800 -and $haut -lt 5000 -and (Suivies $l))
$vue = Page ''; Defiler; Start-Sleep 3; Keys 0x1B; Start-Sleep 3; Check 'Échap annule' ((Files).Count -eq $avant -and -not (Tile 'scroll-stop')); Get-Process msedge -ErrorAction SilentlyContinue | Stop-Process -Force; Start-Sleep 1
Defiler; $f = Attendre-Image; Check 'rien à faire défiler : il le dit' (Wait-Toast 'Rien à faire défiler*'); [void](Bandes $f); Check 'et garde ce qu''on voit' ($haut -eq 770)
Remove-Item Env:DOCKS_SHOW_BAR
}
if ($Partie -in 0, 11) {
# 14. Recherche façon Spotlight
Add-Type -AssemblyName System.Windows.Forms; $CB = [Windows.Forms.Clipboard]
function By-Id($id) { @(foreach ($w in $A::RootElement.FindAll($T::Children, $c1)) { foreach ($e in $w.FindAll($T::Descendants, (New-Object Windows.Automation.PropertyCondition $A::AutomationIdProperty, $id))) { $e } }) }
function Noms($id) { @(By-Id $id | % { $_.Current.Name }) }
function Attendre($quoi, $test) { $t0 = Get-Date; while (-not (& $test) -and ((Get-Date) - $t0).TotalSeconds -lt 12) { Start-Sleep -Milliseconds 200 }; "  ($([int]((Get-Date) - $t0).TotalMilliseconds) ms)"; Check $quoi ([bool](& $test)) }
function Ecrire($s) { [Windows.Forms.SendKeys]::SendWait($s); Start-Sleep -Milliseconds 300 }
$docs = [Environment]::GetFolderPath('MyDocuments'); New-Item -ItemType Directory -Force "$docs\Maison\Travaux" | Out-Null; Set-Content "$docs\Maison\Travaux\Devis été cuisine.txt" 'Devis'; Set-Content "$docs\Devis garage.txt" 'Devis'
"Index de Windows : $((Get-Service WSearch -ErrorAction SilentlyContinue).Status)"
[U]::SetCursorPos(300, 1000) | Out-Null; Keys 0x12 0x20; foreach ($i in 1..30) { if (Tile 'find') { break }; Start-Sleep -Milliseconds 200 }; Check 'Alt + Espace ouvre la recherche' ([bool](Tile 'find')); Shot 'S1-recherche'; $b = (Tile 'find').Current.BoundingRectangle; "Champ : $b"; Check 'au milieu de l''écran' ([math]::Abs($b.X + $b.Width / 2 - 930) -lt 60)
Keys 0x12 0x20; Check 'et la referme' (-not (Tile 'find')); Keys 0x12 0x20; Keys 0x1B; Check 'Échap aussi' (-not (Tile 'find'))
Keys 0x12 0x20; Ecrire 'notep'; Attendre 'une application' { (Noms 'find-app') -contains 'Notepad' }; Start-Sleep 2; Shot 'S2-application'; $n = @(Get-Process notepad).Count; Keys 0x0D; Start-Sleep 2; Check 'Entrée l''ouvre' (@(Get-Process notepad).Count -eq $n + 1); Check 'la recherche se ferme' (-not (Tile 'find'))
Keys 0x12 0x20; Ecrire '1250*3'; Attendre 'un calcul' { (Noms 'find-sum') -eq '= 3 750' }; Shot 'S3-calcul'; Keys 0x0D; Start-Sleep 1; Check 'Entrée copie le résultat' ($CB::GetText() -eq '3750')
function By-Name($n) { foreach ($w in $A::RootElement.FindAll($T::Children, $c1)) { $e = $w.FindFirst($T::Descendants, (New-Object Windows.Automation.PropertyCondition $A::NameProperty, $n)); if ($e) { return $e } } }
# Trier par genre, et la suite en gris
Keys 0x12 0x20; Check 'rien d''écrit : pas de barre' (-not (Tile 'find-in-Applis')); Ecrire 'notep'; Attendre 'la suite se montre' { (Noms 'find-ghost') -like 'Notepad*' }; Shot 'S3G-suite'; Check 'les genres aussi' ([bool](Tile 'find-in-Applis')); Keys 0x27; Start-Sleep 1; $ecrit = (Tile 'find').GetCurrentPattern([Windows.Automation.ValuePattern]::Pattern).Current.Value; "Complété : $ecrit"; Check 'la flèche droite complète' ($ecrit -eq 'Notepad'); Keys 0x1B; Start-Sleep 1; if (Tile 'find') { Keys 0x1B }
Keys 0x12 0x20; Ecrire 'devis'; Attendre 'tout, d''abord' { (By-Id 'find-file').Count -eq 2 -and (By-Id 'find-web').Count -ge 1 }; Shot 'S3H-tout'; Keys 0x09; Keys 0x09; Attendre 'Tab deux fois : les fichiers seulement' { (State 'find-in-Fichiers') -eq 'activé' -and (By-Id 'find-file').Count -eq 2 -and -not (By-Id 'find-web').Count }; Shot 'S3I-fichiers'
Click-Tile 'find-in-Web'; Attendre 'un clic : le web' { (By-Id 'find-web').Count -eq 5 -and -not (By-Id 'find-file').Count }; Shot 'S3J-web'; Keys 0x10 0x09; Attendre 'Maj + Tab revient' { (State 'find-in-Actions') -eq 'activé' }; Shot 'S3K-actions'; Keys 0x1B; Start-Sleep 1; if (Tile 'find') { Keys 0x1B }
Keys 0x12 0x20; Ecrire 'dictee'; Attendre 'la dictée' { (Noms 'find-do') -contains 'Dictée' }; Keys 0x1B; Keys 0x12 0x20; Ecrire 'airdrop'; Attendre 'le partage' { (Noms 'find-do') -contains 'Partage avec le téléphone' }; Keys 0x1B; Start-Sleep 1
# Conversions
Keys 0x12 0x20; Ecrire '5 km en miles'; Attendre 'une conversion' { (Noms 'find-unit') -eq '= 3,1069 miles' }; Shot 'S3A-conversion'; Keys 0x0D; Start-Sleep 1; Check 'Entrée copie le nombre' ($CB::GetText() -eq '3,1069')
Keys 0x12 0x20; Ecrire '20 $ en euros'; Attendre 'une monnaie, taux arrivés après coup' { (Noms 'find-unit') -eq '= 18,18 €' }; Shot 'S3B-monnaie'; Keys 0x1B; Check 'les taux sont gardés' (Test-Path "$env:APPDATA\Docks\taux.xml")
Keys 0x12 0x20; Ecrire '20 livres'; Attendre 'sans dire vers quoi' { (Noms 'find-unit') -eq '= 9,0718 kg' }; Keys 0x1B
try { $r = Invoke-WebRequest 'https://www.ecb.europa.eu/stats/eurofxref/eurofxref-daily.xml' -UseBasicParsing -TimeoutSec 20; $v = $mb.Assembly.GetType('Docks.Rates').GetMethod('Parse', [Reflection.BindingFlags]'NonPublic, Static').Invoke($null, @([string]$r.Content)); "Vrais taux : $($v.Item2.ToString('yyyy-MM-dd')), $($v.Item1.Count) monnaies, 1 € = $($v.Item1['USD']) $"; Check 'les vrais taux se lisent' ($v.Item1.Count -gt 20 -and $v.Item1['USD'] -gt .5) } catch { "Vrais taux non essayés : $_" }
# Commandes
Keys 0x12 0x20; Ecrire 'luminosite 40'; Attendre 'une commande' { (Noms 'find-do') -eq 'Luminosité à 40 %' }; Shot 'S3C-commande'; Check 'elle est en premier' (@(By-Id 'find-do')[0].Current.ItemStatus -eq 'choisi'); Keys 0x0D; Start-Sleep 3; Shot 'S3D-luminosite'; Check 'Entrée la fait' ((Get-Content $env:DOCKS_ECRAN) -eq '40')
$cle = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize'; function Clair { (Get-ItemProperty $cle -ErrorAction SilentlyContinue).AppsUseLightTheme }; $c0 = Clair; $autre = if ($c0 -eq 0) { 'clair' } else { 'sombre' }
Keys 0x12 0x20; Ecrire "mode $autre"; Attendre 'mode sombre ou clair' { (Noms 'find-do') -eq "Mode $autre" }; Keys 0x0D; Start-Sleep 3; "Thème : $c0 puis $(Clair)"; Check 'le thème change' ((Clair) -ne $c0); Keys 0x12 0x20; $retour = if ($autre -eq 'clair') { 'sombre' } else { 'clair' }; Ecrire "mode $retour"; Start-Sleep 2; Shot 'S3E-autre-theme'; Keys 0x0D; Start-Sleep 3; Check 'et revient' ((Clair) -eq $c0)
Keys 0x12 0x20; Ecrire 'mode j'; Attendre 'le début suffit' { (Noms 'find-do') -eq 'Mode Jeu' }; Keys 0x1B
Keys 0x12 0x20; Ecrire 'wifi off'; Start-Sleep 2; "Wi-Fi sur cette machine : $((Noms 'find-do') -join ', ')"; Check 'pas de Wi-Fi : rien n''est proposé' (-not (Noms 'find-do')); Keys 0x1B
Keys 0x12 0x20; Ecrire 'vol 30'; Attendre 'le son' { (Noms 'find-do') -eq 'Volume à 30 %' }; Keys 0x1B
Keys 0x12 0x20; Ecrire 'eteindre'; Attendre 'éteindre' { (Noms 'find-do') -eq 'Éteindre le PC…' }; Keys 0x0D; Start-Sleep 2; Shot 'S3F-eteindre'; Check 'demande d''abord' ([bool](By-Name 'Éteindre le PC ?')); Keys 0x1B; Start-Sleep 1; Check 'Échap annule' (-not (By-Name 'Éteindre le PC ?'))
Keys 0x12 0x20; Ecrire 'devis'; Attendre 'des fichiers' { (By-Id 'find-file').Count -eq 2 }; Shot 'S4-fichiers'; "Trouvés : $((Noms 'find-file') -join ', ')"; Ecrire ' cui'; Attendre 'chaque mot affine' { (By-Id 'find-file').Count -eq 1 }
Keys 0x28; Check 'la flèche passe au suivant' (@(By-Id 'find-web')[0].Current.ItemStatus -eq 'choisi'); Keys 0x26; Keys 0x0D; Start-Sleep 3; Check 'le fichier s''ouvre' ([bool](Get-Process notepad | ? { $_.MainWindowTitle -like 'Devis*cuisine*' }))
Keys 0x12 0x20; Ecrire 'ete'; Attendre 'sans les accents' { (Noms 'find-file') -like '*été cuisine*' }; Keys 0x1B
# Les réglages du dock, ceux de Windows, et ce qui a été copié
Keys 0x12 0x20; Ecrire 'premier jour'; Attendre 'un réglage du dock' { (Noms 'find-set') -contains 'Premier jour de la semaine' }; Shot 'S4A-reglage-dock'; Keys 0x0D; Start-Sleep -Milliseconds 900; Shot 'S4B-ligne-eclairee'; Start-Sleep 1; Check 'la bonne rubrique s''ouvre' ((Tile 'set-title').Current.Name -eq 'Apparence'); Keys 0x1B; Start-Sleep 1
Ouvrir 'look'; (Tile 'set-find').SetFocus(); Start-Sleep -Milliseconds 300; Ecrire 'loupe'; Start-Sleep 1; Shot 'S4BA-champ-reglages'; Check 'le champ des Réglages trouve par un mot voisin' ((Noms 'set-hit') -contains 'Agrandissement au survol'); Keys 0x1B; Start-Sleep 1; Check 'Échap vide le champ d''abord' ((Tile 'set-title') -and -not (Noms 'set-hit')); Ecrire 'epingl'; Start-Sleep 1; Keys 0x0D; Start-Sleep 1; Check 'Entrée ouvre le premier' ((Tile 'set-title').Current.Name -eq 'Docks principaux'); Fermer; Start-Sleep 1
Keys 0x12 0x20; Ecrire 'wifi'; Attendre 'un réglage de Windows, sans le trait d''union' { (Noms 'find-win') -contains 'Wi-Fi' }; Keys 0x1B
Keys 0x12 0x20; Ecrire 'fond ecran'; Attendre 'par un mot voisin, sans accent' { (Noms 'find-win') -contains 'Arrière-plan du bureau' }; Shot 'S4C-reglage-windows'; Keys 0x1B
$CB::SetText("Première ligne`r`nLe code du portail est tulipe bleue`r`nFin"); Start-Sleep 2; $CB::SetText('autre chose'); Start-Sleep 2; Keys 0x12 0x20; Ecrire 'tulipe'; Attendre 'ce qui a été copié, à la bonne ligne' { (Noms 'find-clip') -contains 'Le code du portail est tulipe bleue' }; Shot 'S4D-copie'; Keys 0x0D; Start-Sleep 2; Check 'Entrée la remet dans le presse-papiers' ($CB::GetText() -like '*tulipe bleue*')
# Et avec l'index de Windows, s'il existe sur cette machine
if (Get-Service WSearch -ErrorAction SilentlyContinue) {
  try { Set-Service WSearch -StartupType Manual; Start-Service WSearch; Start-Sleep 5 } catch { "Index : $_" }
  $n = try { $k = New-Object Data.OleDb.OleDbConnection "Provider=Search.CollatorDSO;Extended Properties='Application=Windows'"; $k.Open(); $q = $k.CreateCommand(); $q.CommandText = "SELECT TOP 40 System.ItemPathDisplay FROM SystemIndex WHERE SCOPE='file:' AND CONTAINS(System.FileName, '`"devis*`"') ORDER BY System.DateModified DESC"; $r = $q.ExecuteReader(); $i = 0; while ($r.Read()) { $i++ }; $i } catch { "erreur : $_" }
  "Index de Windows : $((Get-Service WSearch).Status), réponses : $n"; Keys 0x12 0x20; Ecrire 'devis'; Attendre 'des fichiers, index en marche' { (By-Id 'find-file').Count -eq 2 }; Keys 0x1B
}
Ouvrir 'keys'; $e = foreach ($w in $A::RootElement.FindAll($T::Children, $c1)) { $w.FindAll($T::Descendants, $t1) | ? { $_.Current.Name -like 'Recherche :*' } }; "Réglage : $($e.Current.Name)"; Check 'réglable' ($e.Current.Name -eq 'Recherche : Alt + Espace'); $e.SetFocus(); Start-Sleep 1; Shot 'S5-reglage'; Fermer

# Les applications les plus utilisées passent devant
function Chercher($mots) { if (-not (Tile 'find')) { Keys 0x12 0x20 }; Ecrire $mots; Start-Sleep 2; @(Noms 'find-app') }
$l1 = Chercher 'c'; "Avant : $($l1 -join ', ')"; Shot 'SU1-avant'; $choix = $l1[-1]; Keys 0x1B
foreach ($i in 1..3) { [void](Chercher 'c'); $j = [array]::IndexOf(@(Noms 'find-app'), $choix); if ($j -gt 0) { 1..$j | % { Keys 0x28 } }; Keys 0x0D; Start-Sleep 3 }
$l2 = Chercher 'c'; "Après trois ouvertures de $choix : $($l2 -join ', ')"; Shot 'SU2-apres'; Check 'la plus utilisée est en premier' ($l1.Count -gt 1 -and $l2[0] -eq $choix); Keys 0x1B
$u = (Get-Content "$env:APPDATA\Docks\settings.json" -Raw -Encoding UTF8 | ConvertFrom-Json).Used; "Usage : $($u | ConvertTo-Json -Compress)"; Check 'le temps passé devant est compté' (@($u.PSObject.Properties | ? { $_.Name -like '*.exe' }).Count -gt 0 -or @($u | ? { $_.Key -like '*.exe' }).Count -gt 0)
Get-Content "$env:APPDATA\Docks\docks.log" -Encoding UTF8 -ErrorAction SilentlyContinue
}
if ($Partie -in 0, 3) {
# 5. Notification, puis un faux jeu : fenêtre sans bord qui couvre tout l'écran
$go = "$env:TEMP\jeu.txt"; Remove-Item $go -ErrorAction SilentlyContinue
function Jeu { Start-Process powershell -PassThru -WindowStyle Hidden -ArgumentList '-NoProfile', '-Command', "Add-Type -AssemblyName System.Windows.Forms; while (-not (Test-Path '$go')) { Start-Sleep -Milliseconds 100 }; `$f = New-Object Windows.Forms.Form; `$f.FormBorderStyle = 'None'; `$f.StartPosition = 'Manual'; `$f.Bounds = [Windows.Forms.Screen]::PrimaryScreen.Bounds; `$f.BackColor = 'DarkGreen'; `$f.TopMost = `$true; `$t = New-Object Windows.Forms.Timer; `$t.Interval = 200; `$t.Add_Tick({ if (-not (Test-Path '$go')) { `$f.Close() } }); `$t.Start(); [void]`$f.ShowDialog()" }
Add-Type 'using System; using System.Runtime.InteropServices; public static class Fg { [DllImport("user32")] public static extern IntPtr GetForegroundWindow(); [DllImport("user32")] public static extern uint GetWindowThreadProcessId(IntPtr h, out uint p); public static uint Pid() { uint p; GetWindowThreadProcessId(GetForegroundWindow(), out p); return p; } }'
# Lance la partie : attend que le jeu couvre l'écran, puis clique dedans pour qu'il passe au premier plan.
function Jouer($g) { Set-Content $go 1; $t0 = Get-Date; do { Start-Sleep -Milliseconds 100; $g.Refresh(); $ouvert = $g.MainWindowHandle -ne 0 } until ($ouvert -or ((Get-Date) - $t0).TotalSeconds -gt 15); "Jeu ouvert en $([int]((Get-Date) - $t0).TotalMilliseconds) ms" | Out-Host; Click-At 700 500; Check 'le jeu est au premier plan' ([Fg]::Pid() -eq $g.Id) | Out-Host }
$jeu = Jeu
Start-Sleep 3; Ouvrir 'look'; Shot 'S18-reglages'
Check 'pas de notification au départ' (-not (Toast-On))
Click-Tile 'set-notifs'; Start-Sleep 1; Click-Row 'Voir un exemple*'; [U]::SetCursorPos(300, 500) | Out-Null; Start-Sleep 1; Check 'la notification s''affiche' (Toast-On); Shot '19-notification'
Fermer; Outside; Start-Sleep 1; Check 'elle reste quand on clique ailleurs' (Toast-On); Shot '20-notification-seule'
Jouer $jeu; Start-Sleep 1; Shot '21-en-jeu'
Check 'en jeu : pas de notification' (-not (Toast-On)); Check 'en jeu : pas de dock' (-not (Tile 'settings'))
Remove-Item $go; Start-Sleep 3; Check 'après le jeu : le dock revient' ([bool](Tile 'settings'))
foreach ($i in 1..5) {
  $jeu = Jeu; Start-Sleep 2; Jouer $jeu; $t0 = Get-Date; while ((Tile 'settings') -and ((Get-Date) - $t0).TotalSeconds -lt 6) { Start-Sleep -Milliseconds 50 }
  $ms = [int]((Get-Date) - $t0).TotalMilliseconds; "Partie $i : dock caché $ms ms après le clic (plus 700)"; Check "partie $i : le dock se cache vite" ($ms -lt 1500)
  Remove-Item $go; $t0 = Get-Date; while (-not (Tile 'settings') -and ((Get-Date) - $t0).TotalSeconds -lt 8) { Start-Sleep -Milliseconds 100 }; Check "partie $i : il revient" ([bool](Tile 'settings'))
}
Ouvrir 'notifs'; Click-Row 'Voir un exemple*'; Fermer; Start-Sleep 1; $w = @(Win 'notif')[0]; $q = $w.Current.BoundingRectangle; [Slide]::Watch([IntPtr]$w.Current.NativeWindowHandle); $x0 = [int]($q.X + 120); $y0 = [int]($q.Y + $q.Height / 2)
Glide $x0 $y0 ($x0 + 50) $y0; Start-Sleep 1; Check 'notification à peine poussée : elle revient' ((Toast-On) -and [Slide]::Far -gt $q.X + 30 -and [math]::Abs(@(Win 'notif')[0].Current.BoundingRectangle.X - $q.X) -le 1)
Glide $x0 $y0 ($x0 + 180) $y0 '2A-pousser-notification'; Start-Sleep 1; "Notification poussée : de $($q.X) à $([Slide]::Far)"; Check 'poussée plus loin, elle glisse dehors' ([Slide]::Gone -and -not (Toast-On) -and [Slide]::Far -gt $q.X + 200)
Ouvrir 'notifs'; Click-Row 'Voir un exemple*'; Fermer; [U]::SetCursorPos(300, 500) | Out-Null; Start-Sleep 10; Check 'la notification s''en va seule' (-not (Toast-On))
# Durée choisie : courte, puis longue
Check 'les captures partent après 20 s, sauf autre choix' ((Get-Content "$env:APPDATA\Docks\settings.json" -Raw -Encoding UTF8 | ConvertFrom-Json).ShotTime -eq 20)
Ouvrir 'notifs'; Regler 'Durée d''affichage' 2; Shot 'S1G-duree-notifications'; Click-Row 'Voir un exemple*'; Fermer; [U]::SetCursorPos(300, 500) | Out-Null; Start-Sleep 3; Check 'réglée sur 2 s, elle part vite' (-not (Toast-On))
Ouvrir 'notifs'; Regler 'Durée d''affichage' 20; Click-Row 'Voir un exemple*'; Fermer; [U]::SetCursorPos(300, 500) | Out-Null; Start-Sleep 9; Check 'réglée sur 20 s, elle reste' (Toast-On); Ouvrir 'notifs'; Regler 'Durée d''affichage' 8; Fermer; Start-Sleep 12

# Pendant un jeu, la touche Windows fait venir le dock avec le menu Démarrer
$jeu = Jeu; Start-Sleep 2; Jouer $jeu; Start-Sleep 2; Check 'le dock est caché par le jeu' (-not (Tile 'settings'))
Keys 0x5B; Start-Sleep 2; Shot 'S6-touche-windows'; Check 'touche Windows : le dock vient sur le jeu' ([bool](Tile 'settings')); Keys 0x5B; Start-Sleep 2; Check 'et repart avec le menu Démarrer' (-not (Tile 'settings'))
Keys 0x5B; Start-Sleep 2; $c = Center (Tile 'settings'); Click-At $c[0] $c[1]; Start-Sleep 2; Shot 'S7-panneau-en-jeu'; Check 'on peut s''en servir' ([bool](Tile 'cc-net')); Click-At 300 600; Start-Sleep 3; Check 'un clic dans le jeu le renvoie' (-not (Tile 'settings')); Shot 'S8-retour-au-jeu'
Remove-Item $go; Start-Sleep 3; Check 'et il revient après la partie' ([bool](Tile 'settings'))

# 5 bis. Raccourci clavier
Keys 0x11 0x12 0x44; Check 'Ctrl + Alt + D ouvre Paramètres' ([bool](Tile 'cc-net')); Keys 0x11 0x12 0x44; Check 'et le referme' (-not (Tile 'cc-net'))
Ouvrir 'keys'; Click-Row 'Raccourci Paramètres*'; Keys 0x11 0x12 0x4B; Shot 'S22-raccourci'; Fermer
Keys 0x11 0x12 0x44; Check 'l''ancien raccourci ne fait plus rien' (-not (Tile 'cc-net')); Keys 0x11 0x12 0x4B; Check 'le nouveau raccourci marche' ([bool](Tile 'cc-net')); Outside

# 5 ter. Musique : un faux lecteur annonce un titre à Windows
$lect = Lecteur
Start-Sleep 6; Click-Tile 'settings'; Start-Sleep 3; [U]::SetCursorPos(300, 500) | Out-Null; Start-Sleep 1; Shot '23-musique'
$c2 = New-Object Windows.Automation.PropertyCondition $A::NameProperty, 'Un titre de chanson assez long'
function Titre { foreach ($w in $A::RootElement.FindAll($T::Children, $c1)) { $e = $w.FindFirst($T::Descendants, $c2); if ($e) { return $e.Current.BoundingRectangle } } }
$r = Titre; Presse ($r.X + 20) ($r.Y - 30) 'milieu'; Check 'clic molette sur la pochette des Paramètres : pause' ((Boutons) -eq 'Pause'); Start-Sleep 2; $r = Titre; Presse ($r.X + 20) ($r.Y - 30) 'milieu'; Check 'encore : lecture' ((Boutons) -eq 'Play'); $r = Titre; Presse ($r.X + 20) ($r.Y - 30) 2; Check 'bouton de côté : titre suivant' ((Boutons) -eq 'Next'); Presse ($r.X + 20) ($r.Y - 30) 1; Check 'l''autre : titre précédent' ((Boutons) -eq 'Previous')
Check 'le titre en cours est dans le panneau' ([bool]($A::RootElement.FindAll($T::Children, $c1) | ? { $_.FindFirst($T::Descendants, $c2) }))
Outside; Check 'pas dans le dock au départ' (-not (Tile 'music'))
Ouvrir 'music'; Click-Row 'Dans le dock'; Start-Sleep 1; Shot 'S53-musique-choix'; Fermer; Start-Sleep 2
Check 'la musique est dans le dock' ([bool](Tile 'music')); Click-Tile 'settings'; Start-Sleep 2; Check 'et plus dans Paramètres' (-not ($A::RootElement.FindAll($T::Children, $c1) | ? { $_.FindFirst($T::Descendants, $c2) })); Outside
foreach ($b in 'milieu', 'milieu', 2, 1) { [U]::SetCursorPos(300, 500) | Out-Null; Start-Sleep 2; $c = Center (Tile 'music'); Presse $c[0] $c[1] $b }; Check 'mêmes raccourcis sur la pochette du dock' ((Boutons) -eq 'Pause Play Next Previous')
Click-Tile 'music'; Start-Sleep 2; [U]::SetCursorPos(300, 500) | Out-Null; Start-Sleep 1; Shot '54-musique-dock'; Check 'le lecteur s''ouvre' ([bool]($A::RootElement.FindAll($T::Children, $c1) | ? { $_.FindFirst($T::Descendants, $c2) }))
Outside; Outil 'widgets'; Start-Sleep 1; Click-Tile 'widgets-Commandes'; Click-Tile 'widget-music-big'; Click-Tile 'widget-music'; Fermer; Keys 0x5B 0x44; Start-Sleep 3; [U]::SetCursorPos(300, 1000) | Out-Null; Start-Sleep 1; Shot 'S0-widget-musique'
$w = @(Win 'desk-music') | ? { $_.Current.BoundingRectangle.Width -gt 300 }; $r = $w.Current.BoundingRectangle; Presse ($r.X + 60) ($r.Y + $r.Height / 2) 'milieu'; Start-Sleep 2; $r = (@(Win 'desk-music') | ? { $_.Current.BoundingRectangle.Width -lt 300 }).Current.BoundingRectangle; Presse ($r.X + 60) ($r.Y + 40) 'milieu'; Check 'et sur les deux widgets' ((Boutons) -eq 'Pause Play'); Start-Sleep 2; $w = @(Win 'desk-music') | ? { $_.Current.BoundingRectangle.Width -gt 300 }; Check 'le widget Musique a ses boutons' ([bool]($w.FindFirst($T::Descendants, (New-Object Windows.Automation.PropertyCondition $A::NameProperty, 'Suivant')))); Outil 'widgets'; Start-Sleep 1; Click-Tile 'widget-music-big'; Click-Tile 'widget-music'; Start-Sleep 1; Fermer; Check 'un deuxième clic le retire' (@(Win 'desk-music').Count -eq 0); Keys 0x5B 0x44; Start-Sleep 1; Click-Tile 'music'; Start-Sleep 1
Set-Content "$env:TEMP\pause" 1; Start-Sleep 3; Shot '55-musique-pause'; Outside
Outside; Stop-Process $lect; Start-Sleep 2; Click-Tile 'settings'; Start-Sleep 2
Check 'sans musique, la carte disparaît' (-not ($A::RootElement.FindAll($T::Children, $c1) | ? { $_.FindFirst($T::Descendants, $c2) })); Check 'et la pochette quitte le dock' (-not (Tile 'music')); Outside

# 5 quater. Téléchargements
$dl = "$env:USERPROFILE\Downloads"; New-Item -ItemType Directory -Force $dl | Out-Null
Set-Content "$dl\copie.txt" 'x'; Start-Sleep 11; Check 'un fichier copié ne prévient pas' (-not (Toast-On))
Set-Content "$dl\film.mp4.crdownload" 'xx'; Start-Sleep 5; Check 'rien pendant le téléchargement' (-not (Toast-On)); Rename-Item "$dl\film.mp4.crdownload" 'film.mp4'
Check 'téléchargement terminé' (Wait-Toast 'Téléchargement terminé*film.mp4'); Start-Sleep 1; Shot '24-telechargement'; Start-Sleep 9

# 5 quinquies. Mise à jour en un clic, sur une copie du dock
if ($Maj) {
  Ouvrir 'update'; Shot 'S88-maj'; Click-Tile 'set-check'; Check 'pas de version plus récente' (Wait-Toast 'Docks est à jour*'); Fermer
  Stop-Process $p; Start-Sleep 1; $dir = "$env:LOCALAPPDATA\essai-maj"; New-Item -ItemType Directory -Force $dir | Out-Null; Copy-Item $Exe "$dir\Docks.exe"
  Set-ItemProperty $run Docks "`"$Exe`"" # activé autrefois depuis une autre copie
  $p = Start-Process "$dir\Docks.exe" -PassThru; Start-Sleep 8; $c1 = New-Object Windows.Automation.PropertyCondition $A::ProcessIdProperty, $p.Id
  Compress-Archive (Resolve-Path $Maj) "$env:TEMP\Docks.zip" -Force; Move-Item "$env:TEMP\Docks.zip" "$dl\Docks (1).zip"
  Check 'nouvelle version repérée' (Wait-Toast 'Nouvelle version*99.0.0*'); Start-Sleep 1; Shot '25-mise-a-jour'
  $e = $A::RootElement.FindFirst($T::Children, (New-Object Windows.Automation.AndCondition $c1, (New-Object Windows.Automation.PropertyCondition $A::AutomationIdProperty, 'notif'))); $c = Center $e; Click-At $c[0] $c[1]
  Start-Sleep 7; Check 'l''ancienne version s''est fermée' $p.HasExited
  $p = Get-Process Docks | Select-Object -First 1; $c1 = New-Object Windows.Automation.PropertyCondition $A::ProcessIdProperty, $p.Id
  Check 'la version 99 tourne, à la même place' ($p.Path -eq "$dir\Docks.exe" -and $p.MainModule.FileVersionInfo.FileVersion -like '99.0.0*'); Check 'le dock est revenu' ([bool](Tile 'settings')); Shot '26-apres-mise-a-jour'
  Check 'plus aucun reste' (-not (Test-Path "$dir\Docks.exe.old") -and -not (Test-Path "$env:APPDATA\Docks\maj"))
  # Au redémarrage du PC : la bonne version et les mêmes réglages
  $at = Get-ItemProperty 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Explorer\Serialize'; Check 'sans attente à l''ouverture de session' ($at.StartupDelayInMSec -eq 0 -and $at.WaitForIdleState -eq 0)
  Check 'Windows lancera la version à jour' ((Get-ItemProperty $run).Docks -eq "`"$dir\Docks.exe`"")
  function Relancer($quoi) { Stop-Process -Name Docks -ErrorAction SilentlyContinue; Start-Sleep 1; Start-Process $quoi; Start-Sleep 7; $script:p = Get-Process Docks | Select-Object -First 1; $script:c1 = New-Object Windows.Automation.PropertyCondition $A::ProcessIdProperty, $script:p.Id; "Lancé : $quoi ; tourne : $($script:p.Path), $(@(Get-Process Docks).Count) fois" | Out-Host }
  Relancer $Exe; Check 'une ancienne copie laisse la place à la version à jour' ($p.Path -eq "$dir\Docks.exe" -and (Tile 'settings')); Check 'et ne reprend pas le démarrage' ((Get-ItemProperty $run).Docks -eq "`"$dir\Docks.exe`"")
  $sf = "$env:APPDATA\Docks\settings.json"; $j = Get-Content $sf -Raw -Encoding UTF8 | ConvertFrom-Json; $j.IconSize = 61; $j.Hidden = @($j.Hidden) + 'lyrics' + 'time' <# avec trop de cases, elles rétrécissent pour tenir #>; $j | ConvertTo-Json -Depth 9 | Set-Content "$sf.avant" -Encoding UTF8
  Set-Content $sf '{"IconSize":3'; Relancer "$dir\Docks.exe"; "Case : $((Tile 'settings').Current.BoundingRectangle)"; Check 'réglages coupés en plein enregistrement : ceux d''avant reviennent' ((Tile 'settings').Current.BoundingRectangle.Width -ge 55)
  Remove-Item $sf; Relancer "$dir\Docks.exe"; Check 'réglages disparus : pareil' ((Tile 'settings').Current.BoundingRectangle.Width -ge 55)
  # Ouvert depuis le zip : s'installe à une place fixe
  Stop-Process -Name Docks; Start-Sleep 1; Remove-Item 'HKCU:\Software\Docks' -Recurse; Remove-Item $dir -Recurse; $z = "$env:USERPROFILE\AppData\Local\Temp\Temp1_Docks.zip"; New-Item -ItemType Directory -Force $z | Out-Null; Copy-Item $Exe "$z\Docks.exe"
  $fixe = "$env:LOCALAPPDATA\Programs\Docks\Docks.exe"; Relancer "$z\Docks.exe"; Check 'depuis le zip : tourne à une place fixe' ($p.Path -eq $fixe -and (Tile 'settings')); Check 'et Windows la lancera' ((Get-ItemProperty $run).Docks -eq "`"$fixe`"")
  $lien = "$env:APPDATA\Microsoft\Windows\Start Menu\Programs\Docks.lnk"; Check 'et le menu Démarrer aussi' ((Test-Path $lien) -and (New-Object -ComObject WScript.Shell).CreateShortcut($lien).TargetPath -eq $fixe)
  # La 1.9 lancée par erreur efface du fichier les réglages qu'elle ne connaît pas : ils reviennent
  function Comme-La-19($copie) {
    Stop-Process -Name Docks; Start-Sleep 1; $j = Get-Content $sf -Raw -Encoding UTF8 | ConvertFrom-Json; $j.ToastTime = 15; $j.IconSize = 57; $j | ConvertTo-Json -Depth 9 | Set-Content $copie -Encoding UTF8
    foreach ($n in 'ToastTime', 'MainSize', 'MainGap', 'Files', 'FilesKey', 'Widgets', 'Order', 'MacFolders', 'Badges') { $j.PSObject.Properties.Remove($n) }; $j.IconSize = 40; $j | ConvertTo-Json -Depth 9 | Set-Content $sf -Encoding UTF8
  }
  $garde = "$env:APPDATA\Docks\settings.garde.json"; Comme-La-19 $garde; Relancer $fixe; $j = Get-Content $sf -Raw -Encoding UTF8 | ConvertFrom-Json; Check 'une ancienne version a effacé des réglages : ils reviennent' ($j.ToastTime -eq 15 -and $j.IconSize -eq 57)
  Comme-La-19 "$sf.avant"; Remove-Item $garde; Relancer $fixe; $j = Get-Content $sf -Raw -Encoding UTF8 | ConvertFrom-Json; Check 'pareil la toute première fois' ($j.ToastTime -eq 15 -and $j.IconSize -eq 57)
  # Mise à jour d'une copie ouverte depuis le zip : elle s'installe à la place fixe
  Stop-Process -Name Docks; Start-Sleep 1; Remove-Item 'HKCU:\Software\Docks' -Recurse; Remove-Item (Split-Path $fixe) -Recurse; Start-Process "$z\Docks.exe" '--updated'; Start-Sleep 9; $p = Get-Process Docks | Select-Object -First 1; $c1 = New-Object Windows.Automation.PropertyCondition $A::ProcessIdProperty, $p.Id
  Check 'mise à jour depuis le zip : tourne à la place fixe' ($p.Path -eq $fixe -and (Tile 'settings')); Check 'et sera la bonne la prochaine fois' ((Get-ItemProperty 'HKCU:\Software\Docks').Exe -eq $fixe)
  if ($Essai) {
    # De la version normale à celle d'essai, et tous les chemins du retour
    $env:DOCKS_ESSAI_FICHIER = (Resolve-Path $Essai).Path; $secours = "$env:APPDATA\Microsoft\Windows\Start Menu\Programs\Docks, version normale.lnk"; $cote = "$env:APPDATA\Docks\normale.exe"
    function Numero { $script:p.MainModule.FileVersionInfo.FileVersion }
    function Rejoindre($vieux) { foreach ($i in 1..60) { $n = Get-Process Docks -ErrorAction SilentlyContinue | ? { $_.Id -ne $vieux } | Select-Object -First 1; if ($n) { break }; Start-Sleep -Milliseconds 500 }; $script:dits = @(); $t0 = Get-Date; while (((Get-Date) - $t0).TotalSeconds -lt 9) { $n = Get-Process Docks -ErrorAction SilentlyContinue | Select-Object -First 1; if ($n) { $script:p = $n; $script:c1 = New-Object Windows.Automation.PropertyCondition $A::ProcessIdProperty, $n.Id; $script:dits += @(Win 'notif' | ? { $_ } | % { $_.Current.Name }) }; Start-Sleep -Milliseconds 300 } <# une notification peut déjà être repartie ensuite #>; "Tourne : $(Numero), $(@(Get-Process Docks).Count) fois" | Out-Host }
    function Vers($id) { $v = $p.Id; Ouvrir 'update'; Start-Sleep 1; Shot "S88-version-$id"; Click-Tile "set-$id"; Rejoindre $v }
    $av = Numero; Stop-Process -Name Docks; Start-Sleep 1; Relancer $fixe
    Vers 'essai'; Shot 'S88-essai-question'; Check 'la version d''essai tourne à la même place' ((Numero) -like '*.1' -and $p.Path -eq $fixe); Check 'et demande si tout s''affiche bien' ([bool](Tile 'trial-keep')); Click-Tile 'trial-keep'; Start-Sleep 2; Check 'gardée : la question s''en va' (-not (Tile 'trial-keep')); Check 'la version normale reste de côté' ((Test-Path $cote) -and (Test-Path $secours))
    Relancer $fixe; Check 'elle reste au lancement suivant' ((Numero) -like '*.1' -and -not (Tile 'trial-keep')); Vers 'normale'; Check 'la version normale revient' ((Numero) -eq $av -and [bool](Tile 'settings')); "Dit : $(@($dits | Select-Object -Unique) -join ' | ')"; Check 'et le dit' (@($dits) -like 'Version normale remise*'); Check 'sans rien laisser' (-not (Test-Path $cote) -and -not (Test-Path $secours))
    Vers 'essai'; Check 'de nouveau l''essai' ((Numero) -like '*.1'); $v = $p.Id; Relancer $fixe; if ((Numero) -ne $av) { Rejoindre $v }; Check 'fermée sans réponse : la version normale revient au lancement' ((Numero) -eq $av)
    Vers 'essai'; $v = $p.Id; Start-Sleep 38; Rejoindre $v; Check 'sans réponse : la version normale revient toute seule' ((Numero) -eq $av -and [bool](Tile 'settings'))
    Vers 'essai'; Click-Tile 'trial-keep'; Start-Sleep 1; $v = $p.Id; Start-Process $secours; Rejoindre $v; Check 'le raccourci de secours la remet aussi' ((Numero) -eq $av -and @(Get-Process Docks).Count -eq 1); $env:DOCKS_ESSAI_FICHIER = $null
  }
}

}
if ($Partie -eq 14) {
# Docks principaux : un en bas de chaque écran, à la place de la barre de Windows, qui revient toujours
Add-Type 'using System; using System.Runtime.InteropServices; public static class Bw { public struct R { public int L, T, D, B; } [DllImport("user32")] public static extern IntPtr FindWindow(string c, string n); [DllImport("user32")] public static extern bool IsWindowVisible(IntPtr h); [DllImport("user32")] public static extern bool GetWindowRect(IntPtr h, out R r); [DllImport("user32")] public static extern bool IsIconic(IntPtr h); [DllImport("user32")] public static extern IntPtr GetForegroundWindow(); [DllImport("user32", CharSet=CharSet.Unicode)] public static extern int GetClassName(IntPtr h, System.Text.StringBuilder s, int n); [DllImport("user32")] public static extern bool SystemParametersInfo(int a, int b, ref R r, int f); }'
function Barre { [Bw]::IsWindowVisible([Bw]::FindWindow('Shell_TrayWnd', [NullString]::Value)) }
function Devant { $s = New-Object Text.StringBuilder 200; [void][Bw]::GetClassName([Bw]::GetForegroundWindow(), $s, 200); $s.ToString() }
function Bas { $r = New-Object Bw+R; [void][Bw]::SystemParametersInfo(48, 0, [ref]$r, 0); $r.B }
function Attendre($quoi, $test) { $t0 = Get-Date; while (-not ($vu = [bool](& $test)) -and ((Get-Date) - $t0).TotalSeconds -lt 12) { Start-Sleep -Milliseconds 200 }; "  ($([int]((Get-Date) - $t0).TotalMilliseconds) ms)"; Check $quoi $vu } # vu une fois suffit : relue aussitôt, une case qui arrive peut échapper à la lecture
function Cases { $m = @(Win 'main' | ? { $_ })[0]; if (-not $m) { return }; @($m.FindAll($T::Descendants, $t1) | Sort-Object { $_.Current.BoundingRectangle.X } | % { $_.Current.AutomationId }) }
function Case-De($like) { $m = @(Win 'main' | ? { $_ })[0]; if (-not $m) { return }; foreach ($e in $m.FindAll($T::Descendants, $t1)) { if ($e.Current.AutomationId -like $like) { return $e } } }
function Repos { [U]::SetCursorPos(300, 500) | Out-Null; Start-Sleep 1 }
function Clic($like, $droit) { Repos; $c = Center (Case-De $like); Click-At $c[0] $c[1] $droit }
function Suivre { $script:c1 = New-Object Windows.Automation.PropertyCondition $A::ProcessIdProperty, $script:p.Id }

Attendre 'la barre de Windows est cachée' { -not (Barre) }; Start-Sleep 2; Shot 'D1-dock-principal'; "Cases : $((Cases) -join ', ')"; "Bas de la zone de travail : $(Bas)"
Check 'un seul dock pour un seul écran' (@(Win 'main').Count -eq 1); Check 'la place est réservée au dock' ((Bas) -ge 1000 -and (Bas) -le 1016)
Check 'Démarrer, recherche, icônes, réseau et heure y sont' (-not ('main-start', 'main-find', 'main-more', 'main-state', 'main-time' | ? { (Cases) -notcontains $_ })); Check 'l''heure n''est pas répétée à droite' (-not (Tile 'clock'))
$h = (Case-De 'main-time').Current.BoundingRectangle; $d = (Case-De 'main-start').Current.BoundingRectangle; $l = (Case-De 'main-find').Current.BoundingRectangle; "Coin : $h ; milieu : $d à $l"; Check 'l''heure est dans le coin' ($h.Right -gt 1890 -and $h.Right -lt 1916); Check 'le reste au milieu' ([Math]::Abs(($d.X + $l.Right) / 2 - 960) -lt 4)
Check 'le Bloc-notes, déjà dans le dock de droite, n''y est pas répété' (-not (Case-De 'win:*notepad*'))
# Un seul logo par application, dans un seul dock
function Droite { @(foreach ($w in $A::RootElement.FindAll($T::Children, $c1)) { foreach ($e in $w.FindAll($T::Descendants, $t1)) { if ($e.Current.AutomationId -match '^(fav|run):') { $e.Current } } }) }
function En-Bas { if (@(Win 'main')) { @((@(Win 'main')[0]).FindAll($T::Descendants, $t1) | ? { $_.Current.AutomationId -match '^(pin|win):' } | % { $_.Current }) } }
function Doubles { $dr = @(Droite | % Name); @(En-Bas | ? { $dr -contains $_.Name } | % Name) }
"À droite : $((Droite | % Name) -join ', ') ; en bas : $((En-Bas | % Name) -join ', ') ; en double : $((Doubles) -join ', ')"; Check 'les applis de droite se lisent' ((Droite).Count -ge 3); Check 'aucun logo en double' ((Doubles).Count -eq 0)

# Le menu Démarrer du dock : au clavier, avec la case, puis la recherche dedans
function Applis { @((Tile 'find') | ? { $_ } | % { foreach ($w in $A::RootElement.FindAll($T::Children, $c1)) { $w.FindAll($T::Descendants, (New-Object Windows.Automation.PropertyCondition $A::AutomationIdProperty, 'start-app')) } }) }
function Bouton($n) { foreach ($w in $A::RootElement.FindAll($T::Children, $c1)) { $e = $w.FindFirst($T::Descendants, (New-Object Windows.Automation.AndCondition $t1, (New-Object Windows.Automation.PropertyCondition $A::NameProperty, $n))); if ($e) { return $e } } }
function Groupes { @(@(foreach ($w in $A::RootElement.FindAll($T::Children, $c1)) { $w.FindAll($T::Descendants, (New-Object Windows.Automation.PropertyCondition $A::AutomationIdProperty, 'kind-head')) }) | % { $_.Current.Name }) }
function Onglet($n) { $e = Tile "kind-$n"; if (-not $e) { throw "Onglet introuvable : $n" }; $m = Center $e; Click-At ([int]$m[0]) ([int]$m[1]); Start-Sleep 1 }
function Rangees { @(Applis | % { $_.Current.Name }) }
Keys 0x5B; Attendre 'la touche Windows ouvre le menu du dock' { (Applis).Count -gt 5 }; Start-Sleep 3; Shot 'D2-menu'; "Groupes : $((Groupes) -join ', ')"; Check 'rangées par catégorie' ((Groupes).Count -ge 4 -and (Groupes) -contains 'Internet' -and (Groupes) -contains 'Code'); "Applications : $((Applis).Count) ; devant : $(Devant)"; Check 'pas celui de Windows' ((Devant) -ne 'Windows.UI.Core.CoreWindow'); Check 'sans la barre' (-not (Barre)); Check 'sept applications par ligne' ((Applis | Group-Object { [int]$_.Current.BoundingRectangle.Y } | Measure-Object Count -Maximum).Maximum -eq 7); Onglet 'Autres'; Start-Sleep 5; Shot 'D2-menu-autres'
$z = (Applis) | ? { $_.Current.Name -eq '7-Zip Help' } | Select-Object -First 1; if ($z) { $r = $z.Current.BoundingRectangle; $bm = New-Object Drawing.Bitmap 60, 1; $g = [Drawing.Graphics]::FromImage($bm); $g.CopyFromScreen([int]($r.X + $r.Width / 2 - 30), [int]($r.Y + 24), 0, 0, $bm.Size); $clair = @(0..59 | ? { $bm.GetPixel($_, 0).R -gt 110 }); "Points clairs au bord : $($clair -join ', ')"; Check 'les petites icônes n''ont pas de cadre' (-not (($clair | ? { $_ -lt 8 }) -and ($clair | ? { $_ -gt 51 }))) }
foreach ($g in 'Internet', 'Code', 'Utilitaires', 'Windows', 'Autres') { if (Tile "kind-$g") { Onglet $g; "$g : $((Rangees) -join ', ')" } }
if (Tile 'kind-Jeux') { Onglet 'Jeux'; Start-Sleep 1; Shot 'D2-menu-jeux'; foreach ($j in @('Budget Roulette', 'pas de feuille blanche'), @('Data Center Tycoon', 'l''image de Steam')) { $z = (Applis) | ? { $_.Current.Name -eq $j[0] } | Select-Object -First 1; $r = $z.Current.BoundingRectangle; $bm = New-Object Drawing.Bitmap 40, 40; $g = [Drawing.Graphics]::FromImage($bm); $g.CopyFromScreen([int]($r.X + $r.Width / 2 - 20), [int]($r.Y + 14), 0, 0, $bm.Size); $vif = 0; foreach ($x in 0..39) { foreach ($y in 0..39) { $q = $bm.GetPixel($x, $y); if (([Math]::Max($q.R, [Math]::Max($q.G, $q.B)) - [Math]::Min($q.R, [Math]::Min($q.G, $q.B))) -gt 90) { $vif++ } } }; "$($j[0]) : $vif points de couleur"; Check "$($j[0]) : $($j[1])" ($vif -gt 300) } } else { Check 'les jeux Steam sont rangés dans Jeux' $false }
Onglet 'Internet'; Start-Sleep 1; Shot 'D2-menu-internet'; Check 'un onglet ne montre que les siennes' ((Rangees) -contains 'Microsoft Edge' -and (Rangees) -notcontains '7-Zip Help' -and (Groupes).Count -eq 0)
# À la main : en glissant sur un onglet, puis par le menu, avec une catégorie à soi
$un = Center ((Applis) | ? { $_.Current.Name -eq 'Microsoft Edge' } | Select-Object -First 1); $vers = Center (Tile 'kind-Code'); [U]::SetCursorPos([int]$un[0], [int]$un[1]) | Out-Null; Start-Sleep -Milliseconds 300; [U]::mouse_event(2, 0, 0, 0, [IntPtr]::Zero); foreach ($i in 1..12) { [U]::SetCursorPos([int]($un[0] + ($vers[0] - $un[0]) * $i / 12), [int]($un[1] + ($vers[1] - $un[1]) * $i / 12)) | Out-Null; Start-Sleep -Milliseconds 60 }; Start-Sleep -Milliseconds 500; Shot 'D2-menu-glisse'; [U]::mouse_event(4, 0, 0, 0, [IntPtr]::Zero); Start-Sleep 2
Check 'le menu reste ouvert' ([bool](Tile 'find')); Check 'glissée, elle quitte son onglet' ((Rangees) -notcontains 'Microsoft Edge'); Onglet 'Code'; Check 'et va dans l''autre' ((Rangees) -contains 'Microsoft Edge')
$un = Center ((Applis) | ? { $_.Current.Name -eq 'Microsoft Edge' } | Select-Object -First 1); Click-At ([int]$un[0]) ([int]$un[1]) $true; Start-Sleep 1; Click-Row 'Catégorie'; Start-Sleep 1; Shot 'D2-menu-categorie'; $ch = $null; foreach ($w in $A::RootElement.FindAll($T::Children, $c1)) { $e = $w.FindFirst($T::Descendants, (New-Object Windows.Automation.PropertyCondition $A::NameProperty, 'Nouvelle catégorie')); if ($e) { $ch = $w.FindAll($T::Descendants, (New-Object Windows.Automation.PropertyCondition $A::NameProperty, 'Nouvelle catégorie')) | ? { $_.Current.ControlType -eq [Windows.Automation.ControlType]::Edit } | Select-Object -First 1 } }; $m = Center $ch; Click-At ([int]$m[0]) ([int]$m[1]); [Windows.Forms.SendKeys]::SendWait('perso{ENTER}'); Start-Sleep 3; Shot 'D2-menu-perso'; Check 'une catégorie à soi' ([bool](Tile 'kind-Perso')); Onglet 'Perso'; Check 'avec l''application dedans' ((Rangees) -join ',' -eq 'Microsoft Edge')
Keys 0x1B; Start-Sleep 1; Keys 0x5B; Start-Sleep 3; Check 'retenu à l''ouverture suivante' ([bool](Tile 'kind-Perso')); Onglet 'Perso'; $un = Center (Applis)[0]; Click-At ([int]$un[0]) ([int]$un[1]) $true; Start-Sleep 1; Click-Row 'Catégorie'; Start-Sleep 1; Click-Row 'Ranger automatiquement'; Start-Sleep 3; Check 'vide, la catégorie s''en va' (-not (Tile 'kind-Perso')); Onglet 'Internet'; Check 'et l''application retrouve la sienne' ((Rangees) -contains 'Microsoft Edge'); Onglet 'Tout'
Keys 0x28; Keys 0x27; Check 'les flèches choisissent' ((Applis)[1].Current.ItemStatus -eq 'choisi'); Keys 0x5B; Start-Sleep 1; Check 'la touche Windows le referme' (-not (Tile 'find'))
Keys 0x5B 0x44; Start-Sleep 1; Check 'Win + D ne l''ouvre pas' (-not (Tile 'find')); Check 'ni celui de Windows' ((Devant) -ne 'Windows.UI.Core.CoreWindow'); Keys 0x5B 0x44; Start-Sleep 1
Clic 'main-start'; Start-Sleep 2; Check 'la case l''ouvre aussi' ((Applis).Count -gt 5); [Windows.Forms.SendKeys]::SendWait('calc'); Start-Sleep 2; Shot 'D2-menu-recherche'; Check 'on y cherche' ([bool](Tile 'find-app')); [Windows.Forms.SendKeys]::SendWait('{BS 4}'); Start-Sleep 1; Check 'effacer ramène les applications' ((Applis).Count -gt 5 -and -not (Tile 'find-app'))
$un = @((Applis) | ? { -not $_.Current.IsOffscreen })[2]; $nom = $un.Current.Name; $c = Center $un; Click-At $c[0] $c[1] $true; Start-Sleep 1; Shot 'D2-menu-choix'; $n0 = @((Cases) | ? { $_ -like 'pin:*' }).Count; Click-Row '*dans le dock du bas'; Start-Sleep 1; "Clic droit sur $nom"; Check 'garder dans le dock du bas' (@((Cases) | ? { $_ -like 'pin:*' }).Count -eq $n0 + 1); Check 'et retour au menu' ([bool](Tile 'find'))
$un = (Applis) | ? { $_.Current.Name -eq $nom } | Select-Object -First 1; $c = Center $un; Click-At $c[0] $c[1] $true; Start-Sleep 1; Click-Row 'Retirer du dock du bas'; Start-Sleep 1; Check 'puis retirer' (@((Cases) | ? { $_ -like 'pin:*' }).Count -eq $n0)
$c = Center (Tile 'start-power'); Click-At $c[0] $c[1]; Start-Sleep 1; Shot 'D2-menu-arret'; Check 'la veille et l''arrêt y sont' ([bool](Bouton 'Mettre en veille')); Keys 0x1B; Start-Sleep 1; Check 'Échap le ferme' (-not (Tile 'cc-back'))

# Épingler en bas une application du dock de droite l'y déplace, et inversement
function Menu-De($n) { if (-not (Tile 'find')) { Keys 0x5B; Start-Sleep 3 }; $m = Center (@((Applis) | ? { -not $_.Current.IsOffscreen })[3]); [U]::SetCursorPos([int]$m[0], [int]$m[1] + 60) | Out-Null; foreach ($i in 1..40) { $un = (Applis) | ? { $_.Current.Name -eq $n } | Select-Object -First 1; if (-not $un.Current.IsOffscreen -and $un.Current.BoundingRectangle.Bottom -lt 850) { break }; [U]::mouse_event(0x800, 0, 0, -120, [IntPtr]::Zero); Start-Sleep -Milliseconds 300 }; $c = Center $un; "$n : $($c -join ', ')" | Out-Host; Click-At $c[0] $c[1] $true; Start-Sleep 1 }
function A-Droite { @(Droite | ? { $_.Name -like '*Edge*' }).Count }; function Au-Bas { @(En-Bas | ? { $_.Name -like '*Edge*' }).Count }
"Edge : $(A-Droite) à droite, $(Au-Bas) en bas"; Check 'Edge est à droite, pas en bas' ((A-Droite) -eq 1 -and (Au-Bas) -eq 0); Menu-De 'Microsoft Edge'; Shot 'D2-edge-menu'; Click-Row 'Garder dans le dock du bas'; Attendre 'épinglé en bas, il quitte la droite' { (A-Droite) -eq 0 -and (Au-Bas) -eq 1 }; Shot 'D2-edge-en-bas'
Menu-De 'Microsoft Edge'; Click-Row 'Garder dans le dock de droite'; Attendre 'épinglé à droite, il quitte le bas' { (A-Droite) -eq 1 -and (Au-Bas) -eq 0 }; Keys 0x1B; Start-Sleep 1; if (Tile 'find') { Keys 0x1B; Start-Sleep 1 }; Check 'toujours aucun double' ((Doubles).Count -eq 0)

# Notes : écrire, retrouver après un redémarrage, supprimer et annuler
$fn = "$env:APPDATA\Docks\notes.json"; function Lignes-Notes { By-Notes | % { $_.Current.Name } }; function By-Notes { @(foreach ($w in @(Win 'notes')) { $w.FindAll($T::Descendants, (New-Object Windows.Automation.PropertyCondition $A::AutomationIdProperty, 'note')) }) }
Outil 'notes'; Start-Sleep 2; Check 'Notes s''ouvre' (@(Win 'notes').Count -eq 1); [Windows.Forms.SendKeys]::SendWait('Courses{ENTER}pain{ENTER}lait'); Start-Sleep 2; Check 'enregistré tout seul' ((Get-Content $fn -Raw -Encoding UTF8) -match 'Courses.*pain|pain.*Courses')
Click-Tile 'note-new'; [Windows.Forms.SendKeys]::SendWait('Film du soir{ENTER}21 h'); Start-Sleep 2; Shot 'D9-notes'; "Notes : $((Lignes-Notes) -join ' | ')"; Check 'la plus récente en haut' ((Lignes-Notes)[0] -eq 'Film du soir' -and (By-Notes).Count -eq 2); Check 'la fenêtre a sa case dans le dock' ([bool](Case-De 'win:*Docks.exe'))
Click-Tile 'note-delete'; Start-Sleep 1; Shot 'D9-notes-supprime'; Check 'supprimée' ((By-Notes).Count -eq 1); Click-Row 'Annuler la suppression'; Start-Sleep 1; Check 'puis revenue' ((By-Notes).Count -eq 2); Click-Tile 'notes-close'; Start-Sleep 1; Check 'la fenêtre se ferme' (-not @(Win 'notes'))
Outil 'notes'; Start-Sleep 2; Check 'les notes sont gardées' ((By-Notes).Count -eq 2)
Set-Content "$env:TEMP\source.ps1" 'Add-Type -AssemblyName System.Windows.Forms, System.Drawing; $f = New-Object Windows.Forms.Form -Property @{ Text = "Source"; StartPosition = "Manual"; Location = "100,100"; Size = "260,220"; TopMost = $true }; $f.Add_MouseDown({ $d = New-Object Windows.Forms.DataObject; $d.SetData("FileDrop", [string[]]@("$env:TEMP\plage.png")); [void]$f.DoDragDrop($d, "Copy") }); [Windows.Forms.Application]::Run($f)'
# Des images dans une note : collées, déposées, vues en grand, retirées, remises, et gardées
function Photos-Note { @(foreach ($w in @(Win 'notes')) { foreach ($e in $w.FindAll($T::Descendants, (New-Object Windows.Automation.PropertyCondition $A::AutomationIdProperty, 'note-picture'))) { if (-not $e.Current.BoundingRectangle.IsEmpty) { $e } } }) }
function Dessin($nom, $l, $h, $fond, $rond) { $b = New-Object Drawing.Bitmap $l, $h; $q = [Drawing.Graphics]::FromImage($b); $q.SmoothingMode = 'AntiAlias'; $q.Clear($fond); $q.FillEllipse((New-Object Drawing.SolidBrush $rond), [int]($l * .3), [int]($h * .2), [int]($h * .6), [int]($h * .6)); $q.Dispose(); $b.Save("$env:TEMP\$nom"); $b }
function Images-Gardees { @((Get-Content $fn -Raw -Encoding UTF8 | ConvertFrom-Json) | % { $_.Images } | ? { $_ }) }
$di = "$env:APPDATA\Docks\notes-images"; $im1 = Dessin 'collee.png' 900 560 ([Drawing.Color]::SteelBlue) ([Drawing.Color]::Gold); [void](Dessin 'plage.png' 640 420 ([Drawing.Color]::Coral) ([Drawing.Color]::White)); [void](Dessin 'foret.jpg' 420 640 ([Drawing.Color]::SeaGreen) ([Drawing.Color]::LemonChiffon))
[Windows.Forms.Clipboard]::SetImage($im1); Start-Sleep 1; Keys 0x11 0x56; Attendre 'une image se colle dans la note' { (Photos-Note).Count -eq 1 }; Start-Sleep 1; Shot 'D9-notes-image'; Check 'son fichier est gardé' ((Images-Gardees).Count -eq 1 -and (Test-Path "$di\$(@(Images-Gardees)[0])"))
[Windows.Forms.SendKeys]::SendWait(' ce soir'); Start-Sleep 1; Check 'on écrit toujours à côté' ((Get-Content $fn -Raw -Encoding UTF8) -match 'ce soir')
$l = New-Object Collections.Specialized.StringCollection; "$env:TEMP\plage.png", "$env:TEMP\foret.jpg", "$env:WINDIR\win.ini" | % { [void]$l.Add($_) }; [Windows.Forms.Clipboard]::SetFileDropList($l); Start-Sleep 1; Keys 0x11 0x56; Attendre 'des fichiers copiés aussi, sans ce qui n''est pas une image' { (Photos-Note).Count -eq 3 }; Start-Sleep 1; Shot 'D9-notes-images'
$c = Center (Photos-Note)[1]; Click-At $c[0] $c[1]; Start-Sleep 2; Shot 'D9-notes-grand'; Check 'un clic la montre en grand' (@(Win 'glance').Count -eq 1); Keys 0x1B; Start-Sleep 1; Check 'Échap la referme, pas les notes' (@(Win 'glance').Count -eq 0 -and @(Win 'notes').Count -eq 1)
$q = (Photos-Note)[0].Current.BoundingRectangle; [U]::SetCursorPos([int]($q.X + 60), [int]($q.Y + 60)) | Out-Null; Start-Sleep 1; Shot 'D9-notes-croix'; Click-At ([int]($q.Right - 20)) ([int]($q.Y + 20)); Attendre 'la croix en retire une' { (Photos-Note).Count -eq 2 }; Start-Sleep 1; Click-Row 'Annuler la suppression'; Attendre 'et on peut la remettre' { (Photos-Note).Count -eq 3 }; Start-Sleep 1; Check 'à sa place' ([Math]::Abs((Photos-Note)[0].Current.BoundingRectangle.Width / (Photos-Note)[0].Current.BoundingRectangle.Height - 900 / 560) -lt .05)
$sf = Start-Process powershell -ArgumentList '-NoProfile', '-STA', '-WindowStyle', 'Hidden', '-ExecutionPolicy', 'Bypass', '-File', "$env:TEMP\source.ps1" -PassThru -ErrorAction SilentlyContinue; Start-Sleep 6; $z = Center (Tile 'note-text'); [U]::SetCursorPos(200, 200) | Out-Null; Start-Sleep -Milliseconds 300; [U]::mouse_event(2, 0, 0, 0, [IntPtr]::Zero); Start-Sleep -Milliseconds 200; 1..20 | % { [U]::SetCursorPos([int](200 + ($z[0] - 200) * $_ / 20), [int](200 + ($z[1] - 200) * $_ / 20)) | Out-Null; Start-Sleep -Milliseconds 30 }; Start-Sleep -Milliseconds 400; Shot 'D9-notes-glisser'; [U]::mouse_event(4, 0, 0, 0, [IntPtr]::Zero); Attendre 'une image se dépose dans la note' { (Images-Gardees).Count -eq 4 }; Stop-Process $sf -ErrorAction SilentlyContinue; Start-Sleep 1; Shot 'D9-notes-deposee'
Click-Tile 'notes-close'; Start-Sleep 1; Outil 'notes'; Start-Sleep 3; Check 'les images sont gardées' ((Photos-Note).Count -eq 4); Click-Tile 'notes-close'; Start-Sleep 1

# Les fenêtres bougent : ouvrir, réduire dans sa case, revenir, agrandir, rétrécir, fermer
function Cadre($h) { $r = New-Object Bw+R; [void][Bw]::GetWindowRect([IntPtr]$h, [ref]$r); "$($r.L),$($r.T),$($r.D),$($r.B)" }
function Poignee($id) { (@(Win $id)[0]).Current.NativeWindowHandle }
Outil 'notes'; Start-Sleep 1; Click-Tile 'notes-close'; Start-Sleep 1; Ouvrir 'look'; $h = Poignee 'prefs'; $r0 = (Cadre $h); "Réglages : $r0"
Filmer $h 'DA1-reduire' { Click-Tile 'set-min' }; Check 'réduire : elle descend, en plusieurs images' ($chemin.Count -ge 5); Check 'puis elle est réduite' ($petite -gt 0 -and $petite -lt 1500)
"Cases : $((Cases) -join ', ')"; Check 'sa case reste dans le dock' ([bool](Case-De 'win:*docks*')); $c = Center (Case-De 'win:*docks*'); [U]::SetCursorPos([int]$c[0], [int]$c[1]) | Out-Null; Start-Sleep 2; Shot 'DA2-case'; Repos
Filmer $h 'DA3-revenir' { Clic 'win:*docks*' }; Start-Sleep 1; $r = (Cadre $h); Check "revenue exactement à sa place ($r)" ($r -eq $r0); Check 'devant' ([Bw]::GetForegroundWindow() -eq [IntPtr]$h)
Filmer $h 'DA4-agrandir' { Click-Tile 'set-max' }; Start-Sleep 1; $r = (Cadre $h); Check "agrandie : toute la place, sans couvrir les docks ($r)" ($r -ne $r0 -and [int]$r.Split(',')[3] -eq (Bas)); Shot 'DA5-grande'
Filmer $h 'DA6-reduire-grande' { Click-Tile 'set-min' }; Clic 'win:*docks*'; Start-Sleep 1; $r2 = (Cadre $h); Check "agrandie, réduite, puis revenue : toujours agrandie ($r2)" ($r2 -eq $r)
Filmer $h 'DA7-retrecir' { Click-Tile 'set-max' }; Start-Sleep 1; $r = (Cadre $h); Check "rétrécie : sa taille d'avant ($r)" ($r -eq $r0); Shot 'DA8-normale'
Repos; $x = [int]$r0.Split(',')[0] + 620; $y = [int]$r0.Split(',')[1] + 14; function Deux { [U]::SetCursorPos($x, $y) | Out-Null; Start-Sleep -Milliseconds 400; 1..2 | % { [U]::mouse_event(2, 0, 0, 0, [IntPtr]::Zero); Start-Sleep -Milliseconds 30; [U]::mouse_event(4, 0, 0, 0, [IntPtr]::Zero); Start-Sleep -Milliseconds 60 }; Start-Sleep 2 }
Deux; $r = (Cadre $h); $y = 14; Check "un double-clic en haut l'agrandit ($r)" ([int]$r.Split(',')[3] -eq (Bas) -and $r -ne $r0); Deux; $r = (Cadre $h); Check "un autre la rétrécit ($r)" ($r -eq $r0)
Filmer $h 'DA9-fermer' { Click-Tile 'set-close' }; Check 'fermée, sans traîner' ($fermee -gt 0 -and $fermee -lt 1500); Check 'mais pas d''un coup' ($fermee -gt 120); Repos; Shot 'DAA-fermee'; Start-Sleep 2; Check 'sa case s''en va' (-not (Case-De 'win:*docks*'))
Ouvrir 'look'; Start-Sleep 1; Check 'elle se rouvre' (@(Win 'prefs').Count -eq 1); Shot 'DAB-rouverte'; Fermer

# Avec celui de Windows
Ouvrir 'main'; Click-Named 'Menu Démarrer façon Apple'; Fermer
Keys 0x5B; Start-Sleep 2; Shot 'D2-demarrer'; "Devant : $(Devant)"; Check 'la touche Windows ouvre le menu Démarrer' ((Devant) -eq 'Windows.UI.Core.CoreWindow'); Check 'sans faire revenir la barre' (-not (Barre)); Keys 0x1B; Start-Sleep 1
Clic 'main-start'; Start-Sleep 1; Check 'la case de même' ((Devant) -eq 'Windows.UI.Core.CoreWindow'); $c = Center (Case-De 'main-start'); Click-At $c[0] $c[1]; Start-Sleep 1; Check 'un second clic le referme' ((Devant) -ne 'Windows.UI.Core.CoreWindow'); Check 'la barre reste cachée' (-not (Barre)); Ouvrir 'main'; Click-Named 'Menu Démarrer façon Apple'; Fermer

# Fenêtres : quand le dock de droite les laisse
Ouvrir 'dock'; Click-Named 'Pas de doublon entre les barres'; Fermer; Attendre 'le Bloc-notes y vient si les doublons sont permis' { Case-De 'win:*notepad*' }
Repos; $c = Center (Case-De 'win:*notepad*'); [U]::SetCursorPos([int]$c[0], [int]$c[1]) | Out-Null; Start-Sleep 2; Shot 'D3-apercu'; $ap = Tile 'peek-window'; Check 'ses fenêtres se montrent au survol' ([bool]$ap); Check 'au-dessus du dock' ($ap.Current.BoundingRectangle.Bottom -lt 1000)
$h = $note.Refresh(); $h = (Get-Process notepad | ? { $_.MainWindowHandle -ne 0 } | Select-Object -First 1).MainWindowHandle; Clic 'win:*notepad*'; if (-not [Bw]::IsIconic($h)) { Clic 'win:*notepad*' }; Check 'un clic réduit la fenêtre de devant' ([Bw]::IsIconic($h)); Clic 'win:*notepad*'; Check 'un autre la ramène' (-not [Bw]::IsIconic($h) -and [Bw]::GetForegroundWindow() -eq $h)
# Maj + clic : une fenêtre de plus, sur la case comme sur un aperçu, en bas comme à droite
function Bn { @(Get-Process notepad -ErrorAction SilentlyContinue).Count }
function Avec-Maj($quoi) { [U]::keybd_event(0x10, 0, 0, [IntPtr]::Zero); & $quoi; [U]::keybd_event(0x10, 0, 2, [IntPtr]::Zero); Start-Sleep 3 }
$bn = Bn; Avec-Maj { Clic 'win:*notepad*' }; "Bloc-notes : $bn puis $(Bn)"; Check 'Maj + clic en bas : une nouvelle fenêtre' ((Bn) -eq $bn + 1); Clic 'win:*notepad*'; Check 'un clic simple n''en ouvre pas' ((Bn) -eq $bn + 1)
Repos; $c = Center (Case-De 'win:*notepad*'); [U]::SetCursorPos([int]$c[0], [int]$c[1]) | Out-Null; Start-Sleep 2; Avec-Maj { $c = Center (Tile 'peek-window'); Click-At $c[0] $c[1] }; Check 'Maj + clic sur un aperçu aussi' ((Bn) -eq $bn + 2)
Repos; $c = Center (@(foreach ($w in $A::RootElement.FindAll($T::Children, $c1)) { foreach ($e in $w.FindAll($T::Descendants, [Windows.Automation.Condition]::TrueCondition)) { if ($e.Current.AutomationId -like 'run:*notepad*') { $e } } })[0]); Avec-Maj { Click-At $c[0] $c[1] }; Check 'et à droite' ((Bn) -eq $bn + 3)
Get-Process notepad | Sort-Object StartTime -Descending | Select-Object -First 3 | Stop-Process; Start-Sleep 2; Mettre-Devant $h; Check 'il reste ceux du début' ((Bn) -eq $bn)
Clic 'win:*notepad*' $true; Start-Sleep 1; Shot 'D3-menu'; Click-Row 'Garder dans le dock'; Attendre 'gardé dans le dock' { Case-De 'pin:*notepad*' }
# Ranger, puis retirer en glissant
$ordre = { @((Cases) | ? { $_ -like 'pin:*' }) }; $av = & $ordre; $c = Center (Case-De 'pin:*notepad*'); $d = Center (Case-De $av[0].Replace('[', '`[')); Drag ([int]$c[0]) ([int]$c[1]) ([int]$d[0] - 30) ([int]$c[1]); "Avant : $($av -join ', ') ; après : $((& $ordre) -join ', ')"; Check 'glisser une case la range ailleurs' ((& $ordre)[0] -like 'pin:*notepad*')
$c = Center (Case-De 'pin:*notepad*'); Drag ([int]$c[0]) ([int]$c[1]) ([int]$c[0]) ([int]$c[1] - 220) 'D3-retirer'; Check 'la glisser vers le haut la retire' (-not (Case-De 'pin:*notepad*'))
Ouvrir 'dock'; Click-Named 'Pas de doublon entre les barres'; Fermer

# Panneaux
Clic 'main-state'; Start-Sleep 1; Shot 'D4-parametres'; $e = Tile 'cc-settings'; Check 'Paramètres s''ouvre au-dessus' ($e -and $e.Current.BoundingRectangle.Bottom -lt 1000); $c = Center (Case-De 'main-state'); Click-At $c[0] $c[1]; Start-Sleep 1; Check 'un second clic le ferme' (-not (Tile 'cc-settings'))
Clic 'main-time'; Start-Sleep 1; Shot 'D5-heure'; Outside; Clic 'main-find'; Start-Sleep 1; Shot 'D5-recherche'; Keys 0x1B; Start-Sleep 1

# Les icônes de Windows : seulement elles, au-dessus de leur case, sans la barre
Add-Type 'using System; using System.Runtime.InteropServices; public static class Ab { [StructLayout(LayoutKind.Sequential)] public struct D { public int cb; public IntPtr h; public uint m, e; public int a, b, c, d; public IntPtr l; } [DllImport("shell32")] static extern IntPtr SHAppBarMessage(uint m, ref D d); [DllImport("user32", CharSet=CharSet.Unicode)] static extern IntPtr FindWindow(string c, string n); public static void State(int s) { var d = new D(); d.cb = Marshal.SizeOf(d); d.h = FindWindow("Shell_TrayWnd", null); d.l = new IntPtr(s); SHAppBarMessage(10, ref d); } }'
$ico = Start-Process powershell -PassThru -WindowStyle Hidden -ArgumentList '-NoProfile', '-Command', "Add-Type -AssemblyName System.Windows.Forms, System.Drawing; `$n = New-Object Windows.Forms.NotifyIcon; `$n.Icon = [Drawing.SystemIcons]::Shield; `$n.Text = 'Icone essai'; `$h = New-Object Windows.Forms.Timer; `$h.Interval = 300; `$h.Add_Tick({ if (Test-Path `$env:TEMP\icone2) { `$n.Icon = [Drawing.SystemIcons]::Warning } }); `$h.Start(); `$m = New-Object Windows.Forms.ContextMenuStrip; [void]`$m.Items.Add('Quitter essai'); [void]`$m.Items[0].Add_Click({ Set-Content `$env:TEMP\clic1 1 }); `$n.Add_MouseClick({ if (`$_.Button -eq 'Left') { Set-Content `$env:TEMP\clic0 1 } }); `$n.ContextMenuStrip = `$m; `$n.Visible = `$true; [Windows.Forms.Application]::Run()"; Start-Sleep 5
function Bulle { $o = [Bw]::FindWindow('TopLevelWindowForOverflowXamlIsland', [NullString]::Value); if ([Bw]::IsWindowVisible($o)) { $o } }
Set-Content "$env:TEMP\icones.ps1" -Encoding UTF8 -Value 'param($exe, $png) $t = [Reflection.Assembly]::LoadFrom($exe).GetType("Docks.HiddenApps"); $t.GetMethod("Describe").Invoke($null, @())
Add-Type -ReferencedAssemblies System.Drawing "using System; using System.Drawing; using System.Runtime.InteropServices; public static class Pw { [DllImport(`"user32`")] static extern bool PrintWindow(IntPtr h, IntPtr d, uint f); [DllImport(`"user32`", CharSet=CharSet.Unicode)] static extern IntPtr FindWindow(string c, string n); struct R { public int L, T, D, B; } [DllImport(`"user32`")] static extern bool GetWindowRect(IntPtr h, out R r); public static void Go(string f) { var h = FindWindow(`"TopLevelWindowForOverflowXamlIsland`", null); R r; GetWindowRect(h, out r); using (var b = new Bitmap(Math.Max(1, r.D - r.L), Math.Max(1, r.B - r.T))) { using (var g = Graphics.FromImage(b)) { var d = g.GetHdc(); PrintWindow(h, d, 2); g.ReleaseHdc(d); } b.Save(f); } } }"; [Pw]::Go($png)'
function Icones-Sues($n) { "Icônes sues ($n) :"; powershell -NoProfile -ExecutionPolicy Bypass -File "$env:TEMP\icones.ps1" $Exe "$pwd\captures\D6-pw-$n.png" | % { "  $_" } }
function Notre { @(Win 'hidden')[0] }
function Promues { @(Get-ChildItem 'HKCU:\Control Panel\NotifyIconSettings' | ? { (Get-ItemProperty $_.PSPath).IsPromoted -eq 1 }).Count }
# Filmée à l'ouverture : la nôtre vient vite, déjà rangée, et sans que rien de Windows ne se montre
function Ouvrir-Icones($nom) {
  Remove-Item "$env:TEMP\film.txt", "$env:TEMP\icones.txt" -ErrorAction SilentlyContinue; Repos; $c = Center (Case-De 'main-more'); $f = Start-Process "$env:TEMP\Film.exe" "0 4500 `"$((Resolve-Path $Out).Path)\$nom.png`" `"$env:TEMP\film.txt`" `"$env:TEMP\icones.txt`"" -PassThru -WindowStyle Hidden; Start-Sleep 1; Click-At $c[0] $c[1]; $f.WaitForExit()
  $v = @((Get-Content "$env:TEMP\icones.txt") -split ' ' | % { [int]$_ }); "$nom : la nôtre après $($v[0]) ms ; celle de Windows vue $($v[1]) fois, sa barre $($v[2]) fois ; $($v[3]) points changés ensuite ; images à $(@(Get-Content "$env:TEMP\film.txt")[2]) ms"; Check "$nom : ouverte vite" ($v[0] -ge 0 -and $v[0] -lt 1500); Check "$nom : rien de Windows ne se montre" ($v[1] -eq 0 -and $v[2] -eq 0); Check "$nom : plus rien ne bouge" ($v[3] -ge 0 -and $v[3] -lt 40)
}
Ouvrir-Icones 'D6-ouvre-1'; Attendre 'la fenêtre des icônes s''ouvre' { Bulle }; $c = Center (Case-De 'main-more'); Click-At $c[0] $c[1]; Start-Sleep -Milliseconds 200; Check 'la nôtre part tout de suite' (-not (Notre)); Click-At $c[0] $c[1]; Attendre 'et se rouvre aussitôt' { Notre }; Start-Sleep 1; Click-At $c[0] $c[1]; Attendre 'refermée' { -not (Bulle) }; Start-Sleep 1; Ouvrir-Icones 'D6-ouvre-2'; Start-Sleep 2; Shot 'D6-icones'; $sues = Icones-Sues 1; $sues; $grandes = @($sues | ? { $_ -match ', (\d+)x\d+$' -and [int]$matches[1] -ge 32 }).Count; Check "images plus grandes que leur place : $grandes" ($grandes -ge 4); $nf = Notre; Check 'dans la fenêtre du dock' ([bool]$nf); "La nôtre : $($nf.Current.BoundingRectangle)"; Set-Content "$env:TEMP\icone2" 1; Start-Sleep 2; Icones-Sues 2; Shot 'D6-icones-change'; $r = New-Object Bw+R; [void][Bw]::GetWindowRect((Bulle), [ref]$r); $c = Center (Case-De 'main-more'); "Icônes : $($r.L),$($r.T) à $($r.D),$($r.B) ; case en $($c[0]) ; devant : $(Devant)"
Check 'au-dessus de sa case' ($r.B -le 1012 -and $r.B -gt 960 -and [Math]::Abs(($r.L + $r.D) / 2 - $c[0]) -lt 25); Check 'sans la barre de Windows' (-not (Barre)); $noms = @($A::FromHandle((Bulle)).FindAll($T::Descendants, [Windows.Automation.Condition]::TrueCondition) | % { $_.Current.Name } | ? { $_ }); "Dedans : $($noms -join ', ')"; Check 'les icônes y sont' ($noms -contains 'Icone essai'); Check 'même celles gardées sur la barre' ($pr -eq 0 -or ((Promues) -eq 0 -and $noms.Count -gt 2))
$c = Center (Case-De 'main-more'); Click-At $c[0] $c[1]; Attendre 'un second clic la referme' { -not (Bulle) }; Check 'la barre n''est pas revenue' (-not (Barre)); Start-Sleep 1
$vue = $false; $c = Center (Case-De 'main-more'); Click-At $c[0] $c[1]; $t0 = Get-Date; while (((Get-Date) - $t0).TotalSeconds -lt 2) { if (Barre) { $vue = $true } }; Check 'rouverte aussitôt' ([bool](Bulle)); Check 'sans même un instant de barre' (-not $vue)
$i = @($A::FromHandle((Bulle)).FindAll($T::Descendants, [Windows.Automation.Condition]::TrueCondition) | ? { $_.Current.Name -eq 'Icone essai' })[0]; $c = Center $i; [U]::SetCursorPos([int]$c[0], [int]$c[1]) | Out-Null; Start-Sleep 2; Shot 'D6-survol'; Click-At $c[0] $c[1]; Attendre 'un clic arrive à l''appli' { Test-Path "$env:TEMP\clic0" }; Start-Sleep 1; if (-not (Bulle)) { Clic 'main-more'; Start-Sleep 2 }; Click-At $c[0] $c[1] $true; Start-Sleep 1; Shot 'D6-clic-droit'; Click-At 600 400; Attendre 'un clic ailleurs la referme' { -not (Bulle) }; Attendre 'et la nôtre avec' { -not (Notre) }; Stop-Process $ico; Start-Sleep 1; Shot 'D6-retour'

# Windows garde parfois la place de sa barre cachée : le dock ne s'y ajoute pas
[Ab]::State(0); Start-Sleep 2; Ouvrir 'main'; Click-Named 'Masquer automatiquement'; Start-Sleep 2; Click-Named 'Masquer automatiquement'; Fermer; Start-Sleep 2; "Bas, place de la barre gardée : $(Bas)"; Check 'pas d''espace en trop au-dessus du dock' ((Bas) -ge 1000 -and (Bas) -le 1016); [Ab]::State(1); Start-Sleep 2; Check 'ni une fois cette place rendue' ((Bas) -ge 1000 -and (Bas) -le 1016)

# Même si Windows remontre sa barre, on ne la voit pas ; et une appli qui passe en plein écran cache le dock aussitôt
Add-Type 'using System; using System.Threading; using System.Runtime.InteropServices; public static class Pe { [DllImport("user32")] static extern bool ShowWindow(IntPtr h, int n); [DllImport("user32")] static extern bool IsWindowVisible(IntPtr h); [DllImport("user32", CharSet=CharSet.Unicode)] static extern IntPtr FindWindow(string c, string n); [DllImport("user32")] static extern bool GetWindowRect(IntPtr h, out R r); struct R { public int L, T, D, B; } [DllImport("gdi32")] static extern uint GetPixel(IntPtr dc, int x, int y); [DllImport("user32")] static extern IntPtr GetDC(IntPtr h); [DllImport("user32")] static extern int ReleaseDC(IntPtr h, IntPtr dc);
public static uint Point(int x, int y) { var d = GetDC(IntPtr.Zero); var c = GetPixel(d, x, y); ReleaseDC(IntPtr.Zero, d); return c; }
public static string Remontrer(int x, int y) { var b = FindWindow("Shell_TrayWnd", null); uint was = Point(x, y); int vue = 0, autre = 0; for (int i = 0; i < 60; i++) { if (i % 6 == 0) ShowWindow(b, 4); if (IsWindowVisible(b)) vue++; if (Point(x, y) != was) autre++; Thread.Sleep(5); } return vue + " fois affichée, " + autre + " fois visible"; }
static bool Plein(IntPtr h) { R r; GetWindowRect(h, out r); return r.L <= 0 && r.T <= 0 && r.D >= 1920 && r.B >= 1080; }
public static int Delai(string titre, bool plein) { var t0 = DateTime.Now; IntPtr h; while ((DateTime.Now - t0).TotalSeconds < 15) { h = FindWindow(null, titre); if (h != IntPtr.Zero && Plein(h) == plein) { var t1 = DateTime.Now; var d = FindWindow(null, "Dock principal"); while (IsWindowVisible(d) == plein && (DateTime.Now - t1).TotalSeconds < 5) Thread.Sleep(3); return (int)(DateTime.Now - t1).TotalMilliseconds; } Thread.Sleep(3); } return -1; } }'
Repos; [Ab]::State(0); Start-Sleep 2; $v = [Pe]::Remontrer(1500, 1060); "Barre remontrée par Windows : $v"; Check 'elle reste invisible' ($v -like '*, 0 fois visible'); [Ab]::State(1); Start-Sleep 1
$f = Start-Process powershell -PassThru -WindowStyle Hidden -ArgumentList '-NoProfile', '-Command', "Add-Type -AssemblyName System.Windows.Forms; `$f = New-Object Windows.Forms.Form; `$f.Text = 'Essai plein'; `$f.Left = 300; `$f.Top = 200; `$f.StartPosition = 'Manual'; `$f.Width = 700; `$f.Height = 500; `$f.BackColor = 'Navy'; `$n = 0; `$t = New-Object Windows.Forms.Timer; `$t.Interval = 3000; `$t.Add_Tick({ `$script:n++; if (`$script:n % 2) { `$f.FormBorderStyle = 'None'; `$f.Bounds = [Windows.Forms.Screen]::PrimaryScreen.Bounds } else { `$f.FormBorderStyle = 'Sizable'; `$f.SetBounds(300, 200, 700, 500) } }); `$f.Add_Shown({ `$f.Activate(); `$t.Start() }); [Windows.Forms.Application]::Run(`$f)"
$d = foreach ($x in $true, $false, $true, $false) { [Pe]::Delai('Essai plein', $x) }; "Le dock suit le plein écran en : $($d -join ', ') ms"; Stop-Process $f; Check 'le dock s''efface et revient aussitôt' (-not ($d | ? { $_ -lt 0 -or $_ -gt 450 })); Start-Sleep 2

# Un jeu en plein écran
$jeu = Start-Process powershell -PassThru -WindowStyle Hidden -ArgumentList '-NoProfile', '-Command', "Add-Type -AssemblyName System.Windows.Forms; `$f = New-Object Windows.Forms.Form; `$f.FormBorderStyle = 'None'; `$f.WindowState = 'Maximized'; `$f.TopMost = `$true; `$f.BackColor = 'DarkGreen'; `$f.Add_Shown({ `$f.Activate() }); [Windows.Forms.Application]::Run(`$f)"
Start-Sleep 6; Click-At 700 500; Attendre 'en jeu : pas de dock principal' { -not (Case-De 'main-start') }; Shot 'D7-jeu'; Keys 0x5B; Attendre 'touche Windows en jeu : la barre vient, pas seulement le menu' { Case-De 'main-start' }; Attendre 'avec le menu du dock' { (Applis).Count -gt 5 }; Start-Sleep 1; Shot 'D7-touche-windows'; "Devant : $(Devant)"; Check 'pas celui de Windows' ((Devant) -ne 'Windows.UI.Core.CoreWindow')
function Devant-Jeu { $ok = $true; foreach ($e in (Case-De 'main-start'), (Tile 'settings')) { $r = $e.Current.BoundingRectangle; $k = [Pe]::Point([int]$r.X + 2, [int]($r.Y + $r.Height / 2)); "  couleur : $('{0:X6}' -f $k)" | Out-Host; if ($k -eq 0x006400) { $ok = $false } }; $ok }
Check 'devant le jeu' (Devant-Jeu)
function Au-Jeu($quoi) { Attendre "$quoi : les docks repartent" { -not (Case-De 'main-start') -and -not (Tile 'settings') -and -not (Tile 'find') }; $qui = [uint32]0; [void][Qui]::GetWindowThreadProcessId([Bw]::GetForegroundWindow(), [ref]$qui); Check "$quoi : le jeu reprend la main" ($qui -eq $jeu.Id) }
Add-Type 'using System; using System.Runtime.InteropServices; public static class Qui { [DllImport("user32")] public static extern uint GetWindowThreadProcessId(IntPtr h, out uint p); }'
Keys 0x5B; Au-Jeu 'Windows à nouveau'; Shot 'D7-retour-au-jeu'
Keys 0x5B; Attendre 'il revient encore' { (Applis).Count -gt 5 }; Keys 0x1B; Au-Jeu 'Échap'
Keys 0x5B; Attendre 'et encore' { (Applis).Count -gt 5 }; Click-At 300 300; Au-Jeu 'un clic dans le jeu'
Keys 0x11 0x1B; Attendre 'le menu de Windows ouvert malgré tout (Ctrl + Échap) : celui du dock prend sa place' { (Applis).Count -gt 5 -and (Devant) -ne 'Windows.UI.Core.CoreWindow' }; Start-Sleep 1; Shot 'D7-remplace'; Check 'et il reste ouvert' ((Applis).Count -gt 5); Check 'avec les docks' ((Case-De 'main-start') -and (Tile 'settings')); Check 'devant le jeu, pas derrière' (Devant-Jeu); Keys 0x1B; Au-Jeu 'refermé'
Stop-Process $jeu; Attendre 'il revient après' { Case-De 'main-start' }

# Réglages : rendre la barre, la remplacer à nouveau
# Toutes les icônes d'une seule couleur
function Teinte($id) { $r = (Case-De $id).Current.BoundingRectangle; if (-not $r.Width) { $r = (Tile $id).Current.BoundingRectangle }; $im = New-Object Drawing.Bitmap 1, 1; [Drawing.Graphics]::FromImage($im).CopyFromScreen([int]($r.X + $r.Width / 2), [int]($r.Y + $r.Height * .14), 0, 0, $im.Size); $q = $im.GetPixel(0, 0); $im.Dispose(); $q }
function Rouge($q) { $q.R -gt 190 -and $q.G -lt 120 -and $q.B -lt 120 }; function Verte($q) { $q.G -gt 150 -and $q.R -lt 120 -and $q.B -lt 140 }
$avant = Teinte 'downloads'; Ouvrir 'look'; Shot 'DT-origine'; Click-Named-Button 'Rouge'; Start-Sleep 3; [U]::SetCursorPos(300, 500) | Out-Null; Start-Sleep 1; Shot 'DT-rouge-reglages'
foreach ($n in 'downloads', 'lyrics', 'trash') { $q = Teinte $n; "Teinte de $n : $($q.R) $($q.G) $($q.B)"; Check "$n en rouge" (Rouge $q) }; Fermer; Click-Tile 'tools'; [U]::SetCursorPos(300, 500) | Out-Null; Start-Sleep 2; Shot 'DT-rouge-outils'; Outside
Keys 0x5B; Attendre 'le menu Démarrer s''ouvre' { (Applis).Count -gt 5 }; Start-Sleep 4; Shot 'DT-rouge-demarrer'; Keys 0x1B; Start-Sleep 1
Ouvrir 'look'; foreach ($n in 'Noir', 'Jaune', 'Bleu') { Click-Named-Button $n; Start-Sleep 2; Shot "DT-$n"; Check "$n : le curseur de teinte la suit" ([bool]($A::RootElement.FindAll($T::Children, $c1) | ? { $_.FindFirst($T::Descendants, (New-Object Windows.Automation.AndCondition (New-Object Windows.Automation.PropertyCondition $A::NameProperty, 'Teinte'), (New-Object Windows.Automation.PropertyCondition $A::ControlTypeProperty, ([Windows.Automation.ControlType]::Slider)))) })) }; Click-Named-Button 'Transparent'; Start-Sleep 3; [U]::SetCursorPos(300, 500) | Out-Null; Start-Sleep 1; Shot 'DT-transparent-reglages'; $q = Teinte 'downloads'; "Transparent : $($q.R) $($q.G) $($q.B)"; Check 'transparent : plus de couleur' ([Math]::Max($q.R, [Math]::Max($q.G, $q.B)) - [Math]::Min($q.R, [Math]::Min($q.G, $q.B)) -lt 50); Click-Row 'Style du verre : Liquid Glass'; Start-Sleep 3; Fermer; Keys 0x5B; Start-Sleep 4; Shot 'DT-transparent-verre'; Keys 0x1B; Click-Tile 'settings'; Start-Sleep 1; Click-Tile 'cc-dark'; Start-Sleep 4; Outside; Keys 0x5B; Start-Sleep 4; Shot 'DT-transparent-clair'; Keys 0x1B; Click-Tile 'settings'; Start-Sleep 1; Click-Tile 'cc-dark'; Start-Sleep 3; Outside; Ouvrir 'look'; Click-Row 'Style du verre : Classique'; Start-Sleep 2; Click-Named-Button 'Bleu'; Start-Sleep 2; Regler 'Teinte' 120; Start-Sleep 2; $q = Teinte 'downloads'; "Teinte à 120 : $($q.R) $($q.G) $($q.B)"; Shot 'DT-teinte'; Check 'une teinte libre' (Verte $q)
Click-Named-Button "Couleurs d'origine"; Start-Sleep 2; $q = Teinte 'downloads'; "Couleur rendue : $($q.Name), avant $($avant.Name)"; Check 'chacune retrouve ses couleurs' ($q.Name -eq $avant.Name); Fermer
# Le verre façon iOS : même fenêtres, autre bord ; chaque style garde ses réglages
function Regle-Verre { Get-Content "$env:APPDATA\Docks\settings.json" -Raw -Encoding UTF8 | ConvertFrom-Json }
function Nettete { $b = New-Object Drawing.Bitmap 210, 16; $g = [Drawing.Graphics]::FromImage($b); $g.CopyFromScreen(1080, 837, 0, 0, $b.Size); $m = 0; foreach ($y in 0..15) { $last = $b.GetPixel(0, $y).G; foreach ($x in 1..209) { $v = $b.GetPixel($x, $y).G; $m = [Math]::Max($m, [Math]::Abs($v - $last)); $last = $v } }; $g.Dispose(); $b.Dispose(); $m } # la barre d'état du Bloc-notes, vue à travers les réglages
Ouvrir 'look'; $op = (Regle-Verre).Opacity; Click-Row 'Style du verre : Liquid Glass'; Start-Sleep 3; [U]::SetCursorPos(300, 500) | Out-Null; Start-Sleep 1; Shot 'DL-reglages'; $net = Nettete; "Texte derrière les réglages, netteté : $net"; Check 'les réglages, déjà ouverts, floutent ce qui est derrière' ($net -lt 20); Check 'Liquid Glass choisi' ((Regle-Verre).Liquid); Check 'le vrai verre est là' (-not (Select-String -Path "$env:APPDATA\Docks\*.log" -Pattern 'Liquid Glass (indisponible|refusé)' -ErrorAction SilentlyContinue)); Check 'il se règle tout seul : ni opacité, ni flou' (-not (Curseur 'Opacité du fond') -and -not (Curseur 'Flou') -and [bool](Curseur 'Taille des icônes')); Fermer
Click-Tile 'settings'; Start-Sleep 3; Shot 'DL-panneau'; Click-Tile 'cc-dark'; Start-Sleep 4; Shot 'DL-panneau-clair'; Outside; Keys 0x5B; Attendre 'le menu Démarrer en Liquid Glass' { (Applis).Count -gt 5 }; Start-Sleep 3; Shot 'DL-demarrer-clair'; Keys 0x1B; Start-Sleep 1; Click-Tile 'settings'; Start-Sleep 1; Click-Tile 'cc-dark'; Start-Sleep 3; Outside; Keys 0x5B; Start-Sleep 4; Shot 'DL-demarrer'; Keys 0x1B; Start-Sleep 1
# Des rayures derrière le dock de droite et celui du bas : sur les bords, le verre les courbe ; au milieu il les laisse passer. Et elles bougent, il suit.
Set-Content "$env:TEMP\rayures.ps1" 'Add-Type -AssemblyName System.Windows.Forms, System.Drawing; $f = New-Object Windows.Forms.Form -Property @{ Text = "Rayures"; FormBorderStyle = "None"; StartPosition = "Manual"; Location = "1300,300"; Size = "620,780"; BackColor = "White" }; $f.Add_Paint({ param($s, $e) for ($y = 0; $y -lt 780; $y += 40) { $e.Graphics.FillRectangle([Drawing.Brushes]::SeaGreen, 0, $y, 620, 20) }; for ($y = 0; $y -lt 780; $y += 80) { $e.Graphics.DrawString("Le verre courbe la lumière sur ses bords et laisse voir le texte au milieu.", (New-Object Drawing.Font "Segoe UI", 12), [Drawing.Brushes]::Black, 4, $y + 18) } }); $f.Add_Shown({ $f.Activate() }); [Windows.Forms.Application]::Run($f)' -Encoding UTF8
function Bord-Verre { [U]::SetCursorPos(300, 500) | Out-Null; Start-Sleep 1; $r = (Tile 'settings').Current.BoundingRectangle; $b = New-Object Drawing.Bitmap 1, 300; $g = [Drawing.Graphics]::FromImage($b); $g.CopyFromScreen([int]$r.X - 3, 400, 0, 0, $b.Size); $l = 0..299 | % { $b.GetPixel(0, $_).G }; $g.Dispose(); $b.Dispose(); , $l } # la bande de verre à gauche des cases
function Ecart($x, $y) { $n = 0; 0..299 | % { if ([Math]::Abs($x[$_] - $y[$_]) -gt 6) { $n++ } }; $n }
$v0 = Bord-Verre; $ray = Start-Process powershell -ArgumentList '-NoProfile', '-WindowStyle', 'Hidden', '-ExecutionPolicy', 'Bypass', '-File', "$env:TEMP\rayures.ps1" -PassThru; Start-Sleep 6; $v1 = Bord-Verre; $n = Ecart $v0 $v1; "Verre changé par une fenêtre ouverte derrière : $n / 300"; Check 'une fenêtre s''ouvre derrière : le verre la montre' ($n -gt 100); Shot 'DL-rayures'; Click-Tile 'settings'; Start-Sleep 3; Shot 'DL-rayures-panneau'; Outside; Start-Sleep 1
Pese 'en Liquid Glass' 15; Stop-Process $ray; Start-Sleep 2; Shot 'DL-rayures-parties'; $n = Ecart $v0 (Bord-Verre); "Verre encore changé après sa fermeture : $n / 300"; Check 'et l''oublie quand elle se ferme' ($n -lt 60)
Ouvrir 'look'; Click-Row 'Style du verre : Classique'; Start-Sleep 2; Check 'et on revient au verre d''avant' (-not (Regle-Verre).Liquid); Check 'avec ses réglages' ([bool](Curseur 'Opacité du fond') -and [bool](Curseur 'Flou') -and (Regle-Verre).Opacity -eq $op); Shot 'DL-classique'; Fermer
Ouvrir 'main'; Shot 'D8-reglages'; Click-Named 'Remplacer la barre de Windows'; Attendre 'réglage coupé : la barre de Windows revient' { (Barre) -and @(Win 'main').Count -eq 0 }; Start-Sleep 2; "Bas : $(Bas)"; Shot 'D8-barre-rendue'; Check 'avec sa place' ((Bas) -eq 1032); Check 'et ses icônes' ((Promues) -eq $pr); $c = [Pe]::Point(1500, 1060); "Couleur de la barre : $('{0:X6}' -f $c)"; Check 'et on la voit' (($c -band 0xFF) -gt 200 -and (($c -shr 8) -band 0xFF) -gt 200); Check 'l''heure revient dans le dock de droite' ([bool](Tile 'clock'))
Click-Named 'Remplacer la barre de Windows'; Attendre 'réglage remis : le dock revient' { -not (Barre) -and @(Win 'main').Count -eq 1 }
Regler 'Hauteur de la barre' 24; Regler 'Espace autour' 0; Start-Sleep 2; Shot 'D8-barre-fine'; "Bas, barre fine : $(Bas)"; Check 'une barre fine prend 32 pixels' ((Bas) -eq 1048); Regler 'Hauteur de la barre' 32; Regler 'Espace autour' 4; Start-Sleep 2; Shot 'D8-barre-moyenne'; Regler 'Hauteur de la barre' 42; Regler 'Espace autour' 7; Start-Sleep 2; Check 'et revient à sa hauteur' ((Bas) -eq 1010)
Click-Named 'Masquer automatiquement'; Fermer; Repos; Start-Sleep 2; "Bas, masqué : $(Bas)"; Shot 'D9-masque'; Check 'masqué : toute la hauteur est libre' ((Bas) -ge 1078); [U]::SetCursorPos(960, 1079) | Out-Null; Start-Sleep 2; Shot 'D9-revenu'
function Levee { $e = Case-De 'main-start'; if ($e) { $r = $e.Current.BoundingRectangle; $r.Height -ge 30 -and $r.Bottom -le 1080 } else { $false } }
[U]::SetCursorPos(300, 500) | Out-Null; Attendre 'la souris partie, elle se range' { -not (Levee) }; Keys 0x5B; Attendre 'touche Windows : la barre vient avec le menu' { Levee }; Start-Sleep 1; Shot 'D9-touche-windows'; Check 'et elle y reste' (Levee); Keys 0x1B; Attendre 'le menu fermé, elle se range' { -not (Levee) }
Ouvrir 'main'; Click-Named 'Masquer automatiquement'; Fermer; Start-Sleep 1

# Arrêt brutal : le gardien rend la barre. Puis un arrêt normal.
Check 'le gardien veille' (@(Get-Process Docks).Count -eq 2); "Gardien : $((Get-Process Docks | ? { $_.Id -ne $p.Id }).WorkingSet64 / 1MB) Mo"; Stop-Process -Id $p.Id -Force; Attendre 'arrêt brutal : la barre de Windows revient' { Barre }; Start-Sleep 2; Check 'avec sa place, là aussi' ((Bas) -eq 1032); Check 'et bien visible' ((([Pe]::Point(1500, 1060)) -band 0xFF) -gt 200); Check 'et le gardien s''en va' (@(Get-Process Docks -ErrorAction SilentlyContinue).Count -eq 0)
$p = Start-Process $Exe -PassThru; Start-Sleep 8; Suivre; Check 'relancé : le dock principal est là' (@(Win 'main').Count -eq 1 -and -not (Barre))
Repos; $c = Center (Case-De 'main-find'); Click-At $c[0] $c[1] $true; Start-Sleep 1; Shot 'D10-menu'; Keys 0x1B; $c = Center (Tile 'settings'); Click-At ([int]$c[0]) ([int]$c[1]) $true; Click-Row 'Quitter Docks'; Attendre 'dock quitté : la barre revient' { Barre }; Attendre 'plus rien ne tourne' { @(Get-Process Docks -ErrorAction SilentlyContinue).Count -eq 0 }
# Le dock d'un autre écran : seulement les applications ouvertes
$env:DOCKS_ECRAN2 = '1'; $p = Start-Process $Exe -PassThru; Start-Sleep 8; Suivre; Attendre 'autre écran : l''appli ouverte est dans son dock' { Case-De 'win:*notepad*' }; Shot 'D11-sans-double'; "À droite : $((Droite | % Name) -join ', ') ; en bas : $((En-Bas | % Name) -join ', ')"; Check 'et pas à droite' (-not (Droite | ? { $_.AutomationId -like 'run:*notepad*' })); Check 'aucun logo en double, là non plus' ((Doubles).Count -eq 0)
Start-Process explorer.exe C:\Windows\Media; Attendre 'une appli épinglée ailleurs, ouverte sur cet écran, y est aussi' { Case-De 'win:*explorer*' }; Start-Sleep 3; Check 'et elle y reste' ([bool](Case-De 'win:*explorer*')); Shot 'D11-epinglee'; Check 'elle est bien épinglée à droite' ([bool](Droite | ? { $_.AutomationId -like 'fav:*explorer*' })); (New-Object -ComObject Shell.Application).Windows() | % { $_.Quit() }; Attendre 'fermée : elle quitte cet écran' { -not (Case-De 'win:*explorer*') }; Check 'mais reste épinglée' ([bool](Droite | ? { $_.AutomationId -like 'fav:*explorer*' }))
Ouvrir 'dock'; Click-Named 'Pas de doublon entre les barres'; Fermer; Attendre 'autre écran : l''appli ouverte y est' { Case-De 'win:*notepad*' }; Shot 'D11-autre-ecran'; "Cases : $((Cases) -join ', ')"; Check 'sans les applis épinglées' (-not (Case-De 'pin:*'))
# Ses applis ouvertes se rangent aussi en glissant, et y restent après un redémarrage
function Ouvertes { @((Cases) | ? { $_ -like 'win:*' }) }; function Glisser-Fin { Repos; $l = Ouvertes; $c = Center (Tile $l[0]); $d = Center (Tile $l[-1]); Drag ([int]$c[0]) ([int]$c[1]) ([int]$d[0] + 30) ([int]$c[1]) }
Attendre 'la fenêtre des Réglages a quitté le dock' { -not (Case-De 'win:*Docks.exe') }; $av = Ouvertes; Check 'plusieurs applis ouvertes' ($av.Count -ge 2); Glisser-Fin; $ap = Ouvertes; "Avant : $($av -join ', ') ; après : $($ap -join ', ')"; Check 'une appli ouverte se range en glissant' ($ap[-1] -eq $av[0] -and $ap.Count -eq $av.Count); Start-Sleep 3; Check 'et y reste' (((Ouvertes) -join ' ') -eq ($ap -join ' ')); Shot 'D11-range'
$c = Center (Tile $ap[0]); Drag ([int]$c[0]) ([int]$c[1]) ([int]$c[0]) ([int]$c[1] - 220); Check 'vers le haut, une appli ouverte ne part pas' (((Ouvertes) -join ' ') -eq ($ap -join ' '))
Stop-Process $p; Start-Sleep 2; $p = Start-Process $Exe -PassThru; Start-Sleep 8; Suivre; Attendre 'l''ordre des applis ouvertes est gardé' { ((Ouvertes) -join ' ') -eq ($ap -join ' ') }
$c = Center (Case-De 'main-find'); Click-At $c[0] $c[1] $true; Start-Sleep 1; Click-Row 'Bloquer les emplacements'; Start-Sleep 1; Glisser-Fin; Check 'bloqué : elles ne bougent plus' (((Ouvertes) -join ' ') -eq ($ap -join ' ')); $c = Center (Case-De 'main-find'); Click-At $c[0] $c[1] $true; Start-Sleep 1; Click-Row 'Débloquer les emplacements'; Start-Sleep 1
Ouvrir 'dock'; Click-Named 'Pas de doublon entre les barres'; Fermer; Stop-Process $p; $env:DOCKS_ECRAN2 = $null; Start-Sleep 2
$p = Start-Process $Exe -PassThru; Start-Sleep 8; Suivre
}
if ($Partie -eq 15) {
# Coup d'œil, toutes les fenêtres étalées, pastilles
$d = "$env:TEMP\Coup d'oeil"; New-Item -ItemType Directory -Force "$d\d dossier" | Out-Null; Set-Content "$d\d dossier\x.txt" 'x'
$im = New-Object Drawing.Bitmap 1600, 900; $g = [Drawing.Graphics]::FromImage($im); $br = New-Object Drawing.Drawing2D.LinearGradientBrush (New-Object Drawing.Rectangle 0, 0, 1600, 900), ([Drawing.Color]::OrangeRed), ([Drawing.Color]::MidnightBlue), 40; $g.FillRectangle($br, 0, 0, 1600, 900); $g.Dispose(); $im.Save("$d\a photo.png")
# La même, enregistrée couchée comme le fait un téléphone
$pi = [Runtime.Serialization.FormatterServices]::GetUninitializedObject([Drawing.Imaging.PropertyItem]); $pi.Id = 0x112; $pi.Type = 3; $pi.Len = 2; $pi.Value = [byte[]](6, 0); $im.SetPropertyItem($pi); $im.Save("$d\b couchee.jpg", [Drawing.Imaging.ImageFormat]::Jpeg); $im.Dispose()
Set-Content "$d\c texte.txt" ((1..200 | % { "Ligne $_ : été, œuf, à côté" }) -join "`r`n") -Encoding UTF8
$pdf = "%PDF-1.4`n"; $pos = @(); $flux = 'BT /F1 48 Tf 72 700 Td (Coup) Tj ET'
foreach ($o in '<</Type/Catalog/Pages 2 0 R>>', '<</Type/Pages/Kids[3 0 R 6 0 R]/Count 2>>', '<</Type/Page/Parent 2 0 R/MediaBox[0 0 612 792]/Contents 4 0 R/Resources<</Font<</F1 5 0 R>>>>>>', "<</Length $($flux.Length)>>`nstream`n$flux`nendstream", '<</Type/Font/Subtype/Type1/BaseFont/Helvetica>>', '<</Type/Page/Parent 2 0 R/MediaBox[0 0 612 792]/Contents 4 0 R/Resources<</Font<</F1 5 0 R>>>>>>') { $pos += $pdf.Length; $pdf += "$($pos.Count) 0 obj`n$o`nendobj`n" }
$xr = $pdf.Length; $pdf += "xref`n0 7`n0000000000 65535 f `n" + (($pos | % { '{0:0000000000} 00000 n ' -f $_ }) -join "`n") + "`ntrailer<</Size 7/Root 1 0 R>>`nstartxref`n$xr`n%%EOF"; [IO.File]::WriteAllText("$d\e pages.pdf", $pdf, [Text.Encoding]::ASCII)
Compress-Archive "$d\a photo.png" "$d\f archive.zip" -Force
Explorer-Sur "$d\a photo.png"; "Devant : $([Ex]::Classe([Ex]::GetForegroundWindow()))"; Keys 0x20; $t0 = Get-Date; while (-not (Dans-Apercu 'glance-photo') -and ((Get-Date) - $t0).TotalSeconds -lt 10) { Start-Sleep -Milliseconds 200 }; Start-Sleep 1; $r = @(Win 'glance')[0].Current.BoundingRectangle; "Aperçu : $(Apercu), $r"; Shot 'S01-photo'; Check 'Espace montre la photo' ((Apercu) -eq 'a photo.png' -and [bool](Dans-Apercu 'glance-photo')); Check 'au milieu de l''écran' ([math]::Abs($r.X + $r.Width / 2 - 960) -lt 60)
Check 'l''Explorateur garde le clavier' ([Ex]::GetForegroundWindow() -eq $ex)
Keys 0x28; Start-Sleep 1; $q = (Dans-Apercu 'glance-photo').Current.BoundingRectangle; "Flèche : $(Apercu), $q"; Shot 'S02-couchee'; Check 'la flèche passe à la suivante' ((Apercu) -eq 'b couchee.jpg'); Check 'une photo couchée est redressée' ($q.Height -gt $q.Width)
Keys 0x28; Start-Sleep 1; "Flèche : $(Apercu)"; Shot 'S03-texte'; Check 'puis au texte, avec ses accents' ((Dans-Apercu 'glance-text').Current.Name -like 'Ligne 1 : été, œuf*')
foreach ($i in 1..6) { if ((Apercu) -eq 'e pages.pdf') { break }; Suivant }; Start-Sleep 1; Shot 'S04-pdf'; Check 'puis au PDF' ((Apercu) -eq 'e pages.pdf'); $q = (Dans-Apercu 'glance-page').Current.BoundingRectangle; $bm = New-Object Drawing.Bitmap 300, 160; [Drawing.Graphics]::FromImage($bm).CopyFromScreen([int]$q.X + 60, [int]$q.Y + 20, 0, 0, (New-Object Drawing.Size 300, 160)); $noirs = 0; foreach ($x in 0..299) { foreach ($y in 0..159) { if ($bm.GetPixel($x, $y).R -lt 90) { $noirs++ } } }; "Points d'encre : $noirs"; Check 'dont la page est dessinée' ($noirs -gt 300)
foreach ($i in 1..6) { if ((Apercu) -eq 'f archive.zip') { break }; Suivant }; Shot 'S05-archive'; Check 'une archive montre sa taille' ((Dans-Apercu 'glance-size').Current.Name -match 'octets|Ko')
Keys 0x20; Check 'Espace referme' (@(Win 'glance').Count -eq 0); Keys 0x20; Start-Sleep 1; Check 'et rouvre' (@(Win 'glance').Count -eq 1); Keys 0x1B; Check 'Échap referme' (@(Win 'glance').Count -eq 0)
Keys 0x71; Keys 0x5A; Keys 0x20; Check 'pas pendant qu''on renomme' (@(Win 'glance').Count -eq 0); Keys 0x1B; Start-Sleep 1; Check 'le fichier garde son nom' (Test-Path "$d\f archive.zip")
Keys 0x20; Start-Sleep 1; Mettre-Devant (Get-Process -Id $note.Id).MainWindowHandle; Start-Sleep 1; Check 'il part quand on change de fenêtre' (@(Win 'glance').Count -eq 0); Keys 0x20; Check 'et Espace écrit normalement ailleurs' (@(Win 'glance').Count -eq 0)
# Sur le menu Téléchargements
function Par-Nom($n) { foreach ($w in $A::RootElement.FindAll($T::Children, $c1)) { $e = $w.FindFirst($T::Descendants, (New-Object Windows.Automation.PropertyCondition $A::NameProperty, $n)); if ($e) { return $e } } }
$dl = "$env:USERPROFILE\Downloads"; New-Item -ItemType Directory -Force $dl | Out-Null; Copy-Item "$d\a photo.png", "$d\c texte.txt" $dl; Start-Sleep 1; (Get-Item "$dl\a photo.png").LastWriteTime = Get-Date; Click-Tile 'downloads'; Start-Sleep 3; $c = Center (Par-Nom 'a photo.png'); [U]::SetCursorPos([int]$c[0], [int]$c[1]) | Out-Null; Start-Sleep 1; Keys 0x20; Start-Sleep 1; Shot 'S06-telechargements'; "Téléchargements : $(Apercu)"; Check 'Espace sur le fichier survolé' ((Apercu) -eq 'a photo.png')
"Placés : photo en $((Center (Par-Nom 'a photo.png')) -join ','), texte en $((Center (Par-Nom 'c texte.txt')) -join ','), clavier sur $($A::FocusedElement.Current.Name)"; [U]::SetCursorPos(300, 1000) | Out-Null; Suivant 0x27; Check 'les flèches passent aux autres' ((Apercu) -and (Apercu) -ne 'a photo.png'); foreach ($i in 1..4) { Suivant 0x25; Check "retour $i" ((Apercu) -eq 'a photo.png'); Suivant 0x27; Check "aller $i" ((Apercu) -eq 'c texte.txt') }; Suivant 0x25; [U]::SetCursorPos([int]$c[0], [int]$c[1]) | Out-Null; Start-Sleep 1; Suivant 0x27; Start-Sleep 1; Check 'même quand la souris reste sur le premier' ((Apercu) -eq 'c texte.txt'); Keys 0x1B; Check 'Échap ferme l''aperçu, pas le menu' (@(Win 'glance').Count -eq 0 -and [bool](Par-Nom 'a photo.png')); Outside

# Toutes les fenêtres étalées
$n2 = Start-Process notepad -PassThru; $n3 = Start-Process notepad -PassThru; Start-Sleep 5; [void][Ex]::ShowWindow((Get-Process -Id $n3.Id).MainWindowHandle, 6); Start-Sleep 1
function Etalees { $w = @(Win 'stage')[0]; if ($w) { @($w.FindAll($T::Descendants, (New-Object Windows.Automation.PropertyCondition $A::AutomationIdProperty, 'stage-window'))) } }
[U]::SetCursorPos(960, 1010) | Out-Null; $av = [Ex]::GetForegroundWindow(); [U]::keybd_event(0x5B, 0, 0, [IntPtr]::Zero); [U]::keybd_event(9, 0, 0, [IntPtr]::Zero); Start-Sleep -Milliseconds 130; Shot 'S07-etaler-depart'; [U]::keybd_event(9, 0, 2, [IntPtr]::Zero); [U]::keybd_event(0x5B, 0, 2, [IntPtr]::Zero); Start-Sleep 2; $e = Etalees; Shot 'S08-etalees'; "Fenêtres : $(@($e | % { $_.Current.Name }) -join ' | ')"; Check 'Win + Tab étale toutes les fenêtres' (@($e).Count -ge 4); $q = Center (Tile 'settings'); $sous = [Ex]::Dessous([int]$q[0], [int]$q[1]); $et = @(Win 'stage')[0].Current.NativeWindowHandle; "Sous la souris, au dock : $sous ; fenêtres étalées : $et"; Check 'le dock reste par-dessus' ([int]$sous -ne $et -and (Get-Process -Id ([Ex]::Programme($sous))).ProcessName -eq 'Docks')
$rs = @($e | % { $_.Current.BoundingRectangle }); $over = 0; foreach ($i in 0..($rs.Count - 1)) { foreach ($j in 0..($rs.Count - 1)) { if ($i -lt $j -and $rs[$i].IntersectsWith($rs[$j]) -and [Windows.Rect]::Intersect($rs[$i], $rs[$j]).Width -gt 2) { $over++ } } }; Check 'aucune n''en couvre une autre' ($over -eq 0)
Keys 0x1B; Start-Sleep 1; Check 'Échap referme' (@(Win 'stage').Count -eq 0); "Devant : $([Ex]::GetForegroundWindow()), avant : $av"; Check 'et rend la même fenêtre' ([Ex]::GetForegroundWindow() -eq $av)
Keys 0x5B 9; Start-Sleep 1; $e = @(Etalees | ? { $_.Current.Name -like "*Coup d'oeil*" })[0]; $c = Center $e; [U]::SetCursorPos([int]$c[0], [int]$c[1]) | Out-Null; Start-Sleep 1; Shot 'S09-survol'; Click-At $c[0] $c[1]; Start-Sleep 1; Check 'un clic va sur la fenêtre choisie' ([Ex]::GetForegroundWindow() -eq $ex -and @(Win 'stage').Count -eq 0)
Keys 0x5B 9; Start-Sleep 1; $nb = @(Etalees).Count; $e = @(Etalees | ? { $_.Current.Name -like "*Coup d'oeil*" })[0]; $c = Center $e; [U]::SetCursorPos([int]$c[0], [int]$c[1]) | Out-Null; Start-Sleep 1; $c = Center ($e.FindFirst($T::Descendants, (New-Object Windows.Automation.PropertyCondition $A::AutomationIdProperty, 'stage-close'))); Click-At $c[0] $c[1]; Start-Sleep 3; Shot 'SA0-fermee'; Check 'la croix ferme la fenêtre' (-not [Ex]::IsWindow($ex)); Check 'les autres se rangent' (@(Etalees).Count -eq $nb - 1)
Keys 0x27; Keys 0x0D; Start-Sleep 1; "Au clavier : $([Ex]::Classe([Ex]::GetForegroundWindow()))"; Check 'flèche et Entrée choisissent aussi' (@(Win 'stage').Count -eq 0 -and [Ex]::Classe([Ex]::GetForegroundWindow()) -eq 'Notepad')
Outil 'mission'; Start-Sleep 1; Check 'le bouton des Outils aussi' (@(Win 'stage').Count -eq 1); Keys 0x5B 9; Start-Sleep 1; Check 'Win + Tab referme' (@(Win 'stage').Count -eq 0)
Ouvrir 'keys'; Shot 'SA1-reglages'; Fermer

# Le nombre écrit dans le titre de la fenêtre
function Case-Np { foreach ($w in $A::RootElement.FindAll($T::Children, $c1)) { foreach ($e in $w.FindAll($T::Descendants, [Windows.Automation.Condition]::TrueCondition)) { if ($e.Current.AutomationId -like 'run:*notepad*') { return $e } } } }
$h = (Get-Process -Id $n2.Id).MainWindowHandle; [void][Ex]::SendMessage($h, 0xC, [IntPtr]::Zero, '(12) Notepad'); [U]::SetCursorPos(300, 1000) | Out-Null; Start-Sleep 3; $v = (Case-Np).Current; "Case : $($v.Name), pastille '$($v.ItemStatus)'"; Shot '96-pastille'; Check 'la pastille montre le nombre du titre' ($v.ItemStatus -eq '12')
[void][Ex]::SendMessage($h, 0xC, [IntPtr]::Zero, '(3) devis - Notepad'); Start-Sleep 3; Check 'un nom de fichier n''est pas un nombre' ((Case-Np).Current.ItemStatus -eq '')
}
if ($Partie -in 0, 12) {
# Voicemeeter : dès qu'il est ouvert, le son et le micro du dock agissent sur lui
function Vm($n) { $l = Get-Content "$env:DOCKS_VOICEMEETER\etat.txt" | ? { $_.StartsWith("$n=") }; [double]::Parse($l.Split('=')[1], [Globalization.CultureInfo]::InvariantCulture) }
function Curseur($n) { foreach ($w in $A::RootElement.FindAll($T::Children, $c1)) { $e = $w.FindFirst($T::Descendants, (New-Object Windows.Automation.PropertyCondition $A::NameProperty, $n)); if ($e) { return $e.GetCurrentPattern([Windows.Automation.RangeValuePattern]::Pattern) } } }
Outside; Set-Content "$env:DOCKS_VOICEMEETER\ouvert.txt" 1; Start-Sleep 7; Click-Tile 'settings'; Start-Sleep 2; Shot 'V1-voicemeeter'
$k = Curseur 'Volume'; "Curseur : $($k.Current.Value)"; Check 'le curseur montre le niveau de la sortie A1' ([Math]::Abs($k.Current.Value - .5) -lt .02)
$k.SetValue(1); Start-Sleep 1; Check 'au maximum : 0 dB' ((Vm 'Bus[0].Gain') -eq 0); $k.SetValue(.25); Start-Sleep 1; "A1 : $(Vm 'Bus[0].Gain') dB"; Check 'au quart : 20 dB de moins' ([Math]::Abs((Vm 'Bus[0].Gain') + 20) -lt .3)
Click-Tile 'cc-mute'; Check 'le son se coupe dans Voicemeeter' ((Vm 'Bus[0].Mute') -eq 1); Click-Tile 'cc-mute'; Check 'et se remet' ((Vm 'Bus[0].Mute') -eq 0)
Check 'le micro est actif' ((State 'cc-mic') -eq 'activé'); Click-Tile 'cc-mic'; Start-Sleep 1; Check 'le micro se coupe dans Voicemeeter' ((Vm 'Strip[0].Mute') -eq 1 -and (State 'cc-mic') -eq 'désactivé'); Click-Tile 'cc-mic'; Check 'et se remet aussi' ((Vm 'Strip[0].Mute') -eq 0)
Click-Tile 'cc-outs'; Start-Sleep 1; Shot 'V2-sorties'; Click-Row 'A2  ·  Salon'; Start-Sleep 1; (Curseur 'Volume').SetValue(.5); Start-Sleep 1; Check 'choisir A2 : le curseur la règle, et elle seule' ([Math]::Abs((Vm 'Bus[1].Gain') + 10) -lt .3 -and [Math]::Abs((Vm 'Bus[0].Gain') + 20) -lt .3)
Shot 'V3-son'; (Curseur 'Niveau du micro').SetValue(.5); Start-Sleep 1; Check 'le niveau du micro se règle' ([Math]::Abs((Vm 'Strip[0].Gain') + 10) -lt .3)
Click-Named 'Régler Voicemeeter'; Start-Sleep 1; $av = Vm 'Bus[1].Gain'; $k = Curseur 'Volume'; if ($k) { $k.SetValue(.8) }; Start-Sleep 1; Check 'réglage coupé : Voicemeeter n''est plus touché' ((Vm 'Bus[1].Gain') -eq $av); Click-Named 'Régler Voicemeeter'; Outside
# Les touches du volume : la bulle du dock, façon Mac, et Voicemeeter qui suit
function Vite($k) { [U]::keybd_event($k, 0, 0, [IntPtr]::Zero); Start-Sleep -Milliseconds 40; [U]::keybd_event($k, 0, 2, [IntPtr]::Zero); Start-Sleep -Milliseconds 40 } # la bulle ne reste qu'un instant
function Bulle-Son { @(Win 'loud')[0] }
$k = $null; Click-Tile 'settings'; Start-Sleep 1; (Curseur 'Volume').SetValue(.5); Start-Sleep 1; Outside; Start-Sleep 1; Check 'pas de bulle quand on règle dans le dock' (-not (Bulle-Son)); $av = Vm 'Bus[1].Gain'
Vite 0xAF; Start-Sleep -Milliseconds 400; $e = Bulle-Son; Check 'volume plus : la bulle du dock' ([bool]$e); Check 'elle dit 52 %' ($e.Current.ItemStatus -eq '52 %'); $r = $e.Current.BoundingRectangle; "Bulle : $r"; Shot 'D6-bulle'; Check 'au milieu en bas' ([Math]::Abs($r.X + $r.Width / 2 - 960) -lt 4 -and $r.Y -gt 650 -and $r.Bottom -lt 1000)
Start-Sleep -Milliseconds 400; Check 'le son monte dans Voicemeeter' ((Vm 'Bus[1].Gain') -gt $av); 1..10 | % { Vite 0xAF }; Start-Sleep -Milliseconds 300; Check 'elle suit la touche répétée' ((Bulle-Son).Current.ItemStatus -eq '72 %'); Shot 'V6-bulle-monte'
Vite 0xAD; Start-Sleep -Milliseconds 400; Check 'muet' ((Bulle-Son).Current.ItemStatus -eq 'muet' -and (Vm 'Bus[1].Mute') -eq 1); Shot 'V7-muet'; Vite 0xAE; Start-Sleep -Milliseconds 400; Check 'moins remet le son' ((Bulle-Son).Current.ItemStatus -eq '70 %' -and (Vm 'Bus[1].Mute') -eq 0); Start-Sleep 3; Check 'puis elle s''en va' (-not (Bulle-Son))
Ouvrir 'keys'; Shot 'V8-reglage'; Click-Reglage 'Bulle du volume façon Mac'; Fermer; Keys 0xAF; Start-Sleep 1; Check 'réglage coupé : Windows reprend ses touches' (-not (Bulle-Son)); Ouvrir 'keys'; Click-Reglage 'Bulle du volume façon Mac'; Fermer
# Le son changé ailleurs que par le dock : la molette d'un casque, la fenêtre de Voicemeeter…
function Ailleurs($n, $v) { Set-Content "$env:DOCKS_VOICEMEETER\regle.txt" "$n $v" }
[U]::SetCursorPos(300, 500) | Out-Null; Ailleurs 'Bus[1].Gain' -5; Start-Sleep -Milliseconds 700; $e = Bulle-Son; Check 'le son change ailleurs : la bulle vient' ([bool]$e); "Bulle : $($e.Current.Name), $($e.Current.ItemStatus)"; Check 'au bon niveau, avec un haut-parleur' ($e.Current.ItemStatus -eq '71 %' -and $e.Current.Name -eq 'Volume'); Start-Sleep 3; Check 'elle s''en va aussi' (-not (Bulle-Son))
Click-Tile 'settings'; Start-Sleep 1; Click-Tile 'cc-outs'; Start-Sleep 1; Click-Row 'A1*'; Start-Sleep 1; Outside; Start-Sleep 2; Check 'changer de sortie ne la montre pas' (-not (Bulle-Son))
[U]::SetCursorPos(300, 500) | Out-Null; Ailleurs 'Bus[0].Gain' -30; Start-Sleep -Milliseconds 700; $e = Bulle-Son; Check 'le casque : son symbole' ($e.Current.Name -eq 'Volume du casque' -and $e.Current.ItemStatus -eq '12 %'); Shot 'VA1-casque-bas'; Ailleurs 'Bus[0].Gain' -3; Start-Sleep -Milliseconds 700; Check 'la barre monte' ((Bulle-Son).Current.ItemStatus -eq '81 %'); Shot 'VA2-casque-haut'
Ailleurs 'Bus[0].Mute' 1; Start-Sleep -Milliseconds 700; Check 'coupé ailleurs' ((Bulle-Son).Current.ItemStatus -eq 'muet'); Shot 'VA3-casque-muet'; Ailleurs 'Bus[0].Mute' 0; Start-Sleep -Milliseconds 700
$r = (Bulle-Son).Current.BoundingRectangle; $y = [int]($r.Bottom - 26); [U]::SetCursorPos([int]($r.X + $r.Width / 2), $y) | Out-Null; Start-Sleep 3; Check 'la souris dessus la retient' ([bool](Bulle-Son)); Shot 'VA4-survol'
[U]::mouse_event(2, 0, 0, 0, [IntPtr]::Zero); Start-Sleep -Milliseconds 200; 1..10 | % { [U]::SetCursorPos([int]($r.X + $r.Width / 2 - 4 * $_), $y) | Out-Null; Start-Sleep -Milliseconds 30 }; Start-Sleep -Milliseconds 300; "À la souris : $((Bulle-Son).Current.ItemStatus), $(Vm 'Bus[0].Gain') dB"; Shot 'VA5-reglee'; [U]::mouse_event(4, 0, 0, 0, [IntPtr]::Zero); Check 'la barre se règle à la souris' ((Vm 'Bus[0].Gain') -lt -15 -and (Vm 'Bus[0].Gain') -gt -30); [U]::SetCursorPos(300, 500) | Out-Null; Start-Sleep 3; Check 'puis elle s''en va' (-not (Bulle-Son))
Ouvrir 'keys'; Click-Named-Button 'Son symbole : Haut-parleur' -montrer; Shot 'VA6-reglage'; Fermer; [U]::SetCursorPos(300, 500) | Out-Null; Vite 0xAF; Start-Sleep -Milliseconds 400; Check 'symbole choisi à la main' ((Bulle-Son).Current.Name -eq 'Volume'); Ouvrir 'keys'; Click-Named-Button 'Son symbole : Auto' -montrer; Fermer
# La molette sur la pochette
$lect = Lecteur; Start-Sleep 5; Click-Tile 'settings'; Start-Sleep 3; $c2 = New-Object Windows.Automation.PropertyCondition $A::NameProperty, 'Un titre de chanson assez long'; $r = $null; foreach ($w in $A::RootElement.FindAll($T::Children, $c1)) { $e = $w.FindFirst($T::Descendants, $c2); if ($e) { $r = $e.Current.BoundingRectangle } }
$g0 = Vm 'Bus[0].Gain'; Presse ($r.X + 20) ($r.Y - 30) 'cran+'; $e = Bulle-Son; "Molette sur la pochette : $g0 puis $(Vm 'Bus[0].Gain') dB, $($e.Current.ItemStatus)"; Check 'la molette sur la pochette monte le son' ((Vm 'Bus[0].Gain') -gt $g0); Check 'et la bulle le montre' ([bool]$e); Shot 'VA7-pochette'; Outside; Stop-Process $lect; Start-Sleep 2
Set-Content "$env:DOCKS_VOICEMEETER\ouvert.txt" 0; Start-Sleep 5; Click-Tile 'settings'; Start-Sleep 1; Shot 'V4-ferme'; Outside

# Une vraie sortie de son : cette machine n'en a pas, on y branche un câble virtuel. S'il ne s'installe pas, le reste des essais ne compte pas dessus.
Add-Type 'using System; using System.Runtime.InteropServices; public static class Vol {
[ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")] class E { }
[ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)] interface IE { void a(); [PreserveSig] int Get(int f, int r, out ID d); }
[ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)] interface ID { [PreserveSig] int Act(ref Guid g, int c, IntPtr p, [MarshalAs(UnmanagedType.IUnknown)] out object o); }
[ComImport, Guid("5CDF2C82-841E-4546-9722-0CF74078229A"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)] interface IV { void a(); void b(); void c(); void d(); void Set(float v, ref Guid g); void e(); void Get(out float v); void f(); void h(); void i(); void j(); void Mute([MarshalAs(UnmanagedType.Bool)] bool m, ref Guid g); }
static IV Now() { ID d; if (((IE)new E()).Get(0, 1, out d) != 0) return null; var g = typeof(IV).GUID; object o; return d.Act(ref g, 23, IntPtr.Zero, out o) == 0 ? (IV)o : null; }
public static bool On() { try { return Now() != null; } catch (Exception) { return false; } } static Guid none; public static void Set(float v) { Now().Set(v, ref none); } public static void Mute(bool m) { Now().Mute(m, ref none); } public static float Get() { float v; Now().Get(out v); return v; } }'
try {
  Start-Service audiosrv; $z = "$env:TEMP\cable"; Invoke-WebRequest 'https://download.vb-audio.com/Download_CABLE/VBCABLE_Driver_Pack45.zip' -OutFile "$z.zip" -TimeoutSec 60; Expand-Archive "$z.zip" $z -Force
  $sig = @(Get-ChildItem $z -Filter *.cat | % { (Get-AuthenticodeSignature $_.FullName).SignerCertificate } | ? { $_ } | Select-Object -Unique); $magasin = New-Object Security.Cryptography.X509Certificates.X509Store 'TrustedPublisher', 'LocalMachine'; $magasin.Open('ReadWrite'); $sig | % { $magasin.Add($_) }; $magasin.Close()
  $i = Start-Process "$z\VBCABLE_Setup_x64.exe" '-i -h' -WorkingDirectory $z -PassThru; if (-not $i.WaitForExit(90000)) { Stop-Process $i }; Start-Sleep 8
} catch { "Câble virtuel : $_" }
if ([Vol]::On()) {
  Shot 'VB0-cable'; Start-Sleep 3; [Vol]::Set(.3); Start-Sleep 3; [Vol]::Set(.6); Start-Sleep -Milliseconds 500; $e = Bulle-Son; Check 'vrai son : changé par une autre application, la bulle vient' ([bool]$e); "Bulle : $($e.Current.Name), $($e.Current.ItemStatus)"; Check 'vrai son : au bon niveau' ($e.Current.ItemStatus -eq '60 %'); Shot 'VB1-vrai-son'
  [Vol]::Mute($true); Start-Sleep -Milliseconds 500; Check 'vrai son : coupé' ((Bulle-Son).Current.ItemStatus -eq 'muet'); [Vol]::Mute($false); Start-Sleep 3; Check 'vrai son : puis elle s''en va' (-not (Bulle-Son))
  Vite 0xAF; Start-Sleep -Milliseconds 400; "Après la touche : $([Vol]::Get())"; Check 'vrai son : la touche monte de 2' ([Math]::Abs([Vol]::Get() - .62) -lt .011 -and (Bulle-Son).Current.ItemStatus -eq '62 %'); Start-Sleep 3
  Click-Tile 'settings'; Start-Sleep 1; (Curseur 'Volume').SetValue(.4); Start-Sleep -Milliseconds 500; Check 'vrai son : pas de bulle depuis le dock' (-not (Bulle-Son) -and [Math]::Abs([Vol]::Get() - .4) -lt .02); Outside
} else { 'VRAI SON NON ESSAYÉ : aucune sortie sur cette machine' }
}
if ($Partie -in 0, 16) {
# Dossiers de Windows façon Mac : ce que Windows montre à un autre programme, à chaque taille, puis à l'écran
$voir = "$env:TEMP\voir.ps1"; Set-Content $voir -Encoding UTF8 @'
Add-Type -AssemblyName System.Drawing
Add-Type 'using System; using System.Runtime.InteropServices; public static class Di {
[StructLayout(LayoutKind.Sequential)] public struct SZ { public int X, Y; } [ComImport, Guid("bcc18b79-ba16-442f-80c4-8a59c30c463b"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)] public interface F { [PreserveSig] int GetImage(SZ s, int f, out IntPtr h); }
[DllImport("shell32", CharSet = CharSet.Unicode)] static extern int SHCreateItemFromParsingName(string p, IntPtr c, ref Guid g, [MarshalAs(UnmanagedType.Interface)] out F o); [DllImport("gdi32")] public static extern bool DeleteObject(IntPtr h);
public static IntPtr Image(string p, int n, int flags) { var g = typeof(F).GUID; F o; if (SHCreateItemFromParsingName(p, IntPtr.Zero, ref g, out o) != 0) return IntPtr.Zero; IntPtr h; return o.GetImage(new SZ { X = n, Y = n }, flags, out h) == 0 ? h : IntPtr.Zero; } }'
function Teinte($f, $n, $mode) { $h = [Di]::Image($f, $n, $mode); if ($h -eq [IntPtr]::Zero) { return 'erreur' }; $b = [Drawing.Image]::FromHbitmap($h); $c = $b.GetPixel([int]($b.Width / 4), [int]($b.Height * .7)); $b.Dispose(); [void][Di]::DeleteObject($h); "$(if ($c.B -gt $c.R + 40) { 'bleu' } elseif ($c.R -gt $c.B + 40) { 'jaune' } else { 'autre' }) $($c.R),$($c.G),$($c.B)" }
foreach ($l in Get-Content "$env:TEMP\lieux.txt" -Encoding UTF8) { $n, $d = $l -split '\|'; "$n : icône 32 $(Teinte $d 32 4) ; icône 256 $(Teinte $d 256 4) ; aperçu 96 $(Teinte $d 96 0)" }
'@
$bur = [Environment]::GetFolderPath('Desktop'); $d = "$env:TEMP\Dossiers"; New-Item -ItemType Directory -Force "$d\Vide", "$d\Plein", "$bur\Projet" | Out-Null; Add-Type -AssemblyName System.Drawing
$b = New-Object Drawing.Bitmap 400, 300; $g = [Drawing.Graphics]::FromImage($b); $g.Clear([Drawing.Color]::Tomato); $b.Save("$d\Plein\photo.png"); Set-Content "$d\note.txt" 'Bonjour'
"vide|$d\Vide", "plein|$d\Plein", "bureau|$bur", "documents|$([Environment]::GetFolderPath('MyDocuments'))", "images|$([Environment]::GetFolderPath('MyPictures'))", "musique|$([Environment]::GetFolderPath('MyMusic'))", "videos|$([Environment]::GetFolderPath('MyVideos'))", "telechargements|$env:USERPROFILE\Downloads" | Set-Content "$env:TEMP\lieux.txt" -Encoding UTF8
function Attendre($quoi, $test) { $t0 = Get-Date; while (-not (& $test) -and ((Get-Date) - $t0).TotalSeconds -lt 20) { Start-Sleep -Milliseconds 200 }; Check $quoi ([bool](& $test)) }
function Bleus { $b = New-Object Drawing.Bitmap 90, 700; $g = [Drawing.Graphics]::FromImage($b); $g.CopyFromScreen(0, 0, 0, 0, $b.Size); $g.Dispose(); $n = 0; foreach ($x in 0..44) { foreach ($y in 0..349) { $q = $b.GetPixel(2 * $x, 2 * $y); if ([math]::Abs($q.R - 100) -lt 45 -and [math]::Abs($q.G - 192) -lt 30 -and $q.B -gt 225) { $n++ } } }; $b.Dispose(); $n } # le dossier « Projet » du bureau
function Teintes($quand) { $script:vu = @(powershell -NoProfile -ExecutionPolicy Bypass -File $voir); $quand; $vu | % { "  $_" } } # un programme neuf à chaque fois : le nôtre garderait les anciennes icônes
function Montre($nom) { Start-Process explorer "`"$d`""; Start-Sleep 4; $w = @((New-Object -ComObject Shell.Application).Windows())[0]; $w.Document.CurrentViewMode = 1; $w.Document.IconSize = 96; Start-Sleep 2; [U]::SetCursorPos(300, 1000) | Out-Null; Shot "SF-$nom-dossiers"; $w.Navigate($env:USERPROFILE); Start-Sleep 3; Shot "SF-$nom-profil"; $w.Quit(); Start-Sleep 1 }
$tous = 'HKLM:\Software\Microsoft\Windows\CurrentVersion\Explorer\Shell Icons'; $sien = 'HKCU:\Software\Classes\CLSID\{088e3905-0323-4b02-9826-5d99428e115f}\DefaultIcon'; $ini = "$([Environment]::GetFolderPath('MyDocuments'))\desktop.ini"
Check 'le dock propose de changer tous les dossiers' (Wait-Toast 'Dossiers façon Mac*'); Start-Sleep 1; Shot 'SF-proposition'; $c = Center (@(Win 'notif')[0]); [U]::SetCursorPos([int]$c[0], [int]$c[1]) | Out-Null # la souris dessus la retient
Teintes 'Avant l''accord :'; Check 'les dossiers connus sont déjà bleus' (-not ($vu[2..7] -match 'jaune|autre|erreur')); Check 'les autres attendent' (-not ($vu[0..1] -match 'bleu'))
$c = Center (@(Win 'notif')[0]); Click-At $c[0] $c[1]; Attendre 'tous les dossiers changés' { (Get-ItemProperty $tous -ErrorAction SilentlyContinue).'3' -like '*ProgramData*dossier*' }; Check 'et le dit' (Wait-Toast '*au prochain démarrage*'); Shot 'SF-fait'; Start-Sleep 3
Teintes 'Après :'; Check 'chaque dossier est bleu' (-not ($vu -match 'jaune|autre|erreur')); Montre 'mac'; Click-Tile 'downloads'; Start-Sleep 2; Shot 'SF-mac-dock'; Outside
Ouvrir 'look'; Shot 'SF-reglage'; Click-Reglage 'Dossiers de Windows façon Mac'; Attendre 'réglage ôté' { -not (Get-ItemProperty $tous -ErrorAction SilentlyContinue).'3' }; Start-Sleep 3; Fermer; Teintes 'Comme avant :'; Montre 'avant'
Check 'les icônes d''origine reviennent' ($vu[0] -match 'jaune' -and $vu[5] -match 'jaune' -and -not ($vu -match 'erreur')); Check 'plus rien dans le registre' (-not (Test-Path $sien)); Check 'desktop.ini est comme avant' ((Get-Content $ini -Raw -Force) -match 'imageres.dll,-112')
Ouvrir 'look'; Click-Reglage 'Dossiers de Windows façon Mac'; Attendre 'réglage remis' { (Get-ItemProperty $tous -ErrorAction SilentlyContinue).'3' }; Start-Sleep 3; Fermer; Teintes 'Remis :'; Check 'et on peut les remettre' (-not ($vu -match 'jaune|autre|erreur'))
Stop-Process -Name explorer -Force; Start-Sleep 3; if (-not (Get-Process explorer -ErrorAction SilentlyContinue)) { Start-Process explorer }; Attendre 'au démarrage suivant, le bureau aussi' { (Bleus) -gt 100 }; Start-Sleep 3; Shot 'SF-bureau'
}
if ($Partie -eq 17) {
# La fenêtre Fichiers, façon Finder
$doc = [Environment]::GetFolderPath('MyDocuments'); $d = "$doc\Essai"; New-Item -ItemType Directory -Force "$d\Photos\Ete", "$d\Vide" | Out-Null
foreach ($n in 1, 2, 10) { $im = New-Object Drawing.Bitmap 1200, 800; $g = [Drawing.Graphics]::FromImage($im); $br = New-Object Drawing.Drawing2D.LinearGradientBrush (New-Object Drawing.Rectangle 0, 0, 1200, 800), ([Drawing.Color]::FromArgb(255, 25 * $n, 140, 220)), ([Drawing.Color]::Orange), 50; $g.FillRectangle($br, 0, 0, 1200, 800); $g.Dispose(); $im.Save("$d\image $n.jpg", [Drawing.Imaging.ImageFormat]::Jpeg); $im.Dispose() }
Set-Content "$d\notes.txt" 'Bonjour'; Set-Content "$d\rapport.txt" ('x' * 5000); Set-Content "$d\Photos\Ete\rapport ete.txt" 'x'
function Cases { $w = @(Win 'files')[0]; @($w.FindAll($T::Descendants, (New-Object Windows.Automation.PropertyCondition $A::AutomationIdProperty, 'file'))) }
function Noms { foreach ($i in 1..8) { $l = @(Cases | % { $r = $_.Current.BoundingRectangle; [pscustomobject]@{ n = $_.Current.Name; x = $r.X; y = $r.Y } }); if (-not ($l | ? { [double]::IsInfinity($_.y) })) { break }; Start-Sleep -Milliseconds 200 }; @($l | ? { -not [double]::IsInfinity($_.y) } | Sort-Object { [int]($_.y / 20) }, x | % { $_.n }) } # une case qui part pendant la lecture n'a plus de place
function Case-De($n) { Cases | ? { $_.Current.Name -eq $n } | Select-Object -First 1 }
function Choisis { @(Cases | ? { $_.Current.ItemStatus -eq 'choisi' } | % { $_.Current.Name }) }
function Place-De($n) { foreach ($i in 1..15) { $e = Case-De $n; if ($e) { $c = Center $e; if (-not [double]::IsNaN($c[0]) -and -not [double]::IsInfinity($c[0])) { return $c } }; Start-Sleep -Milliseconds 200 }; throw "$n : pas de place à l'écran" } # la liste se redessine : une case n'a plus de place un instant
function Vers($n) { $c = Place-De $n; Click-At $c[0] $c[1] }
function Double($n) { $c = Place-De $n; [U]::SetCursorPos([int]$c[0], [int]$c[1]) | Out-Null; Start-Sleep -Milliseconds 300; 1..2 | % { [U]::mouse_event(2, 0, 0, 0, [IntPtr]::Zero); Start-Sleep -Milliseconds 30; [U]::mouse_event(4, 0, 0, 0, [IntPtr]::Zero); Start-Sleep -Milliseconds 60 }; Start-Sleep 1 }
function Titre { (Tile 'files-title').Current.Name }
function Lieu($n) { $w = @(Win 'files')[0]; $e = $w.FindFirst($T::Descendants, (New-Object Windows.Automation.AndCondition (New-Object Windows.Automation.PropertyCondition $A::AutomationIdProperty, 'place'), (New-Object Windows.Automation.PropertyCondition $A::NameProperty, $n))); $c = Center $e; Click-At $c[0] $c[1]; Start-Sleep 1 }
function Attendre($quoi, $test) { $t0 = Get-Date; while (-not (& $test) -and ((Get-Date) - $t0).TotalSeconds -lt 12) { Start-Sleep -Milliseconds 200 }; Check $quoi ([bool](& $test)) }
function Ecrire($s) { [Windows.Forms.SendKeys]::SendWait($s); Start-Sleep -Milliseconds 400 }

# Chaque étape va au bout même si une autre rate : un seul passage montre tout ce qui ne va pas
$rates = New-Object Collections.ArrayList
function Check($what, $ok) { if ($ok) { "ok : $what" } else { [void]$rates.Add($what); Shot "echec-$($rates.Count)"; "RATÉ : $what" } }
function Etape($quoi) { try { . $quoi } catch { [void]$rates.Add("$_"); Shot "echec-$($rates.Count)"; "RATÉ : $_ ($($_.InvocationInfo.ScriptLineNumber))" } }
Etape { Keys 0x5B 0x45; Attendre 'Win + E ouvre Fichiers' { @(Win 'files').Count -eq 1 }; Start-Sleep 2; Shot 'SK1-ouverture'; "Lieu de départ : $(Titre) ; $((Noms) -join ' | ')"; Check 'les dossiers de Windows y ont leur nom d''ici' ((Noms) -contains 'Bureau' -and (Noms) -contains 'Téléchargements' -and (Noms) -notcontains 'Desktop'); Check 'et pas l''Explorateur' (@((New-Object -ComObject Shell.Application).Windows()).Count -eq 0) }
Etape { Lieu 'Documents'; Check 'la colonne y va' ((Titre) -eq 'Documents'); Double 'Essai'; Check 'un double clic ouvre le dossier' ((Titre) -eq 'Essai'); Start-Sleep 2; Shot 'SK2-icones'; "Ordre : $((Noms) -join ' | ')" }
Etape { Check 'dossiers d''abord, puis 2 avant 10' (((Noms) -join '|') -eq 'Photos|Vide|image 1.jpg|image 2.jpg|image 10.jpg|notes.txt|rapport.txt') }
Etape { Vers 'image 2.jpg'; Check 'un clic choisit' (((Choisis) -join '|') -eq 'image 2.jpg'); Check 'et le dit' ((Tile 'files-count').Current.Name -eq '1 choisi sur 7') }
Etape { Keys 0x20; Attendre 'Espace montre en grand' { (Tile 'glance-name').Current.Name -eq 'image 2.jpg' }; Start-Sleep 1; Shot 'SK3-coup-d-oeil'; Keys 0x27; Attendre 'la flèche passe à la suivante' { (Tile 'glance-name').Current.Name -eq 'image 10.jpg' }; Keys 0x1B; Attendre 'Échap referme l''aperçu seul' { @(Win 'glance').Count -eq 0 -and @(Win 'files').Count -eq 1 } }
Etape { Vers 'notes.txt'; Keys 0x71; Start-Sleep 1; Shot 'SK4-renommer'; Ecrire 'courses{ENTER}'; Attendre 'F2 renomme, sans toucher à l''extension' { (Test-Path "$d\courses.txt") -and -not (Test-Path "$d\notes.txt") }; Attendre 'et il reste choisi' { ((Choisis) -join '|') -eq 'courses.txt' } }
Etape { Keys 0x11 0x10 0x4E; Start-Sleep 2; Ecrire 'Travail{ENTER}'; Attendre 'nouveau dossier, nommé aussitôt' { Test-Path "$d\Travail" } }
Etape { Start-Sleep 1; Vers 'courses.txt'; Keys 0x11 0x43; Double 'Travail'; Check 'on entre dedans' ((Titre) -eq 'Travail'); Shot 'SK5-vide'; Keys 0x11 0x56; Attendre 'copier et coller' { (Test-Path "$d\Travail\courses.txt") -and (Test-Path "$d\courses.txt") } }
Etape { Keys 0x08; Start-Sleep 1; Check 'Retour revient' ((Titre) -eq 'Essai'); Vers 'rapport.txt'; Keys 0x11 0x58; Start-Sleep 1; Shot 'SK6-couper'; Double 'Travail'; Keys 0x11 0x56; Attendre 'couper et coller' { (Test-Path "$d\Travail\rapport.txt") -and -not (Test-Path "$d\rapport.txt") } }
Etape { Click-Tile 'files-back'; Start-Sleep 1; $de = Place-De 'image 1.jpg'; $la = Place-De 'Vide'; Drag ([int]$de[0]) ([int]$de[1]) ([int]$la[0]) ([int]$la[1]) 'SK7-glisser'; Attendre 'glisser sur un dossier y déplace' { (Test-Path "$d\Vide\image 1.jpg") -and -not (Test-Path "$d\image 1.jpg") } }
Etape { Set-Content "$d\arrive.txt" 'x'; Attendre 'un nouveau fichier apparaît seul' { [bool](Case-De 'arrive.txt') } }
Etape { Vers 'arrive.txt'; Keys 0x2E; Attendre 'Suppr le met à la corbeille' { -not (Test-Path "$d\arrive.txt") }; Check 'où on le retrouve' ([bool](@((New-Object -ComObject Shell.Application).Namespace(10).Items()) | ? { $_.Name -like 'arrive*' })) }
Etape { Start-Sleep 1; $r = (Case-De 'Photos').Current.BoundingRectangle; $q = @(Cases | % { $_.Current.BoundingRectangle } | ? { -not $_.IsEmpty } | Sort-Object Bottom)[-1]; $x1 = [int]($r.X + 2 * $r.Width + 4); Drag $x1 ([int]($q.Bottom + 60)) ([int]$r.X + 30) ([int]$r.Y + 20) 'SK8-rectangle'; "Rectangle : $((Choisis) -join ' | ')"; Check 'un rectangle choisit plusieurs fichiers' ((Choisis).Count -ge 2) }
Etape { Click-Tile 'files-view'; Start-Sleep 1; Shot 'SK9-liste'; "Liste : $((Noms) -join ' | ')"; Check 'en liste, un par ligne' (@(Cases | % { $_.Current.BoundingRectangle } | ? { -not $_.IsEmpty } | % { [int]$_.X } | Sort-Object -Unique).Count -eq 1); Click-Tile 'files-view'; Start-Sleep 1 }
Etape { $c = Place-De 'Photos'; Click-At $c[0] $c[1] $true; Start-Sleep 1; Shot 'SKA-clic-droit'; Keys 0x1B; Start-Sleep 1; Check 'Échap ferme le menu, pas la fenêtre' (@(Win 'files').Count -eq 1) }
Etape { $c = Place-De 'courses.txt'; Click-At $c[0] $c[1] $true; Click-Row 'Renommer'; Start-Sleep 1; Ecrire 'achats{ENTER}'; Attendre 'renommer par le clic droit' { Test-Path "$d\achats.txt" } }
Etape { Keys 0x11 0x46; Ecrire 'rapport'; Attendre 'la recherche va dans les sous-dossiers' { ((Noms) -join '|') -like '*rapport ete.txt*' -and (Noms).Count -eq 2 }; $tenu = $true; foreach ($i in 1..12) { Set-Content "$d\bouge.txt" $i; Start-Sleep -Milliseconds 150; $tenu = $tenu -and (Noms).Count -eq 2 }; Check 'et reste affichée quand le dossier bouge' $tenu; Remove-Item "$d\bouge.txt"; Shot 'SKB-recherche'; Keys 0x1B; Start-Sleep 1; Check 'Échap l''efface' ((Noms).Count -gt 2) }
Etape { 1..3000 | % { [IO.File]::WriteAllText("$d\Vide\fichier $_.txt", 'x') }; $t0 = Get-Date; Double 'Vide'; Attendre '3000 fichiers' { (Tile 'files-count').Current.Name -like '3001 *' }; "Ouvert en $([int]((Get-Date) - $t0).TotalMilliseconds) ms, $((Cases).Count) cases"; Check 'seules celles qu''on voit existent' ((Cases).Count -lt 90); Keys 0x23; Start-Sleep 1; Check 'Fin va à la dernière' ((Choisis) -contains 'image 1.jpg'); Shot 'SKC-3000' }
$dl = "$env:USERPROFILE\Downloads"; Etape { $dl = "$env:USERPROFILE\Downloads"; New-Item -ItemType Directory -Force $dl | Out-Null; Click-Tile 'downloads'; Start-Sleep 1; Click-Row 'Ouvrir le dossier'; Attendre 'Téléchargements s''y ouvre' { @(Win 'files').Count -eq 2 }; Start-Sleep 1; Shot 'SKD-deux' }
Etape { Keys 0x11 0x57; Start-Sleep 1; Check 'Ctrl + W ferme celle de devant' (@(Win 'files').Count -eq 1); Click-Tile 'files-close'; Start-Sleep 1; Check 'la croix aussi' (@(Win 'files').Count -eq 0) }
Etape { Outil 'files'; Attendre 'le bouton des Outils aussi' { @(Win 'files').Count -eq 1 }; Click-Tile 'files-close' }
# ---- À la place de l'Explorateur
Add-Type 'using System; using System.Text; using System.Threading; using System.Runtime.InteropServices; public static class Vu { delegate bool E(IntPtr h, IntPtr l); [DllImport("user32")] static extern bool EnumWindows(E e, IntPtr l); [DllImport("user32", CharSet=CharSet.Unicode)] static extern int GetClassName(IntPtr h, StringBuilder s, int n); [DllImport("user32")] static extern bool IsWindowVisible(IntPtr h); [DllImport("user32")] static extern int GetWindowLong(IntPtr h, int i); [DllImport("user32")] static extern bool GetLayeredWindowAttributes(IntPtr h, out uint k, out byte a, out uint f); static volatile bool on; static Thread t; public static int Cachees; public static double Ms;
  public static bool Une() { bool any = false; EnumWindows((h, l) => { var s = new StringBuilder(60); GetClassName(h, s, 60); if (s.ToString() != "CabinetWClass" || !IsWindowVisible(h)) return true; uint k, f; byte a; if ((GetWindowLong(h, -20) & 0x80000) != 0 && GetLayeredWindowAttributes(h, out k, out a, out f) && (f & 2) != 0 && a == 0) { Cachees++; return true; } any = true; return true; }, IntPtr.Zero); return any; }
  [DllImport("winmm")] static extern uint timeBeginPeriod(uint ms); public static void Guette() { timeBeginPeriod(1); Ms = 0; Cachees = 0; on = true; t = new Thread(() => { var c = System.Diagnostics.Stopwatch.StartNew(); double was = 0; while (on) { bool v = Une(); double now = c.Elapsed.TotalMilliseconds; if (v) Ms += now - was; was = now; Thread.Sleep(1); } }); t.Start(); } public static string Fin() { on = false; t.Join(); return ((int)Ms) + " ms"; } }'
$ico = 'fav:shell:AppsFolder\Docks.Finder'; $film = New-Object Collections.ArrayList
function Filme($n) { # n images de l'écran, à la suite, en petit : ce qu'on voit pendant que ça s'ouvre
  $gr = New-Object Drawing.Bitmap 1920, 1080; $gg = [Drawing.Graphics]::FromImage($gr); $film.Clear(); foreach ($i in 1..$n) { $gg.CopyFromScreen(0, 0, 0, 0, $gr.Size); [void]$film.Add((New-Object Drawing.Bitmap $gr, 480, 270)); Start-Sleep -Milliseconds 20 }; $gg.Dispose() }
function Film-Garde($nom) { $l = [Math]::Ceiling($film.Count / 4); $pl = New-Object Drawing.Bitmap 1920, (270 * $l); $gg = [Drawing.Graphics]::FromImage($pl); foreach ($i in 0..($film.Count - 1)) { $gg.DrawImage($film[$i], 480 * ($i % 4), 270 * [Math]::Floor($i / 4), 480, 270) }; $gg.Dispose(); $pl.Save("$((Resolve-Path $Out).Path)\$nom.png") }
function Devant-Finder { $h = [Ex]::GetForegroundWindow(); [bool](@(Win 'files') | ? { [IntPtr]$_.Current.NativeWindowHandle -eq $h }) }
function Fermer-Finder { foreach ($w in @(Win 'files')) { [void][Ex]::PostMessage([IntPtr]$w.Current.NativeWindowHandle, 0x10, [IntPtr]::Zero, [IntPtr]::Zero) }; Start-Sleep 1 }
Etape { Check 'une case Finder dans le dock, et plus l''Explorateur' ([bool](Tile $ico) -and -not (Tile 'fav:C:\Windows\explorer.exe')); $c = Center (Tile $ico); [U]::SetCursorPos([int]$c[0], [int]$c[1]) | Out-Null; Start-Sleep 1; Shot 'SKF-case'; Click-Tile $ico; Attendre 'un clic l''ouvre' { @(Win 'files').Count -eq 1 }; Start-Sleep 2; Check 'et rien d''autre' (-not [Vu]::Une()); Shot 'SKF-ouvert' }
Etape { $c = Center (Tile $ico); [U]::keybd_event(0x10, 0, 0, [IntPtr]::Zero); Click-At $c[0] $c[1]; [U]::keybd_event(0x10, 0, 2, [IntPtr]::Zero); Attendre 'Maj + clic : une fenêtre de plus' { @(Win 'files').Count -eq 2 }; [U]::SetCursorPos(300, 1000) | Out-Null; Start-Sleep 1; [U]::SetCursorPos([int]$c[0], [int]$c[1]) | Out-Null; Start-Sleep 3; Shot 'SKF-apercus'; Fermer-Finder; Check 'tout est fermé' (@(Win 'files').Count -eq 0) }
Etape { [void](New-Item -ItemType Directory -Force "$d\Vide"); Remove-Item "$d\Vide\fichier*.txt"; $bn = Start-Process notepad -PassThru; Start-Sleep 3; [Vu]::Guette(); Start-Process explorer.exe "`"$d`""; Filme 16; Attendre 'un dossier ouvert par Windows arrive dans le Finder' { (Titre) -eq 'Essai' }; Start-Sleep 3; "Explorateur vu : $([Vu]::Fin()), caché $([Vu]::Cachees) fois"; Film-Garde 'SKG-film'; Check 'sans qu''on voie l''Explorateur' ([Vu]::Ms -lt 60); Check 'qui s''est refermé' (@((New-Object -ComObject Shell.Application).Windows()).Count -eq 0); Check 'et le Finder est devant' (Devant-Finder); Shot 'SKG-dossier'; Fermer-Finder; Stop-Process -Id $bn.Id }
Etape { [Vu]::Guette(); Start-Process explorer.exe "/select,`"$d\achats.txt`""; Attendre 'montrer un fichier dans son dossier : il y est choisi' { (Titre) -eq 'Essai' -and ((Choisis) -join '|') -eq 'achats.txt' }; Start-Sleep 2; "Explorateur vu : $([Vu]::Fin())"; Check 'sans l''Explorateur' ([Vu]::Ms -lt 60 -and -not [Vu]::Une()); Check 'une seule fenêtre, devant' (@(Win 'files').Count -eq 1 -and (Devant-Finder)); Shot 'SKH-choisi'; Fermer-Finder }
Etape { [Vu]::Guette(); Invoke-Item $d; Attendre 'ouvert par une autre application' { (Titre) -eq 'Essai' }; Start-Sleep 2; "Explorateur vu : $([Vu]::Fin())"; Fermer-Finder; Start-Process 'shell:MyComputerFolder'; Attendre 'Ce PC aussi' { @(Win 'files').Count -eq 1 }; Start-Sleep 2; Fermer-Finder }
Etape { Start-Process control.exe; Attendre 'le panneau de configuration reste à Windows' { [Vu]::Une() }; Start-Sleep 5; Shot 'SKI-panneau'; Check 'et y reste, bien visible' ([Vu]::Une() -and @(Win 'files').Count -eq 0); @((New-Object -ComObject Shell.Application).Windows()) | % { $_.Quit() }; Start-Sleep 1 }
Etape { Click-Tile 'trash'; Attendre 'la corbeille s''ouvre dans le Finder' { (Titre) -eq 'Corbeille' }; Start-Sleep 2; Shot 'SKJ-corbeille'; "Corbeille : $((Noms) -join ' | ')"; Check 'avec les vrais noms' ((Noms) -contains 'arrive.txt'); $c = Place-De 'arrive.txt'; Click-At $c[0] $c[1] $true; Start-Sleep 1; Shot 'SKJ-menu'; Click-Row 'Remettre'; Attendre 'Remettre le rend à son dossier' { Test-Path "$d\arrive.txt" }; Attendre 'et il quitte la corbeille' { (Noms) -notcontains 'arrive.txt' } }
Etape { $g0 = @((New-Object -ComObject Shell.Application).Namespace(10).Items()).Count; "Reste, d'après Windows : $g0"; Remove-Item "$d\arrive.txt"; if (-not $g0) { Add-Type -AssemblyName Microsoft.VisualBasic; Set-Content "$d\jeter.txt" 'x'; [Microsoft.VisualBasic.FileIO.FileSystem]::DeleteFile("$d\jeter.txt", 'OnlyErrorDialogs', 'SendToRecycleBin'); Attendre 'jeté ailleurs : il y apparaît seul' { (Noms) -contains 'jeter.txt' } }; Click-Tile 'files-empty'; Start-Sleep 1; Shot 'SKK-vider'; Click-Row 'Vider la corbeille'; Attendre 'vidée' { @(Cases).Count -eq 0 -and @((New-Object -ComObject Shell.Application).Namespace(10).Items()).Count -eq 0 }; Start-Sleep 1; Shot 'SKK-vide'; Fermer-Finder }
Etape { New-Item -ItemType Directory -Force "$d\Zip\Projet" | Out-Null; Set-Content "$d\Zip\Projet\plan.txt" 'x'; Compress-Archive "$d\Zip\Projet" "$d\Zip\seul.zip"; Compress-Archive "$d\Zip\Projet", "$d\achats.txt" "$d\Zip\deux.zip"; Remove-Item -Recurse "$d\Zip\Projet"; Start-Process explorer.exe "`"$d\Zip`""; Attendre 'le dossier des archives' { (Titre) -eq 'Zip' }; Start-Sleep 1; Double 'deux.zip'; Attendre 'double clic sur un zip : déplié à côté' { (Test-Path "$d\Zip\deux\achats.txt") -and (Test-Path "$d\Zip\deux\Projet\plan.txt") }; Attendre 'et choisi' { ((Choisis) -join '|') -eq 'deux' }; Shot 'SKL-zip'; Start-Process "$d\Zip\seul.zip"; Attendre 'ouvert d''ailleurs aussi, sans dossier de trop' { Test-Path "$d\Zip\Projet\plan.txt" }; Start-Sleep 2; Check 'sans l''Explorateur' (-not [Vu]::Une()); [IO.File]::WriteAllText("$d\Zip\faux.zip", 'pas un zip'); Start-Sleep 1; Fermer-Finder }
# Dans le dock du bas et le menu Démarrer
Etape { Stop-Process -Id $p.Id -Force; Start-Sleep 2; Remove-Item Env:DOCKS_BARRE; $script:p = Start-Process $Exe -PassThru; Start-Sleep 8; $script:c1 = New-Object Windows.Automation.PropertyCondition $A::ProcessIdProperty, $p.Id
  $m = @(Win 'main')[0]; $ids = @($m.FindAll($T::Descendants, [Windows.Automation.Condition]::TrueCondition) | % { $_.Current.AutomationId } | ? { $_ -like '*Finder*' -or $_ -like '*explorer*' }) + @($A::RootElement.FindAll($T::Children, $c1) | ? { $_.Current.Name -eq 'Docks' } | % { $_.FindAll($T::Descendants, [Windows.Automation.Condition]::TrueCondition) | % { $_.Current.AutomationId } } | ? { $_ -like '*Finder*' -or $_ -like '*explorer*' }); "Cases : $($ids -join ', ')"; Check 'une seule case Finder pour les deux docks, sans l''Explorateur' (@($ids | ? { $_ -like '*Docks.Finder' }).Count -le 1 -and -not ($ids -like '*explorer*')); Start-Process explorer.exe "`"$d`""; Attendre 'le Finder s''ouvre' { (Titre) -eq 'Essai' }; Start-Sleep 2; Shot 'SKM-docks' }
Etape { Keys 0x5B; Start-Sleep 3; Shot 'SKN-demarrer'; Keys 0x1B; Start-Sleep 1; Fermer-Finder }
Etape { Ouvrir 'keys'; Shot 'SKE-reglages'; Click-Reglage 'Finder à la place de l''Explorateur (Win + E)'; Fermer; Start-Sleep 1; Check 'réglage coupé : la case redevient l''Explorateur' (-not (Tile $ico)); Keys 0x5B 0x45; Attendre 'et Win + E le rend' { @((New-Object -ComObject Shell.Application).Windows()).Count -eq 1 }; Start-Sleep 2; Shot 'SKO-rendu'; Check 'bien visible, sans Finder' ([Vu]::Une() -and @(Win 'files').Count -eq 0); @((New-Object -ComObject Shell.Application).Windows())[0].Quit() }
if ($rates.Count) { Get-Content "$env:APPDATA\Docks\docks.log" -Encoding UTF8 -ErrorAction SilentlyContinue; throw "ÉCHEC : $($rates -join ' / ')" }
}
if ($Partie -eq 18) {
# La carte graphique redémarre : le dock se relance entièrement, et reprend où il en était
function Docks-La { @(Get-CimInstance Win32_Process -Filter "Name='Docks.exe'" | ? { $_.CommandLine -notlike '*--garde*' }) }
function Relance($quoi, $delai) {
  $t0 = Get-Date; $vieux = $p.Id; $neuf = $null
  while (((Get-Date) - $t0).TotalSeconds -lt $delai) { $neuf = @(Docks-La | ? { $_.ProcessId -ne $vieux })[0]; if ($neuf -and -not (Get-Process -Id $vieux -ErrorAction SilentlyContinue)) { break }; Start-Sleep -Milliseconds 300 }
  "$quoi : $([int]((Get-Date) - $t0).TotalSeconds) s ; $((Docks-La | % { "$($_.ProcessId) $($_.CommandLine -replace '^.*Docks.exe"?')" }) -join ' | ')"; Get-Content "$env:APPDATA\Docks\docks.log" -Encoding UTF8 -ErrorAction SilentlyContinue | Select-Object -Last 3
  $script:relance = [bool]$neuf -and -not (Get-Process -Id $vieux -ErrorAction SilentlyContinue)
  if ($neuf) { $script:p = Get-Process -Id $neuf.ProcessId; $script:c1 = New-Object Windows.Automation.PropertyCondition $A::ProcessIdProperty, $script:p.Id; Start-Sleep 8 }
}
function Dessine { [U]::SetCursorPos(300, 500) | Out-Null; Start-Sleep 1; $r = (Tile 'tools').Current.BoundingRectangle; $b = New-Object Drawing.Bitmap ([int]$r.Width), ([int]$r.Height); $g = [Drawing.Graphics]::FromImage($b); $g.CopyFromScreen([int]$r.X, [int]$r.Y, 0, 0, $b.Size); $n = 0; for ($x = 0; $x -lt $b.Width; $x += 2) { for ($y = 0; $y -lt $b.Height; $y += 2) { $q = $b.GetPixel($x, $y); if ($q.R -gt 190 -and $q.G -gt 190 -and $q.B -gt 190) { $n++ } } }; $n } # les traits blancs de l'icône
# Rappels : une ligne d'une note qui dit une heure prévient à cette heure
$fn = "$env:APPDATA\Docks\notes.json"; $co = "$env:APPDATA\Docks\sauvegardes"; function Coller($s) { Set-Clipboard $s; Start-Sleep -Milliseconds 500; Keys 0x11 0x56 }
function Tous($id) { @(foreach ($w in $A::RootElement.FindAll($T::Children, $c1)) { foreach ($e in $w.FindAll($T::Descendants, (New-Object Windows.Automation.PropertyCondition $A::AutomationIdProperty, $id))) { $e } }) }
function Rappels { @(Tous 'note-alert' | % { $_.Current.Name }) }; function Alertes { @((Get-Content $fn -Raw -Encoding UTF8 | ConvertFrom-Json) | % { $_.Alerts } | ? { $_ }) }
function Voir-Rappel($like, $s) { $t0 = Get-Date; while ("$(Toast-Text)" -notlike $like -and ((Get-Date) - $t0).TotalSeconds -lt $s) { Start-Sleep -Milliseconds 300 }; "Notification après $([int]((Get-Date) - $t0).TotalSeconds) s : $(Toast-Text)" | Out-Host; "$(Toast-Text)" -like $like }
Outil 'notes'; Start-Sleep 2; Coller 'Choses à faire'; [Windows.Forms.SendKeys]::SendWait('{ENTER}'); Coller 'dentiste demain à 14 h 30'; [Windows.Forms.SendKeys]::SendWait('{ENTER}'); Coller 'film de 2 h'; [Windows.Forms.SendKeys]::SendWait('{ENTER}'); Coller 'appeler Paul dans 1 min'; Start-Sleep 1; Shot 'SB1-rappels'
"Rappels : $((Rappels) -join ' | ')"; Check 'deux rappels compris, et le film n''en est pas un' ((Rappels).Count -eq 2 -and (Rappels)[1] -eq 'Demain 14:30'); Check 'la liste montre une cloche' ((Tous 'note-bell').Count -ge 1)
$c = Center (Tous 'note-alert-off')[1]; Click-At $c[0] $c[1]; Start-Sleep 1; Check 'la croix retire un rappel' ((Rappels).Count -eq 1); $bi = New-Object Drawing.Bitmap 500, 300; $gi = [Drawing.Graphics]::FromImage($bi); $gi.Clear([Drawing.Color]::Coral); $gi.Dispose(); $di = "$env:APPDATA\Docks\notes-images"; [Windows.Forms.Clipboard]::SetImage($bi); Start-Sleep 1; Keys 0x11 0x56; Start-Sleep 3; Check 'une image dans la note' (@(Get-ChildItem $di).Count -eq 1); Click-Tile 'notes-close'
Check 'prévenu à l''heure' (Voir-Rappel 'Appeler Paul*' 80); Start-Sleep 1; Shot 'SB2-rappel'; [U]::SetCursorPos(300, 500) | Out-Null; Start-Sleep 11; Check 'le rappel reste affiché' ((Toast-Text) -like 'Appeler Paul*')
Click-Tile 'notif-later'; Start-Sleep 2; $a1 = @(Alertes | ? { $_.Said -like 'dans*' })[0]; "Remis à : $([DateTime]::new($a1.Due))"; Check 'remis de 10 minutes' (-not (Toast-On) -and -not $a1.Off -and [math]::Abs(([DateTime]::new($a1.Due) - (Get-Date)).TotalMinutes - 10) -lt 1)
# L'heure passe pendant que le dock est fermé : il prévient en revenant, une seule fois
function Rouvrir { Stop-Process $p; Start-Sleep 1; $script:p = Start-Process $Exe -PassThru; Start-Sleep 7; $script:c1 = New-Object Windows.Automation.PropertyCondition $A::ProcessIdProperty, $script:p.Id }
Stop-Process $p; Start-Sleep 1; $j = Get-Content $fn -Raw -Encoding UTF8; [IO.File]::WriteAllText($fn, $j.Replace("$($a1.Due)", "$((Get-Date).AddMinutes(-5).Ticks)")); $p = Start-Process $Exe -PassThru; Start-Sleep 6; $c1 = New-Object Windows.Automation.PropertyCondition $A::ProcessIdProperty, $p.Id
Check 'rappel manqué, dit au retour' (Voir-Rappel 'Appeler Paul*' 15); Start-Sleep 1; $c = Center (@(Win 'notif')[0]); Click-At ([int]$c[0]) ([int]$c[1] - 25); Start-Sleep 2; Shot 'SB3-ouvert'; Check 'un clic ouvre la note' (@(Win 'notes').Count -eq 1); Click-Tile 'notes-close'; Start-Sleep 1
Rouvrir; Start-Sleep 5; Check 'puis il ne revient plus' ("$(Toast-Text)" -notlike 'Appeler Paul*')

# Sauvegarde : tout enregistrer dans un fichier, changer des choses, tout remettre
$fs = "$env:USERPROFILE\Documents\essai.docks"; New-Item -ItemType Directory -Force "$env:USERPROFILE\Documents" | Out-Null; Remove-Item $fs -ErrorAction SilentlyContinue; "Copies du jour : $(@(Get-ChildItem $co -Filter *.docks -ErrorAction SilentlyContinue).Name -join ', ')"; Check 'une copie automatique par jour' (@(Get-ChildItem $co -Filter *.docks).Count -eq 1)
Ouvrir 'backup'; Shot 'SB4-sauvegarde'; Click-Row 'Enregistrer dans un fichier…'; Start-Sleep 4; Shot 'SB5-enregistrer'; Keys 0x11 0x41; Coller $fs; [Windows.Forms.SendKeys]::SendWait('{ENTER}'); Start-Sleep 3; Shot 'SB6-enregistree'; Check 'le fichier est là' (Test-Path $fs)
Add-Type -AssemblyName System.IO.Compression.FileSystem; $z = [IO.Compression.ZipFile]::OpenRead($fs); $dz = @($z.Entries.FullName); $z.Dispose(); "Dedans : $($dz -join ', ')"; Check 'réglages et notes dedans' ($dz -contains 'settings.json' -and $dz -contains 'notes.json'); Check 'et l''image de la note' (@($dz -like 'Images/*').Count -eq 1)
Click-Tile 'set-dock'; Start-Sleep 1; Click-Named 'Bloquer les emplacements'; Click-Tile 'set-notifs'; Start-Sleep 1; Click-Named 'Rappels des notes'; Start-Sleep 1; Check 'réglages changés' ((Get-Content "$env:APPDATA\Docks\settings.json" -Raw | ConvertFrom-Json).Locked); Fermer
Outil 'notes'; Start-Sleep 2; Click-Tile 'note-delete'; Start-Sleep 1; Click-Tile 'notes-close'; Start-Sleep 1; Check 'note supprimée' ((Get-Content $fn -Raw -Encoding UTF8) -notmatch 'dentiste'); Check 'son image attend un mois' (@(Get-ChildItem $di).Count -eq 1); Remove-Item "$di\*"
Ouvrir 'backup'; Click-Row 'Remettre depuis un fichier…'; Start-Sleep 4; Coller $fs; [Windows.Forms.SendKeys]::SendWait('{ENTER}'); Start-Sleep 2; Shot 'SB7-remettre'; Click-Tile 'set-restore'; Relance 'Réglages remis' 40; Shot 'SB8-remis'; Check 'le dock se relance' $relance
$s = Get-Content "$env:APPDATA\Docks\settings.json" -Raw | ConvertFrom-Json; Check 'les réglages sont revenus' (-not $s.Locked -and $s.Muted -notcontains 'notes'); Check 'la note aussi' ((Get-Content $fn -Raw -Encoding UTF8) -match 'dentiste'); Check 'et son image' (@(Get-ChildItem $di).Count -eq 1); Check 'l''état d''avant est gardé' (@(Get-ChildItem $co -Filter *.docks).Count -eq 2); Check 'un seul dock après la remise' (@(Docks-La).Count -eq 1)
Ouvrir 'look'; Click-Named 'Mode sombre'; Start-Sleep 2; Click-Tile 'set-backup'; Start-Sleep 1; Shot 'SB9-sauvegarde-clair'; Fermer; Outil 'notes'; Start-Sleep 2; [Windows.Forms.SendKeys]::SendWait('{ENTER}'); Coller 'rendez-vous lundi à 9 h'; Start-Sleep 1; Shot 'SBA-rappels-clair'; Click-Tile 'notes-close'; Start-Sleep 1; Ouvrir 'look'; Click-Named 'Mode sombre'; Start-Sleep 2; Fermer

$traits = Dessine; "Icône des Outils : $traits points clairs"; Click-Tile 'settings'; Start-Sleep 2; Click-Tile 'cc-mode-0'; Start-Sleep 3; Check 'mode Jeu activé' ((State 'cc-mode-0') -eq 'activé'); Outside; Start-Sleep 1; $avant = @(Docks-La).Count
Stop-Process -Name dwm -Force; Relance 'Affichage de Windows arrêté' 60; Shot 'SR1-affichage'; Check 'le dock se relance quand l''affichage de Windows redémarre' $relance; Check 'un seul dock' (@(Docks-La).Count -eq 1)
$n = Dessine; "Icône des Outils : $n points clairs"; Check 'ses icônes se voient' ($n -gt 10 -and $n -gt $traits / 2)
Click-Tile 'settings'; Start-Sleep 3; Shot 'SR2-mode'; Check 'le mode en cours est repris' ((State 'cc-mode-0') -eq 'activé' -and (State 'cc-dnd') -eq 'activé' -and (State 'cc-awake') -eq 'activé'); Click-Tile 'cc-mode-0'; Start-Sleep 3; Check 'et se quitte comme avant' ((State 'cc-dnd') -eq 'désactivé' -and (State 'cc-awake') -eq 'désactivé'); Outside; Start-Sleep 1
Keys 0x5B 0x11 0x10 0x42; Relance 'Win + Ctrl + Maj + B' 60; Shot 'SR3-raccourci'; Check 'Win + Ctrl + Maj + B le relance aussi' $relance; Check 'toujours un seul dock' (@(Docks-La).Count -eq 1); Check 'et ses icônes aussi' ((Dessine) -gt 10)
$cartes = @(Get-PnpDevice -Class Display -PresentOnly); $cartes | % { "Carte : $($_.FriendlyName) ; $($_.InstanceId)" }; $cartes | % { pnputil /restart-device "$($_.InstanceId)" }; Relance 'Carte graphique redémarrée' 60; Shot 'SR4-carte'
}
if ($Partie -in 0, 19) {
# Touches changées, et fenêtre toujours au premier plan
Add-Type 'using System; using System.Runtime.InteropServices; public static class Pl { [DllImport("user32")] static extern int GetWindowLong(IntPtr h, int i); public static bool Devant(IntPtr h) { return (GetWindowLong(h, -20) & 8) != 0; } }'
$lect = Lecteur; Start-Sleep 6; $nh = (Get-Process -Id $note.Id).MainWindowHandle
function Ligne($n) { foreach ($w in $A::RootElement.FindAll($T::Children, $c1)) { $e = $w.FindFirst($T::Descendants, (New-Object Windows.Automation.AndCondition $t1, (New-Object Windows.Automation.PropertyCondition $A::NameProperty, $n))); if ($e) { return $e } } }
function Regles { @((Get-Content "$env:APPDATA\Docks\settings.json" -Raw -Encoding UTF8 | ConvertFrom-Json).Keymap | ? { $_ }) }
# Une ligne plus bas que la fenêtre : lui donner le clavier la fait défiler jusqu'à elle
function Choisir($n) { $e = Ligne $n; if (-not $e) { throw "Ligne introuvable : $n" }; $e.SetFocus(); Start-Sleep -Milliseconds 700; $c = Center (Ligne $n); Click-At $c[0] $c[1]; Start-Sleep 1 }
function Changer($touches, $quoi) { Click-Tile 'set-remap'; Start-Sleep 1; Click-Row 'Ajouter une touche ou un raccourci'; Start-Sleep 1; Keys @touches; Start-Sleep 1; Choisir $quoi }
Ouvrir 'remap'; Shot 'S92A-touches-vide'; Click-Row 'Ajouter une touche ou un raccourci'; Start-Sleep 1; Shot 'S92B-attend'; Check 'elle attend une touche' ([bool](Ligne 'Appuie sur les touches…')); Keys 0x1B; Start-Sleep 1; Check 'Échap annule, sans fermer les réglages' ((Tile 'set-close') -and -not (Ligne 'Appuie sur les touches…'))
Changer 0xAF 'Piste suivante'; Shot 'S92C-volume-plus'; Changer 0xAE 'Piste précédente'; Changer 0x78 'Faire une autre touche ou un raccourci…'; Keys 0x42; Start-Sleep 1; Shot 'S92D-autre-touche'; Changer @(0x11, 0x12, 0x55) 'Garder la fenêtre au premier plan'
Click-Tile 'set-remap'; Start-Sleep 1; Shot 'S92E-touches'; $l = Regles; "Touches : $(@($l | % { "$($_.Mods)+$($_.Key) = $($_.Do) $($_.To)" }) -join ' ; ')"; Check 'quatre touches changées' ($l.Count -eq 4 -and $l[2].Do -eq 'key' -and $l[2].To -eq 0x42 -and $l[3].Mods -eq 3); Fermer; Outside
[void](Boutons); Keys 0xAF; Check 'volume plus passe à la piste suivante' ((Boutons) -eq 'Next'); Check 'sans toucher au son' (@(Win 'loud').Count -eq 0); Keys 0xAE; Check 'volume moins : la précédente' ((Boutons) -eq 'Previous')
[U]::keybd_event(0xAF, 0, 0, [IntPtr]::Zero); 1..8 | % { Start-Sleep -Milliseconds 60; [U]::keybd_event(0xAF, 0, 0, [IntPtr]::Zero) }; [U]::keybd_event(0xAF, 0, 2, [IntPtr]::Zero); Check 'gardée enfoncée : une seule piste' ((Boutons) -eq 'Next')
Keys 0x10 0xAF; Check 'Maj + volume reste la luminosité' ((Boutons) -eq '')
function Ecrit { Mettre-Devant $nh; Keys 0x11 0x41; Set-Clipboard 'vide'; Keys 0x11 0x43; Start-Sleep -Milliseconds 500; "$(Get-Clipboard -Raw)".Trim() }
Mettre-Devant $nh; 1..3 | % { Keys 0x78 }; $e = Ecrit; "Écrit : $e"; Check 'F9 écrit des B' ($e -eq 'bbb'); Keys 0x2E
Keys 0x11 0x12 0x55; Start-Sleep 1; Shot 'S92F-devant'; Check 'la touche garde la fenêtre devant' ([Pl]::Devant($nh)); Keys 0x11 0x12 0x55; Check 'et la relâche' (-not [Pl]::Devant($nh))
# Raccourcis changés, façon PowerToys : un raccourci à la place d'un autre, un texte, une seule application
function Ecrire($s) { [Windows.Forms.SendKeys]::SendWait($s); Start-Sleep -Milliseconds 400 }; Add-Type 'using System; using System.Runtime.InteropServices; public static class Tn { [DllImport("user32")] public static extern short GetAsyncKeyState(int k); }'
Ouvrir 'remap'; Changer @(0x11, 0x12, 0x4B) 'Faire une autre touche ou un raccourci…'; Keys 0x11 0x41; Start-Sleep 1; Shot 'S92M-raccourci'; Changer @(0x11, 0x10, 0x4D) 'Écrire un texte…'; Start-Sleep 1; Ecrire 'bonjour a tous'; Start-Sleep 1; Shot 'S92N-texte'
Changer @(0x11, 0x4A) 'Écrire un texte…'; Start-Sleep 1; Ecrire 'ici'; Choisir 'Application'; Shot 'S92O-applications'; Click-Row '*otepad'; Start-Sleep 1; Shot 'S92P-une-application'; Click-Tile 'set-remap'; Start-Sleep 1; Shot 'S92Q-liste'; Fermer
$l = Regles; "Raccourcis : $(@($l | % { "$($_.Mods)+$($_.Key) = $($_.Do) $($_.ToMods)+$($_.To) $($_.Text) $($_.App)" }) -join ' ; ')"; Check 'trois raccourcis de plus' ($l.Count -eq 7 -and $l[4].To -eq 0x41 -and $l[4].ToMods -eq 2 -and $l[5].Text -eq 'bonjour a tous' -and $l[6].App -like '*notepad*')
Mettre-Devant $nh; Keys 0x11 0x41; Keys 0x2E; Keys 0x11 0x10 0x4D; Start-Sleep -Milliseconds 500; $e = Ecrit; "Écrit : $e"; Check 'Ctrl + Maj + M écrit le texte' ($e -eq 'bonjour a tous'); Keys 0x23; Set-Clipboard 'vide'; Keys 0x11 0x12 0x4B; Start-Sleep -Milliseconds 300; Keys 0x11 0x43; Start-Sleep -Milliseconds 500; Check 'Ctrl + Alt + K fait Ctrl + A' ("$(Get-Clipboard -Raw)".Trim() -eq 'bonjour a tous')
Keys 0x2E; Keys 0x11 0x4A; Start-Sleep -Milliseconds 500; $e = Ecrit; "Écrit : $e"; Check 'le raccourci de cette application y marche' ($e -eq 'ici'); Check 'aucune touche ne reste enfoncée' (-not (0x10, 0x11, 0x12, 0x5B | ? { [Tn]::GetAsyncKeyState($_) -band 0x8000 })); Keys 0x11 0x41; Keys 0x2E
Ouvrir 'remap'; foreach ($n in 'Ctrl + Alt + K', 'Ctrl + Maj + M', 'Ctrl + J') { Click-Tile 'set-remap'; Start-Sleep 1; Click-Row $n; Start-Sleep 1; Click-Row 'Remettre comme avant'; Start-Sleep 1 }; Fermer; Check 'et on les enlève' ((Regles).Count -eq 4)
# Par le clic droit sur l'appli
function Case-Np { foreach ($w in $A::RootElement.FindAll($T::Children, $c1)) { foreach ($e in $w.FindAll($T::Descendants, [Windows.Automation.Condition]::TrueCondition)) { if ($e.Current.AutomationId -like 'run:*notepad*') { return $e } } } }
function Menu-Np($ligne, $image) { [U]::SetCursorPos(300, 500) | Out-Null; Start-Sleep 1; $c = Center (Case-Np); Click-At $c[0] $c[1] $true; Start-Sleep 1; if ($image) { Shot $image }; Click-Row $ligne; Start-Sleep 1 }
Menu-Np 'Toujours au premier plan' 'S92G-menu'; Check 'clic droit : toujours au premier plan' ([Pl]::Devant($nh)); $autre = Start-Process mspaint -PassThru; Start-Sleep 5; Shot 'S92H-par-dessus'; Stop-Process $autre -ErrorAction SilentlyContinue; Menu-Np 'Ne plus garder au premier plan' 'S92I-menu'; Check 'et on l''enlève pareil' (-not [Pl]::Devant($nh))
# Ouvrir une application
Ouvrir 'remap'; Changer 0x79 'Ouvrir une application…'; Start-Sleep 2; Set-Clipboard 'Notepad'; Keys 0x11 0x56; Start-Sleep 1; Shot 'S92J-choix-appli'; Keys 0x0D; Start-Sleep 1; Shot 'S92K-appli'; $r = (Regles)[-1]; "Ouvre : $($r.Name), $($r.Path)"; Check 'l''application est retenue' ($r.Do -eq 'open' -and $r.Path); Fermer; $n0 = @(Get-Process notepad).Count; Keys 0x79; Start-Sleep 3; Check 'F10 l''ouvre' (@(Get-Process notepad).Count -eq $n0 + 1)
# En jeu : la musique se change, mais aucune touche n'en imite une autre
$jeu = Start-Process powershell -PassThru -WindowStyle Hidden -ArgumentList '-NoProfile', '-Command', "Add-Type -AssemblyName System.Windows.Forms; `$f = New-Object Windows.Forms.Form; `$f.FormBorderStyle = 'None'; `$f.WindowState = 'Maximized'; `$f.TopMost = `$true; `$f.KeyPreview = `$true; `$f.BackColor = 'DarkGreen'; `$f.Add_KeyDown({ Add-Content `$env:TEMP\touches.txt `$_.KeyCode }); `$f.Add_Shown({ `$f.Activate(); Set-Content `$env:TEMP\jeu-la.txt 1 }); [Windows.Forms.Application]::Run(`$f)"
$t0 = Get-Date; while (-not (Test-Path "$env:TEMP\jeu-la.txt") -and ((Get-Date) - $t0).TotalSeconds -lt 30) { Start-Sleep -Milliseconds 200 }; "Jeu ouvert en $([math]::Round(((Get-Date) - $t0).TotalSeconds, 1)) s"; Start-Sleep 3; Click-At 700 500; Start-Sleep 2; Check 'en jeu : pas de dock' (-not (Tile 'settings')); [void](Boutons); Keys 0xAF; Check 'en jeu : piste suivante aussi' ((Boutons) -eq 'Next'); Keys 0x78; Keys 0x41; $e = @(Get-Content "$env:TEMP\touches.txt") -join ' '; "Le jeu a reçu : $e"; Check 'en jeu : F9 reste F9' ($e -eq 'F9 A'); Stop-Process $jeu; Start-Sleep 4
# Tout remettre
Ouvrir 'remap'; Click-Row 'Volume plus'; Start-Sleep 1; Click-Row 'Remettre comme avant'; Start-Sleep 1; Shot 'S92L-remise'; Check 'une touche de moins' ((Regles).Count -eq 4); Fermer; [void](Boutons); Keys 0xAF; Check 'volume plus redevient le volume' ((Boutons) -eq '')
Click-Tile 'settings'; Start-Sleep 1; Click-Tile 'cc-dark'; Start-Sleep 3; Outside; Ouvrir 'remap'; Shot 'S92M-clair'; Click-Row 'Volume moins'; Start-Sleep 1; Shot 'S92N-clair-une'; Fermer; Stop-Process $lect
# L'assistant administrateur. Ici tout est en administrateur : le dock est relancé en programme normal, comme chez tout le monde ; le Bloc-notes, lui, le reste.
Add-Type 'using System; using System.Runtime.InteropServices; public static class Niv { [DllImport("kernel32")] static extern IntPtr OpenProcess(uint a, bool i, int p); [DllImport("advapi32")] static extern bool OpenProcessToken(IntPtr p, uint a, out IntPtr t); [DllImport("advapi32")] static extern bool GetTokenInformation(IntPtr t, int c, byte[] b, int n, out int got); public static string De(int pid) { IntPtr t; var p = OpenProcess(0x1000, false, pid); if (!OpenProcessToken(p, 8, out t)) return "?"; var b = new byte[64]; int n; if (!GetTokenInformation(t, 25, b, 64, out n)) return "?"; int r = BitConverter.ToInt32(b, n - 4); return r >= 0x3000 ? "administrateur" : r >= 0x2000 ? "normal" : "bas"; } [DllImport("user32", CharSet = CharSet.Unicode)] public static extern IntPtr FindWindow(string c, string t); [DllImport("user32")] public static extern IntPtr SendMessage(IntPtr h, uint m, IntPtr w, IntPtr l);
  [DllImport("advapi32")] static extern bool DuplicateTokenEx(IntPtr t, uint a, IntPtr s, int i, int k, out IntPtr n); [DllImport("advapi32", CharSet = CharSet.Unicode)] static extern bool ConvertStringSidToSid(string s, out IntPtr sid); [StructLayout(LayoutKind.Sequential)] struct Lab { public IntPtr Sid; public uint At; } [DllImport("advapi32")] static extern bool SetTokenInformation(IntPtr t, int c, ref Lab l, int n);
  [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)] struct Si { public int cb; public string a, b, c; public int x, y, w, h, i, j, k, f; public short s, r; public IntPtr q, m, n, o; } [StructLayout(LayoutKind.Sequential)] struct Pi { public IntPtr p, t; public int pid, tid; } [DllImport("advapi32", CharSet = CharSet.Unicode, SetLastError = true)] static extern bool CreateProcessWithTokenW(IntPtr t, uint l, string app, string cmd, uint f, IntPtr env, string dir, ref Si s, out Pi p);
  // Sur ce compte, tout est administrateur : le dock est lancé avec le niveau des programmes normaux.
  public static int Lancer(string exe) { IntPtr t, n, sid; OpenProcessToken(System.Diagnostics.Process.GetCurrentProcess().Handle, 0xF01FF, out t); if (!DuplicateTokenEx(t, 0x2000000, IntPtr.Zero, 2, 1, out n)) return -1; ConvertStringSidToSid("S-1-16-8192", out sid); var l = new Lab { Sid = sid, At = 0x20 }; if (!SetTokenInformation(n, 25, ref l, 28)) return -2; var s = new Si(); s.cb = Marshal.SizeOf(s); s.b = "winsta0\\default"; Pi p; return CreateProcessWithTokenW(n, 0, exe, null, 0, IntPtr.Zero, null, ref s, out p) ? p.pid : -Marshal.GetLastWin32Error(); } }'
"Contrôle des comptes : $(Get-ItemProperty 'HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\Policies\System' | % { "EnableLUA $($_.EnableLUA), demande $($_.ConsentPromptBehaviorAdmin)" })"
function Dock-Normal { $id = [Niv]::Lancer($Exe); "Dock lancé : $id" | Out-Host; $script:p = Get-Process -Id $id; Start-Sleep 8; $script:c1 = New-Object Windows.Automation.PropertyCondition $A::ProcessIdProperty, $p.Id }
Click-Tile 'settings'; Start-Sleep 1; Click-Tile 'cc-dark'; Start-Sleep 2; Outside; Stop-Process -Id $p.Id -Force; Start-Sleep 1; Dock-Normal; "Le dock : $([Niv]::De($p.Id)) ; le Bloc-notes : $([Niv]::De($note.Id))"; Check 'le dock est un programme normal' ([Niv]::De($p.Id) -eq 'normal'); $lect = Lecteur; Start-Sleep 6
Click-At 150 700; [void](Boutons); Mettre-Devant $nh; Keys 0xAE; $sans = Boutons; Keys 0x5B 0x45; Start-Sleep 2; "Sans l'assistant, devant le Bloc-notes : bouton « $sans », Fichiers $(@(Win 'files').Count)"; Check 'sans l''assistant, la touche changée ne marche pas' ($sans -eq '')
Click-At 150 700; Ouvrir 'keys'; Click-Reglage 'Assistant administrateur'; $n = 0; while (-not ($as = @(Get-Process DocksAssistant* -ErrorAction SilentlyContinue)[0]) -and $n++ -lt 60) { Start-Sleep 1 }; "Assistant après $n s : $($as.Path), $([math]::Round($as.WorkingSet64 / 1mb, 1)) Mo"; Start-Sleep 2; Shot 'S92O-assistant'
Check 'l''assistant tourne en administrateur' ([Niv]::De($as.Id) -eq 'administrateur'); Check 'le dock reste normal' ([Niv]::De($p.Id) -eq 'normal'); Check 'rangé hors de portée' ($as.Path -like "$env:ProgramFiles\Docks\*"); Check 'le réglage est retenu' ((Get-Content "$env:APPDATA\Docks\settings.json" -Raw -Encoding UTF8 | ConvertFrom-Json).Assistant); Fermer
Click-At 150 700; [void](Boutons); Mettre-Devant $nh; Keys 0xAE; Check 'devant une appli administrateur, la touche changée marche' ((Boutons) -eq 'Previous')
$e = Ecrit; Keys 0x2E; Mettre-Devant $nh; Keys 0x42; Keys 0x43; $e = Ecrit; "Écrit : $e"; Check 'on y écrit comme avant' ($e -eq 'bc'); Keys 0x2E
Mettre-Devant $nh; Keys 0x11 0x12 0x55; Start-Sleep 1; Check 'garder sa fenêtre devant' ([Pl]::Devant($nh)); Mettre-Devant $nh; Keys 0x11 0x12 0x55; Start-Sleep 1; Check 'et la relâcher' (-not [Pl]::Devant($nh))
Mettre-Devant $nh; Keys 0x5B 0x10 0x53; Start-Sleep 2; Shot 'S92P-capture'; Check 'Win + Maj + S y fige l''écran' (@(Win 'snip').Count -ge 1); Keys 0x1B; Start-Sleep 1; Check 'Échap annule' (@(Win 'snip').Count -eq 0)
Mettre-Devant $nh; Keys 0x5B 0x45; Start-Sleep 3; Shot 'S92Q-fichiers'; Check 'Win + E ouvre Fichiers' (@(Win 'files').Count -eq 1); Click-Tile 'files-close'; Start-Sleep 1
Check 'le dock du bas est là' (@(Win 'main').Count -ge 1); Mettre-Devant $nh; Keys 0x5B; Start-Sleep 3; Shot 'S92R-touche-windows'; Check 'la touche Windows ouvre le menu du dock' ([bool](Tile 'find')); Keys 0x5B; Start-Sleep 2
# Ce qu'un autre programme peut lui demander : jamais ce qu'on tape
$fa = [Niv]::FindWindow($as.ProcessName, [NullString]::Value); $r = foreach ($k in 0x41, 0x0D, 0x20, 0x31, (0x41 -bor 0x400), (0x56 -bor 0x200)) { [int][Niv]::SendMessage($fa, 0x8002, [IntPtr]$k, [IntPtr]::Zero) }; "Lettres refusées : $r"; Check 'il refuse de surveiller les lettres' (($r | Measure-Object -Sum).Sum -eq 0); Check 'et de toucher à une fenêtre qui n''existe pas' ([int][Niv]::SendMessage($fa, 0x8003, [IntPtr]1, [IntPtr]12345) -eq 0)
Stop-Process -Id $p.Id -Force; $n = 0; while (-not $as.HasExited -and $n++ -lt 40) { Start-Sleep 1 }; "Parti $n s après le dock"; Check 'le dock fermé, il s''en va' $as.HasExited
Dock-Normal; $n = 0; while (-not ($as = @(Get-Process DocksAssistant* -ErrorAction SilentlyContinue)[0]) -and $n++ -lt 20) { Start-Sleep 1 }; Check 'et il revient avec lui, sans rien demander' ([bool]$as); Click-At 150 700; [void](Boutons); Mettre-Devant $nh; Keys 0xAE; Check 'prêt aussitôt' ((Boutons) -eq 'Previous')
Click-At 150 700; Ouvrir 'keys'; Click-Reglage 'Assistant administrateur'; $n = 0; while ((Test-Path "$env:ProgramFiles\Docks") -and $n++ -lt 40) { Start-Sleep 1 }; Start-Sleep 2; Check 'éteint, il ne reste rien' (-not (Test-Path "$env:ProgramFiles\Docks") -and -not (Get-Process DocksAssistant* -ErrorAction SilentlyContinue) -and -not (Get-ScheduledTask 'Docks Assistant*' -ErrorAction SilentlyContinue)); Fermer; Stop-Process $lect
}
if ($Partie -in 0, 20) {
# Dossier partagé avec un autre PC
$t9 = "$env:USERPROFILE\Partage"; $lf = "$env:USERPROFILE\Downloads\partage-linux.sh"
Ouvrir 'share'; Shot 'S93A-partage-eteint'; Check 'éteint au départ' (-not (Get-SmbShare Docks -ErrorAction SilentlyContinue)); Click-Named 'Dossier partagé'; $n = 0; while (-not (Get-SmbShare Docks -ErrorAction SilentlyContinue) -and $n++ -lt 60) { Start-Sleep 1 }; "Partagé en $n s"; $n = 0; while (-not (Get-NetFirewallRule -Name Docks-Partage -ErrorAction SilentlyContinue) -and $n++ -lt 60) { Start-Sleep 1 }; "Pare-feu réglé $n s après"; Start-Sleep 3; Shot 'S93B-partage' # le pare-feu vient en dernier
Check 'le partage est en place' ([bool](Get-SmbShare Docks -ErrorAction SilentlyContinue)); Check 'le dossier est partagé' ((Get-SmbShare Docks).Path -eq $t9); $q = @(Get-SmbShareAccess Docks); $q | % { "Accès : $($_.AccountName) $($_.AccessRight)" }; Check 'à un seul compte' ($q.Count -eq 1 -and $q[0].AccountName -like '*\docks-partage' -and $q[0].AccessRight -eq 'Change')
Check 'ce compte n''est d''aucun groupe' (-not (Get-LocalGroup | ? { (net localgroup $_.Name) -contains 'docks-partage' })); $r = Get-NetFirewallRule -Name Docks-Partage; Check 'réseau de la maison seulement' ("$($r.Profile)" -eq 'Private' -and "$(($r | Get-NetFirewallAddressFilter).RemoteAddress)" -eq 'LocalSubnet')
Click-Row 'Fichier pour Linux'; Start-Sleep 2; Shot 'S93C-fichier'; $brut = [IO.File]::ReadAllText($lf); Check 'le fichier pour Linux est prêt' ($brut -match "pc='$env:COMPUTERNAME'; ip='\d+\.\d+\.\d+\.\d+'; cle='(\w{20})'" -and -not $brut.Contains("`r") -and $brut.StartsWith('#!/bin/sh') -and $brut -notmatch '@(PC|IP|CLE|APPLI)@'); $cle = $Matches[1]
& "$env:ProgramFiles\Git\bin\bash.exe" -n ($lf -replace '\\', '/'); Check 'et il se lit' ($LASTEXITCODE -eq 0)
# L'autre PC : le même compte, par le réseau
$po = "\\127.0.0.1\Docks"; net use $po $cle /user:$env:COMPUTERNAME\docks-partage 2>&1 | Out-Host; Set-Content "$po\été.txt" 'de Linux'; Check 'ce qu''il écrit arrive ici' ((Get-Content "$t9\été.txt") -eq 'de Linux')
$b9 = "$env:USERPROFILE\Desktop\deplace"; New-Item -ItemType Directory "$b9\sous" -Force | Out-Null; Set-Content "$b9\sous\a.txt" 'dossier'; Set-Content "$env:USERPROFILE\Desktop\seul.txt" 'fichier'; Move-Item $b9 $t9; Move-Item "$env:USERPROFILE\Desktop\seul.txt" $t9; Start-Sleep 3
icacls "$t9\seul.txt" | Out-Host; Check 'un fichier déplacé ici s''ouvre là-bas' ((Get-Content "$po\seul.txt") -eq 'fichier'); Check 'un dossier aussi' ((Get-Content "$po\deplace\sous\a.txt") -eq 'dossier')
net use $po /delete /y 2>&1 | Out-Host; net use '\\127.0.0.1\C$' $cle /user:$env:COMPUTERNAME\docks-partage 2>&1 | Out-Host; Check 'il ne voit rien d''autre' ($LASTEXITCODE -ne 0); $global:LASTEXITCODE = 0
Click-Row 'Mot de passe'; Start-Sleep -Milliseconds 400; Shot 'S93D-copie'; Check 'le mot de passe se copie' ((Get-Clipboard -Raw) -eq $cle); Check 'sans aller dans l''historique' ([Windows.Forms.Clipboard]::ContainsData('ExcludeClipboardContentFromMonitorProcessing')); Set-Clipboard 'rien'
Fermer; Click-Tile 'settings'; Start-Sleep 1; Click-Tile 'cc-dark'; Start-Sleep 3; Outside; Ouvrir 'share'; Shot 'S93E-clair'
Click-Named 'Dossier partagé'; $n = 0; while ((Get-LocalUser docks-partage -ErrorAction SilentlyContinue) -and $n++ -lt 60) { Start-Sleep 1 }; Start-Sleep 3; Shot 'S93F-clair-eteint'
Check 'éteint, plus rien n''est partagé' (-not (Get-SmbShare Docks -ErrorAction SilentlyContinue) -and -not (Get-LocalUser docks-partage -ErrorAction SilentlyContinue) -and -not (Get-NetFirewallRule -Name Docks-Partage -ErrorAction SilentlyContinue)); Check 'et les fichiers restent' (Test-Path "$t9\été.txt"); Fermer
}
if ($Partie -eq 21) {
# Temps passé par appli
function By-Id($id) { @(foreach ($w in $A::RootElement.FindAll($T::Children, $c1)) { foreach ($e in $w.FindAll($T::Descendants, (New-Object Windows.Automation.PropertyCondition $A::AutomationIdProperty, $id))) { $e } }) }
function Texte($id) { $e = Tile $id; if ($e) { $e.Current.Name } }
function Theme($sujet) { Click-Tile "widgets-$sujet"; Start-Sleep -Milliseconds 600 }
function Bouton($n) { foreach ($w in $A::RootElement.FindAll($T::Children, $c1)) { $e = $w.FindFirst($T::Descendants, (New-Object Windows.Automation.AndCondition $t1, (New-Object Windows.Automation.PropertyCondition $A::NameProperty, $n))); if ($e) { return $e } } }
function Viser($e) { $e.SetFocus(); Start-Sleep -Milliseconds 700; $c = Center $e; Click-At $c[0] $c[1]; Start-Sleep 1 }
function Temps { [Text.Encoding]::UTF8.GetString([Security.Cryptography.ProtectedData]::Unprotect([IO.File]::ReadAllBytes("$env:APPDATA\Docks\temps.bin"), $null, 'CurrentUser')) | ConvertFrom-Json }
function Du-Jour { $j = @(Temps | ? Day -eq (Get-Date).ToString('yyyy-MM-dd'))[0]; $h = @{}; $j.Apps | % { $h[$_.Name] = [double]$_.Seconds }; $h }
function Ecrit { $f = "$env:APPDATA\Docks\temps.bin"; $d = (Get-Item $f).LastWriteTime; $t0 = Get-Date; while ((Get-Item $f).LastWriteTime -eq $d -and ((Get-Date) - $t0).TotalSeconds -lt 75) { Start-Sleep 1; if ($script:bouge) { [U]::mouse_event(1, 2, 0, 0, [IntPtr]::Zero); [U]::mouse_event(1, -2, 0, 0, [IntPtr]::Zero) } }; Du-Jour }
function Lignes { @(By-Id 'time-app' | % { $_.Current.Name }) }
$bouge = $true; $nh = (Get-Process -Id $note.Id).MainWindowHandle; Mettre-Devant $nh; $c = Center ($A::FromHandle($nh)); Click-At $c[0] $c[1]; $q0 = Ecrit; $q1 = Ecrit; $bn = @($q1.Keys | ? { $q1[$_] - [double]$q0[$_] -gt 5 }); "Compté en une minute : $(($bn | % { "$_ $([int]($q1[$_] - [double]$q0[$_])) s" }) -join ', ')"
Check 'une seule appli compte' ($bn.Count -eq 1 -and $bn[0] -match 'Notepad|Bloc'); $bn = $bn[0]; $s = $q1[$bn] - [double]$q0[$bn]; Check 'une minute devant compte une minute' ($s -gt 54 -and $s -lt 64); $tj = @(Temps); "Gardé : $($tj.Day -join ', ')"; Check 'une semaine de jours' (@($tj | ? { $_.Day.Length -eq 10 }).Count -eq 6); $vj = (Get-Date).AddDays(-7).ToString('yyyy-MM'); Check 'le jour d''avant est dans son mois' (@(@($tj | ? Day -eq $vj)[0].Apps | ? Name -eq 'Roblox Player')[0].Seconds -eq 16200); Check 'le mois de plus d''un an est parti' (@($tj | ? { $_.Day.Length -eq 7 }).Count -eq 2)
# Parti : plus rien ne compte
$bouge = $false; Start-Sleep 25; Start-Sleep 65; $q2 = Du-Jour; $q = $q2[$bn] - $q1[$bn]; "Parti : $([int]$q) s comptées"; Check 'sans personne, le temps s''arrête' ($q -gt 10 -and $q -lt 32)
Click-Tile 'time'; Start-Sleep 2; [U]::SetCursorPos(300, 1040) | Out-Null; Start-Sleep 1; Check 'une appli à part' (@(Win 'time').Count -eq 1); Shot 'S94A-jour'; Lignes | % { "  $_" }; $jr = Texte 'time-total'; "Aujourd'hui : $jr"; Check 'les applis du jour, toutes' ((Lignes)[0] -eq 'Roblox Player, 45 min' -and (Lignes) -contains 'Discord, 22 min' -and (Lignes).Count -eq 11); Check 'le total du jour' ($jr -match '^1 h \d\d$')
Click-Tile 'time-day-4'; Check 'un clic sur un jour le montre' ((Texte 'time-total') -eq '4 h 09' -and (Lignes)[0] -eq 'Roblox Player, 2 h 18'); "Jour le plus long : $(Texte 'time-top') ; $(Texte 'time-part') applis"; Check 'le jour le plus long' ((Texte 'time-top') -match " $((Get-Date).AddDays(-1).Day)$"); Check 'et combien d''applis' ((Texte 'time-part') -eq '10'); $c = Center (Tile 'time-day-5'); [U]::SetCursorPos([int]$c[0], [int]$c[1]) | Out-Null; Start-Sleep 2; Shot 'S94B-autre-jour'
# La barre part de la ligne du zéro, et sa hauteur dit vrai : 4 h 09 sur 6 h
$r = (Tile 'time-day-4').Current.BoundingRectangle; $im = New-Object Drawing.Bitmap 1, ([int]$r.Height); $g = [Drawing.Graphics]::FromImage($im); $g.CopyFromScreen([int]($r.X + $r.Width / 2), [int]$r.Y, 0, 0, $im.Size); $bleu = @(0..($im.Height - 1) | ? { $x = $im.GetPixel(0, $_); $x.B -gt 180 -and $x.R -lt 90 }); "Barre : $($bleu.Count) px sur $($im.Height), jusqu'à $($bleu[-1])"
Check 'la barre part du zéro' ($bleu[-1] -ge $im.Height - 2); Check 'et sa hauteur est juste' ([Math]::Abs($bleu.Count / $im.Height - 4.155 / 6) -lt .03)
Click-Tile 'time-day-3'; Check 'un jour sans rien' ((Texte 'time-total') -eq '0 min' -and (Lignes).Count -eq 0); Shot 'S94C-jour-vide'
Click-Tile 'time-Semaine'; Start-Sleep 1; $sm = Texte 'time-total'; "Semaine : $sm, $((Lignes)[0])"; Check 'la semaine additionne les jours' ((Lignes)[0] -eq 'Roblox Player, 9 h 03'); Shot 'S94D-semaine'
Click-Row 'Roblox Player*'; Start-Sleep 1; "Roblox : $(Texte 'time-mean') par jour, $(Texte 'time-part')"; Check 'un clic sur une appli montre ses jours' ((Texte 'time-title') -eq 'Roblox Player' -and (Texte 'time-total') -eq '9 h 03'); Check 'sa moyenne et sa part' ((Texte 'time-mean') -eq '1 h 30' -and (Texte 'time-part') -match '^5\d %$'); Shot 'S94E-une-appli'
Click-Tile 'time-Année'; Start-Sleep 1; "Année, Roblox : $(Texte 'time-total'), $(Texte 'time-mean') par mois, le plus long $(Texte 'time-top')"; Check 'l''année d''une appli : la semaine, le jour d''avant et le vieux mois' ((Texte 'time-total') -eq '53 h 33'); Shot 'S94O-annee-appli'
Click-Tile 'time-all'; Start-Sleep 1; Shot 'S94O-annee'; $ta = Texte 'time-total'; Check 'toutes les applis de l''année' ((Lignes) -contains 'Vieux jeu, 2 h 00'); Click-Tile 'time-month-8'; Start-Sleep 1; Check 'un clic sur un mois le montre' ((Texte 'time-total') -eq '42 h 00' -and (Lignes).Count -eq 2); Shot 'S94O-un-mois'; Click-Tile 'time-month-8'; Start-Sleep 1; Check 'un second clic rend l''année' ((Texte 'time-total') -eq $ta)
Click-Tile 'time-Semaine'; Start-Sleep 1; Click-Row 'Roblox Player*'; Start-Sleep 1; Click-Tile 'time-day-3'; Check 'un jour sans elle : elle reste choisie' ((Texte 'time-title') -eq 'Roblox Player' -and (Texte 'time-total') -eq '0 min' -and (Lignes).Count -eq 1); Click-Tile 'time-Semaine'; Click-Tile 'time-all'; Check 'retour à toutes' ((Texte 'time-total') -eq $sm)
Click-Tile 'settings'; Start-Sleep 1; Click-Tile 'cc-dark'; Start-Sleep 3; Outside; Click-Tile 'time-day-5'; Start-Sleep 1; Shot 'S94F-clair'; Click-Tile 'time-Semaine'; Start-Sleep 1; Shot 'S94G-clair-semaine'; Click-Tile 'time-close'; Start-Sleep 1; Check 'elle se ferme' (@(Win 'time').Count -eq 0); Ouvrir 'modes'; Check 'plus rien dans les réglages' (-not (Tile 'set-time')); Fermer; Click-Tile 'tools'; Start-Sleep 1; Shot 'S94M-outils-clair'; Outside; Start-Sleep 1
# Les widgets, en clair puis en sombre
$sf = "$env:APPDATA\Docks\settings.json"; Outil 'widgets'; Start-Sleep 1; Theme 'Mon PC'; Start-Sleep 1; foreach ($n in @(foreach ($w in $A::RootElement.FindAll($T::Children, $c1)) { foreach ($e in $w.FindAll($T::Descendants, $t1)) { if ($e.Current.AutomationId -like 'widget-spent*') { $e.Current.AutomationId } } })) { $n; (Tile $n).GetCurrentPattern([Windows.Automation.InvokePattern]::Pattern).Invoke(); Start-Sleep 1 }
Shot 'S94H-choix'; Fermer; Stop-Process -Name notepad -ErrorAction SilentlyContinue; Keys 0x5B 0x4D; Start-Sleep 2; Shot 'S94I-widgets-clair'; $w = @(Win 'desk-spent'); Check 'les deux tailles posées' ($w.Count -eq 2)
Click-Tile 'settings'; Start-Sleep 1; Click-Tile 'cc-dark'; Start-Sleep 3; Outside; Shot 'S94J-widgets-sombre'; $c = (@(Win 'desk-spent')[0]).Current.BoundingRectangle; Click-At ($c.X + 24) ($c.Y + 20); Start-Sleep 1; Check 'un clic ouvre l''appli' ([bool](Tile 'time-total'))
# Éteint, puis effacé
Start-Sleep 1; Click-Tile 'time-more'; Start-Sleep 1; Shot 'S94K-menu'; Click-Row 'Compter le temps par appli'; Start-Sleep 2; Check 'éteint, c''est gardé' (-not (Get-Content $sf -Raw -Encoding UTF8 | ConvertFrom-Json).Times); Check 'et la case quitte le dock' (-not (Tile 'time')); Shot 'S94K-eteint'
Click-Tile 'time-more'; Start-Sleep 1; Click-Row 'Tout effacer…'; Start-Sleep 1; Shot 'S94K-effacer'; Check 'il demande avant' (@(Temps).Count -gt 0); Click-Row 'Effacer'; Start-Sleep 2; Check 'tout est effacé' (@(Temps).Count -eq 0 -and (Texte 'time-total') -eq '0 min' -and (Lignes).Count -eq 0); Shot 'S94L-vide'
Click-Row 'Reprendre'; Start-Sleep 2; Check 'il recompte, et la case revient' ((Get-Content $sf -Raw -Encoding UTF8 | ConvertFrom-Json).Times -and [bool](Tile 'time')); Click-Tile 'time-close'; Start-Sleep 1; Click-Tile 'tools'; Start-Sleep 1; Shot 'S94N-outils-sombre'; Click-Tile 'tool-time'; Start-Sleep 2; Check 'aussi dans Outils' (@(Win 'time').Count -eq 1); Click-Tile 'time-close'
}
if ($Partie -eq 22) {
# Paroles de la musique en cours
function Texte($id) { $e = Tile $id; if ($e) { $e.Current.Name } }
function Attendre($quoi, $test) { $t0 = Get-Date; while (-not (& $test) -and ((Get-Date) - $t0).TotalSeconds -lt 12) { Start-Sleep -Milliseconds 200 }; Check $quoi ([bool](& $test)) }
function Position { foreach ($i in 1..20) { try { return [double]::Parse([IO.File]::ReadAllText("$env:TEMP\position.txt"), [Globalization.CultureInfo]::InvariantCulture) } catch { Start-Sleep -Milliseconds 5 } } }
function Chantee { $w = Win 'lyrics'; if ($w) { $e = @($w)[0].FindFirst($T::Descendants, (New-Object Windows.Automation.PropertyCondition $A::ItemStatusProperty, 'chantée')); if ($e) { $e.Current.Name } } }
function Chantee-Vraie { $n = Chantee; if ("$n" -eq '') { $n = Chantee }; $n } # la ligne chantée change de couche : lue à cet instant précis, elle n'est nulle part
function Titre($x) { foreach ($i in 1..40) { try { Set-Content "$env:TEMP\titre.txt" $x -Encoding UTF8 -ErrorAction Stop; return } catch { Start-Sleep -Milliseconds 25 } }; throw 'titre.txt toujours occupé' } # le lecteur d'essai le relit sans arrêt
$vers = @(Get-Content "$env:TEMP\paroles.ps1" -Encoding UTF8 | ? { $_ -like '$vers =*' })[0]; Invoke-Expression $vers; $heures = @(); $s = 6.5; foreach ($v in $vers) { $heures += $s; $s += $(if ($v) { 3 } else { 7 }) }
function Attendue($x) { $r = ''; for ($i = 0; $i -lt $heures.Count; $i++) { if ($heures[$i] -le $x) { $r = $vers[$i] } }; $r }
Check 'la case Paroles est dans le dock' ([bool](Tile 'lyrics')); Click-Tile 'lyrics'; Attendre 'sans musique, elle le dit' { (Texte 'lyrics-note') -eq 'Rien en lecture' }; [U]::SetCursorPos(300, 1040) | Out-Null; Start-Sleep 1; Shot 'S95A-rien'; Check 'et rien n''est demandé' (-not (Test-Path "$env:TEMP\demandes.txt"))
$lect = Lecteur 'Un titre|Une artiste|70'; Attendre 'le titre arrive' { (Texte 'lyrics-title') -eq 'Un titre' }; Attendre 'les paroles aussi' { (Texte 'lyrics-line-1') -eq $vers[0] }; Start-Sleep 1; "Position : $(Position)"; Shot 'S95B-intro'
# Au milieu d'une ligne, les mots déjà chantés sont blancs et les autres encore pâles
function Remplie($id) {
  $q = (Tile $id).Current.BoundingRectangle; $b = New-Object Drawing.Bitmap ([int]$q.Width), ([int]$q.Height); $g = [Drawing.Graphics]::FromImage($b); $g.CopyFromScreen([int]$q.X, [int]$q.Y, 0, 0, $b.Size); $g.Dispose(); $clair = @{}
  for ($x = 0; $x -lt $b.Width; $x += 2) { $max = 0; for ($yy = 0; $yy -lt $b.Height; $yy += 2) { $c = $b.GetPixel($x, $yy); $l = .3 * $c.R + .59 * $c.G + .11 * $c.B; if ($l -gt $max) { $max = $l } }; if ($max -gt 140) { $clair[$x] = $max } }
  $b.Dispose(); $cols = @($clair.Keys | Sort-Object); $n = [int]($cols.Count / 4); $g1 = ($cols | Select-Object -First $n | % { $clair[$_] } | Measure-Object -Average).Average; $d1 = ($cols | Select-Object -Last $n | % { $clair[$_] } | Measure-Object -Average).Average
  "Début de la ligne : $([int]$g1), fin : $([int]$d1) ($($cols.Count) colonnes)" | Out-Host; $g1, $d1
}
# La ligne allumée est celle qu'on chante, à un tiers de seconde près
function Depense($quoi, $jusqua) { $p.Refresh(); $u0 = $p.TotalProcessorTime; $d0 = Get-Date; while ((Position) -lt $jusqua) { Start-Sleep -Milliseconds 200 }; $p.Refresh(); "Processeur, $quoi : {0:0.0} % d'un coeur ; mémoire {1:0} Mo" -f (($p.TotalProcessorTime - $u0).TotalSeconds / ((Get-Date) - $d0).TotalSeconds * 100), ($p.WorkingSet64 / 1MB) }
$bon = 0; $total = 0; $vues = @(); while ((Position) -lt 32) { $avant = Position; $n = Chantee-Vraie; $apres = Position; $ok = @((Attendue ($avant - .12)), (Attendue ($apres + .34))); $total++; if ("$n" -in $ok -or ("$n" -eq '' -and '' -in $ok)) { $bon++ } else { "  $avant : « $n » au lieu de « $($ok -join ' / ') »" }; if ($n -and $n -ne $vues[-1]) { $vues += $n; if ($vues.Count -eq 2) { Start-Sleep -Milliseconds 120; Shot 'S95C-glisse' }; if ($vues.Count -eq 3) { while ((Position) -lt 13.7) { Start-Sleep -Milliseconds 20 }; $mots = Remplie 'lyrics-line-3' }; if ($vues.Count -eq 4) { foreach ($i in 1..3) { Start-Sleep -Milliseconds 350; Shot "S95O-mots-$i" } }; if ($vues.Count -eq 5) { Start-Sleep 1; Shot 'S95D-longue' } }; Start-Sleep -Milliseconds 150 }
"Bonne ligne $bon fois sur $total ; vues : $($vues.Count)"; Check 'la bonne ligne s''allume au bon moment' ($total -gt 25 -and $bon -ge $total - 1); Check 'toutes les lignes sont passées' ((($vues | Select-Object -First 8) -join '|') -eq (($vers | Select-Object -First 8) -join '|')); Shot 'S95E-pause-musicale'; Check 'les mots se remplissent un par un' ($mots[0] -gt $mots[1] + 40)
# Ce que ça coûte, pendant que ça défile
Depense 'sans paroles, les points' 37; Depense 'cinq lignes qui passent' 53.5
# Un clic sur une ligne y va ; la molette parcourt, puis tout revient à la ligne chantée
$e = Tile 'lyrics-line-13'; $c = Center $e; $r = (@(Win 'lyrics')[0]).Current.BoundingRectangle; "Ligne visée : $($e.Current.Name), en $($c -join ', ')"; Click-At $c[0] $c[1]; Start-Sleep -Milliseconds 400; $x = Position; "Après le clic : $x s, attendu $($heures[12])"; Shot 'S95Y-clic'; Check 'un clic sur une ligne y va' ([Math]::Abs($x - $heures[12]) -lt 1.6); Start-Sleep 1; Check 'et elle s''allume' ((Chantee) -in $vers[12], $vers[13])
Set-Content "$env:TEMP\pause" 1; Start-Sleep 2; Remove-Item "$env:TEMP\pause"; $n = Chantee; [U]::SetCursorPos([int]($r.X + $r.Width * .7), [int]($r.Y + $r.Height * .5)) | Out-Null; Start-Sleep 1; Shot 'S95F-en-pause'; $h0 = (Tile 'lyrics-line-5').Current.BoundingRectangle.Y
foreach ($i in 1..8) { [U]::mouse_event(0x800, 0, 0, 120, [IntPtr]::Zero); Start-Sleep -Milliseconds 60 }; Start-Sleep -Milliseconds 600; $h1 = (Tile 'lyrics-line-5').Current.BoundingRectangle.Y; Shot 'S95G-molette'; Check 'la molette fait défiler' ($h1 -gt $h0 + 300); Check 'en pause, la ligne reste' ((Chantee) -eq $n)
Click-Named-Button 'Avancer les paroles'; Check 'le décalage se règle' ((Texte 'lyrics-late') -eq '+0,5 s'); Click-Named-Button 'Retarder les paroles'; Check 'et se remet' ((Texte 'lyrics-late') -eq 'À l''heure')
[U]::SetCursorPos(300, 1040) | Out-Null; Click-Named-Button 'Lecture'; Start-Sleep 5; Check 'tout revient à la ligne chantée' ([Math]::Abs((Tile 'lyrics-line-5').Current.BoundingRectangle.Y - $h1) -gt 200)
# Le nom d'une vidéo, une version trop longue écartée
Titre 'Une artiste - La vidéo (Clip officiel)|UneArtisteVEVO|68'; Attendre 'une vidéo : le bon titre, la bonne durée' { (Texte 'lyrics-line-0') -eq 'La bonne version' }; Shot 'S95H-video'
Titre 'Sans rythme|Une artiste|70'; Attendre 'sans rythme : tout le texte' { (Texte 'lyrics-line-0') -eq $vers[0] }; Start-Sleep 1; Check 'aucune ligne allumée' (-not (Chantee)); Shot 'S95I-sans-rythme'
Titre 'Mot à mot|Une artiste|70'; Attendre 'une heure par mot : le texte reste propre' { (Texte 'lyrics-line-0') -eq 'Je tiens longtemps' }; while ((Position) -lt 4.2) { Start-Sleep -Milliseconds 20 }; Shot 'S95P-lettres-1'; while ((Position) -lt 5.2) { Start-Sleep -Milliseconds 20 }; Shot 'S95P-lettres-2'
Titre 'Muette|Une artiste|70'; Attendre 'instrumental' { (Texte 'lyrics-note') -eq 'Instrumental' }; Titre 'Inconnue|Une artiste|70'; Attendre 'sans paroles' { (Texte 'lyrics-note') -eq 'Pas de paroles pour ce titre' }; Start-Sleep 1; Shot 'S95J-sans-paroles'
Set-Content "$env:TEMP\panne.txt" 1; Titre 'Un titre |Une artiste|70'; Attendre 'service en panne' { (Texte 'lyrics-note') -eq 'Paroles injoignables' }; Remove-Item "$env:TEMP\panne.txt"; $t0 = Get-Date; while (-not (Tile 'lyrics-line-1') -and (Texte 'lyrics-note') -eq 'Paroles injoignables' -and ((Get-Date) - $t0).TotalSeconds -lt 25) { Start-Sleep 1 }; Check 'puis il réessaie tout seul' ((Texte 'lyrics-note') -ne 'Paroles injoignables')
# En clair, en grand, puis depuis le petit lecteur
Titre 'Un titre|Une artiste|70'; Start-Sleep 2; Attendre 'déjà lues : là tout de suite' { (Texte 'lyrics-line-1') -eq $vers[0] }; Click-Tile 'settings'; Start-Sleep 1; Click-Tile 'cc-dark'; Start-Sleep 2; Outside; Click-Tile 'lyrics'; [U]::SetCursorPos(300, 1040) | Out-Null; while ((Position) -lt 14) { Start-Sleep -Milliseconds 200 }; Shot 'S95K-clair'
Click-Tile 'lyrics-max'; Start-Sleep 2; [U]::SetCursorPos(300, 1040) | Out-Null; Start-Sleep 1; Shot 'S95L-clair-grand'; Click-Tile 'settings'; Start-Sleep 1; Click-Tile 'cc-dark'; Start-Sleep 2; Outside; Start-Sleep 1; Shot 'S95M-sombre-grand'
if (-not (Win 'lyrics')) { Click-Tile 'lyrics'; Start-Sleep 1 }; Click-Tile 'lyrics-close'; Start-Sleep 1; Check 'elle se ferme' (-not (Win 'lyrics')); Ouvrir 'music'; Click-Row 'Dans le dock'; Start-Sleep 1; Fermer; Start-Sleep 2; Click-Tile 'music'; Start-Sleep 1; Shot 'S95N-petit-lecteur'; Click-Tile 'player-lyrics'; Start-Sleep 2; Check 'le petit lecteur l''ouvre aussi' ([bool](Win 'lyrics')); Click-Tile 'lyrics-close'
# Avec une carte graphique, le fond coule tout seul : même chemin, dessiné ici par le processeur
Stop-Process $p; Start-Sleep 2; $env:DOCKS_CARTE = 0; $p = Start-Process $Exe -PassThru; $c1 = New-Object Windows.Automation.PropertyCondition $A::ProcessIdProperty, $p.Id; Start-Sleep 7; Titre 'Un titre|Une artiste|70.0'; Click-Tile 'lyrics'; [U]::SetCursorPos(300, 1040) | Out-Null; Attendre 'carte graphique : les paroles sont là' { (Texte 'lyrics-line-1') -eq $vers[0] }
function Coin { $q = (@(Win 'lyrics')[0]).Current.BoundingRectangle; $b = New-Object Drawing.Bitmap 1, 1; $g = [Drawing.Graphics]::FromImage($b); $s = 0; foreach ($f in .1, .25, .4, .55) { $g.CopyFromScreen([int]($q.X + $q.Width * .415), [int]($q.Y + $q.Height * $f), 0, 0, $b.Size); $c = $b.GetPixel(0, 0); "$($c.R) $($c.G) $($c.B)" }; $g.Dispose(); $b.Dispose() }
while ((Position) -lt 8) { Start-Sleep -Milliseconds 200 }; $avant = @(Coin) -join ', '; Shot 'S95Q-carte-1'; Start-Sleep 6; $apres = @(Coin) -join ', '; Shot 'S95Q-carte-2'; "Fond : $avant puis $apres"; Check 'carte graphique : le fond coule' ($avant -ne $apres); Check 'et la bonne ligne est allumée' ((Chantee) -in (Attendue (Position)), (Attendue ((Position) + .4))); Click-Tile 'lyrics-close'
# Réglage automatique, puis mode Jeu : plus aucune animation
Stop-Process $p; Start-Sleep 2; $env:DOCKS_CARTE = $null; $p = Start-Process $Exe -PassThru; $c1 = New-Object Windows.Automation.PropertyCondition $A::ProcessIdProperty, $p.Id; Start-Sleep 7; Titre 'Un titre|Une artiste|70'; Click-Tile 'lyrics'; [U]::SetCursorPos(300, 1040) | Out-Null; Attendre 'réglage automatique : les paroles sont là' { (Texte 'lyrics-line-1') -eq $vers[0] }
while ((Position) -lt 10.3) { Start-Sleep -Milliseconds 100 }; Check 'la bonne ligne aussi' ((Chantee) -in (Attendue (Position)), (Attendue ((Position) + .4))); Depense 'réglage automatique' 26
Click-Tile 'settings'; Start-Sleep 1; Click-Tile 'cc-mode-0'; Start-Sleep 2; Click-At 150 700; Titre 'Un titre|Une artiste|70.0'; Start-Sleep 1; [U]::SetCursorPos(300, 1040) | Out-Null; while ((Position) -lt 9.9) { Start-Sleep -Milliseconds 50 }; Depense 'mode Jeu, les lignes' 16.2; $bloc = Remplie 'lyrics-line-4'; Shot 'S95R-mode-jeu'; Check 'mode Jeu : la ligne s''allume d''un bloc' ([Math]::Abs($bloc[0] - $bloc[1]) -lt 25); Check 'mode Jeu : la bonne ligne' ((Chantee) -in (Attendue (Position)), (Attendue ((Position) + .4)))
while ((Position) -lt 31) { Start-Sleep -Milliseconds 100 }; Click-Tile 'settings'; Start-Sleep 1; Click-Tile 'cc-mode-0'; Start-Sleep 1; Click-At 150 700; [U]::SetCursorPos(300, 1040) | Out-Null; while ((Position) -lt 41.7) { Start-Sleep -Milliseconds 50 }; $mots = Remplie 'lyrics-line-11'; Shot 'S95S-apres-jeu'; Check 'mode Jeu quitté : les mots s''animent de nouveau' ($mots[0] -gt $mots[1] + 40)
# Le choix des animations, dans les réglages, puis pour le mode Jeu
function Milieu($titre) { Titre $titre; Start-Sleep 1; [U]::SetCursorPos(300, 1040) | Out-Null; while ((Position) -lt 16.7) { Start-Sleep -Milliseconds 50 }; Remplie 'lyrics-line-4' }
function Regle { Get-Content "$env:APPDATA\Docks\settings.json" -Raw -Encoding UTF8 | ConvertFrom-Json }
Ouvrir 'music'; Click-Row 'Animations : Simples'; Start-Sleep 1; Shot 'S95T-reglage'; Fermer; Check 'animations simples choisies' ((Regle).LyricsStyle -eq 1); $bloc = Milieu 'Un titre|Une artiste|70'; Shot 'S95U-simples'; Check 'simples : la ligne s''allume d''un bloc' ([Math]::Abs($bloc[0] - $bloc[1]) -lt 25)
Ouvrir 'modes'; Click-Tile 'set-mode-0'; Start-Sleep 1; Shot 'S95V-mode-jeu-reglage'; Click-Row 'Animations des paroles : Mot par mot'; Start-Sleep 1; Fermer; Check 'le mode Jeu a son propre choix' ((Regle).Modes[0].Lyrics -eq 0); Click-Tile 'settings'; Start-Sleep 1; Click-Tile 'cc-mode-0'; Start-Sleep 2; Click-At 150 700
$mots = Milieu 'Un titre|Une artiste|70.0'; Shot 'S95W-jeu-mot-par-mot'; Check 'mode Jeu réglé sur mot par mot : les mots s''animent' ($mots[0] -gt $mots[1] + 40); Click-Tile 'settings'; Start-Sleep 1; $c = Center (Tile 'cc-mode-0'); Click-At $c[0] $c[1] $true; Start-Sleep 1; Shot 'S95X-panneau'; Click-Tile 'cc-back'; Start-Sleep 1; Click-Tile 'cc-mode-0'; Start-Sleep 1; Click-At 150 700; Click-Tile 'lyrics-close'
# Le volume du lecteur, et son bouton d'ouverture
function Son { @("$(Get-Content $env:DOCKS_APPLIS -Encoding UTF8 | ? { $_ -like '*Lecteur.exe*' })".Split(';')) }
function Signe { (Tile 'lyrics-mute').FindFirst($T::Descendants, [Windows.Automation.Condition]::TrueCondition).Current.Name }
Click-Tile 'lyrics'; Start-Sleep 3; $q = (Tile 'lyrics-title').Current.BoundingRectangle; [U]::SetCursorPos([int]($q.X + $q.Width / 2), [int]($q.Y - 150)) | Out-Null; Start-Sleep 1; Shot 'S95Z-boutons'; [U]::SetCursorPos(300, 1040) | Out-Null; Start-Sleep 1; Shot 'S96A-volume'; $v = (Curseur 'Volume de la musique').GetCurrentPattern([Windows.Automation.RangeValuePattern]::Pattern).Current.Value; "Volume lu : $v"; Check 'le volume est celui du lecteur' ([Math]::Abs($v - .6) -lt .011)
Regler 'Volume de la musique' .25; "Lecteur : $(Son)"; Check 'le curseur règle le lecteur' ((Son)[1] -eq '0.25'); Click-Tile 'lyrics-mute'; Start-Sleep 1; Check 'le haut-parleur le coupe' ((Son)[2] -eq '1'); Shot 'S96B-coupe'; Click-Tile 'lyrics-mute'; Start-Sleep 1; Check 'et le remet, au même volume' ((Son)[1] -eq '0.25' -and (Son)[2] -eq '0')
Set-Content $env:DOCKS_APPLIS "$env:TEMP\Lecteur.exe;0.9;0" -Encoding UTF8; Attendre 'changé ailleurs : le curseur suit' { [Math]::Abs((Curseur 'Volume de la musique').GetCurrentPattern([Windows.Automation.RangeValuePattern]::Pattern).Current.Value - .9) -lt .011 }
$q = (Tile 'lyrics-title').Current.BoundingRectangle; [U]::SetCursorPos([int]($q.X + $q.Width / 2), [int]($q.Y - 110)) | Out-Null; Start-Sleep -Milliseconds 500; foreach ($i in 1..5) { [U]::mouse_event(0x800, 0, 0, -120, [IntPtr]::Zero); Start-Sleep -Milliseconds 80 }; Start-Sleep 1; "Lecteur : $(Son)"; Check 'la molette sur la pochette aussi' ((Son)[1] -eq '0.8')
Click-Tile 'lyrics-app'; Attendre 'le bouton ouvre l''appli qui joue' { @(Get-Process Lecteur | ? { $_.MainWindowTitle -eq 'Fenêtre du lecteur' }).Count -eq 1 }; $fen = @(Get-Process Lecteur | ? { $_.MainWindowTitle -eq 'Fenêtre du lecteur' })[0]; [void][Ex]::ShowWindow($fen.MainWindowHandle, 6); Start-Sleep 1; Shot 'S96C-reduite'
Click-Tile 'lyrics-app'; Attendre 'réduite, elle revient devant' { [Ex]::GetForegroundWindow() -eq $fen.MainWindowHandle }; Start-Sleep 1; Check 'sans en ouvrir une autre' (@(Get-Process Lecteur).Count -eq 2); Shot 'S96D-ouverte'; Stop-Process $fen
Click-Tile 'lyrics-close'; "Demandes : $(@(Get-Content "$env:TEMP\demandes.txt").Count)"; Stop-Process $lect
}
if ($Partie -eq 24) {
# Affichage allégé de la version d'essai : même image, clics à travers le vide, et ce qu'il coûte face à l'affichage normal
Add-Type 'using System; using System.Runtime.InteropServices; public static class Sous { public struct P { public int X, Y; } [DllImport("user32")] static extern IntPtr WindowFromPoint(P p); [DllImport("user32")] static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid); public static int Qui(int x, int y) { uint p; GetWindowThreadProcessId(WindowFromPoint(new P { X = x, Y = y }), out p); return (int)p; } }'
Stop-Process -Name notepad -ErrorAction SilentlyContinue; $manque = New-Object Collections.ArrayList; function Note($what, $ok) { if ($ok) { "ok : $what" } else { [void]$manque.Add($what); "RATÉ : $what" } }
function Balaie($s) { # la souris va et vient sur les deux docks
  $q = Get-Process -Id $p.Id; $d = @(Get-Process dwm); $a0 = $q.TotalProcessorTime.TotalSeconds; $d0 = ($d | % { $_.TotalProcessorTime.TotalSeconds } | Measure-Object -Sum).Sum; $t0 = Get-Date; $k = 0
  while (((Get-Date) - $t0).TotalSeconds -lt $s) { $f = ([Math]::Sin($k / 25) + 1) / 2; if ([Math]::Floor($k / 160) % 2) { [U]::SetCursorPos(780 + [int](360 * $f), 1045) | Out-Null } else { [U]::SetCursorPos(1885, 160 + [int](700 * $f)) | Out-Null }; $k++; Start-Sleep -Milliseconds 15 }
  $q.Refresh(); $d | % { $_.Refresh() }; $r = ((Get-Date) - $t0).TotalSeconds; "Docks {0:0.0} % d'un coeur, affichage de Windows {1:0.0} %" -f (($q.TotalProcessorTime.TotalSeconds - $a0) / $r * 100), ((($d | % { $_.TotalProcessorTime.TotalSeconds } | Measure-Object -Sum).Sum - $d0) / $r * 100)
}
foreach ($tour in 1..2) { foreach ($essai in '0', '1') {
  Stop-Process -Name Docks -ErrorAction SilentlyContinue; Start-Sleep 2; $env:DOCKS_ESSAI = $essai; $p = Start-Process $Exe -PassThru; $c1 = New-Object Windows.Automation.PropertyCondition $A::ProcessIdProperty, $p.Id; Start-Sleep 12; [U]::SetCursorPos(300, 500) | Out-Null; Start-Sleep 2
  if ($tour -eq 1) {
    Shot "SZ$essai-repos"; $c = Center (Tile 'settings'); [U]::SetCursorPos($c[0], $c[1]) | Out-Null; Start-Sleep 1; Shot "SZ$essai-survol"; "Sous la souris : $([Sous]::Qui($c[0], $c[1])) (dock : $($p.Id))"; Note "$essai : la case reçoit la souris" ([Sous]::Qui($c[0], $c[1]) -eq $p.Id); [U]::SetCursorPos(300, 500) | Out-Null; Start-Sleep 2
    foreach ($v in (1700, 540), (1840, 540), (200, 1050), (960, 960), (1500, 1060)) { Note "$essai : le vide laisse passer en $($v -join ' ')" ([Sous]::Qui($v[0], $v[1]) -ne $p.Id) }
    Click-Tile 'settings'; Start-Sleep 2; Shot "SZ$essai-parametres"; Note "$essai : un clic ouvre" ([bool](Tile 'cc-back') -or [bool](Tile 'cc-dark')); Outside; Start-Sleep 1
  }
  "Animations, affichage $(if ($essai -eq '1') { 'allégé' } else { 'normal' }) : $(Balaie 12)"
} }
$env:DOCKS_ESSAI = $null; if ($manque.Count) { Check ($manque -join ' ; ') $false }
}
# 7. Au repos, le dock ne doit presque rien consommer ; et le journal doit être vide
Start-Sleep 2; $p.Refresh(); $t0 = $p.TotalProcessorTime; Start-Sleep 6; $p.Refresh()
"Processeur au repos : {0:0.0} % d'un coeur ; mémoire {1:0} Mo" -f (($p.TotalProcessorTime - $t0).TotalSeconds / 6 * 100), ($p.WorkingSet64 / 1MB)
if ($Partie -in 0, 25) {
# Les barres à choix : une bulle de verre va d'un mot à l'autre, s'attrape, et ne fait rien au repos.
Add-Type -ReferencedAssemblies System.Drawing, System.Drawing.Common, System.Drawing.Primitives, System.Private.Windows.Core, System.Private.Windows.GdiPlus, System.Windows.Forms, System.Collections, System.Linq, System.Threading, System.Threading.Thread, System.Runtime @'
using System; using System.Collections.Generic; using System.Drawing; using System.Drawing.Imaging; using System.Linq; using System.Runtime.InteropServices; using System.Threading;
public static class Bulle {
  [StructLayout(LayoutKind.Sequential)] struct Point_ { public int X, Y; } [StructLayout(LayoutKind.Sequential)] struct Rect_ { public int L, T, R, B; }
  [StructLayout(LayoutKind.Sequential)] struct Pointer_ { public uint type, id, frame; public int flags; public IntPtr device, target; public Point_ px, him, pxRaw, himRaw; public uint time, history; public int input; public uint keys; public ulong perf; public uint button; }
  [StructLayout(LayoutKind.Sequential)] struct Touch_ { public Pointer_ p; public uint flags, mask; public Rect_ contact, raw; public uint orientation, pressure; }
  [DllImport("user32", SetLastError = true)] static extern bool InitializeTouchInjection(uint n, uint mode); [DllImport("user32", SetLastError = true)] static extern bool InjectTouchInput(uint n, Touch_[] c);
  static bool ready; static bool Doigt(int x, int y, int flags) { var t = new Touch_(); t.p.type = 2; t.p.flags = flags; t.p.px.X = x; t.p.px.Y = y; t.mask = 1; t.contact = new Rect_ { L = x - 2, T = y - 2, R = x + 2, B = y + 2 }; return InjectTouchInput(1, new[] { t }); }
  public static bool Brancher() { return ready || (ready = InitializeTouchInjection(1, 1)); }
  public static string Glisser(int x0, int x1, int y) { if (!Doigt(x0, y, 0x10006)) return "refusé " + Marshal.GetLastWin32Error(); Thread.Sleep(60); for (int i = 1; i <= 20; i++) { Doigt(x0 + (x1 - x0) * i / 20, y, 0x20006); Thread.Sleep(16); } Thread.Sleep(60); Doigt(x1, y, 0x40000); return "ok"; }
  public static List<Bitmap> Images = new List<Bitmap>(); public static List<long> Temps = new List<long>(); static Thread fil;
  public static void Filmer(int x, int y, int w, int h, int ms) { Images = new List<Bitmap>(); Temps = new List<long>(); fil = new Thread(() => { var t = System.Diagnostics.Stopwatch.StartNew(); while (t.ElapsedMilliseconds < ms) { var b = new Bitmap(w, h); using (var g = Graphics.FromImage(b)) g.CopyFromScreen(x, y, 0, 0, b.Size); if (Images.Count == 0 || !Pareil(b, Images[Images.Count - 1])) { Images.Add(b); Temps.Add(t.ElapsedMilliseconds); } Thread.Sleep(2); } }); fil.Start(); }
  public static void Fini() { fil.Join(); }
  static byte[] Octets(Bitmap b) { var d = b.LockBits(new Rectangle(0, 0, b.Width, b.Height), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb); var o = new byte[d.Stride * b.Height]; Marshal.Copy(d.Scan0, o, 0, o.Length); b.UnlockBits(d); return o; }
  public static bool Pareil(Bitmap a, Bitmap b) { return Enumerable.SequenceEqual(Octets(a), Octets(b)); }
  // Du bord gauche au bord droit de la bulle : la plus longue suite de points plus clairs que la barre, sur une ligne au-dessus des mots.
  public static int[] Bords(Bitmap b, int ligne) { int L(int x) { var c = b.GetPixel(x, ligne); return c.R + c.G + c.B; } var tout = Enumerable.Range(0, b.Width).Select(L).ToArray(); int barre = tout.Skip(12).Take(b.Width - 24).OrderBy(v => v).ElementAt((b.Width - 24) / 2), best = 0, from = -1, at = -1; for (int x = 0; x <= b.Width; x++) { bool clair = x < b.Width && tout[x] > barre + 20; if (clair && at < 0) at = x; if (!clair && at >= 0) { if (x - at > best) { best = x - at; from = at; } at = -1; } } return new[] { from, from + best }; }
  public static void Planche(string path, int[] which, string[] say) { var s = new Bitmap(1920, 1080); using (var g = Graphics.FromImage(s)) { g.Clear(Color.Black); g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic; float k = Math.Min(3.2f, 1880f / Images[0].Width); int y = 10; for (int i = 0; i < which.Length; i++) { var b = Images[which[i]]; g.DrawImage(b, 20, y + 22, b.Width * k, b.Height * k); g.DrawString(say[i], new Font("Segoe UI", 12), Brushes.White, 20, y); y += (int)(b.Height * k) + 26; if (y > 1000) break; } } s.Save(path, ImageFormat.Png); }
}
'@
$mots = 'Lun', 'Mar', 'Mer', 'Jeu', 'Ven', 'Sam', 'Dim' | % { "Premier jour de la semaine : $_" }
function Le-Mot($i) { $q2 = New-Object Windows.Automation.AndCondition (New-Object Windows.Automation.PropertyCondition $A::NameProperty, $mots[$i]), (New-Object Windows.Automation.PropertyCondition $A::ControlTypeProperty, ([Windows.Automation.ControlType]::Button)); foreach ($w in $A::RootElement.FindAll($T::Children, $c1)) { $e = $w.FindFirst($T::Descendants, $q2); if ($e) { return $e } }; Shot 'echec-mot'; throw "Mot absent : $($mots[$i])" }
function Mot($i) { (Le-Mot $i).Current.BoundingRectangle }
function Choisi { @(0..6 | ? { (Le-Mot $_).Current.ItemStatus -eq 'activé' }) -join ',' }
function Milieu($i) { $m = Mot $i; @([int]($m.X + $m.Width / 2), [int]($m.Y + $m.Height / 2)) }
function Barre-Choix { $u = Mot 0; $v = Mot 6; @(([int]$u.X - 16), ([int]$u.Y - 14), ([int]($v.X + $v.Width - $u.X) + 32), ([int]$u.Height + 30)) }
# Posée sur ce mot ? Compte à quelques points près : la ligne regardée passe dans l'arrondi.
function Posee($i, $quoi) { $z = Barre-Choix; $m = Mot $i; [Bulle]::Filmer($z[0], $z[1], $z[2], $z[3], 400); [Bulle]::Fini(); $n = [Bulle]::Images.Count; $q = [Bulle]::Bords([Bulle]::Images[-1], 14 + 6); $l = $m.X - $z[0]; $r = $l + $m.Width; "  bulle de $($q[0]) à $($q[1]), mot de $l à $r, $n image(s)"; Check "$quoi : la bulle entoure le mot" ([Math]::Abs($q[0] - $l) -le 8 -and [Math]::Abs($q[1] - $r) -le 8); Check "$quoi : au repos, plus rien ne bouge" ($n -eq 1) }
# Le trajet, image par image
function Trajet($nom, $faire) {
  $z = Barre-Choix; [Bulle]::Filmer($z[0], $z[1], $z[2], $z[3], 1600); Start-Sleep -Milliseconds 150; & $faire; [Bulle]::Fini(); $b = @([Bulle]::Images | % { , [Bulle]::Bords($_, 14 + 6) }); $c = @($b | % { ($_[0] + $_[1]) / 2 }); $d = @($b | % { $_[1] - $_[0] })
  "$nom : $($b.Count) images, milieu $(@($c | % { [int]$_ }) -join ' ')"; "  largeur $($d -join ' ')"; $script:milieux = $c; $script:largeurs = $d
  $n = $b.Count; $which = @(0..7 | % { [int]($_ * ($n - 1) / 7) } | Select-Object -Unique); [Bulle]::Planche("$((Resolve-Path $Out).Path)\$nom.png", [int[]]$which, [string[]]@($which | % { "$([Bulle]::Temps[$_]) ms" }))
}
function Entre($u, $v) { $m = [Math]::Min($u, $v) + 6; $n = [Math]::Max($u, $v) - 6; @($script:milieux | ? { $_ -gt $m -and $_ -lt $n }).Count }
function Clic-Mot($i) { $c = Milieu $i; [U]::SetCursorPos($c[0], $c[1]) | Out-Null; [U]::mouse_event(2, 0, 0, 0, [IntPtr]::Zero); Start-Sleep -Milliseconds 30; [U]::mouse_event(4, 0, 0, 0, [IntPtr]::Zero) }
function Tirer($u, $v, $pas = 15) { $c = Milieu $u; $e = Milieu $v; [U]::SetCursorPos($c[0], $c[1]) | Out-Null; Start-Sleep -Milliseconds 60; [U]::mouse_event(2, 0, 0, 0, [IntPtr]::Zero); Start-Sleep -Milliseconds 60; 1..$pas | % { [U]::SetCursorPos([int]($c[0] + ($e[0] - $c[0]) * $_ / $pas), $c[1] + 2) | Out-Null; Start-Sleep -Milliseconds 25 }; Start-Sleep -Milliseconds 120; [U]::mouse_event(4, 0, 0, 0, [IntPtr]::Zero) }
foreach ($sombre in $true, $false) {
  $s = if ($sombre) { 'sombre' } else { 'clair' }; if (-not $sombre) { Click-Tile 'settings'; Start-Sleep 1; Click-Tile 'cc-dark'; Start-Sleep 3; Outside }
  Ouvrir 'look'; (Le-Mot 0).SetFocus(); Start-Sleep 1; Clic-Mot 0; Start-Sleep 2; [U]::SetCursorPos(300, 1000) | Out-Null; Start-Sleep 1; Shot "SBA-posee-$s"; Check "$s : Lun choisi" ((Choisi) -eq '0'); Posee 0 $s
  $m0 = (Milieu 0)[0] - (Barre-Choix)[0]; $m1 = (Milieu 1)[0] - (Barre-Choix)[0]; $m6 = (Milieu 6)[0] - (Barre-Choix)[0]
  Trajet "SBB-voisin-$s" { Clic-Mot 1 }; Check "$s, clic voisin : Mar choisi" ((Choisi) -eq '1'); Check 'elle passe par le chemin' ((Entre $m0 $m1) -ge 1); Posee 1 'voisin'; Clic-Mot 0; Start-Sleep 1
  Trajet "SBC-bout-$s" { Clic-Mot 6 }; Check "$s, d'un bout à l'autre : Dim choisi" ((Choisi) -eq '6'); Check 'elle passe par le chemin' ((Entre $m0 $m6) -ge 3); Check 'elle s''étire en route' (($largeurs | Measure-Object -Maximum).Maximum -gt $largeurs[-1] + 10); Posee 6 'bout'
  Trajet "SBD-deux-clics-$s" { Clic-Mot 0; Start-Sleep -Milliseconds 90; Clic-Mot 5 }; Check "$s, deux clics rapides : Sam choisi" ((Choisi) -eq '5'); Posee 5 'deux clics'
  Trajet "SBE-glisser-$s" { Tirer 5 1 }; Check "$s, glissée : Mar choisi" ((Choisi) -eq '1'); Check 'elle suit la souris' ((Entre $m1 $m6) -ge 4); Posee 1 'glisser'
}
$c = Milieu 1; [U]::SetCursorPos($c[0], $c[1]) | Out-Null; [U]::mouse_event(2, 0, 0, 0, [IntPtr]::Zero); Start-Sleep -Milliseconds 700; Shot 'SBF-soulevee'; [U]::SetCursorPos($c[0] + 5, $c[1]) | Out-Null; Start-Sleep -Milliseconds 100; [U]::mouse_event(4, 0, 0, 0, [IntPtr]::Zero); Start-Sleep 1; Check 'moins de 7 px : ce n''est pas un glisser' ((Choisi) -eq '1'); Posee 1 'relâchée'
# Trop loin à droite : elle reste dans la barre, et choisit le dernier
$c = Milieu 1; $e = Milieu 6; [U]::mouse_event(2, 0, 0, 0, [IntPtr]::Zero); 1..12 | % { [U]::SetCursorPos([int]($c[0] + ($e[0] + 250 - $c[0]) * $_ / 12), $c[1]) | Out-Null; Start-Sleep -Milliseconds 25 }; Start-Sleep -Milliseconds 700; $z = Barre-Choix; [Bulle]::Filmer($z[0], $z[1], $z[2], $z[3], 200); [Bulle]::Fini(); $q = [Bulle]::Bords([Bulle]::Images[-1], 20); "Tirée hors de la barre : de $($q[0]) à $($q[1]) sur $($z[2])"; Check 'elle ne sort pas de la barre' ($q[1] -gt $z[2] - 40 -and $q[1] -lt $z[2] - 4); [U]::mouse_event(4, 0, 0, 0, [IntPtr]::Zero); Start-Sleep 1; Check 'lâchée dehors : le dernier' ((Choisi) -eq '6'); Posee 6 'dehors'
# Au clavier
(Le-Mot 4).SetFocus(); Start-Sleep -Milliseconds 300; Keys 0x20; Check 'au clavier : Ven choisi' ((Choisi) -eq '4'); Shot 'SBH-clavier'; Posee 4 'clavier'
# Sans les animations de Windows : elle change de place d'un coup
[void][U]::SystemParametersInfo(0x1043, 0, [IntPtr]::Zero, 3); Start-Sleep 1; Trajet 'SBI-sans-animation' { Clic-Mot 0 }; Check 'sans animation : aucune image entre les deux' ((Entre $m0 ((Milieu 4)[0] - (Barre-Choix)[0])) -eq 0); Check 'et le choix est fait' ((Choisi) -eq '0'); Posee 0 'sans animation'; [void][U]::SystemParametersInfo(0x1043, 0, [IntPtr]1, 3); Start-Sleep 1
Click-Row 'Style du verre : Liquid Glass'; Start-Sleep 3; [U]::SetCursorPos(300, 1000) | Out-Null; Start-Sleep 1; Shot 'SBJ-liquid'; Click-Row 'Style du verre : Classique'; Start-Sleep 2; Fermer
# Au doigt : l'écran tactile est là avant le dock, comme sur un vrai PC. Il ne l'apprend qu'à son départ.
if ([Bulle]::Brancher()) {
  Stop-Process $p; Start-Sleep 1; $p = Start-Process $Exe -PassThru; Start-Sleep 8; $c1 = New-Object Windows.Automation.PropertyCondition $A::ProcessIdProperty, $p.Id; Ouvrir 'look'; (Le-Mot 0).SetFocus(); Start-Sleep 1; $c = Milieu 0; $e = Milieu 4; [U]::SetCursorPos(300, 1000) | Out-Null
  $script:d = ''; Trajet 'SBG-doigt' { $script:d = [Bulle]::Glisser($c[0], $e[0], $c[1]) }; "Doigt : $d"; Start-Sleep 1; Check 'au doigt : Ven choisi' ((Choisi) -eq '4'); Check 'elle suit le doigt' ((Entre $m0 ((Milieu 4)[0] - (Barre-Choix)[0])) -ge 4); Posee 4 'doigt'; Fermer
} else { 'Pas de tactile sur cette machine' }
}

if ($Partie -eq 26) {
# Les reflets du Liquid Glass : calculés par la carte graphique (ici, par le processeur), à partir de ce qui est vraiment derrière.
$bmp = New-Object Drawing.Bitmap 1920, 1080; $g = [Drawing.Graphics]::FromImage($bmp); $g.SmoothingMode = 'AntiAlias'; $g.Clear([Drawing.Color]::FromArgb(3, 28, 38))
0..15 | % { $i = $_; $r = New-Object Drawing.Drawing2D.GraphicsPath; $x = -500 + $i * 190; $r.AddBezier($x, 1080, $x + 40, 700, $x + 420, 420, $x + 380, 0); $r.AddLine($x + 380, 0, $x + 490, 0); $r.AddBezier($x + 490, 0, $x + 560, 420, $x + 150, 760, $x + 110, 1080); $r.CloseFigure(); $u = if ($i % 4 -eq 3) { [Drawing.Color]::FromArgb(255, 170, 90) } elseif ($i % 2) { [Drawing.Color]::FromArgb(40, 130, 160) } else { [Drawing.Color]::FromArgb(205, 238, 250) }; $l = New-Object Drawing.Drawing2D.LinearGradientBrush (New-Object Drawing.Point 0, 0), (New-Object Drawing.Point 0, 1080), $u, ([Drawing.Color]::FromArgb(8, 60, 80)); $g.FillPath($l, $r) }
$g.Dispose(); $wp = "$env:TEMP\plumes.bmp"; $bmp.Save($wp, [Drawing.Imaging.ImageFormat]::Bmp); $bmp.Dispose(); [U]::SystemParametersInfo(20, 0, $wp, 3) | Out-Null; Start-Sleep 2; Outside
function Journal { if (Test-Path "$env:APPDATA\Docks\docks.log") { Get-Content "$env:APPDATA\Docks\docks.log" -Encoding UTF8 | ? { $_ -match 'Reflets|Liquid' -and $_ -notmatch 'Liquid Glass : complet' } } }
Ouvrir 'look'; Click-Row 'Style du verre : Liquid Glass'; Start-Sleep 5; Shot 'SCA-reglages'; Fermer; [U]::SetCursorPos(300, 500) | Out-Null; Start-Sleep 8; Journal; Shot 'SCB-docks'
Check 'les reflets marchent' (-not (Journal))
$z = (Tile 'settings').Current.BoundingRectangle; [U]::SetCursorPos([int]$z.X - 60, [int]$z.Y) | Out-Null; Start-Sleep 2; Shot 'SCC-souris-pres'; [U]::SetCursorPos(300, 500) | Out-Null
function Film($nom, $x, $y, $l, $h, $faire) { $im = @(); & $faire; $t0 = Get-Date; while (((Get-Date) - $t0).TotalMilliseconds -lt 700) { $u = New-Object Drawing.Bitmap $l, $h; $g = [Drawing.Graphics]::FromImage($u); $g.CopyFromScreen($x, $y, 0, 0, $u.Size); $g.Dispose(); $im += , @([int]((Get-Date) - $t0).TotalMilliseconds, $u) }; $q = New-Object Drawing.Bitmap 1920, 1080; $g = [Drawing.Graphics]::FromImage($q); $n = [Math]::Min(8, $im.Count); 0..($n - 1) | % { $v = $im[[int]($_ * ($im.Count - 1) / [Math]::Max(1, $n - 1))]; $g.DrawImage($v[1], ($_ % 4) * 480, [Math]::Floor($_ / 4) * 540, 470, [int](470 * $h / $l)); $g.DrawString("$($v[0]) ms", (New-Object Drawing.Font 'Segoe UI', 14), [Drawing.Brushes]::Red, ($_ % 4) * 480 + 4, [Math]::Floor($_ / 4) * 540 + 4) }; $g.Dispose(); $q.Save("$((Resolve-Path $Out).Path)\$nom.png"); "$nom : $($im.Count) images" }
Click-Tile 'settings'; Start-Sleep 3; Shot 'SCD-panneau'; Click-Tile 'cc-edit'; Start-Sleep 2; Shot 'SCDA-modifier'; Outside; Start-Sleep 1; $z = (Tile 'settings').Current.BoundingRectangle; [U]::SetCursorPos([int]($z.X + $z.Width / 2), [int]($z.Y + $z.Height / 2)) | Out-Null; Start-Sleep 1; Shot 'SCDC-nom'; Film 'SCDB-ouverture' 1380 200 480 520 { [U]::mouse_event(2, 0, 0, 0, [IntPtr]::Zero); [U]::mouse_event(4, 0, 0, 0, [IntPtr]::Zero) }; Start-Sleep 1; Click-Tile 'cc-dark'; Start-Sleep 4; Shot 'SCE-panneau-autre'; Outside; Start-Sleep 1; Shot 'SCF-docks-autre'; Start-Sleep 1; Click-Tile 'settings'; Start-Sleep 1; Click-Tile 'cc-dark'; Start-Sleep 3; Outside
Keys 0x5B; Start-Sleep 4; Shot 'SCH-demarrer'; Keys 0x1B; Start-Sleep 1; Keys 0x12 0x20; Start-Sleep 2; Shot 'SCI-recherche'; Keys 0x1B; Start-Sleep 2
[U]::SetCursorPos(300, 500) | Out-Null; Start-Sleep 5; Pese 'verre au repos' 10; Journal
}

if ($Partie -eq 28) {
# Le Liquid Glass tel que l'utilisateur le règle : peu opaque, peu flou, icônes transparentes, dock du bas. Le verre ne doit montrer que ce qui est derrière, jamais le dock lui-même.
function Relance($plus) { Stop-Process $p; Start-Sleep 1; $f = "$env:APPDATA\Docks\settings.json"; $j = Get-Content $f -Raw -Encoding UTF8 | ConvertFrom-Json; foreach ($k in $plus.Keys) { $j | Add-Member $k $plus[$k] -Force }; [IO.File]::WriteAllText($f, ($j | ConvertTo-Json -Depth 20)); $script:p = Start-Process $Exe -PassThru; Start-Sleep 10; $script:c1 = New-Object Windows.Automation.PropertyCondition $A::ProcessIdProperty, $script:p.Id }
function Loupe($nom, $x, $y, $l, $h, $z) { $u = New-Object Drawing.Bitmap $l, $h; $g = [Drawing.Graphics]::FromImage($u); $g.CopyFromScreen($x, $y, 0, 0, $u.Size); $g.Dispose(); $q = New-Object Drawing.Bitmap ($l * $z), ($h * $z); $g = [Drawing.Graphics]::FromImage($q); $g.InterpolationMode = 'NearestNeighbor'; $g.PixelOffsetMode = 'Half'; $g.DrawImage($u, 0, 0, $l * $z, $h * $z); $g.Dispose(); $q.Save("$((Resolve-Path $Out).Path)\$nom.png"); $u }
function Fond($c, $x = 0) { Set-Content "$env:TEMP\fond.ps1" ('Add-Type -AssemblyName System.Windows.Forms, System.Drawing; $f = New-Object Windows.Forms.Form -Property @{ Text = "Fond"; FormBorderStyle = "None"; StartPosition = "Manual"; Location = "' + $x + ',1"; Size = "' + (1920 - $x) + ',1078"; BackColor = "' + $c + '" }; if ("' + $c + '" -eq "White") { } else { $f.Add_Paint({ param($s, $e) for ($y = 0; $y -lt 1078; $y += 22) { $e.Graphics.DrawString(("static void Main(string[] args) { var liste = new List<int>(); foreach (var x in liste) Console.WriteLine(x); } " * 3), (New-Object Drawing.Font "Consolas", 10), [Drawing.Brushes]::IndianRed, 4, $y) } }) }; $f.Add_Shown({ $f.Activate() }); [Windows.Forms.Application]::Run($f)') -Encoding UTF8; $script:fond = Start-Process powershell -ArgumentList '-NoProfile', '-WindowStyle', 'Hidden', '-ExecutionPolicy', 'Bypass', '-File', "$env:TEMP\fond.ps1" -PassThru; Start-Sleep 6; [U]::SetCursorPos(300, 500) | Out-Null; Start-Sleep 2 }
function Rendre { Stop-Process $script:fond; Start-Sleep 2 }
# Le point le plus sombre et le plus clair d'une case : de quoi elle est écrite
function Ton($id) { $r = (Tile $id).Current.BoundingRectangle; $u = New-Object Drawing.Bitmap ([int]$r.Width - 12), ([int]$r.Height - 12); $g = [Drawing.Graphics]::FromImage($u); $g.CopyFromScreen([int]$r.X + 6, [int]$r.Y + 6, 0, 0, $u.Size); $g.Dispose(); $lo = 255; $hi = 0; foreach ($y in 0..($u.Height - 1)) { foreach ($x in 0..($u.Width - 1)) { $v = $u.GetPixel($x, $y).G; $lo = [Math]::Min($lo, $v); $hi = [Math]::Max($hi, $v) } }; $u.Dispose(); @($lo, $hi) }
function Vues($nom) { Shot "V$nom"; $m = (Tile 'main-start').Current.BoundingRectangle; $script:bas = Loupe "V$nom-bas" ([int]$m.X - 20) 1000 420 80 4; $o = (Tile 'main-time').Current.BoundingRectangle; $null = Loupe "V$nom-heure" ([int]$o.X - 130) 1000 ([Math]::Min(340, 1920 - [int]$o.X + 130)) 80 4; $s = (Tile 'settings').Current.BoundingRectangle; $null = Loupe "V$nom-droite" 1840 ([int]$s.Y - 330) 80 400 3 }
Relance @{ MainDocks = $true; Liquid = $true; Tint = 'verre' }; Outside
# La couleur moyenne du verre du dock du bas entre les cases, et ce qui y est vif alors que rien ne l'est derrière
function Vif($b) { $n = 0; foreach ($y in 0..($b.Height - 1)) { foreach ($x in 0..($b.Width - 1)) { $u = $b.GetPixel($x, $y); if ([Math]::Max($u.R, [Math]::Max($u.G, $u.B)) - [Math]::Min($u.R, [Math]::Min($u.G, $u.B)) -gt 45) { $n++ } } }; $n }
function Bord-Bas { $m = (Tile 'main-start').Current.BoundingRectangle; $u = New-Object Drawing.Bitmap ([int]$m.Width + 16), 8; $g = [Drawing.Graphics]::FromImage($u); $g.CopyFromScreen([int]$m.X - 8, [int]$m.Y - 7, 0, 0, $u.Size); $g.Dispose(); $u }
Vues 'fond'; Fond 'White'; Vues 'blanc'; $n = Vif (Bord-Bas); "Pixels vifs au bord du dock du bas, sur du blanc : $n"; Check 'le dock du bas ne se voit pas dans son propre verre' ($n -lt 6)
$o = (Tile 'main-time').Current.BoundingRectangle; $u = New-Object Drawing.Bitmap 1, 1; $g = [Drawing.Graphics]::FromImage($u); $g.CopyFromScreen([int]$o.X - 4, [int]($o.Y + $o.Height / 2), 0, 0, $u.Size); $g.Dispose(); $gris = $u.GetPixel(0, 0).G; "Verre sur du blanc : $gris"; Check 'sur du blanc, le verre devient clair' ($gris -gt 190); $q = Ton 'main-time'; "Heure sur du blanc : $q"; Check 'et l''heure s''écrit en noir' ($q[0] -lt 90)
Click-Tile 'settings'; Start-Sleep 3; Shot 'Vpanneau-blanc'; Outside; Start-Sleep 1; Rendre; Fond '#1E1E1E'; Vues 'code'; $q = Ton 'main-time'; "Heure sur du code : $q"; Check 'sur du code, le verre est sombre et l''heure blanche' ($q[0] -lt 70 -and $q[1] -gt 215); Click-Tile 'settings'; Start-Sleep 3; Shot 'Vpanneau-code'; Outside; Rendre
Fond 'White' 1500; Vues 'moitie'; $q = Ton 'main-time'; $w = Ton 'main-find'; "À moitié sur du blanc : l'heure $q, la loupe $w"; Check 'le coin de l''heure est clair pendant que le milieu reste sombre' ($q[0] -lt 90 -and $w[1] -gt 215); Rendre
Fond 'White'; Ouvrir 'look'; Start-Sleep 2; Shot 'Vreglages-blanc'; Fermer; Rendre; Ouvrir 'look'; Start-Sleep 2; Shot 'Vreglages'; Fermer
Click-Tile 'settings'; Start-Sleep 2; Click-Tile 'cc-dark'; Start-Sleep 4; Outside; Start-Sleep 1; Fond 'White'; Vues 'clair-blanc'; Click-Tile 'settings'; Start-Sleep 3; Shot 'Vpanneau-clair-blanc'; Outside; Rendre; Fond '#1E1E1E'; Vues 'clair-code'; $q = Ton 'main-time'; "Mode clair, heure sur du code : $q"; Check 'en mode clair aussi, le verre est sombre sur du code' ($q[1] -gt 215); Ouvrir 'look'; Start-Sleep 2; Shot 'Vreglages-clair'; Fermer; Rendre
# L'écran change d'échelle, ou Windows change lui-même la taille de la fenêtre en la passant d'un écran à l'autre : les docks se remettent en place.
Add-Type 'using System; using System.Runtime.InteropServices; public static class Echelle {
  [StructLayout(LayoutKind.Sequential)] public struct R { public int L, T, Rr, B; }
  [DllImport("user32")] public static extern bool GetWindowRect(IntPtr h, out R r); [DllImport("user32")] public static extern bool SetWindowPos(IntPtr h, IntPtr a, int x, int y, int w, int t, uint f); [DllImport("user32")] public static extern int GetDpiForWindow(IntPtr h);
  [DllImport("user32")] static extern int GetDisplayConfigBufferSizes(int f, out int p, out int m); [DllImport("user32")] static extern int QueryDisplayConfig(int f, ref int p, byte[] ps, ref int m, byte[] ms, IntPtr z); [DllImport("user32")] static extern int DisplayConfigGetDeviceInfo(byte[] d); [DllImport("user32")] static extern int DisplayConfigSetDeviceInfo(byte[] d);
  static byte[] Tete(int type, int size) { int p, m; GetDisplayConfigBufferSizes(2, out p, out m); var ps = new byte[72 * p]; var ms = new byte[64 * m]; QueryDisplayConfig(2, ref p, ps, ref m, ms, IntPtr.Zero); var d = new byte[size]; BitConverter.GetBytes(type).CopyTo(d, 0); BitConverter.GetBytes(size).CopyTo(d, 4); Array.Copy(ps, 0, d, 8, 12); return d; }
  // Pas de l echelle par rapport a celle que Windows conseille : 0 = conseillee, 1 = la suivante
  public static string Lire() { var d = Tete(-3, 32); int r = DisplayConfigGetDeviceInfo(d); return r + " : " + BitConverter.ToInt32(d, 20) + " " + BitConverter.ToInt32(d, 24) + " " + BitConverter.ToInt32(d, 28); }
  public static int Mettre(int pas) { var d = Tete(-4, 24); BitConverter.GetBytes(pas).CopyTo(d, 20); return DisplayConfigSetDeviceInfo(d); } }'
function Fen($id) { $n = Tile $id; while (-not $n.Current.NativeWindowHandle) { $n = [Windows.Automation.TreeWalker]::ControlViewWalker.GetParent($n) }; [IntPtr]$n.Current.NativeWindowHandle }
function Etat { $h = Fen 'main-time'; $r = New-Object Echelle+R; [void][Echelle]::GetWindowRect($h, [ref]$r); $o = (Tile 'main-time').Current.BoundingRectangle; $m = (Tile 'main-start').Current.BoundingRectangle; $l = (Tile 'main-find').Current.BoundingRectangle; "fenêtre $($r.L) $($r.T) $($r.Rr) $($r.B) à $([Echelle]::GetDpiForWindow($h)) ; heure jusqu'à $([int]$o.Right), bas $([int]$o.Bottom) ; milieu $([int](($m.X + $l.Right) / 2))"; $script:droit = $r.Rr -eq 1920 -and $r.B -eq 1080 -and $o.Right -gt 1890 -and $o.Right -lt 1920 -and [Math]::Abs(($m.X + $l.Right) / 2 - 960) -lt 4 }
function En-Place($quoi) { $t0 = Get-Date; do { Start-Sleep -Milliseconds 300; $e = Etat } while (-not $script:droit -and ((Get-Date) - $t0).TotalSeconds -lt 8); "$quoi : $e"; Check "$quoi : le dock du bas est à sa place" $script:droit }
En-Place 'départ'; "Échelle : $([Echelle]::Lire())"
foreach ($pas in 1, 0, 2, 0) { "Échelle $pas : $([Echelle]::Mettre($pas))"; Start-Sleep 6; Shot "Vechelle-$pas"; if (-not $pas) { En-Place 'échelle remise' } else { Etat } }
$h = Fen 'main-time'; [void][Echelle]::SetWindowPos($h, [IntPtr]::Zero, 0, 930, 1536, 120, 0x14); Start-Sleep -Milliseconds 100; Etat; En-Place 'fenêtre rétrécie par Windows'; Shot 'Vretrecie'
$h = Fen 'settings'; $r = New-Object Echelle+R; [void][Echelle]::GetWindowRect($h, [ref]$r); [void][Echelle]::SetWindowPos($h, [IntPtr]::Zero, $r.L, $r.T, [int](($r.Rr - $r.L) * .8), [int](($r.B - $r.T) * .8), 0x14); Start-Sleep 4; $q = New-Object Echelle+R; [void][Echelle]::GetWindowRect($h, [ref]$q); "Dock de droite : $($r.L) $($r.T) $($r.Rr) $($r.B) -> $($q.L) $($q.T) $($q.Rr) $($q.B)"; Check 'le dock de droite aussi se remet en place' ("$($r.L) $($r.T) $($r.Rr) $($r.B)" -eq "$($q.L) $($q.T) $($q.Rr) $($q.B)"); Shot 'Vretrecie-droite'
}

if ($Partie -eq 29) {
# Les applis en arrière-plan : une icône glissée puis lâchée n'importe où reste dessinée à sa place, et répond aux clics
Add-Type 'using System; using System.Runtime.InteropServices; public static class Bw { [DllImport("user32")] public static extern IntPtr FindWindow(string c, string n); [DllImport("user32")] public static extern bool IsWindowVisible(IntPtr h); }'
Stop-Process $p; Start-Sleep 1; $f = "$env:APPDATA\Docks\settings.json"; $j = Get-Content $f -Raw -Encoding UTF8 | ConvertFrom-Json; $j | Add-Member MainDocks $true -Force; [IO.File]::WriteAllText($f, ($j | ConvertTo-Json -Depth 20))
Set-Content "$env:TEMP\ico.ps1" -Encoding UTF8 -Value 'Add-Type -AssemblyName System.Windows.Forms, System.Drawing; $all = @()
foreach ($c in "Crimson", "SeaGreen", "Gold", "RoyalBlue", "Orange", "Purple", "Teal") { $b = New-Object Drawing.Bitmap 32, 32; $g = [Drawing.Graphics]::FromImage($b); $g.Clear([Drawing.Color]::$c); $g.Dispose(); $i = New-Object Windows.Forms.NotifyIcon; $i.Icon = [Drawing.Icon]::FromHandle($b.GetHicon()); $i.Text = "Essai $c"; $i.Add_MouseClick({ Set-Content "$env:TEMP\clic-ico" $this.Text }); $i.Visible = $true; $all += $i }
[Windows.Forms.Application]::Run()'
Remove-Item "$env:TEMP\clic-ico" -ErrorAction SilentlyContinue; $ico = Start-Process powershell -PassThru -WindowStyle Hidden -ArgumentList '-NoProfile', '-ExecutionPolicy', 'Bypass', '-File', "$env:TEMP\ico.ps1"; Start-Sleep 6
$p = Start-Process $Exe -PassThru; Start-Sleep 12; $c1 = New-Object Windows.Automation.PropertyCondition $A::ProcessIdProperty, $p.Id; Outside
function Bulle { $o = [Bw]::FindWindow('TopLevelWindowForOverflowXamlIsland', [NullString]::Value); if ([Bw]::IsWindowVisible($o)) { $o } }
# Les places : le coin en haut à gauche du cadre que Windows annonce, et la taille du plus petit
function Places { if (-not (Bulle)) { return }; $l = @($A::FromHandle((Bulle)).FindAll($T::Descendants, (New-Object Windows.Automation.PropertyCondition $A::AutomationIdProperty, 'NotifyItemIcon'))) | % { $r = $_.Current.BoundingRectangle; [pscustomobject]@{ Nom = $_.Current.Name; X = $r.X; Y = $r.Y; L = $r.Width; H = $r.Height } }; $m = ($l | Measure-Object L -Minimum).Minimum; foreach ($i in $l) { $i | Add-Member Large ($i.L -gt $m + 4); $i.X = [int]($i.X + $m / 2); $i.Y = [int]($i.Y + $m / 2) }; $l }
function Ouvrir { [U]::SetCursorPos(300, 500) | Out-Null; Start-Sleep 1; if (-not (Bulle)) { $c = Center (Tile 'main-more'); Click-At $c[0] $c[1]; Start-Sleep 3 } }
function Aller($x, $y) { [U]::mouse_event(0x8001, [int](($x + .5) * 65536 / 1920), [int](($y + .5) * 65536 / 1080), 0, [IntPtr]::Zero) }
function Glisser($i, $vx, $vy) { Aller $i.X $i.Y; Start-Sleep -Milliseconds 900; [U]::mouse_event(2, 0, 0, 0, [IntPtr]::Zero); Start-Sleep -Milliseconds 500; foreach ($k in 1..30) { Aller ($i.X + ($vx - $i.X) * $k / 30) ($i.Y + ($vy - $i.Y) * $k / 30); Start-Sleep -Milliseconds 40 }; Start-Sleep -Milliseconds 700; [U]::mouse_event(4, 0, 0, 0, [IntPtr]::Zero); Start-Sleep 2 }
# Chaque icône d'essai est d'une seule couleur : on la cherche au milieu de sa place, et nulle part ailleurs
function Bien-Rangees($nom) {
  Aller 300 500; Start-Sleep 1; Shot $nom; $l = @(Places); $e = @($l | ? { $_.Nom -like 'Essai *' }); $faux = @(); $u = New-Object Drawing.Bitmap 1920, 1080; $g = [Drawing.Graphics]::FromImage($u); $g.CopyFromScreen(0, 0, 0, 0, $u.Size); $g.Dispose()
  foreach ($i in $e) { $v = [Drawing.Color]::FromName($i.Nom.Substring(6)); foreach ($q in (0, 0), (-8, -8), (8, 8)) { $o = $u.GetPixel($i.X + $q[0], $i.Y + $q[1]); if ([Math]::Abs($o.R - $v.R) + [Math]::Abs($o.G - $v.G) + [Math]::Abs($o.B - $v.B) -gt 40) { $faux += "$($i.Nom) à $($i.X + $q[0]),$($i.Y + $q[1]) : $o" } } }
  $u.Dispose(); "$nom : $(($l | % { "$($_.Nom) $($_.X),$($_.Y)$(if ($_.Large) { ' (cadre trop grand)' })" }) -join ' | ')"; $faux; Check "$nom : chaque icône à sa place" ($e.Count -eq 7 -and -not $faux)
}
Ouvrir; Bien-Rangees 'G0-ouverte'
$e = @(Places | ? { $_.Nom -like 'Essai *' }); Glisser $e[0] ($e[3].X - 14) ($e[3].Y + 11); Ouvrir; Bien-Rangees 'G1-deplacee'; Check 'elle a bien changé de place' (@(Places | ? { $_.Nom -like 'Essai *' })[0].Nom -ne $e[0].Nom)
$e = @(Places | ? { $_.Nom -like 'Essai *' }); Glisser $e[1] ($e[1].X - 14) ($e[1].Y + 11); Ouvrir; Bien-Rangees 'G2-sur-place'
Glisser $e[2] 900 500; Ouvrir; Bien-Rangees 'G3-dehors'; Outside; Start-Sleep 2; Ouvrir; Bien-Rangees 'G4-rouverte'; Check 'le cas de Windows est bien là' (@(Places | ? { $_.Large }).Count -gt 0)
foreach ($n in 1, 2) { Ouvrir; Remove-Item "$env:TEMP\clic-ico" -ErrorAction SilentlyContinue; $i = @(Places | ? { $_.Nom -eq $e[$n].Nom })[0]; Aller $i.X $i.Y; Start-Sleep 1; Shot "G5-survol-$n"; Click-At $i.X $i.Y; Start-Sleep 1; $r = "$(Get-Content "$env:TEMP\clic-ico" -ErrorAction SilentlyContinue)"; "Clic sur $($e[$n].Nom) : « $r »"; Check 'elle répond au clic' ($r -eq $e[$n].Nom) }
Outside; Start-Sleep 1; Stop-Process $ico

# Éteindre les écrans d'un seul bouton : Windows dit lui-même s'ils sont allumés
Add-Type 'using System; using System.Runtime.InteropServices; public static class Ecran { public static volatile int Etat = -1; public static string Suite = ""; static readonly DateTime t0 = DateTime.Now; delegate uint Cb(IntPtr c, uint t, IntPtr s); [StructLayout(LayoutKind.Sequential)] struct P { public Cb f; public IntPtr c; } static P p; [DllImport("powrprof")] static extern uint PowerSettingRegisterNotification(ref Guid g, uint f, ref P p, out IntPtr h); public static uint Suivre() { p.f = (c, t, s) => { if (t == 0x8013) { Etat = Marshal.ReadInt32(s, 20); Suite += Etat + " (" + (int)(DateTime.Now - t0).TotalMilliseconds + ") "; } return 0; }; var g = new Guid("6fe69556-704a-47a0-8f24-c28d936fda47"); IntPtr h; return PowerSettingRegisterNotification(ref g, 2, ref p, out h); } }'
"Suivi de l'écran : $([Ecran]::Suivre())"; Start-Sleep 1; "État : $([Ecran]::Etat)"
function Attendre-Ecran($quoi, $veut) { $t0 = Get-Date; while ([Ecran]::Etat -ne $veut -and ((Get-Date) - $t0).TotalSeconds -lt 12) { Start-Sleep -Milliseconds 100 }; "  ($([int]((Get-Date) - $t0).TotalMilliseconds) ms ; $([Ecran]::Suite))"; Check $quoi ([Ecran]::Etat -eq $veut) }
foreach ($tenu in $false, $true) {
  Click-Tile 'settings'; Start-Sleep 2; if ($tenu) { Click-Tile 'cc-awake'; Start-Sleep 1; Check 'gardé allumé' ((State 'cc-awake') -eq 'activé') }; $c = Center (Tile 'cc-off'); Aller $c[0] ($c[1] + 1); Start-Sleep 1; Shot "G6-bouton-$tenu"; [U]::mouse_event(2, 0, 0, 0, [IntPtr]::Zero); [U]::mouse_event(4, 0, 0, 0, [IntPtr]::Zero)
  foreach ($k in 1..12) { Start-Sleep -Milliseconds 150; Aller ($c[0] - 3 * $k) $c[1] }; Check 'la main encore sur la souris : ils restent allumés' ([Ecran]::Etat -ne 0); Attendre-Ecran 'puis ils s''éteignent' 0; Start-Sleep 3; Check 'et le restent' ([Ecran]::Etat -eq 0); Aller 300 500; Aller 320 510; Attendre-Ecran 'la souris les rallume' 1; Start-Sleep 1; Check 'le panneau est parti' (-not (Tile 'cc-off'))
}
Click-Tile 'settings'; Start-Sleep 2; Click-Tile 'cc-awake'; Outside
# Une disposition d'avant : le nouveau bouton s'y ajoute, une seule fois
foreach ($suite in 'il arrive', 'enlevé, il ne revient pas') {
  Stop-Process $p; Start-Sleep 1; $j = Get-Content $f -Raw -Encoding UTF8 | ConvertFrom-Json; $j.Panel = @($j.Panel | ? { $_.Id -ne 'off' }); if ($suite -eq 'il arrive') { $j.Panel += [pscustomobject]@{ Id = 'lock'; X = 3; Y = 4; W = 1; H = 1 }; $j.PanelNews = 1 }; [IO.File]::WriteAllText($f, ($j | ConvertTo-Json -Depth 20))
  $p = Start-Process $Exe -PassThru; Start-Sleep 8; $c1 = New-Object Windows.Automation.PropertyCondition $A::ProcessIdProperty, $p.Id; Click-Tile 'settings'; Start-Sleep 3; Shot "G7-$($suite.Substring(0, 2))"; Check "disposition d'avant : $suite" ([bool](Tile 'cc-off') -eq ($suite -eq 'il arrive')); Check 'le reste n''a pas bougé' ((Tile 'cc-lock') -and (Tile 'cc-mixer')); Outside
}
}

if ($Partie -eq 27) {
# Le partage avec le téléphone et l'île. Le téléphone, ici, c'est curl.
function Attendre($quoi, $test, $s = 15) { $t0 = Get-Date; while (-not (& $test) -and ((Get-Date) - $t0).TotalSeconds -lt $s) { Start-Sleep -Milliseconds 200 }; "  ($([int]((Get-Date) - $t0).TotalMilliseconds) ms)"; Check $quoi ([bool](& $test)) }
function Conf { Get-Content "$env:APPDATA\Docks\settings.json" -Raw -Encoding UTF8 | ConvertFrom-Json }
function Ile { $w = @(Win 'island')[0]; if ($w) { $w.Current.ItemStatus } }
function Sur-Ile { [U]::SetCursorPos(960, 26) | Out-Null; Start-Sleep 1 }
function Clic-Ile($id) { [U]::SetCursorPos(960, 40) | Out-Null; Start-Sleep 1; $e = Tile $id; if (-not $e) { Shot 'echec-ile'; throw "Pas de $id dans l'île ($(Ile))" }; $c = Center $e; Click-At $c[0] $c[1] }
$ici = "$env:USERPROFILE\AppData\Local\Temp\tel"; New-Item -ItemType Directory -Force $ici | Out-Null; $dl = "$env:USERPROFILE\Downloads"
Outside; Click-Tile 'settings'; Start-Sleep 2; Click-Tile 'cc-phone'; Start-Sleep 1; Shot 'T1-eteint'; Check 'éteint au départ' ((Tile 'phone-on') -and -not (Get-NetTCPConnection -State Listen -LocalPort 53900 -ErrorAction SilentlyContinue))
Click-Tile 'phone-on'; Attendre 'le code se montre' { [bool](Tile 'phone-off') } 60; Start-Sleep 1; [U]::SetCursorPos(300, 500) | Out-Null; Start-Sleep 1; Shot 'T2-code'
$regle = netsh advfirewall firewall show rule name="Docks : telephone" verbose | Out-String; $regle; Check 'le pare-feu ne laisse passer que ce programme, sur le réseau de la maison' ($regle -match 'LocalSubnet' -and $regle -match '53900-53909' -and $regle -match 'Docks\.exe')
$cle = (Conf).PhoneKey; $url = "http://127.0.0.1:53900/$cle"; Check 'un secret assez long' ($cle.Length -eq 20); Check 'allumé, et gardé' ((Conf).Phone)
Check 'sans le secret : rien' ((curl.exe -s -o NUL -w '%{http_code}' 'http://127.0.0.1:53900/') -eq '404'); $page = curl.exe -s "$url/" | Out-String; Check 'la page du téléphone' ($page -match 'Envoyer vers le PC' -and $page -match $env:COMPUTERNAME); Outside
# Une photo proposée
Add-Type -AssemblyName System.Drawing; $im = New-Object Drawing.Bitmap 320, 240; $g = [Drawing.Graphics]::FromImage($im); $g.FillRectangle((New-Object Drawing.Drawing2D.LinearGradientBrush (New-Object Drawing.Point 0, 0), (New-Object Drawing.Point 320, 240), ([Drawing.Color]::Coral), ([Drawing.Color]::RoyalBlue)), 0, 0, 320, 240); $g.FillEllipse([Drawing.Brushes]::Gold, 200, 30, 70, 70); $im.Save("$ici\photo.jpg", [Drawing.Imaging.ImageFormat]::Jpeg); $mini = [Convert]::ToBase64String([IO.File]::ReadAllBytes("$ici\photo.jpg"))
$gros = New-Object byte[] 6000000; (New-Object Random 3).NextBytes($gros); [IO.File]::WriteAllBytes("$ici\film.mov", $gros)
function Proposer($fichiers, $image) { $t = "iPhone`n$(@($fichiers).Count)`n" + (@($fichiers | % { "$($_[1])`t$($_[0])" }) -join "`n") + "`n$image"; [IO.File]::WriteAllText("$ici\offre.txt", $t, (New-Object Text.UTF8Encoding $false)); Remove-Item "$ici\reponse.txt" -ErrorAction SilentlyContinue; Start-Process curl.exe -WindowStyle Hidden -ArgumentList '-s', '-o', "$ici\reponse.txt", '-H', 'Expect:', '--data-binary', "@$ici\offre.txt", "$url/offer" }
function Reponse { "$(Get-Content "$ici\reponse.txt" -Raw -ErrorAction SilentlyContinue)" }
$taille = (Get-Item "$ici\photo.jpg").Length; [U]::SetCursorPos(300, 500) | Out-Null; Check 'pas d''île sans raison' (-not (Ile)); Proposer @(, @('Été à la plage.jpg', $taille)) $mini; Attendre 'l''île demande' { (Ile) -eq 'ask' }; Start-Sleep 1; Shot 'T3-demande'; Check 'rien n''est accepté tout seul' (-not (Reponse))
Clic-Ile 'island-yes'; Attendre 'le téléphone reçoit l''accord' { (Reponse) -like 'oui *' }; $id = (Reponse).Substring(4); curl.exe -s -T "$ici\photo.jpg" "$url/put/$id/0"; [U]::SetCursorPos(300, 500) | Out-Null
Attendre 'la photo est arrivée' { (Ile) -eq 'got' }; Start-Sleep 1; Shot 'T4-recue'; Check 'entière, dans Téléchargements' ((Get-FileHash "$dl\Été à la plage.jpg").Hash -eq (Get-FileHash "$ici\photo.jpg").Hash); Attendre 'puis l''île s''en va' { -not (Ile) }
# Deux fichiers, dont un lent : la progression
Proposer @(@('film.mov', 6000000), @('..\..\piege.jpg', $taille)) ''; Attendre 'deux fichiers' { (Ile) -eq 'ask' }; Start-Sleep 1; Shot 'T5-deux'; Clic-Ile 'island-yes'; Attendre 'accord' { (Reponse) -like 'oui *' }; $id = (Reponse).Substring(4); $c = Start-Process curl.exe -WindowStyle Hidden -PassThru -ArgumentList '-s', '--limit-rate', '1M', '-T', "$ici\film.mov", "$url/put/$id/0"; [U]::SetCursorPos(300, 500) | Out-Null; Start-Sleep 3; Check 'la progression' ((Ile) -eq 'take'); Shot 'T6-progression'; $c.WaitForExit(); curl.exe -s -T "$ici\photo.jpg" "$url/put/$id/1"; Attendre 'les deux sont là' { (Ile) -eq 'got' }; Start-Sleep 1; Shot 'T7-deux-recus'; Check 'un nom piégé reste dans Téléchargements' ((Test-Path "$dl\piege.jpg") -and (Test-Path "$dl\film.mov")); Attendre 'l''île s''en va encore' { -not (Ile) }
# Arrêté en route : pas de morceau qui traîne
Proposer @(, @('coupe.mov', 6000000)) ''; Attendre 'demande' { (Ile) -eq 'ask' }; Clic-Ile 'island-yes'; Attendre 'accord' { (Reponse) -like 'oui *' }; $id = (Reponse).Substring(4); $c = Start-Process curl.exe -WindowStyle Hidden -PassThru -ArgumentList '-s', '--limit-rate', '1M', '-T', "$ici\film.mov", "$url/put/$id/0"; Start-Sleep 2; Clic-Ile 'island-stop'; Attendre 'arrêté' { -not (Get-ChildItem $dl | ? { $_.Name -like 'coupe*' }) }; if (-not $c.WaitForExit(8000)) { Stop-Process -Id $c.Id }; [U]::SetCursorPos(300, 500) | Out-Null; Attendre 'l''île part' { -not (Ile) }
Proposer @(, @('non.jpg', $taille)) $mini; Attendre 'encore une demande' { (Ile) -eq 'ask' }; Clic-Ile 'island-no'; Attendre 'refusé' { (Reponse) -eq 'non' }; [U]::SetCursorPos(300, 500) | Out-Null; Attendre 'l''île part aussi' { -not (Ile) }; Check 'rien n''est écrit' (-not (Test-Path "$dl\non.jpg"))
# Du PC vers le téléphone : un fichier posé sur la page
Check 'rien à prendre' ((curl.exe -s "$url/list") -eq '[]')
Click-Tile 'settings'; Start-Sleep 2; Click-Tile 'cc-phone'; Start-Sleep 1; Click-Tile 'phone-give'; Start-Sleep 3; Shot 'T8A-choisir'; [Windows.Forms.SendKeys]::SendWait("$ici\photo.jpg"); Start-Sleep 1; Keys 0x0D; Attendre 'le fichier est dans la liste' { [bool](Tile 'phone-file') }; [U]::SetCursorPos(300, 500) | Out-Null; Start-Sleep 1; Shot 'T8-a-prendre'
$l = curl.exe -s "$url/list" | ConvertFrom-Json; Check 'le téléphone le voit' (@($l).Count -eq 1 -and $l[0].name -eq 'photo.jpg'); curl.exe -s -o "$ici\pris.jpg" "$url/file/$($l[0].id)"; Check 'et le prend entier' ((Get-FileHash "$ici\pris.jpg").Hash -eq (Get-FileHash "$ici\photo.jpg").Hash); curl.exe -s -o "$ici\image.png" "$url/pic/$($l[0].id)"; Check 'avec sa petite image' ((Get-Item "$ici\image.png").Length -gt 500); Start-Sleep 1; Shot 'T9-pris'
Click-Tile 'phone-new'; Start-Sleep 1; Check 'nouveau code : l''ancien ne marche plus' ((Conf).PhoneKey -ne $cle -and (curl.exe -s -o NUL -w '%{http_code}' "$url/") -eq '404'); $cle = (Conf).PhoneKey; $url = "http://127.0.0.1:53900/$cle"; Check 'le nouveau, oui' ((curl.exe -s -o NUL -w '%{http_code}' "$url/") -eq '200'); Outside
# Un appel : un faux Discord, noté comme se servant du micro
$dis = "$env:LOCALAPPDATA\Discord\app-1.0"; New-Item -ItemType Directory -Force $dis | Out-Null; Copy-Item "$env:WINDIR\System32\WindowsPowerShell\v1.0\powershell.exe" "$dis\Discord.exe"; $d = Start-Process "$dis\Discord.exe" -PassThru -ArgumentList '-NoProfile', '-Command', 'Add-Type -AssemblyName System.Windows.Forms; $f = New-Object Windows.Forms.Form; $f.Text = ''Discord''; $f.Add_Shown({ $f.Activate() }); $f.StartPosition = 0; $f.Left = 200; $f.Top = 300; $f.Width = 700; $f.Height = 450; [void]$f.ShowDialog()'; $t0 = Get-Date; do { Start-Sleep -Milliseconds 200; $d.Refresh() } until ($d.MainWindowTitle -eq 'Discord' -or ((Get-Date) - $t0).TotalSeconds -gt 20); "Faux Discord : $($d.MainWindowHandle) $($d.MainWindowTitle)"; Start-Sleep 1; Click-At 1200 600; Start-Sleep 1
$k = "HKCU:\Software\Microsoft\Windows\CurrentVersion\CapabilityAccessManager\ConsentStore\microphone\NonPackaged\$("$dis\Discord.exe" -replace '\\', '#')"; New-Item -Force $k | Out-Null; New-ItemProperty $k LastUsedTimeStart -PropertyType QWord -Value ([DateTime]::UtcNow.AddSeconds(-754).ToFileTimeUtc()) -Force | Out-Null; New-ItemProperty $k LastUsedTimeStop -PropertyType QWord -Value 0 -Force | Out-Null
Attendre 'l''appel se montre' { (Ile) -eq 'call-small' }; Start-Sleep 1; Shot 'T10-appel'; $duree = (Tile 'island-time').Current.Name; Start-Sleep 3; $suite = (Tile 'island-time').Current.Name; "Durée : $duree puis $suite"; Check 'la durée avance' ($duree -match '^12:\d\d$' -and $suite -ne $duree)
Sur-Ile; Check 'dessous, elle s''ouvre' ((Ile) -eq 'call'); Shot 'T11-appel-ouvert'; Clic-Ile 'island-back'; Start-Sleep 2; Check 'Revenir : Discord passe devant' ([Ex]::GetForegroundWindow() -eq $d.MainWindowHandle); [U]::SetCursorPos(300, 500) | Out-Null; Attendre 'elle se replie' { (Ile) -eq 'call-small' }
Proposer @(, @('pendant.jpg', $taille)) $mini; Attendre 'un fichier pendant l''appel' { (Ile) -eq 'ask' }; Clic-Ile 'island-no'; [U]::SetCursorPos(300, 500) | Out-Null; Attendre 'puis l''appel revient' { (Ile) -eq 'call-small' }
# En jeu : rien
$jeu = Start-Process powershell -PassThru -WindowStyle Hidden -ArgumentList '-NoProfile', '-Command', 'Add-Type -AssemblyName System.Windows.Forms; $f = New-Object Windows.Forms.Form; $f.FormBorderStyle = 0; $f.StartPosition = 0; $f.Bounds = [Windows.Forms.Screen]::PrimaryScreen.Bounds; $f.BackColor = [Drawing.Color]::DarkGreen; $f.TopMost = $true; [void]$f.ShowDialog()'; Start-Sleep 5; Click-At 700 500; Attendre 'en jeu : plus d''île' { -not (Ile) }; Shot 'T12-en-jeu'; Proposer @(, @('jeu.jpg', $taille)) $mini; Attendre 'le téléphone apprend qu''on joue' { (Reponse) -eq 'jeu' }; Check 'et rien ne se montre' (-not (Ile)); Stop-Process -Id $jeu.Id -Force; Attendre 'après le jeu, l''appel revient' { (Ile) -eq 'call-small' } 25
# En clair, l'île reste noire
Click-Tile 'settings'; Start-Sleep 1; Click-Tile 'cc-dark'; Start-Sleep 3; Click-Tile 'cc-phone'; Start-Sleep 1; Sur-Ile; Shot 'T13-clair'; Click-Tile 'cc-back'; Start-Sleep 1; Click-Tile 'cc-dark'; Start-Sleep 2; Outside
Ouvrir 'notifs'; Start-Sleep 1; Shot 'T14-reglage'; Click-Reglage 'Île en haut de l''écran pendant un appel'; Attendre 'coupée : elle part' { -not (Ile) }; Click-Reglage 'Île en haut de l''écran pendant un appel'; Attendre 'remise : elle revient' { (Ile) -eq 'call-small' }; Fermer
Stop-Process -Id $d.Id -Force; Attendre 'appli fermée : l''appel est fini' { -not (Ile) }; Remove-Item $k
# Il reprend au lancement
Stop-Process $p; Start-Sleep 1; $p = Start-Process $Exe -PassThru; Start-Sleep 7; $c1 = New-Object Windows.Automation.PropertyCondition $A::ProcessIdProperty, $p.Id; Check 'le partage reprend tout seul' ((curl.exe -s -o NUL -w '%{http_code}' "$url/") -eq '200')
Click-Tile 'settings'; Start-Sleep 1; Click-Tile 'cc-phone'; Start-Sleep 1; Click-Tile 'phone-off'; Start-Sleep 1; Check 'arrêté : plus de porte ouverte' (-not (Get-NetTCPConnection -State Listen -LocalPort 53900 -ErrorAction SilentlyContinue)); Click-Tile 'cc-back'; Start-Sleep 1
Click-Tile 'cc-dictate'; Start-Sleep 3; Shot 'T15-dictee'; Check 'la dictée referme le panneau' (-not (Tile 'cc-net')); Keys 0x1B
}

if ($Partie -in 13, 14, 17) { [U]::SetCursorPos(300, 500) | Out-Null; Start-Sleep 45; Pese 'dock au repos' 20; Start-Sleep 30; Pese 'plus tard' 20 }
Check 'le dock tourne toujours' (-not $p.HasExited)
if ($Partie -in 30, 31) {
# Les paroles sur le bureau : la scène prend la place des icônes et des widgets, derrière toutes les fenêtres
$rates = New-Object Collections.ArrayList; function Check($what, $ok) { if ($ok) { "ok : $what" } else { [void]$rates.Add($what); Shot "echec-$($rates.Count)"; "RATÉ : $what" } }
function Theme($sujet) { Click-Tile "widgets-$sujet"; Start-Sleep -Milliseconds 600 }
function Texte($id) { $e = Tile $id; if ($e) { $e.Current.Name } }
function Attendre($quoi, $test, $sec = 15) { $t0 = Get-Date; while (-not (& $test) -and ((Get-Date) - $t0).TotalSeconds -lt $sec) { Start-Sleep -Milliseconds 250 }; Check $quoi ([bool](& $test)) }
function Position { foreach ($i in 1..20) { try { return [double]::Parse([IO.File]::ReadAllText("$env:TEMP\position.txt"), [Globalization.CultureInfo]::InvariantCulture) } catch { Start-Sleep -Milliseconds 5 } } }
function Titre($x) { foreach ($i in 1..40) { try { Set-Content "$env:TEMP\titre.txt" $x -Encoding UTF8 -ErrorAction Stop; return } catch { Start-Sleep -Milliseconds 25 } }; throw 'titre.txt toujours occupé' }
function Scene { $w = @(Win 'stage'); if ($w.Count) { "$($w[0].Current.ItemStatus)" -split '\|' } } # la phrase, l'animation, le fond
function Jusqua($x) { while ((Position) -lt $x) { Start-Sleep -Milliseconds 30 } }
$fil = ($p.Threads | Sort-Object StartTime | Select-Object -First 1).Id # celui des fenêtres ; les autres dessinent, faute de carte graphique
function Depense($quoi, $s) { $p.Refresh(); $u0 = $p.TotalProcessorTime; $f0 = @{}; $p.Threads | % { $f0[$_.Id] = $_.TotalProcessorTime.TotalSeconds }; Start-Sleep $s; $p.Refresh(); $v = ($p.TotalProcessorTime - $u0).TotalSeconds / $s * 100; $f = @($p.Threads | ? { $f0.ContainsKey($_.Id) } | % { [int](($_.TotalProcessorTime.TotalSeconds - $f0[$_.Id]) / $s * 100) } | Sort-Object -Descending | Select-Object -First 6); "Processeur, $quoi : {0:0.0} % d'un coeur ; mémoire {1:0} Mo ; par fil : {2} ; notre fil : {3:0} %" -f $v, ($p.WorkingSet64 / 1MB), ($f -join ' '), ((($p.Threads | ? Id -eq $fil).TotalProcessorTime.TotalSeconds - $f0[$fil]) / $s * 100) | Out-Host; $v }
function Ecart($x, $y) { $i = New-Object Drawing.Bitmap $x; $j = New-Object Drawing.Bitmap $y; $d = 0; $n = 0; for ($yy = 300; $yy -lt 900; $yy += 20) { for ($xx = 600; $xx -lt 1700; $xx += 20) { $c = $i.GetPixel($xx, $yy); $e = $j.GetPixel($xx, $yy); $d += [Math]::Abs($c.R - $e.R) + [Math]::Abs($c.G - $e.G) + [Math]::Abs($c.B - $e.B); $n++ } }; $i.Dispose(); $j.Dispose(); $d / $n }
$dir = (Resolve-Path $Out).Path; $vers = @(Get-Content "$env:TEMP\paroles.ps1" -Encoding UTF8 | ? { $_ -like '$vers =*' })[0]; Invoke-Expression $vers; $heures = @(); $s = 6.5; foreach ($v in $vers) { $heures += $s; $s += $(if ($v) { 3 } else { 7 }) }
Stop-Process -Name notepad -ErrorAction SilentlyContinue; Stop-Process -Name 'SystemProperties*', rundll32 -Force -ErrorAction SilentlyContinue; Keys 0x5B 0x4D; Outil 'widgets'; Start-Sleep 2; Theme 'Temps'; Click-Tile 'widget-clock'; Fermer; [U]::SetCursorPos(300, 980) | Out-Null; Start-Sleep 2; Shot 'SSA-bureau'; $w0 = @(Win 'desk-clock')[0]; Check 'un widget est posé' ([bool]$w0)
Click-Tile 'lyrics'; Attendre 'le bouton est dans la fenêtre des paroles' { (Texte 'lyrics-desk') -eq 'Sur le bureau' }; $lect = Lecteur 'Un titre|Une artiste|70' -couleurs; Attendre 'le titre arrive' { (Texte 'lyrics-title') -eq 'Un titre' }; Start-Sleep 2; [U]::SetCursorPos(300, 1000) | Out-Null; Start-Sleep 1; Shot 'SSB-bouton'
Click-Tile 'lyrics-desk'; Attendre 'la scène est là' { @(Win 'stage').Count -eq 1 }; Start-Sleep 1; Check 'le bouton sert à la retirer' ((Texte 'lyrics-desk') -eq 'Retirer du bureau'); Shot 'SSC-derriere'; Click-Tile 'lyrics-close'; Start-Sleep 2
Check 'le widget s''est caché' ((Get-Date) -and @(Win 'desk-clock').Count -eq 0); Attendre 'le titre est à gauche' { (Texte 'stage-title') -eq 'Un titre' -and (Texte 'stage-artist') -eq 'Une artiste' }; Attendre 'la barre suit le titre' { (Texte 'stage-at') -match '^\d:\d\d$' }
if ($Partie -eq 31) {
function Etat($id) { $e = Tile $id; if ($e) { "$($e.Current.ItemStatus)" } }
function Molette($n) { $r = (Tile 'set-title').Current.BoundingRectangle; [U]::SetCursorPos([int]$r.X + 20, [int]$r.Y + 300) | Out-Null; foreach ($i in 1..[Math]::Abs($n / 120)) { [U]::mouse_event(0x800, 0, 0, 120 * [Math]::Sign($n), [IntPtr]::Zero); Start-Sleep -Milliseconds 40 }; Start-Sleep -Milliseconds 700 }
function Chanter { Titre 'Autre|Personne|70'; Start-Sleep 1; Titre 'Un titre|Une artiste|70'; Start-Sleep 2 }
$reglages = { Click-Tile 'stage-looks'; Start-Sleep 1; Click-Row 'Réglages…'; Start-Sleep 4 }
# Les quatre nouvelles animations
$k = 4; foreach ($n in 'Mosaïque', 'Œil de poisson', 'Mots qui tombent', 'Journal') { $k++; Click-Tile 'stage-looks'; Start-Sleep 1; if ($k -eq 5) { Shot 'STA-menu' }; Click-Row $n; Chanter; [U]::SetCursorPos(300, 1000) | Out-Null; foreach ($h in 7.3, 8.9, 10.4, 12.55, 13.2, 19.4, 20.6) { Jusqua $h; Shot "STB-$k-$h" }; Attendre "animation : $n" { (Scene)[1] -eq $k }; [void](Depense $n 4) }
# Les réglages : chaque fond a son image, et se choisit
& $reglages; Shot 'STC-reglages'; Check 'la page des paroles est ouverte' ((Texte 'set-title') -eq 'Paroles sur le bureau'); Check 'douze fonds, et deux façons de les laisser tourner' (@(-1..12 | ? { Tile "back-$_" }).Count -eq 14)
foreach ($n in 1..12) { Click-Tile "back-$n"; Attendre "fond $n" { (Etat "back-$n") -eq 'activé' -and (Scene)[2] -eq $n }; Start-Sleep 2; Keys 0x5B 0x44; Start-Sleep 2; if ($n -ge 5) { Shot "STD-$n-un"; Start-Sleep -Milliseconds 430; Shot "STD-$n-deux"; $e = Ecart "$dir\STD-$n-un.png" "$dir\STD-$n-deux.png"; "  Fond $n, écart entre deux images : $([int]$e)" ; [void](Depense "fond $n" 3) } else { Shot "STD-$n" }; Keys 0x5B 0x44; Start-Sleep 2 }
# Police et couleurs
Molette -1500; Start-Sleep 1; Shot 'STE-mots'; Click-Tile 'words-font'; Start-Sleep 3; Shot 'STF-polices'; Click-Row 'Cambria'; Attendre 'la police est choisie' { (Etat 'words-font') -eq 'Cambria' }; Click-Tile 'words-style'; Start-Sleep 1; Click-Row 'Mots sur le fond'; Attendre 'l''animation est choisie' { (Etat 'words-style') -eq 'Mots sur le fond' }
Click-Tile 'dot-ink-5'; Attendre 'la couleur des mots est choisie' { (Etat 'dot-ink-5') -eq 'activé' }; Click-Tile 'dot-sung-4'; Attendre 'celle du mot fort aussi' { (Etat 'dot-sung-4') -eq 'activé' }; Click-Tile 'bass-1'; Attendre 'les basses ne bougent plus les mots' { (Etat 'bass-1') -eq 'désactivé' }; Click-Tile 'high-1'; Attendre 'les aigus les bougent' { (Etat 'high-1') -eq 'activé' }; Start-Sleep 1; Shot 'STG-choisi'
# Une ambiance gardée, pour un artiste
Molette 3000; Start-Sleep 1; Click-Tile 'look-keep'; Attendre 'l''ambiance est gardée' { (Etat 'look-0') -eq 'activé' -and (Tile 'look-now') }; Click-Tile 'look-now'; Start-Sleep 1; Shot 'STH-ambiance'; Fermer; Start-Sleep 1; Chanter; Keys 0x5B 0x44; Start-Sleep 1; Jusqua 13.2; Shot 'STI-couleurs'; Jusqua 20.6; Shot 'STI-couleurs-2'
$f = (Scene)[2]; Click-Tile 'stage-looks'; Start-Sleep 1; Shot 'STJ-menu'; Click-Row 'Journal'; Attendre 'un changement à la main passe devant' { (Scene)[1] -eq 8 }; Titre 'Autre|Personne|70'; Start-Sleep 4; Titre 'Un titre|Une artiste|70'; Attendre 'l''ambiance de l''artiste revient toute seule' { (Scene)[1] -eq 1 -and (Scene)[2] -eq $f } 25
$j = Get-Content "$env:APPDATA\Docks\settings.json" -Raw -Encoding UTF8; Check 'tout est gardé dans les réglages' ($j -match '"Looks":\[\{' -and $j -match '"Artist":"Une artiste"' -and $j -match 'Cambria')
# Sans paroles, le fond vit quand même
Titre 'Inconnu|Personne|70'; Attendre 'pas de paroles : elle le dit' { (Texte 'stage-note') -eq 'Pas de paroles pour ce titre' }; Start-Sleep 2; Shot 'STK-sans-un'; Start-Sleep -Milliseconds 430; Shot 'STK-sans-deux'; Check 'le fond bouge sans paroles' ((Ecart "$dir\STK-sans-un.png" "$dir\STK-sans-deux.png") -gt 1)
& $reglages; Click-Tile 'look-more-0'; Start-Sleep 1; Shot 'STL-regler'; Click-Tile 'look-delete'; Attendre 'l''ambiance est supprimée' { -not (Tile 'look-0') }; Fermer; Click-Tile 'stage-off'; Attendre 'elle se retire' { @(Win 'stage').Count -eq 0 }; Start-Sleep 1; [U]::SetCursorPos(300, 980) | Out-Null; Start-Sleep 1; Shot 'STM-apres'; $e = Ecart "$dir\STM-apres.png" "$dir\SSA-bureau.png"; "Écart avec le bureau d'avant : $([int]$e)"; Check 'le bureau est comme avant' ($e -lt 6)
}
if ($Partie -eq 30) {
# Les phrases arrivent à l'heure, dans chacune des animations
$bon = 0; $total = 0; while ((Position) -lt 30) { $x = Position; $ou = (Scene)[0]; $y = Position; $ok = @(); foreach ($q in ($x - .3), ($y + .35)) { $r = ''; for ($i = 0; $i -lt $heures.Count; $i++) { if ($heures[$i] -le $q) { $r = $vers[$i] } }; $ok += $r }; $total++; if ("$ou" -in $ok) { $bon++ } else { "  $x : « $ou » au lieu de « $($ok -join ' / ') »" }; if ($total -in 8, 16, 24, 32, 40, 48) { Shot "SSD-auto-$total" }; Start-Sleep -Milliseconds 250 }; "Bonne phrase $bon fois sur $total"; Check 'la bonne phrase au bon moment' ($total -gt 20 -and $bon -ge $total - 1)
$k = 0; foreach ($n in 'Mots sur le fond', 'Bloc lumineux', 'Mur en 3D', 'Mot géant') {
  $k++; Click-Tile 'stage-looks'; Start-Sleep 1; if ($k -eq 1) { Shot 'SSE-menu' }; Click-Row $n; Titre "Un titre|Une artiste|70"; Titre "Autre $k|Personne|70"; Start-Sleep 1; Titre 'Un titre|Une artiste|70'; Start-Sleep 3; [U]::SetCursorPos(300, 1000) | Out-Null
  foreach ($h in 7.3, 8.9, 10.4, 13.2, 19.4, 20.6) { Jusqua $h; Shot "SSF-$k-$h" }; Attendre "animation : $n" { (Scene)[1] -eq $k }; Jusqua 24; Shot "SSF-$k-24"; [void](Depense $n 4)
}
# Le fond change d'un titre à l'autre, et au fil du titre
$k = 0; $fonds = @(); Click-Tile 'stage-looks'; Start-Sleep 1; Click-Row 'Automatique'; [U]::SetCursorPos(300, 1000) | Out-Null; foreach ($n in 'Mélodie une', 'Mélodie deux', 'Mélodie trois') { $k++; Titre "$n|Une artiste|70"; Start-Sleep 2; foreach ($h in 7.8, 14.5, 20.2) { Jusqua $h; $x = Scene; $fonds += $x[2]; "  $n, $h s : animation $($x[1]), fond $($x[2])"; Shot "SSP-$k-$h" }; if ($k -eq 1) { foreach ($h in 42, 44.2, 47) { Jusqua $h; $fonds += (Scene)[2]; Shot "SSP-$k-$h" } } }; Check 'le fond change, toujours aux couleurs de la pochette' (@($fonds | Select-Object -Unique).Count -ge 4 -and $fonds -notcontains '0')
Click-Tile 'stage-looks'; Start-Sleep 1; Click-Row 'Mot géant'; Titre 'Autre 3|Personne|70'; Start-Sleep 2; Titre 'Autre 4|Personne|70'; Start-Sleep 2; Titre 'Un titre|Une artiste|70'; Jusqua 24
# Le fond et les mots battent avec la musique
Shot 'SSG-un'; Start-Sleep -Milliseconds 230; Shot 'SSG-deux'; $e = Ecart "$dir\SSG-un.png" "$dir\SSG-deux.png"; "Écart entre deux images : $([int]$e)"; Check 'ça bouge' ($e -gt 2); Check 'les titres passés sont à gauche' ((Texte 'stage-before-1') -eq 'Autre 4' -and (Texte 'stage-before-2') -eq 'Autre 3')
# Cachée par une fenêtre agrandie, elle ne coûte plus rien ; « Afficher le bureau » la montre
$visible = Depense 'scène visible' 5; $note = Start-Process notepad -PassThru -WindowStyle Maximized; Start-Sleep 4; $cachee = Depense 'scène cachée' 6; Shot 'SSH-cachee'; Check 'cachée, elle s''arrête' ($cachee -lt $visible / 2 -or $cachee -lt 4); Keys 0x5B 0x44; Start-Sleep 3; Shot 'SSI-afficher-le-bureau'; Check 'elle reste avec Afficher le bureau' ((Ecart "$dir\SSI-afficher-le-bureau.png" "$dir\SSA-bureau.png") -gt 15); Stop-Process $note; Start-Sleep 1
# Relier Spotify : les prochains titres
Ouvrir 'music'; Start-Sleep 1; Shot 'SSJ-reglages'; $c = Center (Tile 'spotify-id'); Click-At $c[0] $c[1]; Set-Clipboard '0123456789abcdef0123456789abcdef'; Keys 0x11 0x56; Click-Tile 'spotify-link'; Start-Sleep 5; Shot 'SSK-navigateur'
$d = @(Get-Content "$env:TEMP\spotify.txt" -Encoding UTF8 -ErrorAction SilentlyContinue) -like 'GET /authorize*'; if (-not $d) { 'Le navigateur ne s''est pas ouvert' }; Attendre 'le compte est relié' { (Texte 'spotify-state') -eq 'Relié' } 40; Get-Process msedge, chrome, firefox -ErrorAction SilentlyContinue | Stop-Process -Force -ErrorAction SilentlyContinue; Start-Sleep 1; Shot 'SSL-relie'; Fermer; Keys 0x5B 0x4D; [U]::SetCursorPos(300, 1000) | Out-Null
Attendre 'les prochains titres sont à gauche' { (Texte 'stage-next-1') -eq 'Demain matin' -and (Texte 'stage-next-4') -eq 'Dernier bus' -and -not (Tile 'stage-next-5') } 40; Start-Sleep 2; Shot 'SSM-prochains'; $d = Get-Content "$env:TEMP\spotify.txt" -Encoding UTF8; $d | % { "  $_" }; Check 'l''accès est renouvelé' (@($d -like '*grant_type=refresh_token*retour-1*').Count -eq 1); Check 'avec une preuve, et sans mot de passe' (@($d -like '*code_challenge_method=S256*').Count -ge 1 -and @($d -like '*code_verifier=*').Count -eq 1 -and @($d -like '*secret*').Count -eq 0)
Check 'l''accès est chiffré, et absent des réglages' ((Test-Path "$env:APPDATA\Docks\spotify.bin") -and -not ((Get-Content "$env:APPDATA\Docks\settings.json" -Raw) -match 'acces-|retour-') -and -not ([Text.Encoding]::UTF8.GetString([IO.File]::ReadAllBytes("$env:APPDATA\Docks\spotify.bin")) -match 'retour-'))
# Sans paroles, en pause, puis retirée
Titre 'Inconnu|Personne|70'; Attendre 'pas de paroles : elle le dit' { (Texte 'stage-note') -eq 'Pas de paroles pour ce titre' }; Start-Sleep 1; Shot 'SSN-sans-paroles'; New-Item "$env:TEMP\pause" -ItemType File -Force | Out-Null; Start-Sleep 3; $v = Depense 'en pause' 5; Check 'en pause, elle se repose' ($v -lt 15)
Click-Tile 'stage-off'; Attendre 'elle se retire' { @(Win 'stage').Count -eq 0 }; Start-Sleep 1; Check 'le widget est revenu' (@(Win 'desk-clock').Count -eq 1); [U]::SetCursorPos(300, 980) | Out-Null; Start-Sleep 1; Shot 'SSO-apres'; $e = Ecart "$dir\SSO-apres.png" "$dir\SSA-bureau.png"; "Écart avec le bureau d'avant : $([int]$e)"; Check 'le bureau est comme avant' ($e -lt 6); 
}
Stop-Process $lect -ErrorAction SilentlyContinue
if ($rates.Count) { if (Test-Path "$env:APPDATA\Docks\docks.log") { Get-Content "$env:APPDATA\Docks\docks.log" -Encoding UTF8 }; throw "ÉCHEC : $($rates -join ' ; ')" }
}

Stop-Process $p; Stop-Process -Name notepad -ErrorAction SilentlyContinue
$log = "$env:APPDATA\Docks\docks.log"
# Tolérés : la machine de test n'a pas de carte graphique, Windows n'y montre aucune bannière (heures calmes), et le service des notifications y démarre lentement ; Ne pas déranger y met parfois plus d'une minute.
$err = @(if (Test-Path $log) { Get-Content $log -Encoding UTF8 | ? { $_ -match '^\d{4}-' -and $_ -notmatch 'Flou non disponible|Liquid Glass : (complet|sans reflets)|Windows a mis \d+ s à répondre|Index de Windows indisponible|Météo injoignable|settings.json.illisible|0x800706BA|Bannière de Windows introuvable|Flèche avec' -and -not ($Partie -eq 18 -and $_ -match 'Docks se relance') -and -not ($Partie -eq 28 -and $_ -match 'remis en place') -and -not ($Partie -eq 23 -and $_ -match 'Dernières secondes, écran \d( : (carte|copie|processeur|\d+ images)|, sans «)|Dernières secondes, micro System.UnauthorizedAccessException') } })
$err; Check 'aucune erreur dans le journal' ($err.Count -eq 0)
