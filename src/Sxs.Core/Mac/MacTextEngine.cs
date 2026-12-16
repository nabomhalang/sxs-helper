using System.Text.Json;
using Sxs.Core.Run;
using Sxs.Core.Vision;

namespace Sxs.Core.Mac;

/// <summary>
/// 맥 글자 읽기: 일꾼(`--serve-ocr` · Apple Vision)에게 PNG 를 base64 로 한 줄 주고 답 한 줄을 받는다.
/// 일꾼은 처음 읽을 때 켜고(앱이 켜질 때가 아니라), 죽으면 다음 읽기 때 한 번 다시 켠다. 여러 스레드에서 불러도 한 번에 하나씩.
/// </summary>
public sealed class MacTextEngine(string helperFile) : ITextEngine, IDisposable
{
    public static readonly IReadOnlyList<string> Args = ["--serve-ocr"];

    /// <summary>그림 하나 읽기 (글자가 많은 구매 창도 1초 안쪽이지만, 처음 켜질 때 Vision 이 모델을 읽느라 느릴 수 있다).</summary>
    public static readonly TimeSpan Timeout = TimeSpan.FromSeconds(15);

    private readonly Lock _gate = new();
    private LineExchange? _exchange;
    private string _problem = File.Exists(helperFile) ? "" : "맥 글자 읽기 도우미를 못 찾았어요 · 앱을 다시 받아 주세요";

    public string Problem
    {
        get { lock (_gate) return _problem; }
    }

    public IReadOnlyList<TextLine> ReadLines(Picture image)
    {
        string line = Convert.ToBase64String(image.ToPng());
        lock (_gate)
        {
            for (int attempt = 0; attempt < 2; attempt++)
            {
                if (_exchange is not { Alive: true })
                {
                    _exchange?.Dispose();
                    _exchange = LineExchange.Start(helperFile, Args, out string problem);
                    if (_exchange is null)
                    {
                        _problem = problem;
                        return [];
                    }
                }
                if (_exchange.Ask(line, Timeout) is { } answer)
                {
                    _problem = "";
                    return Parse(answer);
                }
                // 죽었거나 너무 오래 걸린다 → 새로 켜서 한 번 더
                _exchange.Dispose();
                _exchange = null;
            }
            _problem = "맥 글자 읽기가 답하지 않아요 · 앱을 껐다 켜 주세요";
            return [];
        }
    }

    /// <summary>{"lines":[{"text","x","y"}…]} — 꼴이 다르면 빈 목록.</summary>
    public static IReadOnlyList<TextLine> Parse(string json)
    {
        try
        {
            using var doc = JsonDocument.Parse(json);
            if (doc.RootElement.ValueKind != JsonValueKind.Object
                || !doc.RootElement.TryGetProperty("lines", out var lines) || lines.ValueKind != JsonValueKind.Array) return [];
            var found = new List<TextLine>();
            foreach (var item in lines.EnumerateArray())
            {
                if (item.ValueKind != JsonValueKind.Object || !item.TryGetProperty("text", out var text) || text.ValueKind != JsonValueKind.String) continue;
                found.Add(new TextLine(text.GetString()!, Int(item, "y"), Int(item, "x")));
            }
            return found;
        }
        catch (JsonException)
        {
            return [];
        }
    }

    private static int Int(JsonElement item, string name) =>
        item.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.Number && value.TryGetDouble(out double v) ? (int)Math.Round(v) : 0;

    public void Dispose()
    {
        lock (_gate)
        {
            _exchange?.Dispose();
            _exchange = null;
        }
    }
}
