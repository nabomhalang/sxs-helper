// 복사 단추: data-copy="#고를것" · 누르면 글자를 복사하고 잠깐 data-done 글로 바뀐다
document.addEventListener('click', async (event) => {
  const button = event.target.closest('[data-copy]');
  if (!button) return;
  const target = document.querySelector(button.dataset.copy);
  if (!target) return;
  const text = target.textContent.trim();
  const label = button.textContent;
  try {
    await navigator.clipboard.writeText(text);
    button.textContent = button.dataset.done || '복사했어요';
  } catch {
    // 클립보드를 못 쓰면 글자를 골라 둔다 (길게 눌러 복사)
    const range = document.createRange();
    range.selectNodeContents(target);
    const selection = window.getSelection();
    selection.removeAllRanges();
    selection.addRange(range);
    button.textContent = '골라 뒀어요 · 복사해 주세요';
  }
  setTimeout(() => { button.textContent = label; }, 1800);
});
