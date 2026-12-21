using System.Globalization;
using System.Security.Cryptography;
using Sxs.Licensing;

namespace Sxs.KeyServer;

/// <summary>
/// 서버 안 명령줄 (서버에 ssh 로 들어가서만 — 인터넷에 여는 관리 API 는 없다).
/// <code>
/// sxs-keys keygen /etc/sxs-keys/signing.pem      서명 키 만들기 (있으면 안 덮음) · 앱에 넣을 공개키를 찍는다
/// sxs-keys pubkey                                 지금 서명 키의 공개키
/// sxs-keys keys new --who 이름 [--days 30 | --forever] [--pcs 2] [--note 메모]
/// sxs-keys keys list
/// sxs-keys keys revoke|restore &lt;번호|끝5자&gt;
/// sxs-keys keys extend &lt;번호|끝5자&gt; &lt;일수|forever&gt;
/// </code>
/// </summary>
public static class Cli
{
    public static bool Handles(string first) => first is "keygen" or "pubkey" or "keys";

    public static async Task<int> RunAsync(string[] args, TextWriter? output = null, Action<WebApplicationBuilder>? configure = null)
    {
        var o = output ?? Console.Out;
        try
        {
            if (args[0] == "keygen") return Keygen(args, o);

            var builder = WebApplication.CreateBuilder([]);
            configure?.Invoke(builder);          // 설정 · 미리 넣은 저장소 (AddServices 는 있는 것을 안 덮는다)
            KeyServerSetup.AddServices(builder);
            await using var app = builder.Build();
            if (args[0] == "pubkey")
            {
                var signer = app.Services.GetRequiredService<LeaseSigner>();
                o.WriteLine($"{signer.Kid} {signer.PublicKey}");
                return 0;
            }
            var store = app.Services.GetRequiredService<IKeyStore>();
            await store.EnsureSchemaAsync(CancellationToken.None);
            var desk = app.Services.GetRequiredService<KeyDesk>();
            return await KeysAsync(desk, args[1..], o);
        }
        catch (Exception e) when (e is ArgumentException or InvalidOperationException or IOException or IndexOutOfRangeException or FormatException)
        {
            o.WriteLine("안 됐어요: " + e.Message);
            return 2;
        }
    }

    private static int Keygen(string[] args, TextWriter o)
    {
        if (args.Length < 2) { o.WriteLine("쓰는 법: keygen <PEM 파일>"); return 2; }
        string path = args[1];
        if (File.Exists(path)) { o.WriteLine($"이미 있어요 (덮지 않아요): {path}"); return 2; }
        using var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        string pem = key.ExportPkcs8PrivateKeyPem();
        var options = new FileStreamOptions { Mode = FileMode.CreateNew, Access = FileAccess.Write };
        if (!OperatingSystem.IsWindows()) options.UnixCreateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite;
        using (var file = new StreamWriter(path, options)) file.Write(pem);
        o.WriteLine(Convert.ToBase64String(key.ExportSubjectPublicKeyInfo()));
        return 0;
    }

    private static async Task<int> KeysAsync(KeyDesk desk, string[] args, TextWriter o)
    {
        var ct = CancellationToken.None;
        switch (args.FirstOrDefault())
        {
            case "new":
            {
                string who = Option(args, "--who") ?? throw new ArgumentException("--who 이름 이 필요해요");
                int? days = args.Contains("--forever") ? null : int.Parse(Option(args, "--days") ?? "30", CultureInfo.InvariantCulture);
                int pcs = int.Parse(Option(args, "--pcs") ?? "2", CultureInfo.InvariantCulture);
                var (key, body) = await desk.CreateAsync(who, Option(args, "--note"), days, pcs, ct);
                o.WriteLine(KeyCode.Format(body));
                o.WriteLine($"#{key.Id} {key.Who} · {Show.Until(key.Until)} · PC {key.MaxDevices}대");
                return 0;
            }
            case "list":
                foreach (var v in await desk.ListAsync(ct))
                    o.WriteLine($"#{v.Key.Id}\t…{v.Key.Tail}\t{v.Key.Who}\t{Show.Status(v.Status)}\t{Show.Until(v.Key.Until)}\tPC {v.ActiveDevices}/{v.Key.MaxDevices}\t{(v.LastSeen is { } s ? Show.When(s) : "-")}\t{v.LastVersion}");
                return 0;
            case "revoke":
            case "restore":
            case "extend":
            {
                var key = await desk.FindAsync(args[1], ct) ?? throw new ArgumentException($"그런 키가 없어요 (또는 끝 5자가 겹쳐요): {args[1]}");
                bool ok = args[0] switch
                {
                    "revoke" => await desk.RevokeAsync(key.Id, ct),
                    "restore" => await desk.RestoreAsync(key.Id, ct),
                    _ => await desk.ExtendAsync(key.Id, args[2] == "forever" ? null : int.Parse(args[2], CultureInfo.InvariantCulture), ct),
                };
                o.WriteLine(ok ? $"#{key.Id} …{key.Tail} {args[0]} 했어요" : "안 됐어요");
                return ok ? 0 : 1;
            }
            default:
                o.WriteLine("쓰는 법: keys new|list|revoke|restore|extend");
                return 2;
        }
    }

    private static string? Option(string[] args, string name)
    {
        int at = Array.IndexOf(args, name);
        return at >= 0 && at + 1 < args.Length ? args[at + 1] : null;
    }
}
