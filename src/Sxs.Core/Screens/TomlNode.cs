using Sxs.Core.Vision;
using Tomlyn;
using Tomlyn.Model;

namespace Sxs.Core.Screens;

/// <summary>toml 표 하나를 읽는 도우미. 값이 없거나 꼴이 다르면 어느 파일의 어느 칸인지 적어서 <see cref="GameDataException"/> 을 낸다.</summary>
internal sealed class TomlNode
{
    private readonly TomlTable _table;

    /// <summary>오류에 적을 자리 (예: 「screens.toml 의 화면 'result'」).</summary>
    public string Where { get; }

    private TomlNode(TomlTable table, string where)
    {
        _table = table;
        Where = where;
    }

    public static TomlNode Read(string path, string shownName)
    {
        if (!File.Exists(path)) throw new GameDataException($"자료 파일이 없어요: {shownName}");
        try
        {
            var table = TomlSerializer.Deserialize<TomlTable>(File.ReadAllText(path));
            return new TomlNode(table ?? new TomlTable(), shownName);
        }
        catch (TomlException e)
        {
            throw new GameDataException($"{shownName} 을 못 읽었어요: {e.Message}", e);
        }
    }

    public IEnumerable<string> Keys => _table.Keys;

    public bool Has(string key) => _table.ContainsKey(key);

    private object? Raw(string key) => _table.TryGetValue(key, out var value) ? value : null;

    private GameDataException Bad(string key, string want) => new($"{Where} 의 {key} 는 {want} 이어야 해요.");

    public string Text(string key) => Raw(key) switch
    {
        string text when text.Length > 0 => text,
        null => throw new GameDataException($"{Where} 에 {key} 가 없어요."),
        _ => throw Bad(key, "글자"),
    };

    public string TextOr(string key, string fallback) => Raw(key) switch
    {
        null => fallback,
        string text => text,
        _ => throw Bad(key, "글자"),
    };

    public int Number(string key) => Raw(key) switch
    {
        long number => checked((int)number),
        null => throw new GameDataException($"{Where} 에 {key} 가 없어요."),
        _ => throw Bad(key, "숫자"),
    };

    public int NumberOr(string key, int fallback) => Has(key) ? Number(key) : fallback;

    public bool Flag(string key) => Raw(key) switch
    {
        null => false,
        bool flag => flag,
        _ => throw Bad(key, "true 또는 false"),
    };

    /// <summary>숫자 목록. count 개가 아니면 오류. 없으면 null.</summary>
    public int[]? Numbers(string key, int count)
    {
        var raw = Raw(key);
        if (raw is null) return null;
        if (raw is not TomlArray array || array.Count != count || array.Any(v => v is not long)) throw Bad(key, $"숫자 {count}개 [..]");
        return array.Select(v => checked((int)(long)v!)).ToArray();
    }

    /// <summary>숫자 목록 (길이는 아무래도 · 하나 이상). 없으면 오류.</summary>
    public int[] NumberList(string key)
    {
        var raw = Raw(key) ?? throw new GameDataException($"{Where} 에 {key} 가 없어요.");
        if (raw is not TomlArray array || array.Count == 0 || array.Any(v => v is not long)) throw Bad(key, "숫자 목록 [..]");
        return array.Select(v => checked((int)(long)v!)).ToArray();
    }

    public int[] NeedNumbers(string key, int count) => Numbers(key, count) ?? throw new GameDataException($"{Where} 에 {key} 가 없어요.");

    public Box? BoxOr(string key) => Numbers(key, 4) is { } n ? new Box(n[0], n[1], n[2], n[3]) : null;

    public Box NeedBox(string key) => BoxOr(key) ?? throw new GameDataException($"{Where} 에 {key} 가 없어요.");

    public string[] Texts(string key)
    {
        var raw = Raw(key);
        if (raw is null) return [];
        if (raw is not TomlArray array || array.Any(v => v is not string)) throw Bad(key, "글자 목록 [..]");
        return array.Select(v => (string)v!).ToArray();
    }

    /// <summary>글자인지 (tap = "card" 처럼 숫자 목록 자리에 글자가 올 수 있는 칸).</summary>
    public bool IsText(string key) => Raw(key) is string;

    public TomlNode? Table(string key, string shown) => Raw(key) switch
    {
        null => null,
        TomlTable table => new TomlNode(table, $"{Where} 의 {shown}"),
        _ => throw Bad(key, "표"),
    };

    /// <summary>
    /// 표들 (없으면 빈 목록): [[key]] 로 적었거나 key = [{ .. }, { .. }] 로 적은 것. name 은 오류에 적을 이름을 만드는 법.
    /// </summary>
    public IReadOnlyList<TomlNode> Tables(string key, Func<TomlTable, int, string> name)
    {
        var raw = Raw(key);
        if (raw is null) return [];
        IEnumerable<TomlTable> tables = raw switch
        {
            TomlTableArray array => array,
            TomlArray array when array.All(v => v is TomlTable) => array.Cast<TomlTable>(),
            _ => throw Bad(key, "표들 ([[" + key + "]] 또는 [{ .. }, { .. }])"),
        };
        return tables.Select((table, i) => new TomlNode(table, $"{Where} 의 {name(table, i)}")).ToList();
    }
}
