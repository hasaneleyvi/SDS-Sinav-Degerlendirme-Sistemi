namespace Sds.Web.Services;

/// <summary>
/// Madde ayırt edicilik indeksi (Yönerge §5 "yeterli veri varsa madde güçlük ve ayırt edicilik"; Görev 28) — TEK hesap yeri.
/// <para>Öğrenciler sınav toplam puanına göre (aynı puanda öğrenci no sırası) sıralanır; üst ve alt %27'lik gruplar alınır.
/// D = (üst grubun sorudaki başarısı) − (alt grubun sorudaki başarısı); başarı = Σ alınan / Σ soru puanı (çoktan seçmelide doğru oranı,
/// açık uçluda ortalama / soru puanı). −1 … +1 arası, 2 ondalık.</para>
/// <para>Yorum (yaygın ölçüt): ≥ 0,40 çok iyi · 0,30–0,39 iyi · 0,20–0,29 düzeltilebilir · &lt; 0,20 zayıf (gözden geçirin);
/// negatif: başarılı öğrenciler daha çok yanlış yapmış.</para>
/// </summary>
public static class ItemDiscrimination
{
    /// <summary>Grup oranı (%27, klasik madde analizi).</summary>
    public const decimal GroupRatio = 0.27m;
    /// <summary>Bu sayıdan az öğrencide ayırt edicilik hesaplanmaz ("yeterli veri yok"; BİZİM EKLEME).</summary>
    public const int MinStudents = 10;
    /// <summary>Bu değerin altı "zayıf" (gözden geçirilmeli).</summary>
    public const decimal WeakBelow = 0.20m;

    /// <summary>
    /// Her soru için D (soru no → D). students: öğrenci × soru puanları (<see cref="LearningOutcomeService"/> ile aynı veri, öğrenci no sırasıyla);
    /// questionNos: hesaplanacak sorular (iptal edilenler verilmez). Öğrenci sayısı <see cref="MinStudents"/>'ten azsa boş sözlük.
    /// </summary>
    public static Dictionary<int, decimal> Calculate(
        IReadOnlyList<IReadOnlyDictionary<int, QuestionPoints>> students, IEnumerable<int> questionNos)
    {
        var result = new Dictionary<int, decimal>();
        var measured = students.Where(s => s.Values.Any(p => p.Possible > 0)).ToList();
        if (measured.Count < MinStudents)
            return result;

        var groupSize = Math.Max(1, (int)Math.Round(measured.Count * GroupRatio, MidpointRounding.AwayFromZero));
        // OrderByDescending kararlıdır: eşit puanda gelen sıra (öğrenci no) korunur → aynı veri her zaman aynı sonuç
        var ranked = measured.OrderByDescending(s => s.Values.Sum(p => p.Earned)).ToList();
        var upper = ranked.Take(groupSize).ToList();
        var lower = ranked.Skip(ranked.Count - groupSize).ToList();
        foreach (var q in questionNos.Distinct())
        {
            if (Success(upper, q) is not decimal up || Success(lower, q) is not decimal down)
                continue;
            result[q] = Math.Round(up - down, 2, MidpointRounding.AwayFromZero);
        }
        return result;
    }

    private static decimal? Success(List<IReadOnlyDictionary<int, QuestionPoints>> group, int questionNo)
    {
        decimal earned = 0, possible = 0;
        foreach (var student in group)
        {
            if (!student.TryGetValue(questionNo, out var p) || p.Possible <= 0)
                continue;
            earned += p.Earned;
            possible += p.Possible;
        }
        return possible <= 0 ? null : earned / possible;
    }

    public static string Interpretation(decimal d) => d switch
    {
        < 0 => "Ters ayırt ediyor",
        < WeakBelow => "Zayıf",
        < 0.30m => "Düzeltilebilir",
        < 0.40m => "İyi",
        _ => "Çok iyi"
    };
}
