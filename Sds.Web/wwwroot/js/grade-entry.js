// Açık uçlu not girişi (StepGradeEntry): puan hücresinde Enter → sonraki hücre.
// Sıra: aynı satırda S1 → S2 → … → son soru, sonra bir sonraki öğrencinin S1'i.
// - "Girmedi" satırlarının hücreleri disabled olduğu için atlanır.
// - Arama ile gizlenen satırlar DOM'da olmadığı için sadece görünen satırlar arasında gezilir.
// - Odak değişince mevcut hücre "blur" olur ve tarayıcı "change" olayını tetikler: Blazor değeri
//   Tab'daki gibi alır (sınır dışı değer kırmızı olur, uyarı ve Kaydet butonu güncellenir).
// Blazor bileşeninden çağrı gerekmez: dinleyici belgeye bir kez eklenir (olay delegasyonu).
(function () {
    const CONTAINER = ".sds-enter-nav";
    const CELL_INPUT = "td[data-grade-cell] input:not([disabled])";

    document.addEventListener("keydown", function (e) {
        if (e.key !== "Enter" || e.shiftKey || e.ctrlKey || e.altKey || e.isComposing) return;
        const input = e.target;
        if (!(input instanceof HTMLInputElement) || !input.closest("td[data-grade-cell]")) return;
        const container = input.closest(CONTAINER);
        if (!container) return;

        // Enter formu göndermesin, MudBlazor da ayrıca işlemesin
        e.preventDefault();
        e.stopPropagation();

        const cells = Array.from(container.querySelectorAll(CELL_INPUT));
        const next = cells[cells.indexOf(input) + 1];
        if (next) {
            next.focus();   // mevcut hücre blur → change → Blazor doğrulaması
            next.select();
        } else {
            // Son satırın son hücresi: geçiş yok, ama girilen değer yine de kaydedilip doğrulansın
            input.blur();
            input.focus();
        }
    }, true); // capture: MudBlazor'un kendi tuş işleyicilerinden önce çalışır
})();
