using System.Globalization;
using System.Text.Encodings.Web;
using System.Text.Json;
using Sxs.Core.Vision;

namespace Sxs.Core.People;

/// <summary>거절할 사람 한 명. name = 이름(적은 것 또는 읽은 것) · sig = 이름 그림 파일(blacklist 폴더 안 · 없으면 이름으로만 맞춘다) ·
/// from = 최근 만난 사람에서 골랐으면 그 그림 파일 이름 · added = 넣은 때.</summary>
public sealed record BlackPerson(string Id, string Name, string Sig, string From, string Added);

/// <summary>수락 화면에서 본 사람 한 명의 기록. time = 본 때 · read = 읽은 글자(못 읽었으면 빈칸) · sig = 이름 그림 파일(seen 폴더 안).</summary>
public sealed record SeenPerson(string Time, string Read, string Sig);

/// <summary>수락 화면에서 방금 본 (나를 뺀) 한 사람. Text = 대표로 보여 줄 글자 · Texts = 여러 가지로 읽은 글자 전부 · Sig = 이름 그림.</summary>
public sealed record MetPerson(int Slot, string Text, IReadOnlyList<string> Texts, NameSig? Sig);

/// <summary>
/// 블랙리스트 · 최근 만난 사람 파일. PowerShell 판의 lib/blacklist.ps1 과 **같은 파일 꼴**이라 그쪽 폴더의 것을 그대로 가져올 수 있다.
/// <code>
/// blacklist.json  { "people": [ { "id", "name", "sig", "from", "added" } ] }   그림은 blacklist 폴더
/// seen.json       { "people": [ { "time", "read", "sig" } ] }                  새것이 위 · 40명까지 · 그림은 seen 폴더
/// </code>
/// 이 파일들에는 같이 매칭된 다른 사람의 닉네임 · 이름 그림이 들어간다. 이 컴퓨터에만 두고 어디로도 보내지 않는다.
/// </summary>
public sealed class PeopleStore
{
    /// <summary>최근 만난 사람은 이만큼만 남긴다.</summary>
    public const int SeenKeep = 40;

    private static readonly JsonSerializerOptions Json = new()
    {
        WriteIndented = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,      // 한글 이름을 \uXXXX 로 바꾸지 않는다 (파일을 사람이 볼 수 있게)
    };

    public PeopleStore(string dir)
    {
        Dir = dir;
    }

    public string Dir { get; }
    public string BlackFile => Path.Combine(Dir, "blacklist.json");
    public string BlackDir => Path.Combine(Dir, "blacklist");
    public string SeenFile => Path.Combine(Dir, "seen.json");
    public string SeenDir => Path.Combine(Dir, "seen");

    /// <summary>읽다가 깨진 파일을 만나 옮겨 둔 곳들 (지우지 않고 「.bad」 를 붙여 둔다).</summary>
    public List<string> Quarantined { get; } = [];

    // ---------- 블랙리스트 ----------

    /// <summary>거절할 사람들. 이름도 그림도 없는 줄은 뺀다.</summary>
    public IReadOnlyList<BlackPerson> Black() =>
        [.. People(BlackFile)
            .Select(p => new BlackPerson(Text(p, "id"), Text(p, "name"), Text(p, "sig"), Text(p, "from"), Text(p, "added")))
            .Where(p => p.Name.Length > 0 || p.Sig.Length > 0)];

    private void SaveBlack(IEnumerable<BlackPerson> people) =>
        Write(BlackFile, people.Select(p => new Dictionary<string, string>
        {
            ["id"] = p.Id, ["name"] = p.Name, ["sig"] = p.Sig, ["from"] = p.From, ["added"] = p.Added,
        }));

    private static string NewId() => Guid.NewGuid().ToString("N")[..10];

    /// <summary>이름을 적어서 넣는다. 빈 이름이거나 같은 이름(그림 없는 것)이 이미 있으면 그대로 두고 false.</summary>
    public bool AddName(string name, DateTime now)
    {
        name = name.Trim();
        if (name.Length == 0) return false;
        var people = Black().ToList();
        if (people.Any(p => p.Sig.Length == 0 && string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase))) return false;
        people.Add(new BlackPerson(NewId(), name, "", "", Stamp(now)));
        SaveBlack(people);
        return true;
    }

    /// <summary>최근 만난 사람에서 골라 넣는다. 이름 그림을 같이 옮겨 와서 그림으로 맞춘다 (글자를 못 읽었으면 이름은 빈칸).</summary>
    public BlackPerson AddFromSeen(SeenPerson seen, DateTime now)
    {
        var people = Black().ToList();
        string id = NewId();
        string sig = "";
        if (seen.Sig.Length > 0 && SafeName(seen.Sig) && File.Exists(Path.Combine(SeenDir, seen.Sig)))
        {
            Directory.CreateDirectory(BlackDir);
            sig = id + ".png";
            File.Copy(Path.Combine(SeenDir, seen.Sig), Path.Combine(BlackDir, sig), overwrite: true);
        }
        var added = new BlackPerson(id, seen.Read, sig, seen.Sig, Stamp(now));
        people.Add(added);
        SaveBlack(people);
        return added;
    }

    /// <summary>블랙리스트에서 뺀다 (그 사람의 이름 그림도 지운다).</summary>
    public void Remove(string id)
    {
        var people = Black();
        foreach (var p in people.Where(p => SameId(p.Id, id)))
            if (p.Sig.Length > 0 && SafeName(p.Sig)) TryDelete(Path.Combine(BlackDir, p.Sig));
        SaveBlack(people.Where(p => !SameId(p.Id, id)));
    }

    private static bool SameId(string a, string b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);

    /// <summary>그 사람의 이름 그림. 없거나 못 읽으면 null (그때는 이름 글자로만 맞춘다).</summary>
    public NameSig? BlackSig(BlackPerson person) => person.Sig.Length > 0 && SafeName(person.Sig) ? LoadSig(Path.Combine(BlackDir, person.Sig)) : null;

    // ---------- 최근 만난 사람 ----------

    public IReadOnlyList<SeenPerson> Seen() =>
        [.. People(SeenFile).Select(p => new SeenPerson(Text(p, "time"), Text(p, "read"), Text(p, "sig")))];

    /// <summary>그 기록의 이름 그림. 없거나 못 읽으면 null.</summary>
    public NameSig? SeenSig(SeenPerson person) => person.Sig.Length > 0 && SafeName(person.Sig) ? LoadSig(Path.Combine(SeenDir, person.Sig)) : null;

    /// <summary>
    /// 수락 화면 한 번에 본 사람들을 맨 위에 남긴다. 이름 그림은 seen 폴더에 「날짜-시각-몇 번째.png」 로.
    /// 그림도 글자도 없는 사람은 안 남긴다. 40명이 넘으면 오래된 것부터 (그림과 함께) 지운다.
    /// </summary>
    public void AddSeen(IEnumerable<MetPerson> people, DateTime now)
    {
        Directory.CreateDirectory(SeenDir);
        var fresh = new List<SeenPerson>();
        int k = 0;
        foreach (var p in people)
        {
            k++;
            string sig = "";
            if (p.Sig is not null)
            {
                sig = string.Create(CultureInfo.InvariantCulture, $"{now:yyyyMMdd-HHmmss}-{k}.png");
                File.WriteAllBytes(Path.Combine(SeenDir, sig), p.Sig.ToPicture().ToPng());
            }
            if (sig.Length == 0 && p.Text.Length == 0) continue;
            fresh.Add(new SeenPerson(Stamp(now), p.Text, sig));
        }
        var all = fresh.Concat(Seen()).ToList();
        var keep = all.Take(SeenKeep).ToList();
        // 남기는 줄이 아직 쓰는 그림은 지우지 않는다 (같은 초에 두 번 남기면 파일 이름이 겹친다)
        var used = keep.Select(p => p.Sig).ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (var gone in all.Skip(SeenKeep))
            if (gone.Sig.Length > 0 && SafeName(gone.Sig) && !used.Contains(gone.Sig)) TryDelete(Path.Combine(SeenDir, gone.Sig));
        Write(SeenFile, keep.Select(p => new Dictionary<string, string> { ["time"] = p.Time, ["read"] = p.Read, ["sig"] = p.Sig }));
    }

    // ---------- 파일 ----------

    private static string Stamp(DateTime now) => now.ToString("o", CultureInfo.InvariantCulture);

    /// <summary>파일에 적힌 그림 이름이 폴더 밖을 가리키지 않는지 (남이 준 파일을 가져올 수도 있으니).</summary>
    private static bool SafeName(string file) =>
        file.Length > 0 && file == Path.GetFileName(file) && file.IndexOfAny(Path.GetInvalidFileNameChars()) < 0 && file != "." && file != "..";

    private static NameSig? LoadSig(string path)
    {
        if (!File.Exists(path)) return null;
        try
        {
            return NameSig.FromPicture(Picture.Load(path));
        }
        catch (Exception e) when (e is InvalidDataException or IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    private static void TryDelete(string path)
    {
        try
        {
            File.Delete(path);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // 못 지워도 장부는 계속 쓴다 (PowerShell 판도 조용히 넘어간다)
        }
    }

    /// <summary>파일의 people 줄들. 파일이 없으면 빈 목록. 깨져 있으면 「.bad」 로 옮겨 두고 빈 목록.</summary>
    private List<JsonElement> People(string file)
    {
        if (!File.Exists(file)) return [];
        try
        {
            using var doc = JsonDocument.Parse(File.ReadAllText(file));
            if (doc.RootElement.ValueKind != JsonValueKind.Object || !doc.RootElement.TryGetProperty("people", out var people)) return [];
            // PowerShell 이 한 명짜리 목록을 통째로 하나로 적어 둔 파일도 읽는다
            var items = people.ValueKind == JsonValueKind.Array ? people.EnumerateArray().ToList() : [people];
            return [.. items.Where(p => p.ValueKind == JsonValueKind.Object).Select(p => p.Clone())];
        }
        catch (JsonException)
        {
            string bad = file + ".bad";
            try
            {
                File.Move(file, bad, overwrite: true);
                Quarantined.Add(bad);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                // 못 옮겨도 빈 목록으로 계속
            }
            return [];
        }
    }

    private static string Text(JsonElement person, string name) =>
        person.TryGetProperty(name, out var value)
            ? value.ValueKind switch
            {
                JsonValueKind.String => value.GetString() ?? "",
                JsonValueKind.Number or JsonValueKind.True or JsonValueKind.False => value.GetRawText(),
                _ => "",
            }
            : "";

    /// <summary>임시 파일에 다 쓴 뒤 바꿔 끼운다. BOM 없는 UTF-8 (PowerShell 판과 같음).</summary>
    private void Write(string file, IEnumerable<Dictionary<string, string>> people)
    {
        Directory.CreateDirectory(Dir);
        string temp = file + ".tmp";
        File.WriteAllText(temp, JsonSerializer.Serialize(new Dictionary<string, object> { ["people"] = people.ToList() }, Json), new System.Text.UTF8Encoding(false));
        File.Move(temp, file, overwrite: true);
    }
}
