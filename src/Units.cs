using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Xml.Linq;

namespace Docks
{
    /// <summary>Convertit « 5 km en miles », « 70 °F » ou « 20 $ en € ».</summary>
    static class Units
    {
        class Unit { public string Kind, Name, Home; public double By, Plus; public string[] Words; }
        const string Money = "monnaie";

        // Sorte ; valeur dans l'unité de base ; nom affiché (« + » : prend un s) ; ce qu'on peut écrire ; vers quoi convertir si on ne le dit pas.
        static readonly List<Unit> all = @"
long;0.001;mm;mm,millimetre
long;0.01;cm;cm,centimetre
long;1;m;m,metre
long;1000;km;km,kilometre
long;1609.344;mile+;mi,mile;km
long;0.3048;pied+;ft,pied,foot,feet;m
long;0.0254;pouce+;in,pouce,inch,inches;cm
long;0.9144;yard+;yd,yard;m
long;1852;mille+ marin+;nmi,mille marin,milles marins;km
poids;0.001;mg;mg,milligramme
poids;1;g;g,gramme
poids;1000;kg;kg,kilo,kilogramme
poids;1000000;t;t,tonne
poids;453.59237;livre+;lb,lbs,livre,pound;kg
poids;28.349523125;once+;oz,once,ounce;g
vol;0.001;ml;ml,millilitre
vol;0.01;cl;cl,centilitre
vol;0.1;dl;dl,decilitre
vol;1;l;l,litre
vol;1000;m³;m3,metre cube,metres cubes
vol;0.001;cm³;cm3,centimetre cube,centimetres cubes
vol;3.785411784;gallon+;gal,gallon;l
vol;0.2365882365;tasse+;cup,tasse;ml
vol;0.0295735295625;fl oz;fl oz,floz;ml
vol;0.015;cuillère+ à soupe;cs,cuillere a soupe,cuilleres a soupe,tbsp;ml
vol;0.005;cuillère+ à café;cc,cuillere a cafe,cuilleres a cafe,tsp;ml
aire;1;m²;m2,metre carre,metres carres
aire;0.0001;cm²;cm2,centimetre carre,centimetres carres
aire;1000000;km²;km2,kilometre carre,kilometres carres
aire;10000;ha;ha,hectare
aire;4046.8564224;acre+;ac,acre;ha
aire;0.09290304;pied+ carré+;ft2,sq ft,sqft,pied carre,pieds carres;m2
duree;0.001;ms;ms,milliseconde
duree;1;s;s,sec,seconde
duree;60;min;min,mn,minute
duree;3600;h;h,heure
duree;86400;jour+;j,jour,day
duree;604800;semaine+;sem,semaine,week
duree;31557600;an+;an,annee,year
vitesse;1;km/h;km/h,kmh,kph
vitesse;3.6;m/s;m/s
vitesse;1.609344;mph;mph,mi/h;km/h
vitesse;1.852;nœud+;kn,kt,noeud,knot;km/h
donnees;1;octet+;o,octet,byte
donnees;1000;ko;ko,kb
donnees;1000000;Mo;mo,mb,mega
donnees;1000000000;Go;go,gb,giga
donnees;1000000000000;To;to,tb,tera
donnees;1024;Kio;kio,kib
donnees;1048576;Mio;mio,mib
donnees;1073741824;Gio;gio,gib
donnees;1099511627776;Tio;tio,tib
donnees;125000;Mbit;mbit,megabit
donnees;125000000;Gbit;gbit,gigabit
temp;1;°C;°c,c,celsius,degre,degre c,degres c,degre celsius,degres celsius,°
temp;0.5555555555555556;°F;°f,f,fahrenheit,degre f,degres f,degre fahrenheit,degres fahrenheit;°c
temp;1;K;k,kelvin;°c
energie;1;cal;cal,calorie
energie;1000;kcal;kcal
energie;239.005736;kJ;kj,kilojoule;kcal
energie;860420.65;kWh;kwh
monnaie;EUR;€;€,eur,euro
monnaie;USD;$;$,usd,us$,dollar;€
monnaie;GBP;£;£,gbp,livre sterling,livres sterling,livre,pound;€
monnaie;CHF;CHF;chf,franc,franc suisse,francs suisses;€
monnaie;CAD;$ CA;cad,ca$,$ca,dollar canadien,dollars canadiens;€
monnaie;AUD;$ AU;aud,dollar australien,dollars australiens;€
monnaie;NZD;$ NZ;nzd;€
monnaie;JPY;¥;¥,jpy,yen;€
monnaie;CNY;yuan+;cny,yuan,rmb;€
monnaie;KRW;won+;krw,won,₩;€
monnaie;INR;roupie+;inr,roupie,₹;€
monnaie;BRL;R$;brl,real,reais;€
monnaie;MXN;peso+;mxn,peso;€
monnaie;TRY;livre+ turque+;try,livre turque,livres turques,₺;€
monnaie;PLN;zloty+;pln,zloty;€
monnaie;SEK;SEK;sek,couronne suedoise,couronnes suedoises;€
monnaie;NOK;NOK;nok,couronne norvegienne,couronnes norvegiennes;€
monnaie;DKK;DKK;dkk,couronne danoise,couronnes danoises;€
monnaie;CZK;CZK;czk,couronne tcheque,couronnes tcheques;€
monnaie;HUF;forint+;huf,forint;€
monnaie;RON;leu;ron,leu,lei;€
monnaie;ISK;ISK;isk;€
monnaie;THB;baht+;thb,baht;€
monnaie;SGD;$ SG;sgd;€
monnaie;HKD;$ HK;hkd;€
monnaie;IDR;IDR;idr;€
monnaie;ILS;shekel+;ils,shekel;€
monnaie;MYR;MYR;myr;€
monnaie;PHP;PHP;php;€
monnaie;ZAR;rand+;zar,rand;€".Split('\n').Select(l => l.Trim().Split(';')).Where(p => p.Length > 3).Select(p => new Unit
        {
            Kind = p[0], By = p[0] == Money ? 0 : double.Parse(p[1], CultureInfo.InvariantCulture), Name = p[0] == Money ? p[1] + "|" + p[2] : p[2], Words = p[3].Split(','), Home = p.Length > 4 ? p[4] : null,
            Plus = p[2] == "°F" ? 255.3722222222222 : p[2] == "°C" ? 273.15 : 0,
        }).ToList();

        /// <summary>Sans accents ni majuscules, « m² » devient « m2 ».</summary>
        public static string Plain(string s)
        {
            var b = new StringBuilder(); foreach (var c in s.Normalize(NormalizationForm.FormKD)) if (CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark) b.Append(c == '’' ? '\'' : c);
            return Regex.Replace(b.ToString().ToLowerInvariant(), @"\s+", " ").Trim();
        }
        static IEnumerable<Unit> Named(string w) => all.Where(u => u.Words.Contains(w) || w.Length > 3 && w.EndsWith("s") && u.Words.Contains(w.Substring(0, w.Length - 1)));

        static readonly Regex shape = new Regex(@"^(?:(?:combien (?:font|fait|vaut)|convertir|convertis|convert) )?([$€£¥₩₹₺])? ?(-?\d[\d ]*(?:[.,]\d+)*) ?(.*)$"), towards = new Regex(@" (?:en|in|to|vers|a) | ?(?:=|→|->) ?");

        /// <summary>Le résultat, ou null si ce n'est pas une conversion. Pour une monnaie sans taux connus, « money » est vrai et le résultat null.</summary>
        public static (string number, string unit, string from)? Solve(string text, out bool money)
        {
            money = false; var m = shape.Match(Plain(text).TrimEnd('?', '=', ' ')); if (!m.Success) return null;
            var raw = m.Groups[2].Value.Replace(" ", ""); int point = Math.Max(raw.LastIndexOf('.'), raw.LastIndexOf(',')); if (point >= 0) raw = raw.Substring(0, point).Replace(".", "").Replace(",", "") + "." + raw.Substring(point + 1);
            if (!double.TryParse(raw, NumberStyles.Float, CultureInfo.InvariantCulture, out double v)) return null;
            string rest = (m.Groups[1].Value + " " + m.Groups[3].Value).Trim(); if (rest == "") return null;
            // « cuillères à soupe en ml » a deux coupures possibles : la bonne est celle qui donne deux unités.
            var ways = towards.Matches(rest).Cast<Match>().Where(w => w.Index > 0).Select(w => (unit: rest.Substring(0, w.Index).Trim(), to: rest.Substring(w.Index + w.Length).Trim())).ToList();
            if (rest.Length > 1 || rest[0] > 127 || rest == "$") ways.Insert(0, (rest, null)); // « 5 f » seul peut vouloir dire autre chose
            var pair = (from w in ways from a in Named(w.unit) from b in Named(w.to ?? a.Home ?? "") where a.Kind == b.Kind && a != b select (a, b)).FirstOrDefault(); if (pair.a == null) return null;
            double r; if (pair.a.Kind == Money)
            {
                money = true; double x = Rates.Of(pair.a.Name.Substring(0, 3)), y = Rates.Of(pair.b.Name.Substring(0, 3)); if (x == 0 || y == 0) return null; r = v / x * y;
            }
            else r = pair.a.Kind == "temp" ? (v * pair.a.By + pair.a.Plus - pair.b.Plus) / pair.b.By : v * pair.a.By / pair.b.By;
            if (double.IsInfinity(r) || double.IsNaN(r)) return null;
            return (Text(r, pair.a.Kind), Say(pair.b, r), (pair.a.Kind == Money ? Text(v, Money) : Calc.Text(v)) + " " + Say(pair.a, v));
        }
        static string Say(Unit u, double v) { var n = u.Kind == Money ? u.Name.Substring(4) : u.Name; return n.Replace("+", Math.Abs(v) >= 2 ? "s" : ""); }
        static string Text(double v, string kind)
        {
            var t = Calc.Text(kind == "temp" ? Math.Round(v, 1) : kind == Money && Math.Abs(v) >= .01 ? Math.Round(v, 2) : Round(v)); return kind == Money && Regex.IsMatch(t, @",\d$") ? t + "0" : t; // « 12,50 € »
        }
        /// <summary>Exact quand il tombe juste, sinon juste assez de chiffres.</summary>
        static double Round(double v)
        {
            double a = Math.Abs(v); if (a == 0 || a >= 1e15) return v;
            double near = Math.Round(v, 4); if (a >= 1) return Math.Abs(near - v) < a * 1e-9 || a < 100 ? near : Math.Round(v, 2);
            return Math.Round(v, Math.Min(15, 3 - (int)Math.Floor(Math.Log10(a))));
        }
    }

    /// <summary>Les taux de change du jour, de la Banque centrale européenne. Demandés seulement quand on convertit une monnaie ; gardés pour quand internet manque.</summary>
    static class Rates
    {
        static readonly string file = Path.Combine(Log.Dir, "taux.xml"), site = Environment.GetEnvironmentVariable("DOCKS_TAUX") ?? "https://www.ecb.europa.eu/stats/eurofxref/eurofxref-daily.xml";
        static Dictionary<string, double> rates; static DateTime read, failed; static Task<bool> asking;
        /// <summary>Le jour de ces taux.</summary>
        public static DateTime Day { get; private set; }
        /// <summary>Combien vaut un euro dans cette monnaie ; 0 si on ne le sait pas.</summary>
        public static double Of(string code) => code == "EUR" ? 1 : rates != null && rates.TryGetValue(code, out var v) ? v : 0;
        /// <summary>Vrai si de nouveaux taux viennent d'arriver.</summary>
        public static Task<bool> Refresh()
        {
            if (rates != null && (DateTime.UtcNow - read).TotalHours < 6 || (DateTime.UtcNow - failed).TotalMinutes < 1) return Task.FromResult(false);
            return asking != null && !asking.IsCompleted ? asking : asking = Get();
        }
        static async Task<bool> Get()
        {
            try
            {
                var (l, day) = await Task.Run(() =>
                {
                    if (File.Exists(file) && (DateTime.UtcNow - File.GetLastWriteTimeUtc(file)).TotalHours < 6) try { return Parse(File.ReadAllText(file)); } catch (Exception) { }
                    try
                    {
                        var q = WebRequest.Create(site); q.Timeout = 8000; if (q is HttpWebRequest h) { h.UserAgent = "Docks"; h.ReadWriteTimeout = 8000; } string s; using (var a = q.GetResponse()) using (var r = new StreamReader(a.GetResponseStream(), Encoding.UTF8)) s = r.ReadToEnd();
                        var got = Parse(s); File.WriteAllText(file, s); return got;
                    }
                    catch (Exception e) when (File.Exists(file)) { Log.Write("Taux de change : ceux d'avant servent encore", e); return Parse(File.ReadAllText(file)); }
                });
                rates = l; Day = day; read = DateTime.UtcNow; return true;
            }
            catch (Exception e) { failed = DateTime.UtcNow; Log.Write("Taux de change", e); return false; }
        }
        static (Dictionary<string, double>, DateTime) Parse(string xml)
        {
            var x = XDocument.Parse(xml); var l = x.Descendants().Where(e => e.Attribute("currency") != null && e.Attribute("rate") != null).ToDictionary(e => (string)e.Attribute("currency"), e => (double)e.Attribute("rate"));
            var day = x.Descendants().Select(e => (string)e.Attribute("time")).FirstOrDefault(t => t != null); if (l.Count < 5 || l.Values.Any(v => v <= 0) || day == null) throw new InvalidDataException("réponse incomplète");
            return (l, DateTime.ParseExact(day, "yyyy-MM-dd", CultureInfo.InvariantCulture));
        }
    }
}
