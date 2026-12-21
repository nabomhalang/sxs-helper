using System.Collections.Concurrent;
using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Sxs.Licensing;

namespace Sxs.KeyServer.Pages.Admin;

public sealed class NewKeyForm
{
    [Required(ErrorMessage = "누구에게 줄 키인지 적어 주세요")]
    [StringLength(KeyDesk.MaxWho, ErrorMessage = "이름은 40자까지예요")]
    public string Who { get; set; } = "";

    [StringLength(KeyDesk.MaxNote, ErrorMessage = "메모는 200자까지예요")]
    public string? Note { get; set; }

    /// <summary>0 = 기한 없음.</summary>
    [Range(0, 3650)]
    public int Days { get; set; } = 30;

    [Range(1, KeyDesk.MostDevices)]
    public int Pcs { get; set; } = 2;

    /// <summary>같은 폼을 두 번 보내도 (새로고침 · 두 번 누름) 키가 두 개 생기지 않게.</summary>
    public string Ticket { get; set; } = "";
}

/// <summary>한 번 쓴 「키 만들기」 표 (메모리에 하루).</summary>
public sealed class CreateTickets(TimeProvider time)
{
    private readonly ConcurrentDictionary<string, DateTimeOffset> _used = new(StringComparer.Ordinal);

    public static string New() => Guid.NewGuid().ToString("N");

    public bool Use(string? ticket)
    {
        var now = time.GetUtcNow();
        foreach (var (old, at) in _used)
            if (now - at > TimeSpan.FromDays(1)) _used.TryRemove(old, out _);
        return ticket is { Length: 32 } && ticket.All(char.IsAsciiHexDigitLower) && _used.TryAdd(ticket, now);
    }
}

public sealed class IndexModel(KeyDesk desk, CreateTickets tickets, TimeProvider time) : PageModel
{
    public static readonly (int Days, string Label)[] DayChoices = [(7, "7일"), (30, "30일"), (90, "90일"), (365, "1년"), (0, "기한 없음")];

    public IReadOnlyList<KeyView> Keys { get; private set; } = [];
    public DateTimeOffset Now { get; private set; }

    [BindProperty] public NewKeyForm Form { get; set; } = new();

    /// <summary>방금 만든 키 (이 화면에서 한 번만 보인다).</summary>
    public string? CreatedKey { get; private set; }
    public KeyRecord? Created { get; private set; }
    public string? Message { get; private set; }

    public async Task OnGetAsync(CancellationToken ct) => await LoadAsync(ct);

    public async Task<IActionResult> OnPostCreateAsync(CancellationToken ct)
    {
        if (!ModelState.IsValid || !DayChoices.Any(c => c.Days == Form.Days))
        {
            if (ModelState.IsValid) ModelState.AddModelError("Form.Days", "기한을 골라 주세요");
            await LoadAsync(ct, keepTicket: true);
            return Page();
        }
        if (!tickets.Use(Form.Ticket))
        {
            Message = "이미 만든 키예요 (같은 내용을 한 번 더 보냈어요). 아래 목록에서 찾아 주세요 — 키 글자는 만든 그때만 보여요.";
            ModelState.Clear();
            Form = new NewKeyForm();
            await LoadAsync(ct);
            return Page();
        }
        var (key, body) = await desk.CreateAsync(Form.Who, Form.Note, Form.Days == 0 ? null : Form.Days, Form.Pcs, ct);
        Created = key;
        CreatedKey = KeyCode.Format(body);
        ModelState.Clear();
        Form = new NewKeyForm();
        await LoadAsync(ct);
        return Page();
    }

    private async Task LoadAsync(CancellationToken ct, bool keepTicket = false)
    {
        Now = time.GetUtcNow();
        Keys = await desk.ListAsync(ct);
        if (!keepTicket || Form.Ticket.Length == 0) Form.Ticket = CreateTickets.New();
    }
}
