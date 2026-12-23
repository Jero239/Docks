import re
def sub(p,a,b):
    s=open(p,encoding='utf8').read().replace('\r\n','\n'); assert s.count(a)==1,(p,a); open(p,'w',encoding='utf8').write(s.replace(a,b))
sub('src/SystemControls.cs','Read() => Task.Run(async () =>\n        {','Read() => Task.Run(async () =>\n        { if (gate != null) return new List<Screen_> { new Screen_ { Name="DELL AW2523HF", Max=100, Value=75, Write=v=>{} }, new Screen_ { Name="AG276QZD2", Max=100, Value=90, Write=v=>{} } };')
sub('src/Audio.cs','get => Try(() => { Endpoint(Render).GetMasterVolumeLevelScalar(out var v); return v; }, -1f);','get => .62f;')
sub('src/Audio.cs','HasMic => Try(() => Endpoint(Capture) != null, false);','HasMic => true;')
sub('src/Audio.cs','List<AudioDevice> Outputs()\n        {','List<AudioDevice> Outputs()\n        { if (devices != null) return new List<AudioDevice> { new AudioDevice{Id="0",Name="1 - C27F390",Glyph="\\uE7F5",Default=Cur=="0"}, new AudioDevice{Id="1",Name="2 - Philips FTV",Glyph="\\uE7F5",Default=Cur=="1"}, new AudioDevice{Id="2",Name="Steam Streaming Microphone",Glyph="\\uE7F5",Default=Cur=="2"}, new AudioDevice{Id="3",Name="HM",Glyph="\\uE7F5",Default=Cur=="3"}, new AudioDevice{Id="4",Name="Voicemeeter AUX Input",Glyph="\\uE7F5",Default=Cur=="4"}, new AudioDevice{Id="5",Name="Voicemeeter In 1",Glyph="\\uE7F5",Default=Cur=="5"}, new AudioDevice{Id="6",Name="Voicemeeter In 2",Glyph="\\uE7F5",Default=Cur=="6"}, new AudioDevice{Id="7",Name="Steam Streaming Speakers",Glyph="\\uE7F5",Default=Cur=="7"}, new AudioDevice{Id="8",Name="Voicemeeter In 4",Glyph="\\uE7F5",Default=Cur=="8"}, new AudioDevice{Id="9",Name="Voicemeeter In 5",Glyph="\\uE7F5",Default=Cur=="9"}, new AudioDevice{Id="10",Name="Voicemeeter Input",Glyph="\\uE7F5",Default=Cur=="10"}, new AudioDevice{Id="11",Name="Voicemeeter In 3",Glyph="\\uE7F5",Default=Cur=="11"}, new AudioDevice{Id="12",Name="Voicemeeter VAIO3 Input",Glyph="\\uE7F5",Default=Cur=="12"} }; }  public static string Cur = "4"; static List<AudioDevice> Unused() {')
sub('src/Audio.cs','List<AppSound> Apps()\n        {','List<AppSound> Apps()\n        { if (devices != null) return new List<AppSound> { new AppSound{Exe=@"C:\\Windows\\explorer.exe",Volume=1}, new AppSound{Exe=@"C:\\Program Files (x86)\\Microsoft\\Edge\\Application\\msedge.exe",Volume=.5f}, new AppSound{Exe=@"C:\\Windows\\System32\\notepad.exe",Volume=.05f,Muted=true} };')
sub('src/Audio.cs','SetOutput(string id)\n        {','SetOutput(string id)\n        { Cur = id; if (devices != null) return;')
sub('src/Perf.cs','GpuTemp = engines','GpuTemp = 42; var _t = engines')
p='test/ui.ps1'; s=open(p,encoding='utf8').read().replace('\r\n','\n'); i=s.index('# 1. Panneau Paramètres')
s=s[:i]+'''Click-Tile 'settings'; Start-Sleep 14; [U]::SetCursorPos(300, 500) | Out-Null; Start-Sleep 1; Shot 'a1-ferme'
Click-Tile 'cc-outs'; [U]::SetCursorPos(300, 500) | Out-Null; Start-Sleep 2; Shot 'a2-ouvert'
$c2 = New-Object Windows.Automation.PropertyCondition $A::NameProperty, 'Voicemeeter In 2'
foreach ($w in $A::RootElement.FindAll($T::Children, $c1)) { $e = $w.FindFirst($T::Descendants, $c2); if ($e) { $c = Center $e; Click-At $c[0] $c[1] } }
[U]::SetCursorPos(300, 500) | Out-Null; Start-Sleep 2; Shot 'a3-choisi'; Check 'choix puis repli' ((Tile 'cc-outs').Current.Name -eq 'Sortie du son : Voicemeeter In 2')
if (Test-Path "$env:APPDATA\\Docks\\docks.log") { Get-Content "$env:APPDATA\\Docks\\docks.log" }
exit 0
}
'''
open(p,'w',encoding='utf-8-sig').write(s)
