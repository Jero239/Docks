using System;
using System.IO;
using System.Windows;
using System.Windows.Media;
using Microsoft.Win32;

namespace Docks
{
    static class Log
    {
        public static readonly string Dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Docks");
        public static void Write(string what, Exception e = null)
        {
            try
            {
                Directory.CreateDirectory(Dir);
                var f = Path.Combine(Dir, "docks.log");
                if (File.Exists(f) && new FileInfo(f).Length > 500_000) File.Delete(f);
                File.AppendAllText(f, $"{DateTime.Now:s} {what} {e}\r\n");
            }
            catch { /* le journal ne doit jamais faire tomber le dock */ }
        }
    }

    /// <summary>Couleurs d'Apple, en version claire et sombre, qui suivent le réglage de Windows.</summary>
    static class Theme
    {
        const string Key = @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize";
        public static bool Dark { get; private set; }
        public static bool Transparency { get; private set; } = true;
        public static bool Motion => SystemParameters.ClientAreaAnimation;

        static int Read(string n, int def)
        {
            using (var k = Registry.CurrentUser.OpenSubKey(Key)) return k?.GetValue(n) is int i ? i : def;
        }

        public static void Apply()
        {
            Dark = Read("AppsUseLightTheme", 1) == 0;
            Transparency = Read("EnableTransparency", 1) != 0 && !SystemParameters.HighContrast;
            Glass();
            if (Dark)
            {
                Set("Page", "#FF1C1C1E");
                Set("Fg", "#FFFFFFFF"); Set("Fg2", "#B3FFFFFF");
                Set("Lit", "#F2FFFFFF"); Set("Fill", "#24FFFFFF"); Set("FillHover", "#33FFFFFF"); Set("Card", "#14FFFFFF");
                Set("Track", "#33FFFFFF"); Set("Sep", "#40FFFFFF");
                Set("Accent", "#FF0091FF"); Set("Red", "#FFFF4245"); Set("Green", "#FF30D158"); Set("Orange", "#FFFF9230"); Set("Indigo", "#FF6D7CFF");
                Set("Bubble", "#F02C2C2E"); Set("Link", "#FF5CB8FF"); Set("Bar", "#40000000"); Set("Glass", "#FF77777D");
            }
            else
            {
                Set("Page", "#FFF6F6F9");
                Set("Fg", "#FF1D1D1F"); Set("Fg2", "#B31D1D1F");
                Set("Lit", "#FAFFFFFF"); Set("Fill", "#14000000"); Set("FillHover", "#21000000"); Set("Card", "#73FFFFFF");
                Set("Track", "#26000000"); Set("Sep", "#30000000");
                Set("Accent", "#FF0088FF"); Set("Red", "#FFD70015"); Set("Green", "#FF248A3D"); Set("Orange", "#FFC93400"); Set("Indigo", "#FF6155F5");
                Set("Bubble", "#F5FFFFFF"); Set("Link", "#FF0064D2"); Set("Bar", "#17000000"); Set("Glass", "#FFFFFFFF");
            }
        }

        /// <summary>
        /// Opacité du fond du dock. Sans réglage : verre flouté, translucide s'il n'y a pas de flou, opaque si Windows coupe la transparence.
        /// </summary>
        public static double Opacity
        {
            get
            {
                var o = Liquid ? Settings.Current.LiquidOpacity : Settings.Current.Opacity;
                return SystemParameters.HighContrast ? 1 : o >= 0 ? o : !Transparency ? 1 : Liquid ? Dark ? .3 : .52 /*juste assez pour que les symboles se lisent*/ : Backdrop.Current == Backdrop.Mode.None ? .85 : .53;
            }
            set { if (Liquid) Settings.Current.LiquidOpacity = value; else Settings.Current.Opacity = value; }
        }
        public static bool Liquid => Settings.Current.Liquid && !SystemParameters.HighContrast;
        public static double Blur { get => Liquid ? Settings.Current.LiquidSoft : Settings.Current.Blur; set { if (Liquid) Settings.Current.LiquidSoft = value; else Settings.Current.Blur = value; } }
        /// <summary>Le flou est peint par Windows ; il manque si les effets de transparence sont coupés ou sans carte graphique adaptée.</summary>
        public static bool CanBlur => Transparency && (Backdrop.Current != Backdrop.Mode.None || Backdrop.Live);

        /// <summary>Le Liquid Glass complet, dessiné par Prism.</summary>
        static bool Rich => Liquid && Backdrop.Live && Prism.On;
        public static void Glass()
        {
            // Même opacité partout. Là où il y a du texte, un minimum pour qu'il se lise : plus le flou est fort, plus ça peut être transparent.
            double o = Opacity, least = !CanBlur ? .7 : Rich ? .42 - .2 * Blur /*ce verre éteint déjà lui-même ce qui gênerait la lecture*/ : Liquid ? .6 - .25 * Blur : .7 - .25 * Blur;
            Tinted("Tint", o, Dark ? "1C1C1E" : "ECECF1"); Tinted("PageTint", Math.Max(!CanBlur ? .93 : Rich ? .58 - .2 * Blur : .82 - .2 * Blur, o) /*une grande page, faite pour être lue*/, Dark ? "1C1C1E" : "F6F6F9"); Tinted("PanelTint", Math.Max(least, o), Dark ? "1C1C1E" : "F6F6F9");
            // Le trait du bord : partout pareil, ou une lumière qui en fait le tour.
            Set("StrokeIn", Dark ? "#38FFFFFF" : "#99FFFFFF"); // une surface posée dans le verre : jamais le bord lumineux
            if (Liquid) { var b = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(1, 1) }; foreach (var (at, a) in new[] { (0.0, 190), (.2, 80), (.5, Dark ? 30 : 70), (.8, 65), (1.0, 150) }) b.GradientStops.Add(new GradientStop(Color.FromArgb((byte)a, 255, 255, 255), at)); b.Freeze(); Application.Current.Resources["Stroke"] = b; Set("StrokeOuter", Dark ? "#59000000" : "#24000000"); }
            else { Set("Stroke", Dark ? "#38FFFFFF" : "#99FFFFFF"); Set("StrokeOuter", Dark ? "#80000000" : "#2E000000"); }
            if (Rich) { Set("Stroke", Dark ? "#0AFFFFFF" : "#14FFFFFF"); Set("StrokeOuter", Dark ? "#28000000" : "#18000000"); } // le verre dessine son propre bord, avec sa lumière
        }

        /// <summary>La teinte d'un verre. Le Liquid Glass la porte en lui, sous sa lumière ; sinon c'est le fond de la fenêtre. Jamais tout à fait nulle : Windows laisserait passer les clics entre les cases.</summary>
        static void Tinted(string k, double o, string rgb) { tones[k] = (Color)ColorConverter.ConvertFromString($"#{(int)(o * 255):X2}{rgb}"); Set(k, $"#{(Backdrop.Live ? 1 : Math.Max(1, (int)(o * 255))):X2}{rgb}"); }
        static readonly System.Collections.Generic.Dictionary<string, Color> tones = new System.Collections.Generic.Dictionary<string, Color>();
        public static Color Tone(string k) => tones.TryGetValue(k, out var c) ? c : Colors.Transparent;

        static void Set(string k, string c)
        {
            var b = new SolidColorBrush((Color)ColorConverter.ConvertFromString(c)); b.Freeze();
            Application.Current.Resources[k] = b;
        }

        public static void SetDark(bool dark)
        {
            using (var k = Registry.CurrentUser.CreateSubKey(Key))
            {
                k.SetValue("AppsUseLightTheme", dark ? 0 : 1, RegistryValueKind.DWord);
                k.SetValue("SystemUsesLightTheme", dark ? 0 : 1, RegistryValueKind.DWord);
            }
            Native.SendMessageTimeout(new IntPtr(0xffff), 0x1A /*WM_SETTINGCHANGE*/, IntPtr.Zero, "ImmersiveColorSet", 2, 200, out _);
        }
    }
}
