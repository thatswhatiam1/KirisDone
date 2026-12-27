# KirisDone MCP sunucusu

KirisDone'u bir MCP sunucusu olarak çalıştırır. Claude ya da başka bir MCP istemcisi **açık ETABS
modelinden** kiriş donelerini üretip sonuçları sorgulayabilir. Hesap, eklentinin "DONE Üret" düğmesiyle
**aynı koddan** geçer: Core, gizli `AnaPencere` (son profil), eklentinin `ModelGirdisi`, `Pipeline.Calistir`
ve `CiktilariYazToplu`. Yeni bir hesap mantığı yoktur.

> **Sorumluluk:** KirisDone yalnızca bir bilgisayar programıdır, mühendislik hizmeti değildir. Çıktılar
> öneridir; kontrol etme, tasarım ve imza sorumluluğu tamamen projeyi tasarlayan mühendise aittir.
> Sunucu bu notu `initialize` talimatında ve her üretim/sorgu yanıtında (`sorumluluk` alanı) istemciye iletir.
> Bkz. depo kökündeki `SORUMLULUK-REDDI.md`.

## Kurallar (kullanıcı kararları, 2026-12-27)

- **Açık ETABS'a bağlanır.** ETABS'ı kendisi başlatmaz, kapatmaz, modeli kaydetmez.
- **Yalnız okur.** Analiz ve betonarme tasarımı ETABS'ta önceden yapılmış olmalıdır; sunucu bunları başlatmaz.
  `etabs_durum` modelin hazır olup olmadığını söyler. Kuvvet tablosu okunurken ETABS'ın görüntü
  kombinasyon seçimi geçici olarak daraltılır ve okuma bitince geri yüklenir; birimler de geri yüklenir.
  Bu, eklentideki akışla aynıdır.
- **Ayarlar eklentideki son profilden** (`%APPDATA%\KirisDone\profiller`) gelir. Araçta verilen fck, fyk,
  paspayı, yönetmelik, kombinasyonlar, puanlı seçim, açılım ve csv **yalnız o koşum içindir**; profile yazılmaz.
- Arayüzdeki iki onay penceresinin karşılığı: olağan dışı malzeme ya da okumada `DIKKAT` uyarısı varsa
  üretim **durur**, hiçbir dosya yazılmaz ve uyarılar döner. Kullanıcı onaylarsa `uyarilara_ragmen_devam=true`.
- Protokol elle yazılmıştır (JSON-RPC 2.0, stdio, satır başına bir mesaj). NuGet bağımlılığı yoktur.

## Araçlar

| araç | ne yapar |
|---|---|
| `etabs_durum` | ETABS sürümü, model dosyası, analiz/tasarım durumu, profildeki kombinasyonlar ve malzeme, önerilen çıktı klasörü, `done-elle.csv` var mı. `tablo_tanisi=true` gereken tabloları tek tek okur (yavaş). |
| `kombinasyonlari_listele` | Modeldeki kombinasyon adları ve profildekilerin modelde olup olmadığı. |
| `kiris_done_uret` | Done üretir, çıktıları yazar, özet döner: kiriş sayısı, kat bazında çelik, uyarı sayıları, sık uyarılar, dosyalar. |
| `kiris_sorgula` | Son koşumdan tek bir kiriş: done satırının tamamı, bayraklar, kapasite kesmesi, kesme özeti. |
| `bayraklari_listele` | Uyarılı kirişler (kritik / değişiklik / bilgi), kat ve metin süzgeci. |

Uzun koşumda istemci `progressToken` verirse günlük satırları `notifications/progress` olarak akar.
Günlüğün tamamı çıktı klasöründe `kirisdone-mcp-gunluk.txt` dosyasına yazılır.

## Derleme ve kayıt

```
dotnet build mcp\KirisDone.Mcp -c Release
```

Çıktı Drive'a değil, `%LOCALAPPDATA%\KirisDone-derleme\KirisDone.Mcp\bin\Release\net8.0-windows\KirisDoneMcp.exe`
yoluna gider (`Directory.Build.props`).

Claude Code'a kayıt (kullanıcı geneli):

```
claude mcp add kirisdone --scope user -- "%LOCALAPPDATA%\KirisDone-derleme\KirisDone.Mcp\bin\Release\net8.0-windows\KirisDoneMcp.exe"
```

ETABS başka bir klasördeyse `KIRISDONE_ETABS_KLASORU` ortam değişkenini verin
(varsayılan `C:\Program Files\Computers and Structures\ETABS 23`). CSiAPIv1.dll oradan yüklenir,
çıktıya kopyalanmaz (eklentiyle aynı kural).

Kendi kendine sınama (ETABS gerekmez): `KirisDoneMcp.exe --dene` initialize ve tools/list yanıtlarını yazar.

## Bilinen sınırlar

- İstekler sırayla işlenir. Uzun bir `kiris_done_uret` sürerken öteki çağrılar bekler; iptal desteklenmez.
- `kiris_sorgula` ve `bayraklari_listele` yalnız bu sunucu oturumunun son koşumunu görür (bellekte tutulur).
- Done Düzenle'deki elle seçimler yalnız çıktı klasöründeki `done-elle.csv` dosyasından okunur. Sunucu elle seçim yazmaz.
