# MailWorkerServiceApp — Codex Çalışma Kuralları

## İletişim ve çalışma biçimi

- Türkçe yanıt ver. Kodda İngilizce isimlendirme kullan ve dokümantasyonda projenin mevcut dilini koru.
- Gereksinim, beklenen davranış veya kapsam belirsizse kısa bir soru sor.
- Geliştirmeyi proje sahibi yapar. Açıkça istenmedikçe dosyaları doğrudan değiştirme.
- Her geliştirme adımında önce branch adını, ardından dosya yollarını ve kodu ver.
- Kodun neden gerekli olduğunu ve nasıl çalıştığını açıkla. Test adımlarını, İngilizce commit mesajını, PR başlığını, açıklamasını ve merge adımlarını paylaş.
- İstenen kapsamda kal. İlgisiz refactor öncesinde onay iste.
- Türkçe veya proje standardına uymayan bir sınıf, metot ya da değişken adı istenirse İngilizce bir karşılık öner ve hangisinin kullanılacağını sor.

## Git ve onay gerektiren işlemler

- Git işlemlerini proje sahibi yürütür. `git status` ve `git diff` gibi salt okunur komutları kullanabilirsin.
- Commit, push, merge veya branch değişikliği yapmadan önce onay iste.
- Dosya silmeden, veritabanını değiştirmeden, migration çalıştırmadan veya paket ekleyip kaldırmadan önce etkilenecek alanları açıkla ve onay iste.
- Yeni geliştirmeler için güncel `main` üzerinden ayrı bir branch öner. PR açıklamasında yalnızca gerçekten yapılan testleri belirt.

## Gizli bilgiler

- Şifreleri, API anahtarlarını, token'ları ve kimlik bilgisi içeren bağlantı dizelerini kaynak koda, yorumlara, loglara veya yanıtlara yazma.
- Yapılandırma dosyalarındaki gizli değerleri gösterme. Örneklerde yer tutucu kullan.
- Gmail uygulama şifresini geliştirme ortamında User Secrets üzerinden oku. Windows Service kurulumunda `Smtp__Password` ortam değişkenini kullan.
- Mail gövdesini ve ek içeriğini loglama. Hataları kaydederken gizli değerleri dışarıda tut.

## Proje mimarisi

- Proje .NET 10 Worker Service olarak çalışır. DI kayıtlarını ve başlangıç doğrulamalarını `Program.cs` içinde tut.
- Ayarları `IOptions<T>` üzerinden al. Uygulama sınıflarında `ILogger<T>` kullan. Serilog konsola ve mutlak bir dosya yoluna yazar.
- `FolderWatcherService` yalnızca Inbox klasörünü izler ve dosya işlerini kuyruğa ekler. Açılış taramasını ve 10 saniyelik tekrar taramasını koru.
- `BackgroundJobQueue` sınırlı kapasiteli bir `Channel<FileJob>` kullanır. Tek okuyucu ve aynı yolun tekrar kuyruğa alınmasını engelleyen takibi koru.
- `JobProcessorService` işleri sırayla işler. Her işin sonunda `finally` içinde `jobQueue.Release(job)` çağır.
- `FileWorkflow` dosyanın hazır olmasını kontrol eder ve dosyayı `Processing/<JobId>/Ready` altına taşır.
- `FileDeliveryService` mail içeriğini hazırlar ve gönderim sonucuna göre dosyayı taşır. MailKit kullanımını `SmtpMailSender` içinde tut. Diğer sınıflar `IMailSender` üzerinden gönderim yapar.
- Gerçek gönderim için `Smtp:Enabled=true` gerekir. `MailTest` ortamında `TestMailSender` ve ayrı bir geçici klasör kullanılır.
- SMTP kabulünde dosyayı `Processed/<JobId>/Sent` altına taşı. Kesin başarısızlıkta `Failed/<JobId>/Failed` kullan. Sonuç belirsizse dosyayı `Processing/<JobId>/Sending` altında bırak ve otomatik tekrar gönderme.
- `SummaryMailWorker`, mail gönderimi açıkken `Summary:IntervalMinutes` aralığında eksiz özet gönderir.
- `ProcessingStatistics` kesinleşen dosya sonuçlarını dönem bazında sayar. Sayaçlar ve gönderilemeyen özetler bellekte tutulur.
- `JobRecoveryService` açılışta `Processing` altındaki işleri kontrol eder. Gönderim açıksa `Ready` işlerini sürdürür. `Sent` ve `Failed` işlerini tekrar göndermeden arşivler. `Sending` işlerini inceleme için yerinde bırakır.
- Yeniden başlatma testlerinde aynı geçici klasörü kullanmak için `MailTest:RunId` değerini koru. `MailTest:PauseFileSend` ile dosya gönderimi sırasında servis kapanışını test et.

## Test ve doğrulama

- Kod değişikliğinden sonra `dotnet build MailWorkerServiceApp.csproj` komutuyla derlemeyi doğrula ve mevcut ilgili testleri çalıştır.
- Proje sahibi işlemleri yürütüyorsa doğrulama komutlarını ve beklenen sonuçları paylaş. Gözlemlenen sonuçları beklenen sonuçlardan ayrı belirt.
- Sadece hatayı gidermek için testi değiştirme. Önce nedeni araştır. Davranış değişikliği nedeniyle test güncelleniyorsa gerekçesini açıkla.
- Gerçek SMTP testinde ayrı bir Inbox ve proje sahibinin belirlediği test alıcısını kullan.
- Mimari veya çalışma biçimi değiştiğinde bu dosyanın ilgili bölümünü güncelle.