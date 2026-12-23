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

$np = (Get-Process notepad | ? { $_.MainWindowHandle -ne 0 })[0].MainWindowHandle
[N]::SetWindowLong($b, -20, [N]::GetWindowLong($b, -20) -bor 0x80000) | Out-Null
[N]::State(1) | Out-Null; Start-Sleep 2; [N]::ShowWindow($b, 0) | Out-Null
$fm = New-Object Windows.Forms.Form; $d = New-Object N+AB; $d.cb = [Runtime.InteropServices.Marshal]::SizeOf($d); $d.h = $fm.Handle; $d.msg = 0x8003; $d.edge = 3; [N]::SHAppBarMessage(0, [ref]$d) | Out-Null
$r = New-Object N+R; $r.L = 0; $r.D = 1920; $r.T = 1010; $r.B = 1080; $d.rc = $r; [N]::SHAppBarMessage(3, [ref]$d) | Out-Null; Start-Sleep 2; "place $([N]::Work()) bloc-notes $([N]::Rect($np))"
Get-ChildItem 'HKCU:\Control Panel\NotifyIconSettings' | % { if ((Get-ItemProperty $_.PSPath).IsPromoted) { Set-ItemProperty $_.PSPath IsPromoted 0 -Type DWord } }; Start-Sleep 1
function Suivre($ms) { $t = Get-Date; $v = ''; while (((Get-Date) - $t).TotalMilliseconds -lt $ms) { $n = "barre $([N]::IsWindowVisible($b)) $([N]::Rect($b)) place $([N]::Work().B) bloc-notes $([N]::Rect($np).B) débordement $([N]::IsWindowVisible((Deb))) $([N]::Rect((Deb)))"; if ($n -ne $v) { "   $([int]((Get-Date) - $t).TotalMilliseconds) ms : $n"; $v = $n }; Start-Sleep -Milliseconds 15 } }
function Deb { [N]::FindWindow('TopLevelWindowForOverflowXamlIsland', [NullString]::Value) }
function Fermer { [N]::SetCursorPos(600, 400) | Out-Null; [N]::mouse_event(2, 0, 0, 0, 0); [N]::mouse_event(4, 0, 0, 0, 0); Suivre 800 }

"== E : permanente et transparente"
"alpha $([N]::SetLayeredWindowAttributes($b, 0, 0, 2))"; [N]::State(0) | Out-Null; Suivre 300; [N]::ShowWindow($b, 4) | Out-Null; Suivre 600; Shot 'S01-E-transparente'
$c = Chevron $b; "flèche $($c.Current.Name) $($c.Current.BoundingRectangle) $(Actionner $c)"; Suivre 1000; Shot 'S02-E-ouvert'; $o = Deb; Liste $o 'débordement'; "devant $([N]::Class([N]::GetForegroundWindow()))"
"déplacer : $([N]::SetWindowPos($o, [IntPtr]::Zero, 700, 800, 0, 0, 0x15))"; Suivre 500; Shot 'S03-E-deplace'
"barre cachée, il reste ?"; [N]::ShowWindow($b, 0) | Out-Null; [N]::State(1) | Out-Null; Suivre 1000; Shot 'S04-E-barre-cachee'
$i = $A::FromHandle($o).FindAll($T::Descendants, $true_) | ? { $_.Current.Name -match 'essai' } | Select-Object -First 1; if ($i) { $q = $i.Current.BoundingRectangle; "icône $q"; [N]::SetCursorPos([int]($q.X + $q.Width / 2), [int]($q.Y + $q.Height / 2)) | Out-Null; Start-Sleep 1; [N]::mouse_event(8, 0, 0, 0, 0); [N]::mouse_event(16, 0, 0, 0, 0); Suivre 1500; Shot 'S05-E-clic-droit'; [N]::All() }
Fermer; Fermer; "devant $([N]::Class([N]::GetForegroundWindow()))"

"== F : encore, barre déjà cachée, flèche gardée"
$c2 = Chevron $b; "trouvée : $([bool]$c2)"; "gardée : $(Actionner $c)"; Suivre 1500; Shot 'S06-F'; Fermer

"== G : masquée automatiquement, Windows + B"
[N]::ShowWindow($b, 4) | Out-Null; Suivre 300
Add-Type 'using System; using System.Runtime.InteropServices; public static class K { [DllImport("user32")] public static extern void keybd_event(byte k, byte s, uint f, IntPtr e); }'
function Touches { foreach ($k in $args) { [K]::keybd_event($k, 0, 0, 0) }; foreach ($k in $args[($args.Count - 1)..0]) { [K]::keybd_event($k, 0, 2, 0) } }
Touches 0x5B 0x42; Suivre 700; $f = $A::FocusedElement; "au clavier : $($f.Current.Name) [$($f.Current.ClassName)]"; $c = Chevron $b; "flèche $($c.Current.Name)"; if ($c) { Actionner $c } else { Touches 0x0D }; Suivre 1200; Shot 'S07-G'; $o = Deb; [N]::SetWindowPos($o, [IntPtr]::Zero, 700, 800, 0, 0, 0x15) | Out-Null; Suivre 400; Shot 'S08-G-deplace'; Fermer
"place $([N]::Work())"; [N]::SHAppBarMessage(1, [ref]$d) | Out-Null
Stop-Process $note, $ico -ErrorAction SilentlyContinue
