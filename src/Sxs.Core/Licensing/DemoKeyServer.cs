using System.Security.Cryptography;
using Sxs.Licensing;

namespace Sxs.Core.Licensing;

/// <summary>
/// 창 없는 단추 시험(<c>--click-key</c>)용 가짜 키 서버: 그 자리에서 만든 비밀키로 서명하고, 그 공개키만 믿는 <see cref="Trust"/> 를 준다.
/// 진짜 서버 · 진짜 공개키와는 아무 상관이 없다 (여기서 서명한 사용권은 릴리스 앱이 안 믿는다).
/// </summary>
public sealed class DemoKeyServer : IKeyServer, IDisposable
{
    private const string Kid = "demo";
    private readonly ECDsa _key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
    private int _calls;

    public DemoKeyServer() =>
        Trust = new LeaseTrust(new Dictionary<string, string>(StringComparer.Ordinal) { [Kid] = Convert.ToBase64String(_key.ExportSubjectPublicKeyInfo()) });

    public LeaseTrust Trust { get; }

    /// <summary>켜면 닿지 못한 것처럼 답한다.</summary>
    public bool Down { get; set; }

    /// <summary>안 받을 키 (넣은 그대로 · 모양을 고친 것 둘 다 맞춘다).</summary>
    public Dictionary<string, Denial> Refuse { get; } = new(StringComparer.Ordinal);

    public int Calls => Volatile.Read(ref _calls);

    public Task<Activation> ActivateAsync(ActivateRequest request, CancellationToken ct)
    {
        Interlocked.Increment(ref _calls);
        if (Down) return Task.FromResult<Activation>(new Activation.Unreachable("demo down"));
        if (KeyCode.Normalize(request.Key) is not { } body) return Task.FromResult<Activation>(new Activation.Refused(Denial.Unknown));
        if (Refuse.TryGetValue(body, out var denial) || Refuse.TryGetValue(KeyCode.Format(body), out denial))
            return Task.FromResult<Activation>(new Activation.Refused(denial));
        var now = DateTimeOffset.UtcNow;
        var lease = new Lease
        {
            Kid = Kid,
            Who = "길드 친구",
            Tail = KeyCode.Tail(body),
            Device = request.Device,
            KeyUntilSeconds = now.AddDays(60).ToUnixTimeSeconds(),
            UntilSeconds = now.AddDays(3).ToUnixTimeSeconds(),
            IssuedSeconds = now.ToUnixTimeSeconds(),
        };
        return Task.FromResult<Activation>(new Activation.Granted(LeaseToken.Sign(lease, _key)));
    }

    public void Dispose() => _key.Dispose();
}
