param([string]$Exe)
$ErrorActionPreference = 'Continue'; New-Item -ItemType Directory -Force captures | Out-Null
Add-Type -AssemblyName System.Windows.Forms, System.Drawing
Add-Type -ReferencedAssemblies System.Collections, System.Threading, System.Threading.Thread, System.Diagnostics.Process, System.ComponentModel.Primitives, System.Linq, System.Console @'
using System; using System.Text; using System.Collections.Generic; using System.Threading; using System.Runtime.InteropServices;
public static class N {
  public struct R { public int L, T, D, B; public override string ToString() { return L + "," + T + "-" + D + "," + B; } }
  [DllImport("user32", CharSet=CharSet.Unicode)] public static extern IntPtr FindWindow(string c, string n);
  [DllImport("user32", CharSet=CharSet.Unicode)] static extern int GetClassName(IntPtr h, StringBuilder s, int n);
  [DllImport("user32")] public static extern bool IsWindowVisible(IntPtr h);
  [DllImport("user32")] public static extern bool ShowWindow(IntPtr h, int n);
  [DllImport("user32")] public static extern bool GetWindowRect(IntPtr h, out R r);
  [DllImport("user32")] public static extern IntPtr GetForegroundWindow();
  [DllImport("user32")] public static extern bool SetForegroundWindow(IntPtr h);
  [DllImport("user32")] static extern int GetWindowLong(IntPtr h, int i);
  [DllImport("user32")] static extern bool SystemParametersInfo(int a, int b, ref R c, int d);
  [DllImport("user32")] public static extern bool SetProcessDPIAware();
  [DllImport("user32")] public static extern bool SetCursorPos(int x, int y);
  [DllImport("user32")] public static extern void mouse_event(uint f, int x, int y, int d, IntPtr e);
  [DllImport("user32")] public static extern void keybd_event(byte k, byte s, uint f, IntPtr e);
  public static string Class(IntPtr h) { var s = new StringBuilder(200); GetClassName(h, s, 200); return s.ToString(); }
  static string W(IntPtr h) { if (h == IntPtr.Zero) return "absente"; R r; GetWindowRect(h, out r); return (IsWindowVisible(h) ? "VISIBLE " : "cachee ") + r + ((GetWindowLong(h, -20) & 8) != 0 ? " dessus" : ""); }
  static volatile bool stop; static readonly List<string> log = new List<string>(); static DateTime t0;
  public static void Start() { t0 = DateTime.Now; new Thread(() => { string was = ""; while (!stop) { var w = new R(); SystemParametersInfo(48, 0, ref w, 0); var f = GetForegroundWindow(); var s = "barre " + W(FindWindow("Shell_TrayWnd", null)) + " | dock " + W(FindWindow(null, "Dock principal")) + " | place " + w.B + " | devant " + Class(f) + " " + W(f); if (s != was) { was = s; lock (log) log.Add((int)(DateTime.Now - t0).TotalMilliseconds + " ms : " + s); } Thread.Sleep(4); } }) { IsBackground = true }.Start(); }
  public static string Flush() { lock (log) { var s = string.Join("\n", log); log.Clear(); return s; } }
}
'@
[N]::SetProcessDPIAware() | Out-Null; try { Set-DisplayResolution -Width 1920 -Height 1080 -Force } catch {}; Start-Sleep 2
function Shot($n) { $b = New-Object Drawing.Bitmap 1920, 1080; $g = [Drawing.Graphics]::FromImage($b); $g.CopyFromScreen(0, 0, 0, 0, $b.Size); $g.Dispose(); $b.Save("$((Resolve-Path captures).Path)\$n.png"); $b.Dispose() }
function Touches { foreach ($k in $args) { [N]::keybd_event($k, 0, 0, 0) }; Start-Sleep -Milliseconds 40; foreach ($k in $args[($args.Count - 1)..0]) { [N]::keybd_event($k, 0, 2, 0) } }
function Etape($quoi, $faire, $s = 4) { "== $quoi"; & $faire; Start-Sleep $s; [N]::Flush() }
$p = Start-Process $Exe -PassThru; Start-Sleep 12; [N]::Start(); Etape 'repos' {} 2; Shot 'S01'
$note = Start-Process notepad -PassThru; Start-Sleep 3; $np = (Get-Process notepad | ? { $_.MainWindowHandle -ne 0 })[0].MainWindowHandle
Etape 'agrandie' { [N]::ShowWindow($np, 3) } ; Shot 'S02-agrandie'
Etape 'souris tout en bas' { [N]::SetCursorPos(300, 1079) } 3; Etape 'souris partie' { [N]::SetCursorPos(300, 500) } 2
$edge = Start-Process msedge -PassThru -ArgumentList '--no-first-run', '--disable-features=msEdgeFirstRunExperience', '--new-window', 'about:blank'; Start-Sleep 8; Etape 'Edge ouvert' { [N]::mouse_event(2, 0, 0, 0, 0); [N]::mouse_event(4, 0, 0, 0, 0) } 2; Shot 'S03-edge'
Etape 'Edge F11' { Touches 0x7A }; Shot 'S04-plein'
Etape 'souris tout en bas' { [N]::SetCursorPos(300, 1079) } 3; Shot 'S05-plein-bas'; [N]::SetCursorPos(300, 500) | Out-Null
Etape 'Windows' { Touches 0x5B } 3; Shot 'S06-plein-demarrer'; Etape 'Echap' { Touches 0x1B } 3
Etape 'Alt Tab' { Touches 0x12 0x09 } 3; Shot 'S07-alt-tab'; Etape 'retour' { Touches 0x12 0x09 } 3
Etape 'Edge F11 encore : sortie' { Touches 0x7A }; Shot 'S08-sorti'
$jeu = Start-Process powershell -PassThru -WindowStyle Hidden -ArgumentList '-NoProfile', '-Command', "Add-Type -AssemblyName System.Windows.Forms; `$f = New-Object Windows.Forms.Form; `$f.FormBorderStyle = 'None'; `$f.WindowState = 'Maximized'; `$f.BackColor = 'DarkGreen'; `$f.Add_Shown({ `$f.Activate() }); [Windows.Forms.Application]::Run(`$f)"
Etape 'jeu' {} 7; Shot 'S09-jeu'; Etape 'Alt Tab' { Touches 0x12 0x09 }; Shot 'S10-alt-tab'; Etape 'retour' { Touches 0x12 0x09 }; Etape 'fin du jeu' { Stop-Process $jeu }; Shot 'S11-fin'
Stop-Process $note, $edge -ErrorAction SilentlyContinue; Get-Process msedge, notepad -ErrorAction SilentlyContinue | Stop-Process -Force -ErrorAction SilentlyContinue; Etape 'tout fermé' {} 2; '== journal'; Get-Content "$env:APPDATA\Docks\docks.log" -Encoding UTF8 -ErrorAction SilentlyContinue; Stop-Process $p
