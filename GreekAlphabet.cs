namespace Neural2;

public static class GreekAlphabet
{
    public static IReadOnlyList<string> Symbols { get; } =
        Array.AsReadOnly(new[] { "Α", "Γ", "Δ", "Θ", "Λ", "Ξ", "Π", "Σ", "Φ", "Ω" });

    public static IReadOnlyList<string> Names { get; } =
        Array.AsReadOnly(new[] { "Альфа", "Гамма", "Дельта", "Тета", "Лямбда",
            "Кси", "Пи", "Сигма", "Фи", "Омега" });
}
