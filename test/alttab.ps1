Add-Type -AssemblyName UIAutomationClient, UIAutomationTypes
Add-Type @"
using System; using System.Runtime.InteropServices;
[ComImport, Guid("56FDF342-FD6D-11d0-958A-006097C9A090"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)] public interface ITL { void HrInit(); void AddTab(IntPtr h); void DeleteTab(IntPtr h); void ActivateTab(IntPtr h); void SetActiveAlt(IntPtr h); }
[ComImport, Guid("56FDF344-FD6D-11d0-958A-006097C9A090")] public class TL { }
public static class X { static ITL b; public static void Init() { b = (ITL)new TL(); b.HrInit(); } public static void Add(IntPtr h) { b.AddTab(h); } [System.Runtime.InteropServices.DllImport("user32", EntryPoint="GetForegroundWindow")] public static extern IntPtr FrontH(); public static void Act(IntPtr h) { b.ActivateTab(h); } public static void Alt(IntPtr h) { b.SetActiveAlt(h); } public static void Del(IntPtr h) { b.DeleteTab(h); }
 [DllImport("user32")] public static extern void keybd_event(byte k, byte s, uint f, IntPtr e); public static void K(byte k, bool up) { keybd_event(k, 0, up ? 2u : 0u, IntPtr.Zero); }
 [DllImport("user32")] static extern IntPtr GetForegroundWindow(); [DllImport("user32", CharSet=CharSet.Unicode)] static extern int GetWindowText(IntPtr h, System.Text.StringBuilder s, int n); [DllImport("user32", CharSet=CharSet.Unicode)] static extern int GetClassName(IntPtr h, System.Text.StringBuilder s, int n);
 public static string Front() { var h = GetForegroundWindow(); var s = new System.Text.StringBuilder(200); GetWindowText(h, s, 200); var c = new System.Text.StringBuilder(200); GetClassName(h, c, 200); return s + " [" + c + "]"; } }
"@
[X]::Init(); $A = [Windows.Automation.AutomationElement]; $T = [Windows.Automation.TreeScope]; $all = [Windows.Automation.Condition]::TrueCondition
function Liste { $l = foreach ($w in $A::RootElement.FindAll($T::Children, $all)) { if ($w.Current.ClassName -in 'XamlExplorerHostIslandWindow', 'MultitaskingViewFrame', 'TaskSwitcherWnd') { "<$($w.Current.ClassName)>"; $w.FindAll($T::Descendants, (New-Object Windows.Automation.PropertyCondition $A::ControlTypeProperty, ([Windows.Automation.ControlType]::ListItem))) | % { $_.Current.Name } } }; @($l) -join ' | ' }
function Barre { $b = $A::RootElement.FindFirst($T::Children, (New-Object Windows.Automation.PropertyCondition $A::ClassNameProperty, 'Shell_TrayWnd')); (@($b.FindAll($T::Descendants, $all) | % { $_.Current.Name }) -like '*Notepad*') -join ' | ' }
function AltTab($titre, $avant, $pendant) { [X]::K(0x12, $false); Start-Sleep -Milliseconds 60; if ($avant) { & $avant }; [X]::K(9, $false); [X]::K(9, $true); Start-Sleep -Milliseconds 700; "$titre : $(Liste)"; if ($pendant) { & $pendant; Start-Sleep -Milliseconds 700; "   ensuite : $(Liste)" }; [X]::K(0x12, $true); Start-Sleep -Milliseconds 600; "   devant : $([X]::Front()) ; barre : $(Barre)" }
'un', 'deux', 'trois' | % { Set-Content "$env:TEMP\$_.txt" $_ }; $p = 'un', 'deux', 'trois' | % { Start-Process notepad "$env:TEMP\$_.txt" -PassThru; Start-Sleep 2 }
$h = $p | % { $_.Refresh(); $_.MainWindowHandle }; "Fenêtres : $h ; $([Environment]::OSVersion.Version)"

Add-Type 'using System; using System.Runtime.InteropServices; public static class F { [DllImport("user32")] public static extern bool SetForegroundWindow(IntPtr h); }'
Add-Type -AssemblyName System.Drawing; Add-Type -AssemblyName System.Windows.Forms
function Photo { $b = New-Object Drawing.Bitmap 1920, 1080; $g = [Drawing.Graphics]::FromImage($b); $g.CopyFromScreen(0, 0, 0, 0, $b.Size); $r = New-Object Drawing.Bitmap $b, 640, 360; $m = New-Object IO.MemoryStream; $r.Save($m, [Drawing.Imaging.ImageFormat]::Jpeg); "IMG $([Convert]::ToBase64String($m.ToArray()))" }
function Ordre { foreach ($x in $h[2], $h[1], $h[0]) { [X]::K(0x12, $false); [void][F]::SetForegroundWindow($x); [X]::K(0x12, $true); Start-Sleep -Milliseconds 400 }; "ordre : devant $([X]::Front())" }
function Essai($titre, $avant, $pendant, $touche = 0x12) { Ordre; [X]::K($touche, $false); Start-Sleep -Milliseconds 60; if ($avant) { & $avant }; [X]::K(9, $false); [X]::K(9, $true); Start-Sleep -Milliseconds 600; if ($pendant) { & $pendant; Start-Sleep -Milliseconds 500 }; Photo; [X]::K($touche, $true); Start-Sleep -Milliseconds 600; "$titre → $([X]::Front())"; if ($touche -ne 0x12) { [X]::K(0x1B, $false); [X]::K(0x1B, $true); Start-Sleep 1 } }



$nom = @{ $h[0] = 'un'; $h[1] = 'deux'; $h[2] = 'trois' }
function Devant($x) { [X]::K(0x11, $false); [void][F]::SetForegroundWindow($x); [X]::K(0x11, $true); Start-Sleep -Milliseconds 350 }

Add-Type 'using System; using System.Runtime.InteropServices; public static class S { [DllImport("user32", CharSet=CharSet.Unicode)] static extern uint RegisterWindowMessage(string s); [DllImport("user32", CharSet=CharSet.Unicode)] static extern IntPtr FindWindowEx(IntPtr p, IntPtr a, string c, string n); [DllImport("user32")] static extern bool PostMessage(IntPtr h, uint m, IntPtr w, IntPtr l);
 public static string Say(IntPtr h, int code) { uint m = RegisterWindowMessage("SHELLHOOK"); IntPtr t = FindWindowEx(IntPtr.Zero, IntPtr.Zero, "Shell_TrayWnd", null), r = FindWindowEx(t, IntPtr.Zero, "ReBarWindow32", null), a = FindWindowEx(r, IntPtr.Zero, "MSTaskSwWClass", null), b = FindWindowEx(a, IntPtr.Zero, "MSTaskListWClass", null); foreach (var x in new[] { t, a, b }) if (x != IntPtr.Zero) PostMessage(x, m, (IntPtr)code, h); return t + " " + a + " " + b; } }'
function Tap { [X]::K(9, $false); [X]::K(9, $true) }
function Attendre { $t = [Diagnostics.Stopwatch]::StartNew(); while ([X]::Front() -notmatch 'XamlExplorerHostIsland' -and $t.ElapsedMilliseconds -lt 600) { Start-Sleep -Milliseconds 5 }; $script:att = $t.ElapsedMilliseconds }
$tous = { $h | % { [X]::Add($_) } }
# Toujours : un devant, deux avant lui, activées sans bouton. Voulu : deux.
function Vite($titre, $geste, $photo) { $script:att = ''; $r = foreach ($n in 1..4) { & $tous; Start-Sleep -Milliseconds 200; 0, 1, 2 | % { Devant $h[$_] }; $h | % { [X]::Del($_) }; Start-Sleep -Milliseconds 300; Devant $h[1]; Devant $h[0]
    [X]::K(0x12, $false); Start-Sleep -Milliseconds 40; & $geste; if ($photo -and $n -eq 1) { Start-Sleep -Milliseconds 400; $script:ph = Photo } else { Start-Sleep -Milliseconds 80 }; [X]::K(0x12, $true); Start-Sleep -Milliseconds 700; "$($nom[[X]::FrontH()])" }
  "RES $titre : $($r -join ', ') $script:att"; if ($photo) { $script:ph } }
Vite 'A deux Tab' { & $tous; Tap; Tap }
foreach ($ms in 30, 60, 100, 160) { Vite "B deux Tab espacés de $ms" { & $tous; Tap; Start-Sleep -Milliseconds $ms; Tap } }
Vite 'C second Tab quand le choix est ouvert' { & $tous; Tap; Attendre; Tap }
Vite 'D message activée' { & $tous; [S]::Say($h[0], 4); Tap } $true
Vite 'E message activée 8004, 60 ms' { & $tous; [S]::Say($h[0], 0x8004); Start-Sleep -Milliseconds 60; Tap }
Vite 'F devant pas remise' { $h[1..2] | % { [X]::Add($_) }; Tap } $true
Vite 'G devant remise une fois ouvert' { $h[1..2] | % { [X]::Add($_) }; Tap; Attendre; [X]::Add($h[0]) } $true
