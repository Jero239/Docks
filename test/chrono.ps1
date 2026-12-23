$env:DOCKS_CHRONO = "$env:TEMP\chrono.txt"
Add-Type 'using System; using System.Runtime.InteropServices; public static class M { [DllImport("ntdll")] static extern int NtSetSystemInformation(int c, ref int v, int n); [DllImport("ntdll")] static extern int RtlAdjustPrivilege(int p, bool on, bool th, out bool old); [DllImport("psapi")] static extern bool EmptyWorkingSet(IntPtr h);
 public static string Purge() { bool o; RtlAdjustPrivilege(13, true, false, out o); RtlAdjustPrivilege(5, true, false, out o); int a = 2, b = 3, c = 4; int x = NtSetSystemInformation(80, ref a, 4), y = NtSetSystemInformation(80, ref b, 4), z = NtSetSystemInformation(80, ref c, 4); return x + " " + y + " " + z; } }'
function Lancer($titre, $exe, $froid) { Remove-Item $env:DOCKS_CHRONO -ErrorAction SilentlyContinue; $v = if ($froid) { [M]::Purge(); Start-Sleep 1 }; Start-Process $exe; $n = 0; while (-not (Test-Path $env:DOCKS_CHRONO) -and $n++ -lt 180) { Start-Sleep -Milliseconds 250 }; Start-Sleep 4; Stop-Process -Name Docks -ErrorAction SilentlyContinue; Start-Sleep 1; "RES $titre : $(Get-Content $env:DOCKS_CHRONO -Encoding UTF8 -ErrorAction SilentlyContinue) [$v]" }
$new = "$pwd\src\bin\Release\net48\Docks.exe"; $old = "$pwd\avant\src\bin\Release\net48\Docks.exe"
Lancer 'neuf' $new; Lancer 'ancien' $old
1..3 | % { Lancer "ancien à froid $_" $old $true; Lancer "nouveau à froid $_" $new $true }
