using ClosedXML.Excel;
using Microsoft.EntityFrameworkCore;
using Sds.Web.Data;
using Sds.Web.Data.Entities;

namespace Sds.Web.Services;

public class OpenEndedExamService(AppDbContext db, IExamService examService, IClassListReader reader,
    IGradeHistoryService? history = null, IAuditService? audit = null) : IOpenEndedExamService
{
    // Görev 31 (Not 19): öğrenci listesi ve not Excel'i yüklemesi işlem kaydına yazılır
    private readonly IAuditService _audit = audit ?? new AuditService(db);

    // Not geçmişi (testlerde verilmezse aynı veritabanıyla oluşturulur)
    private readonly IGradeHistoryService _history = history ?? new GradeHistoryService(db, examService);

    public const int MaxQuestionCount = 50;
    public const decimal MaxExamScore = 1000;

    // ---------- Veritabanısız yardımcılar (testlerde doğrudan kullanılır) ----------

    /// <summary>
    /// Soru ayarlarını doğrular: 1-50 soru, her soru puanı 0'dan büyük, maksimum puan 1-1000 ve
    /// soru puanlarının toplamı maksimum puana eşit. Hata yoksa boş liste.
    /// </summary>
    public static List<string> ValidateQuestions(decimal maxScore, IReadOnlyList<decimal> points)
    {
        var errors = new List<string>();
        if (maxScore <= 0 || maxScore > MaxExamScore)
            errors.Add($"Maksimum puan 0'dan büyük ve en fazla {ExamLabels.Points(MaxExamScore)} olmalıdır.");
        if (points.Count < 1 || points.Count > MaxQuestionCount)
            errors.Add($"Soru sayısı 1 ile {MaxQuestionCount} arasında olmalıdır.");
        if (points.Any(p => p <= 0))
            errors.Add("Her sorunun puanı 0'dan büyük olmalıdır.");
        var total = points.Sum();
        if (points.Count > 0 && total != maxScore)
            errors.Add($"Soru puanlarının toplamı ({ExamLabels.Points(total)}) maksimum puana ({ExamLabels.Points(maxScore)}) eşit olmalıdır.");
        return errors;
    }

    /// <summary>Hücre değeri geçerli mi: boş veya 0 ile soru puanı arasında.</summary>
    public static bool IsCellValid(decimal? value, decimal maxPoints) => value is null || (value >= 0 && value <= maxPoints);

    /// <summary>Ham puan = soru puanları toplamı (boş hücre 0); 2 ondalık.</summary>
    public static decimal RawScore(IEnumerable<decimal?> points) =>
        Math.Round(points.Sum(p => p ?? 0), 2, MidpointRounding.AwayFromZero);

    /// <summary>
    /// Not girişini doğrular: numara sınıf listesinde, tekrar yok, hücre sayısı = soru sayısı,
    /// her hücre 0 ile soru puanı arasında (Girmedi satırları kontrol edilmez), en az bir giren öğrenci.
    /// </summary>
    /// <param name="questionNos">Soru numaraları (mesajlarda); verilmezse 1..n. Karmada N+1..</param>
    /// <param name="requireAttendee">Karmada false: girenler optikten de gelir, açık uçlu puanı hiç olmayabilir.</param>
    public static List<string> ValidateGrades(IReadOnlyList<decimal> maxPoints, IReadOnlyCollection<string> classList, IReadOnlyList<GradeInput> rows,
        IReadOnlyList<int>? questionNos = null, bool requireAttendee = true)
    {
        int No(int index) => questionNos is null ? index + 1 : questionNos[index];
        var errors = new List<string>();
        var known = classList.ToHashSet();
        var seen = new HashSet<string>();
        foreach (var row in rows)
        {
            if (!known.Contains(row.StudentNumber))
            {
                errors.Add($"{row.StudentNumber} sınıf listesinde yok.");
                continue;
            }
            if (!seen.Add(row.StudentNumber))
            {
                errors.Add($"{row.StudentNumber} birden fazla kez girildi.");
                continue;
            }
            if (row.IsAbsent)
                continue;
            if (row.Points.Length != maxPoints.Count)
            {
                errors.Add($"{row.StudentNumber}: {maxPoints.Count} soru puanı olmalıdır.");
                continue;
            }
            for (var q = 0; q < maxPoints.Count; q++)
            {
                if (!IsCellValid(row.Points[q], maxPoints[q]))
                    errors.Add($"{row.StudentNumber} · {ClassListReader.QuestionHeader(No(q))}: {ExamLabels.Points(row.Points[q]!.Value)} " +
                               $"(0 ile {ExamLabels.Points(maxPoints[q])} arasında olmalı)");
            }
        }
        if (requireAttendee && errors.Count == 0 && !rows.Any(r => !r.IsAbsent))
            errors.Add("En az bir öğrencinin notu girilmelidir.");
        return errors;
    }

    /// <summary>Not şablonu (veritabanı yok): OGRENCINO (metin), ADSOYAD, S1..Sn başlıkları ve öğrenciler; puanlar boş.</summary>
    public static byte[] CreateTemplate(IEnumerable<(string StudentNumber, string FullName)> students, IReadOnlyList<OpenQuestionInfo> questions)
    {
        using var workbook = new XLWorkbook();
        var sheet = workbook.AddWorksheet("Notlar");
        sheet.Cell(1, 1).Value = "OGRENCINO";
        sheet.Cell(1, 2).Value = "ADSOYAD";
        for (var q = 0; q < questions.Count; q++)
        {
            var cell = sheet.Cell(1, q + 3);
            cell.Value = ClassListReader.QuestionHeader(questions[q].QuestionNo);
            // Başlığa not: sorunun maksimum puanı
            cell.CreateComment().AddText($"En fazla {ExamLabels.Points(questions[q].MaxPoints)} puan");
        }
        sheet.Row(1).Style.Font.Bold = true;
        sheet.Column(1).Style.NumberFormat.Format = "@";

        var r = 2;
        foreach (var (number, name) in students)
        {
            sheet.Cell(r, 1).SetValue(number);
            sheet.Cell(r, 2).SetValue(name);
            r++;
        }
        sheet.Columns().AdjustToContents();

        using var stream = new MemoryStream();
        workbook.SaveAs(stream);
        return stream.ToArray();
    }

    // ---------- Servis metotları ----------

    public async Task<OpenEndedState> GetStateAsync(int examId, int userId, UserRole role)
    {
        var (status, exam) = await AccessAsync(examId, userId, role);
        if (exam is null)
            return new OpenEndedState { Status = status };

        var questions = await LoadQuestionsAsync(examId);
        var mixed = MixedExam.IsMixed(exam.Format);
        return new OpenEndedState
        {
            Status = ExamFileStatus.Ok,
            StudentCount = await db.ClassListEntries.CountAsync(c => c.ExamId == examId),
            MaxScore = exam.MaxScore,
            Mixed = mixed,
            MultipleChoiceMaxScore = mixed ? MixedExam.MultipleChoiceMax(exam) : 0,
            NumberOffset = MixedExam.OpenNumberOffset(exam),
            Questions = questions,
            // Karma: numaralar N+1.. ve ÇS + açık uçlu = maksimum puan (ÇS ayarı sonradan değişirse tekrar kaydedilmeli)
            QuestionsSaved = mixed
                ? MixedExam.OpenQuestionsValid(exam, questions)
                : questions.Count > 0 && questions.Count == exam.QuestionCount,
            ClassListFileNames = exam.ClassListFileNames,
            HasScores = await db.ExamScores.AnyAsync(s => s.ExamId == examId)
        };
    }

    public async Task<ExamFileUploadResult> UploadClassListAsync(int examId, IReadOnlyList<ExamUploadFile> classLists, int userId, UserRole role)
    {
        var (status, exam) = await AccessAsync(examId, userId, role, forEdit: true);
        if (exam is null)
            return new ExamFileUploadResult { Status = status };
        // Karmada sınıf listesi optik dosyasıyla birlikte yüklenir (ExamFileService)
        if (MixedExam.IsMixed(exam.Format))
            return new ExamFileUploadResult { Status = ExamFileStatus.Invalid, Errors = ["Karma sınavda sınıf listesi optik dosyasıyla birlikte yüklenir."] };
        // Düzenleme modu: tamamlanmış sınavın sınıf listesi değiştirilemez
        if (exam.Status == ExamStatus.Tamamlandi)
            return new ExamFileUploadResult { Status = ExamFileStatus.Invalid, Errors = [ExamService.LockedMessage] };

        var errors = new List<string>();
        if (classLists.Count == 0)
            errors.Add("En az bir sınıf listesi dosyası seçilmelidir.");
        foreach (var file in classLists.Where(f => !f.FileName.EndsWith(".xlsx", StringComparison.OrdinalIgnoreCase)))
            errors.Add($"{file.FileName}: Sınıf listesi .xlsx olmalıdır.");
        var buffers = new List<MemoryStream>();
        foreach (var file in classLists)
        {
            var buffer = await ExamFileService.ReadLimitedAsync(file, errors);
            if (buffer != null) buffers.Add(buffer);
        }
        if (errors.Count > 0)
            return new ExamFileUploadResult { Status = ExamFileStatus.Invalid, Errors = errors };

        // Okuma kuralları çoktan seçmelideki sınıf listesiyle aynı (birden fazla dosya birleştirilir)
        var list = reader.Read(buffers);
        errors.AddRange(list.Errors);
        if (list.Students.Count == 0 && list.Errors.Count == 0)
            errors.Add("Sınıf listesinde öğrenci bulunamadı.");
        if (errors.Count > 0)
            return new ExamFileUploadResult { Status = ExamFileStatus.Invalid, Errors = errors, Warnings = list.Warnings };

        var numbers = list.Students.Select(s => s.StudentNumber).ToList();

        // Liste değişti: notlar Adım 3'te yeniden kaydedilmeli. Listede kalan öğrencilerin
        // soru puanları korunur (tabloda tekrar görünür); listeden çıkanlarınki silinir.
        await using var tx = await db.Database.BeginTransactionAsync();
        await db.ClassListEntries.Where(c => c.ExamId == examId).ExecuteDeleteAsync();
        await db.ExamScores.Where(s => s.ExamId == examId).ExecuteDeleteAsync();
        await db.QuestionScores.Where(s => s.ExamId == examId && !numbers.Contains(s.StudentNumber)).ExecuteDeleteAsync();
        db.ClassListEntries.AddRange(list.Students.Select(s => new ClassListEntry
        {
            ExamId = examId, StudentNumber = s.StudentNumber, FullName = s.FullName
        }));
        var tracked = await db.Exams.FirstAsync(e => e.Id == examId);
        tracked.CurrentStep = Math.Min(tracked.CurrentStep, 3);
        tracked.ClassListFileNames = ExamFileService.JoinFileNames(classLists);
        ExamFileService.SetClassListLayout(tracked, list);
        await db.SaveChangesAsync();
        await tx.CommitAsync();
        await _audit.LogExamAsync(AuditAction.ClassListUploaded, userId, examId,
            $"öğrenci listesi yüklendi ({tracked.ClassListFileNames}, {list.Students.Count} öğrenci).");

        return new ExamFileUploadResult
        {
            Status = ExamFileStatus.Ok,
            StudentCount = list.Students.Count,
            Warnings = list.Warnings
        };
    }

    public async Task<OpenEndedResult> SaveQuestionsAsync(int examId, decimal maxScore, IReadOnlyList<decimal> points, int userId, UserRole role)
    {
        var (status, exam) = await AccessAsync(examId, userId, role, forEdit: true);
        if (exam is null)
            return Fail(status);

        var rounded = points.Select(p => Math.Round(p, 2, MidpointRounding.AwayFromZero)).ToList();
        maxScore = Math.Round(maxScore, 2, MidpointRounding.AwayFromZero);
        var mixed = MixedExam.IsMixed(exam.Format);
        // Karma: ÇS bölümü (cevap anahtarı ayarı) + açık uçlu sorular = maksimum puan
        var errors = mixed
            ? MixedExam.ValidateParts(maxScore, MixedExam.MultipleChoiceMax(exam), rounded)
            : ValidateQuestions(maxScore, rounded);
        // Görev 31-B (26a): sınavın maksimum puanı (karmada toplam) sabit 100
        if (ExamMaxScore.Validate(maxScore, exam.MaxScore) is string maxError)
            errors.Insert(0, maxError);
        if (errors.Count > 0)
            return Fail(ExamFileStatus.Invalid, [.. errors]);

        // Karma: açık uçlu sorular ÇS sorularından sonra numaralanır (N+1, N+2…)
        var offset = MixedExam.OpenNumberOffset(exam);
        var old = await LoadQuestionsAsync(examId);
        var changed = old.Count != rounded.Count
            || old.Select(q => q.MaxPoints).Zip(rounded).Any(x => x.First != x.Second)
            || old.Select(q => q.QuestionNo).Where((no, i) => no != MixedExam.OpenQuestionNo(offset, i)).Any()
            || exam.MaxScore != maxScore;
        if (!changed && (mixed || exam.QuestionCount == rounded.Count))
            return new OpenEndedResult { Status = ExamFileStatus.Ok };
        // Düzenleme modu: soru sayısı ve soru puanları kilitli (sadece öğrenci puanları değişir)
        if (exam.Status == ExamStatus.Tamamlandi)
            return Fail(ExamFileStatus.Invalid, "Sınav tamamlandı; soru sayısı ve soru puanları değiştirilemez.");

        var n = rounded.Count;
        var last = MixedExam.OpenQuestionNo(offset, n - 1);
        await using var tx = await db.Database.BeginTransactionAsync();
        await db.ExamQuestions.Where(q => q.ExamId == examId).ExecuteDeleteAsync();
        // Artık olmayan soruların puanları ve çıktı ilişkileri silinir. Kalan puanlar korunur;
        // yeni soru puanını aşan değer varsa not girişinde kırmızı görünür ve düzeltilmeden kaydedilemez.
        // (Karmada ÇS sorularının ilişkileri 1..N'dedir; sadece son açık uçlu sorudan sonrakiler silinir.)
        await db.QuestionScores.Where(s => s.ExamId == examId && s.QuestionNo > last).ExecuteDeleteAsync();
        await db.OutcomeQuestions.Where(o => o.ExamId == examId && o.QuestionNo > last).ExecuteDeleteAsync();
        // Ham puanlar geçersiz: notlar not girişi adımında (karmada eşleştirmeden sonra) yeniden kaydedilir
        await db.ExamScores.Where(s => s.ExamId == examId).ExecuteDeleteAsync();
        db.ExamQuestions.AddRange(rounded.Select((p, i) => new ExamQuestion
        {
            ExamId = examId, QuestionNo = MixedExam.OpenQuestionNo(offset, i), MaxPoints = p
        }));

        var tracked = await db.Exams.FirstAsync(e => e.Id == examId);
        tracked.MaxScore = maxScore;
        if (!mixed)
        {
            // Karmada QuestionCount ve kitapçık sayısı ÇS bölümüne aittir (optik / cevap anahtarı)
            tracked.QuestionCount = n;
            tracked.BookletCount = 1;
        }
        tracked.CurrentStep = Math.Min(tracked.CurrentStep, 3);
        await db.SaveChangesAsync();
        await tx.CommitAsync();
        return new OpenEndedResult { Status = ExamFileStatus.Ok };
    }

    public async Task<GradeEntryState> GetGradeEntryAsync(int examId, int userId, UserRole role)
    {
        var (status, exam) = await AccessAsync(examId, userId, role);
        if (exam is null)
            return new GradeEntryState { Status = status };

        var questions = await LoadQuestionsAsync(examId);
        var students = (await db.ClassListEntries.AsNoTracking()
                .Where(c => c.ExamId == examId)
                .OrderBy(c => c.Id)
                .Select(c => new { c.StudentNumber, c.FullName })
                .ToListAsync())
            .Select(c => (c.StudentNumber, c.FullName))
            .ToList();
        var absent = (await db.ExamScores.AsNoTracking()
                .Where(s => s.ExamId == examId && !s.Attended)
                .Select(s => s.StudentNumber)
                .ToListAsync())
            .ToHashSet();
        var scores = await db.QuestionScores.AsNoTracking().Where(s => s.ExamId == examId).ToListAsync();

        // Soru no → tablodaki sütun (karmada numaralar N+1'den başlar)
        var index = questions.Select((q, i) => (q.QuestionNo, i)).ToDictionary(x => x.QuestionNo, x => x.i);
        var saved = new Dictionary<string, GradeInput>();
        foreach (var group in scores.GroupBy(s => s.StudentNumber))
        {
            var points = new decimal?[questions.Count];
            foreach (var s in group)
                if (index.TryGetValue(s.QuestionNo, out var i))
                    points[i] = s.Points;
            saved[group.Key] = new GradeInput(group.Key, false, points);
        }
        // Karmada "Girmedi" işareti yok (katılım optik VEYA açık uçlu puanından gelir)
        if (!MixedExam.IsMixed(exam.Format))
            foreach (var number in absent)
                saved[number] = new GradeInput(number, true, new decimal?[questions.Count]);

        return new GradeEntryState
        {
            Status = ExamFileStatus.Ok,
            Questions = questions,
            Students = students,
            Saved = saved,
            Mixed = MixedExam.IsMixed(exam.Format),
            HasScores = await db.ExamScores.AnyAsync(s => s.ExamId == examId)
        };
    }

    public async Task<OpenEndedResult> SaveGradesAsync(int examId, IReadOnlyList<GradeInput> rows, int userId, UserRole role, string? reason = null)
    {
        var (status, exam) = await AccessAsync(examId, userId, role, forEdit: true);
        if (exam is null)
            return Fail(status);

        var questions = await LoadQuestionsAsync(examId);
        var mixed = MixedExam.IsMixed(exam.Format);
        if (mixed ? !MixedExam.OpenQuestionsValid(exam, questions) : questions.Count == 0 || questions.Count != exam.QuestionCount)
            return Fail(ExamFileStatus.Invalid, "Önce soru ayarlarını kaydedin.");
        if (mixed && !await db.AnswerKeyItems.AnyAsync(k => k.ExamId == examId))
            return Fail(ExamFileStatus.Invalid, "Önce cevap anahtarını kaydedin.");
        var classList = await db.ClassListEntries.AsNoTracking()
            .Where(c => c.ExamId == examId)
            .Select(c => c.StudentNumber)
            .ToListAsync();

        var errors = ValidateGrades(questions.Select(q => q.MaxPoints).ToList(), classList, rows,
            questions.Select(q => q.QuestionNo).ToList(), requireAttendee: !mixed);
        if (errors.Count > 0)
            return Fail(ExamFileStatus.Invalid, [.. errors]);

        // Tamamlanmış sınavda (Sınavı Düzenle) gerekçe zorunlu; değişen her soru puanı ayrı satır olarak kaydedilir
        var scope = await _history.BeginAsync(examId, reason);
        if (scope.Error is not null)
            return Fail(ExamFileStatus.Invalid, scope.Error);

        var byNumber = rows.ToDictionary(r => r.StudentNumber);
        var questionScores = new List<QuestionScore>();
        var examScores = new List<ExamScore>();
        foreach (var number in classList)
        {
            // Listede olup satırı gönderilmeyen öğrenci de "Girmedi" sayılır
            if (!byNumber.TryGetValue(number, out var row) || row.IsAbsent)
            {
                examScores.Add(new ExamScore { ExamId = examId, StudentNumber = number, Attended = false });
                continue;
            }
            for (var q = 0; q < questions.Count; q++)
            {
                if (row.Points[q] is decimal p)
                    questionScores.Add(new QuestionScore
                    {
                        ExamId = examId, StudentNumber = number, QuestionNo = questions[q].QuestionNo,
                        Points = Math.Round(p, 2, MidpointRounding.AwayFromZero)
                    });
            }
            examScores.Add(new ExamScore
            {
                ExamId = examId, StudentNumber = number, Attended = true,
                RawScore = Math.Min(RawScore(row.Points), exam.MaxScore)
            });
        }

        // Tekrar kaydedilebilir: önceki notlar silinip yenisi tek işlemde yazılır
        await using (var tx = await db.Database.BeginTransactionAsync())
        {
            await db.QuestionScores.Where(s => s.ExamId == examId).ExecuteDeleteAsync();
            db.QuestionScores.AddRange(questionScores);
            if (mixed)
            {
                // Karma: ham puan = ÇS + açık uçlu; katılım = optik VEYA açık uçlu puanı (puanlamanın tek yeri)
                await db.SaveChangesAsync();
                examScores = await ScoringService.RescoreAsync(db, examId);
            }
            else
            {
                await db.ExamScores.Where(s => s.ExamId == examId).ExecuteDeleteAsync();
                db.ExamScores.AddRange(examScores);
                await db.SaveChangesAsync();
            }
            await tx.CommitAsync();
        }
        await _history.CompleteAsync(scope, GradeChangeKind.OpenEndedGrades, userId);

        return new OpenEndedResult
        {
            Status = ExamFileStatus.Ok,
            AttendedCount = examScores.Count(s => s.Attended),
            AbsentCount = examScores.Count(s => !s.Attended)
        };
    }

    public async Task<GradeImportResult> ImportGradesAsync(int examId, ExamUploadFile file, int userId, UserRole role)
    {
        var (status, exam) = await AccessAsync(examId, userId, role, forEdit: true);
        if (exam is null)
            return new GradeImportResult { Status = status };

        var questions = await LoadQuestionsAsync(examId);
        var errors = new List<string>();
        if (questions.Count == 0)
            errors.Add("Önce soru ayarlarını kaydedin.");
        if (!file.FileName.EndsWith(".xlsx", StringComparison.OrdinalIgnoreCase))
            errors.Add($"{file.FileName}: Not dosyası .xlsx olmalıdır.");
        if (errors.Count > 0)
            return new GradeImportResult { Status = ExamFileStatus.Invalid, Errors = errors };

        using var buffer = await ExamFileService.ReadLimitedAsync(file, errors);
        if (buffer is null)
            return new GradeImportResult { Status = ExamFileStatus.Invalid, Errors = errors };

        // Karmada başlıklar S26, S27… (ilk açık uçlu soru numarasından)
        var list = reader.ReadQuestionScoreList(buffer, questions.Count, questions.Count > 0 ? questions[0].QuestionNo : 1);
        if (list.Errors.Count > 0)
            return new GradeImportResult { Status = ExamFileStatus.Invalid, Errors = list.Errors, Warnings = list.Warnings };

        var classList = await db.ClassListEntries.AsNoTracking()
            .Where(c => c.ExamId == examId)
            .OrderBy(c => c.Id)
            .Select(c => c.StudentNumber)
            .ToListAsync();
        var known = classList.ToHashSet();
        var matched = list.Entries.Where(e => known.Contains(e.StudentNumber)).ToList();
        var unmatched = list.Entries.Where(e => !known.Contains(e.StudentNumber)).ToList();
        if (matched.Count == 0)
            return new GradeImportResult
            {
                Status = ExamFileStatus.Invalid,
                Errors = ["Dosyadaki hiçbir öğrenci numarası sınıf listesiyle eşleşmedi."],
                Warnings = list.Warnings,
                Unmatched = unmatched
            };

        var outOfRange = matched
            .SelectMany(e => e.Scores.Select((v, q) => (Entry: e, Value: v, Q: q)))
            .Where(x => !IsCellValid(x.Value, questions[x.Q].MaxPoints))
            .Select(x => new OutOfRangeCell(x.Entry.RowNumber, x.Entry.StudentNumber, questions[x.Q].QuestionNo, x.Value!.Value, questions[x.Q].MaxPoints))
            .ToList();
        var inFile = matched.Select(e => e.StudentNumber).ToHashSet();
        await _audit.LogExamAsync(AuditAction.GradeFileImported, userId, examId,
            $"açık uçlu not Excel'i yüklendi ({file.FileName}; {matched.Count} öğrenci eşleşti, {unmatched.Count} eşleşmedi). Notlar Kaydet ile yazılır.");

        return new GradeImportResult
        {
            Status = ExamFileStatus.Ok,
            Warnings = list.Warnings,
            // Tüm hücreleri boş satır = Girmedi
            Rows = matched.Select(e => new GradeInput(e.StudentNumber, e.AllEmpty, e.Scores)).ToList(),
            Unmatched = unmatched,
            OutOfRange = outOfRange,
            MissingStudents = classList.Where(n => !inFile.Contains(n)).ToList()
        };
    }

    public async Task<ExcelFileResult> CreateTemplateAsync(int examId, int userId, UserRole role)
    {
        var access = await examService.GetExamForUserAsync(examId, userId, role);
        if (access.Status != CourseAccessStatus.Allowed)
            return new ExcelFileResult { Status = ExamFileService.MapStatus(access.Status) };
        if (!MixedExam.HasOpenEnded(access.Exam!.Format))
            return new ExcelFileResult { Status = ExamFileStatus.Invalid };

        var questions = await LoadQuestionsAsync(examId);
        if (questions.Count == 0)
            return new ExcelFileResult { Status = ExamFileStatus.Invalid };
        var students = (await db.ClassListEntries.AsNoTracking()
                .Where(c => c.ExamId == examId)
                .OrderBy(c => c.Id)
                .Select(c => new { c.StudentNumber, c.FullName })
                .ToListAsync())
            .Select(c => (c.StudentNumber, c.FullName));

        return new ExcelFileResult
        {
            Status = ExamFileStatus.Ok,
            // Enum adı: dosya adında Türkçe karakter olmasın
            FileName = $"NotSablonu_{access.Course!.Code}_{ExamLabels.FileKey(access.Exam.ExamType, access.Exam.Sequence)}.xlsx",
            Content = CreateTemplate(students, questions)
        };
    }

    // ---------- Yardımcılar ----------

    // Yetki kontrolü sunucuda: ders eğitmeni değilse veya sınav açık uçlu değilse işlem yapılmaz
    private async Task<(ExamFileStatus Status, Exam? Exam)> AccessAsync(int examId, int userId, UserRole role, bool forEdit = false)
    {
        var access = await (forEdit ? examService.GetExamForEditAsync(examId, userId, role) : examService.GetExamForUserAsync(examId, userId, role));
        if (access.Status != CourseAccessStatus.Allowed)
            return (ExamFileService.MapStatus(access.Status), null);
        if (!MixedExam.HasOpenEnded(access.Exam!.Format))
            return (ExamFileStatus.Invalid, null);
        return (ExamFileStatus.Ok, await db.Exams.AsNoTracking().FirstAsync(e => e.Id == examId));
    }

    private async Task<List<OpenQuestionInfo>> LoadQuestionsAsync(int examId) =>
        (await db.ExamQuestions.AsNoTracking()
            .Where(q => q.ExamId == examId)
            .OrderBy(q => q.QuestionNo)
            .ToListAsync())
        .Select(q => new OpenQuestionInfo(q.QuestionNo, q.MaxPoints))
        .ToList();

    private static OpenEndedResult Fail(ExamFileStatus status, params string[] errors) =>
        new() { Status = status, Errors = [.. errors] };
}
