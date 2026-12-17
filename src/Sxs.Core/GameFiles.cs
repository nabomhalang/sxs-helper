using Sxs.Core.Homework;
using Sxs.Core.Screens;

namespace Sxs.Core;

/// <summary>
/// 실행 파일 옆 data\ 에 든 화면 자료 (화면 정의 · 던전 · 화면 지도 · 기준 그림).
/// 못 읽어도 앱은 켜진다 — 그때는 던전 화면이 까닭을 보여 주고 시작 버튼이 잠긴다. 업데이트는 그대로 된다.
/// </summary>
public sealed class GameFiles
{
    /// <summary>자료 폴더를 다른 곳으로 돌릴 때 쓰는 환경 변수 (시험용).</summary>
    public const string DataVariable = "SXS_GAME_DATA";

    public required string Dir { get; init; }
    public GameData? Data { get; init; }

    /// <summary>자료를 못 읽었으면 그 까닭.</summary>
    public string Problem { get; init; } = "";

    public Atlas? Atlas { get; init; }
    public string AtlasProblem { get; init; } = "";

    /// <summary>일일 숙제 표 (data/homework.toml · 던전 자료와 따로 읽는다 — 못 읽으면 숙제 화면만 까닭을 보인다).</summary>
    public HomeworkTable? Homework { get; init; }
    public string HomeworkProblem { get; init; } = "";

    /// <summary>구매 창에서 읽을 칸 (data/shop.toml · 숙제 대신 사기에만 쓴다).</summary>
    public ShopLayouts? Shop { get; init; }
    public string ShopProblem { get; init; } = "";

    /// <summary>계산기 자료 (data/calc.toml).</summary>
    public Calc.CalcTable? Calc { get; init; }
    public string CalcProblem { get; init; } = "";

    public static string DefaultDir
    {
        get
        {
            var overridden = Environment.GetEnvironmentVariable(DataVariable);
            return !string.IsNullOrWhiteSpace(overridden) ? Path.GetFullPath(overridden) : Path.Combine(AppContext.BaseDirectory, "data");
        }
    }

    public static GameFiles Load() => Load(DefaultDir);

    public static GameFiles Load(string dir)
    {
        GameData? data = null;
        string problem = "";
        try
        {
            if (!Directory.Exists(dir)) problem = "화면 자료 폴더가 없어요: " + dir;
            else
            {
                data = GameData.Load(dir);
                if (data.Dungeons.Count == 0)
                {
                    data = null;
                    problem = "던전 자료가 하나도 없어요: " + Path.Combine(dir, "dungeons");
                }
            }
        }
        catch (Exception e)
        {
            // 무슨 까닭이든 창은 켜져야 한다 (업데이트로 고친 판을 받을 수 있게)
            problem = e.Message;
        }

        Atlas? atlas = null;
        string atlasProblem = "";
        if (data is not null)
        {
            try
            {
                atlas = Atlas.Load(Path.Combine(dir, "atlas"));
            }
            catch (Exception e)
            {
                atlasProblem = e.Message;
            }
        }
        HomeworkTable? homework = null;
        string homeworkProblem = "";
        try
        {
            homework = HomeworkTable.Load(dir);
        }
        catch (Exception e)
        {
            homeworkProblem = e.Message;
        }
        ShopLayouts? shop = null;
        string shopProblem = "";
        try
        {
            shop = ShopLayouts.Load(dir);
        }
        catch (Exception e)
        {
            shopProblem = e.Message;
        }
        Calc.CalcTable? calc = null;
        string calcProblem = "";
        try
        {
            calc = Sxs.Core.Calc.CalcTable.Load(dir);
        }
        catch (Exception e)
        {
            calcProblem = e.Message;
        }
        return new GameFiles
        {
            Dir = dir, Data = data, Problem = problem, Atlas = atlas, AtlasProblem = atlasProblem,
            Homework = homework, HomeworkProblem = homeworkProblem, Shop = shop, ShopProblem = shopProblem,
            Calc = calc, CalcProblem = calcProblem,
        };
    }
}
