$ErrorActionPreference = 'Continue'
Add-Type -AssemblyName System.Windows.Forms, System.Drawing
Add-Type @'
using System; using System.Text; using System.Collections.Generic; using System.Runtime.InteropServices;
public static class S {
  public delegate bool P(IntPtr h, IntPtr l); [StructLayout(LayoutKind.Sequential)] public struct R { public int L, T, Rr, Bb; }
  [DllImport("user32")] static extern bool EnumWindows(P p, IntPtr l); [DllImport("user32", CharSet=CharSet.Unicode)] static extern int GetClassName(IntPtr h, StringBuilder s, int n);
  [DllImport("user32", CharSet=CharSet.Unicode)] static extern int GetWindowText(IntPtr h, StringBuilder s, int n); [DllImport("user32")] static extern bool GetWindowRect(IntPtr h, out R r);
  [DllImport("user32")] static extern bool IsWindowVisible(IntPtr h); [DllImport("user32")] static extern uint GetWindowThreadProcessId(IntPtr h, out uint p); [DllImport("dwmapi")] static extern int DwmGetWindowAttribute(IntPtr h, int a, out int v, int s);
  [DllImport("user32", CharSet=CharSet.Unicode)] static extern IntPtr FindWindowEx(IntPtr p, IntPtr a, string c, string n);
  [DllImport("shell32")] public static extern int SHQueryUserNotificationState(out int s);
  static string D(IntPtr h) { var c = new StringBuilder(200); GetClassName(h, c, 200); var t = new StringBuilder(200); GetWindowText(h, t, 200); R r; GetWindowRect(h, out r); uint p; GetWindowThreadProcessId(h, out p); int k; DwmGetWindowAttribute(h, 14, out k, 4);
    return string.Format("{0} | {1} | {2} | vis={3} cloak={4} | {5},{6}-{7},{8}", System.Diagnostics.Process.GetProcessById((int)p).ProcessName, c, t, IsWindowVisible(h), k, r.L, r.T, r.Rr, r.Bb); }
  public static List<string> All() { var l = new List<string>(); IntPtr h = IntPtr.Zero; while ((h = FindWindowEx(IntPtr.Zero, h, "Windows.UI.Core.CoreWindow", null)) != IntPtr.Zero) l.Add("FW " + D(h)); return l; }
}
'@
function State { $s = 0; [void][S]::SHQueryUserNotificationState([ref]$s); "état notifications : $s" }
$cs = 'Software\Microsoft\Windows\CurrentVersion\CapabilityAccessManager\ConsentStore\userNotificationListener'
"--- autorisation"; foreach ($r in 'HKCU:', 'HKLM:') { "$r $((Get-ItemProperty "$r\$cs" -ErrorAction SilentlyContinue).Value)"; Get-ChildItem "$r\$cs" -ErrorAction SilentlyContinue | % { "   $($_.PSChildName) $($_.GetValue('Value'))" } }
Get-ChildItem 'HKLM:\SOFTWARE\Policies\Microsoft\Windows' -ErrorAction SilentlyContinue | % { "politique $($_.PSChildName)" }
State
$t = @'
[void][Windows.UI.Notifications.ToastNotificationManager, Windows.UI.Notifications, ContentType = WindowsRuntime]; [void][Windows.Data.Xml.Dom.XmlDocument, Windows.Data.Xml.Dom.XmlDocument, ContentType = WindowsRuntime]
[void][Windows.UI.Notifications.Management.UserNotificationListener, Windows.UI.Notifications.Management, ContentType = WindowsRuntime]
"acces : " + [Windows.UI.Notifications.Management.UserNotificationListener]::Current.GetAccessStatus()
$d = New-Object Windows.Data.Xml.Dom.XmlDocument; $d.LoadXml("<toast duration='long'><visual><binding template='ToastGeneric'><text>Camille</text><text>Bonjour</text></binding></visual></toast>")
$n = [Windows.UI.Notifications.ToastNotificationManager]::CreateToastNotifier('{1AC14E77-02E7-4E5D-B744-2EB1AE5198B7}\WindowsPowerShell\v1.0\powershell.exe'); "reglage : " + $n.Setting; $n.Show((New-Object Windows.UI.Notifications.ToastNotification $d))
'@
Set-Content "$env:TEMP\t.ps1" $t -Encoding UTF8
"--- 1. tel quel"; powershell -NoProfile -ExecutionPolicy Bypass -File "$env:TEMP\t.ps1"; Start-Sleep 3; [S]::All()
"--- 2. autorisé pour cette machine de test"
foreach ($r in 'HKCU:', 'HKLM:') { try { New-Item "$r\$cs" -Force | Out-Null; Set-ItemProperty "$r\$cs" Value Allow; New-Item "$r\$cs\NonPackaged" -Force | Out-Null; Set-ItemProperty "$r\$cs\NonPackaged" Value Allow } catch { "$r $_" } }
powershell -NoProfile -ExecutionPolicy Bypass -File "$env:TEMP\t.ps1"; Start-Sleep 3; [S]::All(); State
"--- 3. sans Ne pas déranger"
Add-Type @"
using System; using System.Runtime.InteropServices;
[ComImport, Guid("F53321FA-34F8-4B7F-B9A3-361877CB94CF")] class QHS { }
[ComImport, Guid("6BFF4732-81EC-4FFB-AE67-B6C1BC29631F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
interface IQHS { void Get([MarshalAs(UnmanagedType.LPWStr)] out string id); void Set([MarshalAs(UnmanagedType.LPWStr)] string id); }
public static class Q { public static string Get() { string s; ((IQHS)new QHS()).Get(out s); return s; } public static void Off() { ((IQHS)new QHS()).Set("Microsoft.QuietHoursProfile.Unrestricted"); } }
"@
try { "avant : " + [Q]::Get(); [Q]::Off(); "après : " + [Q]::Get() } catch { "$_" }
State; powershell -NoProfile -ExecutionPolicy Bypass -File "$env:TEMP\t.ps1"
foreach ($i in 1..4) { Start-Sleep 1; "t+$i"; [S]::All() }
Get-Process ShellExperienceHost, ShellHost, Widgets*, SearchHost, StartMenu* -ErrorAction SilentlyContinue | % { "$($_.ProcessName) $([int]($_.WorkingSet64 / 1MB)) Mo" }
$b = New-Object Drawing.Bitmap 1920, 1080; $g = [Drawing.Graphics]::FromImage($b); $g.CopyFromScreen(0, 0, 0, 0, $b.Size); $c = New-Object Drawing.Bitmap 560, 1080; $w = [Windows.Forms.Screen]::PrimaryScreen.Bounds; "écran $w"; [Drawing.Graphics]::FromImage($c).DrawImage($b, (560 - $w.Width), 0); $m = New-Object IO.MemoryStream; $c.Save($m, [Drawing.Imaging.ImageFormat]::Jpeg); "IMG sonde " + [Convert]::ToBase64String($m.ToArray())
"--- 4. barre"
$a = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced'
foreach ($k in 'TaskbarDa', 'ShowTaskViewButton') { "$k avant : $((Get-ItemProperty $a -ErrorAction SilentlyContinue).$k)"; try { Set-ItemProperty $a $k 0 -Type DWord -ErrorAction Stop; "  écrit" } catch { "  refusé : $_" } }
"recherche : $((Get-ItemProperty 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Search' -ErrorAction SilentlyContinue).SearchboxTaskbarMode)"
"UCPD : $((Get-Service UCPD -ErrorAction SilentlyContinue).Status)"; "admin : " + ([Security.Principal.WindowsPrincipal][Security.Principal.WindowsIdentity]::GetCurrent()).IsInRole('Administrators')
foreach ($r in 'HKCU:', 'HKLM:') { foreach ($k in 'Run', 'Run32', 'StartupFolder') { $q = Get-Item "$r\Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\$k" -ErrorAction SilentlyContinue; if ($q) { $q.Property | % { "$r $k $_ = " + [BitConverter]::ToString($q.GetValue($_)) } } }; (Get-Item "$r\Software\Microsoft\Windows\CurrentVersion\Run" -ErrorAction SilentlyContinue).Property | % { "$r Run : $_" } }
exit 0
