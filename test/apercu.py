import re
def sub(p,a,b):
    s=open(p,encoding='utf8').read().replace('\r\n','\n'); assert s.count(a)==1,(p,a); open(p,'w',encoding='utf8').write(s.replace(a,b))
sub('src/SystemControls.cs','Read() => Task.Run(async () =>\n        {','Read() => Task.Run(async () =>\n        { if (gate != null) return new List<Screen_> { new Screen_ { Name="DELL AW2523HF", Max=100, Value=75, Write=v=>{} }, new Screen_ { Name="AG276QZD2", Max=100, Value=90, Write=v=>{} } };')
sub('src/Audio.cs','get => Try(() => { Endpoint(Render).GetMasterVolumeLevelScalar(out var v); return v; }, -1f);','get => .62f;')
sub('src/Audio.cs','HasMic => Try(() => Endpoint(Capture) != null, false);','HasMic => true;')
sub('src/Audio.cs','List<AudioDevice> Outputs()\n        {','List<AudioDevice> Outputs()\n        { if (devices != null) return new List<AudioDevice> { new AudioDevice{Id="a",Name=ShortName("AG276QZD2 (NVIDIA High Definition Audio)"),Glyph="\\uE7F4"}, new AudioDevice{Id="b",Name=ShortName("Sortie numérique (Realtek(R) Audio)"),Glyph="\\uE7F5"}, new AudioDevice{Id="c",Name=ShortName("Haut-parleurs (2- Razer BlackShark V2 Pro 2.4)"),Glyph="\\uE7F6",Default=true}, new AudioDevice{Id="d",Name=ShortName("DELL AW2523HF (NVIDIA High Definition Audio)"),Glyph="\\uE7F4"} };')
sub('src/Audio.cs','List<AppSound> Apps()\n        {','List<AppSound> Apps()\n        { if (devices != null) return new List<AppSound> { new AppSound{Exe=@"C:\\Windows\\explorer.exe",Volume=1}, new AppSound{Exe=@"C:\\Program Files (x86)\\Microsoft\\Edge\\Application\\msedge.exe",Volume=.5f}, new AppSound{Exe=@"C:\\Windows\\System32\\notepad.exe",Volume=.05f,Muted=true} };')
sub('src/Perf.cs','GpuTemp = engines','GpuTemp = 42; var _t = engines')
p='test/ui.ps1'; s=open(p,encoding='utf8').read().replace('\r\n','\n'); i=s.index('# 1. Panneau Paramètres')
s=s[:i]+'''Click-Tile 'settings'; Start-Sleep 14; [U]::SetCursorPos(300, 500) | Out-Null; Start-Sleep 1; Shot 'a1-ferme'
Click-Tile 'cc-mixer'; [U]::SetCursorPos(300, 500) | Out-Null; Start-Sleep 2; Shot 'a2-ouvert'; Click-Tile 'cc-dark'; [U]::SetCursorPos(300, 500) | Out-Null; Start-Sleep 2; Shot 'a3-clair'
if (Test-Path "$env:APPDATA\\Docks\\docks.log") { Get-Content "$env:APPDATA\\Docks\\docks.log" }
exit 0
}
'''
open(p,'w',encoding='utf-8-sig').write(s)
