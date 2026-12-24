using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

namespace Neural2;

public sealed class Glyph
{
    public const int Size = 32;
    public const int FeatureCount = 40;
    private const int InkSize = 26;
    private readonly bool[,] ink;

    private Glyph(bool[,] ink) => this.ink = ink;

    public static Glyph? FromImage(Image image)
    {
        double scale = Math.Min(1, 512.0 / Math.Max(image.Width, image.Height));
        int width = Math.Max(1, (int)Math.Round(image.Width * scale));
        int height = Math.Max(1, (int)Math.Round(image.Height * scale));
        using var bitmap = new Bitmap(width, height, PixelFormat.Format24bppRgb);
        using (Graphics graphics = Graphics.FromImage(bitmap))
        {
            graphics.Clear(Color.White);
            graphics.InterpolationMode = InterpolationMode.HighQualityBilinear;
            graphics.DrawImage(image, 0, 0, width, height);
        }

        var gray = new byte[width * height];
        var histogram = new int[256];
        BitmapData data = bitmap.LockBits(new Rectangle(0, 0, width, height),
            ImageLockMode.ReadOnly, PixelFormat.Format24bppRgb);
        try
        {
            var row = new byte[3 * width];
            for (int y = 0; y < height; y++)
            {
                Marshal.Copy(IntPtr.Add(data.Scan0, y * data.Stride), row, 0, row.Length);
                for (int x = 0; x < width; x++)
                {
                    int index = 3 * x;
                    byte value = (byte)((29 * row[index] + 150 * row[index + 1]
                        + 77 * row[index + 2]) >> 8);
                    gray[y * width + x] = value;
                    histogram[value]++;
                }
            }
        }
        finally
        {
            bitmap.UnlockBits(data);
        }

        int paper = 255;
        int bright = histogram[paper];
        while (bright < gray.Length / 4 && paper > 0)
            bright += histogram[--paper];
        int threshold = Math.Min(Otsu(histogram, gray.Length), paper - 35);

        int left = width, top = height, right = -1, bottom = -1, count = 0;
        for (int y = 0; y < height; y++)
        {
            for (int x = 0; x < width; x++)
            {
                if (gray[y * width + x] > threshold)
                    continue;
                count++;
                left = Math.Min(left, x);
                right = Math.Max(right, x);
                top = Math.Min(top, y);
                bottom = Math.Max(bottom, y);
            }
        }
        if (count < Math.Max(8, gray.Length / 1000) || count > gray.Length * 0.55
            || right - left < 2 || bottom - top < 2)
            return null;

        int cropWidth = right - left + 1, cropHeight = bottom - top + 1;
        scale = (double)InkSize / Math.Max(cropWidth, cropHeight);
        int targetWidth = Math.Max(1, (int)Math.Round(cropWidth * scale));
        int targetHeight = Math.Max(1, (int)Math.Round(cropHeight * scale));
        int offsetX = (Size - targetWidth) / 2, offsetY = (Size - targetHeight) / 2;
        var normalized = new bool[Size, Size];
        for (int y = 0; y < targetHeight; y++)
        {
            for (int x = 0; x < targetWidth; x++)
            {
                int votes = 0;
                for (int dy = 0; dy < 3; dy++)
                {
                    int sourceY = top + (int)((y + (dy + 0.5) / 3) * cropHeight / targetHeight);
                    for (int dx = 0; dx < 3; dx++)
                    {
                        int sourceX = left + (int)((x + (dx + 0.5) / 3) * cropWidth / targetWidth);
                        if (gray[sourceY * width + sourceX] <= threshold)
                            votes++;
                    }
                }
                normalized[offsetY + y, offsetX + x] = votes >= 3;
            }
        }
        return new Glyph(normalized);
    }

    public double[] GetFeatures()
    {
        const int cell = Size / 4;
        const int lines = 12;
        var features = new double[FeatureCount];
        for (int y = 0; y < Size; y++)
            for (int x = 0; x < Size; x++)
                if (ink[y, x])
                    features[(y / cell) * 4 + x / cell] += 1.0 / (cell * cell);

        for (int i = 0; i < lines; i++)
        {
            int position = (2 * i + 1) * Size / (2 * lines);
            int horizontal = 0, vertical = 0;
            for (int j = 1; j < Size; j++)
            {
                if (ink[position, j] != ink[position, j - 1])
                    horizontal++;
                if (ink[j, position] != ink[j - 1, position])
                    vertical++;
            }
            features[16 + i] = horizontal / (Size - 1.0);
            features[28 + i] = vertical / (Size - 1.0);
        }
        return features;
    }

    public Bitmap ToBitmap()
    {
        var bitmap = new Bitmap(Size, Size);
        for (int y = 0; y < Size; y++)
            for (int x = 0; x < Size; x++)
                bitmap.SetPixel(x, y, ink[y, x] ? Color.Black : Color.White);
        return bitmap;
    }

    internal Glyph Transform(double degrees, int shiftX, int shiftY)
    {
        double radians = degrees * Math.PI / 180;
        double cos = Math.Cos(radians), sin = Math.Sin(radians);
        double center = (Size - 1) / 2.0;
        var transformed = new bool[Size, Size];
        for (int y = 0; y < Size; y++)
        {
            for (int x = 0; x < Size; x++)
            {
                double dx = x - center - shiftX, dy = y - center - shiftY;
                int sx = (int)Math.Round(center + cos * dx + sin * dy);
                int sy = (int)Math.Round(center - sin * dx + cos * dy);
                transformed[y, x] = sx >= 0 && sx < Size && sy >= 0 && sy < Size && ink[sy, sx];
            }
        }
        return new Glyph(transformed);
    }

    private static int Otsu(int[] histogram, int total)
    {
        double sum = 0;
        for (int level = 0; level < histogram.Length; level++)
            sum += level * (double)histogram[level];

        int count = 0, threshold = 0;
        double partial = 0, bestSeparation = 0;
        for (int level = 0; level < histogram.Length; level++)
        {
            count += histogram[level];
            partial += level * (double)histogram[level];
            if (count == 0 || count == total)
                continue;
            double difference = partial / count - (sum - partial) / (total - count);
            double separation = count * (double)(total - count) * difference * difference;
            if (separation > bestSeparation)
            {
                bestSeparation = separation;
                threshold = level;
            }
        }
        return threshold;
    }
}
