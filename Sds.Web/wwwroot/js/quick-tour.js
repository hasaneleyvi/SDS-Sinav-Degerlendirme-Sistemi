// Görev 33 — Hızlı Tur: vurgulanacak öğenin ekrandaki yerini bulur (yeni kütüphane yok, küçük JS interop).
// Öğe yoksa / görünmüyorsa (ör. kapalı menü) found=false döner; tur adımı ekranın ortasında gösterilir.
window.sdsTour = {
    locate: function (selector) {
        var vw = window.innerWidth, vh = window.innerHeight;
        var el = null;
        try { el = selector ? document.querySelector(selector) : null; } catch (e) { el = null; }
        if (!el || el.getClientRects().length === 0) return { found: false, vw: vw, vh: vh };
        el.scrollIntoView({ block: 'center', inline: 'nearest' });
        var r = el.getBoundingClientRect();
        if (r.width === 0 || r.height === 0 || r.bottom < 0 || r.top > vh || r.right < 0 || r.left > vw)
            return { found: false, vw: vw, vh: vh };
        return { found: true, top: r.top, left: r.left, width: r.width, height: r.height, vw: vw, vh: vh };
    }
};
