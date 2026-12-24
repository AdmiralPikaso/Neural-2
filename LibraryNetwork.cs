using Accord.Neuro;
using Accord.Neuro.Learning;

namespace Neural2;

// Библиотечная сеть на Accord.Neuro: 40 входов, 32 скрытых сигмоидных нейрона, 10 выходов.
public sealed class LibraryNetwork
{
    private const int HiddenCount = 32;
    private const double LearningRate = 0.15;
    private const double Momentum = 0.5;
    private const string ModelVersion = "Neural2-accord-v1";
    private readonly ActivationNetwork network;
    private readonly Random random;

    public LibraryNetwork(int seed = 42)
        : this(CreateNetwork(seed), seed)
    {
    }

    private LibraryNetwork(ActivationNetwork network, int seed)
    {
        this.network = network;
        random = new Random(seed);
    }

    private static ActivationNetwork CreateNetwork(int seed)
    {
        var created = new ActivationNetwork(new SigmoidFunction(1.0), Glyph.FeatureCount,
            HiddenCount, GreekAlphabet.Symbols.Count);
        // Инициализация Ксавье: стандартный Randomize() в Accord 3.8 задаёт только
        // положительные веса, из-за чего сигмоидные нейроны сразу насыщаются.
        var rng = new Random(seed);
        foreach (Layer layer in created.Layers)
        {
            double limit = Math.Sqrt(6.0 / (layer.InputsCount + layer.Neurons.Length));
            foreach (ActivationNeuron neuron in layer.Neurons)
            {
                for (int i = 0; i < neuron.Weights.Length; i++)
                    neuron.Weights[i] = (2 * rng.NextDouble() - 1) * limit;
                neuron.Threshold = (2 * rng.NextDouble() - 1) * limit;
            }
        }
        return created;
    }

    public double[] Predict(double[] features)
    {
        if (features.Length != Glyph.FeatureCount)
            throw new ArgumentException("Ожидается 40 признаков.", nameof(features));

        double[] outputs = network.Compute(features);
        double maximum = outputs.Max(), sum = 0;
        var scores = new double[outputs.Length];
        for (int i = 0; i < outputs.Length; i++)
        {
            scores[i] = Math.Exp(outputs[i] - maximum);
            sum += scores[i];
        }
        for (int i = 0; i < scores.Length; i++)
            scores[i] /= sum;
        return scores;
    }

    internal double Train(Example[] examples, int epochs)
    {
        var teacher = new BackPropagationLearning(network)
        {
            LearningRate = LearningRate,
            Momentum = Momentum
        };
        var target = new double[GreekAlphabet.Symbols.Count];
        int[] order = Enumerable.Range(0, examples.Length).ToArray();
        double error = 0;
        for (int epoch = 0; epoch < epochs; epoch++)
        {
            random.Shuffle(order.AsSpan());
            double sum = 0;
            foreach (int index in order)
            {
                var (features, label) = examples[index];
                Array.Clear(target);
                target[label] = 1;
                sum += teacher.Run(features, target);
            }
            error = sum / examples.Length;
        }
        return error;
    }

    internal void Save(string path)
    {
        string temporary = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            using (var writer = new BinaryWriter(File.Create(temporary)))
            {
                writer.Write(ModelVersion);
                foreach (Layer layer in network.Layers)
                    foreach (ActivationNeuron neuron in layer.Neurons)
                    {
                        foreach (double weight in neuron.Weights)
                            writer.Write(weight);
                        writer.Write(neuron.Threshold);
                    }
            }
            File.Move(temporary, path, overwrite: true);
        }
        finally
        {
            File.Delete(temporary);
        }
    }

    internal static LibraryNetwork Load(string path)
    {
        ActivationNetwork network = CreateNetwork(seed: 42);
        using var reader = new BinaryReader(File.OpenRead(path));
        if (reader.ReadString() != ModelVersion)
            throw new InvalidDataException("Неизвестный формат библиотечной модели.");
        foreach (Layer layer in network.Layers)
            foreach (ActivationNeuron neuron in layer.Neurons)
            {
                for (int i = 0; i < neuron.Weights.Length; i++)
                {
                    neuron.Weights[i] = reader.ReadDouble();
                    if (!double.IsFinite(neuron.Weights[i]))
                        throw new InvalidDataException("Модель содержит некорректные веса.");
                }
                neuron.Threshold = reader.ReadDouble();
                if (!double.IsFinite(neuron.Threshold))
                    throw new InvalidDataException("Модель содержит некорректные веса.");
            }
        if (reader.BaseStream.Position != reader.BaseStream.Length)
            throw new InvalidDataException("Неверный размер библиотечной модели.");
        return new LibraryNetwork(network, seed: 42);
    }
}
