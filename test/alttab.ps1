Add-Type -AssemblyName UIAutomationClient, UIAutomationTypes
Add-Type @"
using System; using System.Runtime.InteropServices;
[ComImport, Guid("56FDF342-FD6D-11d0-958A-006097C9A090"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)] public interface ITL { void HrInit(); void AddTab(IntPtr h); void DeleteTab(IntPtr h); void ActivateTab(IntPtr h); void SetActiveAlt(IntPtr h); }
[ComImport, Guid("56FDF344-FD6D-11d0-958A-006097C9A090")] public class TL { }
public static class X { static ITL b; public static void Init() { b = (ITL)new TL(); b.HrInit(); } public static void Add(IntPtr h) { b.AddTab(h); } public static void Del(IntPtr h) { b.DeleteTab(h); }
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

foreach ($ms in 0, 30, 60, 100, 160, 250) { $r = foreach ($n in 1..4) {
  $h | % { [X]::Del($_) }; Start-Sleep -Milliseconds 300; [void](Ordre)
  [X]::K(0x12, $false); $t = [Diagnostics.Stopwatch]::StartNew(); $h | % { [X]::Add($_) }; $a = $t.ElapsedMilliseconds; if ($ms) { Start-Sleep -Milliseconds $ms }; [X]::K(9, $false); [X]::K(9, $true); Start-Sleep -Milliseconds 400; $d = [X]::Front(); [X]::K(0x12, $true); Start-Sleep -Milliseconds 400; "$([X]::Front() -replace '.txt.*') ($a ms)" }
  "RES délai $ms : $($r -join ', ')" }
"RES pendant Alt+Tab, devant : $d"
[X]::K(0x5B, $false); [X]::K(9, $false); [X]::K(9, $true); [X]::K(0x5B, $true); Start-Sleep 2; "RES Win+Tab, devant : $([X]::Front())"; Photo; $h | % { [X]::Del($_) }; Start-Sleep 1; Photo; [X]::K(0x1B, $false); [X]::K(0x1B, $true)
