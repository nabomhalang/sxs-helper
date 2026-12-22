using Sxs.Cli;
using Sxs.Core.Screens;

// 만드는 사람이 쓰는 도구 (창 없음). 쓰는 법은 README 의 「저장 화면으로 맞춰 보기」.
Console.OutputEncoding = new System.Text.UTF8Encoding(false);
if (args.Length == 0) return Usage();
try
{
    return args[0] switch
    {
        "parity" => Parity.Run(Args.Parse(args[1..])),
        "table" => Table(Args.Parse(args[1..])),
        "atlas" => AtlasCommand(Args.Parse(args[1..])),
        "probe" => Probe.Run(Args.Parse(args[1..])),
        "names" => NamesParity.Run(Args.Parse(args[1..])),
        "run" => RunCommand.Run(Args.Parse(args[1..])),
        "people" => PeopleCommand.Run(Args.Parse(args[1..])),
        "live" => LiveCommand.Run(Args.Parse(args[1..])),
        "ocr-pixels" => OcrPixels.Run(Args.Parse(args[1..])),
        "ocr-check" => OcrCommands.Check(),
        "ocr-claim" => OcrCommands.Claim(Args.Parse(args[1..])),
        "ocr-names" => OcrCommands.Names(Args.Parse(args[1..])),
        "shop-read" => ShopCommand.Read(Args.Parse(args[1..])),
        "shop-lines" => ShopCommand.Lines(Args.Parse(args[1..])),
        "goto" => HomeworkCommand.GoTo(Args.Parse(args[1..])),
        "homework" => HomeworkCommand.Run(Args.Parse(args[1..])),
        "gather-look" => GatherCommand.Look(Args.Parse(args[1..])),
        "gather-place" => GatherCommand.Place(Args.Parse(args[1..])),
        "gather-rings" => GatherCommand.Rings(Args.Parse(args[1..])),
        "gather-sprites" => GatherCommand.Sprites(Args.Parse(args[1..])),
        "gather" => GatherCommand.Run(Args.Parse(args[1..])),
        _ => Usage(),
    };
}
catch (Exception e) when (e is IOException or ArgumentException or FormatException or InvalidOperationException or GameDataException)
{
    Console.Error.WriteLine($"오류 ({e.GetType().Name}): {e.Message}");
    return 2;
}

static int Table(Args a)
{
    var data = GameData.Load(a.Need("data"));
    string dungeon = a.Need("dungeon");
    if (dungeon != "all")
    {
        var table = data.Table(dungeon, a.Get("difficulty") ?? "hard", a.Get("opt") is { } opt ? [opt] : []);
        foreach (var line in table.Describe()) Console.WriteLine(line);
        return 0;
    }
    // 던전 · 난이도마다, 옵션 없이 한 번 + 자료에 나오는 옵션마다 한 번
    var options = data.Dungeons.SelectMany(d => d.Screens).Concat(data.Common.Screens)
        .Select(s => s.Opt).Where(o => o.Length > 0).Distinct().OrderBy(o => o, StringComparer.Ordinal).ToList();
    foreach (var d in data.Dungeons)
        foreach (var difficulty in d.Difficulties)
            foreach (var option in options.Prepend("-"))
            {
                Console.WriteLine($"TABLE {d.Id}/{difficulty.Id}/{option}");
                foreach (var line in data.Table(d.Id, difficulty.Id, option == "-" ? [] : [option]).Describe()) Console.WriteLine(line);
            }
    return 0;
}

static int AtlasCommand(Args a)
{
    var atlas = Atlas.Load(Path.Combine(a.Need("data"), "atlas"));
    if (a.Get("from") is { } from)
    {
        string to = a.Need("to");
        var route = atlas.Route(from, to);
        if (route is null)
        {
            Console.WriteLine("길이 없어요 (또는 지도에 없는 화면).");
            return 1;
        }
        Console.WriteLine(atlas.Get(from)!.Name);
        foreach (var step in route)
            Console.WriteLine($"  → {atlas.Get(step.To)!.Name}  ({(step.Tap is { } tap ? $"{tap.X},{tap.Y} 누르기" : $"키 {step.Key}")})");
        return 0;
    }
    if (a.Get("shots") is { } shots)
    {
        // 저장 화면마다 지도의 어느 화면인지 — 같은 화면이 이어지면 한 줄로 (「처음 ~ 끝 화면 id」 · 모르는 화면은 「?」)
        string? runId = null, runFirst = null, runLast = null;
        void Flush()
        {
            if (runFirst is null) return;
            Console.WriteLine(runFirst == runLast ? $"{runFirst} {runId}" : $"{runFirst} ~ {runLast} {runId}");
        }
        bool near = a.Get("near") == "yes";
        foreach (var (file, rel) in Sxs.Cli.OcrCommands.Frames(Path.GetFullPath(shots), a.Get("only")))
        {
            if (Sxs.Cli.OcrCommands.TryLoad(file) is not { } frame) continue;
            string id = atlas.Find(frame)?.Id ?? "?";
            if (near && id == "?")
            {
                // 모르는 화면이면 가장 가까운 화면 셋 (조각마다의 평균 색 차이 · 맞음 = 6 이하)
                var best = atlas.Screens
                    .Select(s => (s.Id, Diffs: s.Need.Select(n => Sxs.Core.Vision.Matcher.Diff(frame, n.Picture, n.X, n.Y)).ToList()))
                    .OrderBy(s => s.Diffs.Max()).Take(3)
                    .Select(s => $"{s.Id} {string.Join('/', s.Diffs.Select(d => d.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture)))}");
                id = $"? (가까운 것: {string.Join(" · ", best)})";
            }
            if (id != runId)
            {
                Flush();
                runId = id;
                runFirst = rel;
            }
            runLast = rel;
        }
        Flush();
        return 0;
    }
    bool routes = a.Get("routes") == "all";
    foreach (var line in atlas.Describe().Where(l => routes || l.StartsWith("ATLAS ", StringComparison.Ordinal))) Console.WriteLine(line);
    return 0;
}

static int Usage()
{
    Console.WriteLine("""
        sxs-cli parity --golden <정답지> --shots <저장 화면 폴더> --data <data 폴더> [--show 10]
            PowerShell 판이 저장 화면에서 낸 값(정답지)과 이 코드가 내는 값을 한 줄씩 맞춰 본다.
            다르면 끝 코드 1. (--data 대신 --refs <기준 그림이 든 폴더> 를 주면 그림 비교만 본다)
        sxs-cli table --data <data 폴더> --dungeon <id> [--difficulty hard] [--opt claim]
            고른 던전의 화면 표를 적는다 (기준 그림 자리 · 화면 줄 순서 · 누를 칸).
            --dungeon all 이면 던전 · 난이도 · 옵션마다 전부 (시험 고정 자료 screen-tables.txt 의 꼴).
        sxs-cli atlas --data <data 폴더> [--from <id> --to <id>] [--routes all]
            화면 지도를 적는다 (보는 순서 · 조각 · 나가는 법 · 이어진 화면). --from · --to 를 주면 그 길만,
            --routes all 이면 모든 화면 쌍의 길까지 (시험 고정 자료 atlas.txt 의 꼴).
        sxs-cli atlas --data <data 폴더> --shots <저장 화면 폴더> [--only <폴더 이름>] [--near yes]
            저장 화면마다 지도의 어느 화면인지 (이어지는 같은 화면은 한 줄 · 모르는 화면은 「?」). 화면 id 만 적는다.
            --near yes 면 모르는 화면마다 가장 가까운 화면 셋과 조각마다의 차이 (맞음 = 6 이하).
        sxs-cli names --golden <정답지> --shots <저장 화면 폴더> [--show 10]
            수락 화면에서 찾는 「내 칸 · 이름 줄 · 이름 그림」 을 PowerShell 판의 값(tools/parity/dump-names.ps1)과 맞춰 본다.
        sxs-cli run --replay <저장 화면 폴더> --data <data 폴더> [--dungeon haesingung] [--difficulty hard] [--seed 1] [--log <파일>]
                    [--opt claim,no-blacklist,no-thumbs,no-breaks,skip-partner,stop-at-target] [--confirm <확인 창 정답지>] [--max-cycles 0] [--max-hours 0]
                    [--idle-min 10] [--capture-ms 0] [--start "2026-01-01 09:00:00"] [--people <장부 폴더>] [--ocr windows]
            던전 매크로를 저장 화면으로 돌려 본다. 에뮬레이터는 안 쓰고, 누르기는 기록에 「(시험)」 으로만 남는다.
            시계가 가짜라 바로 끝난다 (--capture-ms = 한 번 찍는 데 드는 것으로 칠 시간). 씨앗을 주면 늘 같은 기록.
            --people 을 주면 그 폴더의 블랙리스트로 수락 화면을 살피고, 본 사람을 거기에 남긴다.
            --ocr windows 를 주면 이름 글자 · 보상 수령 확인 창을 Windows 글자 읽기로 실제로 읽는다 (윈도우에서만 · 안 주면 이름 그림으로만).
        sxs-cli live --data <data 폴더> [--dungeon haesingung] [--difficulty hard] [--emulator ld] [--index 0] [--press yes]
                     [--opt …] [--max-cycles 0] [--max-hours 0] [--idle-min 10] [--people <장부 폴더>] [--log <파일>] [--stop-file <파일>] [--seconds 60]
            던전 매크로를 실제 에뮬레이터로 돌린다. **기본은 보기만 한다** (찍고 읽기만 · 누르려던 것은 기록에 「(누르지 않음)」 · 60초 뒤 멈춤).
            --press yes 를 줘야 실제로 누른다. 멈추기: Ctrl+C · --stop-file 로 준 파일 만들기. PowerShell 판 매크로가 돌고 있으면 시작하지 않는다.
        sxs-cli ocr-pixels --shots <저장 화면 폴더> --out <파일> [--only <폴더 이름>]      (윈도우에서만)
            글자 읽기에 넣을 그림의 지문을 적는다 (tools/parity/dump-ocr-pixels.ps1 의 것과 견준다). 글자는 읽지 않는다.
        sxs-cli ocr-check                                                                  (윈도우에서만)
            이 컴퓨터에서 Windows 글자 읽기(한국어)가 되는지 본다.
        sxs-cli ocr-claim --shots <저장 화면 폴더> --out <파일> [--only <폴더 이름>]       (윈도우에서만)
            화면마다 보상 수령 확인 창인지 글자로 읽어 본 답 (tools/parity/dump-claim.ps1 의 것과 견준다). 읽은 글자는 안 적는다.
        sxs-cli ocr-names --shots <저장 화면 폴더> --data <data> --out <파일> [--only <폴더 이름>]   (윈도우에서만)
            수락 화면의 이름 줄을 읽은 글자 수와 지문 (tools/parity/dump-ocr-text.ps1 의 것과 견준다). 읽은 글자는 안 적는다.
        sxs-cli shop-read --shots <저장 화면 폴더> --data <data> --dialog <창 id|all> [--only <폴더 이름>] [--save <폴더>] [--tries all]   (윈도우에서만)
            구매 · 기부 · 임대 창의 숫자(n/N · 값 · 남은 시간)를 읽는다 (data/shop.toml 의 자리). 못 읽은 칸은 「?」 와
            배율마다 읽은 글 — 숫자와 창 낱말만 남기고 나머지는 「·」. --save 는 글자 읽기에 넣은 그림을 남긴다.
        sxs-cli shop-lines --shots <저장 화면 폴더> --area x,y,폭,높이 [--ink dark|light|gold|orange] [--only <폴더 이름>] [--save <폴더>]   (윈도우에서만)
            넓은 범위를 줄마다 읽어 줄 높이(화면 y)와 거른 글을 적는다 — 새 창의 칸 자리를 찾을 때.
        sxs-cli goto --data <data 폴더> --to <화면 id>[,<화면 id>…] [--press yes] [--max-wrong 1] [--seconds 600] [--stop-file <파일>] [--emulator ld] [--index 0] [--log <파일>]
            화면 지도대로 실제 에뮬레이터에서 그 화면까지 간다. **기본은 보기만** (지금 화면과 갈 길만 적음) — --press yes 를 줘야 누른다.
            지도에 없는 화면이면 아무것도 안 누르고 멈춘다. 다른 매크로가 돌고 있으면 시작하지 않는다.
        sxs-cli homework --data <data 폴더> --items <숙제id:횟수>[,…] [--mode open|buy] [--press yes] [--ledger <파일>] [--unverified yes] [--seconds 600] [--stop-file <파일>] …   (윈도우에서만)
            일일 숙제 대신 사기. **기본은 보기만**. --press yes --mode open = 찾아가서 창을 열고 숫자를 읽고 닫기만 (사는 단추 · 수량 「+」 · 확인은 안 누름).
            --mode buy = 실제로 산다 (--press yes · --ledger 가 꼭 있어야 함 · 창의 n/N 과 값 · 합계가 숙제 표와 같을 때만).
            숙제 표에서 verified = false 인 흐름은 --unverified yes 를 줘야 한다 (만드는 사람이 자기 계정에서 볼 때만).
        sxs-cli people --dir <장부 폴더>
            블랙리스트 · 최근 만난 사람 파일을 읽어 본다. 이름은 안 보여 주고 수 · 글자 수 · 이름 그림의 지문만.
        sxs-cli probe [--emulator ld|mumu|bluestacks|nox] [--index 0] [--data <data 폴더> [--dungeon <id>]] [--save <파일.png>]
            실제 에뮬레이터를 읽기만 하며 점검한다: 찾기 · 켜짐 · 화면 설정 · 한 장 찍기 · (자료를 주면) 화면 이름.
            누르지 않는다. 매크로가 도는 중이면 아무것도 하지 않고 끝 코드 3.
            (폴더를 직접 줄 때: --ld-dir · --mumu-dir · --bluestacks-dir · --nox-dir · --adb · --serial)
        """);
    return 2;
}
