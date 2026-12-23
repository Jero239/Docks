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
AltTab '1. normal'
$h[0..1] | % { [X]::Del($_) }; Start-Sleep 1; AltTab '2. un et deux retirés'
foreach ($ms in 0, 20, 60, 150) { AltTab "3. remis $ms ms avant" { $h[0..1] | % { [X]::Add($_) }; Start-Sleep -Milliseconds $ms }; $h[0..1] | % { [X]::Del($_) }; Start-Sleep 1 }
AltTab '4. remis pendant' $null { $h[0..1] | % { [X]::Add($_) } }; AltTab '5. retirés pendant' $null { $h[0..1] | % { [X]::Del($_) } }
Add-Type -AssemblyName System.Drawing
