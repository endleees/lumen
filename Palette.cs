using System;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Xml;
using Microsoft.Win32;

namespace Lumen
{
    // The visual preferences are independent of search roots and hotkeys.
    internal sealed class Palette
    {
        public int Theme { get; set; }
        public string Accent { get; set; }
        public string Background { get; set; }
        public string Wallpaper { get; set; }
        public int WallpaperOpacity { get; set; }
        public int Transparency { get; set; }
        public bool TintHeader { get; set; }
        public bool ColorIcons { get; set; }
        public bool Compact { get; set; }
        public bool Animate { get; set; }
        public bool HyperGlass { get; set; }
        public int Frost { get; set; }
        public int Tint { get; set; }
        public int Refraction { get; set; }
        public int Saturation { get; set; }
        public int Surface { get; set; }
        internal bool IsLight { get; private set; }
        public bool ShowQuick { get; set; }
        public bool ShowStatus { get; set; }
        public int TextSize { get; set; }
        public int IconSize { get; set; }
        public string Font { get; set; }

        const string DefaultAccent = "#4CC2FF";
        internal static string FileName = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Lumen", "appearance.xml");
        static readonly PropertyInfo[] Fields = typeof(Palette).GetProperties(BindingFlags.Instance | BindingFlags.Public);
        string cachedPath;
        BitmapSource image;

        public Palette()
        {
            Theme = 2;
            Accent = DefaultAccent;
            Background = Wallpaper = "";
            WallpaperOpacity = 24;
            ShowQuick = ShowStatus = true;
            Animate = true;
            ResetGlass();
            TextSize = 14;
            IconSize = 18;
            Font = "Segoe UI";
        }

        public void ResetGlass()
        {
            Frost=52; Tint=50; Refraction=67; Saturation=62; Surface=50;
        }

        static int Clamp(int value, int lo, int hi) { return Math.Min(hi, Math.Max(lo, value)); }
        static bool ValidColor(string s)
        {
            int value;
            return s != null && s.Length == 7 && s[0] == '#' &&
                Int32.TryParse(s.Substring(1), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out value);
        }
        void Normalize()
        {
            if (Theme < 0 || Theme > 3) Theme = 2;
            if (Accent != "system" && !ValidColor(Accent)) Accent = DefaultAccent;
            if (!ValidColor(Background)) Background = "";
            if (Wallpaper == null || Wallpaper.Length > 32767) Wallpaper = "";
            if (String.IsNullOrWhiteSpace(Font) || Font.Length > 128 ||
                Font.IndexOfAny(new[] {'/', '\\', '#', ':', ',', '\r', '\n'}) >= 0) Font = "Segoe UI";
            TextSize = Clamp(TextSize, 12, 16);
            IconSize = Clamp(IconSize, 14, 22);
            WallpaperOpacity = Clamp(WallpaperOpacity, 0, 100);
            Transparency = Clamp(Transparency, 0, 48);
            Frost=Clamp(Frost,0,100);
            Tint=Clamp(Tint,0,100);
            Refraction=Clamp(Refraction,0,100);
            Saturation=Clamp(Saturation,0,100);
            Surface=Clamp(Surface,0,100);
        }

        public static Palette Load()
        {
            var result = new Palette();
            try
            {
                var options = new XmlReaderSettings { DtdProcessing=DtdProcessing.Prohibit,
                    XmlResolver=null, MaxCharactersInDocument=65536 };
                using (var stream = File.OpenRead(FileName))
                using (var input = XmlReader.Create(stream, options))
                {
                    if (input.MoveToContent() != XmlNodeType.Element || input.Name != "Appearance") return result;
                    foreach (var field in Fields)
                    {
                        string value = input.GetAttribute(field.Name);
                        int number;
                        bool flag;
                        if (value == null) continue;
                        if (field.PropertyType == typeof(string)) field.SetValue(result, value, null);
                        if (field.PropertyType == typeof(bool) && Boolean.TryParse(value, out flag))
                            field.SetValue(result, flag, null);
                        if (field.PropertyType == typeof(int) &&
                            Int32.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out number))
                            field.SetValue(result, number, null);
                    }
                    while (input.Read()) { }
                }
            }
            catch (XmlException) { return new Palette(); }
            catch (IOException) { return new Palette(); }
            catch (UnauthorizedAccessException) { return new Palette(); }
            catch (System.Security.SecurityException) { return new Palette(); }
            result.Normalize();
            return result;
        }

        public void Save()
        {
            Normalize();
            Directory.CreateDirectory(Path.GetDirectoryName(FileName));
            string tmp = FileName + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                using (var stream = new FileStream(tmp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                using (var writer = XmlWriter.Create(stream, new XmlWriterSettings { Indent=true, NewLineOnAttributes=true }))
                {
                    writer.WriteStartElement("Appearance");
                    foreach (var field in Fields)
                        writer.WriteAttributeString(field.Name, Convert.ToString(field.GetValue(this, null), CultureInfo.InvariantCulture));
                    writer.WriteEndElement();
                }
                if (File.Exists(FileName)) File.Replace(tmp, FileName, null);
                else File.Move(tmp, FileName);
            }
            finally
            {
                try { if (File.Exists(tmp)) File.Delete(tmp); }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
            }
        }

        static bool WindowsLight()
        {
            try
            {
                object value = Registry.GetValue(
                    @"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize",
                    "AppsUseLightTheme", 0);
                return value is int && (int)value != 0;
            }
            catch (System.Security.SecurityException) { return false; }
            catch (UnauthorizedAccessException) { return false; }
            catch (IOException) { return false; }
        }

        static BitmapSource DecodeWallpaper(string path)
        {
            // Only local, fully-qualified images. Never pass a URI from a config file to WPF.
            if (String.IsNullOrEmpty(path) || path.Length < 4 || path[1] != ':' ||
                (path[2] != '\\' && path[2] != '/') || path.IndexOf(':', 2) >= 0) return null;
            try
            {
                string full = Path.GetFullPath(path);
                DriveType type = new DriveInfo(Path.GetPathRoot(full)).DriveType;
                if (type != DriveType.Fixed && type != DriveType.Removable) return null;
                var file = new FileInfo(full);
                const FileAttributes skip = FileAttributes.ReparsePoint | FileAttributes.Offline | (FileAttributes)0x00440000;
                for (DirectoryInfo d=file.Directory; d!=null; d=d.Parent)
                    if ((d.Attributes & skip) != 0) return null;
                if (!file.Exists || file.Length > 64L * 1024 * 1024 || (file.Attributes & skip) != 0) return null;
                using (var f = new FileStream(full, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                {
                    var opts = BitmapCreateOptions.IgnoreColorProfile | BitmapCreateOptions.DelayCreation;
                    var frame = BitmapFrame.Create(f, opts, BitmapCacheOption.OnDemand);
                    int w = frame.PixelWidth, h = frame.PixelHeight;
                    if (w < 1 || h < 1 || (long)w * h > 64000000) return null;
                    f.Position = 0;
                    var bitmap = new BitmapImage();
                    bitmap.BeginInit();
                    bitmap.CacheOption = BitmapCacheOption.OnLoad;
                    bitmap.CreateOptions = BitmapCreateOptions.IgnoreColorProfile;
                    bitmap.StreamSource = f;
                    if (w >= h && w > 2048) bitmap.DecodePixelWidth = 2048;
                    else if (h > 2048) bitmap.DecodePixelHeight = 2048;
                    bitmap.EndInit();
                    bitmap.Freeze();
                    return bitmap;
                }
            }
            catch (Exception e)
            {
                if (e is IOException || e is UnauthorizedAccessException || e is ArgumentException ||
                    e is NotSupportedException || e is InvalidOperationException || e is FormatException ||
                    e is System.Runtime.InteropServices.COMException || e is System.Security.SecurityException)
                    return null;
                throw;
            }
        }

        static Color Hex(string hex)
        {
            int n=Int32.Parse(hex.Substring(1), NumberStyles.HexNumber, CultureInfo.InvariantCulture);
            return Color.FromRgb((byte)(n>>16), (byte)(n>>8), (byte)n);
        }
        static Color Mix(Color a, Color b, double fraction)
        {
            return Color.FromRgb((byte)Math.Round(a.R+(b.R-a.R)*fraction),
                (byte)Math.Round(a.G+(b.G-a.G)*fraction), (byte)Math.Round(a.B+(b.B-a.B)*fraction));
        }
        static double Luma(Color c) { return 0.2126*c.ScR + 0.7152*c.ScG + 0.0722*c.ScB; }
        static void Set(ResourceDictionary r, string key, Color color, double opacity=1)
        {
            color.A = (byte)Math.Round(255 * opacity);
            var old = r[key] as SolidColorBrush;
            if (old != null && old.Color == color) return;
            var brush = new SolidColorBrush(color);
            brush.Freeze();
            r[key] = brush;
        }

        // RustyFiles v1.3.5 theme.rs uses two washes over the shader output.
        // Compose them here because the list has only one WPF background.
        static double Wash(double value,double middle,double full)
        {
            return value<=.5 ? value*2*middle : middle+(value*2-1)*(full-middle);
        }

        public void Apply(Window win,bool glass=false)
        {
            Normalize();
            var r = win.Resources;
            bool light = Theme == 1 || (Theme == 0 && WindowsLight());
            bool black = Theme == 3;
            Color accent = Accent == "system" ? SystemParameters.WindowGlassColor : Hex(Accent);
            accent.A = 255;
            bool custom = Background.Length != 0 && !HyperGlass;
            Color panel = custom ? Hex(Background) : light ? Hex("#FCFCFD") : black ? Colors.Black : Hex("#191B20");
            if (custom) light = Luma(panel) > 0.18;
            IsLight=light;
            Color ink = light ? Hex("#17191E") : Hex("#F2F2F4");
            Color shell = custom ? Mix(panel, ink, .04) : light ? Hex("#F1F3F6") : black ? Colors.Black : Hex("#1E2027");
            Color card = custom ? Mix(panel, ink, .065) : light ? Hex("#F1F2F5") : black ? Hex("#111111") : Hex("#25272D");
            Color line = custom ? Mix(panel, ink, .17) : light ? Hex("#DADCE2") : black ? Hex("#292929") : Hex("#36383F");
            Color hover = custom ? Mix(panel, ink, .10) : light ? Hex("#E6E9EE") : black ? Hex("#1E1E1E") : Hex("#2B2D34");
            Color selected = custom ? Mix(panel, ink, .14) : light ? Hex("#DDE4EC") : black ? Hex("#272727") : Hex("#32353C");
            Color muted = custom ? Mix(panel,ink,.77) : light ? Hex("#565A62") : Hex("#A2A4AC");
            Color field = custom ? Mix(panel, light ? Colors.White : Colors.Black, .12)
                : light ? Colors.White : black ? Hex("#0A0A0A") : Hex("#18191D");
            // The chosen accent is also used on small icons. Ensure it contrasts with the panel.
            for(int i=0; i<10; i++)
            {
                double a=Luma(accent)+.05, b=Luma(panel)+.05;
                if (Math.Max(a,b)/Math.Min(a,b) >= 2.75) break;
                accent=Mix(accent,ink,.13);
            }
            if (!HyperGlass && cachedPath != Wallpaper)
            {
                image=DecodeWallpaper(Wallpaper);
                cachedPath=Wallpaper;
            }
            // Keep an opaque fallback until the renderer has presented a frame.
            glass = glass && HyperGlass;
            double opacity = HyperGlass ? 1 : 1 - Transparency/100.0;
            double picture = HyperGlass || image == null ? 0 : WallpaperOpacity/100.0;
            double surface = opacity * (1-picture);
            double wash = Surface/100.0;
            if(glass){
                double frameWash=light ? Wash(wash,.20,.30) : Wash(wash,.18,.40);
                double contentWash=light ? Wash(wash,.35,.50) : Wash(wash,.22,.45);
                // A completely clear pixel passes clicks through layered windows.
                surface = Math.Max(1.0/255,1-(1-frameWash)*(1-contentWash));
                opacity = .40+.30*wash;
                muted = Mix(muted,ink,.30);
            }
            if (picture > 0)
            {
                // Source-over composition: surface + (1-surface)*photoAlpha = opacity.
                double photoAlpha = Math.Min(1, opacity*picture / (1-surface));
                var brush = new ImageBrush(image) { Stretch=Stretch.UniformToFill, Opacity=photoAlpha };
                brush.Freeze();
                r["WallpaperBrush"] = brush;
            }
            else r["WallpaperBrush"] = Brushes.Transparent;
            Set(r,"Shell",shell,surface);
            Set(r,"Panel",panel,surface);
            Set(r,"Header",TintHeader ? Mix(shell,accent,.16) : shell,opacity*(1-.65*picture));
            Set(r,"Card",card,glass ? opacity : 1-.28*picture);
            Set(r,"Popup",card);
            Set(r,"Line",glass ? Mix(line,ink,.25) : line,glass ? .35 : 1);
            Set(r,"Hover",hover,glass ? .55 : 1);
            Set(r,"Selected",selected,glass ? .72 : 1);
            Set(r,"SelectionFill",glass ? Mix(selected,accent,.26) : selected,glass ? .36 : 1);
            Set(r,"Accent",accent);
            Set(r,"Ink",ink);
            Set(r,"Muted",muted);
            Set(r,"Field",field);
            Set(r,"Inverse",Luma(accent)>.179 ? Colors.Black : Colors.White);
            r["BodySize"] = (double)TextSize;
            r["SmallSize"] = (double)Math.Max(10,TextSize-2);
            r["IconSize"] = (double)IconSize;
            r["AppIconSize"] = IconSize + 6d;
            r["SearchSize"] = TextSize + 6d;
            double extra=Math.Max(0,TextSize-14);
            r["ResultHeight"] = (Compact ? 44d : 52d) + 2*extra;
            r["QuickHeight"] = (Compact ? 32d : 38d) + extra;
            if (win.FontFamily.Source != Font) win.FontFamily = new FontFamily(Font);
        }
    }
}
