using Sxs.Core.People;

namespace Sxs.Cli;

/// <summary>
/// sxs-cli people --dir: 블랙리스트 · 최근 만난 사람 파일을 읽어 본다 (PowerShell 판의 폴더도 같은 꼴이라 그대로 읽힌다).
/// **이름은 보여 주지 않는다** — 몇 명인지, 이름이 몇 글자인지, 이름 그림의 크기와 지문만. (다른 사람 닉네임이 화면 · 기록으로 새지 않게.)
/// </summary>
internal static class PeopleCommand
{
    public static int Run(Args a)
    {
        var store = new PeopleStore(a.Need("dir"));
        var black = store.Black();
        Console.WriteLine($"black {black.Count}");
        foreach (var p in black)
            Console.WriteLine($"B id={p.Id} name={p.Name.Length}자 sig={Shown(p.Sig, store.BlackSig(p))} from={(p.From.Length > 0 ? p.From : "-")}");
        var seen = store.Seen();
        Console.WriteLine($"seen {seen.Count}");
        foreach (var p in seen)
            Console.WriteLine($"S time={p.Time} read={p.Read.Length}자 sig={Shown(p.Sig, store.SeenSig(p))}");
        foreach (string bad in store.Quarantined) Console.WriteLine($"(깨진 파일을 옮겨 뒀어요: {bad})");
        return 0;
    }

    private static string Shown(string file, NameSig? sig) =>
        file.Length == 0 ? "-" : sig is null ? $"{file}:못 읽음" : $"{file}:{sig.Fingerprint()}";
}
