using System.IO;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using FlashCap;
using ZXing;
using MediaPixelFormats = System.Windows.Media.PixelFormats;

namespace SSA.App.Services;

public sealed record CameraInfo(int Index, string Name);

/// <summary>
/// Webcam capture (FlashCap) with barcode decoding (ZXing). Frames are decoded on the capture
/// thread, one at a time; preview frames and scanned codes are raised from that thread, so
/// subscribers must marshal to the UI thread.
/// </summary>
public sealed class CameraService : IAsyncDisposable
{
    CaptureDevice? device;
    int busy;
    string lastCode = "";
    DateTime lastCodeAt;
    readonly BarcodeReaderGeneric reader = new() { AutoRotate = true, Options = { TryHarder = true } };

    public event Action<BitmapSource>? FrameReady;
    public event Action<string>? CodeScanned;

    public bool IsRunning => device != null;

    public static List<CameraInfo> List()
    {
        try
        {
            return new CaptureDevices().EnumerateDescriptors()
                .Where(d => d.Characteristics.Any(c => c.PixelFormat != FlashCap.PixelFormats.Unknown))
                .Select((d, i) => new CameraInfo(i, d.Name))
                .ToList();
        }
        catch { return []; }
    }

    public async Task StartAsync(int index)
    {
        await StopAsync();
        var descriptor = new CaptureDevices().EnumerateDescriptors()
            .Where(d => d.Characteristics.Any(c => c.PixelFormat != FlashCap.PixelFormats.Unknown))
            .ElementAtOrDefault(index) ?? throw new InvalidOperationException("Camera not found.");
        // A modest resolution is plenty for barcodes and keeps decoding fast.
        var usable = descriptor.Characteristics.Where(c => c.PixelFormat != FlashCap.PixelFormats.Unknown).ToList();
        var chosen = usable.Where(c => c.Width >= 640 && c.Width <= 1280).OrderBy(c => c.Width).ThenByDescending(c => c.FramesPerSecond).FirstOrDefault()
                     ?? usable.OrderByDescending(c => c.Width).First();
        device = await descriptor.OpenAsync(chosen, OnFrame);
        await device.StartAsync();
    }

    public async Task StopAsync()
    {
        var d = device;
        device = null;
        if (d == null) return;
        try { await d.StopAsync(); } catch { }
        await d.DisposeAsync();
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
