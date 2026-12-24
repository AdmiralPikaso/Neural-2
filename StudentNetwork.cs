namespace Neural2;

// Инициализация Ксавье и SGD с импульсом адаптированы из NeuralPuzzle.
public sealed class StudentNetwork
{
    private const int HiddenCount = 32;
    private const double LearningRate = 0.06;
    private const double Momentum = 0.8;
    private const string ModelVersion = "Neural2-greek-v1";
    private readonly double[][] hiddenWeights;
    private readonly double[][] outputWeights;
    private readonly double[][] hiddenUpdates;
    private readonly double[][] outputUpdates;
    private readonly Random random;

    public StudentNetwork(int seed = 42)
    {
        random = new Random(seed);
        hiddenWeights = CreateWeights(Glyph.FeatureCount, HiddenCount);
        outputWeights = CreateWeights(HiddenCount, GreekAlphabet.Symbols.Count);
        hiddenUpdates = CreateBuffer(Glyph.FeatureCount, HiddenCount);
        outputUpdates = CreateBuffer(HiddenCount, GreekAlphabet.Symbols.Count);
    }

    public double[] Predict(double[] features)
    {
        if (features.Length != Glyph.FeatureCount)
            throw new ArgumentException("Ожидается 40 признаков.", nameof(features));
        var hidden = new double[HiddenCount];
        var scores = new double[GreekAlphabet.Symbols.Count];
        Forward(features, hidden, scores);
        return scores;
    }

    internal double TrainEpoch(Example[] examples, int[] order)
    {
        random.Shuffle(order.AsSpan());
        var hidden = new double[HiddenCount];
        var hiddenDelta = new double[HiddenCount];
        var scores = new double[GreekAlphabet.Symbols.Count];
        double loss = 0;
        foreach (int index in order)
        {
            var (input, label) = examples[index];
            Forward(input, hidden, scores);
            loss -= Math.Log(Math.Max(scores[label], 1e-15));

            // Для softmax и перекрёстной энтропии сигнал равен target - score.
            for (int output = 0; output < scores.Length; output++)
                scores[output] = (output == label ? 1 : 0) - scores[output];

            for (int neuron = 0; neuron < hidden.Length; neuron++)
            {
                double signal = 0;
                for (int output = 0; output < scores.Length; output++)
                    signal += outputWeights[output][neuron] * scores[output];
                hiddenDelta[neuron] = signal * hidden[neuron] * (1 - hidden[neuron]);
            }

            Update(hiddenWeights, hiddenUpdates, input, hiddenDelta);
            Update(outputWeights, outputUpdates, hidden, scores);
        }
        return loss / examples.Length;
    }

    private void Forward(double[] input, double[] hidden, double[] scores)
    {
        for (int i = 0; i < hidden.Length; i++)
            hidden[i] = 1.0 / (1.0 + Math.Exp(-WeightedSum(input, hiddenWeights[i])));
        for (int i = 0; i < scores.Length; i++)
            scores[i] = WeightedSum(hidden, outputWeights[i]);

        double maximum = scores.Max(), sum = 0;
        for (int i = 0; i < scores.Length; i++)
        {
            scores[i] = Math.Exp(scores[i] - maximum);
            sum += scores[i];
        }
        for (int i = 0; i < scores.Length; i++)
            scores[i] /= sum;
    }

    private static double WeightedSum(double[] input, double[] weights)
    {
        double sum = weights[input.Length];
        for (int i = 0; i < input.Length; i++)
            sum += input[i] * weights[i];
        return sum;
    }

    private static void Update(double[][] weights, double[][] previous, double[] input, double[] deltas)
    {
        for (int neuron = 0; neuron < weights.Length; neuron++)
        {
            double step = LearningRate * deltas[neuron];
            for (int i = 0; i < input.Length; i++)
            {
                double update = step * input[i] + Momentum * previous[neuron][i];
                weights[neuron][i] += update;
                previous[neuron][i] = update;
            }
            int bias = input.Length;
            double biasUpdate = step + Momentum * previous[neuron][bias];
            weights[neuron][bias] += biasUpdate;
            previous[neuron][bias] = biasUpdate;
        }
    }

    private static double[][] CreateBuffer(int inputs, int outputs) =>
        Enumerable.Range(0, outputs).Select(_ => new double[inputs + 1]).ToArray();

    private double[][] CreateWeights(int inputs, int outputs)
    {
        double limit = Math.Sqrt(6.0 / (inputs + outputs));
        double[][] weights = CreateBuffer(inputs, outputs);
        foreach (double[] neuron in weights)
            for (int i = 0; i < inputs; i++)
                neuron[i] = (2 * random.NextDouble() - 1) * limit;
        return weights;
    }

    internal void Save(string path)
    {
        string temporary = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            using (var writer = new BinaryWriter(File.Create(temporary)))
            {
                writer.Write(ModelVersion);
                foreach (double[] neuron in hiddenWeights.Concat(outputWeights))
                    foreach (double weight in neuron)
                        writer.Write(weight);
            }
            File.Move(temporary, path, overwrite: true);
        }
        finally
        {
            File.Delete(temporary);
        }
    }

    internal static StudentNetwork Load(string path)
    {
        var model = new StudentNetwork();
        using var reader = new BinaryReader(File.OpenRead(path));
        if (reader.ReadString() != ModelVersion)
            throw new InvalidDataException("Неизвестный формат модели.");
        foreach (double[] neuron in model.hiddenWeights.Concat(model.outputWeights))
        {
            for (int i = 0; i < neuron.Length; i++)
            {
                neuron[i] = reader.ReadDouble();
                if (!double.IsFinite(neuron[i]))
                    throw new InvalidDataException("Модель содержит некорректные веса.");
            }
        }
        if (reader.BaseStream.Position != reader.BaseStream.Length)
            throw new InvalidDataException("Неверный размер модели.");
        return model;
    }
}
