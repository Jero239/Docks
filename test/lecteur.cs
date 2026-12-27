// Un faux lecteur de musique, pour les essais : il annonce un titre à Windows et note les boutons reçus.
// Avec un quatrième fichier (« titre|artiste|secondes »), il avance dans le titre, qu'on peut changer en route, et note où il en est dans un cinquième.
using System; using System.IO; using System.Threading; using Windows.Foundation; using Windows.Media; using Windows.Media.Playback; using Windows.Storage; using Windows.Storage.Streams;
static class Lecteur
{
    [MTAThread] static void Main(string[] a)
    {
        if (a.Length == 0) { System.Windows.Forms.Application.Run(new System.Windows.Forms.Form { Text = "Fenêtre du lecteur", Width = 520, Height = 320 }); return; } // lancé sans rien, comme par le bouton « Ouvrir » des paroles
        var m = new MediaPlayer(); m.CommandManager.IsEnabled = false; var s = m.SystemMediaTransportControls; string pause = a[1], dit = a[2];
        s.IsEnabled = s.IsPlayEnabled = s.IsPauseEnabled = s.IsNextEnabled = s.IsPreviousEnabled = true; s.PlaybackStatus = MediaPlaybackStatus.Playing;
        s.ButtonPressed += (x, e) => { if (e.Button == SystemMediaTransportControlsButton.Pause) s.PlaybackStatus = MediaPlaybackStatus.Paused; if (e.Button == SystemMediaTransportControlsButton.Play) s.PlaybackStatus = MediaPlaybackStatus.Playing; File.AppendAllText(dit, e.Button + " "); };
        var u = s.DisplayUpdater; u.Type = MediaPlaybackType.Music; u.MusicProperties.Title = "Un titre de chanson assez long"; u.MusicProperties.Artist = "Une artiste"; u.Update();
        var f = StorageFile.GetFileFromPathAsync(a[0]); while (f.Status == AsyncStatus.Started) Thread.Sleep(20); u.Thumbnail = RandomAccessStreamReference.CreateFromFile(f.GetResults()); u.Update();
        if (a.Length > 4)
        {
            // Comme un vrai lecteur, il ne dit où il en est que toutes les 4 s, et à chaque changement.
            var w = new System.Diagnostics.Stopwatch(); double from = 0, end = 0, told = -9; string was = ""; object gate = new object(); Func<double> at = () => Math.Min(end, from + w.Elapsed.TotalSeconds);
            Action tell = () => { s.UpdateTimelineProperties(new SystemMediaTransportControlsTimelineProperties { StartTime = TimeSpan.Zero, MinSeekTime = TimeSpan.Zero, EndTime = TimeSpan.FromSeconds(end), MaxSeekTime = TimeSpan.FromSeconds(end), Position = TimeSpan.FromSeconds(at()) }); told = at(); };
            s.PlaybackPositionChangeRequested += (x, e) => { lock (gate) { from = e.RequestedPlaybackPosition.TotalSeconds; if (w.IsRunning) w.Restart(); else w.Reset(); tell(); } };
            for (int i = 0; i < 12000; i++)
            {
                lock (gate)
                {
                    string t = was; try { t = File.ReadAllText(a[3]).Trim(); } catch (IOException) { }
                    if (t != was && t.Split('|').Length == 3) { was = t; var x = t.Split('|'); u.MusicProperties.Title = x[0]; u.MusicProperties.Artist = x[1]; u.Update(); from = 0; end = double.Parse(x[2]); w.Restart(); tell(); }
                    if (File.Exists(pause)) s.PlaybackStatus = MediaPlaybackStatus.Paused;
                    bool plays = s.PlaybackStatus == MediaPlaybackStatus.Playing; if (plays != w.IsRunning) { if (plays) w.Start(); else w.Stop(); tell(); } if (Math.Abs(at() - told) > 4) tell();
                    try { File.WriteAllText(a[4], at().ToString("0.00", System.Globalization.CultureInfo.InvariantCulture)); } catch (IOException) { }
                }
                Thread.Sleep(50);
            }
            GC.KeepAlive(m); return; // sans cela, la mémoire du lecteur est reprise en route
        }
        for (int i = 0; i < 6000; i++) { if (File.Exists(pause)) s.PlaybackStatus = MediaPlaybackStatus.Paused; Thread.Sleep(100); }
    }
}
