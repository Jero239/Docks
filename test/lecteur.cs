// Un faux lecteur de musique, pour les essais : il annonce un titre à Windows et note les boutons reçus.
using System; using System.IO; using System.Threading; using Windows.Foundation; using Windows.Media; using Windows.Media.Playback; using Windows.Storage; using Windows.Storage.Streams;
static class Lecteur
{
    [MTAThread] static void Main(string[] a)
    {
        var m = new MediaPlayer(); m.CommandManager.IsEnabled = false; var s = m.SystemMediaTransportControls; string pause = a[1], dit = a[2];
        s.IsEnabled = s.IsPlayEnabled = s.IsPauseEnabled = s.IsNextEnabled = s.IsPreviousEnabled = true; s.PlaybackStatus = MediaPlaybackStatus.Playing;
        s.ButtonPressed += (x, e) => { if (e.Button == SystemMediaTransportControlsButton.Pause) s.PlaybackStatus = MediaPlaybackStatus.Paused; if (e.Button == SystemMediaTransportControlsButton.Play) s.PlaybackStatus = MediaPlaybackStatus.Playing; File.AppendAllText(dit, e.Button + " "); };
        var u = s.DisplayUpdater; u.Type = MediaPlaybackType.Music; u.MusicProperties.Title = "Un titre de chanson assez long"; u.MusicProperties.Artist = "Une artiste"; u.Update();
        var f = StorageFile.GetFileFromPathAsync(a[0]); while (f.Status == AsyncStatus.Started) Thread.Sleep(20); u.Thumbnail = RandomAccessStreamReference.CreateFromFile(f.GetResults()); u.Update();
        for (int i = 0; i < 6000; i++) { if (File.Exists(pause)) s.PlaybackStatus = MediaPlaybackStatus.Paused; Thread.Sleep(100); }
    }
}
