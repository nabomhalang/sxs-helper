namespace Sxs.Cli;

/// <summary>「--이름 값」 꼴 인자.</summary>
internal sealed class Args
{
    private readonly Dictionary<string, string> _values = new(StringComparer.Ordinal);

    public static Args Parse(string[] args)
    {
        var parsed = new Args();
        for (int i = 0; i < args.Length; i++)
        {
            if (!args[i].StartsWith("--", StringComparison.Ordinal)) throw new ArgumentException($"알 수 없는 인자: {args[i]}");
            if (i + 1 >= args.Length) throw new ArgumentException($"{args[i]} 뒤에 값이 없어요.");
            parsed._values[args[i][2..]] = args[++i];
        }
        return parsed;
    }

    public string Need(string name) => _values.TryGetValue(name, out var value) ? value : throw new ArgumentException($"--{name} 이 필요해요.");

    public string? Get(string name) => _values.GetValueOrDefault(name);

    public int Int(string name, int fallback) => _values.TryGetValue(name, out var value) ? int.Parse(value) : fallback;
}
