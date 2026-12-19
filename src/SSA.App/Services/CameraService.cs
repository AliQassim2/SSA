using System.IO;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using FlashCap;
using ZXing;
using MediaPixelFormats = System.Windows.Media.PixelFormats;

namespace SSA.App.Services;

/// <summary>
/// One physical camera. Windows exposes the same webcam through several APIs (DirectShow,
/// Media Foundation, Video for Windows); <see cref="Sources"/> holds this camera's descriptors,
/// best first, so the list shows each camera once and opening can fall back to another API.
/// </summary>
public sealed record CameraInfo(string Name, IReadOnlyList<CaptureDeviceDescriptor> Sources)
{
    public override string ToString() => Name;
}

/// <summary>
/// Webcam capture (FlashCap) with barcode decoding (ZXing). Frames are decoded on the capture
/// thread, one at a time; preview frames and scanned codes are raised from that thread, so
/// subscribers must marshal to the UI thread. Start and stop are serialised.
/// </summary>
public sealed class CameraService : IAsyncDisposable
{
    CaptureDevice? device;
    int busy;
    string lastCode = "";
    DateTime lastCodeAt;
    readonly SemaphoreSlim gate = new(1, 1);
    readonly BarcodeReaderGeneric reader = new() { AutoRotate = true, Options = { TryHarder = true } };

    public event Action<BitmapSource>? FrameReady;
    public event Action<string>? CodeScanned;

    public bool IsRunning => device != null;

    // DirectShow is the most reliable here; Media Foundation's stop can fail on some drivers,
    // and Video for Windows only offers a "Default" alias that often cannot set a format.
    static int Rank(DeviceTypes t) => t switch
    {
        DeviceTypes.DirectShow => 0,
        DeviceTypes.MediaFoundation => 1,
        _ => 2,
    };

    public static List<CameraInfo> List()
    {
        try
        {
            var all = new CaptureDevices().EnumerateDescriptors()
                .Where(d => d.Characteristics.Any(c => c.PixelFormat != FlashCap.PixelFormats.Unknown))
                .ToList();
            var real = all.Where(d => d.DeviceType != DeviceTypes.VideoForWindows).ToList();
            // keep Video for Windows only when it is the sole way to reach a camera
            var used = real.Count > 0 ? real : all;
            return used
                .GroupBy(d => d.Name.Trim(), StringComparer.OrdinalIgnoreCase)
                .Select(g => new CameraInfo(g.Key, g.OrderBy(d => Rank(d.DeviceType)).ToList()))
                .ToList();
        }
        catch { return []; }
    }

    /// <summary>Opens the camera, trying each of its APIs in turn. Throws if none works.</summary>
    public async Task StartAsync(CameraInfo camera)
    {
        await gate.WaitAsync();
        try
        {
            await StopCoreAsync();
            Exception? last = null;
            foreach (var descriptor in camera.Sources)
            {
                // a camera that was just released can be busy for a moment: try twice
                for (int attempt = 0; attempt < 2; attempt++)
                {
                    try
                    {
                        var d = await descriptor.OpenAsync(Choose(descriptor), OnFrame);
                        try { await d.StartAsync(); }
                        catch { await SafeCloseAsync(d); throw; }
                        device = d;
                        return;
                    }
                    catch (Exception e)
                    {
                        last = e;
                        await Task.Delay(400);
                    }
                }
            }
            throw new CameraException(last);
        }
        finally { gate.Release(); }
    }

    public async Task StopAsync()
    {
        await gate.WaitAsync();
        try { await StopCoreAsync(); }
        finally { gate.Release(); }
    }

    async Task StopCoreAsync()
    {
        var d = device;
        device = null;
        if (d != null) await SafeCloseAsync(d);
    }

    static async Task SafeCloseAsync(CaptureDevice d)
    {
        try { await d.StopAsync(); } catch { }
        try { await d.DisposeAsync(); } catch { }
    }

    static VideoCharacteristics Choose(CaptureDeviceDescriptor descriptor)
    {
        // A modest resolution is plenty for barcodes and keeps decoding fast.
        var usable = descriptor.Characteristics.Where(c => c.PixelFormat != FlashCap.PixelFormats.Unknown).ToList();
        return usable.Where(c => c.Width >= 640 && c.Width <= 1280)
                   .OrderBy(c => c.Width).ThenByDescending(c => c.FramesPerSecond).FirstOrDefault()
               ?? usable.OrderByDescending(c => c.Width).First();
    }

    void OnFrame(PixelBufferScope scope)
    {
        if (Interlocked.Exchange(ref busy, 1) == 1) return; // still working on the previous frame
        try
        {
            byte[] data = scope.Buffer.ExtractImage(); // BMP or JPEG bytes
            var frame = BitmapFrame.Create(new MemoryStream(data), BitmapCreateOptions.None, BitmapCacheOption.OnLoad);
            var bgra = new FormatConvertedBitmap(frame, MediaPixelFormats.Bgra32, null, 0);
            int w = bgra.PixelWidth, h = bgra.PixelHeight, stride = w * 4;
            var pixels = new byte[stride * h];
            bgra.CopyPixels(pixels, stride, 0);
            var preview = BitmapSource.Create(w, h, 96, 96, MediaPixelFormats.Bgra32, null, pixels, stride);
            preview.Freeze();
            FrameReady?.Invoke(preview);

            var result = reader.Decode(new RGBLuminanceSource(pixels, w, h, RGBLuminanceSource.BitmapFormat.BGRA32));
            if (result != null && !string.IsNullOrWhiteSpace(result.Text))
            {
                // the same card held in front of the camera is reported once every 3 seconds at most
                if (result.Text != lastCode || DateTime.UtcNow - lastCodeAt > TimeSpan.FromSeconds(3))
                {
                    lastCode = result.Text;
                    lastCodeAt = DateTime.UtcNow;
                    CodeScanned?.Invoke(result.Text.Trim());
                }
            }
        }
        catch { /* a bad frame is skipped */ }
        finally { Volatile.Write(ref busy, 0); }
    }

    public ValueTask DisposeAsync() => new(StopAsync());
}

/// <summary>The camera could not be opened through any of its APIs.</summary>
public sealed class CameraException(Exception? inner)
    : Exception("تعذر تشغيل الكامرة. تأكد أنها موصولة وغير مستخدمة من برنامج آخر (مثل Zoom أو Teams أو تطبيق الكامرة).", inner);
