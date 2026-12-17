using PdfSharp.Fonts;

namespace ProHorizon.TaskPortal.Infrastructure;

/// <summary>
/// Font setup for PDF exports. On Windows PDFsharp uses the installed Windows fonts (Arial). Elsewhere (the Linux
/// container on Render) it reads TrueType files from disk: Liberation Sans (metric-compatible with Arial, installed by
/// the Dockerfile via fonts-liberation), then DejaVu Sans, then Arial if present.
/// Set App:PdfFonts = "Files" to use the file-based resolver on Windows too, App:PdfFontDir to add a font folder.
/// </summary>
public static class PdfFonts
{
    static readonly object Gate = new();
    static bool ready;

    public static void EnsureConfigured()
    {
        if (ready) return;
        lock (Gate)
        {
            if (ready) return;
            if (OperatingSystem.IsWindows() && !AppConfig.PdfFontsFromFiles) GlobalFontSettings.UseWindowsFontsUnderWindows = true;
            else GlobalFontSettings.FontResolver = new FileFontResolver(AppConfig.PdfFontDir);
            ready = true;
        }
    }

    sealed class FileFontResolver : IFontResolver
    {
        static readonly Dictionary<string, string[]> Faces = new()
        {
            ["Regular"] = new[] { "LiberationSans-Regular.ttf", "DejaVuSans.ttf", "arial.ttf" },
            ["Bold"] = new[] { "LiberationSans-Bold.ttf", "DejaVuSans-Bold.ttf", "arialbd.ttf" },
            ["Italic"] = new[] { "LiberationSans-Italic.ttf", "DejaVuSans-Oblique.ttf", "ariali.ttf" },
            ["BoldItalic"] = new[] { "LiberationSans-BoldItalic.ttf", "DejaVuSans-BoldOblique.ttf", "arialbi.ttf" },
        };
        readonly Dictionary<string, string> files = new(StringComparer.OrdinalIgnoreCase);   // file name -> full path
        readonly Dictionary<string, byte[]> cache = new();

        public FileFontResolver(string? extraDir)
        {
            var dirs = new[] { extraDir, Path.Combine(AppContext.BaseDirectory, "fonts"), "/usr/share/fonts", "/usr/local/share/fonts",
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "Fonts") };
            foreach (var d in dirs.Where(d => !string.IsNullOrWhiteSpace(d) && Directory.Exists(d)))
                foreach (var f in Directory.EnumerateFiles(d!, "*.ttf", SearchOption.AllDirectories))
                    files.TryAdd(Path.GetFileName(f), f);
            foreach (var (face, names) in Faces)
                if (!names.Any(files.ContainsKey))
                    throw new InvalidOperationException($"No font found for PDF exports ({face}). Install fonts-liberation (Linux) or set App:PdfFontDir to a folder containing {names[0]}.");
        }

        public FontResolverInfo? ResolveTypeface(string familyName, bool isBold, bool isItalic) =>
            new(isBold && isItalic ? "BoldItalic" : isBold ? "Bold" : isItalic ? "Italic" : "Regular");

        public byte[]? GetFont(string faceName)
        {
            lock (cache)
            {
                if (cache.TryGetValue(faceName, out var b)) return b;
                var name = Faces[faceName].First(files.ContainsKey);
                return cache[faceName] = File.ReadAllBytes(files[name]);
            }
        }
    }
}
