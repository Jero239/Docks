using System.Collections.Concurrent;
using System.Reflection;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Docks
{
    /// <summary>Les icônes des applications du dock, dessinées par tools/icones.js.</summary>
    static class AppIcon
    {
        static readonly ConcurrentDictionary<string, ImageSource> all = new ConcurrentDictionary<string, ImageSource>();
        public static ImageSource Of(string name) => all.GetOrAdd(name, n =>
        {
            using (var s = Assembly.GetExecutingAssembly().GetManifestResourceStream("icones/" + n)) { var b = new BitmapImage(); b.BeginInit(); b.CacheOption = BitmapCacheOption.OnLoad; b.StreamSource = s; b.EndInit(); b.Freeze(); return b; }
        });
    }
}
