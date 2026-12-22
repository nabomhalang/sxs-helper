using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace Sxs.KeyServer.Pages.Admin;

public sealed class KeyModel(KeyDesk desk, TimeProvider time) : PageModel
{
    public KeyDetail? Detail { get; private set; }
    public DateTimeOffset Now { get; private set; }

    [TempData] public string? Done { get; set; }

    [BindProperty, Required(ErrorMessage = "이름을 적어 주세요"), StringLength(KeyDesk.MaxWho, ErrorMessage = "이름은 40자까지예요")]
    public string Who { get; set; } = "";

    [BindProperty, StringLength(KeyDesk.MaxNote, ErrorMessage = "메모는 200자까지예요")]
    public string? Note { get; set; }

    public async Task<IActionResult> OnGetAsync(long id, CancellationToken ct) => await LoadAsync(id, ct) ? Page() : NotFound();

    public Task<IActionResult> OnPostRevokeAsync(long id, CancellationToken ct) => After(desk.RevokeAsync(id, ct), id, "키를 끊었어요 · 켜 둔 앱은 돌던 매크로가 멈추면 막혀요");

    public Task<IActionResult> OnPostRestoreAsync(long id, CancellationToken ct) => After(desk.RestoreAsync(id, ct), id, "키를 되살렸어요");

    public Task<IActionResult> OnPostExtendAsync(long id, int days, CancellationToken ct) =>
        days is 0 or 7 or 30 or 90 or 365
            ? After(desk.ExtendAsync(id, days == 0 ? null : days, ct), id, days == 0 ? "기한을 없앴어요" : $"기한을 {days}일 늘렸어요")
            : Task.FromResult<IActionResult>(BadRequest());

    public Task<IActionResult> OnPostMaxAsync(long id, int max, CancellationToken ct) =>
        max is >= 1 and <= KeyDesk.MostDevices
            ? After(desk.SetMaxDevicesAsync(id, max, ct), id, $"PC 를 {max}대로 바꿨어요")
            : Task.FromResult<IActionResult>(BadRequest());

    public async Task<IActionResult> OnPostEditAsync(long id, CancellationToken ct)
    {
        if (!ModelState.IsValid) return await LoadAsync(id, ct, keepForm: true) ? Page() : NotFound();
        return await After(desk.EditAsync(id, Who, Note, ct), id, "이름 · 메모를 바꿨어요");
    }

    public Task<IActionResult> OnPostReleaseAsync(long id, string device, CancellationToken ct) =>
        After(desk.ReleaseAsync(id, device ?? "", ct), id, "PC 자리를 풀어 줬어요 · 그 PC 가 다시 오면 빈자리가 있을 때만 받아요");

    private async Task<IActionResult> After(Task<bool> work, long id, string done)
    {
        if (!await work) return NotFound();
        Done = done;
        return RedirectToPage(new { id });
    }

    private async Task<bool> LoadAsync(long id, CancellationToken ct, bool keepForm = false)
    {
        Now = time.GetUtcNow();
        Detail = await desk.DetailAsync(id, ct);
        if (Detail is null) return false;
        if (!keepForm)
        {
            Who = Detail.View.Key.Who;
            Note = Detail.View.Key.Note;
        }
        return true;
    }
}
