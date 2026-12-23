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
# connus : activées avec leur bouton ; caches : activées sans ; remis : ordre où les boutons reviennent
function Cas($titre, $connus, $caches, $remis, $tabs, $voulu) {
  $r = foreach ($n in 1..3) { $h | % { [X]::Add($_) }; Start-Sleep -Milliseconds 200; $connus | % { Devant $h[$_] }; $h | % { [X]::Del($_) }; Start-Sleep -Milliseconds 300; $caches | % { if ($_ -ne $null) { Devant $h[$_] } }
    $av = $nom[[X]::FrontH()]; [X]::K(0x12, $false); Start-Sleep -Milliseconds 40; $remis | % { [X]::Add($h[$_]) }; 1..$tabs | % { [X]::K(9, $false); [X]::K(9, $true) }; Start-Sleep -Milliseconds 400; if ($n -eq 1) { $script:ph = Photo }; [X]::K(0x12, $true); Start-Sleep -Milliseconds 400; "$av>$($nom[[X]::FrontH()])" }
  "RES $titre : $($r -join ', ') ; voulu $($nom[$h[$voulu]])"; $script:ph }
Cas 'K cachées deux puis un, remis 0 1 2' (0, 1, 2) (1, 0) (0, 1, 2) 1 1
Cas 'L cachées deux puis un, remis 2 1 0' (0, 1, 2) (1, 0) (2, 1, 0) 1 1
Cas 'M cachées un puis deux, remis 0 1 2' (0, 2, 1) (0, 1) (0, 1, 2) 1 0
Cas 'N cachées un puis deux, remis 2 1 0' (0, 2, 1) (0, 1) (2, 1, 0) 1 0
Cas 'O rien pendant, remis 0 1 2' (2, 1, 0) $null (0, 1, 2) 1 1
Cas 'P rien pendant, remis 2 1 0' (2, 1, 0) $null (2, 1, 0) 1 1
Cas 'Q cachée deux, remis 0 1 2' (2, 1, 0) (, 1) (0, 1, 2) 1 0
Cas 'R cachée deux, remis 2 1 0' (2, 1, 0) (, 1) (2, 1, 0) 1 0
