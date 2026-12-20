<p align="center"><img src="docs/icon.png" width="96" alt=""></p>
<h1 align="center">Araton</h1>
<p align="center">Monster laptop klavyen için bütün renkler, bütün ara tonlar ve 19 efekt.<br><a href="README.en.md">English</a></p>

![Araton penceresi: canlı klavye görünümü ve efektler](docs/efekt.png)

Control Center'da yalnızca belirli renkler ve belirli parlaklık adımları var, efektler ya yok ya da kısıtlı. Araton aynı klavyeyi doğrudan ve sürekli yönetir. İstediğin rengi seçersin, renkler atlamadan birbirine geçer.

## Kurulum

1. [Son sürümden](https://github.com/Kaanahmet070/araton/releases/latest) **Araton-Setup** dosyasını indir ve aç.
2. Windows "bilgisayarınızı korudu" derse **Ek bilgi**'ye, sonra **Yine de çalıştır**'a bas. Program ücretli bir imza taşımadığı için bu uyarı çıkar. Kaynak kodun tamamı burada.
3. İlk açılışta klavyene test renkleri gönderilir. Gördüğünü seç, hazırsın.

Windows 10 (1903 ve sonrası) ya da Windows 11, 64 bit. Yönetici izni gerekmez. Monster'ın **Control Center**'ı kurulu olmalı, çünkü Araton klavyeye onun sürücüsüyle ulaşır. Kurmadan denemek istersen aynı sayfadaki **portable** zip'i kullan.

## Neler yapar

- **Her renk.** Renk alanından, RGB kaydırıcılarından ya da renk kodundan seç, beğendiklerini kaydet.
- **Doğru ara tonlar.** LED'ler renkleri ekrandan farklı gösterir. Araton bunu düzeltir; klavyene göre ince ayar da yapabilirsin.
- **%5 ile %100 arasında kesintisiz parlaklık.**
- **19 efekt.** Geçiş, Nefes, Gökkuşağı, Kuzey ışıkları, Okyanus, Gün batımı, Şömine, Dalga, Kalp atışı, Yağmur, Fırtına, Tarama, Parti, Dokunuş, Müzik, Ekran, İşlemci, Pil ve Günün saati. Çoğunun hızını, birçoğunun renklerini değiştirebilirsin.
- **Efektin önizlemesi.** Her karttaki şerit, ışığın önümüzdeki 12 saniyede nasıl değişeceğini gösterir.
- **Saatin yanında çalışır.** Windows ile açılır, bilgisayarı kullanmadığında ışığı söndürebilir.

| Renk | Ayarlar |
|---|---|
| ![Renk sayfası](docs/renk.png) | ![Ayarlar sayfası](docs/ayarlar.png) |

<a name="modeller"></a>
## Hangi modellerde çalışır

Monster, laptoplarını farklı üreticilere yaptırır. Araton, **Clevo** tabanlı ve tek bölgeli ya da üç bölgeli RGB klavyeli modeller içindir. Bugüne kadar gerçek cihazda yalnızca **Tulpar T7 V24.1** denendi. Diğerleri aynı altyapıyı kullandığı için çalışması beklenir.

| Durum | Modeller |
|---|---|
| Denendi | Tulpar T7 V24.1 |
| Çalışması beklenir | Abra A5 V16.5, V16.6, V17.2–17.4, V21.x ve V22.x'in bir bölümü; Abra A7 V12.5–13.3, V15.x, V16.2; Tulpar T5 V22.1, V23.x; Tulpar T6 V2.x–3.x |
| Desteklenmez (Tongfang) | Abra A5 V15, V18–20; Abra A7 V11, V14; Tulpar T5 ve T7 V19–21; Tulpar T6 V1.x |
| Desteklenmez (tuş başına ya da 4 bölge RGB) | Tulpar T7 V25.1, V26.x; Semruk S6, S7 V9.x, S8 |
| Desteklenmez (beyaz ışık) | Huma, Markut'un çoğu |

Liste, herkese açık donanım kayıtlarından ve Monster'ın destek sayfalarından derlendi; hatalı olabilir. Emin olamıyorsan kur ve bak: Clevo donanımı yoksa Araton bunu söyler ve hiçbir komut göndermez. Donanım Clevo ama klavye beyaz ışıklı ya da tuş başına RGB ise bunu kendisi anlayamaz; ilk açılıştaki testte **Beyaz ya da hiçbiri** seçeneğini işaretle.

Sende çalıştı mı, çalışmadı mı? [Modelini bildir](https://github.com/Kaanahmet070/araton/issues/new?template=model.yml), listeyi birlikte büyütelim. Gereken bilgiyi **Ayarlar > Bilgisayar bilgilerini kopyala** düğmesi hazırlar.

## Güvenli mi

- Araton yalnızca klavye ışığı komutları gönderir. Fan, güç ve diğer ayarlara dokunan bir komut kodda yoktur ve [testler](tests/Program.cs) bunu denetler.
- İnternete bağlanmaz, veri toplamaz. Yalnızca Glimt ile konuşmak için bilgisayarın içinden erişilebilen bir bağlantı noktası (127.0.0.1, UDP 47825) açar.
- Dokunuş efekti hangi tuşa bastığını okumaz, yalnızca bilgisayarın kullanıldığını görür. Müzik yalnızca ses şiddetine bakar. Ekran efekti görüntüyü anında renge çevirir ve saklamaz.
- Efekt açıkken Araton'u kapatırsan klavye Control Center'daki rengine döner. Düz renk seçiliyse o renk kalır.
- Efektler saniyede en çok üç kez parlayıp söner. Müzik ve Ekran gibi canlı efektlerde bunu ayrı bir sınırlayıcı sağlar.

## Sık sorulanlar

**Control Center'da renk seçince birkaç saniye sonra geri dönüyor.** Araton açıkken rengi o yönetir. Control Center'ı kullanmak için Araton'u saatin yanındaki simgesinden kapat.

**Işık hiç yanmıyor.** Fn tuşlarıyla klavye ışığının açık olduğuna bak, sonra **Ayarlar > Klavyeyi dene**'yi kullan.

**Beyaz mavimsi, turuncu sarımsı duruyor.** **Ayarlar > Renk ayarı**'ndan maviyi ya da yeşili azalt.

**Nasıl kaldırırım?** Windows Ayarlar > Uygulamalar > Araton.

## Geliştirmek istersen

.NET SDK 8 ya da üstüyle:

```powershell
powershell -ExecutionPolicy Bypass -File build.ps1
```

Derler, testleri çalıştırır, kurulum dosyasını `dist` klasörüne koyar. `Araton.exe --demo` klavye olmadan çalışır. Yeni efekt eklemek için [Effects.cs](src/Araton/Effects.cs) içine bir işlev ve bir satır yeter.

Komutların anlamı için [tuxedo-drivers](https://github.com/tuxedocomputers/tuxedo-drivers) projesinin belgelerinden yararlanıldı. Claude bildirimlerini ve odandaki diğer ışıkları da yönetmek istersen: [Glimt](https://github.com/Kaanahmet070/glimt). İkisi aynı anda kurulu olabilir; klavyeyi o sırada biri yönetir.

[MIT lisansı](LICENSE). Araton bağımsız bir projedir; Monster Notebook ve Clevo ile bağlantısı yoktur. Marka adları sahiplerine aittir.
