using System.Drawing.Imaging;

namespace Neural2;

public sealed record Example(double[] Features, int Label);

public static class Dataset
{
    private static readonly string[] ImageExtensions = [".png", ".jpg", ".jpeg", ".bmp"];

    private static string ClassFolder(string root, bool test, int label) =>
        Path.Combine(root, test ? "test" : "train", GreekAlphabet.Symbols[label]);

    internal static void SaveImage(string root, bool test, int label, Image image)
    {
        string folder = Directory.CreateDirectory(ClassFolder(root, test, label)).FullName;
        string path = Path.Combine(folder, $"{Guid.NewGuid():N}.png");
        using var encoded = new MemoryStream();
        image.Save(encoded, ImageFormat.Png);
        using var output = new FileStream(path, FileMode.CreateNew, FileAccess.Write);
        encoded.Position = 0;
        encoded.CopyTo(output);
    }

    public static Example[] Load(string root, bool test, bool augment = false)
    {
        if (test && augment)
            throw new ArgumentException("Проверочная выборка должна содержать исходные рисунки.");
        var examples = new List<Example>();
        for (int label = 0; label < GreekAlphabet.Symbols.Count; label++)
        {
            string folder = ClassFolder(root, test, label);
            if (!Directory.Exists(folder))
                continue;
            var files = Directory.EnumerateFiles(folder)
                .Where(path => ImageExtensions.Contains(Path.GetExtension(path), StringComparer.OrdinalIgnoreCase))
                .OrderBy(path => path, StringComparer.Ordinal);
            foreach (string file in files)
            {
                using var stream = File.OpenRead(file);
                using var image = Image.FromStream(stream);
                Glyph glyph = Glyph.FromImage(image)
                    ?? throw new InvalidDataException($"Не найден символ на изображении {file}");
                examples.Add(new Example(glyph.GetFeatures(), label));
                if (!augment)
                    continue;
                examples.Add(new Example(glyph.Transform(-5, -1, 0).GetFeatures(), label));
                examples.Add(new Example(glyph.Transform(5, 1, 0).GetFeatures(), label));
                examples.Add(new Example(glyph.Transform(0, 0, 1).GetFeatures(), label));
                examples.Add(new Example(glyph.Transform(0, 0, -1).GetFeatures(), label));
            }
        }
        return examples.ToArray();
    }
}
