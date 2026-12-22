using Sxs.Core.Emulators;
using Sxs.Core.Gather;
using Sxs.Core.Homework;
using Sxs.Core.Maps;
using Sxs.Core.Run;
using Sxs.Core.Vision;
using Xunit;

namespace Sxs.Tests;

/// <summary>자동 채집의 도는 몸통을 지어낸 게임으로 끝까지 돌려 본다 (실제 게임 화면은 쓰지 않는다).</summary>
public sealed class GatherRunnerTests
{
    /// <summary>
    /// 지어낸 게임: 월드 화면(가운데가 카메라 자리 · 재료 둘레에 가는 빛) · 큰 지도(바닥 무늬 + 흰 네모) · 그 밖의 화면.
    /// 미니맵 = 지도 열기 · 지도의 한 점 = 네모 옮기기 · 끌기 = 지도 밀기 · 「&lt;」 = 닫기 · 재료 = 처음 한 번은 거절, 다음부터 걸어가서 캔다.
    /// </summary>
    internal sealed class FakeGame : IEmulator, IShopTextReader
    {
        public const int MapTile = 20, PhaseX = 8, PhaseY = 3, RowStep = 129;
        /// <summary>캐릭터가 있는 나라 · 큰 지도가 지금 보여 주는 나라 (나라 단추로 바꾼다 · 닫으면 캐릭터가 있는 나라로 돌아온다).</summary>
        public Nation Here, Map;
        /// <summary>큰 지도 아래 나라 단추로 갈 수 있는 나라들 (비어 있으면 단추 줄이 없는 옛 게임 · 단추의 차례대로).</summary>
        public readonly List<Nation> Row = [];
        /// <summary>단추 줄의 맨 왼쪽 단추(초심의 섬)의 가운데 x · 나라 단추를 눌러도 지도가 안 바뀐다.</summary>
        public int RowX = 414;
        public bool RowStuck = false;
        /// <summary>이 번째로 찍을 때 자기 손으로 다른 나라로 옮긴 것처럼 된다.</summary>
        public int MoveAtShot = -1;
        public Nation? MoveTo = null;
        /// <summary>「차원문」 창의 제목 (100 × 55) · 단추 글자 (100 × 40) — 지어낸 그림. GateOdd = 표시를 누르면 다른 창이 뜬다 · GateStuck = 「전송」 이 이만큼 안 먹는다 · LoadShots = 불러오는 화면의 장 수.</summary>
        public readonly GateMark GateMark;
        public bool GateOdd = false;
        /// <summary>같은 창인데 단추에 다른 글자가 적혀 있다.</summary>
        public bool GateOther = false;
        public int GateStuck = 0, LoadShots = 4;
        /// <summary>true 인 동안 무슨 화면이든 모르는 화면으로 찍힌다 (다른 창이 덮은 것처럼) · 이 재료들은 하루 한도가 찼다 · 누를 때마다 불린다 (x, y).</summary>
        public bool Hidden;
        public readonly HashSet<string> FullOf = [];
        public Action<int, int>? OnPress;
        private (Nation To, (int X, int Y) At)? _gate;
        private int _load;

        public GatherKingdom Kingdom => Here.Kingdom;
        public readonly Picture Mark;
        /// <summary>둘째 단추(「탐색 N회」)의 그림 — 월드 화면에 늘 같이 그려진다.</summary>
        public readonly Picture Mark2;
        /// <summary>셋째 조각 (얼굴 단추 · 48 × 48 · 지어낸 그림).</summary>
        public readonly Picture Mark3;
        /// <summary>
        /// Lone = 탐색 횟수가 모자라 「탐색 N회」 단추가 없고 「탐색」 단추 하나가 오른쪽 자리로 옮겨 앉은 화면 (12-21 실제 게임: 사과 1개).
        /// HideEmote = 얼굴 단추가 안 보인다 (다른 창이 아래쪽을 다 가렸다).
        /// </summary>
        public bool Lone, HideEmote;
        /// <summary>초대 띠의 수락(✓) 단추 그림 (60 × 60 · 지어낸 그림).</summary>
        public readonly Picture InviteMark;
        /// <summary>
        /// 초대 띠 (「파티 초대 … [X] / [✓]」 — 화면 왼쪽 끝 ~ x 530 · 어두운 머리띠 + 밝은 몸통): InviteAtShot 번째로 찍을 때 떠서 InviteShots 장 동안 떠 있다 (어느 화면이든 그 위에).
        /// 떠 있는 동안 띠 안을 누르면 InvitePresses 에 세고 그 누름은 게임에 닿지 않는다 — 채집은 한 번도 누르면 안 된다.
        /// </summary>
        public int InviteAtShot = -1, InviteShots, InviteY = 1128, InviteSeen, InvitePresses;
        /// <summary>
        /// 이 번째로 찍을 때 화면을 못 준다 (FailShots — 에뮬레이터가 아무것도 안 줌 · OddShots — 크기가 다른 그림). 게임은 그대로 흘러간다.
        /// 12-22 실제 게임: 「<」 를 누른 뒤 한 번 못 찍어서 판이 끝났다.
        /// </summary>
        public HashSet<int> FailShots = [], OddShots = [];
        /// <summary>
        /// InviteTail = 띠가 그려지지 않게 된 뒤에도 이만큼의 장면 동안은 아직 떠 있다 (나가는 중 — 그림으로는 못 알아보지만 누르면 눌린다).
        /// InviteBlink = 떠 있는 동안의 이 번째(0부터) 장면에서는 그려지지 않는다 (-1 = 없음). InviteDx = 띠가 가로로 이만큼 밀려 그려진다.
        /// </summary>
        public int InviteTail, InviteBlink = -1, InviteDx;
        private bool _inviteUp;
        /// <summary>화면 밖의 캐릭터를 가리키는 얼굴 말풍선이 덮는 단추: "left" · "right" · "both"(다른 창이 둘 다 가림) · 빈칸 = 없음.</summary>
        public string Bubble = "";
        public string Screen = "world";
        public (double X, double Y) Camera;
        public (int X, int Y) Hero;
        public (int X, int Y) MapOffset;
        public Dictionary<(int X, int Y), (string Item, int Count)> Nodes => Here.Nodes;
        public readonly List<string> Presses = [];
        /// <summary>큰 지도의 차원문 표시 (게임 좌표). 표시 가운데에서 30점 안을 누르면 네모는 안 옮겨지고 다른 창이 뜬다 (12-20 실제 게임).</summary>
        public List<(int X, int Y)> Portals => Here.Portals;
        /// <summary>
        /// 「공허의 틈」 이 선 칸 (게임 좌표) — 12-21 부터 나라 곳곳에 서 있다. 누르면 「공허의 틈」 창이 뜬다 (채집이 모르는 화면).
        /// 지어낸 생김새: 세로로 긴 마름모 (가로 110 · 세로 280점) — 속은 짙은 남보라 · 가장자리는 밝은 보라 줄. 칸 가운데는 마름모의 위쪽 (가장자리 사이가 68점인 곳).
        /// </summary>
        public readonly List<(int X, int Y)> Rifts = [];
        /// <summary>틈의 번개는 움직인다 — 0 · 1 이면 틈의 속(짙은 남보라)을 한 장 걸러 한 장만 그린다 (그 나머지 장에서는 가장자리의 밝은 줄만 · -1 = 늘 그린다).</summary>
        public int RiftBlink = -1;
        public bool Full, RefuseFirst = true, Off, HideLoot;
        /// <summary>
        /// 큰 지도의 자리를 처음 누르면 네모는 안 옮겨지고 지도 위에 어두운 창이 뜬다 (지어낸 것: 500 × 600점 · 게임의 창 바탕 (37, 37, 38) · 안에 노란 단추).
        /// 창이 떠 있는 동안 창 안을 누른 수를 PanelPresses 에 센다 — 채집은 한 번도 누르면 안 된다.
        /// </summary>
        public bool PanelOnMapTap, PanelOpen;
        public int PanelPresses;
        /// <summary>
        /// 큰 지도의 자리를 누르면 네모는 제대로 옮겨지는데, 그때부터 지도 위 가운데쯤에 어두운 띠(530 × 130점 · 게임의 창 바탕색)가 걸린다 —
        /// 그림으로 못 알아본 초대 띠 같은 것 (12-21 실제 게임: 초대 띠를 「밝던 칸 31개가 가려짐」 으로 겨우 알아챘다).
        /// </summary>
        public bool StripOnMapTap, StripOpen;
        /// <summary>
        /// 큰 지도를 끌고 손을 떼면 지도가 끈 거리의 이만큼을 간다 — 실제 게임처럼 1.56 (12-19 ~ 12-22 기록 760번의 가운데 값).
        /// 1 이면 끈 만큼만 간다.
        /// </summary>
        public double Glide = 1.56;
        /// <summary>
        /// 새알을 실제처럼 그린다: 둥지 그림만 · 둘레의 보랏빛은 고리로 안 잡힌다 (12-22 실제 게임 — 둥지의 보랏빛은 네 갈래 반짝임이라 고리로 보면 보라 2 ~ 4칸).
        /// false 면 새알은 보랏빛 고리만 (그림 없이).
        /// </summary>
        public bool EggArt;
        /// <summary>문어를 그림 없이 보랏빛 고리로만 그린다 (그림이 안 맞는 문어 — 가려지거나 반짝임이 지나갈 때).</summary>
        public bool OctopusLight;
        /// <summary>그림으로 그리는 재료의 아래쪽을 이만큼(0 ~ 1) 안 그린다 — 바위 기둥 · 물결 뒤에 가려진 것 (12-22 실제 게임: 바위에 다리가 가려진 문어).</summary>
        public double HideBelow;
        /// <summary>한도가 찼을 때 뜨는 글.</summary>
        public string FullText = "이미 충분히 채집했어요. 다른 모험가를 위해 남겨 두세요.";
        /// <summary>미니맵 아래에 적히는 곳 이름 (좌표 앞).</summary>
        public string Place { get => Here.Place; set => Here.Place = value; }
        public int Shots;
        private (int X, int Y)? _goal;
        private bool _refused;
        private int _toast, _noticeLeft;
        private string _loot = "", _notice = "";

        /// <summary>
        /// 지어낸 감자 그림 (88 × 88 · 가운데 동그란 얼룩 — 네 점씩 같은 색 · 그 밖은 자홍색으로 비움) 과 그것을 읽은 재료 그림.
        /// 「감자」 를 놓은 칸에는 흰 빛과 함께 이 그림이 그려진다 (벼 · 어린벼는 흰 빛만).
        /// </summary>
        public static readonly Picture PotatoArt = MakeArt();
        /// <summary>문어도 같은 지어낸 그림으로 그린다 — 실제처럼 둘레의 빛 없이 그림만.</summary>
        public static readonly IReadOnlyDictionary<string, NodeSprite> Sprites = new Dictionary<string, NodeSprite>
        {
            ["potato"] = new NodeSprite("potato", PotatoArt), ["octopus"] = new NodeSprite("octopus", PotatoArt), ["bird-egg"] = new NodeSprite("bird-egg", PotatoArt),
            ["chestnut"] = new NodeSprite("chestnut", PotatoArt),
        };

        /// <summary>나라 하나: 지도 · 재료 · 차원문 · 미니맵 아래에 적히는 이름 · 단추로 지도를 열었을 때 가운데에 오는 자리.</summary>
        internal sealed class Nation(GatherKingdom kingdom, string place)
        {
            public readonly GatherKingdom Kingdom = kingdom;
            public readonly Dictionary<(int X, int Y), (string Item, int Count)> Nodes = [];
            public readonly List<(int X, int Y)> Portals = [];
            public string Place = place;
            public (int X, int Y) Opens = (60, 100);
        }

        /// <summary>나라 단추의 글자 칸 (100 × 24 · 지어낸 그림 · 나라마다 다르다 · 0 = 초심의 섬).</summary>
        public static Picture Label(int id)
        {
            var rgb = new byte[100 * 24 * 3];
            new Random(100 + id).NextBytes(rgb);
            return new Picture(100, 24, rgb);
        }

        public static readonly IReadOnlyDictionary<int, Picture> Labels = new[] { 11, 12, 13 }.ToDictionary(id => id, Label);

        /// <summary>캐릭터를 그 나라의 그 자리로.</summary>
        public void Arrive(Nation nation, (int X, int Y) at)
        {
            (Here, Map, Hero, Camera, Screen, _goal) = (nation, nation, at, (at.X + 0.5, at.Y + 0.5), "world", null);
        }

        /// <summary>화면의 점이 그 틈(칸 가운데 = at)에 드나 · 가장자리의 밝은 줄인가.</summary>
        private static bool InRift((int X, int Y) at, int x, int y, out bool edge)
        {
            double v = Math.Abs(x - at.X) / 55.0 + Math.Abs(y - (at.Y + 53)) / 140.0;
            edge = v > 0.93;
            return v <= 1;
        }

        private static Picture MakeArt()
        {
            const int size = 88;
            var random = new Random(7);
            var block = new (byte R, byte G, byte B)[size / 4 * (size / 4)];
            for (int i = 0; i < block.Length; i++) block[i] = ((byte)(120 + random.Next(100)), (byte)(60 + random.Next(80)), (byte)random.Next(70));        // 풀색(104, 166, 104)과 먼 갈색 쪽
            var rgb = new byte[size * size * 3];
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    int o = (y * size + x) * 3;
                    bool inside = (x - 44) * (x - 44) + (y - 44) * (y - 44) <= 30 * 30;
                    (rgb[o], rgb[o + 1], rgb[o + 2]) = inside ? block[y / 4 * (size / 4) + x / 4] : ((byte)255, (byte)0, (byte)255);
                }
            return new Picture(size, size, rgb);
        }

        public FakeGame(GatherKingdom kingdom, (int X, int Y) hero)
        {
            Here = Map = new Nation(kingdom, "숲의 나라 1");
            Hero = hero;
            Camera = (hero.X + 0.5, hero.Y + 0.5);
            var rgb = new byte[60 * 45 * 3];
            new Random(11).NextBytes(rgb);
            Mark = new Picture(60, 45, rgb);
            var rgb2 = new byte[60 * 45 * 3];
            new Random(12).NextBytes(rgb2);
            Mark2 = new Picture(60, 45, rgb2);
            var rgb3 = new byte[48 * 48 * 3];
            new Random(13).NextBytes(rgb3);
            Mark3 = new Picture(48, 48, rgb3);
            var rgb4 = new byte[60 * 60 * 3];
            new Random(14).NextBytes(rgb4);
            InviteMark = new Picture(60, 60, rgb4);
            var rgb5 = new byte[100 * 55 * 3];
            new Random(15).NextBytes(rgb5);
            var rgb6 = new byte[100 * 40 * 3];
            new Random(16).NextBytes(rgb6);
            GateMark = new GateMark(new Picture(100, 55, rgb5), new Picture(100, 40, rgb6));
        }

        public EmulatorKind Kind => EmulatorKind.Ld;
        public string Name => "지어낸 게임";
        public string Problem => "";
        public Task<string?> PrepareAsync(CancellationToken ct = default) => Task.FromResult<string?>(null);
        public Task<bool?> IsRunningAsync(CancellationToken ct = default) => Task.FromResult<bool?>(!Off);
        public Task<string?> ShellAsync(string command, int timeoutMs = 20000, CancellationToken ct = default) => Task.FromResult<string?>("");
        public Task<bool> KeyAsync(int key, CancellationToken ct = default) => Task.FromResult(true);
        public Task<ScreenSetting?> ReadScreenAsync(CancellationToken ct = default) => Task.FromResult<ScreenSetting?>(new ScreenSetting(900, 1600, 240));

        private (double X, double Y) GameAt(double px, double py) =>
            (MapOffset.X + (px - PhaseX) / MapTile + Map.Kingdom.Origin!.Value.X, Map.Kingdom.Height - (MapOffset.Y + (py - PhaseY) / MapTile) + Map.Kingdom.Origin!.Value.Y);

        private (double X, double Y) MapPixel((double X, double Y) game) =>
            (PhaseX + (game.X - Map.Kingdom.Origin!.Value.X - MapOffset.X) * MapTile, PhaseY + (Map.Kingdom.Height + Map.Kingdom.Origin!.Value.Y - game.Y - MapOffset.Y) * MapTile);

        public Task<Shot> CaptureAsync(CancellationToken ct = default)
        {
            Shots++;
            Step();
            if (FailShots.Contains(Shots)) return Task.FromResult(new Shot(null, null, "에뮬레이터가 화면을 주지 않았어요"));
            if (OddShots.Contains(Shots)) return Task.FromResult(new Shot(new Picture(900, 1500, new byte[900 * 1500 * 3]), null, ""));
            var rgb = new byte[900 * 1600 * 3];
            void Put(int x, int y, byte r, byte g, byte b)
            {
                if (x < 0 || y < 0 || x >= 900 || y >= 1600) return;
                int o = (y * 900 + x) * 3;
                (rgb[o], rgb[o + 1], rgb[o + 2]) = (r, g, b);
            }
            if (Hidden)
            {
                for (int i = 0; i < rgb.Length; i += 3) (rgb[i], rgb[i + 1], rgb[i + 2]) = (30, 30, 60);
            }
            else if (Screen == "map")
            {
                for (int y = 0; y < 1600; y++)
                    for (int x = 0; x < 900; x++)
                    {
                        int cx = (int)Math.Floor((x - PhaseX) / (double)MapTile) + MapOffset.X, cy = (int)Math.Floor((y - PhaseY) / (double)MapTile) + MapOffset.Y;
                        char ch = cx >= 0 && cx < Map.Kingdom.Width && cy >= 0 && cy < Map.Kingdom.Height ? Map.Kingdom.Ground[cy * Map.Kingdom.Width + cx] : ' ';
                        if (ch == '.') Put(x, y, 132, 147, 105);
                        else if (ch == 's') Put(x, y, 96, 150, 170);
                        else if (ch == ' ') Put(x, y, 46, 48, 48);
                        else Put(x, y, 69, 109, 59);
                    }
                foreach (var portal in Map.Portals)
                {
                    var at = MapPixel((portal.X + 0.5, portal.Y + 0.5));
                    int r = Row.Count > 0 ? 10 : 15;        // 나라가 여럿인 게임에서는 실제 표시의 크기(17 ~ 24점)로
                    for (int dy = -r; dy <= r; dy++)
                        for (int dx = -r; dx <= r; dx++)
                            if (dx * dx + dy * dy <= r * r) Put((int)at.X + dx, (int)at.Y + dy, 38, 130, 180);
                }
                for (int n = 0; n <= Row.Count && Row.Count > 0; n++)
                {
                    var label = Label(n == 0 ? 0 : Row[n - 1].Kingdom.Id);
                    for (int y = 0; y < 24; y++)
                        for (int x = 0; x < 100; x++)
                            Put(RowX + n * RowStep - 50 + x, 1503 + y, label.Rgb[(y * 100 + x) * 3], label.Rgb[(y * 100 + x) * 3 + 1], label.Rgb[(y * 100 + x) * 3 + 2]);
                }
                // 다른 나라의 지도에는 흰 네모가 없다
                var mid = Map == Here ? MapPixel(Camera) : (-9999, -9999);
                int x0 = (int)mid.X - 66, x1 = (int)mid.X + 66, y0 = (int)mid.Y - 120, y1 = (int)mid.Y + 120;
                for (int x = x0; x <= x1; x++)
                    for (int t = 0; t < 2; t++)
                    {
                        Put(x, y0 + t, 232, 232, 232);
                        Put(x, y1 - t, 232, 232, 232);
                    }
                for (int y = y0; y <= y1; y++)
                    for (int t = 0; t < 2; t++)
                    {
                        Put(x0 + t, y, 232, 232, 232);
                        Put(x1 - t, y, 232, 232, 232);
                    }
                if (StripOpen)
                    for (int y = 520; y < 650; y++)
                        for (int x = 150; x < 680; x++) Put(x, y, 37, 37, 38);
                if (PanelOpen)
                {
                    for (int y = 500; y < 1100; y++)
                        for (int x = 200; x < 700; x++) Put(x, y, 37, 37, 38);
                    for (int y = 1000; y < 1060; y++)
                        for (int x = 350; x < 550; x++) Put(x, y, 240, 190, 60);
                }
            }
            else if (Screen == "world")
            {
                for (int i = 0; i < rgb.Length; i += 3) (rgb[i], rgb[i + 1], rgb[i + 2]) = (104, 166, 104);
                for (int y = 0; y < 45; y++)
                    for (int x = 0; x < 60; x++)
                    {
                        if (Lone)
                        {
                            Put(WorldReader.LoneX + x, WorldReader.LoneY + y, Mark.Rgb[(y * 60 + x) * 3], Mark.Rgb[(y * 60 + x) * 3 + 1], Mark.Rgb[(y * 60 + x) * 3 + 2]);
                            continue;
                        }
                        Put(WorldReader.MarkX + x, WorldReader.MarkY + y, Mark.Rgb[(y * 60 + x) * 3], Mark.Rgb[(y * 60 + x) * 3 + 1], Mark.Rgb[(y * 60 + x) * 3 + 2]);
                        Put(WorldReader.Mark2X + x, WorldReader.Mark2Y + y, Mark2.Rgb[(y * 60 + x) * 3], Mark2.Rgb[(y * 60 + x) * 3 + 1], Mark2.Rgb[(y * 60 + x) * 3 + 2]);
                    }
                for (int y = 0; y < 48 && !HideEmote; y++)
                    for (int x = 0; x < 48; x++)
                        Put(WorldReader.Mark3X + x, WorldReader.Mark3Y + y, Mark3.Rgb[(y * 48 + x) * 3], Mark3.Rgb[(y * 48 + x) * 3 + 1], Mark3.Rgb[(y * 48 + x) * 3 + 2]);
                // 얼굴 말풍선: 지름 66점의 흰 동그라미가 단추의 그림 위에 얹힌다 ("lone" = 하나 남은 탐색 단추 위)
                foreach (var (on, cx, cy) in new[] { (Bubble is "left" or "both", WorldReader.MarkX + 4, WorldReader.MarkY + 42), (Bubble is "right" or "both", WorldReader.Mark2X + 30, WorldReader.Mark2Y + 40),
                    (Bubble is "lone", WorldReader.LoneX + 30, WorldReader.LoneY + 22) })
                    for (int y = -33; on && y <= 33; y++)
                        for (int x = -33; x <= 33; x++)
                            if (x * x + y * y <= 33 * 33) Put(cx + x, cy + y, 250, 250, 240);
                var view = new WorldView(Camera.X, Camera.Y);
                foreach (var rift in Rifts)
                {
                    var at = view.PixelOf(rift.X, rift.Y);
                    for (int y = at.Y - 90; y <= at.Y + 195; y++)
                        for (int x = at.X - 56; x <= at.X + 56; x++)
                            if (InRift(at, x, y, out bool edge))
                            {
                                if (edge) Put(x, y, 225, 146, 240);
                                else if (RiftBlink < 0 || Shots % 2 == RiftBlink) Put(x, y, 60, 40, 130);
                            }
                }
                double spin = Shots * 0.7;
                foreach (var (node, what) in Nodes)
                {
                    var at = view.PixelOf(node.X, node.Y);
                    // 가는 빛 두 줄 (80도씩 · 마주 보고 · 찍을 때마다 돈다) — 실제처럼 두두베리(「…베리」)는 파란 빛 · 새알(전설)은 보랏빛 · 나머지(감자 · 벼)는 흰 빛
                    // 보랏빛의 색은 12-20 에 받은 오아시스의 별 화면의 고리에서 잰 것 (225, 146, 240)
                    // 갑각밤 · 로즈로즈(사막 장미)도 파란 빛 — 갑각밤만 그림이 있다 (12-22 실제 게임: 갑각밤 자리 옆의 장미를 캤다)
                    var (lr, lg, lb) = what.Item is "새알" or "문어" or "오아시스의 별" ? ((byte)225, (byte)146, (byte)240)
                        : what.Item.EndsWith("베리", StringComparison.Ordinal) || what.Item is "갑각밤" or "로즈로즈" ? ((byte)110, (byte)180, (byte)200) : ((byte)190, (byte)220, (byte)190);
                    bool art = what.Item is "감자" or "갑각밤" || (what.Item == "문어" && !OctopusLight) || (what.Item == "새알" && EggArt);
                    for (int arc = 0; arc < 2 && !(art && what.Item is not ("감자" or "갑각밤")); arc++)
                        for (double a = 0; a < 80; a += 0.5)
                            for (int r = 35; r <= 37; r++)
                            {
                                double rad = (a + arc * 180) * Math.PI / 180 + spin;
                                Put(at.X + (int)Math.Round(r * Math.Cos(rad)), at.Y + (int)Math.Round(r * Math.Sin(rad)), lr, lg, lb);
                            }
                    if (!art) continue;
                    for (int y = 0; y < PotatoArt.Height - (int)Math.Round(PotatoArt.Height * HideBelow); y++)
                        for (int x = 0; x < PotatoArt.Width; x++)
                        {
                            int o = (y * PotatoArt.Width + x) * 3;
                            if (PotatoArt.Rgb[o] == 255 && PotatoArt.Rgb[o + 1] == 0 && PotatoArt.Rgb[o + 2] == 255) continue;
                            Put(at.X - PotatoArt.Width / 2 + x, at.Y - PotatoArt.Height / 2 + y, PotatoArt.Rgb[o], PotatoArt.Rgb[o + 1], PotatoArt.Rgb[o + 2]);
                        }
                }
            }
            else if (Screen == "gate")
            {
                for (int i = 0; i < rgb.Length; i += 3) (rgb[i], rgb[i + 1], rgb[i + 2]) = (53, 40, 30);
                for (int y = 364; y < 1236; y++)
                    for (int x = 43; x < 857; x++) Put(x, y, 226, 226, 225);
                for (int y = 0; y < 55; y++)
                    for (int x = 0; x < 100; x++)
                        Put(GateWindow.MarkX + x, GateWindow.MarkY + y, GateMark.Title.Rgb[(y * 100 + x) * 3], GateMark.Title.Rgb[(y * 100 + x) * 3 + 1], GateMark.Title.Rgb[(y * 100 + x) * 3 + 2]);
                for (int y = 1109; y <= 1175; y++)
                    for (int x = 238; x <= 662; x++) Put(x, y, 204, 207, 102);
                for (int y = 0; y < 40; y++)
                    for (int x = 0; x < 100; x++)
                    {
                        int o = (y * 100 + (GateOther ? 99 - x : x)) * 3;        // 다른 글자 = 좌우를 뒤집은 그림
                        Put(GateWindow.SendX + x, GateWindow.SendY + y, GateMark.Send.Rgb[o], GateMark.Send.Rgb[o + 1], GateMark.Send.Rgb[o + 2]);
                    }
            }
            else
            {
                for (int i = 0; i < rgb.Length; i += 3) (rgb[i], rgb[i + 1], rgb[i + 2]) = (30, 30, 60);
            }
            long inviteEnd = (long)InviteAtShot + InviteShots;
            _inviteUp = InviteAtShot >= 0 && Shots >= InviteAtShot && Shots < inviteEnd + InviteTail;
            if (_inviteUp && Shots < inviteEnd && Shots - InviteAtShot != InviteBlink)
            {
                InviteSeen++;
                for (int y = InviteY - 59; y < InviteY + 72; y++)
                    for (int x = 0; x < 531; x++)
                    {
                        if (y < InviteY - 20) Put(x, y, 34, 34, 34);
                        else Put(x, y, 226, 226, 225);
                    }
                for (int y = 0; y < 60; y++)
                    for (int x = 0; x < 60; x++)
                        Put(InviteBanner.MarkX + InviteDx + x, InviteY + y, InviteMark.Rgb[(y * 60 + x) * 3], InviteMark.Rgb[(y * 60 + x) * 3 + 1], InviteMark.Rgb[(y * 60 + x) * 3 + 2]);
            }
            return Task.FromResult(new Shot(new Picture(900, 1600, rgb), null, ""));
        }

        /// <summary>찍을 때마다 한 걸음: 캐릭터가 목표로 세 칸씩, 닿으면 캔다.</summary>
        private void Step()
        {
            if (Shots == MoveAtShot && MoveTo is { } moved) Arrive(moved, moved.Opens);
            if (Screen == "loading" && --_load <= 0 && _gate is { } gate) Arrive(gate.To, (gate.At.X, gate.At.Y - 1));
            if (_toast > 0 && --_toast == 0) _loot = "";
            if (_noticeLeft > 0 && --_noticeLeft == 0) _notice = "";
            if (_goal is not { } goal) return;
            // 멀면 가까운 차원문으로 순간이동부터 (게임이 그렇게 한다)
            if (Math.Abs(Hero.X - goal.X) + Math.Abs(Hero.Y - goal.Y) > 40) Hero = (goal.X - 9, goal.Y + 6);
            for (int n = 0; n < 3 && Hero != goal; n++)
                Hero = Hero.X != goal.X ? (Hero.X + Math.Sign(goal.X - Hero.X), Hero.Y) : (Hero.X, Hero.Y + Math.Sign(goal.Y - Hero.Y));
            if (Hero != goal) return;
            _goal = null;
            if (Full || FullOf.Contains(Nodes[goal].Item))
            {
                (_notice, _noticeLeft) = (FullText, 3);
                return;
            }
            var (item, count) = Nodes[goal];
            Nodes.Remove(goal);
            if (!HideLoot) (_loot, _toast) = ($"{item}x{count}", 3);
        }

        public Task<bool> PressAsync(int x, int y, int x2, int y2, int durationMs, CancellationToken ct = default)
        {
            bool drag = Math.Abs(x2 - x) + Math.Abs(y2 - y) > 30;
            Presses.Add($"{Screen}:{(drag ? "drag" : "tap")}:{x},{y}");
            OnPress?.Invoke(x, y);
            if (_inviteUp)
            {
                // 띠가 떠 있는 동안: 띠 안을 누르면 초대에 답한 것이다 (게임에는 안 닿는다). 띠 밖이라도 띠가 뜬 채 누른 것은 센다 — 채집은 띠가 보이면 아무것도 안 눌러야 한다
                InvitePresses++;
                if (x < 531 && y >= InviteY - 59 && y < InviteY + 72) return Task.FromResult(true);
            }
            if (Screen == "world")
            {
                if (Math.Abs(x - 770) < 110 && Math.Abs(y - 222) < 110)
                {
                    Screen = "map";
                    Map = Here;
                    var cell = Kingdom.Cell(((int)Math.Floor(Camera.X), (int)Math.Floor(Camera.Y)))!.Value;
                    MapOffset = (cell.X - 22, cell.Y - 39);       // 연 직후에는 네모가 화면 한가운데쯤
                    return Task.FromResult(true);
                }
                var view = new WorldView(Camera.X, Camera.Y);
                if (Rifts.Any(rift => InRift(view.PixelOf(rift.X, rift.Y), x, y, out _)))
                {
                    Screen = "rift";
                    return Task.FromResult(true);
                }
                foreach (var node in Nodes.Keys)
                {
                    var at = view.PixelOf(node.X, node.Y);
                    if (Math.Abs(at.X - x) > 50 || Math.Abs(at.Y - y) > 50) continue;
                    if (RefuseFirst && !_refused)
                    {
                        _refused = true;
                        (_notice, _noticeLeft) = ("현재 상태에서 할 수 없어요.", 2);
                    }
                    else _goal = node;
                    break;
                }
            }
            else if (Screen == "map")
            {
                if (PanelOpen)
                {
                    if (x >= 200 && x < 700 && y >= 500 && y < 1100) PanelPresses++;
                }
                else if (drag) MapOffset = (MapOffset.X - (int)Math.Round((x2 - x) * Glide / MapTile), MapOffset.Y - (int)Math.Round((y2 - y) * Glide / MapTile));
                else if (PanelOnMapTap && !(Math.Abs(x - 93) < 40 && Math.Abs(y - 1524) < 40)) PanelOpen = true;
                else if (Math.Abs(x - 93) < 40 && Math.Abs(y - 1524) < 40)
                {
                    Screen = "world";
                    _refused = false;
                }
                else if (Row.Count > 0 && Math.Abs(y - 1515) <= 35 && Enumerable.Range(1, Row.Count).FirstOrDefault(n => Math.Abs(RowX + n * RowStep - x) <= 45) is > 0 and var on)
                {
                    if (RowStuck) return Task.FromResult(true);
                    Map = Row[on - 1];
                    var cell = Map.Kingdom.Cell(Map.Opens)!.Value;
                    MapOffset = (cell.X - 22, cell.Y - 39);
                }
                else if (Map.Portals.FindIndex(portal => MapPixel((portal.X + 0.5, portal.Y + 0.5)) is var at && Math.Abs(at.X - x) <= 30 && Math.Abs(at.Y - y) <= 30) is >= 0 and var door)
                {
                    _gate = (Map, Map.Portals[door]);
                    Screen = Row.Count > 0 && !GateOdd ? "gate" : "portal";
                }
                else if (Map == Here)
                {
                    Camera = GameAt(x, y);
                    if (StripOnMapTap) StripOpen = true;
                }
            }
            else if (Screen == "gate" && x >= 238 && x <= 662 && y >= 1109 && y <= 1175 && GateStuck-- <= 0)
            {
                Screen = "loading";
                _load = LoadShots;
            }
            return Task.FromResult(true);
        }

        public IReadOnlyList<string> Read(Picture frame, ShopField field)
        {
            if (field == WorldReader.PositionField) return [$"{Place} ({Hero.X}, {Hero.Y})", $"{Place} ({Hero.X},{Hero.Y})", ""];
            if (field == WorldReader.LootField) return [_loot, _loot, ""];
            return [_notice, "", ""];
        }
    }

    /// <summary>지어낸 나라 (240 × 200 · 풀밭 사이에 나무 · 언덕 · 빈 곳). 자리 둘레는 풀밭으로 비워 둔다.</summary>
    internal static GatherKingdom Kingdom(params (int X, int Y)[] clear) => Kingdom('.', clear);

    /// <summary>자리 둘레를 그 땅으로 채운 나라 ('s' = 얕은 물 — 안개의 나라의 문어 · 꽃잎어 자리).</summary>
    internal static GatherKingdom Kingdom(char around, params (int X, int Y)[] clear) => Kingdom(11, "Verdantglade", 5, around, clear);

    /// <summary>나라마다 땅이 다른 지어낸 나라 (seed = 땅의 무늬).</summary>
    internal static GatherKingdom Kingdom(int id, string name, int seed, char around, params (int X, int Y)[] clear)
    {
        const int w = 240, h = 200;
        var random = new Random(seed);
        var ground = new char[w * h];
        for (int i = 0; i < ground.Length; i++) ground[i] = random.Next(100) switch { < 45 => '.', < 70 => 't', < 85 => 'h', _ => ' ' };
        var kingdom = new GatherKingdom(id, name, w, h, ground, new short[w * h], [], []) { Origin = (2, 20) };
        foreach (var at in clear)
            for (int dy = -3; dy <= 3; dy++)
                for (int dx = -3; dx <= 3; dx++)
                {
                    var cell = kingdom.Cell((at.X + dx, at.Y + dy))!.Value;
                    ground[cell.Y * w + cell.X] = around;
                }
        return kingdom;
    }

    private static (GatherRunner Runner, List<string> Log, VirtualClock Clock) Runner(FakeGame game, bool press = true, IEmulator? emulator = null, Func<bool>? stop = null)
    {
        var log = new List<string>();
        var clock = new VirtualClock(new DateTime(2026, 12, 19, 9, 0, 0));
        var runner = new GatherRunner(new GatherParts
        {
            Emulator = emulator ?? game,
            Clock = clock,
            Random = new SystemRandom(1),
            Say = log.Add,
            Reader = game,
            Kingdom = game.Kingdom,
            WorldMark = game.Mark,
            WorldMark2 = game.Mark2,
            WorldMark3 = game.Mark3,
            InviteMark = game.InviteMark,
            Press = press,
            StopRequested = stop ?? (() => false),
            Sprites = FakeGame.Sprites,
        });
        return (runner, log, clock);
    }

    private static readonly IReadOnlyDictionary<GatherKind, int> Room = new Dictionary<GatherKind, int> { [GatherKind.Rare] = 20, [GatherKind.Epic] = 10 };

    [Fact]
    public async Task 가까운_자리의_재료를_찾아_캔다()
    {
        var game = new FakeGame(Kingdom((60, 100)), hero: (57, 104));
        game.Nodes[(60, 101)] = ("감자", 4);          // 표시된 자리에서 한 칸 위
        var (runner, log, _) = Runner(game);
        var result = await runner.RunAsync([new GatherTarget(GatherKind.Rare, "Potato", 60, 100)], Room);
        Assert.True(result.End == GatherEnd.Done, string.Join("\n", log));
        var got = Assert.Single(result.Got);
        Assert.Equal(("감자", 4), (got.Item, got.Count));
        Assert.Equal((60, 101), game.Hero);
        Assert.Empty(game.Nodes);
        // 누른 차례: 미니맵 → 지도의 자리 → 「<」 → 재료(거절) → 재료
        Assert.Equal(["world:tap", "map:tap", "map:tap", "world:tap", "world:tap"], game.Presses.Select(p => p[..p.LastIndexOf(':')]));
    }

    [Theory]
    [InlineData(1, 1)]       // 표시가 자리의 오른쪽 위 한 칸 (12-20 실제 게임: 바위의 나라 가시열매 (187, 82) 옆의 차원문)
    [InlineData(0, 0)]       // 표시가 자리 바로 위
    [InlineData(-1, 0)]
    public async Task 자리_옆에_차원문_표시가_있으면_표시를_피해_옆_칸을_누른다(int dx, int dy)
    {
        var game = new FakeGame(Kingdom((60, 100)), hero: (57, 104)) { RefuseFirst = false };
        game.Portals.Add((60 + dx, 100 + dy));
        game.Nodes[(60, 101)] = ("감자", 4);
        var (runner, log, _) = Runner(game);
        var result = await runner.RunAsync([new GatherTarget(GatherKind.Rare, "Potato", 60, 100)], Room);
        Assert.True(result.End == GatherEnd.Done, string.Join("\n", log.Concat(game.Presses)));
        Assert.Contains(log, l => l.Contains("차원문 표시를 피해", StringComparison.Ordinal));
        Assert.Equal("world", game.Screen);           // 차원문 창이 한 번도 안 떴다
        var got = Assert.Single(result.Got);
        Assert.Equal(("감자", 4), (got.Item, got.Count));
    }

    [Fact]
    public async Task 차원문_표시가_멀면_자리를_그대로_누른다()
    {
        var game = new FakeGame(Kingdom((60, 100)), hero: (57, 104)) { RefuseFirst = false };
        game.Portals.Add((66, 100));
        game.Nodes[(60, 101)] = ("감자", 4);
        var (runner, log, _) = Runner(game);
        var result = await runner.RunAsync([new GatherTarget(GatherKind.Rare, "Potato", 60, 100)], Room);
        Assert.True(result.End == GatherEnd.Done, string.Join("\n", log.Concat(game.Presses)));
        Assert.DoesNotContain(log, l => l.Contains("차원문 표시를 피해", StringComparison.Ordinal));
        Assert.Single(result.Got);
    }

    [Fact]
    public async Task 먼_자리는_지도를_끌어서_찾아간다()
    {
        var game = new FakeGame(Kingdom((180, 60)), hero: (20, 180)) { RefuseFirst = false };
        game.Nodes[(181, 59)] = ("두두베리", 2);
        var (runner, log, _) = Runner(game);
        var result = await runner.RunAsync([new GatherTarget(GatherKind.Epic, "Rounberry", 180, 60)], Room);
        Assert.True(result.End == GatherEnd.Done, string.Join("\n", log));
        Assert.True(result.Got.Count == 1, string.Join("\n", log.Concat(game.Presses)));
        Assert.Equal("두두베리", result.Got[0].Item);
        Assert.Contains(game.Presses, p => p.StartsWith("map:drag", StringComparison.Ordinal));
        Assert.Equal((181, 59), game.Hero);
    }

    [Fact]
    public async Task 재료가_없는_자리는_넘어가고_다음_자리를_캔다()
    {
        var game = new FakeGame(Kingdom((60, 100), (70, 104)), hero: (60, 100)) { RefuseFirst = false };
        game.Nodes[(70, 102)] = ("감자", 4);
        var (runner, log, _) = Runner(game);
        var result = await runner.RunAsync([new GatherTarget(GatherKind.Rare, "Potato", 60, 100), new GatherTarget(GatherKind.Rare, "Potato", 70, 104)], Room);
        Assert.True(result.End == GatherEnd.Done, string.Join("\n", log));
        Assert.Equal((2, 1), (result.Visited, result.Empty));
        Assert.Single(result.Got);
    }

    [Fact]
    public async Task 한도가_찼다는_알림이_뜨면_그_등급은_그만하고_다른_등급은_간다()
    {
        var game = new FakeGame(Kingdom((60, 100), (70, 104), (80, 100)), hero: (60, 100)) { RefuseFirst = false, Full = true };
        game.Nodes[(60, 101)] = ("감자", 4);
        game.Nodes[(70, 104)] = ("감자", 4);
        game.Nodes[(80, 100)] = ("두두베리", 2);
        var (runner, log, _) = Runner(game);
        var spots = new[] { new GatherTarget(GatherKind.Rare, "Potato", 60, 100), new GatherTarget(GatherKind.Rare, "Potato", 70, 104), new GatherTarget(GatherKind.Epic, "Rounberry", 80, 100) };
        var result = await runner.RunAsync(spots, Room);
        Assert.True(result.End == GatherEnd.Done, string.Join("\n", log));
        Assert.Empty(result.Got);
        Assert.Equal(2, result.Visited);                      // 감자 둘째 자리는 안 감
        Assert.Contains(log, l => l.Contains("한도", StringComparison.Ordinal));
    }

    [Fact]
    public async Task 처음_보는_글이어도_재료에_닿았을_때_뜬_문장이면_못_캔다는_말로_본다()
    {
        var game = new FakeGame(Kingdom((60, 100), (70, 104)), hero: (60, 104)) { RefuseFirst = false, Full = true, FullText = "오늘은 여기까지만 캘 수 있습니다." };
        game.Nodes[(60, 101)] = ("감자", 4);
        game.Nodes[(70, 104)] = ("감자", 4);
        var (runner, log, _) = Runner(game);
        var result = await runner.RunAsync([new GatherTarget(GatherKind.Rare, "Potato", 60, 100), new GatherTarget(GatherKind.Rare, "Potato", 70, 104)], Room);
        Assert.True(result is { End: GatherEnd.Done, Visited: 1, Got.Count: 0, Unread: 0 }, string.Join("\n", log));
        Assert.Contains(log, l => l.Contains("못 캔다는 알림이 떴어요 (오늘은여기까지만캘수있습니다.)", StringComparison.Ordinal));
    }

    [Fact]
    public async Task 띠를_놓치면_캔_것으로_치고_세_번_이어지면_그_등급을_그만한다()
    {
        var spots = new[] { (60, 100), (70, 104), (80, 100), (90, 104), (100, 100) };
        var game = new FakeGame(Kingdom(spots), hero: (60, 104)) { RefuseFirst = false, HideLoot = true };
        foreach (var at in spots) game.Nodes[at] = ("감자", 4);
        var (runner, log, _) = Runner(game);
        var result = await runner.RunAsync([.. spots.Select(at => new GatherTarget(GatherKind.Rare, "Potato", at.Item1, at.Item2))], Room);
        Assert.True(result is { End: GatherEnd.Done, Visited: 3, Unread: 3, Got.Count: 0 }, string.Join("\n", log));
        Assert.Equal(2, game.Nodes.Count);                       // 넷째 · 다섯째 자리는 안 감
        Assert.Contains(log, l => l.Contains("3번 이어서 못 읽었어요", StringComparison.Ordinal));
        Assert.Equal(3, log.Count(l => l.Contains("재료에 닿았어요", StringComparison.Ordinal)));
    }

    [Fact]
    public async Task 띠를_한_번_놓쳐도_다음에_읽히면_이어_간다()
    {
        var spots = new[] { (60, 100), (70, 104), (80, 100) };
        var game = new FakeGame(Kingdom(spots), hero: (60, 104)) { RefuseFirst = false, HideLoot = true };
        foreach (var at in spots) game.Nodes[at] = ("감자", 4);
        var log = new List<string>();
        var kept = new List<string>();
        var clock = new VirtualClock(new DateTime(2026, 12, 19, 9, 0, 0));
        var runner = new GatherRunner(new GatherParts
        {
            Emulator = game, Clock = clock, Random = new SystemRandom(1), Reader = game, Kingdom = game.Kingdom, WorldMark = game.Mark, Press = true, Sprites = FakeGame.Sprites,
            Keep = (tag, _) => kept.Add(tag),
            Say = line =>
            {
                log.Add(line);
                if (line.Contains("캔 것을 못 읽었어요", StringComparison.Ordinal)) game.HideLoot = false;      // 첫 자리만 띠가 안 뜬다
            },
        });
        var result = await runner.RunAsync([.. spots.Select(at => new GatherTarget(GatherKind.Rare, "Potato", at.Item1, at.Item2))], Room);
        Assert.True(result is { End: GatherEnd.Done, Visited: 3, Unread: 1, Got.Count: 2 }, string.Join("\n", log));
        Assert.Empty(game.Nodes);
        // 못 읽은 까닭을 가를 실마리를 남긴다: 몇 번 살폈나 · 살핀 사이가 가장 길 때 (기록) · 닿기 전의 마지막 장면들
        Assert.Matches(@"캔 것을 못 읽었어요 \(누른 뒤 \d+번 살폈고 살핀 사이는 길 때 \d+\.\d초\) — 캔 것으로 치고", log.Single(l => l.Contains("캔 것을 못 읽었어요", StringComparison.Ordinal)));
        Assert.InRange(kept.Count(tag => tag == "before"), 1, GatherRunner.BeforeShots);
        Assert.Single(kept, tag => tag == "unread");
    }

    [Fact]
    public async Task 남은_수만큼만_캔다()
    {
        var game = new FakeGame(Kingdom((60, 100), (70, 104)), hero: (60, 100)) { RefuseFirst = false };
        game.Nodes[(60, 100)] = ("감자", 4);
        game.Nodes[(70, 104)] = ("감자", 4);
        var (runner, _, _) = Runner(game);
        var result = await runner.RunAsync([new GatherTarget(GatherKind.Rare, "Potato", 60, 100), new GatherTarget(GatherKind.Rare, "Potato", 70, 104)],
            new Dictionary<GatherKind, int> { [GatherKind.Rare] = 1 });
        Assert.Single(result.Got);
        Assert.Equal(1, result.Visited);
        Assert.Single(game.Nodes);
    }

    [Fact]
    public async Task 보기만_하는_판은_아무것도_안_누르고_다음에_누를_것만_적는다()
    {
        var game = new FakeGame(Kingdom((60, 100)), hero: (57, 104));
        game.Nodes[(60, 101)] = ("감자", 4);
        var held = new List<string>();
        var (runner, log, _) = Runner(game, press: false, emulator: new DryEmulator(game, held.Add));
        var result = await runner.RunAsync([new GatherTarget(GatherKind.Rare, "Potato", 60, 100)], Room);
        Assert.Equal(GatherEnd.LookOnly, result.End);
        Assert.Contains("미니맵", result.Why, StringComparison.Ordinal);
        Assert.Empty(game.Presses);
        Assert.Single(held);
        Assert.Contains(log, l => l.Contains("미니맵", StringComparison.Ordinal));
    }

    [Fact]
    public async Task 보기만_하는_판을_큰_지도에서_시작하면_지도의_어디를_누를지_적는다()
    {
        var game = new FakeGame(Kingdom((60, 100)), hero: (57, 104)) { Screen = "map" };
        game.MapOffset = (game.Kingdom.Cell((57, 104))!.Value.X - 22, game.Kingdom.Cell((57, 104))!.Value.Y - 39);
        var (runner, _, _) = Runner(game, press: false, emulator: new DryEmulator(game, _ => { }));
        var result = await runner.RunAsync([new GatherTarget(GatherKind.Rare, "Potato", 60, 100)], Room);
        Assert.Equal(GatherEnd.LookOnly, result.End);
        Assert.Contains("큰 지도의", result.Why, StringComparison.Ordinal);
        Assert.Empty(game.Presses);
    }

    [Fact]
    public async Task 모르는_화면에서는_아무것도_안_누르고_멈춘다()
    {
        var game = new FakeGame(Kingdom((60, 100)), hero: (57, 104)) { Screen = "shop" };
        var (runner, _, _) = Runner(game);
        var result = await runner.RunAsync([new GatherTarget(GatherKind.Rare, "Potato", 60, 100)], Room);
        Assert.Equal(GatherEnd.Lost, result.End);
        Assert.Empty(game.Presses);
    }

    [Fact]
    public async Task 멈춰_달라고_하면_다음_자리로_안_간다()
    {
        var game = new FakeGame(Kingdom((60, 100), (70, 104)), hero: (60, 100)) { RefuseFirst = false };
        game.Nodes[(60, 100)] = ("감자", 4);
        game.Nodes[(70, 104)] = ("감자", 4);
        // 첫 자리를 캐고 나면 멈춤 요청
        var (runner, _, _) = Runner(game, stop: () => game.Nodes.Count < 2);
        var result = await runner.RunAsync([new GatherTarget(GatherKind.Rare, "Potato", 60, 100), new GatherTarget(GatherKind.Rare, "Potato", 70, 104)], Room);
        Assert.Equal(GatherEnd.Stopped, result.End);
        Assert.Single(result.Got);
        Assert.Single(game.Nodes);
    }

    [Fact]
    public void 자리는_가까운_것끼리_이어_돈다()
    {
        var layer = new GatherLayer(GatherKind.Rare, "Potato", null, 240, 420, 20, [], [], []);
        var k = new GatherKingdom(11, "Verdantglade", 100, 100, new char[100 * 100], new short[100 * 100], [],
            [layer with { Spots = [new GatherSpot(80, 10, -1), new GatherSpot(12, 12, -1), new GatherSpot(50, 50, -1)] },
             layer with { Kind = GatherKind.Epic, Name = "Rounberry", Spots = [new GatherSpot(14, 12, -1)] },
             layer with { Kind = GatherKind.Gem, Name = "Mine", Spots = [new GatherSpot(13, 12, -1)] }]) { Origin = (0, 0) };
        var plan = GatherRunner.Plan(k, new HashSet<GatherKind> { GatherKind.Rare, GatherKind.Epic }, start: (10, 88));
        Assert.Equal(["Potato (12, 87)", "Rounberry (14, 87)", "Potato (80, 89)", "Potato (50, 49)"], plan.Select(p => $"{p.Item} ({p.X}, {p.Y})"));
    }

    [Fact]
    public void 재료의_빛은_찾고_빈_칸과_밝은_덩어리는_아니다()
    {
        var rgb = new byte[400 * 400 * 3];
        for (int i = 0; i < rgb.Length; i += 3) (rgb[i], rgb[i + 1], rgb[i + 2]) = (104, 166, 104);
        void Put(int x, int y, byte r, byte g, byte b) => (rgb[(y * 400 + x) * 3], rgb[(y * 400 + x) * 3 + 1], rgb[(y * 400 + x) * 3 + 2]) = (r, g, b);
        // (120, 120): 흰 빛 두 줄 · (280, 120): 파란 빛 두 줄 · (120, 280): 속이 찬 밝은 동그라미 (바위 · 나무처럼 가장자리만 밝은 것이 아님) · (280, 280): 빈 풀밭
        for (int arc = 0; arc < 2; arc++)
            for (double a = 10; a < 85; a += 0.5)
                for (int r = 35; r <= 37; r++)
                {
                    double rad = (a + arc * 180) * Math.PI / 180;
                    Put(125 + (int)Math.Round(r * Math.Cos(rad)), 117 + (int)Math.Round(r * Math.Sin(rad)), 180, 215, 180);
                    Put(280 + (int)Math.Round(r * Math.Cos(rad)), 120 + (int)Math.Round(r * Math.Sin(rad)), 110, 180, 200);
                }
        for (int y = -36; y <= 36; y++)
            for (int x = -36; x <= 36; x++)
                if (x * x + y * y <= 36 * 36) Put(120 + x, 280 + y, 200, 230, 200);
        var frame = new Picture(400, 400, rgb);

        var white = NodeFinder.Probe(frame, 120, 120);
        Assert.True(white.IsNode, white.ToString());
        Assert.True(Math.Abs(white.X - 125) <= 2 && Math.Abs(white.Y - 117) <= 2, white.ToString());       // 칸 가운데에서 벗어난 자리까지 찾는다
        Assert.True(white.White > white.Blue);
        var blue = NodeFinder.Probe(frame, 280, 120);
        Assert.True(blue.IsNode, blue.ToString());
        Assert.True(blue.Blue > blue.White);
        Assert.True(blue.Across >= NodeFinder.MinAcross, blue.ToString());
        Assert.False(NodeFinder.Probe(frame, 120, 280).IsNode);
        Assert.False(NodeFinder.Probe(frame, 280, 280).IsNode);
        Assert.False(NodeFinder.Probe(frame, 20, 20).IsNode);      // 가장자리

        // 한쪽에만 걸린 파란 빛은 재료가 아니다 — 안개의 나라의 해초 잎 가장자리가 그렇게 보인다 (12-20 · 70도쯤 이어진 한 줄)
        var kelp = new byte[400 * 400 * 3];
        for (int i = 0; i < kelp.Length; i += 3) (kelp[i], kelp[i + 1], kelp[i + 2]) = (70, 120, 130);
        void Leaf(int cx, int arcs)
        {
            for (int arc = 0; arc < arcs; arc++)
                for (double a = 145; a < 215; a += 0.5)
                    for (int r = 33; r <= 35; r++)
                    {
                        double rad = (a + arc * 180) * Math.PI / 180;
                        int o = ((200 + (int)Math.Round(r * Math.Sin(rad))) * 400 + cx + (int)Math.Round(r * Math.Cos(rad))) * 3;
                        (kelp[o], kelp[o + 1], kelp[o + 2]) = (70, 150, 200);      // 빨강은 그대로 · 파랑만 오른다 (흰 빛이 아니다)
                    }
        }
        Leaf(120, 1);
        Leaf(280, 2);
        var oneSide = NodeFinder.Probe(new Picture(400, 400, kelp), 120, 200);
        Assert.True(oneSide is { Blue: >= NodeFinder.MinBlue, Longest: >= NodeFinder.MinBlueLongest, Across: < NodeFinder.MinAcross } && !oneSide.IsNode, oneSide.ToString());
        var bothSides = NodeFinder.Probe(new Picture(400, 400, kelp), 280, 200);
        Assert.True(bothSides.Light == NodeLight.Blue && bothSides.Across >= NodeFinder.MinAcross, bothSides.ToString());

        // 방금 누른 자리에 뜨는 동그라미 (한 바퀴를 다 도는 빛)는 재료가 아니다
        for (double a = 0; a < 360; a += 0.5)
            for (int r = 39; r <= 41; r++)
                Put(280 + (int)Math.Round(r * Math.Cos(a * Math.PI / 180)), 280 + (int)Math.Round(r * Math.Sin(a * Math.PI / 180)), 240, 240, 150);
        var tapRing = NodeFinder.Probe(new Picture(400, 400, rgb), 280, 280);
        Assert.True(tapRing.Hits > NodeFinder.MaxHits && !tapRing.IsNode, tapRing.ToString());
    }
}
