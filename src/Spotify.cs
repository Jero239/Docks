using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Net.Sockets;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Docks
{
    /// <summary>Un titre de la liste : déjà passé, ou à venir.</summary>
    class Tune
    {
        public string Title, Artist; public ImageSource Art;
        public bool Is(string title, string artist) => string.Equals(Title, title, StringComparison.OrdinalIgnoreCase) && (string.Equals(Artist, artist, StringComparison.OrdinalIgnoreCase) || (artist ?? "").IndexOf(Artist ?? "", StringComparison.OrdinalIgnoreCase) >= 0 || (Artist ?? "").IndexOf(artist ?? "", StringComparison.OrdinalIgnoreCase) >= 0);
    }

    /// <summary>Les titres passés depuis que le dock est ouvert, quel que soit le lecteur. Rien n'est enregistré.</summary>
    static class Played
    {
        static readonly List<Tune> all = new List<Tune>();
        public static void Note(Track t)
        {
            if (t.Artist == "" && (!t.Title.Any(char.IsLetterOrDigit) || t.App?.IndexOf("Spotify", StringComparison.OrdinalIgnoreCase) >= 0)) return; // une pub, pas un titre
            var last = all.LastOrDefault(); if (last != null && last.Title == t.Title && last.Artist == t.Artist) { last.Art = t.Art ?? last.Art; return; }
            all.RemoveAll(x => x.Title == t.Title && x.Artist == t.Artist); all.Add(new Tune { Title = t.Title, Artist = t.Artist, Art = t.Art }); if (all.Count > 30) all.RemoveAt(0);
        }
        /// <summary>Ceux d'avant, du plus ancien au plus récent ; complétés par ceux que Spotify a retenus.</summary>
        public static List<Tune> Before(Track now, int most, List<Tune> told)
        {
            var mine = all.Where(x => now == null || !(x.Title == now.Title && x.Artist == now.Artist)).ToList(); var r = mine.Skip(Math.Max(0, mine.Count - most)).ToList();
            foreach (var t in told ?? new List<Tune>()) if (r.Count < most && !r.Any(x => x.Is(t.Title, t.Artist)) && (now == null || !t.Is(now.Title, now.Artist))) r.Insert(0, t); return r;
        }
    }

    /// <summary>
    /// Les prochains titres : Windows ne les donne pas, seul Spotify les connaît. On relie son compte une fois, avec sa propre « application » créée sur le site de Spotify (elle demande un compte Premium).
    /// Le dock ne peut que lire : ce qui joue, ce qui vient et ce qui vient de passer. L'accès est chiffré par Windows, pour ce PC seulement.
    /// </summary>
    static class Spotify
    {
        /// <summary>L'adresse de retour à donner à Spotify, mot pour mot.</summary>
        public const string Return = "http://127.0.0.1:8976/"; const string Scope = "user-read-playback-state user-read-currently-playing user-read-recently-played";
        public const string Site = "https://developer.spotify.com/dashboard";
        // Remplacés pendant les essais.
        static readonly string fake = Environment.GetEnvironmentVariable("DOCKS_SPOTIFY"), door = fake ?? "https://accounts.spotify.com", api = fake ?? "https://api.spotify.com";
        static readonly string File_ = Path.Combine(Log.Dir, "spotify.bin"); static readonly HttpClient web = new HttpClient { Timeout = TimeSpan.FromSeconds(12) }; static readonly SemaphoreSlim one = new SemaphoreSlim(1, 1);
        static string access, keep; static DateTime until, wait; static TcpListener waiting;
        static Settings S => Settings.Current;
        public static bool Trial => fake != null;
        public static bool Linked => !string.IsNullOrEmpty(S.SpotifyId) && File.Exists(File_);
        /// <summary>Ce qui ne va pas, pour les Réglages ; null si tout va bien.</summary>
        public static string Trouble { get; private set; }

        [DataContract] class Pass { [DataMember(Name = "access_token")] public string Access = null; [DataMember(Name = "refresh_token")] public string Refresh = null; [DataMember(Name = "expires_in")] public int Life = 0; }
        [DataContract] class Pic { [DataMember(Name = "url")] public string Url = null; [DataMember(Name = "width")] public int? Width = null; }
        [DataContract] class Who { [DataMember(Name = "name")] public string Name = null; }
        [DataContract] class Record { [DataMember(Name = "images")] public Pic[] Images = null; }
        [DataContract] class Item { [DataMember(Name = "name")] public string Name = null; [DataMember(Name = "artists")] public Who[] Artists = null; [DataMember(Name = "album")] public Record Album = null; [DataMember(Name = "images")] public Pic[] Images = null; [DataMember(Name = "show")] public Who Show = null; }
        [DataContract] class Line { [DataMember(Name = "queue")] public Item[] Queue = null; }
        [DataContract] class Past { [DataMember(Name = "track")] public Item Track = null; }
        [DataContract] class Log_ { [DataMember(Name = "items")] public Past[] Items = null; }
        static T Read<T>(byte[] b) { using (var m = new MemoryStream(b)) return (T)new DataContractJsonSerializer(typeof(T)).ReadObject(m); }

        // ------------------------------------------------------------------ Relier le compte

        static string Url64(byte[] b) => Convert.ToBase64String(b).TrimEnd('=').Replace('+', '-').Replace('/', '_');
        static string Random(int n) { var b = new byte[n]; using (var r = RandomNumberGenerator.Create()) r.GetBytes(b); return Url64(b); }
        public static bool Waiting => waiting != null;
        /// <summary>Ouvre la page de Spotify et attend sa réponse. Rend null si c'est relié, sinon ce qui n'a pas marché.</summary>
        public static async Task<string> Link(string id)
        {
            id = (id ?? "").Trim(); if (!Regex.IsMatch(id, "^[0-9a-zA-Z]{20,64}$")) return "Identifiant incorrect"; waiting?.Stop();
            var l = new TcpListener(IPAddress.Loopback, new Uri(Return).Port); try { l.Start(); } catch (SocketException e) { Log.Write("Relier Spotify", e); return "Port 8976 déjà utilisé"; } waiting = l;
            try
            {
                string secret = Random(64), state = Random(16); string check; using (var h = SHA256.Create()) check = Url64(h.ComputeHash(Encoding.ASCII.GetBytes(secret)));
                Shell.Open(door + "/authorize?response_type=code&client_id=" + id + "&scope=" + Uri.EscapeDataString(Scope) + "&redirect_uri=" + Uri.EscapeDataString(Return) + "&code_challenge_method=S256&code_challenge=" + check + "&state=" + state);
                var answer = Answer(l, state); if (await Task.WhenAny(answer, Task.Delay(TimeSpan.FromMinutes(4))) != answer) { l.Stop(); return "Pas de réponse de Spotify"; } var code = await answer; if (code == null) return waiting == l ? "Refusé par Spotify" : null;
                var p = await Ask(new Dictionary<string, string> { ["client_id"] = id, ["grant_type"] = "authorization_code", ["code"] = code, ["redirect_uri"] = Return, ["code_verifier"] = secret }); if (p == null) return "Refusé par Spotify";
                S.SpotifyId = id; Settings.Save(); Hold(p); Trouble = null; wait = DateTime.MinValue; await Next(); return Trouble;
            }
            catch (Exception e) when (e is HttpRequestException || e is TaskCanceledException || e is IOException) { Log.Write("Relier Spotify", e); return "Spotify injoignable"; }
            finally { l.Stop(); if (waiting == l) waiting = null; }
        }
        /// <summary>Le navigateur revient avec un code. Une autre page qui frapperait à la porte n'a pas le bon « state » : elle est ignorée.</summary>
        static async Task<string> Answer(TcpListener l, string state)
        {
            while (true)
            {
                TcpClient c; try { c = await l.AcceptTcpClientAsync(); } catch (Exception e) when (e is ObjectDisposedException || e is SocketException || e is InvalidOperationException) { return null; }
                using (c)
                    try
                    {
                        c.ReceiveTimeout = c.SendTimeout = 4000; var s = c.GetStream(); var b = new byte[8192]; int n = 0; var late = Task.Delay(4000);
                        while (n < b.Length && Encoding.ASCII.GetString(b, 0, n).IndexOf("\r\n", StringComparison.Ordinal) < 0) { var r = s.ReadAsync(b, n, b.Length - n); if (await Task.WhenAny(r, late) != r) break; int k = await r; if (k == 0) break; n += k; }
                        var m = Regex.Match(Encoding.ASCII.GetString(b, 0, n), @"^GET /\?(\S*) HTTP"); var q = m.Groups[1].Value.Split('&').Select(x => x.Split(new[] { '=' }, 2)).Where(x => x.Length == 2).GroupBy(x => x[0]).ToDictionary(g => g.Key, g => Uri.UnescapeDataString(g.First()[1]));
                        bool mine = m.Success && q.TryGetValue("state", out var st) && st == state; q.TryGetValue("code", out var code);
                        var page = Encoding.UTF8.GetBytes("<!doctype html><meta charset=utf-8><title>Docks</title><body style=\"font:600 22px 'Segoe UI',sans-serif;display:grid;place-items:center;height:90vh;margin:0;color-scheme:light dark\">" + (!mine ? "Page inconnue" : code != null ? "C’est relié. Tu peux fermer cette page." : "Spotify n’a pas été relié."));
                        var head = Encoding.ASCII.GetBytes((mine ? "HTTP/1.1 200 OK" : "HTTP/1.1 404 Not Found") + "\r\nContent-Type: text/html; charset=utf-8\r\nReferrer-Policy: no-referrer\r\nConnection: close\r\nContent-Length: " + page.Length + "\r\n\r\n"); await s.WriteAsync(head, 0, head.Length); await s.WriteAsync(page, 0, page.Length); if (mine) return code;
                    }
                    catch (Exception e) when (e is IOException || e is SocketException || e is ObjectDisposedException) { }
            }
        }
        public static void Unlink() { waiting?.Stop(); waiting = null; access = keep = null; Trouble = null; S.SpotifyId = null; Settings.Save(); try { File.Delete(File_); } catch (Exception e) { Log.Write("Spotify", e); } }

        // ------------------------------------------------------------------ L'accès, renouvelé toutes les heures

        static void Hold(Pass p)
        {
            access = p.Access; until = DateTime.UtcNow.AddSeconds(Math.Max(60, p.Life) - 40); if (string.IsNullOrEmpty(p.Refresh) || p.Refresh == keep) return; keep = p.Refresh;
            try { Directory.CreateDirectory(Log.Dir); File.WriteAllBytes(File_, ProtectedData.Protect(Encoding.UTF8.GetBytes(keep), null, DataProtectionScope.CurrentUser)); } catch (Exception e) { Log.Write("Spotify", e); }
        }
        /// <summary>Null : refusé.</summary>
        static async Task<Pass> Ask(Dictionary<string, string> what)
        {
            using (var r = await web.PostAsync(door + "/api/token", new FormUrlEncodedContent(what))) { if ((int)r.StatusCode >= 500) throw new HttpRequestException("Spotify : " + (int)r.StatusCode); if (!r.IsSuccessStatusCode) return null; var p = Read<Pass>(await r.Content.ReadAsByteArrayAsync()); return string.IsNullOrEmpty(p?.Access) ? null : p; }
        }
        static async Task<bool> Enter()
        {
            if (access != null && DateTime.UtcNow < until) return true; if (!Linked) return false;
            await one.WaitAsync();
            try
            {
                if (access != null && DateTime.UtcNow < until) return true; if (keep == null) keep = Encoding.UTF8.GetString(ProtectedData.Unprotect(File.ReadAllBytes(File_), null, DataProtectionScope.CurrentUser));
                var p = await Ask(new Dictionary<string, string> { ["client_id"] = S.SpotifyId, ["grant_type"] = "refresh_token", ["refresh_token"] = keep }); if (p == null) { Trouble = "À relier de nouveau"; wait = DateTime.UtcNow.AddMinutes(10); return false; }
                Hold(p); return true;
            }
            finally { one.Release(); }
        }
        static async Task<T> Get<T>(string path) where T : class
        {
            if (DateTime.UtcNow < wait) return null;
            try
            {
                for (int turn = 0; turn < 2; turn++)
                {
                    if (!await Enter()) return null; var q = new HttpRequestMessage(HttpMethod.Get, api + path); q.Headers.Authorization = new AuthenticationHeaderValue("Bearer", access);
                    using (var r = await web.SendAsync(q))
                    {
                        if (r.StatusCode == HttpStatusCode.Unauthorized) { access = null; continue; }
                        if ((int)r.StatusCode == 429) { wait = DateTime.UtcNow + (r.Headers.RetryAfter?.Delta ?? TimeSpan.FromSeconds(30)); return null; }
                        if (r.StatusCode == HttpStatusCode.Forbidden) { Trouble = "Refusé : il faut un compte Premium"; wait = DateTime.UtcNow.AddMinutes(10); return null; }
                        if (r.StatusCode != HttpStatusCode.OK) return null; Trouble = null; return Read<T>(await r.Content.ReadAsByteArrayAsync()); // « 204 » : rien ne joue
                    }
                }
            }
            catch (Exception e) when (e is HttpRequestException || e is TaskCanceledException || e is SerializationException || e is CryptographicException || e is IOException) { if (wait < DateTime.UtcNow) { Log.Write("Spotify", e); wait = DateTime.UtcNow.AddSeconds(30); } }
            return null;
        }

        // ------------------------------------------------------------------ Ce qui vient, ce qui vient de passer

        /// <summary>Null si Spotify n'a pas répondu.</summary>
        public static async Task<List<Tune>> Next(int most = 6) { var l = await Get<Line>("/v1/me/player/queue"); return l?.Queue == null ? null : await All(l.Queue.Take(most)); }
        /// <summary>Du plus récent au plus ancien.</summary>
        public static async Task<List<Tune>> Recent(int most = 6) { var l = await Get<Log_>("/v1/me/player/recently-played?limit=" + most); return l?.Items == null ? null : await All(l.Items.Select(i => i.Track)); }
        static async Task<List<Tune>> All(IEnumerable<Item> items) => (await Task.WhenAll(items.Where(i => !string.IsNullOrEmpty(i?.Name)).Select(async i => new Tune { Title = i.Name, Artist = i.Artists != null ? string.Join(", ", i.Artists.Select(a => a.Name)) : i.Show?.Name ?? "", Art = await Picture((i.Album?.Images ?? i.Images ?? new Pic[0]).OrderBy(p => Math.Abs((p.Width ?? 640) - 200)).FirstOrDefault()?.Url) }))).ToList();

        static readonly Dictionary<string, ImageSource> pics = new Dictionary<string, ImageSource>();
        static async Task<ImageSource> Picture(string url)
        {
            if (url == null || fake == null && !url.StartsWith("https://", StringComparison.Ordinal)) return null; if (pics.TryGetValue(url, out var had)) return had;
            try { var b = await web.GetByteArrayAsync(url); var i = new BitmapImage(); i.BeginInit(); i.CacheOption = BitmapCacheOption.OnLoad; i.DecodePixelWidth = 128; i.StreamSource = new MemoryStream(b); i.EndInit(); i.Freeze(); if (pics.Count > 60) pics.Clear(); return pics[url] = i; }
            catch (Exception) { return null; } // sans pochette, le titre suffit
        }
    }
}
