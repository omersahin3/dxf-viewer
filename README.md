# DXF Görüntüleyici

`docs/Proje Dosya Yönetimi.docx` belgesindeki **projenin önizlenmesi** (EPYS-0017) ve ona bağlı işaretleme (EPYS-0018)
ile sürüm karşılaştırma (EPYS-0019) senaryolarının çalışan, sade bir prototipi: DXF ve PDF paftalarını tarayıcıda açar,
sürümlerini nesne düzeyinde karşılaştırır, disiplinleri üst üste gösterir ve paftalara not bırakılmasını sağlar.
Toplantıda göstermek ya da ekran görüntüsü almak için tek bir exe olarak da paketlenir.

Teknoloji: **.NET 10 (ASP.NET Core) + Angular 22 + SQLite**.

> Giriş ekranı, başvuru ve iş akışı, otomatik kontrol, e-imza, raporlar ve yönetim paneli bu sürümde yoktur; tam e-PYS
> prototipi `dxf-viewer-improvements` dalındadır. Yapılanlar ve kalanlar: [TODO.md](TODO.md).

## Hızlı başlangıç

Gereksinimler: **.NET 10 SDK** ve **Node.js 20+**.

```powershell
powershell -ExecutionPolicy Bypass -File .\start.ps1
```

Ardından tarayıcıda **http://localhost:5080** adresini açın. İlk çalıştırmada `backend/src/DxfViewer.Api/data/viewer`
klasöründe boş bir SQLite veritabanı oluşturulur; örnek mimari projeler masaüstü paketinde gelir (aşağıda). Baştan
başlamak için `.\start.ps1 -Reset` (yalnızca `data/viewer` silinir). Modele yeni sütun eklendiğinde var olan veritabanına sütun
veri korunarak eklenir; eklenemeyen bir değişiklikte veritabanı yeniden oluşturulur (`Database:RecreateOnSchemaChange`;
Development ortamında ve masaüstü paketinde açık).

### Kullanım

1. **Projeler** sayfasında bir proje oluşturun.
2. DXF ya da PDF paftalarını proje sayfasındaki alana sürükleyin (birden çok dosya, dosya başına 2 GB'a kadar).
   - **Disiplin** dosya adının önekinden belirlenir: `MIM-`, `VAZ-`, `STA-`, `ELK-`, `MEK-`, `APL-`; tanınmayan önek "Diğer".
   - Aynı paftanın **yeni sürümü** için adın sonuna `-R1`, `-R2`, `-Revize`, `_rev2`, `(Revize)` gibi bir ek koyun:
     `MIM-01.pdf` → `MIM-01-R1.pdf`. Önceki sürüm saklanır, "Eski sürümleri göster" ile listelenir.
   - PDF'in içinde tek bir DXF varsa çıkarılır ve pafta DXF olarak açılır; yoksa PDF olarak gösterilir ve nedeni
     yüklemede bildirilir. Bozuk DXF ve DXF/PDF dışındaki dosyalar reddedilir.
3. **Görüntüle** ile çizimi açın; **Karşılaştır** son iki sürümün farkını gösterir. Görüntüleyicide disiplinleri üst
   üste açın, ölçün, işaretleyip not bırakın; notlara açıklama yazılır ve not kapatılır.

Giriş yoktur; notlara ve yüklemelere bilgisayardaki kullanıcı adı yazılır (`Viewer:UserName` ayarıyla değiştirilebilir).
Uygulama yalnızca kendi bilgisayarından açılır: `localhost` dışındaki adlarla gelen istekler reddedilir ve veri
değiştiren API istekleri arayüzün eklediği `X-Dxf-Viewer` başlığını taşımalıdır (başka bir sitenin sayfası tarayıcı
üzerinden yükleme ya da silme yapamaz). Ağda paylaşmak için tasarlanmamıştır.

| Adres | İçerik |
|---|---|
| http://localhost:5080 | Uygulama |
| http://localhost:5080/api/health | Sağlık kontrolü |
| http://localhost:5080/tools/dxf-pdfa.html | DXF → PDF/A-3 paketleyici (aşağıda) |

### Masaüstü paketi (tek exe)

.NET veya Node kurulu olmayan bir Windows bilgisayarda çalışan tek dosyalık sürüm:

```powershell
powershell -ExecutionPolicy Bypass -File .\package.ps1                           # → dist\dxf-viewer.exe
powershell -ExecutionPolicy Bypass -File .\package.ps1 -SampleData <arşiv.zip>   # örnek veri gömülü
```

- `dxf-viewer.exe` çift tıklanınca konsol penceresi açılmaz; görüntüleyici **http://localhost:5180** adresinde, adres çubuğu
  olmayan kendi penceresinde açılır (Edge uygulama modu; Edge yoksa Chrome). Pencere kapanınca uygulama da kapanır. İkisi de
  yoksa varsayılan tarayıcı açılır ve kapatmak için bir ileti kutusu gösterilir. Uygulama açıkken exe'yi yeniden
  çalıştırmak yalnızca yeni bir pencere açar.
- Arayüz, ayarlar ve .NET çalışma zamanı exe'nin içindedir; exe'nin yanında başka dosya yoktur.
- Kullanıcının `%LOCALAPPDATA%\dxf-viewer` klasöründe tutulanlar: veritabanı (`viewer.db`), yüklenen dosyalar (`files`), çizim
  önbelleği (`cache`), pencerenin tarayıcı profili (`browser`) ve sunucu günlüğü (`dxf-viewer.log`). Klasör `DXF_VIEWER_DATA` ortam
  değişkeniyle değiştirilebilir. Örnek verilere dönmek için uygulamayı kapatıp `viewer.db*` dosyalarını ve `files`, `cache`
  klasörlerini silin.
- `-SampleData` ile verilen arşiv (`viewer.db` ve `files/…`) exe'ye gömülür; veri klasöründe bu arşivle kurulmuş bir
  veritabanı yokken (ilk açılış ya da örnek verisi değişmiş yeni bir exe) oraya çıkarılır ve çizimler arka planda
  hazırlanır. Klasördeki önceki veriler silinmez, `backup-<tarih>` klasörüne taşınır. Arşiv exe ile aynı şema sürümünde
  üretilmelidir. Arşiv verilmezse exe boş bir proje listesiyle açılır.
- Toplantı için hazırlanan exe yalnızca örnek mimari projeleri (`docs/Örnek Mimari Projeler`, git dışı) içerir:
  **Örnek Mimari Projeler** özgün DXF dosyaları, **Örnek Mimari Projeler (PDF/A)** aynı çizimlerin içine DXF gömülü
  PDF/A-3b halleridir (veraPDF ile doğrulandı; yazı tipi gömülü, renkler CalGray, DXF ilişkili dosya olarak). İkisinde de `UYGULAMA_GK BLOK (B+Z+5)-Revize` aynı paftanın 2. sürümüdür (karşılaştırma) ve iki
  not vardır. Gerçek çizimleri içerdiği için yalnızca ilgili kişilerle paylaşın. Arşiv
  `docs/Örnek Mimari Projeler/tutorial/kayit/ornek-veri.py` ile üretilir (yerel, git dışı).
- Port doluysa `%LOCALAPPDATA%\dxf-viewer\settings.json` dosyasına `{ "Urls": "http://localhost:5181" }` yazın.

## Görüntüleyici özellikleri

Tarayıcı içi DXF görüntüleyici (kaydırma/yakınlaştırma, **tam ekran**, **sürüm seçici** (arşiv sürümünü açma), katman aç/kapat, mesafe ve **alan ölçümü** (**nesneye yakalama**: uç nokta, orta nokta, merkez, kesişim; F3 ile aç/kapa), **tıklanan nesnenin özellikleri** (tür, blok, katman, renk, çizgi tipi ve kalınlığı, saydamlık, uzunluk, alan, AutoCAD tanıtıcısı; seçim sunucuda tam çizimde), **işaretleme araçları** (not, çizgi, çoklu çizgi, dikdörtgen, daire, revizyon bulutu, ok, serbest çizim, metin, ölçü ve nesne vurgulama, renk seçimi; nota açıklama yazılır, not kapatılır; orijinal dosya değişmez), önceki sürümlerin notları, **nesne düzeyinde sürüm karşılaştırma** (aynı paftanın sürümleri ya da projedeki herhangi iki DXF; AutoCAD tanıtıcılarıyla eklenen/silinen/değişen nesneler, değişen blokta yalnızca farklı kısım, yeniden kaydetme kaymalarına tolerans, değişiklik alanları arasında gezinme; dosya listesinden son iki sürümü tek tıkla karşılaştırma), **kat planı/pafta listesi**, **kağıt alanı düzenleri** (Model ve düzen sekmeleri; kâğıt, antet ve notlar; görünüm pencerelerinde modelin ölçekli, döndürülmüş ve dikdörtgen ya da çokgen sınıra kırpılmış çizimi, pencerede dondurulan katmanlar, `$PSLTSCALE`; düzende ölçüm kâğıt biriminde, aynı penceredeki noktalarda modeldeki karşılığıyla; bilgi aracı kâğıttaki ya da pencerenin gösterdiği nesneyi seçer), **disiplinleri üst üste açma**: aynı projenin mimari, statik, elektrik ve mekanik çizimleri her biri kendi renginde, ayarlanabilir saydamlıkla ve ayrı ayrı açılıp kapatılarak; işaretleme seçilen disipline bırakılır), bloklar (INSERT, iç içe ve dizi; DIMENSION, yay uzunluğu ve kırık yarıçap ölçüleri; AutoCAD tabloları ACAD_TABLE), taramalar (HATCH; tam dolgu ve desen çizgileri: PAT tanımındaki çizgi aileleri, kesik ve noktalarıyla, sınıra kırpılarak, adalar boş; blokta döndürülüp ölçeklenerek ve aynalanarak; desen ekranda çok sıksa alan yarı saydam doldurulur, AutoCAD'de de uzaktan dolu görünür; degrade dolgular: AutoCAD'in dokuz degradesi iki rengiyle, açısı ve ortalanmamışlığıyla), SOLID, SPLINE, öncü (LEADER; ölçü stilinin ok boyu ve bloğuyla) ve çoklu öncü (MULTILEADER), örtü (WIPEOUT), bölge ve katılar (REGION, 3DSOLID: AutoCAD 2013 ve sonrasında ACDSDATA bölümündeki ikili ACIS verisinden, 2000–2010 dosyalarında kaydın içindeki şifreli SAT metninden kenarlar), OLE nesneleri (yapıştırılmış Excel tabloları: gömülü önizleme resmindeki dolgu, kenarlık ve yazılar, AutoCAD'deki gibi beyaz zeminde) ve AutoCAD çizim sırası (SORTENTSTABLE; sonra gelen dolgu altındaki çizgi ve yazıları örter, toplu çizim örtüşmeyen nesnelerde korunur), yazılarda genişlik çarpanı (TEXT, stil ve MTEXT `\W`), büyük harf yüksekliğine göre boyut (MTEXT `\H` dahil) ve yazı tipi eşlemesi (stildeki aile adı ve kalın/italik, yazı tipi dosyası, MTEXT `\f`/`\F`; yanlış yazılmış aile adları en yakın aileye düzeltilir; AutoCAD'in SHX çizgi yazı tipleri sunucudaki yazı tipi dosyalarından, yoksa yedeğiyle), ters ve baş aşağı yazılar (TEXT/ATTRIB bayrakları, aynalanmış bloklardaki yazılar), MTEXT paragraf biçimi (hiza, ilk satır/asılı, sol ve sağ girinti, sekme durakları; `\pxqc;`, `\pxi-5,l5;` gibi kodlar sonraki paragraflara geçer; genişletilmiş `\px` biçiminde girinti ve duraklar yazı yüksekliğinin katı, eski `\p` biçiminde çizim birimi) ve sekmeler (`^I`; kendi durağı yoksa sütunun sol kenarından ölçülen, yazı yüksekliğinin 4 katı aralıklı varsayılan duraklar), yazının ortasındaki biçim kodları (MTEXT `\H`, `\W`, `\f`, `\C`, `\L`/`\O`/`\K`, `\Q`, `\T`, `\A`, yığılmış kesir ve toleranslar `\S`; TEXT `%%u`/`%%o`: gerçek renk `\c`; her bölüm kendi yüksekliği, yazı tipi, rengi ve çizgileriyle), çizgi tipleri (LTYPE desenleri; nesnenin, katmanın ya da bloğun çizgi tipi, `$LTSCALE`, nesne ve blok ölçeği; desen ekranda çok sıksa ya da nesne bir desenden kısaysa düz çizilir; karmaşık çizgi tiplerinin şekil ve yazıları boşluklara, çizginin yönünde: ltypeshp.shx yoksa standart şekillerin karşılıklarıyla, ör. BATTING yalıtım kıvrımları), çizgi kalınlıkları (nesnenin, katmanın ya da bloğun kalınlığı, `$LWDEFAULT`; AutoCAD model alanındaki gibi ekranda sabit genişlikte, 0,25 mm ≈ 1 piksel; çizimin `$LWDISPLAY` ayarıyla açılır, **Kalınlık** düğmesiyle açılıp kapanır), çoklu çizgi genişliği (sabit genişlik ve köşe başına başlangıç/bitiş genişliği; dolu bant olarak, yaylar boyunca sivrilerek, köşelerde sivri birleşerek, blok ölçeğiyle büyüyerek; ok uçları ve eğik ölçü işaretleri), elips ve bulge yayları, 256 renkli ACI paleti ve gerçek renk (nesnenin, katmanın, bloğun ve MULTILEADER parçalarının 24 bit rengi; olduğu gibi gösterilir, yalnızca zeminle neredeyse aynı siyah ya da beyaz ters çevrilir), saydamlık (nesnenin, katmanın ve "bloğa göre" bloğun saydamlığı; çizgi, dolgu, tarama deseni, yazı ve noktalara uygulanır, örtüler opak kalır), eski dosyalarda Türkçe kod sayfası (ANSI_1254, `\U+XXXX`); yüzlerce MB'lık çizimler için akışlı ayrıştırma, **yükleme sonrası arka planda hazırlama** (süreç içi kuyruk; üretimde RabbitMQ işçisi), ayrıştırılmış çizimin diskte sıkıştırılmış ikili kaydı (`data/viewer/cache`; sunucu yeniden başlasa da yeniden ayrıştırılmaz), bellek önbelleği ve görünür alana göre ölçeğe uygun ayrıntıyla yükleme; PDF pafta görüntüleme ve sayfa bazlı notlar; gömülü DXF'i olan PDF'te **DXF ↔ PDF görünüm geçişi** (DXF açılamazsa PDF gösterilir ve nedeni bildirilir; iki görünümün notları ayrı)

## DXF → PDF/A-3 paketleyici

Görüntüleyici paftayı içine DXF gömülü PDF/A'dan açar; bu dosyayı hazırlamak için uygulama yanında tek sayfalık bir
paketleyici sunar: **http://localhost:5080/tools/dxf-pdfa.html** (ana sayfadaki **DXF → PDF/A-3 paketleyici**
kartından yeni sekmede açılır). Bütün işlem tarayıcıda yapılır, dosyalar bilgisayardan çıkmaz; sunucu ya da internet gerekmez.

- **Paketle:** DXF dosyaları PDF/A-3b'ye dönüştürülür. DXF belgeye kayıpsız gömülür (kaynak dosya ilişkisiyle),
  çizim pafta pafta ya da tek sayfa, sığdırılarak ya da gerçek ölçekte, DXF katmanları PDF katmanı olarak basılır.
  Her PDF üretildikten sonra içindeki DXF geri çıkarılıp SHA-256 özetiyle orijinalle karşılaştırılır. Birden çok
  dosya ZIP olarak indirilebilir.
- **Kontrol et:** PDF'in içindeki DXF'in orijinalle bayt bayt aynı olup olmadığı ve iki DXF arasındaki çizim farkı.

Örnek mimari projelerden üretilen PDF'ler veraPDF denetiminden PDF/A-3b olarak geçti ve görüntüleyiciye yüklenince
gömülü DXF'ten açıldı. Pafta baskısı görüntüleyiciyle birebir aynı değildir: yazılar arşiv uyumu için paketleyicinin
çizgi yazı tipiyle basılır (SHX yazı tipleri kullanılmaz), OLE nesneleri sayfaya basılmaz; asıl DXF eksiksiz gömülü
olduğundan görüntüleyici çizimi her zaman özgün DXF'ten açar.

Sayfa kendi başına çalışır (`frontend/public/tools/dxf-pdfa.html`, kendi ayrıştırıcısı ve PDF yazıcısıyla); Angular
derlemesi onu olduğu gibi `wwwroot/tools` altına kopyalar, masaüstü paketinde exe'nin içindedir. Prettier ve ESLint
denetimlerinin dışındadır.

## Mimari

```
backend/
  src/DxfViewer.Api/            ASP.NET Core Web API (tek proje); Angular derlemesini wwwroot'tan sunar
    Controllers/                HTTP uç noktaları: Projects, Files, Markups, Drawings, System (sağlık, disiplinler)
    Services/                   İş kuralları: proje, dosya, not ve çizim servisleri, dosya deposu, çizim önbelleği ve hazırlık kuyruğu
    Models/                     Varlıklar (Project, ProjectFile, Markup), disiplinler, istek ve yanıt modelleri (DTO)
    Database/                   EF Core (SQLite) bağlamı ve veritabanı kurulumu (çalışma verisi ayrıca data/ altında)
    Dxf/                        DXF/PDF ayrıştırıcılar, karşılaştırma, SHX yazı tipleri, örnek çizimler (ASP.NET ve EF bağımlılığı yok)
                                DxfParser konularına göre partial dosyalardır (DxfParser.Entities.cs, .Hatch.cs, .MText.cs…);
                                çizim modeli DxfDrawing.cs, DxfEntity.cs ve DxfGeometry.cs'tedir
    Hosting/                    Hata yönetimi ve masaüstü paketi
    Program.cs                  Servis kayıtları ve ara katmanlar
  tests/DxfViewer.Tests/        xUnit testleri
frontend/                       Angular 22 (standalone, signal tabanlı, zoneless) arayüz: projeler, proje dosyaları, görüntüleyici
  src/app/pages/viewer/         Görüntüleyici: viewer (durum, tuval olayları), viewer-toolbar, panels/ (yan panel kartları),
                                renderer, text, hatch, linetypes (tuvale çizim), snap, markup-shapes ve saf yardımcı modüller
  public/tools/dxf-pdfa.html    Kendi başına çalışan DXF → PDF/A-3 paketleyici (olduğu gibi sunulur)
docs/                           Proje Yönetim Planı, Proje Dosya Yönetimi belgesi, DXF görüntüleyici değerlendirme raporu
```

Controller'lar ince tutulur: isteği alır, servisi çağırır, sonucu döndürür. Kurallar servislerdedir; servislerin
fırlattığı `BusinessRuleException` 400, `NotFoundException` 404 olarak döner. Hatalı istekler (bozuk JSON, eksik
parametre ya da dosya) dahil bütün hata yanıtları `{ "message": "…", "status": … }` biçimindedir.

Kodda adlar (sınıf, metot, alan, API yolu ve yapılandırma anahtarları) İngilizce; açıklamalar ve ekran metinleri Türkçedir.

| Yöntem ve yol | İş |
|---|---|
| `GET/POST /api/projects`, `GET/PUT/DELETE /api/projects/{id}` | Projeler |
| `GET/POST /api/projects/{id}/files`, `DELETE /api/files/{id}` | Dosyalar (yükleme `multipart/form-data`, alan adı `file`) |
| `GET /api/files/{id}/content`, `…/embedded-dxf`, `…/dxf`, `…/dxf/entities`, `…/dxf/layouts/{i}`, `…/dxf/fonts`, `POST …/dxf/pick` | Dosya içeriği ve görüntüleyici verisi |
| `GET /api/files/{id}/compare/{otherId}` | Nesne düzeyinde karşılaştırma |
| `GET /api/projects/{id}/markups`, `POST /api/files/{id}/markups`, `PATCH/DELETE /api/markups/{id}`, `PUT …/response` | Notlar |
| `GET /api/disciplines` | Disiplin önekleri ve adları |

Veriler varsayılan olarak `backend/src/DxfViewer.Api/data/viewer` klasöründedir; `ConnectionStrings:DxfViewer`,
`Storage:LocalRoot` ve `Storage:CacheRoot` ayarlarıyla değiştirilir. Şema `EnsureCreated` ile modelden oluşturulur.
Docker imajı (`Dockerfile`) verileri `/data` biriminde tutar.

### SHX yazı tipleri

AutoCAD'in çizgi yazı tipleri (romans.shx, simplex.shx…) Autodesk'in lisanslı dosyalarıdır, uygulamayla gelmez.
Yazıların AutoCAD'deki gibi çizilmesi için kurumun AutoCAD kurulumundaki `Fonts` klasöründen `.shx` dosyaları yazı
tipi klasörüne kopyalanır: `Storage:FontsRoot` (varsayılan `backend/src/DxfViewer.Api/data/fonts`; masaüstü paketinde
`%LOCALAPPDATA%\dxf-viewer\fonts`, Docker'da `/data/fonts`). Sunucuda AutoCAD kuruluysa (`C:\Program Files\Autodesk\*\Fonts`) oradakiler de
bulunur (Support klasörleri de aranır: karmaşık çizgi tiplerinin şekil dosyası ltypeshp.shx oradadır). Çizimin istediği yazı tipi yoksa `Dxf:FontAlternate` (AutoCAD'in FONTALT ayarı; verilmezse simplex, romans,
txt) kullanılır; hiçbiri yoksa yazılar tarayıcının yazı tipiyle çizilir. Büyük yazı tipleri (bigfont) okunmaz.

## Geliştirme

```powershell
# Backend (http://localhost:5080)
cd backend/src/DxfViewer.Api; dotnet run

# Arayüz, anlık yenilemeli (http://localhost:4200, /api istekleri 5080'e yönlenir)
cd frontend; npm start

# Testler (367 birim ve entegrasyon testi: DXF/PDF ayrıştırma, gömülü DXF, karşılaştırma, önbellek ve kuyruk,
# yükleme ve sürümleme, notlar, şema yükseltme)
cd backend; dotnet test
```

### Kod yazım kuralları

Kurallar depoda tutulur ve derlemede denetlenir; biçimi elle değil araçlar belirler.

- **C#:** Kök `.editorconfig` adlandırma ve stil kurallarını (süslü parantez zorunlu, dosya kapsamlı namespace,
  `_camelCase` özel alanlar, gereksiz `using` yok) içerir. `backend/Directory.Build.props` .NET çözümleyicilerinin
  önerilen kurallarını açar ve kod stilini derlemede denetler; derleme uyarısız olmalıdır. Biçimi
  [CSharpier](https://csharpier.com) belirler (yerel araç, `backend/dotnet-tools.json`).
- **TypeScript ve Angular şablonları:** [angular-eslint](https://github.com/angular-eslint/angular-eslint) önerilen
  kuralları ve şablon erişilebilirlik kuralları (`frontend/eslint.config.js`); biçimi Prettier belirler
  (`frontend/.prettierrc`).
- Bir kuralın kapatıldığı yerde gerekçesi hemen üstündeki açıklamada yazar.

```powershell
# C#: aracı bir kez kur, sonra biçimlendir ya da denetle
cd backend; dotnet tool restore
dotnet csharpier format .      # biçimlendirir
dotnet csharpier check .       # yalnızca denetler
dotnet build                   # çözümleyici ve stil uyarıları

# Arayüz
cd frontend
npm run lint                   # angular-eslint
npm run format                 # Prettier ile biçimlendirir
npm run format:check           # yalnızca denetler
```
