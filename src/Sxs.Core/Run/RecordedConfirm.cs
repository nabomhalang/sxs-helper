using System.Globalization;
using Sxs.Core.Vision;

namespace Sxs.Core.Run;

/// <summary>
/// 재생 전용: 보상 수령 확인 창을 직접 읽지 않고, 화면 파일마다 적어 둔 답을 돌려준다.
/// 답은 PowerShell 판이 같은 화면에서 낸 것이다 (tools/parity/dump-claim.ps1) — 글자 읽기 없이도
/// 몸통이 확인 창을 다루는 흐름(다 뜰 때까지 기다림 · 「확인」 누르기 · 다시 누르기까지의 틈)을 PowerShell 판과 맞춰 볼 수 있다.
/// 적어 둔 답에 없는 화면을 물으면 오류다 — 조용히 「확인 창이 아니다」 로 넘기지 않는다.
/// </summary>
public sealed class RecordedConfirm : IClaimConfirmFinder
{
    private readonly ReplayEmulator _replay;
    private readonly IReadOnlyDictionary<string, ClaimConfirm?> _answers;

    public RecordedConfirm(ReplayEmulator replay, IReadOnlyDictionary<string, ClaimConfirm?> answers)
    {
        _replay = replay;
        _answers = answers;
    }

    /// <summary>물어본 횟수.</summary>
    public int Asked { get; private set; }

    public ClaimConfirm? Find(Picture frame)
    {
        string file = _replay.CurrentFile ?? throw new InvalidOperationException("아직 보여 준 화면이 없어요.");
        string name = Path.GetFileName(file);
        string folder = Path.GetFileName(Path.GetDirectoryName(file) ?? "");
        Asked++;
        if (_answers.TryGetValue(folder + "/" + name, out var answer) || _answers.TryGetValue(name, out answer)) return answer;
        throw new InvalidOperationException($"확인 창 정답지에 없는 화면이에요: {folder}/{name}");
    }

    /// <summary>
    /// 정답지 읽기. 화면마다 두 줄: 「F 파일 가로x세로」 · 「C -」(확인 창이 아님) 또는 「C ok=x0,y0,x1,y1 tap=x0,y0,x1,y1」.
    /// 파일은 「폴더/파일.png」 또는 「파일.png」. 「#」 으로 시작하는 줄은 건너뛴다.
    /// </summary>
    public static Dictionary<string, ClaimConfirm?> Parse(IEnumerable<string> lines)
    {
        var answers = new Dictionary<string, ClaimConfirm?>(StringComparer.OrdinalIgnoreCase);
        string? file = null;
        foreach (string raw in lines)
        {
            string line = raw.Trim();
            if (line.Length == 0 || line[0] == '#') continue;
            string[] parts = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            if (parts[0] == "F" && parts.Length >= 2)
            {
                file = parts[1];
            }
            else if (parts[0] == "C" && file is not null)
            {
                if (parts.Length == 2 && parts[1] == "-") answers[file] = null;
                else if (parts.Length == 3 && parts[1].StartsWith("ok=", StringComparison.Ordinal) && parts[2].StartsWith("tap=", StringComparison.Ordinal))
                    answers[file] = new ClaimConfirm(BoxOf(parts[1][3..], line), BoxOf(parts[2][4..], line));
                else throw new FormatException($"확인 창 정답지의 줄을 못 읽었어요: {line}");
                file = null;
            }
            else
            {
                throw new FormatException($"확인 창 정답지의 줄을 못 읽었어요: {line}");
            }
        }
        return answers;
    }

    private static Box BoxOf(string text, string line)
    {
        string[] n = text.Split(',');
        if (n.Length != 4) throw new FormatException($"확인 창 정답지의 줄을 못 읽었어요: {line}");
        int At(int i) => int.Parse(n[i], NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture);
        return new Box(At(0), At(1), At(2), At(3));
    }
}
