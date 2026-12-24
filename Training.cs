namespace Neural2;

internal static class Training
{
    private const int Epochs = 300;

    internal static (StudentNetwork Student, LibraryNetwork Library, string Report) Run(
        string dataFolder, string modelPath, string libraryModelPath)
    {
        Example[] train = Dataset.Load(dataFolder, test: false, augment: true);
        int[] missing = Enumerable.Range(0, GreekAlphabet.Symbols.Count)
            .Except(train.Select(example => example.Label)).ToArray();
        if (missing.Length > 0)
            throw new InvalidOperationException("Нужны обучающие примеры для букв "
                + string.Join(", ", missing.Select(i => GreekAlphabet.Symbols[i])) + ".");

        Example[] test = Dataset.Load(dataFolder, test: true);
        var student = new StudentNetwork();
        int[] order = Enumerable.Range(0, train.Length).ToArray();
        double loss = 0;
        for (int epoch = 0; epoch < Epochs; epoch++)
            loss = student.TrainEpoch(train, order);
        if (!double.IsFinite(loss))
            throw new InvalidOperationException("Ошибка обучения самописной сети достигла недопустимого значения.");

        var library = new LibraryNetwork();
        double libraryLoss = library.Train(train, Epochs);
        if (!double.IsFinite(libraryLoss))
            throw new InvalidOperationException("Ошибка обучения библиотечной сети достигла недопустимого значения.");

        student.Save(modelPath);
        library.Save(libraryModelPath);
        string report = $"Эпохи  {Epochs}\r\nПримеры с вариациями  {train.Length}\r\n"
            + $"Ошибка обучения (самописная)  {loss:F4}\r\n"
            + $"Ошибка обучения (Accord.Neuro)  {libraryLoss:F4}\r\n\r\n"
            + "Самописная сеть:\r\n" + Evaluate(student.Predict, test) + "\r\n\r\n"
            + "Библиотечная сеть Accord.Neuro:\r\n" + Evaluate(library.Predict, test);
        return (student, library, report);
    }

    private static string Evaluate(Func<double[], double[]> predict, Example[] test)
    {
        if (test.Length == 0)
            return "Проверочная выборка пуста.";

        int count = GreekAlphabet.Symbols.Count;
        var matrix = new int[count, count];
        int correct = 0;
        foreach (Example example in test)
        {
            double[] scores = predict(example.Features);
            int prediction = Array.IndexOf(scores, scores.Max());
            matrix[example.Label, prediction]++;
            if (prediction == example.Label)
                correct++;
        }

        var report = new List<string> { $"Точность  {(double)correct / test.Length:P1} ({correct}/{test.Length})", "" };
        for (int label = 0; label < count; label++)
        {
            int total = Enumerable.Range(0, count).Sum(i => matrix[label, i]);
            string errors = string.Join(", ", Enumerable.Range(0, count)
                .Where(i => i != label && matrix[label, i] > 0)
                .Select(i => $"{GreekAlphabet.Symbols[i]} ×{matrix[label, i]}"));
            string line = total == 0 ? "нет примеров" : $"{matrix[label, label]}/{total}";
            report.Add($"{GreekAlphabet.Symbols[label]}  {line}" + (errors.Length == 0 ? "" : $"  →  {errors}"));
        }
        return string.Join("\r\n", report);
    }
}
