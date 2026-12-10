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
    var table = data.Table(a.Need("dungeon"), a.Get("difficulty") ?? "hard", a.Get("opt") is { } opt ? [opt] : []);
    foreach (var line in table.Describe()) Console.WriteLine(line);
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
        """);
    return 2;
}
