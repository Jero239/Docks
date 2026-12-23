$env:DOCKS_CHRONO = "$env:TEMP\chrono.txt"; $exe = "$pwd\src\bin\Release\net48\Docks.exe"
function Lancer($titre) { Remove-Item $env:DOCKS_CHRONO -ErrorAction SilentlyContinue; Start-Process $exe; Start-Sleep 7; Stop-Process -Name Docks; Start-Sleep 1; "RES $titre : $(Get-Content $env:DOCKS_CHRONO -Encoding UTF8)" }
Lancer 'première fois'; 1..4 | % { Lancer "à chaud $_" }
# Comme à l'ouverture de session : tous les processeurs occupés
$n = [Environment]::ProcessorCount; $j = 1..$n | % { Start-Process pwsh -PassThru -WindowStyle Hidden -ArgumentList '-NoProfile', '-Command', 'while ($true) { }' }; Start-Sleep 3
# Mesure après allègement
1..3 | % { Lancer "PC occupé ($n) $_" }; $j | Stop-Process
