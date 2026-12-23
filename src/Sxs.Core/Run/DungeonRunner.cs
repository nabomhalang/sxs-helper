using System.Globalization;
using Sxs.Core.People;
using Sxs.Core.Screens;
using Sxs.Core.Vision;

namespace Sxs.Core.Run;

/// <summary>
/// 던전 매크로 본체: 멈출 때까지 화면을 보고 누른다. PowerShell 판 lib/runner.ps1 의 Start-Run 을 줄 단위로 옮긴 것 —
/// 가지의 순서 · 기다리는 시간 · 난수를 부르는 순서 · 기록에 적는 말까지 같다 (같은 화면 · 같은 씨앗이면 같은 기록이 나온다).
///
/// 화면마다 무엇을 할지는 화면 표의 do 로 정한다:
///   must = 반응 시간 뒤 한 번 더 보고 누름 · wait = 기다림 · accept = 블랙리스트면 거절, 아니면 수락 ·
///   result = 따봉 → 나가기 · claim = 「보상 수령」 → 확인 창 「확인」 (옵션을 켰을 때만 표에 있음. 나가기는 절대 안 누름) ·
///   ready_up = 준비 · lobby_vote = 노란 칸 투표 · dungeon = 고른 곳이면 매칭, 아니면 한 걸음 · wait_match = 다른 던전이면 취소.
/// 모르는 화면에서는 아무것도 누르지 않는다.
/// </summary>
public sealed class DungeonRunner
{
    /// <summary>「보상 수령」 을 누른 뒤 이 시간(초) 안에만 확인 창을 찾는다.</summary>
    public const int ClaimConfirmSec = 12;

    private readonly ScreenTable _table;
    private readonly RunOptions _options;
    private readonly RunParts _parts;
    private readonly Picture _thumbOff;
    private readonly bool _claimReward;
    private readonly IClock _clock;
    private readonly IRandom _random;

    private DungeonRunner(ScreenTable table, RunOptions options, RunParts parts, Picture thumbOff, bool claimReward, string claimOffWhy)
    {
        _table = table;
        _options = options;
        _parts = parts;
        _thumbOff = thumbOff;
        _claimReward = claimReward;
        ClaimOffWhy = claimOffWhy;
        _clock = parts.Clock;
        _random = parts.Random;
    }

    /// <summary>이 매크로가 쓰는 화면 표.</summary>
    public ScreenTable Table => _table;

    /// <summary>「결과에서 보상 받기」 를 실제로 하는가 (켰고, 확인 창을 읽을 수 있을 때만).</summary>
    public bool ClaimReward => _claimReward;

    /// <summary>「결과에서 보상 받기」 를 켰는데 못 하는 까닭. 아니면 빈칸.</summary>
    public string ClaimOffWhy { get; }

    /// <summary>
    /// 매크로를 만든다 — 만드는 길은 이것 하나다.
    /// 「보상 수령」 화면 줄은 **옵션을 켰고 확인 창을 읽을 수 있을 때만** 화면 표에 넣는다:
    /// 읽을 수 없으면 눌러 놓고 확인 창에서 막히므로 그 화면에서 기다린다 (모르는 화면 — 아무것도 안 누른다 · 받으려던 보상을 말없이 건너뛰지 않는다).
    /// 옵션을 끄면 보상을 받지 않고 나가는 줄(「skip」)을 넣는다 — 보상 수령 횟수를 안 쓰고 계속 돈다.
    /// </summary>
    public static DungeonRunner Create(GameData data, string dungeonId, string difficultyId, RunOptions options, RunParts parts)
    {
        bool claim = options.ClaimReward && parts.ClaimConfirm is not null;
        string why = "";
        if (options.ClaimReward && !claim) why = parts.ClaimConfirmProblem.Length > 0 ? parts.ClaimConfirmProblem : "Windows 글자 읽기를 켜지 못했어요";
        var table = data.Table(dungeonId, difficultyId, claim ? ["claim"] : options.ClaimReward ? [] : ["skip"]);
        var thumbOff = data.Picture(Path.Combine(data.Root, "ref", "thumb_off.png"), "ref/thumb_off.png");
        return new DungeonRunner(table, options, parts, thumbOff, claim, why);
    }

    /// <summary>준비 · 로비 화면이 한 번 나왔을 때 어떻게 했는지.</summary>
    private sealed class Occurrence
    {
        public DateTime? LastTap;
        public int Taps;
    }

    private string ComboName(Combo? combo) => combo?.Shown ?? "모르는 던전";

    private void Log(string message) => _parts.Log.Line(_clock.Now, message);

    private Task Sleep(double milliseconds, CancellationToken ct) => _clock.Delay(Human.ToInt(milliseconds), ct);

    private double Uniform(double a, double b) => Human.Uniform(_random, a, b);

    private double LogNormal(double median, double sigma, double min, double max) => Human.LogNormal(_random, median, sigma, min, max);

    private async Task<Picture?> Capture(CancellationToken ct) => (await _parts.Emulator.CaptureAsync(ct)).Picture;

    /// <summary>칸 안 아무 데나 사람처럼 누른다. 돌려주는 것 = 기록에 적는 꼴.</summary>
    private async Task<string> Tap(Box box, CancellationToken ct)
    {
        var tap = Human.PickTap(_random, box);
        await _parts.Emulator.PressAsync(tap.X, tap.Y, tap.X2, tap.Y2, tap.DurationMs, ct);
        return tap.Shown;
    }

    private static Box Must(Box? box, ScreenRow row, string what) =>
        box ?? throw new InvalidOperationException($"화면 '{row.Name}' 에 {what} 칸이 없어요");

    /// <summary>두 칸이 같은 자리인가 (변마다 tol 점까지 봐줌) — 창이 뜨는 중에는 단추가 커지며 움직인다.</summary>
    public static bool SameBox(Box a, Box b, int tol = 3) =>
        Math.Abs(a.X0 - b.X0) <= tol && Math.Abs(a.Y0 - b.Y0) <= tol && Math.Abs(a.X1 - b.X1) <= tol && Math.Abs(a.Y1 - b.Y1) <= tol;

    /// <summary>
    /// 결과 화면에서 「나가기」 를 누른 바로 뒤: 「일일 던전 보상을 수령하지 않았어요. 던전에서 나가시겠어요?」 창(<see cref="LeaveRules"/>)을
    /// <see cref="LeaveRules.LookSec"/> 초 안에서 찾아 다 뜬 뒤(두 번 봐서 「확인」 이 같은 자리)에 「확인」 을 누른다.
    /// 창이 안 보이면 그냥 넘어간다 (다음 화면은 늘 하던 대로 본다). 「확인」 을 두 번 눌러도 그대로면 false — 멈춘다.
    /// </summary>
    private async Task<bool> ConfirmLeave(Action<string> status, CancellationToken ct)
    {
        await Sleep(LogNormal(900, 0.3, 600, 1600), ct);
        var until = _clock.Now.AddSeconds(LeaveRules.LookSec);
        int taps = 0;
        while (_clock.Now < until)
        {
            if (await Capture(ct) is not { } frame) { await Sleep(500, ct); continue; }
            if (LeaveRules.Find(frame) is not { } first)
            {
                if (taps > 0) return true;                      // 눌렀더니 창이 사라졌다
                if (_table.Find(frame) is { } known && known.Row.Name != "result_skip") break;     // 창 없이 다음 화면으로 갔다
                await Sleep(Uniform(400, 700), ct);
                continue;
            }
            status("leave_confirm");
            if (taps >= 2)
            {
                Log("나가기 확인 창에서 「확인」을 2번 눌러도 그대로라 멈춰요");
                return false;
            }
            await Sleep(LogNormal(420, 0.3, 300, 900), ct);
            var settled = await Capture(ct) is { } again ? LeaveRules.Find(again) : null;
            if (settled is null || !SameBox(first.Ok, settled.Ok)) continue;
            string how = await Tap(settled.Tap, ct);
            taps++;
            Log($"  확인 창 (보상을 받지 않고 나가기) → 확인 ({how})");
            until = _clock.Now.AddSeconds(LeaveRules.LookSec);
            await Sleep(Uniform(1500, 2400), ct);
        }
        if (taps == 0) Log("  나가기를 눌렀는데 「보상을 수령하지 않았어요」 확인 창은 안 보였어요");
        return true;
    }

    /// <summary>
    /// 결과 화면에 노란 「보상 수령」 이 남아 있는가. 옵션이 꺼져 있을 때 기록에 한 줄 알려 주는 데만 쓴다 — 누르지 않는다.
    /// 글자 읽기와 상관없이 그림만 본다.
    /// </summary>
    public bool ClaimLeft(Picture frame)
    {
        foreach (var name in (string[])["claim_btn", "back_btn"])
        {
            if (!_table.Templates.TryGetValue(name, out var template)) return false;
            var (x, y) = _table.Pos[name];
            if (Matcher.Diff(frame, template, x, y) > ScreenTable.Threshold) return false;
        }
        return true;
    }

    /// <summary>멈출 때까지 돈다. 돌려주는 것 = 돈 바퀴 수.</summary>
    public async Task<int> RunAsync(CancellationToken ct = default)
    {
        var o = _options;
        var table = _table;
        var people = o.NoBlacklist ? null : _parts.People;
        var invariant = CultureInfo.InvariantCulture;

        var limits = new List<string>();
        if (o.MaxCycles > 0) limits.Add($"최대 {o.MaxCycles}바퀴");
        if (o.MaxHours > 0) limits.Add($"최대 {o.MaxHours.ToString(invariant)}시간");
        if (o.NoBreaks) limits.Add("쉬는 시간 없음");
        if (o.SkipPartner) limits.Add("파트너 매칭 거절");
        if (_claimReward) limits.Add("결과에서 보상 받기");
        if (limits.Count == 0) limits.Add("제한 없음");
        limits.InsertRange(0, [_parts.Emulator.Name, table.Target.Shown]);
        int blackCount = _parts.People?.BlackCount ?? 0;
        if (o.NoBlacklist) limits.Add("블랙리스트 끔");
        else if (blackCount > 0) limits.Add($"블랙리스트 {blackCount}명");
        Log("시작해요 (" + string.Join(" · ", limits) + ")");
        if (ClaimOffWhy.Length > 0) Log($"  ({ClaimOffWhy} · 확인 창을 읽을 수 없어서 「보상 수령」 이 남은 결과 화면에서는 누르지 않고 기다려요)");
        if (!o.NoBlacklist && _parts.People is { ReaderProblem.Length: > 0 } book) Log($"  ({book.ReaderProblem} · 블랙리스트는 이름 그림으로만 맞춰요)");

        var started = _clock.Now;
        int cycles = 0;
        int nextBreak = _random.Next(5, 12);
        DateTime? breakUntil = null;
        void Status(string state, string screen = "") =>
            _parts.Log.Status(new RunStatus(state, screen, cycles, nextBreak, !o.NoBreaks, breakUntil, started, _clock.Now));

        Status("starting");
        var lastKnown = _clock.Now;
        string lastSaid = "";
        string lastTap = "";
        int repeat = 0;
        int fails = 0;
        var handled = new Dictionary<string, Occurrence>(StringComparer.Ordinal);    // 준비 · 로비 화면이 이번에 나왔을 때 어떻게 했는지
        bool thumbsDone = false;
        string prevName = "";
        int navTaps = 0;                            // 고른 던전 화면까지 가려고 누른 횟수 (매칭을 누르면 0)
        bool lockedSeen = false;                    // 고른 난이도가 잠긴 화면을 한 번 봤음
        int navLimit = table.Combos.Count + 2;      // 이만큼 눌러도 못 찾으면 멈춤 (잠긴 난이도 · 없는 던전)
        int wrongMatch = 0;                         // 다른 던전 매칭 중을 연달아 본 횟수
        int cancelTaps = 0;                         // 다른 던전 매칭 취소를 누른 횟수 (매칭 중 화면을 벗어나면 0)
        bool matchWrong = false;                    // 마지막으로 본 매칭 중 화면이 고른 곳이 아니었음 → 그 매칭이 잡히면 거절
        int unknownTitle = 0;                       // 던전 화면 제목을 못 알아본 횟수 (넘어가는 중일 수 있어 두 번 보고 움직임)
        bool triedTab = false;                      // 모르는 제목에서 고른 난이도 탭을 눌러 봤나 (다음은 화살표)
        string lastAtlas = "";                      // 마지막으로 기록에 적은 지도 화면 (같은 화면이면 다시 안 적음)
        DateTime? claimAt = null;                   // 보상 수령: 마지막으로 「보상 수령」 을 누른 때 (이 뒤 ClaimConfirmSec 초 안에만 확인 창을 찾음)
        var claimWait = DateTime.MinValue;          //   이때까지는 「보상 수령」 을 다시 안 누름 (확인 창 · 「획득 완료」 가 뜰 시간)
        int claimTaps = 0;                          //   이번 결과 화면에서 「보상 수령」 을 누른 횟수
        int confirmTaps = 0;                        //   확인 창에서 「확인」 을 누른 횟수 (「보상 수령」 을 누를 때마다 0)
        bool claimLost = false;                     //   눌렀는데 아무것도 못 알아봤다고 이미 적음
        bool claimHint = false;                     //   옵션이 꺼져 있는데 「보상 수령」 이 남았다고 이미 적음
        int acceptNo = 0;                           // 수락 창이 새로 뜬 횟수
        int seenNo = -1;                            // 「최근 만난 사람」 에 마지막으로 남긴 수락 창 번호
        if (_parts.AtlasProblem.Length > 0) Log("화면 지도를 못 읽어서 모르는 화면 이름은 안 적어요 · " + _parts.AtlasProblem);

        // 모르는 화면 모으기: 할 일 표 · 지도 어디에도 없는 화면이 CollectAfterSec 초 동안 그대로면 한 장 남긴다
        //   판 안(수락 ~ 결과 사이)의 모르는 화면은 전투 · 불러오기 · 「준비 취소」 기다림이라 안 남긴다 — inRun 은 아는 화면을 볼 때만 바뀐다
        //   (전투도 줄인 그림으로는 거의 그대로라 30초를 넘김 · PowerShell 판 12-10 재생으로 봄)
        //   남기다 오류가 나면 (디스크 · 권한) 매크로는 그대로 돌고 이번 판에는 더 안 모은다
        //   화면 지도가 없으면 안 모은다 (퀘스트 · 길드 같은 아는 화면까지 다 모르는 화면이 되니까 · PowerShell 판 macro.ps1 과 같음)
        var unknown = o.CollectAfterSec > 0 && _parts.Atlas is not null ? _parts.Unknown : null;
        if (o.CollectAfterSec > 0 && _parts.Unknown is not null && _parts.Atlas is null) Log("  (화면 지도가 없어서 모르는 화면은 안 모아요)");
        Picture? unkThumb = null;
        var unkSince = DateTime.MinValue;
        bool unkSaved = false;
        bool inRun = false;
        string? SaveUnknown(Picture shot)
        {
            if (unknown is null) return null;
            try
            {
                return unknown.Save(shot);
            }
            catch (Exception e) when (e is not OperationCanceledException)
            {
                unknown = null;
                Log($"모르는 화면을 남기지 못해서 이번엔 더 안 모아요 ({e.Message})");
                return null;
            }
        }

        // 수락 화면: 같이 잡힌 사람을 보고 블랙리스트에 있는지 본다.
        //   창이 막 뜬 순간엔 이름이 안 그려져 있어서, 내 노란 이름이 보일 때까지 0.35초 간격으로 다섯 번 더 찍어 본다
        //   Gone = 읽는 사이 수락 화면이 사라졌다. 이름을 못 읽으면 막지 않고 수락한다
        async Task<(BlackHit? Hit, bool Gone)> CheckPeople(Picture first)
        {
            var source = first;
            MatchNames? read = null;
            for (int attempt = 0; attempt <= 5; attempt++)
            {
                if (attempt > 0)
                {
                    await _clock.Delay(350, ct);
                    if (await Capture(ct) is not { } own) continue;
                    if (table.Find(own) is not { } again || again.Row.Do != "accept") return (null, true);
                    source = own;
                }
                read = NameReader.Read(source);
                if (read.Me >= 0) break;
            }
            if (read!.Me < 0) Log("  (같이 잡힌 사람 이름이 안 보여서 확인 못 했어요)");
            // 같은 수락 창을 두 번 읽어도 「최근 만난 사람」 엔 한 번만 (거절 · 취소 뒤 새로 뜬 창은 따로 남김)
            //   읽다가 오류가 나면 못 남긴 것이니 번호를 그대로 둔다 → 같은 창을 다시 읽을 때 한 번 더 남겨 본다 (PowerShell 판과 같음)
            bool remember = seenNo != acceptNo;
            if (people is null)
            {
                seenNo = acceptNo;
                return (null, false);
            }
            try
            {
                var hit = people.Check(source, read, remember);
                seenNo = acceptNo;
                return (hit, false);
            }
            catch (Exception e) when (e is not OperationCanceledException)
            {
                Log($"  (이름을 못 읽었어요: {e.Message})");
                return (null, false);
            }
        }

        // 예상 못 한 오류로 꺼질 때도 기록에 남긴다
        try
        {
            while (true)
            {
                if (_parts.StopRequested()) { Log("멈춰 달라는 요청이 와서 멈춰요"); break; }
                if (o.MaxHours > 0 && (_clock.Now - started).TotalHours >= o.MaxHours) { Log($"정한 시간({o.MaxHours.ToString(invariant)}시간)이 지나서 멈춰요"); break; }

                if (await Capture(ct) is not { } frame)
                {
                    fails++;
                    if (fails >= 10) { Log($"화면을 10번 연속 못 찍어서 멈춰요 ({Korean.Josa(_parts.Emulator.Name, "을", "를")} 껐다 켜 주세요)"); break; }
                    await _clock.Delay(3000, ct);
                    continue;
                }
                fails = 0;
                if (frame.Width != 900 || frame.Height != 1600)
                {
                    Log($"화면 크기가 {frame.Width}x{frame.Height} 이에요. 900x1600 세로에서만 돌아서 멈춰요");
                    break;
                }
                var seen = table.Find(frame);
                Combo? combo = null;
                if (seen is { Row.Do: "dungeon" or "locked" or "wait_match" }) combo = table.FindCombo(frame);
                // 보상 수령: 「보상 수령」 을 방금 눌렀으면 모르는 화면이 그 확인 창인지 읽어 본다
                //   옵션이 꺼져 있으면 「보상 수령」 화면은 화면 표에 없는 모르는 화면 — 남아 있다고 기록에 한 줄 적기만 한다
                ClaimConfirm? confirm = null;
                bool claimLeft = false;
                if (seen is null)
                {
                    if (claimAt is { } pressed && (_clock.Now - pressed).TotalSeconds <= ClaimConfirmSec) confirm = _parts.ClaimConfirm?.Find(frame);
                    else if (!_claimReward && o.ClaimReward && !claimHint) claimLeft = ClaimLeft(frame);
                }
                // 던전 흐름 밖 화면이면 지도에서 이름만 찾는다 (누르지 않음)
                var atlasScreen = seen is null ? _parts.Atlas?.Find(frame) : null;

                if (seen is { } known) inRun = known.Row.Do is "accept" or "ready_up" or "lobby_vote";
                if (seen is not null || atlasScreen is not null || confirm is not null || inRun || unknown is null) unkThumb = null;
                else
                {
                    var thumb = UnknownScreens.Thumb(frame);
                    if (unkThumb is not null && UnknownScreens.Alike(thumb, unkThumb))
                    {
                        if (!unkSaved && (_clock.Now - unkSince).TotalSeconds >= o.CollectAfterSec)
                        {
                            unkSaved = true;
                            if (SaveUnknown(frame) is { } file) Log($"모르는 화면이 {o.CollectAfterSec}초째 그대로라 한 장 남겼어요: {file}");
                        }
                    }
                    else
                    {
                        unkThumb = thumb;
                        unkSince = _clock.Now;
                        unkSaved = false;
                    }
                }

                string curName = seen?.Row.Name ?? "";
                bool isNew = curName != prevName;       // 바로 앞에 본 화면과 다르면 새로 나온 것
                prevName = curName;
                if (isNew && seen is { Row.Do: "accept" }) acceptNo++;
                string atlasId = atlasScreen?.Id ?? "";
                if (curName.Length > 0) Status(curName);
                else if (confirm is not null) Status("claim_confirm");
                else Status("unknown", atlasId);
                if (seen is { } notResult && notResult.Row.Do != "result") thumbsDone = false;
                if (seen is not null) lastAtlas = "";
                else if (atlasId != lastAtlas)
                {
                    lastAtlas = atlasId;
                    if (atlasScreen is not null) Log($"지금 화면: {atlasScreen.Name} · 던전 매크로가 쓰는 화면이 아니라 기다려요");
                }

                if (seen is not { } found)
                {
                    // 보상 수령의 확인 창: 다 뜬 뒤에만 누른다 — 조금 뒤 다시 찍어 글도 맞고 노란 「확인」 이 같은 자리일 때
                    //   (뜨는 중에는 단추가 커지며 움직인다. 안 맞으면 안 누르고 다시 본다)
                    if (confirm is not null)
                    {
                        lastKnown = _clock.Now;
                        if (confirmTaps >= 2) { Log("보상 수령 확인 창에서 「확인」을 2번 눌러도 그대로라 멈춰요"); break; }
                        await Sleep(LogNormal(420, 0.3, 300, 900), ct);
                        var settled = await Capture(ct) is { } frameC ? _parts.ClaimConfirm?.Find(frameC) : null;
                        if (settled is null || !SameBox(confirm.Ok, settled.Ok)) continue;
                        string howC = await Tap(settled.Tap, ct);
                        confirmTaps++;
                        claimWait = _clock.Now.AddSeconds(6);
                        Log($"  확인 창 (보상 수령 횟수 1회 소모) → 확인 ({howC})");
                        await Sleep(Uniform(1800, 2800), ct);
                        continue;
                    }
                    if (claimAt is { } lost && !claimLost && (_clock.Now - lost).TotalSeconds > ClaimConfirmSec)
                    {
                        claimLost = true;
                        Log("  보상 수령을 눌렀는데 확인 창도 「획득 완료」도 못 알아봤어요 · 더 누르지 않고 기다려요");
                    }
                    if (claimLeft)
                    {
                        claimHint = true;
                        Log("결과 화면에 「보상 수령」이 남아 있어요 · 확인 창을 읽을 수 없어서 누르지 않아요 (직접 받고 나가 주세요)");
                    }
                    if ((_clock.Now - lastKnown).TotalMinutes >= o.IdleLimitMin)
                    {
                        // 멈추게 만든 화면을 남겨 둔다 (지도에도 없는 화면일 때 · 이미 같은 게 있으면 안 남김)
                        if (atlasScreen is null && unknown is not null && await Capture(ct) is { } last && SaveUnknown(last) is { } file)
                            Log($"멈추게 한 화면을 남겼어요: {file}");
                        Log($"아는 화면이 {o.IdleLimitMin}분 동안 안 나와서 멈춰요");
                        break;
                    }
                    await Sleep(Uniform(250, 800), ct);
                    continue;
                }

                var row = found.Row;
                lastKnown = _clock.Now;
                claimHint = false;
                if (row.Do != "claim")
                {
                    claimAt = null;
                    claimWait = DateTime.MinValue;
                    claimTaps = 0;
                    confirmTaps = 0;
                    claimLost = false;
                }
                bool maybe = row.Do is "ready_up" or "lobby_vote";
                // 던전 화면 · 매칭 중은 어느 던전인지까지 적는다 (던전이 바뀌면 다시 적음)
                string sayKey = row.Name, say = row.Say;
                if (row.Do is "dungeon" or "locked" or "wait_match")
                {
                    sayKey = row.Name + "|" + ComboName(combo);
                    say = $"{row.Say} · {ComboName(combo)}";
                    if (row.Do == "dungeon" && table.IsTarget(combo)) say += " → 매칭";
                }
                if (sayKey != lastSaid || (isNew && maybe))
                {
                    Log(say);
                    lastSaid = sayKey;
                }
                bool onDungeon = row.Do is "dungeon" or "locked";       // 어느 던전 · 난이도인지 제목이 보이는 화면
                if (!onDungeon) navTaps = 0;
                if (row.Do != "wait_match")
                {
                    wrongMatch = 0;
                    cancelTaps = 0;
                }
                if (onDungeon || row.Do == "result") matchWrong = false;

                if (row.Do == "wait")
                {
                    lastTap = "";
                    repeat = 0;
                    await Sleep(Uniform(300, 900), ct);
                    continue;
                }

                // 결과 화면에 노란 「보상 수령」 이 남아 있음 (옵션을 켰을 때만 이 줄이 화면 표에 있다)
                //   누른 뒤: 확인 창이 뜨면 위(모르는 화면 가지)에서 「확인」 → 「획득 완료」 가 되면 평소 결과 화면처럼 따봉 · 나가기
                //   이 가지는 꼭 continue 나 break 로 끝난다 — 아래 「꼭 누르기」 로 흘러가면 안 됨. 나가기(<)는 보상을 버리는 것이라 안 누른다
                if (row.Do == "claim")
                {
                    lastTap = "";
                    repeat = 0;
                    if (!_claimReward || _parts.ClaimConfirm is null || row.Claim is not { } claimBox)
                    {
                        Log("「보상 수령」 화면인데 옵션이 꺼져 있거나 누를 칸이 없어서 멈춰요");
                        break;
                    }
                    if (_clock.Now < claimWait)
                    {
                        await Sleep(Uniform(300, 600), ct);
                        continue;
                    }
                    if (claimTaps >= 3) { Log("「보상 수령」을 3번 눌러도 그대로라 멈춰요 (나가기는 누르지 않았어요)"); break; }
                    await Sleep(LogNormal(700, 0.4, 300, 2000), ct);
                    if (await Capture(ct) is not { } frame2) continue;
                    if (table.Find(frame2) is not { } still || still.Row.Name != row.Name) continue;
                    string how = await Tap(claimBox, ct);
                    claimTaps++;
                    confirmTaps = 0;
                    claimLost = false;
                    claimAt = _clock.Now;
                    claimWait = claimAt.Value.AddSeconds(4);
                    Log($"  보상 수령을 눌렀어요 ({how})");
                    await Sleep(Uniform(700, 1200), ct);
                    continue;
                }

                // 매칭 중: 고른 던전이면 기다림. 다른 던전(또는 모르는 제목)이면 한 번 더 본 뒤 취소
                if (row.Do == "wait_match")
                {
                    lastTap = "";
                    repeat = 0;
                    if (table.IsTarget(combo))
                    {
                        wrongMatch = 0;
                        matchWrong = false;
                        await Sleep(Uniform(300, 900), ct);
                        continue;
                    }
                    matchWrong = true;
                    wrongMatch++;
                    if (wrongMatch < 2)
                    {
                        await _clock.Delay(300, ct);
                        continue;
                    }
                    wrongMatch = 0;
                    if (cancelTaps >= 3) { Log($"{ComboName(combo)} 매칭 취소를 3번 눌러도 그대로라 멈춰요"); break; }
                    cancelTaps++;
                    await Sleep(LogNormal(500, 0.4, 200, 1500), ct);
                    string how = await Tap(Must(row.Tap, row, "누를"), ct);
                    Log($"  고른 곳({table.Target.Shown})이 아닌 {ComboName(combo)} 에서 매칭 중이라 취소했어요 ({how})");
                    await Sleep(Uniform(1500, 2500), ct);
                    continue;
                }

                // 준비 · 로비: 남을 기다리게 하니 빠르게
                //   준비: 누르기 직전에 다시 봐서 아직 노란 「준비」 일 때만 (자동 준비 뒤엔 같은 자리가 「준비 취소」). 그대로면 3초 뒤 다시, 세 번까지
                //   로비: 한 번 나올 때 한 번만 투표
                if (maybe)
                {
                    var now = _clock.Now;
                    if (isNew || !handled.TryGetValue(row.Name, out var occurrence))
                    {
                        occurrence = new Occurrence();
                        handled[row.Name] = occurrence;
                    }
                    bool canTap = true;
                    if (occurrence.LastTap is { } last) canTap = row.Do == "ready_up" && (now - last).TotalSeconds >= 3 && occurrence.Taps < 3;
                    if (!canTap)
                    {
                        await Sleep(Uniform(800, 2000), ct);
                        continue;
                    }

                    await Sleep(LogNormal(300, 0.5, 100, 900), ct);
                    if (await Capture(ct) is not { } frame2) continue;
                    if (table.Find(frame2) is not { } still || still.Row.Name != row.Name) continue;
                    var box = row.Do == "lobby_vote" ? Marks.LobbyBox(frame2) : row.Tap;
                    if (box is not { } target)
                    {
                        Log("  (노란 칸을 못 찾아서 그냥 둬요)");
                        occurrence.LastTap = _clock.Now;
                        occurrence.Taps = 99;
                        continue;
                    }

                    string how = await Tap(target, ct);
                    occurrence.LastTap = _clock.Now;
                    occurrence.Taps++;
                    if (row.Do == "ready_up")
                    {
                        await Sleep(Uniform(700, 1200), ct);
                        bool unchanged = await Capture(ct) is { } frame3 && table.Find(frame3) is { } after && after.Row.Name == row.Name;
                        Log(unchanged ? $"  준비를 눌렀는데 아직 그대로예요 ({how}) · 다시 볼게요" : $"  준비 눌렀어요 ({how})");
                        continue;
                    }
                    Log($"  투표했어요 ({how})");
                    await Sleep(row.After + Uniform(0, 800), ct);
                    continue;
                }

                // 쉬는 시간: 바퀴를 채웠고, 목록이나 던전 화면(매칭 전)에 있을 때만
                if (!o.NoBreaks && cycles >= nextBreak && row.Rest)
                {
                    double minutes = Uniform(2, 8);
                    Log($"{cycles} 바퀴 돌아서 {minutes.ToString("N1", invariant)}분 쉬어요");
                    var until = _clock.Now.AddMinutes(minutes);
                    breakUntil = until;
                    while (_clock.Now < until)
                    {
                        if (_parts.StopRequested()) break;      // 멈추는 것은 바퀴 맨 위가 한다
                        Status("break");
                        await _clock.Delay(5000, ct);
                    }
                    breakUntil = null;
                    nextBreak = cycles + _random.Next(5, 12);
                    lastKnown = _clock.Now;
                    continue;
                }

                // 시험용: 고른 곳까지 왔으면 매칭은 안 누르고 멈춤
                if (o.StopAtTarget && row.Do == "dungeon" && table.IsTarget(combo))
                {
                    Log($"(시험) {table.Target.Shown} 화면까지 왔어요 · 매칭은 안 누르고 멈춰요");
                    break;
                }

                // 고른 난이도가 잠겨 있으면 매칭 단추가 없다 → 한 번 더 보고(넘어오는 중일 수 있음) 까닭을 적고 멈춤
                if (row.Do == "locked" && table.IsTarget(combo))
                {
                    if (!lockedSeen)
                    {
                        lockedSeen = true;
                        await _clock.Delay(800, ct);
                        continue;
                    }
                    Log($"{Korean.Josa(table.Target.Shown, "이", "가")} 아직 잠겨 있어서 멈춰요 (게임의 「해제 조건」 을 채우면 돌 수 있어요)");
                    break;
                }
                lockedSeen = false;

                // 던전 화면인데 고른 곳이 아니면 한 걸음 (탭 · 화살표) 옮기고 다시 본다
                if (!onDungeon || combo is not null) { unknownTitle = 0; triedTab = false; }
                if (onDungeon && !table.IsTarget(combo))
                {
                    lastTap = "";
                    repeat = 0;
                    if (combo is null && unknownTitle < 1)
                    {
                        unknownTitle++;
                        await _clock.Delay(400, ct);
                        continue;
                    }
                    unknownTitle = 0;
                    navTaps++;
                    if (navTaps > navLimit)
                    {
                        Log($"{Korean.Josa(table.Target.Shown, "을", "를")} {navLimit}번 넘겨도 못 찾아서 멈춰요 (잠겨 있거나 아직 없는 던전일 수 있어요)");
                        break;
                    }
                    // 모르는 제목은 고른 던전의 다른 난이도일 수 있다 (자료에 없는 난이도) → 고른 난이도 탭을 먼저 눌러 보고, 그래도 모르면 화살표
                    triedTab = combo is null && !triedTab;
                    var step = triedTab ? table.TabStep : table.NextStep(combo);
                    await Sleep(LogNormal(600, 0.4, 250, 1800), ct);
                    string how = await Tap(Must(step.Box, row, "넘길"), ct);
                    Log($"  {table.Target.Shown} 쪽으로 {step.Say} ({how})");
                    await Sleep(Uniform(1200, 2000), ct);
                    continue;
                }

                // 결과 화면: 나가기 전에 같이 한 사람들 따봉 (순서 섞어서, 빠르게)
                bool resultSeen = false;
                if (row.Do == "result" && !o.NoThumbs && !thumbsDone)
                {
                    thumbsDone = true;
                    await Sleep(LogNormal(450, 0.35, 200, 1000), ct);
                    List<Box> boxes = [];
                    if (await Capture(ct) is { } frameT && table.Find(frameT) is { } still && still.Row.Name == row.Name)
                    {
                        boxes = Marks.ThumbBoxes(frameT, _thumbOff);
                        resultSeen = true;
                    }
                    if (boxes.Count > 0)
                    {
                        // 섞기: 칸마다 차례로 난수를 하나씩 뽑아 작은 것부터 (PowerShell 판의 Sort-Object { $Rng.Next() })
                        var keys = new int[boxes.Count];
                        for (int i = 0; i < keys.Length; i++) keys[i] = _random.Next();
                        foreach (int i in Enumerable.Range(0, boxes.Count).OrderBy(i => keys[i]))
                        {
                            await Tap(boxes[i], ct);
                            await Sleep(Uniform(150, 450), ct);
                        }
                        Log($"  따봉 {boxes.Count}명 줬어요");
                    }
                    else if (resultSeen)
                    {
                        Log("  따봉 줄 사람이 없어요");
                    }
                }

                // 누를 칸은 **마지막으로 본 화면** 기준이다: 목록이 그 사이 밀렸으면 밀린 자리를 누른다
                //   (PowerShell 판은 화면을 다시 볼 때 같은 줄의 「밀린 양」 을 고쳐 써서 그렇게 된다)
                var aim = found;
                if (resultSeen)
                {
                    // 따봉 때 결과 화면을 방금 확인했으니 다시 찍지 않고 바로 나가기
                    await Sleep(LogNormal(300, 0.4, 120, 700), ct);
                }
                else
                {
                    // 꼭 누르는 화면: 반응 시간만큼 기다렸다가, 아직 같은 화면인지 한 번 더 보고 누른다
                    await _clock.Delay(Human.ReactionMs(_random, row.Do, row.Dawdle), ct);
                    if (await Capture(ct) is not { } frame2) continue;
                    if (table.Find(frame2) is not { } still || still.Row.Name != row.Name) continue;
                    aim = still;
                    if (row.Do == "dungeon" && !table.IsTarget(table.FindCombo(frame2))) continue;

                    // 수락 전: 고른 곳이 아닌 던전에서 잡힌 매칭이면 거절 (수락 창은 제목을 가려서 바로 앞 매칭 중 화면으로 판단)
                    if (row.Do == "accept" && matchWrong)
                    {
                        string how = await Tap(Must(row.Decline, row, "거절"), ct);
                        Log($"  고른 곳({table.Target.Shown})이 아닌 던전 매칭이 잡혀서 거절했어요 ({how})");
                        matchWrong = false;
                        lastTap = "";
                        repeat = 0;
                        await Sleep(Uniform(3000, 6000), ct);
                        continue;
                    }

                    // 수락 전: 파트너가 낀 매칭이고 거절하기로 했으면 거절
                    if (row.Do == "accept" && row.Partner && o.SkipPartner)
                    {
                        string how = await Tap(Must(row.Decline, row, "거절"), ct);
                        Log($"  파트너가 낀 매칭이라 거절했어요 (-SkipPartner · {how})");
                        lastTap = "";
                        repeat = 0;
                        await Sleep(Uniform(3000, 6000), ct);
                        continue;
                    }

                    // 수락 전: 같이 잡힌 사람 이름을 보고 블랙리스트에 있으면 거절
                    if (row.Do == "accept" && !o.NoBlacklist)
                    {
                        var (hit, gone) = await CheckPeople(frame2);
                        if (gone) continue;         // 읽는 사이 화면이 넘어감 → 다시 보기
                        if (hit is not null)
                        {
                            string how = await Tap(Must(row.Decline, row, "거절"), ct);
                            Log($"  블랙리스트에 있는 「{hit.Name}」 님이 있어서 거절했어요 ({hit.How} · {how})");
                            lastTap = "";
                            repeat = 0;
                            await Sleep(Uniform(3000, 6000), ct);
                            continue;
                        }
                    }
                }

                if (row.Name == lastTap) repeat++;
                else repeat = 1;
                if (repeat > 6) { Log($"같은 화면({row.Name})에서 6번 눌러도 안 넘어가서 멈춰요"); break; }

                await Tap(Must(table.TapBox(aim), row, "누를"), ct);
                lastTap = row.Name;
                if (row.Do == "dungeon") navTaps = 0;
                // 보상 수령이 남은 채로 「나가기」 를 누르면 「보상을 수령하지 않았어요. 나가시겠어요?」 창이 뜬다 — 이 탭 바로 뒤에만 찾아 「확인」
                if (row.Name == "result_skip" && !await ConfirmLeave(s => Status(s), ct)) break;
                if (row.Do == "result" && repeat == 1)
                {
                    cycles++;
                    Log($"한 바퀴 끝 · {cycles}번째");
                    if (o.MaxCycles > 0 && cycles >= o.MaxCycles) { Log("정한 횟수를 채워서 멈춰요"); break; }
                }
                await Sleep(row.After + Uniform(0, 1200), ct);
            }
        }
        catch (OperationCanceledException)
        {
            Log("멈춰 달라는 요청이 와서 멈춰요");
        }
        catch (Exception e)
        {
            Log($"예상 못 한 오류로 멈춰요: {e.Message}");
        }
        Status("stopped");
        return cycles;
    }
}
