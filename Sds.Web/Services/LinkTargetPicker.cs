namespace Sds.Web.Services;

/// <summary>
/// Soru Bankası → "Aynı soru olarak bağla" penceresindeki "Bağlanacak banka sorusu" alanının durumu (Görev 35).
/// Kural: yazmak SADECE listeyi süzer; seçim yalnızca kullanıcı bir satıra tıklayınca (<see cref="Select"/>) değişir.
/// Önceden alan bir açılır liste (MudSelect) idi ve klavyeyle yazınca eşleşen ilk soru kendiliğinden seçiliyordu.
/// </summary>
public sealed class LinkTargetPicker(IEnumerable<BankQuestion> targets)
{
    private readonly IReadOnlyList<BankQuestion> _targets = targets.ToList();

    /// <summary>Arama kutusundaki metin.</summary>
    public string Filter { get; private set; } = string.Empty;

    /// <summary>Kullanıcının tıklayarak seçtiği banka sorusunun anahtarı; seçim yoksa null ("Bağla" pasif).</summary>
    public string? SelectedKey { get; private set; }

    public BankQuestion? Selected => _targets.FirstOrDefault(t => t.Key == SelectedKey);

    /// <summary>Süzülmüş liste: metni (Türkçe büyük/küçük harf ve noktalama farkı gözetmeden) aramayı içeren sorular.</summary>
    public IReadOnlyList<BankQuestion> Visible =>
        string.IsNullOrWhiteSpace(Filter)
            ? _targets
            : _targets.Where(t => QuestionBankKeys.Normalize(t.Text).Contains(QuestionBankKeys.Normalize(Filter))).ToList();

    /// <summary>Arama metnini değiştirir; seçimi DEĞİŞTİRMEZ.</summary>
    public void SetFilter(string? text) => Filter = text ?? string.Empty;

    /// <summary>Kullanıcı bir satıra tıkladı. Listede olmayan anahtar yok sayılır.</summary>
    public void Select(string? key)
    {
        if (key is not null && _targets.Any(t => t.Key == key))
            SelectedKey = key;
    }
}
