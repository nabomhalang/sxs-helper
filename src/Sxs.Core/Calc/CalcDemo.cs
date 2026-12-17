namespace Sxs.Core.Calc;

/// <summary>창 없이 시험할 때 계산기를 만지는 차례 (윈도우 · 맥이 같은 것을 해 본다). 시각은 2026-12-12 16:20 으로 둔다.</summary>
public static class CalcDemo
{
    public const string Exp = "type:level=95,type:exp=120000,type:rate=52000,type:goal=110,type:open=2026-11-20",
        Server = "tab:server,type:open=2026-11-20",
        Star = "tab:star,type:Character=112,type:Gear=110 112 108 111 109,type:Skill=106.5,type:Fantomon=105,type:Relic=12.5";

    /// <summary>이름 · 누르는 것 · 그때 보여야 하는 것.</summary>
    public static readonly IReadOnlyList<(string What, string Press, string[] Want)> Script =
    [
        ("calc-first", "tab:exp", ["tab=exp exp=True server=False star=False", "title=[시즌 1 레벨별 경험치]", "rows=138", "marks=0"]),
        ("calc-level", "type:level=95", ["title=[100레벨까지 경험치 3,599,054]", "hint=[다음 레벨까지 678,226 가운데 0.0%]", "rows=26"]),
        ("calc-too-much", "type:exp=678226", ["hint=[95레벨의 경험치는 0 ~ 678,225 이에요]", "title=[시즌 1 레벨별 경험치]"]),
        ("calc-exp", "type:exp=120000", ["hint=[다음 레벨까지 678,226 가운데 17.7%]"]),
        ("calc-rate", "type:rate=5.2만", ["title=[100레벨까지 2일 14시간]"]),
        ("calc-boost-off", "boost", ["title=[100레벨까지 2일 18시간]"]),
        ("calc-boost-on", "boost", ["title=[100레벨까지 2일 14시간]"]),
        ("calc-goal", "type:goal=110", ["title=[110레벨까지 10일 6시간]"]),
        ("calc-season-2", "season:calcexp=2", ["rows=26"]),
        ("calc-season-1", "season:calcexp=1", ["title=[110레벨까지 10일 6시간]"]),
        ("calc-server", "tab:server", ["tab=server exp=False server=True star=False", "title=[내 서버가 언제 열렸나요?]", "month=[]", "groups=12"]),
        ("calc-open-bad", "type:open=어제", ["title=[날짜를 못 읽었어요]", "month=[]"]),
        ("calc-open", "type:open=2026-11-20", ["title=[오늘은 23일째 · 시즌 1의 12일째]", "month=[2026년 12월]", "day=[12월 12일 토요일]"]),
        ("calc-open-before", "step:-1", ["title=[오늘은 24일째 · 시즌 1의 13일째]", "2026-11-19"]),
        ("calc-open-after", "step:1", ["title=[오늘은 23일째 · 시즌 1의 12일째]"]),
        ("calc-month", "month:1", ["month=[2027년 1월]", "day=[12월 12일 토요일]"]),
        ("calc-day", "day:2027-01-05", ["day=[1월 5일 화요일]"]),
        ("calc-today", "month:0", ["month=[2026년 12월]", "day=[12월 12일 토요일]"]),
        ("calc-marks", "tab:exp", ["marks=3"]),
        ("calc-star", "tab:star", ["star=True", "title=[레벨을 적으면 별을 셈해 드려요]", "before=False"]),
        ("calc-star-level", "type:Character=112", ["title=[별 22개]", "next=[별 40개 · 경험치 획득 +2%]"]),
        ("calc-star-gear", "type:Gear=110 112 108 111 109", ["title=[별 41개]"]),
        ("calc-star-season", "season:calcstar=2", ["before=True"]),
        ("calc-star-back", "season:calcstar=1", ["before=False", "title=[별 41개]", "saved=95/2026-11-20/1"]),
    ];
}
