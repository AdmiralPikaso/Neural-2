using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using Windows.Media.Capture;
using Windows.Media.Capture.Frames;
using Windows.Media.MediaProperties;
using Windows.Storage.Streams;

namespace Neural2;

internal sealed class WebCamera : IDisposable
{
    private readonly MediaCapture capture = new();
    private MediaFrameReader? reader;
    private byte[] pixels = [];

    public async Task StartAsync()
    {
        await capture.InitializeAsync(new MediaCaptureInitializationSettings
        {
            StreamingCaptureMode = StreamingCaptureMode.Video,
            MemoryPreference = MediaCaptureMemoryPreference.Cpu,
            SharingMode = MediaCaptureSharingMode.SharedReadOnly
        });

        MediaFrameSource source = capture.FrameSources.Values
            .Where(item => item.Info.SourceKind == MediaFrameSourceKind.Color)
            .OrderBy(item => item.Info.MediaStreamType == MediaStreamType.VideoPreview ? 0 : 1)
            .FirstOrDefault() ?? throw new InvalidOperationException("Цветная камера не найдена.");
        reader = await capture.CreateFrameReaderAsync(source, MediaEncodingSubtypes.Bgra8);
        MediaFrameReaderStartStatus status = await reader.StartAsync();
        if (status != MediaFrameReaderStartStatus.Success)
            throw new InvalidOperationException($"Не удалось запустить захват ({status}).");
    }

    public Bitmap? TryGetFrame()
    {
        using MediaFrameReference? frame = reader?.TryAcquireLatestFrame();
        using var source = frame?.VideoMediaFrame?.SoftwareBitmap;
        if (source is null)
            return null;

        int width = source.PixelWidth, height = source.PixelHeight, stride = width * 4;
        int size = stride * height;
        if (pixels.Length != size)
            pixels = new byte[size];
        var buffer = new Windows.Storage.Streams.Buffer((uint)size) { Length = (uint)size };
        source.CopyToBuffer(buffer);
        using (DataReader dataReader = DataReader.FromBuffer(buffer))
            dataReader.ReadBytes(pixels);

        var bitmap = new Bitmap(width, height, PixelFormat.Format32bppRgb);
        try
        {
            BitmapData data = bitmap.LockBits(new Rectangle(0, 0, width, height),
                ImageLockMode.WriteOnly, PixelFormat.Format32bppRgb);
            try
            {
                for (int y = 0; y < height; y++)
                    Marshal.Copy(pixels, y * stride, IntPtr.Add(data.Scan0, y * data.Stride), stride);
            }
            finally
            {
                bitmap.UnlockBits(data);
            }
            return bitmap;
        }
        catch
        {
            bitmap.Dispose();
            throw;
        }
    }

    public void Dispose()
    {
        reader?.Dispose();
        capture.Dispose();
    }
}
