$ErrorActionPreference = 'Continue'; New-Item -ItemType Directory -Force captures | Out-Null
Add-Type -AssemblyName System.Windows.Forms, System.Drawing, UIAutomationClient, UIAutomationTypes
Add-Type @'
using System; using System.Text; using System.Collections.Generic; using System.Runtime.InteropServices;
public static class N {
  public struct R { public int L, T, D, B; public override string ToString() { return L + "," + T + " - " + D + "," + B; } }
  [StructLayout(LayoutKind.Sequential)] public struct AB { public int cb; public IntPtr h; public uint msg, edge; public R rc; public IntPtr l; }
  [DllImport("shell32")] public static extern IntPtr SHAppBarMessage(uint m, ref AB d);
  [DllImport("user32", CharSet=CharSet.Unicode)] public static extern IntPtr FindWindow(string c, string n);
  [DllImport("user32", CharSet=CharSet.Unicode)] static extern int GetClassName(IntPtr h, StringBuilder s, int n);
  [DllImport("user32")] public static extern bool IsWindowVisible(IntPtr h);
  [DllImport("user32")] public static extern bool ShowWindow(IntPtr h, int n);
  [DllImport("user32")] public static extern bool GetWindowRect(IntPtr h, out R r);
  [DllImport("user32")] public static extern IntPtr GetForegroundWindow();
  [DllImport("user32")] public static extern bool SetForegroundWindow(IntPtr h);
  [DllImport("user32")] public static extern int GetWindowLong(IntPtr h, int i);
  [DllImport("user32")] public static extern int SetWindowLong(IntPtr h, int i, int v);
  [DllImport("user32")] public static extern bool SetLayeredWindowAttributes(IntPtr h, uint k, byte a, uint f);
  [DllImport("user32")] public static extern bool SetWindowPos(IntPtr h, IntPtr a, int x, int y, int w, int hh, uint f);
  [DllImport("user32")] public static extern bool SystemParametersInfo(int a, int b, ref R c, int d);
  [DllImport("user32")] public static extern bool SetProcessDPIAware();
  [DllImport("user32")] public static extern bool SetCursorPos(int x, int y);
  [DllImport("user32")] public static extern void mouse_event(uint f, int x, int y, int d, IntPtr e);
  delegate bool E(IntPtr h, IntPtr l); [DllImport("user32")] static extern bool EnumWindows(E e, IntPtr l);
  [DllImport("dwmapi")] static extern int DwmGetWindowAttribute(IntPtr h, int a, out int v, int n);
  public static string Class(IntPtr h) { var s = new StringBuilder(200); GetClassName(h, s, 200); return s.ToString(); }
  public static R Rect(IntPtr h) { R r; GetWindowRect(h, out r); return r; }
  public static string All() { var o = new StringBuilder(); EnumWindows((h, l) => { int c; DwmGetWindowAttribute(h, 14, out c, 4); if (IsWindowVisible(h) && c == 0) o.AppendLine("   " + h + " " + Class(h) + " " + Rect(h)); return true; }, IntPtr.Zero); return o.ToString(); }
  public static long State(long set) { var d = new AB(); d.cb = Marshal.SizeOf(d); d.h = FindWindow("Shell_TrayWnd", null); if (set >= 0) { d.l = new IntPtr(set); return (long)SHAppBarMessage(10, ref d); } return (long)SHAppBarMessage(4, ref d); }
  public static R Work() { var r = new R(); SystemParametersInfo(48, 0, ref r, 0); return r; }
  public static bool SetWork(int b, int f) { var r = Work(); r.B = b; return SystemParametersInfo(47, 0, ref r, f); }
}
'@
[N]::SetProcessDPIAware() | Out-Null; try { Set-DisplayResolution -Width 1920 -Height 1080 -Force } catch {}; Start-Sleep 2
function Shot($n) { $b = New-Object Drawing.Bitmap 1920, 1080; $g = [Drawing.Graphics]::FromImage($b); $g.CopyFromScreen(0, 0, 0, 0, $b.Size); $g.Dispose(); $b.Save("$((Resolve-Path captures).Path)\$n.png"); $b.Dispose() }
$A = [Windows.Automation.AutomationElement]; $T = [Windows.Automation.TreeScope]; $true_ = [Windows.Automation.Condition]::TrueCondition
function Liste($h, $quoi) { "-- $quoi"; try { foreach ($e in $A::FromHandle($h).FindAll($T::Descendants, $true_)) { "   [$($e.Current.ClassName)] id=$($e.Current.AutomationId) nom=$($e.Current.Name -replace "`n",' / ') $($e.Current.BoundingRectangle) motifs=$(($e.GetSupportedPatterns() | % { $_.ProgrammaticName -replace 'PatternIdentifiers.Pattern' }) -join ',')" } } catch { "   ERREUR $_" } }
function Chevron($h) { foreach ($e in $A::FromHandle($h).FindAll($T::Descendants, $true_)) { if ($e.Current.AutomationId -eq 'SystemTrayIcon' -and $e.Current.ClassName -eq 'SystemTray.NormalButton' -and $e.Current.Name -match 'Hidden|cach') { return $e } } }
function Actionner($e) { try { $e.GetCurrentPattern([Windows.Automation.InvokePattern]::Pattern).Invoke(); 'invoqué' } catch { try { $e.GetCurrentPattern([Windows.Automation.TogglePattern]::Pattern).Toggle(); 'basculé' } catch { "raté : $_" } } }
$note = Start-Process notepad -WindowStyle Maximized -PassThru
$ico = Start-Process powershell -PassThru -WindowStyle Hidden -ArgumentList '-NoProfile', '-Command', "Add-Type -AssemblyName System.Windows.Forms, System.Drawing; `$n = New-Object Windows.Forms.NotifyIcon; `$n.Icon = [Drawing.SystemIcons]::Shield; `$n.Text = 'Icone essai'; `$m = New-Object Windows.Forms.ContextMenuStrip; [void]`$m.Items.Add('Quitter essai'); `$n.ContextMenuStrip = `$m; `$n.Visible = `$true; [Windows.Forms.Application]::Run()"
Start-Sleep 6
$b = [N]::FindWindow('Shell_TrayWnd', [NullString]::Value); "Barre $b $([N]::Rect($b)) style $('{0:X}' -f [N]::GetWindowLong($b, -20)) état $([N]::State(-1)) place $([N]::Work())"
Liste $b 'barre'; Shot 'S01-depart'
'-- registre'; Get-ChildItem 'HKCU:\Control Panel\NotifyIconSettings' -ErrorAction SilentlyContinue | % { $v = Get-ItemProperty $_.PSPath; "   $($_.PSChildName) $($v.ExecutablePath) promu=$($v.IsPromoted) bulle=$($v.InitialTooltip) image=$($v.IconSnapshot.Length)" }

"== A : masquée automatiquement, transparente"
[N]::State(1) | Out-Null; Start-Sleep 2; "place $([N]::Work()) barre $([N]::Rect($b))"
[N]::SetWindowLong($b, -20, [N]::GetWindowLong($b, -20) -bor 0x80000) | Out-Null; "transparence : $([N]::SetLayeredWindowAttributes($b, 0, 0, 2))"; Start-Sleep 1
$c = Chevron $b; "flèche : $($c.Current.Name) $($c.Current.BoundingRectangle)"; Actionner $c; Start-Sleep -Milliseconds 1200; Shot 'S02-A-ouvert'; [N]::All(); "devant $([N]::Class([N]::GetForegroundWindow())) barre $([N]::Rect($b)) place $([N]::Work())"
$o = [N]::FindWindow('TopLevelWindowForOverflowXamlIsland', [NullString]::Value); "débordement $o $([N]::Rect($o)) visible $([N]::IsWindowVisible($o))"; if ($o -ne 0) { Liste $o 'débordement' }
"déplacer : $([N]::SetWindowPos($o, [IntPtr]::Zero, 700, 700, 0, 0, 0x15))"; Start-Sleep 1; "débordement $([N]::Rect($o))"; Shot 'S03-A-deplace'
$i = $A::FromHandle($o).FindAll($T::Descendants, $true_) | ? { $_.Current.Name -match 'essai' } | Select-Object -First 1; $q = $i.Current.BoundingRectangle; "icône $q"; if ($q) { [N]::SetCursorPos([int]($q.X + $q.Width / 2), [int]($q.Y + $q.Height / 2)) | Out-Null; Start-Sleep 1; [N]::mouse_event(8, 0, 0, 0, 0); [N]::mouse_event(16, 0, 0, 0, 0); Start-Sleep 2; Shot 'S04-A-clic-droit'; "devant $([N]::Class([N]::GetForegroundWindow())) débordement visible $([N]::IsWindowVisible($o))"; [N]::All() }
[N]::SetForegroundWindow($note.MainWindowHandle) | Out-Null; [N]::SetCursorPos(600, 400) | Out-Null; [N]::mouse_event(2, 0, 0, 0, 0); [N]::mouse_event(4, 0, 0, 0, 0); Start-Sleep 2; "débordement visible $([N]::IsWindowVisible($o))"; Shot 'S05-A-ferme'

"== B : cachée"
[N]::ShowWindow($b, 0) | Out-Null; Start-Sleep 1; Liste $b 'barre cachée'; $c = Chevron $b; if ($c) { Actionner $c; Start-Sleep -Milliseconds 1200; "débordement $([N]::Rect($o)) visible $([N]::IsWindowVisible($o)) barre visible $([N]::IsWindowVisible($b))"; Shot 'S06-B'; [N]::SetWindowPos($o, [IntPtr]::Zero, 700, 700, 0, 0, 0x15); Start-Sleep -Milliseconds 500; Shot 'S07-B-deplace'; [N]::mouse_event(2, 0, 0, 0, 0); [N]::mouse_event(4, 0, 0, 0, 0); Start-Sleep 1; "visible $([N]::IsWindowVisible($o))" }
else { 'pas de flèche une fois cachée' }

"== C : promouvoir / rétrograder par le registre"
[N]::ShowWindow($b, 4) | Out-Null; [N]::SetLayeredWindowAttributes($b, 0, 255, 2) | Out-Null; [N]::State(0) | Out-Null; Start-Sleep 2
foreach ($v in 1, 0, 1) { Get-ChildItem 'HKCU:\Control Panel\NotifyIconSettings' | % { if ((Get-ItemProperty $_.PSPath).ExecutablePath -match 'powershell') { Set-ItemProperty $_.PSPath IsPromoted $v -Type DWord } }; Start-Sleep 3; Shot "S08-C-promu$v"; Liste $b "barre, promu=$v" | ? { $_ -match 'SystemTray|--' } }

"== D : place réservée"
[N]::State(1) | Out-Null; Start-Sleep 2; [N]::ShowWindow($b, 0) | Out-Null; $np = (Get-Process notepad | ? { $_.MainWindowHandle -ne 0 })[0].MainWindowHandle; "place $([N]::Work()) bloc-notes $([N]::Rect($np))"
foreach ($f in 0, 2) { foreach ($k in 960, 1010) { "SETWORKAREA $k drapeaux $f : $([N]::SetWork($k, $f))"; Start-Sleep 2; "place $([N]::Work()) bloc-notes $([N]::Rect($np))" } }
"rétablie par Windows seul ?"; Start-Sleep 5; "place $([N]::Work())"
$fm = New-Object Windows.Forms.Form; $h = $fm.Handle; $d = New-Object N+AB; $d.cb = [Runtime.InteropServices.Marshal]::SizeOf($d); $d.h = $h; $d.msg = 0x8003; $d.edge = 3
function Reserver($quoi) { $r = New-Object N+R; $r.L = 0; $r.D = 1920; $r.T = 1010; $r.B = 1080; $script:d.rc = $r; [N]::SHAppBarMessage(2, [ref]$script:d) | Out-Null; $q = "$($script:d.rc)"; $r = $script:d.rc; $r.T = $r.B - 70; $script:d.rc = $r; [N]::SHAppBarMessage(3, [ref]$script:d) | Out-Null; Start-Sleep 2; "$quoi : proposé $q, posé $($script:d.rc), place $([N]::Work()) bloc-notes $([N]::Rect($np))" }
[N]::SHAppBarMessage(0, [ref]$d) | Out-Null; Reserver 'barre masquée automatiquement'
[N]::State(0) | Out-Null; Start-Sleep 2; Reserver 'barre permanente mais cachée'; [N]::State(1) | Out-Null; Start-Sleep 3; "puis masquée : place $([N]::Work())"; Reserver 'redemandé'
[N]::SetWork(960, 2) | Out-Null; Start-Sleep 2; Reserver 'après une place abîmée, même demande'; [N]::SHAppBarMessage(1, [ref]$d) | Out-Null; Start-Sleep 1; "retiré : place $([N]::Work())"; [N]::SHAppBarMessage(0, [ref]$d) | Out-Null; Reserver 'retiré puis remis'
Stop-Process $note, $ico -ErrorAction SilentlyContinue
