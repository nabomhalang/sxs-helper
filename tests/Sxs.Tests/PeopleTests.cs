using System.Text;
using System.Text.RegularExpressions;
using Sxs.Core.People;
using Sxs.Core.Run;
using Sxs.Core.Screens;
using Sxs.Core.Vision;

namespace Sxs.Tests;

/// <summary>블랙리스트 · 최근 만난 사람 장부. 이름은 전부 지어낸 것이다.</summary>
public sealed class PeopleStoreTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "sxs-people-" + Guid.NewGuid().ToString("N"));
    private readonly PeopleStore _store;
    private static readonly DateTime Now = new(2026, 12, 10, 21, 30, 5, 123, DateTimeKind.Unspecified);

    public PeopleStoreTests()
    {
        Directory.CreateDirectory(_dir);
        _store = new PeopleStore(_dir);
    }

    public void Dispose() => Directory.Delete(_dir, recursive: true);

    private static NameSig Sig(int pattern)
    {
        var screen = NamePaint.Screen();
        screen.Name(NameReader.Slots[1].X + 60, 1160, pattern);
        return NameReader.Sig(screen, NameReader.FindBand(screen, NameReader.Slots[1])!.Value)!;
    }

    private const int A = 0b101_01011_10110, B = 0b010_10100_01001, C = 0b00110_10001_01110;

    // ---------- PowerShell 판이 쓴 파일 ----------

    [Fact]
    public void PowerShell_판이_쓴_블랙리스트를_읽는다()
    {
        // ConvertTo-Json 이 쓰는 꼴 (들여쓰기 · 일부 글자는 \uXXXX)
        File.WriteAllText(_store.BlackFile, """
            {
                "people":  [
                               {
                                   "id":  "0123456789",
                                   "name":  "봄하늘",
                                   "sig":  "",
                                   "from":  "",
                                   "added":  "2026-12-01T08:00:00.0000000+09:00"
                               },
                               {
                                   "id":  "abcdef0123",
                                   "name":  "",
                                   "sig":  "abcdef0123.png",
                                   "from":  "20261201-080000-2.png",
                                   "added":  "2026-12-02T08:00:00.0000000+09:00"
                               },
                               {
                                   "id":  "ffffffffff",
                                   "name":  "",
                                   "sig":  "",
                                   "from":  "",
                                   "added":  ""
                               },
                               {
                                   "id":  "1111111111",
                                   "name":  "It's <me>"
                               },
                               null
                           ]
            }
            """, new UTF8Encoding(true));

        var black = _store.Black();

        Assert.Equal(3, black.Count);       // 이름도 그림도 없는 줄 · null 은 뺀다
        Assert.Equal(new BlackPerson("0123456789", "봄하늘", "", "", "2026-12-01T08:00:00.0000000+09:00"), black[0]);
        Assert.Equal(("abcdef0123.png", "20261201-080000-2.png"), (black[1].Sig, black[1].From));
        Assert.Equal(new BlackPerson("1111111111", "It's <me>", "", "", ""), black[2]);     // 빠진 칸은 빈칸
    }

    [Fact]
    public void 한_명짜리_목록이_통째로_하나로_적혀_있어도_읽는다()
    {
        File.WriteAllText(_store.BlackFile, """{ "people": { "id": "0123456789", "name": "봄하늘", "sig": "", "from": "", "added": "" } }""");
        Assert.Equal("봄하늘", Assert.Single(_store.Black()).Name);
        File.WriteAllText(_store.SeenFile, """{ "people": { "time": "t", "read": "가을비", "sig": "" } }""");
        Assert.Equal(new SeenPerson("t", "가을비", ""), Assert.Single(_store.Seen()));
    }

    [Theory]
    [InlineData("{ }")]
    [InlineData("""{ "people": null }""")]
    [InlineData("""{ "people": [] }""")]
    [InlineData("[]")]
    public void 사람이_없는_파일은_빈_목록이다(string text)
    {
        File.WriteAllText(_store.BlackFile, text);
        File.WriteAllText(_store.SeenFile, text);
        Assert.Empty(_store.Black());
        Assert.Empty(_store.Seen());
        Assert.Empty(_store.Quarantined);
    }

    [Fact]
    public void 파일이_없으면_빈_목록이고_깨진_파일은_옮겨_두고_빈_목록이다()
    {
        Assert.Empty(_store.Black());
        Assert.Empty(_store.Seen());
        File.WriteAllText(_store.BlackFile, "{ \"people\": [ { \"id\": ");
        Assert.Empty(_store.Black());
        Assert.Equal([_store.BlackFile + ".bad"], _store.Quarantined);
        Assert.False(File.Exists(_store.BlackFile));
        Assert.Equal("{ \"people\": [ { \"id\": ", File.ReadAllText(_store.BlackFile + ".bad"));
        // 그 뒤에 넣으면 새 파일로 시작한다
        Assert.True(_store.AddName("봄하늘", Now));
        Assert.Single(_store.Black());
    }

    // ---------- 블랙리스트 ----------

    [Fact]
    public void 이름을_적어_넣는다()
    {
        Assert.True(_store.AddName("  봄하늘  ", Now));
        Assert.False(_store.AddName("", Now));
        Assert.False(_store.AddName("   ", Now));
        Assert.False(_store.AddName("봄하늘", Now));           // 이미 있음
        Assert.True(_store.AddName("Autumn", Now));
        Assert.False(_store.AddName("AUTUMN", Now));           // 대소문자는 안 가린다 (PowerShell 판의 -eq)

        var black = _store.Black();
        Assert.Equal(["봄하늘", "Autumn"], black.Select(p => p.Name));
        Assert.All(black, p => Assert.Matches("^[0-9a-f]{10}$", p.Id));
        Assert.NotEqual(black[0].Id, black[1].Id);
        Assert.Equal("2026-12-10T21:30:05.1230000", black[0].Added);
        Assert.Equal(("", ""), (black[0].Sig, black[0].From));
    }

    [Fact]
    public void 파일_꼴은_PowerShell_판과_같다()
    {
        _store.AddName("봄하늘", Now);
        _store.AddSeen([new MetPerson(0, "가을비", ["가을비"], null)], Now);

        byte[] raw = File.ReadAllBytes(_store.BlackFile);
        Assert.NotEqual(0xEF, raw[0]);                          // BOM 없음
        string text = Encoding.UTF8.GetString(raw);
        Assert.Contains("\"name\": \"봄하늘\"", text);          // 한글을 \uXXXX 로 바꾸지 않는다
        Assert.Matches(new Regex("^\\{\\s*\"people\": \\[\\s*\\{\\s*\"id\": \"[0-9a-f]{10}\",\\s*\"name\": \"봄하늘\",\\s*\"sig\": \"\",\\s*\"from\": \"\",\\s*\"added\": \"[^\"]+\"\\s*\\}\\s*\\]\\s*\\}$"), text);
        Assert.Matches(new Regex("^\\{\\s*\"people\": \\[\\s*\\{\\s*\"time\": \"[^\"]+\",\\s*\"read\": \"가을비\",\\s*\"sig\": \"\"\\s*\\}\\s*\\]\\s*\\}$"), File.ReadAllText(_store.SeenFile));
        Assert.False(File.Exists(_store.BlackFile + ".tmp"));
    }

    [Fact]
    public void 같은_이름이라도_그림으로_넣은_사람과는_따로_넣는다()
    {
        _store.AddSeen([new MetPerson(0, "봄하늘", ["봄하늘"], Sig(A))], Now);
        _store.AddFromSeen(_store.Seen()[0], Now);
        Assert.True(_store.AddName("봄하늘", Now));
        Assert.Equal(2, _store.Black().Count);
    }

    [Fact]
    public void 최근_만난_사람에서_골라_넣으면_이름_그림을_옮겨_온다()
    {
        _store.AddSeen([new MetPerson(0, "봄하늘", ["봄하늘"], Sig(A)), new MetPerson(2, "", [], Sig(B))], Now);
        var seen = _store.Seen();

        var first = _store.AddFromSeen(seen[0], Now.AddMinutes(1));
        var second = _store.AddFromSeen(seen[1], Now.AddMinutes(1));

        Assert.Equal(("봄하늘", first.Id + ".png", "20261210-213005-1.png"), (first.Name, first.Sig, first.From));
        Assert.Equal(("", second.Id + ".png", "20261210-213005-2.png"), (second.Name, second.Sig, second.From));       // 글자를 못 읽은 사람 = 그림으로만
        Assert.Equal(Sig(A).Fingerprint(), _store.BlackSig(first)!.Fingerprint());
        Assert.Equal(Sig(B).Fingerprint(), _store.BlackSig(second)!.Fingerprint());
        Assert.Equal([first, second], _store.Black());
        // 최근 만난 사람의 그림은 그대로 있다 (복사)
        Assert.NotNull(_store.SeenSig(seen[0]));
    }

    [Fact]
    public void 그림_파일이_없어진_기록은_이름으로만_넣는다()
    {
        _store.AddSeen([new MetPerson(0, "봄하늘", ["봄하늘"], Sig(A))], Now);
        var seen = _store.Seen()[0];
        File.Delete(Path.Combine(_store.SeenDir, seen.Sig));

        var added = _store.AddFromSeen(seen, Now);

        Assert.Equal(("봄하늘", "", "20261210-213005-1.png"), (added.Name, added.Sig, added.From));
        Assert.Null(_store.BlackSig(added));
    }

    [Fact]
    public void 빼면_이름_그림도_지운다()
    {
        _store.AddSeen([new MetPerson(0, "봄하늘", ["봄하늘"], Sig(A))], Now);
        var withPicture = _store.AddFromSeen(_store.Seen()[0], Now);
        _store.AddName("가을비", Now);
        string file = Path.Combine(_store.BlackDir, withPicture.Sig);
        Assert.True(File.Exists(file));

        _store.Remove(withPicture.Id.ToUpperInvariant());
        _store.Remove("없는id");

        Assert.False(File.Exists(file));
        Assert.Equal("가을비", Assert.Single(_store.Black()).Name);
    }

    [Fact]
    public void 폴더_밖을_가리키는_그림_이름은_읽지도_지우지도_않는다()
    {
        string outside = Path.Combine(_dir, "outside.png");
        File.WriteAllBytes(outside, Sig(A).ToPicture().ToPng());
        Directory.CreateDirectory(_store.BlackDir);
        File.WriteAllText(_store.BlackFile, """{ "people": [ { "id": "0123456789", "name": "봄하늘", "sig": "../outside.png", "from": "", "added": "" } ] }""");

        var person = Assert.Single(_store.Black());
        Assert.Null(_store.BlackSig(person));
        _store.Remove(person.Id);

        Assert.True(File.Exists(outside));
        Assert.Empty(_store.Black());
    }

    // ---------- 최근 만난 사람 ----------

    [Fact]
    public void 본_사람을_새것이_위로_남긴다()
    {
        _store.AddSeen([new MetPerson(0, "첫째", ["첫째"], Sig(A))], Now);
        _store.AddSeen(
        [
            new MetPerson(0, "둘째", ["둘째", "들째"], Sig(B)),
            new MetPerson(1, "", [], null),             // 그림도 글자도 없음 → 안 남김 (번호는 센다)
            new MetPerson(3, "", [], Sig(C)),           // 글자를 못 읽음 → 그림만
            new MetPerson(2, "글자만", ["글자만"], null),
        ], Now.AddSeconds(70));

        var seen = _store.Seen();

        Assert.Equal(
        [
            new SeenPerson("2026-12-10T21:31:15.1230000", "둘째", "20261210-213115-1.png"),
            new SeenPerson("2026-12-10T21:31:15.1230000", "", "20261210-213115-3.png"),
            new SeenPerson("2026-12-10T21:31:15.1230000", "글자만", ""),
            new SeenPerson("2026-12-10T21:30:05.1230000", "첫째", "20261210-213005-1.png"),
        ], seen);
        Assert.Equal(Sig(B).Fingerprint(), _store.SeenSig(seen[0])!.Fingerprint());
        Assert.Equal(Sig(C).Fingerprint(), _store.SeenSig(seen[1])!.Fingerprint());
        Assert.Null(_store.SeenSig(seen[2]));
        Assert.Equal(3, Directory.GetFiles(_store.SeenDir).Length);
    }

    [Fact]
    public void 마흔_명이_넘으면_오래된_것부터_그림과_함께_지운다()
    {
        for (int i = 0; i < 14; i++)
            _store.AddSeen([new MetPerson(0, $"사람{i}a", [], Sig(A)), new MetPerson(1, $"사람{i}b", [], Sig(B)), new MetPerson(2, $"사람{i}c", [], null)], Now.AddSeconds(i));

        var seen = _store.Seen();

        Assert.Equal(PeopleStore.SeenKeep, seen.Count);
        Assert.Equal("사람13a", seen[0].Read);
        Assert.Equal("사람0a", seen[^1].Read);       // 42명 중 맨 아래 둘(맨 처음 묶음의 b · c)이 밀려났다
        var files = Directory.GetFiles(_store.SeenDir).Select(Path.GetFileName).ToHashSet();
        Assert.Equal(27, files.Count);              // 그림 28장 중 밀려난 b 의 것 하나를 지움 (c 는 그림이 없었다)
        Assert.Contains("20261210-213005-1.png", files);
        Assert.DoesNotContain("20261210-213005-2.png", files);
    }

    [Fact]
    public void 같은_초에_두_번_남겨도_아직_쓰는_그림은_지우지_않는다()
    {
        // 파일 이름이 초까지라, 같은 초에 남긴 두 묶음은 같은 이름을 쓴다 (뒤의 것이 덮어쓴다)
        for (int i = 0; i < 41; i++) _store.AddSeen([new MetPerson(0, $"사람{i}", [], Sig(A))], Now);

        Assert.Equal(40, _store.Seen().Count);
        Assert.True(File.Exists(Path.Combine(_store.SeenDir, "20261210-213005-1.png")));
    }

    // ---------- 0.2.0: 창과 매크로가 같이 쓰기 · 옛 폴더에서 가져오기 ----------

    /// <summary>옛 판 폴더: 봄하늘(그림 A) · 그림만 있는 사람(B) · 가을비(이름만) · 겨울잠(그림 C 였는데 그림 파일이 없어짐).</summary>
    private string OldFolder()
    {
        string old = Path.Combine(_dir, "old-v5");
        var store = new PeopleStore(old);
        store.AddSeen([new MetPerson(0, "봄하늘", ["봄하늘"], Sig(A)), new MetPerson(1, "", [], Sig(B)), new MetPerson(2, "겨울잠", ["겨울잠"], Sig(C))], Now);
        var seen = store.Seen();
        store.AddFromSeen(seen[0], Now);
        store.AddFromSeen(seen[1], Now);
        store.AddName("가을비", Now);
        var winter = store.AddFromSeen(seen[2], Now);
        File.Delete(Path.Combine(store.BlackDir, winter.Sig));
        return old;
    }

    [Fact]
    public void 옛_폴더의_블랙리스트를_합치고_이미_있는_사람은_건너뛴다()
    {
        string old = OldFolder();
        _store.AddSeen([new MetPerson(0, "봄하늘", ["봄하늘"], Sig(A))], Now);
        _store.AddFromSeen(_store.Seen()[0], Now);       // 그림 A 는 이미 있다
        _store.AddName("가을비", Now);                    // 이름도 이미 있다
        string before = File.ReadAllText(Path.Combine(old, "blacklist.json"));

        var result = _store.Import(old, Now.AddDays(1));

        Assert.Equal(new ImportResult(4, 2, 2), result);
        var black = _store.Black();
        Assert.Equal(4, black.Count);
        var picture = black[2];
        Assert.Equal(("", picture.Id + ".png", "", Now.ToString("o")), (picture.Name, picture.Sig, picture.From, picture.Added));   // 넣은 때는 그쪽에 적힌 대로
        Assert.Equal(Sig(B).Fingerprint(), _store.BlackSig(picture)!.Fingerprint());
        Assert.Equal(("겨울잠", ""), (black[3].Name, black[3].Sig));      // 그림이 없어졌으면 이름으로만
        // 옛 폴더는 그대로
        Assert.Equal(before, File.ReadAllText(Path.Combine(old, "blacklist.json")));

        // 한 번 더 가져와도 늘지 않는다
        Assert.Equal(new ImportResult(4, 0, 4), _store.Import(old, Now.AddDays(2)));
        Assert.Equal(4, _store.Black().Count);
    }

    /// <summary>
    /// PowerShell 5.1 이 옛 판 코드(lib\blacklist.ps1 의 Add-BlackName · Add-Seen · Add-BlackFromSeen) 그대로 적은 폴더.
    /// 이름은 지어낸 것 · 이름 그림은 System.Drawing 으로 그 이름을 그린 것 (Fixtures\ps-blacklist).
    /// </summary>
    private static string PsFolder(string name) => Path.Combine(AppContext.BaseDirectory, "Fixtures", "ps-blacklist", name);

    [Fact]
    public void PowerShell_판이_적은_블랙리스트를_그대로_가져온다()
    {
        // one = 적은 이름 한 명 (한 명짜리 목록)
        Assert.Equal(new ImportResult(1, 1, 0), _store.Import(PsFolder("one"), Now));
        // two = 최근 만난 사람에서 고른 사람(이름 그림 + 글자) · 글자를 못 읽은 사람(그림만) · 적은 이름
        Assert.Equal(new ImportResult(3, 3, 0), _store.Import(PsFolder("two"), Now));

        var black = _store.Black();
        Assert.Equal(["호떡", "유자차", "", "식혜"], black.Select(p => p.Name));
        Assert.Equal([false, true, true, false], black.Select(p => p.Sig.Length > 0));
        Assert.All(black, p => Assert.Equal("", p.From));
        Assert.Equal("2026-12-11T11:43:47.0230001+09:00", black[1].Added);     // 넣은 때는 옛 판에 적힌 대로
        // 옮겨 온 이름 그림이 읽히고, 옛 폴더의 그림과 같다
        var old = new PeopleStore(PsFolder("two"), readOnly: true).Black();
        for (int i = 0; i < 2; i++)
        {
            var mine = _store.BlackSig(black[i + 1]);
            Assert.NotNull(mine);
            Assert.Equal(new PeopleStore(PsFolder("two"), readOnly: true).BlackSig(old[i])!.Fingerprint(), mine.Fingerprint());
        }

        // 다시 가져오면 다 건너뛴다
        Assert.Equal(new ImportResult(3, 0, 3), _store.Import(PsFolder("two"), Now));
        Assert.Equal(new ImportResult(1, 0, 1), _store.Import(PsFolder("one"), Now));
        Assert.Equal(4, _store.Black().Count);
    }

    [Fact]
    public void 가져올_때_옛_폴더의_깨진_파일은_건드리지_않는다()
    {
        string old = Path.Combine(_dir, "broken");
        Directory.CreateDirectory(old);
        File.WriteAllText(Path.Combine(old, "blacklist.json"), "{ \"people\": [ ");

        Assert.Equal(new ImportResult(0, 0, 0), _store.Import(old, Now));
        Assert.True(File.Exists(Path.Combine(old, "blacklist.json")));
        Assert.False(File.Exists(Path.Combine(old, "blacklist.json.bad")));
        Assert.Empty(_store.Quarantined);

        Assert.Equal(new ImportResult(0, 0, 0), _store.Import(Path.Combine(_dir, "nothing-here"), Now));
        Assert.Throws<ArgumentException>(() => _store.Import(_dir, Now));
    }

    [Fact]
    public void 읽기만_하는_장부에는_적을_수_없다()
    {
        var readOnly = new PeopleStore(_dir, readOnly: true);
        Assert.Throws<InvalidOperationException>(() => readOnly.AddName("가을비", Now));
        Assert.Throws<InvalidOperationException>(() => readOnly.AddSeen([new MetPerson(0, "봄하늘", ["봄하늘"], Sig(A))], Now));
        Assert.False(File.Exists(_store.BlackFile));
        Assert.False(Directory.Exists(_store.SeenDir));
    }

    [Fact]
    public void 최근_만난_사람이_이미_블랙리스트에_있는지_옛_창과_같이_본다()
    {
        _store.AddSeen([new MetPerson(0, "봄하늘", ["봄하늘"], Sig(A)), new MetPerson(1, "", [], Sig(B)), new MetPerson(2, "가을비", ["가을비"], Sig(C))], Now);
        var seen = _store.Seen();
        _store.AddFromSeen(seen[1], Now);           // 그림으로 골라 넣음 → from 이 그 그림
        _store.AddName("가을비", Now);              // 이름이 같음

        var black = _store.Black();
        Assert.False(PeopleStore.IsBlocked(seen[0], black));
        Assert.True(PeopleStore.IsBlocked(seen[1], black));
        Assert.True(PeopleStore.IsBlocked(seen[2], black));
        Assert.False(PeopleStore.IsBlocked(new SeenPerson("", "", ""), black));
    }

    [Fact]
    public async Task 창과_매크로가_한_장부를_같이_써도_깨지지_않는다()
    {
        int start = _store.Version;
        var window = Task.Run(() =>
        {
            for (int i = 0; i < 150; i++)
            {
                _store.AddName($"이름{i}", Now);
                if (i % 3 == 0) _store.Remove(_store.Black()[0].Id);
            }
        });
        var macro = Task.Run(() =>
        {
            for (int i = 0; i < 150; i++)
            {
                _store.AddSeen([new MetPerson(0, $"본사람{i}", [$"본사람{i}"], i % 2 == 0 ? Sig(A) : null)], Now.AddSeconds(i));
                _ = _store.Black();
                _ = _store.Seen();
            }
        });
        await Task.WhenAll(window, macro);

        Assert.Equal(100, _store.Black().Count);
        Assert.Equal(PeopleStore.SeenKeep, _store.Seen().Count);
        Assert.Empty(_store.Quarantined);
        Assert.Empty(Directory.GetFiles(_dir, "*.tmp"));
        Assert.Equal(start + 150 + 50 + 150, _store.Version);
    }
}

public sealed class PeopleBookTests : IDisposable
{
    private static readonly GameData Data = GameData.Load(Paint.DataDir);
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "sxs-book-" + Guid.NewGuid().ToString("N"));
    private readonly PeopleStore _store;
    private readonly VirtualClock _clock = new(new DateTime(2026, 12, 10, 21, 30, 5));

    private const int A = 0b101_01011_10110, B = 0b010_10100_01001, C = 0b00110_10001_01110;

    public PeopleBookTests()
    {
        Directory.CreateDirectory(_dir);
        _store = new PeopleStore(_dir);
    }

    public void Dispose() => Directory.Delete(_dir, recursive: true);

    /// <summary>칸마다 정해 준 글자를 읽어 주는 가짜 글자 읽기.</summary>
    private sealed class FakeReader : INameTextReader
    {
        public string Problem { get; init; } = "";
        public Dictionary<int, string[]> BySlot { get; } = [];
        public int Reads { get; private set; }

        public IReadOnlyList<string> Read(Picture frame, Area band)
        {
            Reads++;
            int slot = NameReader.Slots.ToList().FindIndex(s => band.X >= s.X && band.X < s.X + s.W);
            return BySlot.TryGetValue(slot, out var texts) ? texts : [];
        }
    }

    /// <summary>수락 화면: 내 노란 이름(me 칸) + 다른 사람 이름(칸, 모양).</summary>
    private static Picture AcceptScreen(int me, params (int Slot, int Pattern)[] others)
    {
        var table = Data.Table("haesingung");
        var frame = NamePaint.Screen();
        foreach (string name in (string[])["accept_btn", "decline_btn"]) frame = frame.With(table.Templates[name], table.Pos[name].X, table.Pos[name].Y);
        if (me >= 0) frame.Rect(NameReader.Slots[me].X + 50, 1160, 100, 18, NamePaint.Yellow);
        foreach (var (slot, pattern) in others) frame.Name(NameReader.Slots[slot].X + 60, 1160, pattern);
        return frame;
    }

    private BlackPerson BlockByPicture(int pattern, string read = "")
    {
        var frame = AcceptScreen(3, (0, pattern));
        var sig = NameReader.Read(frame).Others[0].Sig;
        _store.AddSeen([new MetPerson(0, read, read.Length > 0 ? [read] : [], sig)], new DateTime(2026, 12, 1, 8, 0, 0).AddSeconds(pattern % 50));
        return _store.AddFromSeen(_store.Seen()[0], _clock.Now);
    }

    private BlackHit? Check(PeopleBook book, Picture frame, bool remember = false) => book.Check(frame, NameReader.Read(frame), remember);

    // ---------- 대표 글자 고르기 ----------

    [Fact]
    public void 여러_가지로_읽은_글자에서_가장_많이_나온_것을_대표로_고른다()
    {
        Same("봄하늘", ["봄하눌", "봄하늘"], NameTexts.Pick(["봄하눌", "봄하늘", " 봄하늘 ", "", "봄하눌", "봄하늘"]));
        Same("가", ["가", "나"], NameTexts.Pick(["가", "나", "나", "가"]));       // 같은 횟수면 먼저 나온 것
        Same("Autumn", ["Autumn", "autumn", "Autumm"], NameTexts.Pick(["Autumn", "autumn", "Autumm"]));    // 셀 때는 대소문자를 안 가리고, 모을 때는 가린다
        Same("", [], NameTexts.Pick([]));
        Same("", [], NameTexts.Pick(["", "  "]));

        static void Same(string text, string[] texts, (string Text, IReadOnlyList<string> Texts) picked)
        {
            Assert.Equal(text, picked.Text);
            Assert.Equal(texts, picked.Texts);
        }
    }

    // ---------- 블랙리스트 찾기 ----------

    [Fact]
    public void 이름_그림이_같으면_걸린다()
    {
        BlockByPicture(A);
        var book = new PeopleBook(_store, _clock, null);

        Assert.Equal(new BlackHit(PeopleBook.Nameless, "이름 그림 1.00"), Check(book, AcceptScreen(1, (0, B), (2, A))));
        Assert.Null(Check(book, AcceptScreen(1, (0, B), (2, C))));
        Assert.Equal(1, book.BlackCount);
    }

    [Fact]
    public void 그림으로_넣은_사람은_읽은_글자가_똑같을_때도_걸린다()
    {
        BlockByPicture(A, read: "봄하늘");
        var reader = new FakeReader();
        var book = new PeopleBook(_store, _clock, reader);
        // 이름 그림은 다르게 그려졌지만(다른 모양) 글자가 똑같이 읽혔다
        reader.BySlot[0] = ["봄 하늘.", "봄하눌"];
        Assert.Equal(new BlackHit("봄하늘", "이름 글자"), Check(book, AcceptScreen(1, (0, B))));
        // 비슷한 것(한 글자 틀림)까지는 안 봐준다
        reader.BySlot[0] = ["봄하눌"];
        Assert.Null(Check(book, AcceptScreen(1, (0, B))));
    }

    [Fact]
    public void 이름만_적은_사람은_읽은_글자가_비슷하면_걸린다()
    {
        _store.AddName("봄하늘이", _clock.Now);
        _store.AddName("가을", _clock.Now);
        var reader = new FakeReader();
        var book = new PeopleBook(_store, _clock, reader);

        reader.BySlot[2] = ["붐하늘이", "봄하늘이"];
        Assert.Equal(new BlackHit("봄하늘이", "읽은 글자 「붐하늘이」"), Check(book, AcceptScreen(1, (2, A))));    // 한 글자 틀림 — 먼저 읽힌 것이 적힌다
        reader.BySlot[2] = ["가을비"];
        Assert.Null(Check(book, AcceptScreen(1, (2, A))));          // 두 글자 이름은 똑같을 때만
        reader.BySlot[2] = ["가을"];
        Assert.Equal(new BlackHit("가을", "읽은 글자 「가을」"), Check(book, AcceptScreen(1, (2, A))));
    }

    [Fact]
    public void 블랙리스트에_적힌_차례가_먼저다()
    {
        _store.AddName("가을비야", _clock.Now);
        BlockByPicture(A);
        var reader = new FakeReader();
        reader.BySlot[2] = ["가을비야"];
        var book = new PeopleBook(_store, _clock, reader);

        // 칸 0 의 사람은 그림으로, 칸 2 의 사람은 글자로 걸린다 → 블랙리스트에 먼저 적힌 「가을비야」
        Assert.Equal("가을비야", Check(book, AcceptScreen(1, (0, A), (2, B)))!.Name);
    }

    [Fact]
    public void 글자_읽기가_없으면_이름_그림으로만_맞춘다()
    {
        _store.AddName("봄하늘이", _clock.Now);
        BlockByPicture(A);
        var broken = new FakeReader { Problem = "Windows 에 한국어 글자 읽기가 없어요" };
        broken.BySlot[0] = ["봄하늘이"];
        var book = new PeopleBook(_store, _clock, broken);

        Assert.Equal("Windows 에 한국어 글자 읽기가 없어요", book.ReaderProblem);
        Assert.Null(Check(book, AcceptScreen(1, (0, B))));           // 글자로는 못 건다
        Assert.Equal(0, broken.Reads);
        Assert.NotNull(Check(book, AcceptScreen(1, (0, A))));        // 그림으로는 걸린다
        Assert.Equal(PeopleBook.NoReader, new PeopleBook(_store, _clock, null).ReaderProblem);
        Assert.Equal("", new PeopleBook(_store, _clock, new FakeReader()).ReaderProblem);
    }

    [Fact]
    public void 이름_그림_파일이_없어졌으면_글자로만_맞춘다()
    {
        var person = BlockByPicture(A, read: "봄하늘");
        File.Delete(Path.Combine(_store.BlackDir, person.Sig));
        var reader = new FakeReader();
        var book = new PeopleBook(_store, _clock, reader);

        Assert.Null(Check(book, AcceptScreen(1, (0, A))));
        reader.BySlot[0] = ["봄하늘"];
        Assert.Equal(new BlackHit("봄하늘", "이름 글자"), Check(book, AcceptScreen(1, (0, A))));
    }

    // ---------- 최근 만난 사람에 남기기 ----------

    [Fact]
    public void 남기라고_할_때만_최근_만난_사람에_남긴다()
    {
        var reader = new FakeReader();
        reader.BySlot[0] = ["봄하늘", "봄하늘", "봄하눌"];
        var book = new PeopleBook(_store, _clock, reader);
        var frame = AcceptScreen(1, (0, A), (3, B));

        Assert.Null(Check(book, frame, remember: false));
        Assert.Empty(_store.Seen());
        Assert.Null(Check(book, frame, remember: true));

        var seen = _store.Seen();
        Assert.Equal(
        [
            new SeenPerson("2026-12-10T21:30:05.0000000", "봄하늘", "20261210-213005-1.png"),
            new SeenPerson("2026-12-10T21:30:05.0000000", "", "20261210-213005-3.png"),      // 칸 2 는 빈 자리 (번호만 센다) · 칸 3 은 글자를 못 읽음
        ], seen);
    }

    [Fact]
    public void 최근_만난_사람을_못_남겨도_블랙리스트는_본다()
    {
        BlockByPicture(A);
        Directory.Delete(_store.SeenDir, recursive: true);
        File.WriteAllText(_store.SeenDir, "폴더 자리에 파일");       // seen 폴더를 만들 수 없다
        var book = new PeopleBook(_store, _clock, null);

        Assert.NotNull(Check(book, AcceptScreen(1, (0, A)), remember: true));
    }

    // ---------- 매크로와 함께 ----------

    private (List<string> Said, ScriptEmulator Emulator) RunOnce(Picture frame, RunOptions? options = null, INameTextReader? reader = null)
    {
        var emulator = new ScriptEmulator { Now = frame };
        var log = new ListRunLog();
        var runner = DungeonRunner.Create(Data, "haesingung", "hard", options ?? new RunOptions(), new RunParts
        {
            Emulator = emulator,
            Clock = _clock,
            Random = new SystemRandom(3),
            Log = log,
            StopRequested = () => emulator.Presses.Count >= 1 || emulator.Captures >= 50,
            People = new PeopleBook(_store, _clock, reader),
        });
        runner.RunAsync().GetAwaiter().GetResult();
        return (log.Lines.Select(l => Regex.Replace(l[16..], @"\d+,\d+ · \d+ms", "@")).ToList(), emulator);
    }

    private static bool In(Box b, (int X, int Y) p) => p.X >= b.X0 && p.X <= b.X1 && p.Y >= b.Y0 && p.Y <= b.Y1;

    [Fact]
    public void 매크로는_블랙리스트에_있는_사람이_잡히면_거절하고_본_사람을_남긴다()
    {
        BlockByPicture(A);
        _store.AddName("가을비야", _clock.Now);
        File.Delete(_store.SeenFile);

        var (said, emulator) = RunOnce(AcceptScreen(1, (0, B), (2, A)));

        Assert.Equal("시작해요 (LD플레이어 · 해신궁 유적 · 어려움 · 제한 없음 · 블랙리스트 2명)", said[0]);
        Assert.Equal($"  ({PeopleBook.NoReader} · 블랙리스트는 이름 그림으로만 맞춰요)", said[1]);
        Assert.Equal("매칭 성공 → 수락", said[2]);
        Assert.Equal($"  블랙리스트에 있는 「{PeopleBook.Nameless}」 님이 있어서 거절했어요 (이름 그림 1.00 · @)", said[3]);
        Assert.True(In(new Box(90, 1352, 410, 1405), Assert.Single(emulator.Presses)));
        Assert.Equal(2, _store.Seen().Count);       // 같이 잡힌 두 사람 (칸 3 은 빈 자리)
    }

    [Fact]
    public void 매크로는_블랙리스트에_없으면_수락하고_블랙리스트를_끄면_장부를_건드리지_않는다()
    {
        BlockByPicture(A);
        File.Delete(_store.SeenFile);
        var reader = new FakeReader();

        var (said, emulator) = RunOnce(AcceptScreen(1, (0, B), (2, C)), reader: reader);
        Assert.Equal(["시작해요 (LD플레이어 · 해신궁 유적 · 어려움 · 제한 없음 · 블랙리스트 1명)", "매칭 성공 → 수락", "멈춰 달라는 요청이 와서 멈춰요"], said);
        Assert.True(In(new Box(490, 1350, 820, 1402), Assert.Single(emulator.Presses)));
        Assert.Equal(2, _store.Seen().Count);
        Assert.Equal(2, reader.Reads);

        File.Delete(_store.SeenFile);
        var off = new FakeReader();
        var (saidOff, emulatorOff) = RunOnce(AcceptScreen(1, (0, A)), new RunOptions { NoBlacklist = true }, off);
        Assert.Equal("시작해요 (LD플레이어 · 해신궁 유적 · 어려움 · 제한 없음 · 블랙리스트 끔)", saidOff[0]);
        Assert.True(In(new Box(490, 1350, 820, 1402), Assert.Single(emulatorOff.Presses)));      // 블랙리스트에 있어도 수락
        Assert.False(File.Exists(_store.SeenFile));
        Assert.Equal(0, off.Reads);
    }
}

public class PngWriterTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void 적은_그림을_다시_읽으면_같다(bool alpha)
    {
        var picture = Paint.Noise(37, 23, seed: 5);
        var back = Picture.Load(picture.ToPng(alpha));
        Assert.Equal((37, 23), (back.Width, back.Height));
        Assert.Equal(picture.Rgb, back.Rgb);
    }

    [Fact]
    public void 이름_그림을_적었다_읽어도_같다()
    {
        var screen = NamePaint.Screen();
        screen.Name(NameReader.Slots[1].X + 60, 1160, 0b101_01011_10110);
        var sig = NameReader.Sig(screen, NameReader.FindBand(screen, NameReader.Slots[1])!.Value)!;
        var back = NameSig.FromPicture(Picture.Load(sig.ToPicture().ToPng()));
        Assert.Equal(sig.Fingerprint(), back.Fingerprint());
        Assert.Equal(1.0, NameReader.Same(sig, back));
    }
}
