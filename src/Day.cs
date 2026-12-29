using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Path = System.Windows.Shapes.Path;

#pragma warning disable 649 // remplis par la lecture du JSON

namespace Docks
{
    [DataContract]
    class City
    {
        [DataMember(Name = "name")] public string Name;
        [DataMember(Name = "admin1")] public string Region;
        [DataMember(Name = "country")] public string Country;
        [DataMember(Name = "latitude")] public double Lat;
        [DataMember(Name = "longitude")] public double Lon;
    }

    /// <summary>La météo d'Open-Meteo, gratuite et sans compte. Seule la ville choisie est envoyée ; sans ville, rien n'est demandé.</summary>
    static class Weather
    {
        [DataContract] class Found { [DataMember(Name = "results")] public List<City> Results; }
        [DataContract] class Answer { [DataMember(Name = "current")] public Current Now; [DataMember(Name = "daily")] public Daily Days; [DataMember(Name = "hourly")] public Hourly Hours; [DataMember(Name = "utc_offset_seconds")] public int Offset; }
        [DataContract] public class Current { [DataMember(Name = "temperature_2m")] public double Temp; [DataMember(Name = "weather_code")] public int Code; [DataMember(Name = "is_day")] public int IsDay; [DataMember(Name = "apparent_temperature")] public double? Feels; [DataMember(Name = "relative_humidity_2m")] public double? Humidity; [DataMember(Name = "wind_speed_10m")] public double? Wind; }
        [DataContract] public class Hourly { [DataMember(Name = "time")] public string[] Dates; [DataMember(Name = "temperature_2m")] public double?[] Temps; [DataMember(Name = "weather_code")] public int?[] Codes; [DataMember(Name = "is_day")] public int?[] IsDay; }
        [DataContract]
        public class Daily
        {
            [DataMember(Name = "time")] public string[] Dates; [DataMember(Name = "weather_code")] public int[] Codes;
            [DataMember(Name = "temperature_2m_max")] public double[] Max; [DataMember(Name = "temperature_2m_min")] public double[] Min; [DataMember(Name = "sunrise")] public string[] Rises; [DataMember(Name = "sunset")] public string[] Sets;
        }

        public static Current Now { get; private set; }
        public static Daily Days { get; private set; }
        public static Hourly ByHour { get; private set; }
        static int offset;
        /// <summary>L'heure qu'il est dans la ville choisie.</summary>
        public static DateTime Local => DateTime.UtcNow.AddSeconds(offset);
        public static bool Failed { get; private set; }
        static DateTime next = DateTime.MinValue; static City asked;
        public static event Action Changed;

        // Remplacé pendant les essais, pour ne pas dépendre du temps qu'il fait.
        static readonly string Fake = Environment.GetEnvironmentVariable("DOCKS_WEATHER");
        static string Ask(string site, string path) { using (var c = new WebClient { Encoding = Encoding.UTF8 }) { c.Headers.Add("User-Agent", "Docks"); return c.DownloadString((Fake ?? "https://" + site) + path); } }
        static T Parse<T>(string json) { using (var m = new MemoryStream(Encoding.UTF8.GetBytes(json))) return (T)new DataContractJsonSerializer(typeof(T)).ReadObject(m); }

        /// <summary>Toutes les demi-heures ; cinq minutes après un échec.</summary>
        public static async Task Refresh()
        {
            var city = Settings.Current.City; if (city == asked && DateTime.Now < next) return;
            if (city != asked) { Now = null; Days = null; Failed = false; asked = city; }
            if (city == null) { next = DateTime.MaxValue; Changed?.Invoke(); return; }
            next = DateTime.Now.AddMinutes(5);
            try
            {
                string N(double v) => v.ToString("0.####", CultureInfo.InvariantCulture);
                var a = await Task.Run(() => Parse<Answer>(Ask("api.open-meteo.com", $"/v1/forecast?latitude={N(city.Lat)}&longitude={N(city.Lon)}&current=temperature_2m,weather_code,is_day,apparent_temperature,relative_humidity_2m,wind_speed_10m&hourly=temperature_2m,weather_code,is_day&daily=weather_code,temperature_2m_max,temperature_2m_min,sunrise,sunset&timezone=auto&forecast_days=6")));
                if (city != Settings.Current.City) return;
                if (a?.Now == null || a.Days?.Dates == null || a.Days.Codes == null || a.Days.Max == null || a.Days.Min == null) throw new InvalidDataException("réponse incomplète");
                ByHour = a.Hours; offset = a.Offset; Days = a.Days; Now = a.Now; Failed = false; next = DateTime.Now.AddMinutes(30);
            }
            catch (Exception e) { if (!Failed) { if (e is WebException) Log.Write("Météo injoignable : " + e.Message); else Log.Write("Météo", e); } Failed = true; if (city != Settings.Current.City) return; }
            Changed?.Invoke();
        }
        public static void Retry() { next = DateTime.MinValue; _ = Refresh(); }
        public static async Task<List<City>> Find(string name) => (await Task.Run(() => Parse<Found>(Ask("geocoding-api.open-meteo.com", "/v1/search?count=6&language=fr&name=" + Uri.EscapeDataString(name)))))?.Results ?? new List<City>();

        public static string Degrees(double t) => Math.Round(t).ToString("0", CultureInfo.InvariantCulture).Replace("-0", "0").Replace("-", "−") + "°";
        public static string Words(int c) =>
            c == 0 ? "Ciel dégagé" : c == 1 ? "Plutôt dégagé" : c == 2 ? "Éclaircies" : c == 3 ? "Couvert" : c == 45 || c == 48 ? "Brouillard" : c >= 51 && c <= 57 ? "Bruine" :
            c >= 61 && c <= 67 ? "Pluie" : c >= 71 && c <= 77 ? "Neige" : c >= 80 && c <= 82 ? "Averses" : c == 85 || c == 86 ? "Averses de neige" : c >= 95 ? "Orage" : "";

        /// <summary>Le temps en un dessin : soleil ou lune, nuage, et ce qui en tombe.</summary>
        public static UIElement Icon(int c, bool night, double size)
        {
            var can = new Canvas { Width = 32, Height = 32 }; var yellow = new SolidColorBrush(Color.FromRgb(255, 204, 0)); var blue = new SolidColorBrush(Color.FromRgb(50, 173, 230));
            Path Draw(string d, Brush fill, Brush line = null, double thick = 0) { var p = new Path { Data = Geometry.Parse(d), Fill = fill, Stroke = line, StrokeThickness = thick, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round }; can.Children.Add(p); return p; }
            void Light(double x, double y, double r)
            {
                if (night) { Draw(FormattableString.Invariant($"M{x + r * .25},{y - r} A{r},{r} 0 1 0 {x + r},{y + r * .3} A{r * .85},{r * .85} 0 0 1 {x + r * .25},{y - r} Z"), yellow); return; }
                Draw(FormattableString.Invariant($"M{x - r},{y} a{r},{r} 0 1 0 {2 * r},0 a{r},{r} 0 1 0 {-2 * r},0"), yellow); var rays = new StringBuilder();
                for (int i = 0; i < 8; i++) { double t = i * Math.PI / 4, u = Math.Cos(t), v = Math.Sin(t); rays.Append(FormattableString.Invariant($"M{x + u * r * 1.4},{y + v * r * 1.4} L{x + u * r * 1.75},{y + v * r * 1.75} ")); }
                Draw(rays.ToString(), null, yellow, r * .24);
            }
            bool some = c == 1 || c == 2 || c >= 80 && c <= 86, falls = c >= 51; double up = falls || c == 45 || c == 48 ? -5 : 0;
            if (c <= 1) Light(16, 16, c == 0 ? 8.4 : 8); else if (some) Light(21, 11 + up * .4, 5.6);
            if (c >= 1) { var p = Draw("M8.6,26 a5.6,5.6 0 0 1 -0.4,-11.2 a7.6,7.6 0 0 1 14.6,-1.6 a6.5,6.5 0 0 1 0.6,12.8 z", null); p.SetResourceReference(System.Windows.Shapes.Shape.FillProperty, "Cloud"); p.RenderTransform = c == 1 ? new MatrixTransform(.52, 0, 0, .52, 1, 15) : new MatrixTransform(1, 0, 0, 1, some ? -1.5 : 0, up + (some ? 1 : 0)); }
            if (c == 45 || c == 48) Draw("M6,25 H24 M9,29 H27", null, null, 2).SetResourceReference(System.Windows.Shapes.Shape.StrokeProperty, "Cloud");
            else if (c >= 95) { Draw("M17.5,20 L12.5,26.5 H16 L14,31.5 L20,24.5 H16.4 L18.6,20 Z", yellow); }
            else if (c >= 71 && c <= 77 || c == 85 || c == 86) Draw("M9,25.5 h.01 M16,25.5 h.01 M23,25.5 h.01 M12.5,29.5 h.01 M19.5,29.5 h.01", null, blue, 3);
            else if (falls) Draw(c <= 57 ? "M11,25 l-.8,2.2 M17,25 l-.8,2.2 M23,25 l-.8,2.2" : "M11,24.5 l-2,5.5 M17,24.5 l-2,5.5 M23,24.5 l-2,5.5", null, blue, 2);
            return new Viewbox { Width = size, Height = size, Child = can };
        }
    }

    /// <summary>L'heure en deux étages, les minutes plus fines, et la date dessous.</summary>
    class BigTime : StackPanel
    {
        readonly TextBlock hour, minute, date;
        public BigTime(double size, double small)
        {
            TextBlock Line(FontWeight w) { var t = new TextBlock { FontSize = size, FontWeight = w, LineHeight = size, LineStackingStrategy = LineStackingStrategy.BlockLineHeight, HorizontalAlignment = HorizontalAlignment.Center }; t.SetResourceReference(TextBlock.FontFamilyProperty, "FontNum"); t.SetResourceReference(TextBlock.ForegroundProperty, "Fg"); Children.Add(t); return t; }
            hour = Line(FontWeights.Bold); minute = Line(FontWeights.Light); date = Ui.Text("", small, false, "Fg");
            Children.Add(new Viewbox { Child = date, StretchDirection = StretchDirection.DownOnly, Margin = new Thickness(0, size * .13, 0, 0) }); Update();
        }
        public void Update() { var n = DateTime.Now; Anim.Say(hour, n.ToString("HH")); Anim.Say(minute, n.ToString("mm")); date.Text = n.ToString("ddd d MMM", Day.French); }
    }

    /// <summary>La case de l'heure ; le temps qu'il fait vient dessous si une ville est choisie.</summary>
    class ClockFace : StackPanel
    {
        public static double Tall => Settings.Current.City == null ? 1.36 : 1.68;
        readonly BigTime time = new BigTime(32, 11.5); readonly StackPanel under = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 4, 0, 0) };
        string key;
        public ClockFace() { VerticalAlignment = VerticalAlignment.Center; Children.Add(time); Children.Add(under); Update(); }
        public void Update()
        {
            time.Update(); var w = Weather.Now; var k = w == null ? "" : w.Code + "|" + w.IsDay + "|" + Math.Round(w.Temp); if (k == key) return; key = k; under.Children.Clear(); if (w == null) return;
            under.Children.Add(Weather.Icon(w.Code, w.IsDay == 0, 15)); under.Children.Add(Ui.Text(Weather.Degrees(w.Temp), 12, true).With(t => t.Margin = new Thickness(3, 0, 0, 0)));
        }
    }

    /// <summary>Le panneau de l'heure : la date, la météo et le mois.</summary>
    static class Day
    {
        public static readonly CultureInfo French = CultureInfo.GetCultureInfo("fr-FR");
        public static string Cap(string s) => s.Length == 0 ? s : char.ToUpper(s[0], French) + s.Substring(1);
        public static string Label() => Cap(DateTime.Now.ToString("dddd d MMMM", French)) + (Weather.Now == null ? "" : $"  ·  {Settings.Current.City?.Name}, {Weather.Degrees(Weather.Now.Temp)}");
        static Border Card(UIElement c) { var b = new Border { CornerRadius = new CornerRadius(Metric.Card), Padding = new Thickness(12, 10, 12, 10), Margin = new Thickness(0, 8, 0, 0), Child = c }; b.SetResourceReference(Border.BackgroundProperty, "Card"); return b; }

        public static UIElement Panel(PanelWindow w)
        {
            var root = new StackPanel { Width = 310 }; var time = Ui.Text("", 36, true); time.SetResourceReference(TextBlock.FontFamilyProperty, "FontNum"); time.Margin = new Thickness(8, -4, 8, 0); var date = Ui.Text("", 13, false, "Fg2"); date.Margin = new Thickness(9, 0, 8, 2); AutomationProperties.SetAutomationId(time, "day-time");
            var sky = Card(null); AutomationProperties.SetAutomationId(sky, "weather"); object drawn = null; DateTime today = default; int off = 0; var month = Card(null);
            void Tick()
            {
                var n = DateTime.Now; Anim.Say(time, n.ToString("HH:mm")); date.Text = Cap(n.ToString("dddd d MMMM yyyy", French)); if (n.Date != today) { today = n.Date; Month(); }
                var now = Weather.Now ?? (object)(Settings.Current.City == null ? "ville" : Weather.Failed ? "échec" : "attente"); if (!Equals(now, drawn)) { drawn = now; sky.Child = Sky(w); }
            }
            void Month(int way = 0) { month.Child = Calendar(today, off, d => { int was = off; off = d == 0 ? 0 : off + d; Month(Math.Sign(off - was)); }); if (way != 0) Anim.Enter((FrameworkElement)((StackPanel)month.Child).Children[1], 30 * way, 0); }
            month.MouseWheel += (s, e) => { int way = e.Delta > 0 ? -1 : 1; off += way; Month(way); e.Handled = true; };
            Tick(); w.Refresh += Tick; _ = Weather.Refresh(); foreach (var x in new UIElement[] { time, date, sky, month }) root.Children.Add(x); return root;
        }

        static UIElement Sky(PanelWindow w)
        {
            var city = Settings.Current.City; void Choose() => w.Navigate(x => ControlCenter.Page(x, "Heure et météo", () => x.Navigate(Panel), Cities));
            if (city == null) return Ui.Row("\uE707", "Choisir ma ville pour la météo…", Choose).With(b => b.Margin = new Thickness(-8, -5, -8, -5));
            var name = new Button { Content = Ui.Text(city.Name, 13, true), Style = (Style)Application.Current.Resources["Row"], Padding = new Thickness(6, 2, 6, 2), MinHeight = 24, Margin = new Thickness(-6, -4, 0, 0), HorizontalAlignment = HorizontalAlignment.Left }; name.Click += (s, e) => Choose(); AutomationProperties.SetName(name, "Changer de ville : " + city.Name); AutomationProperties.SetAutomationId(name, "city");
            var now = Weather.Now; var days = Weather.Days;
            if (now == null) return Ui.Stack(name, Weather.Failed ? Ui.Row("\uE72C", "Météo indisponible. Réessayer", Weather.Retry).With(b => b.Margin = new Thickness(-8, 2, -8, -4)) : (UIElement)Ui.Text("Chargement…", 13, false, "Fg2"));
            var top = new DockPanel { LastChildFill = false }; var temp = Ui.Text(Weather.Degrees(now.Temp), 34, true); temp.SetResourceReference(TextBlock.FontFamilyProperty, "FontNum"); AutomationProperties.SetAutomationId(temp, "weather-temp"); temp.Margin = new Thickness(0, -3, 0, 0);
            var pic = Weather.Icon(now.Code, now.IsDay == 0, 44); DockPanel.SetDock(pic, Dock.Right); top.Children.Add(pic);
            var say = Ui.Stack(Ui.Text(Weather.Words(now.Code), 13, true), days.Max.Length > 0 && days.Min.Length > 0 ? Ui.Text($"Max {Weather.Degrees(days.Max[0])}  Min {Weather.Degrees(days.Min[0])}", 12, false, "Fg2") : null); say.VerticalAlignment = VerticalAlignment.Center; say.Margin = new Thickness(12, 0, 0, 0); top.Children.Add(temp); top.Children.Add(say);
            var row = Next(days, 26, 12); row.Margin = new Thickness(-6, 10, -6, 0);
            // Leur licence demande de les citer.
            var from = Ui.Text("Open-Meteo", 10, false, "Fg2"); from.HorizontalAlignment = HorizontalAlignment.Right; from.Margin = new Thickness(0, 6, 0, -4);
            return Ui.Stack(name, top, row, from);
        }

        /// <summary>Les cinq prochains jours, côte à côte.</summary>
        public static FrameworkElement Next(Weather.Daily days, double size, double font, bool low = true)
        {
            var row = new System.Windows.Controls.Primitives.UniformGrid { Rows = 1 };
            for (int i = 1; i < new[] { days.Dates.Length, days.Codes.Length, days.Max.Length, days.Min.Length, 6 }.Min(); i++)
            {
                if (!DateTime.TryParse(days.Dates[i], CultureInfo.InvariantCulture, DateTimeStyles.None, out var d)) continue;
                var c = Ui.Stack(Ui.Text(Cap(d.ToString("ddd", French).TrimEnd('.')), font, false, "Fg2"), Weather.Icon(days.Codes[i], false, size), Ui.Text(Weather.Degrees(days.Max[i]), font + 1, true), low ? Ui.Text(Weather.Degrees(days.Min[i]), font, false, "Fg2") : null); foreach (FrameworkElement x in c.Children) { x.HorizontalAlignment = HorizontalAlignment.Center; x.Margin = new Thickness(0, 1, 0, 1); }
                row.Children.Add(c);
            }
            return row;
        }

        static UIElement Calendar(DateTime today, int off, Action<int> go)
        {
            var first = new DateTime(today.Year, today.Month, 1).AddMonths(off); var head = new DockPanel { Margin = new Thickness(2, -4, -6, 4) };
            Button Turn(string glyph, string name, string id, int by) { var b = Ui.Icon(glyph, name, () => go(by), 12); b.Width = 30; b.MinHeight = 28; AutomationProperties.SetAutomationId(b, id); DockPanel.SetDock(b, Dock.Right); head.Children.Add(b); return b; }
            Turn("\uE76C", "Mois suivant", "cal-next", 1); if (off != 0) Turn("\uE81C", "Revenir à aujourd'hui", "cal-today", 0); Turn("\uE76B", "Mois précédent", "cal-prev", -1);
            var title = Ui.Text(Cap(first.ToString("MMMM yyyy", French)), 13, true); AutomationProperties.SetAutomationId(title, "cal-title"); head.Children.Add(title);
            return Ui.Stack(head, Month(today, first, 30, 28, 13).With(g => g.Margin = new Thickness(-4, 0, -4, -4)));
        }

        /// <summary>Le premier jour de la semaine de cette date, selon les réglages.</summary>
        public static DateTime WeekStart(DateTime d) => d.Date.AddDays(-(((int)d.DayOfWeek - Settings.Current.FirstDay + 7) % 7));
        /// <summary>Les initiales des jours, dans l'ordre choisi.</summary>
        public static string Initials => "DLMMJVS".Substring(Settings.Current.FirstDay) + "DLMMJVS".Substring(0, Settings.Current.FirstDay);

        /// <summary>Un mois, le jour d'aujourd'hui entouré.</summary>
        public static FrameworkElement Month(DateTime today, DateTime first, double w, double h, double font)
        {
            var g = new System.Windows.Controls.Primitives.UniformGrid { Columns = 7, Rows = 7 };
            foreach (var d in Initials) g.Children.Add(Ui.Text(d.ToString(), font - 2, true, "Fg2").With(t => { t.HorizontalAlignment = HorizontalAlignment.Center; t.Margin = new Thickness(0, w / 15, 0, w / 7.5); }));
            var from = WeekStart(first);
            for (int i = 0; i < 42; i++)
            {
                var d = from.AddDays(i); bool cur = d == today; var t = Ui.Text(d.Day.ToString(), font, cur, d.Month == first.Month ? "Fg" : "Fg2"); t.HorizontalAlignment = HorizontalAlignment.Center; if (d.Month != first.Month) t.Opacity = .5; if (cur) t.Foreground = Brushes.White;
                var b = new Border { Width = w, Height = h, CornerRadius = new CornerRadius(h / 2), Child = t }; if (cur) b.SetResourceReference(Border.BackgroundProperty, "Accent"); g.Children.Add(b);
            }
            return g;
        }

        public static UIElement Cities(PanelWindow w) => Cities(w, Panel);
        public static UIElement Cities(PanelWindow w, Func<PanelWindow, UIElement> after)
        {
            var root = new StackPanel { Width = 310 }; var list = new StackPanel(); var box = new TextBox { Style = (Style)Application.Current.Resources["Field"], Margin = new Thickness(0, 0, 0, 8) }; AutomationProperties.SetName(box, "Chercher une ville"); AutomationProperties.SetAutomationId(box, "city-search");
            var hint = Ui.Text("Nom de la ville", 13, false, "Fg2").With(t => { t.IsHitTestVisible = false; t.Margin = new Thickness(12, 0, 0, 8); }); var top = new Grid(); top.Children.Add(box); top.Children.Add(hint);
            if (!(w is Prefs)) root.Children.Add(Ui.Title("Ma ville")); root.Children.Add(top); root.Children.Add(list); if (Settings.Current.City != null && !(w is Prefs)) { root.Children.Add(Ui.Line()); root.Children.Add(Ui.Row("\uE711", "Ne plus afficher la météo", () => Pick(null))); }
            int turn = 0; List<City> found = new List<City>(); box.TextChanged += (s, e) => { hint.Visibility = box.Text == "" ? Visibility.Visible : Visibility.Collapsed; Look(); };
            box.PreviewKeyDown += (s, e) => { if (e.Key == Key.Enter && found.Count > 0) { e.Handled = true; Pick(found[0]); } }; box.Loaded += (s, e) => box.Focus(); return root;

            void Pick(City c) { Settings.Current.City = c; Settings.Save(); _ = Weather.Refresh(); w.Navigate(after); }
            async void Look()
            {
                int me = ++turn; var name = box.Text.Trim(); found = new List<City>(); await Task.Delay(350); if (me != turn) return; if (name.Length < 2) { list.Children.Clear(); return; }
                List<City> l = null; try { l = await Weather.Find(name); } catch (Exception e) { Log.Write("Recherche d'une ville", e); }
                if (me != turn) return; list.Children.Clear(); found = l ?? found;
                if (found.Count == 0) list.Children.Add(Ui.Wrap(l == null ? "Recherche impossible. Vérifie ta connexion." : "Aucune ville trouvée."));
                foreach (var c in found)
                {
                    var b = new Button { Content = Ui.Stack(Ui.Text(c.Name), Ui.Text(string.Join(", ", new[] { c.Region, c.Country }.Where(x => !string.IsNullOrEmpty(x) && x != c.Name)), 11, false, "Fg2")), Style = (Style)Application.Current.Resources["Row"] };
                    AutomationProperties.SetName(b, c.Name + ", " + c.Region + ", " + c.Country); AutomationProperties.SetAutomationId(b, "city-found"); b.Click += (s, e) => Pick(c); list.Children.Add(b);
                }
            }
        }
    }
}
