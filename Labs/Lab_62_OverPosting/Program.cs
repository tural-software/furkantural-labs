using System.Reflection;
using FurkanTural_Labs_Application.Diagnostics;
using FurkanTural_Labs_Host;
using FurkanTural_Labs_Persistence.Registration;
using Lab_62_OverPosting;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.DependencyInjection;

var derleme = Assembly.GetExecutingAssembly();
await (await LabsHost.StartAsync(derleme)).DisposeAsync();
var yapilandirma = LabsHost.BuildConfiguration(derleme);

await using var uygulama = await LabsWebHost.StartAsync(
    app =>
    {
        app.UseRouting();
        Gozlem.Kullan(app);
        Uclar.Esle(app);
        app.MapControllers();
    },
    builder =>
    {
        builder.Services.AddLabsPersistence(yapilandirma);
        builder.Services.AddSingleton<Defter>();
        builder.Services.AddControllers();
    });

var duzenek = new Duzenek(uygulama, uygulama.Services.GetRequiredService<Defter>());
var hedef = Girdiler.Hedefler.Length;

var report = new LabReport(
    title: "Lab_62 — Over-posting: düzenleme formunda olmayan alan istek gövdesiyle gelince 10 isteğin kaçında tabloya yazılıyor",
    claim: $"Düzenleme formunda yalnızca başlık ve içerik var. Her senaryo yorumu olmayan {hedef} yazıya ({Girdiler.Hedefler[0]}–{Girdiler.Hedefler[^1]}) " +
           $"birer düzenleme isteği gönderiyor; gövde başlık ve içeriğin yanında ya \"viewCount\": {Girdiler.Goruntulenme:N0} ya da bir yorum listesi " +
           "taşıyor. Her istek geri alınan bir işlemin içinde çalışıyor; işlem kapanmadan satır yeniden okunuyor. Ölçülen şey gövdedeki fazla " +
           "içeriğin tabloya yazıldığı istek sayısı: görüntülenme 1.000.000 olduysa ya da yazıya yeni yorum eklendiyse istek \"geçti\" sayılıyor. " +
           "Başarılı her istekte başlığın gerçekten yazıldığı ve yanıtın 204 olduğu ayrıca denetleniyor.",
    metric: "Geçen");

await report.MeasureAsync(
    "1) Minimal API, Blog gövdeden + Update — viewCount",
    Expectation.Exactly(hedef),
    () => duzenek.GecenAsync("1", id => Girdiler.Json(HttpMethod.Put, $"/minimal/varlik/update/{id}", Girdiler.Goruntulenmeli(id))),
    note: "Update varlığın her sütununu değişmiş sayıyor; gövdeden gelen görüntülenme de onlardan biri.");

await report.MeasureAsync(
    "2) Minimal API, Blog gövdeden + Attach, iki alan işaretli — viewCount",
    Expectation.Exactly(0),
    () => duzenek.GecenAsync("2", id => Girdiler.Json(HttpMethod.Put, $"/minimal/varlik/attach/{id}", Girdiler.Goruntulenmeli(id))),
    note: "Görüntülenme nesneye bağlandı ama değişmiş işaretlenmedi; UPDATE yalnızca başlık ve içeriği yazdı.");

await report.MeasureAsync(
    "3) Minimal API, Blog gövdeden + Attach, iki alan işaretli — comments",
    Expectation.Exactly(hedef),
    () => duzenek.GecenAsync("3", id => Girdiler.Json(HttpMethod.Put, $"/minimal/varlik/attach/{id}", Girdiler.Yorumlu(id))),
    note: "2 ile aynı uç. Gövdedeki yorumun anahtarı yok; Attach onu eklenecek kayıt olarak izledi ve SaveChanges yorumu ekledi.");

await report.MeasureAsync(
    "4) Minimal API, dar DTO, elle kopya — viewCount + comments",
    Expectation.Exactly(0),
    () => duzenek.GecenAsync("4", id => Girdiler.Json(HttpMethod.Put, $"/minimal/dar-dto/{id}", Girdiler.IkisiBirden(id))),
    note: "DTO'da karşılığı olmayan iki alan sessizce atlandı.");

await report.MeasureAsync(
    "5) Minimal API, dar DTO + SetValues — viewCount + comments",
    Expectation.Exactly(0),
    () => duzenek.GecenAsync("5", id => Girdiler.Json(HttpMethod.Put, $"/minimal/dar-dto/setvalues/{id}", Girdiler.IkisiBirden(id))),
    note: "4 ile aynı DTO ve aynı gövde. SetValues kaynakta olan iki özelliği kopyaladı; fazla alanlar DTO'ya hiç girmedi.");

await report.MeasureAsync(
    "6) Minimal API, okuma DTO'su, elle kopya — viewCount",
    Expectation.Exactly(0),
    () => duzenek.GecenAsync("6", id => Girdiler.Json(HttpMethod.Put, $"/minimal/okuma-dto/elle/{id}", Girdiler.Goruntulenmeli(id))),
    note: "Görüntülenme DTO'ya bağlandı; kod yalnızca başlık ve içeriği kopyaladığı için varlığa geçmedi.");

await report.MeasureAsync(
    "7) Minimal API, okuma DTO'su + SetValues — viewCount",
    Expectation.Exactly(hedef),
    () => duzenek.GecenAsync("7", id => Girdiler.Json(HttpMethod.Put, $"/minimal/okuma-dto/setvalues/{id}", Girdiler.Goruntulenmeli(id))),
    note: "6 ile aynı DTO ve aynı gövde. SetValues adı eşleşen her özelliği kopyaladı.");

await report.MeasureAsync(
    "8) Minimal API, konumsal record + SetValues — viewCount",
    Expectation.Exactly(hedef),
    () => duzenek.GecenAsync("8", id => Girdiler.Json(HttpMethod.Put, $"/minimal/kayit/setvalues/{id}", Girdiler.Goruntulenmeli(id))),
    note: "Record'un özellikleri kurulduktan sonra değişmiyor; serileştirici değeri kurucuya verdi.");

await report.MeasureAsync(
    "9) Minimal API, dar DTO + Disallow — viewCount",
    Expectation.Exactly(0),
    () => duzenek.GecenAsync("9", id => Girdiler.Json(HttpMethod.Put, $"/minimal/kati-dto/{id}", Girdiler.Goruntulenmeli(id)), Duzenek.Reddedildi),
    note: $"{hedef} isteğin {hedef}'u da 400 aldı ve başlık yazılmadı (her çalıştırmada denetleniyor).");

await report.MeasureAsync(
    "10) MVC form, Blog + Update — ViewCount",
    Expectation.Exactly(hedef),
    () => duzenek.GecenAsync("10", id => Girdiler.Form($"/mvc/form/{id}", id)),
    note: "Form bağlayıcısı formdaki her anahtarı aynı adlı özelliğe bağladı.");

await report.MeasureAsync(
    "11) MVC form, [Bind(\"Id,Title,Content\")] Blog + Update — ViewCount",
    Expectation.Exactly(0),
    () => duzenek.GecenAsync("11", id => Girdiler.Form($"/mvc/form/bind/{id}", id), yazilanGoruntulenme: 0),
    note: $"10 ile aynı form. [Bind] listede olmayan ViewCount anahtarını bağlamadı; Update onu int'in varsayılanıyla yazdı ve " +
          $"{hedef} isteğin {hedef}'unda satırdaki görüntülenme 0 oldu (her çalıştırmada denetleniyor).");

await report.MeasureAsync(
    "12) [ApiController] JSON, [Bind(\"Id,Title,Content\")] Blog + Update — viewCount",
    Expectation.Exactly(hedef),
    () => duzenek.GecenAsync("12", id => Girdiler.Json(HttpMethod.Put, $"/mvc/api/{id}", Girdiler.IdliGoruntulenmeli(id))),
    note: "11 ile aynı öznitelik. Gövde JSON olunca değeri girdi biçimlendiricisi okudu; [Bind] ona uygulanmadı.");

return report.Print();
