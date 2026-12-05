namespace Sds.Web.Services;

/// <summary>
/// Görev 33 (Not 29): Adım 5 Kitapçık Soru Eşleştirme "Hızlı doldur: B = A + k" — TEK yer.
/// Sadece ekrandaki hücreleri doldurur (kayıt/doğrulama değişmez: kaydetme yine LearningOutcomeService).
/// Döngüsel kaydırma: n soruda A[i] → ((i − 1 + k) mod n) + 1. Örnek n=25, k=3: A1→4 … A22→25, A23→1, A24→2, A25→3.
/// </summary>
public static class BookletMapQuickFill
{
    /// <summary>n soruluk satırı k kaydırmayla doldurur. n &lt; 1 ise boş dizi. k negatif veya n'den büyük olabilir (mod alınır).</summary>
    public static int?[] Shift(int questionCount, int k)
    {
        if (questionCount < 1)
            return [];
        var shift = ((k % questionCount) + questionCount) % questionCount;
        return Enumerable.Range(0, questionCount)
            .Select(i => (int?)((i + shift) % questionCount + 1))
            .ToArray();
    }

    /// <summary>Doldurulmuş hücre sayısı ("x/25 dolduruldu").</summary>
    public static int FilledCount(IEnumerable<int?> row) => row.Count(v => v is not null);
}
