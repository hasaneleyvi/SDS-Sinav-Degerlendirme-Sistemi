// Görev 44-B: Şifre Değiştir ekranında şifre kurallarının anlık kontrolü (sadece görünüm).
// Kurallar sunucuda PasswordPolicy.Rules'tan üretilir: her satırda data-pattern = aynı kuralın düzenli ifadesi.
// Sağlanan kural yeşil ✓ (is-met), sağlanmayan kırmızı ✗ (is-unmet). Asıl denetim sunucuda (AuthService).
// Sayfa statik SSR olduğu için olay dinleyicisi belgeye bağlanır (gelişmiş gezinmede de çalışır).
(function () {
    function check(item) {
        var input = document.getElementById(item.dataset.input);
        if (!input) return;
        var ok;
        if (item.dataset.match) {
            var other = document.getElementById(item.dataset.match);
            ok = input.value.length > 0 && other !== null && input.value === other.value;
        } else {
            try {
                ok = new RegExp(item.dataset.pattern, "u").test(input.value);
            } catch (e) {
                return; // desen okunamazsa sunucunun ilk durumu kalır
            }
        }
        item.classList.toggle("is-met", ok);
        item.classList.toggle("is-unmet", !ok);
        var mark = item.querySelector(".sds-rule-mark");
        if (mark) mark.textContent = ok ? "✓" : "✗";
    }

    function update() {
        document.querySelectorAll("[data-password-rule]").forEach(check);
    }

    document.addEventListener("input", function (e) {
        if (e.target && e.target.type === "password") update();
    });
})();
