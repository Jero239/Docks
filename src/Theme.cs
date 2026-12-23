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
            var solid = Transparency ? "" : "FF";
            if (Dark)
            {
                Set("Tint", solid == "" ? "#8C1C1C1E" : "#FF1C1C1E"); Set("PanelTint", solid == "" ? "#B31C1C1E" : "#FF1C1C1E");
                Set("Fg", "#FFFFFFFF"); Set("Fg2", "#B3FFFFFF");
                Set("Fill", "#24FFFFFF"); Set("FillHover", "#33FFFFFF"); Set("Card", "#14FFFFFF");
                Set("Track", "#33FFFFFF"); Set("Stroke", "#38FFFFFF"); Set("StrokeOuter", "#80000000"); Set("Sep", "#40FFFFFF");
                Set("Accent", "#FF0A84FF"); Set("Red", "#FFFF453A"); Set("Green", "#FF30D158"); Set("Orange", "#FFFF9F0A"); Set("Indigo", "#FF5E5CE6");
                Set("Bubble", "#F02C2C2E");
            }
            else
            {
                Set("Tint", solid == "" ? "#80F2F2F7" : "#FFF2F2F7"); Set("PanelTint", solid == "" ? "#BFF6F6F9" : "#FFF6F6F9");
                Set("Fg", "#FF1D1D1F"); Set("Fg2", "#B31D1D1F");
                Set("Fill", "#14000000"); Set("FillHover", "#21000000"); Set("Card", "#73FFFFFF");
                Set("Track", "#26000000"); Set("Stroke", "#99FFFFFF"); Set("StrokeOuter", "#2E000000"); Set("Sep", "#30000000");
                Set("Accent", "#FF007AFF"); Set("Red", "#FFD70015"); Set("Green", "#FF248A3D"); Set("Orange", "#FFC93400"); Set("Indigo", "#FF5856D6");
                Set("Bubble", "#F5FFFFFF");
            }
        }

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
