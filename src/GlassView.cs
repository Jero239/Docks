using System;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
using WinForms = System.Windows.Forms;

namespace Docks
{
    /// <summary>Un mini écran dans les Réglages : le vrai fond d'écran, et les docks dessus avec l'opacité et le flou en train d'être réglés.</summary>
    class GlassView : Border
    {
        const double High = 190, Round = 10, Away = 10; readonly Border clip = new Border(), back = new Border(); readonly BlurEffect blur = new BlurEffect { RenderingBias = RenderingBias.Quality }; readonly Border[] bars; BitmapSource seen; string under;

        public GlassView(WinForms.Screen screen)
        {
            Height = High; Margin = new Thickness(6); ClipToBounds = true; AutomationProperties.SetName(this, "Aperçu du verre"); AutomationProperties.SetAutomationId(this, "glass-view");
            back.Background = clip.Background = new LinearGradientBrush(Color.FromRgb(0x3E, 0x6B, 0xD8), Color.FromRgb(0xE2, 0x7B, 0x8F), 40); clip.Effect = blur; Load();
            bars = new[] { Bar(Orientation.Vertical, 4), Bar(Orientation.Horizontal, 7) }; bars[0].HorizontalAlignment = HorizontalAlignment.Right; bars[0].VerticalAlignment = VerticalAlignment.Center; bars[0].Margin = new Thickness(0, 0, Away, 0); bars[1].HorizontalAlignment = HorizontalAlignment.Center; bars[1].VerticalAlignment = VerticalAlignment.Bottom; bars[1].Margin = new Thickness(0, 0, 0, Away);
            // L'image floutée est la même, posée au même endroit, et ne se voit que sous les docks.
            var soft = new Grid { Children = { clip } }; var all = new Grid { Children = { back, soft, bars[0], bars[1] } }; Child = all;
            SizeChanged += (s, e) =>
            {
                all.Clip = new RectangleGeometry(new Rect(all.RenderSize), Metric.Card - 2, Metric.Card - 2); all.UpdateLayout(); var g = new GeometryGroup { FillRule = FillRule.Nonzero }; foreach (var b in bars) g.Children.Add(new RectangleGeometry(new Rect(b.TranslatePoint(new Point(), all), b.RenderSize), Round, Round)); soft.Clip = g;
            };
            Update();
            BitmapSource Desk() { try { return Mission.Desk(screen, 900); } catch (Exception e) { Log.Write("Aperçu du bureau", e); return null; } }
            async void Load() { try { var i = await Task.Run(() => Desk() ?? Mission.Sharp(screen, 900)); if (i == null) return; seen = i; back.Background = clip.Background = new ImageBrush(i) { Stretch = Stretch.UniformToFill }; Update(); } catch (Exception e) { Log.Write("Aperçu du verre", e); } }
        }
        static Border Bar(Orientation way, int many)
        {
            var row = new StackPanel { Orientation = way, Margin = new Thickness(4) }; var colors = new[] { "#0A84FF", "#30D158", "#FF9F0A", "#FF375F", "#BF5AF2", "#64D2FF", "#FFD60A" };
            foreach (var c in colors.Take(many)) { var top = (Color)ColorConverter.ConvertFromString(c); row.Children.Add(new Border { Width = 20, Height = 20, Margin = new Thickness(way == Orientation.Vertical ? 0 : 2.5, way == Orientation.Vertical ? 2.5 : 0, way == Orientation.Vertical ? 0 : 2.5, way == Orientation.Vertical ? 2.5 : 0), CornerRadius = new CornerRadius(5.5), Background = new LinearGradientBrush(Tint.Mix(top, Colors.White, .2), top, 90) }); }
            return new Border { CornerRadius = new CornerRadius(Round), BorderThickness = new Thickness(1), Child = row };
        }
        /// <summary>Ce que le Liquid Glass fait des couleurs derrière lui : le même calcul que Prism.</summary>
        static BitmapSource Through(BitmapSource b, bool dark)
        {
            int w = b.PixelWidth, h = b.PixelHeight; var px = Pixels(b); double strong = dark ? 1.3 : 1.18, k = dark ? .4 : .5;
            for (int i = 0; i < px.Length; i += 4)
            {
                double B = px[i] / 255.0, G = px[i + 1] / 255.0, R = px[i + 2] / 255.0; if (!dark) { B = 1 - B; G = 1 - G; R = 1 - R; } double l = .213 * R + .715 * G + .072 * B, most = Math.Max(R, Math.Max(G, B)), f = 1 / (1 + k * (1 - .5 * (most - Math.Min(R, Math.Min(G, B))) / Math.Max(most, .02)) * l * Math.Sqrt(l));
                byte To(double v) { v = Math.Max(0, l + (v - l) * strong) * f; v = dark ? v + .02 : 1.02 - v; return (byte)Math.Round(255 * Math.Max(0, Math.Min(1, v))); } px[i] = To(B); px[i + 1] = To(G); px[i + 2] = To(R);
            }
            var to = BitmapSource.Create(w, h, 96, 96, PixelFormats.Bgr32, null, px, 4 * w); to.Freeze(); return to;
        }
        static byte[] Pixels(BitmapSource b) { if (b.Format != PixelFormats.Bgr32) b = new FormatConvertedBitmap(b, PixelFormats.Bgr32, null, 0); var px = new byte[4 * b.PixelWidth * b.PixelHeight]; b.CopyPixels(px, 4 * b.PixelWidth, 0); return px; }
        /// <summary>La clarté du bas de l'image, là où est le dock.</summary>
        static double Light(BitmapSource b) { var px = Pixels(b); double sum = 0; int n = 0; for (int i = px.Length / 4 * 3 / 4 * 4; i < px.Length; i += 28) { sum += .072 * px[i] + .715 * px[i + 1] + .213 * px[i + 2]; n++; } return sum / (255.0 * n); }
        double light = -1; bool Dark => Theme.Liquid && light >= 0 ? Prism.Darkens(Theme.Dark, light) : Theme.Dark;
        /// <summary>Suit les réglages tels qu'ils sont.</summary>
        public void Update()
        {
            if (seen != null && light < 0) light = Light(seen); bool dark = Dark; var now = $"{Theme.Liquid} {dark}"; if (seen != null && now != under) { under = now; clip.Background = new ImageBrush(Theme.Liquid ? Through(seen, dark) : seen) { Stretch = Stretch.UniformToFill }; }
            blur.Radius = Theme.CanBlur ? 16 * Theme.Blur : 0; clip.Effect = blur.Radius < .2 ? null : blur; var tone = Theme.Tone("Tint", dark); if (tone.A == 0 && Theme.Opacity > .01) tone = dark ? Color.FromRgb(0x1C, 0x1C, 0x1E) : Color.FromRgb(0xEC, 0xEC, 0xF1); tone.A = (byte)Math.Round(255 * Theme.Open(dark)); byte A(double k) => (byte)Math.Round(255 * k);
            foreach (var b in bars) { b.Background = new SolidColorBrush(tone); b.BorderBrush = Theme.Liquid ? new LinearGradientBrush(new GradientStopCollection { new GradientStop(Color.FromArgb(A(.9), 255, 255, 255), 0), new GradientStop(Color.FromArgb(A(.25), 255, 255, 255), .4), new GradientStop(Color.FromArgb(A(.2), 255, 255, 255), .65), new GradientStop(Color.FromArgb(A(.7), 255, 255, 255), 1) }, 50) : (Brush)new SolidColorBrush(Color.FromArgb(A(dark ? .16 : .5), 255, 255, 255)); }
        }
    }
}
