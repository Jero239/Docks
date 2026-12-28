using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;

namespace Docks
{
    /// <summary>Des fichiers que le téléphone propose, puis leur arrivée.</summary>
    class Offer
    {
        public string Id, Who; public (string name, long size)[] Files; public byte[] Picture; public string[] Paths; public string Folder /*accepté : où les poser*/;
        public long Done; public long Total => Files.Sum(f => f.size); public int Kept => Paths.Count(p => p != null); public volatile bool Failed, Stop; public DateTime Last = DateTime.UtcNow;
        /// <summary>Rempli par la réponse : « oui », « non », « jeu » ou « attente ».</summary>
        public string Answer; public readonly ManualResetEventSlim Said = new ManualResetEventSlim();
        public void Reply(string answer) { if (Answer != null) return; Answer = answer; Said.Set(); }
    }

    /// <summary>
    /// La page que le téléphone ouvre avec le QR code : elle envoie des fichiers au PC et prend ceux qu'il propose.
    /// Seul un appareil du réseau de la maison qui connaît l'adresse secrète est servi, et rien n'est enregistré sans un « Accepter » sur le PC.
    /// </summary>
    class PhoneServer
    {
        const int Head = 16 * 1024, Body = 400 * 1024, Most = 16 /*connexions à la fois*/; const string Partial = ".docks-en-cours";
        readonly TcpListener door; readonly string secret, page; int busy; volatile bool closed; readonly Dictionary<string, Offer> offers = new Dictionary<string, Offer>();
        public int Port => ((IPEndPoint)door.LocalEndpoint).Port;
        /// <summary>Appelés hors du fil d'affichage.</summary>
        public Action<Offer> Asked, Moved, Ended; public Action Seen; public Action<string, Exception> Fail = (a, b) => { };
        public string Host = "PC";
        /// <summary>Ce que le PC propose au téléphone, et leur image.</summary>
        public Func<List<(string id, string path)>> Shared = () => new List<(string, string)>(); public Func<string, byte[]> Picture = p => null; public Action<string> Taken;

        public PhoneServer(int port, string secret, string page) { this.secret = secret; this.page = page; door = new TcpListener(IPAddress.Any, port); door.Start(); new Thread(Wait) { IsBackground = true, Name = "Téléphone" }.Start(); }
        public void Close() { closed = true; door.Stop(); lock (offers) foreach (var o in offers.Values) { o.Stop = true; o.Reply("non"); } }

        void Wait()
        {
            while (!closed)
                try
                {
                    var c = door.AcceptTcpClient(); if (!Home(((IPEndPoint)c.Client.RemoteEndPoint).Address) || Interlocked.Increment(ref busy) > Most) { if (Home(((IPEndPoint)c.Client.RemoteEndPoint).Address)) Interlocked.Decrement(ref busy); c.Close(); continue; }
                    new Thread(() => { try { using (c) Serve(c); } catch (Exception e) when (e is IOException || e is SocketException || e is ObjectDisposedException) { /* parti en route */ } catch (Exception e) { Fail("Téléphone", e); } finally { Interlocked.Decrement(ref busy); } }) { IsBackground = true, Name = "Téléphone, une demande" }.Start();
                }
                catch (Exception e) when (e is SocketException || e is ObjectDisposedException || e is InvalidOperationException) { if (!closed) Thread.Sleep(200); }
        }
        /// <summary>Une adresse d'un réseau privé, ou ce PC.</summary>
        public static bool Home(IPAddress a) { var b = a.GetAddressBytes(); return b.Length == 4 && (b[0] == 10 || b[0] == 127 || b[0] == 192 && b[1] == 168 || b[0] == 172 && b[1] >= 16 && b[1] < 32 || b[0] == 169 && b[1] == 254); }

        // ------------------------------------------------------------------ Une demande

        class Ask { public string Verb, Path; public long Length = -1; public Stream From; public byte[] Early; public int Used; public int Read(byte[] b, int at, int n) { if (Used < Early.Length) { n = Math.Min(n, Early.Length - Used); Array.Copy(Early, Used, b, at, n); Used += n; return n; } return From.Read(b, at, n); } }

        static Ask Listen(Stream s)
        {
            var b = new byte[Head]; int n = 0, end = -1;
            while (end < 0) { if (n == b.Length) return null; int k = s.Read(b, n, b.Length - n); if (k <= 0) return null; n += k; for (int i = Math.Max(3, n - k); i < n; i++) if (b[i] == 10 && b[i - 1] == 13 && b[i - 2] == 10 && b[i - 3] == 13) { end = i + 1; break; } }
            var lines = Encoding.ASCII.GetString(b, 0, end).Split(new[] { "\r\n" }, StringSplitOptions.None); var first = lines[0].Split(' '); if (first.Length != 3) return null;
            var a = new Ask { Verb = first[0], Path = first[1].Split('?')[0], From = s, Early = b.Skip(end).Take(n - end).ToArray() };
            foreach (var l in lines.Skip(1)) { int i = l.IndexOf(':'); if (i > 0 && l.Substring(0, i).Trim().Equals("Content-Length", StringComparison.OrdinalIgnoreCase) && long.TryParse(l.Substring(i + 1).Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out var k)) a.Length = k; }
            return a;
        }

        void Serve(TcpClient c)
        {
            c.ReceiveTimeout = c.SendTimeout = 30000; c.NoDelay = true; var s = c.GetStream(); var a = Listen(s); if (a == null) return;
            var way = a.Path.Trim('/').Split('/'); if (!Same(way[0], secret)) { Say(s, 404, "text/plain", "Introuvable"); return; }
            Seen?.Invoke(); var what = way.Length > 1 ? way[1] : "";
            if (a.Verb == "GET" && what == "") { if (!a.Path.EndsWith("/")) Say(s, 302, null, "", "Location: /" + secret + "/\r\n"); else Say(s, 200, "text/html; charset=utf-8", page.Replace("@PC@", WebUtility.HtmlEncode(Host))); }
            else if (a.Verb == "GET" && what == "list") Say(s, 200, "application/json; charset=utf-8", "[" + string.Join(",", Shared().Select(f => $"{{\"id\":\"{f.id}\",\"name\":{Quote(Path.GetFileName(f.path))},\"size\":{Size(f.path)}}}")) + "]");
            else if (a.Verb == "GET" && (what == "file" || what == "pic") && way.Length == 3) Give(s, what, way[2]);
            else if (a.Verb == "POST" && what == "offer") Hear(s, a);
            else if (a.Verb == "PUT" && what == "put" && way.Length == 4) Take(s, a, way[2], way[3]);
            else Say(s, 404, "text/plain", "Introuvable");
        }
        static bool Same(string a, string b) { int d = a.Length ^ b.Length; for (int i = 0; i < a.Length && i < b.Length; i++) d |= a[i] ^ b[i]; return d == 0; }
        static long Size(string p) { try { return new FileInfo(p).Length; } catch (IOException) { return 0; } }
        static string Quote(string t) => "\"" + string.Concat(t.Select(c => c == '"' || c == '\\' ? "\\" + c : c < 32 || c == '<' ? "\\u" + ((int)c).ToString("x4") : c.ToString())) + "\"";

        static void Say(Stream s, int code, string type, string text, string more = "") { var b = Encoding.UTF8.GetBytes(text); Say(s, code, type, b.Length, more); s.Write(b, 0, b.Length); s.Flush(); }
        static void Say(Stream s, int code, string type, long length, string more)
        {
            var name = code == 200 ? "OK" : code == 302 ? "Found" : code == 404 ? "Not Found" : code == 413 ? "Payload Too Large" : code == 507 ? "Insufficient Storage" : "Bad Request";
            var b = Encoding.UTF8.GetBytes($"HTTP/1.1 {code} {name}\r\n" + (type == null ? "" : $"Content-Type: {type}\r\n") + $"Content-Length: {length}\r\n{more}Connection: close\r\nCache-Control: no-store\r\nReferrer-Policy: no-referrer\r\nX-Content-Type-Options: nosniff\r\nX-Frame-Options: DENY\r\nContent-Security-Policy: default-src 'none'; style-src 'unsafe-inline'; script-src 'unsafe-inline'; img-src 'self' data: blob:; connect-src 'self'\r\n\r\n"); s.Write(b, 0, b.Length);
        }

        // ---- Du PC vers le téléphone
        void Give(Stream s, string what, string id)
        {
            var path = Shared().FirstOrDefault(f => f.id == id).path; if (path == null || !File.Exists(path)) { Say(s, 404, "text/plain", "Introuvable"); return; }
            if (what == "pic") { var p = Picture(path); if (p == null) Say(s, 404, "text/plain", ""); else { Say(s, 200, "image/png", p.Length, ""); s.Write(p, 0, p.Length); } return; }
            using (var f = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
            {
                var name = Path.GetFileName(path); var plain = new string(name.Select(c => c < 32 || c > 126 || c == '"' || c == '\\' ? '_' : c).ToArray());
                Say(s, 200, "application/octet-stream", f.Length, $"Content-Disposition: attachment; filename=\"{plain}\"; filename*=UTF-8''{Uri.EscapeDataString(name)}\r\n"); long left = f.Length; var b = new byte[128 * 1024];
                while (left > 0 && !closed) { int n = f.Read(b, 0, (int)Math.Min(b.Length, left)); if (n <= 0) break; s.Write(b, 0, n); left -= n; } if (left == 0) Taken?.Invoke(id);
            }
        }

        // ---- Du téléphone vers le PC : il demande, on répond, puis il envoie
        void Hear(Stream s, Ask a)
        {
            if (a.Length < 1 || a.Length > Body) { Say(s, 413, "text/plain", ""); return; } var b = new byte[a.Length]; for (int n = 0; n < b.Length;) { int k = a.Read(b, n, b.Length - n); if (k <= 0) return; n += k; }
            // Le nom de l'appareil, combien de fichiers, « taille tabulation nom » pour chacun, puis une petite image.
            var l = Encoding.UTF8.GetString(b).Split('\n'); if (l.Length < 4 || !int.TryParse(l[1], out int many) || many < 1 || many > 500 || l.Length < 3 + many) { Say(s, 400, "text/plain", ""); return; }
            var files = l.Skip(2).Take(many).Select(x => x.Split(new[] { '\t' }, 2)).Where(x => x.Length == 2 && long.TryParse(x[0], NumberStyles.None, CultureInfo.InvariantCulture, out _)).Select(x => (Clean(x[1]), long.Parse(x[0], CultureInfo.InvariantCulture))).ToArray(); if (files.Length != many) { Say(s, 400, "text/plain", ""); return; }
            byte[] pic = null; try { if (l[2 + many] != "") pic = Convert.FromBase64String(l[2 + many]); } catch (FormatException) { }
            var o = new Offer { Id = Guid.NewGuid().ToString("N"), Who = Short(l[0]), Files = files, Paths = new string[many], Picture = pic };
            lock (offers) { foreach (var old in offers.Where(x => DateTime.UtcNow - x.Value.Last > TimeSpan.FromMinutes(30)).Select(x => x.Key).ToList()) offers.Remove(old); if (offers.Values.Any(x => x.Answer == null)) { Say(s, 200, "text/plain", "attente"); return; } offers[o.Id] = o; }
            Asked?.Invoke(o); if (!o.Said.Wait(60000)) o.Reply("attente"); if (o.Answer != "oui") lock (offers) offers.Remove(o.Id); o.Last = DateTime.UtcNow; Say(s, 200, "text/plain; charset=utf-8", o.Answer == "oui" ? "oui " + o.Id : o.Answer);
        }
        void Take(Stream s, Ask a, string id, string which)
        {
            Offer o; lock (offers) offers.TryGetValue(id, out o); if (o == null || o.Folder == null || o.Stop || !int.TryParse(which, out int i) || i < 0 || i >= o.Files.Length || a.Length != o.Files[i].size) { Say(s, 400, "text/plain", ""); return; }
            string path, part; lock (o) { if (o.Paths[i] != null) { Say(s, 400, "text/plain", ""); return; } Directory.CreateDirectory(o.Folder); path = Free(o.Folder, o.Files[i].name); part = path + Partial; File.Create(part).Dispose(); }
            long got = 0; bool whole = false;
            try
            {
                if (new DriveInfo(Path.GetPathRoot(Path.GetFullPath(o.Folder))).AvailableFreeSpace < a.Length + (100 << 20)) { o.Failed = true; Say(s, 507, "text/plain", ""); return; }
                using (var f = new FileStream(part, FileMode.Create, FileAccess.Write, FileShare.None, 1 << 17)) { var b = new byte[128 * 1024]; while (got < a.Length && !o.Stop && !closed) { int n = a.Read(b, 0, (int)Math.Min(b.Length, a.Length - got)); if (n <= 0) break; f.Write(b, 0, n); got += n; Interlocked.Add(ref o.Done, n); o.Last = DateTime.UtcNow; Moved?.Invoke(o); } }
                if (whole = got == a.Length) { lock (o) { if (File.Exists(path)) path = Free(o.Folder, o.Files[i].name); File.Move(part, path); o.Paths[i] = path; } Say(s, 200, "text/plain", "ok"); }
            }
            finally { if (!whole) { try { File.Delete(part); } catch (IOException) { } Interlocked.Add(ref o.Done, -got); if (!o.Stop) o.Failed = true; } if (!whole || o.Kept == o.Files.Length) { if (whole) lock (offers) offers.Remove(id); Ended?.Invoke(o); } }
        }

        static string Short(string t) { t = new string((t ?? "").Where(c => !char.IsControl(c)).ToArray()).Trim(); return t == "" ? "Téléphone" : t.Length > 24 ? t.Substring(0, 23) + "…" : t; }
        static readonly string[] devices = { "CON", "PRN", "AUX", "NUL" };
        /// <summary>Un nom de fichier sans chemin ni piège.</summary>
        public static string Clean(string name)
        {
            name = name.Replace('\\', '/'); name = name.Substring(name.LastIndexOf('/') + 1); name = new string(name.Where(c => !char.IsControl(c) && (c < '\u200e' || c > '\u200f') && (c < '\u202a' || c > '\u202e') && (c < '\u2066' || c > '\u2069') /*signes qui retournent l'écriture, pour cacher « .exe »*/).Select(c => "<>:\"|?*".IndexOf(c) >= 0 ? '_' : c).ToArray()).Trim(' ', '.');
            string ext = Path.GetExtension(name), stem = Path.GetFileNameWithoutExtension(name).Trim(); if (ext.Length > 12) { stem += ext; ext = ""; } if (stem.Length > 100) stem = stem.Substring(0, 100).Trim(); if (stem == "") stem = "Fichier";
            var first = stem.Split('.')[0].Trim().ToUpperInvariant(); if (devices.Contains(first) || first.Length == 4 && (first.StartsWith("COM") || first.StartsWith("LPT")) && char.IsDigit(first[3])) stem = "_" + stem; return stem + ext;
        }
        static string Free(string dir, string name)
        {
            string stem = Path.GetFileNameWithoutExtension(name), ext = Path.GetExtension(name), to = Path.Combine(dir, name); for (int i = 2; File.Exists(to) || Directory.Exists(to) || File.Exists(to + Partial); i++) to = Path.Combine(dir, $"{stem} ({i}){ext}"); return to;
        }
    }
}
