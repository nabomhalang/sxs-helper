using System.Globalization;
using Sxs.Core.Run;
using Sxs.Core.Vision;

namespace Sxs.Core.People;

/// <summary>이름 줄을 글자로 읽는 것 (Windows 글자 읽기). 속 부품은 이 약속만 안다.</summary>
public interface INameTextReader
{
    /// <summary>글자 읽기를 못 쓰면 그 까닭. 쓸 수 있으면 빈칸.</summary>
    string Problem { get; }

    /// <summary>이름 줄 하나를 여러 가지 그림으로 읽은 글자들 — 읽힌 것만, 읽은 차례대로 (같은 글자가 여러 번 나올 수 있다).</summary>
    IReadOnlyList<string> Read(Picture frame, Area band);
}

/// <summary>여러 가지로 읽은 글자에서 대표를 고른다. PowerShell 판의 Read-NameTexts 뒤 절반.</summary>
public static class NameTexts
{
    /// <summary>
    /// Text = 가장 많이 나온 글자 (대소문자는 안 가리고 세고, 같으면 먼저 나온 것) · Texts = 나온 글자 전부 (겹치는 것은 한 번만 · 나온 차례대로).
    /// </summary>
    public static (string Text, IReadOnlyList<string> Texts) Pick(IReadOnlyList<string> all)
    {
        var read = all.Select(t => t.Trim()).Where(t => t.Length > 0).ToList();
        if (read.Count == 0) return ("", []);
        string text = read
            .Select((t, i) => (Text: t, Index: i))
            .GroupBy(x => x.Text, StringComparer.OrdinalIgnoreCase)
            .OrderByDescending(g => g.Count()).ThenBy(g => g.First().Index)
            .First().First().Text;
        return (text, [.. read.Distinct(StringComparer.Ordinal)]);
    }
}

/// <summary>
/// 수락 화면에서 본 사람들을 장부와 맞춰 본다 (<see cref="IPeopleBook"/>). PowerShell 판의 Test-AcceptBlacklist 뒤 절반 · Find-Blacklisted.
/// 그림이 있는 사람 = 이름 그림으로 (+ 읽은 글자가 똑같을 때도) · 이름만 있는 사람 = 여러 가지로 읽은 글자 중 하나라도 비슷하면.
/// </summary>
public sealed class PeopleBook : IPeopleBook
{
    /// <summary>글자 읽기 부품이 아예 없을 때 적는 까닭.</summary>
    public const string NoReader = "Windows 글자 읽기를 켜지 못했어요";

    /// <summary>블랙리스트에 이름 없이 그림만 있는 사람을 기록에 적을 때.</summary>
    public const string Nameless = "글자를 못 읽은 사람";

    private readonly PeopleStore _store;
    private readonly IClock _clock;
    private readonly INameTextReader? _reader;

    public PeopleBook(PeopleStore store, IClock clock, INameTextReader? reader)
    {
        _store = store;
        _clock = clock;
        _reader = reader;
    }

    public int BlackCount => _store.Black().Count;

    public string ReaderProblem => _reader is null ? NoReader : _reader.Problem;

    public BlackHit? Check(Picture frame, MatchNames names, bool remember)
    {
        var met = Meet(frame, names);
        if (remember)
        {
            try
            {
                _store.AddSeen(met, _clock.Now);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or NotSupportedException or ArgumentException)
            {
                // 「최근 만난 사람」 을 못 남겨도 수락 · 거절은 그대로 한다
            }
        }
        var black = _store.Black();
        return black.Count > 0 ? Find(met, black) : null;
    }

    /// <summary>수락 화면의 (나를 뺀) 사람들: 이름 줄이 보이면 이름 그림과, 읽을 수 있으면 글자까지.</summary>
    public IReadOnlyList<MetPerson> Meet(Picture frame, MatchNames names)
    {
        bool canRead = _reader is { Problem.Length: 0 };
        var met = new List<MetPerson>();
        foreach (var other in names.Others)
        {
            if (other.Band is not { } band)
            {
                met.Add(new MetPerson(other.Slot, "", [], null));
                continue;
            }
            var (text, texts) = NameTexts.Pick(canRead ? _reader!.Read(frame, band) : []);
            met.Add(new MetPerson(other.Slot, text, texts, other.Sig));
        }
        return met;
    }

    /// <summary>본 사람들 중에 블랙리스트에 있는 사람이 있으면 그 사람 (블랙리스트에 적힌 차례가 먼저).</summary>
    public BlackHit? Find(IReadOnlyList<MetPerson> met, IReadOnlyList<BlackPerson> black)
    {
        foreach (var b in black)
        {
            string name = b.Name.Length > 0 ? b.Name : Nameless;
            var picture = _store.BlackSig(b);
            foreach (var p in met)
            {
                if (picture is not null && p.Sig is not null)
                {
                    double same = NameReader.Same(picture, p.Sig);
                    if (same >= NameReader.SameMin) return new BlackHit(name, "이름 그림 " + same.ToString("N2", CultureInfo.InvariantCulture));
                }
                foreach (string t in p.Texts)
                {
                    if (t.Length == 0) continue;
                    if (b.Sig.Length > 0)
                    {
                        // 그림으로 넣은 사람: 읽은 글자는 똑같을 때만 (비슷한 것까지 봐주면 그림을 넣은 뜻이 없다)
                        if (b.Name.Length > 0 && NameMatch.Key(t) == NameMatch.Key(b.Name)) return new BlackHit(name, "이름 글자");
                    }
                    else if (NameMatch.IsSame(b.Name, t))
                    {
                        return new BlackHit(name, $"읽은 글자 「{t}」");
                    }
                }
            }
        }
        return null;
    }
}
