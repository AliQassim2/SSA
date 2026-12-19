using System.IO;
using System.Windows;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Imaging;

// Renders the logo mark from Brand.xaml at each icon size and packs them into one .ico
// (PNG-compressed entries, supported since Windows Vista). Also writes docs/logo.png.
string root = args.Length > 0 ? args[0] : Directory.GetCurrentDirectory();
string brand = Path.Combine(root, "src", "SSA.App", "Themes", "Brand.xaml");
string ico = Path.Combine(root, "src", "SSA.App", "app.ico");
string png = Path.Combine(root, "docs", "logo.png");

Exception? error = null;
var thread = new Thread(() =>
{
    try
    {
        using var s = File.OpenRead(brand);
        var dict = (ResourceDictionary)XamlReader.Load(s);
        var logo = (DrawingImage)dict["LogoMark"];

        int[] sizes = [16, 20, 24, 32, 40, 48, 64, 128, 256];
        var images = sizes.Select(size => Png(Render(logo, size))).ToList();
        WriteIco(ico, sizes, images);
        Directory.CreateDirectory(Path.GetDirectoryName(png)!);
        File.WriteAllBytes(png, Png(Render(logo, 512)));
        Console.WriteLine($"wrote {ico} ({sizes.Length} sizes) and {png}");
    }
    catch (Exception e) { error = e; }
});
thread.SetApartmentState(ApartmentState.STA);
thread.Start();
thread.Join();
if (error != null) { Console.Error.WriteLine(error); return 1; }
return 0;

static BitmapSource Render(DrawingImage logo, int size)
{
    var visual = new DrawingVisual();
    using (var dc = visual.RenderOpen())
        dc.DrawImage(logo, new Rect(0, 0, size, size));
    var bmp = new RenderTargetBitmap(size, size, 96, 96, PixelFormats.Pbgra32);
    bmp.Render(visual);
    return bmp;
}

static byte[] Png(BitmapSource bmp)
{
    var enc = new PngBitmapEncoder();
    enc.Frames.Add(BitmapFrame.Create(bmp));
    using var ms = new MemoryStream();
    enc.Save(ms);
    return ms.ToArray();
}

static void WriteIco(string path, int[] sizes, List<byte[]> images)
{
    using var w = new BinaryWriter(File.Create(path));
    w.Write((short)0); w.Write((short)1); w.Write((short)sizes.Length); // ICONDIR
    int offset = 6 + 16 * sizes.Length;
    for (int i = 0; i < sizes.Length; i++) // ICONDIRENTRY
    {
        w.Write((byte)(sizes[i] >= 256 ? 0 : sizes[i]));
        w.Write((byte)(sizes[i] >= 256 ? 0 : sizes[i]));
        w.Write((byte)0); w.Write((byte)0);
        w.Write((short)1); w.Write((short)32);
        w.Write(images[i].Length); w.Write(offset);
        offset += images[i].Length;
    }
    foreach (var img in images) w.Write(img);
}
