# KirisDone — TBDY 2018 / TS 500'e göre kiriş donesi üreten MCP sunucusu ve ETABS eklentisi

<img src="docs/cizim.png" align="right" width="200" alt="">

Kiriş donatılarını optimize ederken size yardımcı olan; yapay zekâyı ve ETABS çıktılarını, TBDY
kuralları gözlüğünü hiç çıkarmadan denetleyen bir optimizasyon programı.

Bu program, gelişmekte olan yapay zekânın ilk, henüz ilkel ürünlerinden biri. Daha önce Excel
aracılığıyla oluşturulan tercihler, şimdi yapay zekânın gücü ve öngörüleri sayesinde yeniden
geliştirildi. Vibe coding ile oluşturulan MCP sunucuları ve kod betikleri, daha önce hazırlanan
Excel dosyaları ve mühendis tercihleriyle güçlendirildi.

Sanırım bunlar ilk adımlar!

<br clear="right">

[Türkçe](#türkçe) · [English](#english)

> **KirisDone yalnızca bir programdır.** Önerir, hesaplar, çizer; **bütün sorumluluk programı
> kullanarak projeyi tasarlayan ve imzalayan mühendise aittir.** Hiçbir çıktı kontrol edilmeden
> projede kullanılmamalıdır. → [SORUMLULUK-REDDI.md](SORUMLULUK-REDDI.md)
>
> **KirisDone is only a program.** It proposes, calculates and draws; **all responsibility lies with
> the engineer who designs and signs the project using it.** No output should be used without being
> checked. → [SORUMLULUK-REDDI.md](SORUMLULUK-REDDI.md#english)

**Lisans / License:** [PolyForm Noncommercial 1.0.0](LICENSE.md). Kaynak açık (source-available);
ticari olmayan kullanım serbest. **Ticari kullanım yazarın yazılı iznine bağlıdır:**
mgocer@gocerm.com → [COMMERCIAL.md](COMMERCIAL.md)

### Arayüz · Interface

Görüntüler programın kendi sınama aracıyla üretilen sentetik bir örnek binadan (3 kat, 93 kiriş);
gerçek bir projeye ait değildir. *Screenshots use a synthetic example building, not a real project.*

![Ana pencere: girdi dosyası, donatı çapları, parametreler ve işlem kaydı](docs/arayuz-done-uret.png)
*Ana pencere (Done Üret): girdi, kullanılabilir çaplar, TBDY parametreleri, kombinasyonlar ve işlem kaydı.
Main window: input, available bar diameters, TBDY parameters, load combinations and the run log.*

![Done Düzenle: kat planı, kiriş açılımı ve adet × çap matrisi](docs/arayuz-done-duzenle.png)
*Done Düzenle: kat planından kiriş seçimi, kirişin donatı açılımı ve adet × çap matrisi
(yeşil uygulanabilir, kırmızı uygulanamaz). Done editor: pick a beam on the floor plan, see its
reinforcement layout and the count × diameter matrix (green feasible, red not).*

---

## Türkçe

### Amaç

Türk yönetmeliklerine (**TBDY 2018** ve **TS 500**) göre betonarme kiriş donesi üreten, herkesin
kullanabileceği bir **MCP sunucusu**. Claude gibi bir yapay zekâ istemcisi, ETABS'ta açık modelden
kiriş donelerini ürettirir ve sonuçları kiriş kiriş sorgular. Program aynı hesabı ETABS eklentisi ve
bağımsız program olarak da sunar.

| biçim | klasör | ne zaman |
|---|---|---|
| **MCP sunucusu** | [`mcp/KirisDone.Mcp`](mcp/KirisDone.Mcp/OKU-BENI.md) | Bir yapay zekâ istemcisi açık ETABS modelinden done üretsin ve sorgulasın |
| ETABS eklentisi | `KirisDone-port/src/KirisDonePlugin` | ETABS'ın **Tools** menüsünden, açık modelle |
| Bağımsız program | `KirisDone-port/src/KirisDone.App` | ETABS'sız, ETABS'tan alınmış `.xlsx` tablo çıktısıyla |

Üçü de aynı hesap koduna (`KirisDone-port/src/KirisDone.Core`) dayanır. MCP sunucusunun çıktısı,
aynı modelde eklentinin çıktısıyla birebir aynıdır (32 çıktı dosyasında sıfır fark ile sınandı).

### MCP araçları

| araç | ne yapar |
|---|---|
| `etabs_durum` | ETABS'a bağlanır; model, analiz/tasarım durumu, kombinasyonlar ve ayarlar |
| `kombinasyonlari_listele` | Modeldeki yük kombinasyonları |
| `kiris_done_uret` | Done üretir; Excel, DXF ve CSV çıktılarını yazar ve özet döner |
| `kiris_sorgula` | Tek bir kirişin donatısı, bayrakları, kesme ve kapasite kesmesi |
| `bayraklari_listele` | Uyarılı kirişler, önem sırasına göre |

Sunucu **yalnız okur**. ETABS'ı kendisi başlatmaz, analiz ve tasarım yapmaz, modeli değiştirmez.
Analiz ve betonarme tasarım ETABS'ta önceden yapılmış olmalıdır. Ayrıntılar
[`mcp/KirisDone.Mcp/OKU-BENI.md`](mcp/KirisDone.Mcp/OKU-BENI.md) dosyasında.

### Ne hesaplar

- **Boyuna donatı:** montaj, alt, sol/sağ mesnet ilavesi ve gövde donatısı için adet × çap. Komşu
  kirişlerin ortak mesnedinde ilave ortaklaştırılır. ρmin ve ρmax TBDY 7.4.2'den alınır.
- **Kesme ve çiroz:** TBDY 7.4.5 (Vc = 0 kuralı, kesme üst sınırı), kapasite kesmesi kontrolü;
  sarılma bölgesi mesnet yüzünden 2h.
- **Burulma:** ETABS'ın verdiği burulma boyuna payı montaj ve alt donatıya eklenir, enine payı bayraklanır.
- **Yönetmelik profili:** TS 500 / TBDY 2018 (varsayılan) ya da ACI 318-19.
- **Çıktılar:** `done-listesi.xlsx`, `kiris done ciktilari.xlsx`, kat kat DONE planı ve kiriş açılımı
  DXF'leri, kirdet CSV'leri.
- Belirsiz ya da yönetmeliği zorlayan her durumda sessizce karar vermez, **bayrak koyar**.

### Derleme ve kurulum

Gerekenler: Windows, .NET 8 SDK, ETABS 23 (eklenti ve MCP için). `CSiAPIv1.dll` ETABS kurulumundan
referans alınır; depoya konmaz, çıktıya da kopyalanmaz. Hiçbir NuGet paketi kullanılmaz.

```
dotnet build mcp\KirisDone.Mcp -c Release                     # MCP sunucusu
dotnet build KirisDone-port\src\KirisDonePlugin -c Release    # ETABS eklentisi (GUNCELLE.cmd kurar)
dotnet build KirisDone-port\src\KirisDone.App -c Release      # bağımsız program
```

Derleme çıktısı `%LOCALAPPDATA%\KirisDone-derleme\` altına gider. MCP sunucusunu Claude Code'a kaydetmek için:

```
claude mcp add kirisdone --scope user -- "%LOCALAPPDATA%\KirisDone-derleme\KirisDone.Mcp\bin\Release\net8.0-windows\KirisDoneMcp.exe"
```

ETABS başka bir klasördeyse derlemede `-p:EtabsPath="..."`, çalışırken `KIRISDONE_ETABS_KLASORU`
ortam değişkeni verilir. Sınamalar `KirisDone-port/tests` altındadır. Gerçek proje verisi depoda
yoktur; `GercekModel`, `OkumaSinama` ve `CiktiCakistirma` sınamaları kendi ETABS çıktınızı ister.

### Gizlilik

Program ağa bağlanmaz: internete çıkmaz, port açmaz, veri göndermez. MCP sunucusu istemciyle aynı
bilgisayarda stdin/stdout üzerinden konuşur ve yalnız o bilgisayardaki ETABS'a bağlanır.

### Nasıl yapıldı

Program yapay zekâ (Anthropic Claude) ile birlikte yazıldı. Mühendislik kuralları, kabuller ve
kararlar bir inşaat mühendisinden; kodun büyük kısmı yapay zekâdan. Sentetik bir ETABS projesi,
bağımsız bir doğrulayıcı ve gerçek modellerle sınandı; yine de hata içerebilir.

### Sorumluluk reddi

KirisDone yalnızca bir bilgisayar programıdır, mühendislik hizmeti değildir. Çıktılar öneridir ve
hata içerebilir. **Kontrol etme, tasarım ve imza sorumluluğu tamamen programı kullanarak projeyi
tasarlayan mühendise aittir.** Program "olduğu gibi" sunulur. Yazar, programın kullanımından ya da
çıktılarına dayanılarak verilen kararlardan doğabilecek doğrudan veya dolaylı hiçbir zarardan
sorumlu tutulamaz. Tam metin: [SORUMLULUK-REDDI.md](SORUMLULUK-REDDI.md).

---

## English

An optimization program that assists you while you optimize beam reinforcement, checking both the
AI and the ETABS outputs without ever taking off its TBDY glasses. It is one of the first, still
primitive products of a developing AI. Preferences that were once built in Excel have been
redeveloped with the power and foresight of AI. The MCP server and scripts, made with vibe coding,
are reinforced by earlier Excel work and engineering preferences. These are, I think, the first steps!

### Purpose

A publicly available **MCP server** that produces reinforced-concrete beam reinforcement schedules
according to the Turkish codes **TBDY 2018** and **TS 500**. An AI client such as Claude has it
generate the beam schedule from the model open in ETABS and query the results beam by beam. The same
calculation is also available as an ETABS plugin and as a standalone program. The interface and the
outputs are in Turkish.

The server is **read-only**: it does not start ETABS, run the analysis or the design, or modify the
model. Analysis and concrete design must already have been run in ETABS. On the same model the MCP
output is identical to the plugin's (tested: zero differences across 32 output files).

Build with the .NET 8 SDK on Windows (commands above). ETABS 23 is needed for the plugin and the MCP
server; `CSiAPIv1.dll` is referenced from the ETABS installation and is neither included nor copied.
No NuGet packages are used. The program makes no network connections. No real project data is included.

**License:** [PolyForm Noncommercial 1.0.0](LICENSE.md). Noncommercial use is free; **commercial use
requires a separate written license from the author**, mgocer@gocerm.com, see
[COMMERCIAL.md](COMMERCIAL.md).

### Disclaimer

KirisDone is only a computer program, not an engineering service. Its outputs are proposals and may
contain errors. **The responsibility for checking, design and signature lies entirely with the
engineer who designs the project using the program.** The program is provided "as is". The author
cannot be held liable for any direct or indirect damage arising from its use or from decisions based
on its outputs. Full text: [SORUMLULUK-REDDI.md](SORUMLULUK-REDDI.md#english).

