# Arcane Duel

Elindeki gerçek kartları telefon ya da bilgisayar kamerasıyla okuyan, Türkçe bir kart oyunu. 50 kart ve üç oyun modu var; Üçe Üç modu internet üzerinden de oynanır.

Unity 6 ile yazıldı. Kartlar kendi görsellerinden tanınır, üzerlerinde kare kod gerekmez. Tanıma cihazın içinde çalışır.

<img src="Assets/CardFaces/00_ArcaneDuel.png" alt="Kızıl Öfke kartı" width="220">

## İçindekiler
- [Oyun modları](#oyun-modları)
- [Başlarken](#başlarken)
- [Kartları kameraya gösterme](#kartları-kameraya-gösterme)
- [Üçe Üç](#üçe-üç)
- [Uzaktan oynama](#uzaktan-oynama)
- [Çoklu Kart](#çoklu-kart)
- [1v1 düello](#1v1-düello)
- [Yetenekler](#yetenekler)
- [Geliştirme](#geliştirme)

## Oyun modları

| Mod | Kart | Kısaca | Kime karşı |
|---|---|---|---|
| **Üçe Üç** | Kişi başı 3 | Her kartına emir ver, hedefini seç | Aynı cihazda, bilgisayara karşı, uzaktan |
| **Çoklu Kart** | Kişi başı 20 | Mana, masa savaşı, kahraman canı | Aynı masada |
| **1v1 düello** | 50 kart ortak | Tek kart, gizli taktik, beş raund | Aynı masada |

## Başlarken

**Gerekenler**
- Unity **6000.6.4f1**
- Kamera (webcam ya da telefon)
- Basılı kartlar. Görseller [Assets/CardFaces](Assets/CardFaces) klasöründedir.
- Android için: Unity Hub'dan Android Build Support, SDK & NDK Tools ve OpenJDK. Telefonda Android 8.0 veya üstü, 64 bit (ARM64).

**Bilgisayarda**
1. Depoyu indir ve klasörü Unity Hub'dan aç.
2. `Assets/Scenes/MainMenu.unity` sahnesini aç, **Play**'e bas.
3. Kamera izni istenirse ver.

**Telefonda**
1. Unity'de **Arcane Duel > Android > Fiziksel test APK oluştur** menüsünü seç.
2. Oluşan APK'yı telefona kur. Oyun yatay ekranda çalışır.

**Oynamadan önce** her oyuncu için [hızlı başvuru sayfasını](docs/hizli-basvuru.html) yazdır (A4, tek sayfa). Mana ve yetenek kartların üzerinde yazmaz.

## Kartları kameraya gösterme

- Kartın tamamı görünsün. Kenarlarından tut, resmi parmağınla kapatma.
- En sık sorun parlamadır. Parlak kartı ya da ışığı biraz eğ.
- Kart yan ya da ters dursa da okunur.
- Kamera seçimi ve aynalama: **AYARLAR > KAMERA AYARLARI**.

## Üçe Üç

1. İki oyuncu da toplam gücü en fazla **12** olan 3 kart seçer. Kartı kameraya göster ya da **LİSTEDEN SEÇ**.
2. Sırası gelen, yaşayan her kartına bir emir verir.
3. **EMİRLERİ UYGULA** ile sıra karşıya geçer. Üç kartı da düşen kaybeder.

| Emir | Kartı tutuş | Etkisi |
|---|---|---|
| **SALDIR** | Dik | Ekrandan seçtiğin rakip karta ATK kadar vurur |
| **SAVUN** | Yan | Rakibin turunda yarım hasar alır, vurana ATK'sının yarısıyla karşılık verir. Üst üste iki tur yapılamaz |
| **ODAKLAN** | Ters | Bu tur vurmaz. Sonraki saldırısı 2,5 kat vurur ve savunmayı deler. O zamana kadar hasar alırsa bozulur |

Emirler düğmelerle de verilir. Kartın üstüne gelince yeteneği yazar.

- İlk turda saldırılar yarım güçtedir. İkinci oyuncunun en az canlı kartı bariyerle başlar.
- 17. turdan itibaren bütün kartlar her tur can kaybeder, maç uzamaz.

## Uzaktan oynama

1. Biri Üçe Üç'te **ODA AÇ** der ve çıkan kodu arkadaşına gönderir.
2. Diğeri **KODLA KATIL** ile kodu girer.
3. İkisi de takımını seçer. Takımlar aynı anda açılır.

İki cihazda da oyunun **aynı sürümü** olmalıdır.

**Kamera paylaşımı.** Maçta **GÖRÜNTÜMÜ PAYLAŞ** dersen rakibin kameranı görür. Rakibin görüntüsüne dokununca büyür. Ses gönderilmez.

**Gizlilik ve güvenlik**
- Kamera paylaşımı başta kapalıdır ve oda kapanınca yeniden kapanır.
- Takım seçerken görüntü gönderilmez, kartların belli olmaz.
- Paylaşım kapalıyken karşıya yalnızca kart numaraları ve emirler gider.
- Bağlantı Unity Relay üzerinden şifreli kurulur. İki cihaz da her hamleyi kendi kurallarıyla denetler.

**Kendi kopyanı kuruyorsan** projeyi kendi Unity Cloud projene bağla ve panelden Relay'i aç. Yoksa oda açılamaz.

## Çoklu Kart

1. Desteleri bir kez kaydet, kartları toplu göstermek yeterli. Sonra karıştırın. Herkes 4 kart çeker.
2. Turunda 1 kart çek. Okutman gerekmez, kart elinde gizli kalır.
3. Kartını kameraya göster: seçilir. **1 saniye** tutmaya devam et: oynanır.
4. Saldırmak için masadaki hazır kartını göster, kaldır, sonra rakip kartı göster. Kahramana saldırmak için kendi kartını **1,5 saniye** tut.
5. Turu düğmeyle ya da `T` ile bitir. Yanlış hamleyi **GERİ AL** ya da `Z` ile geri al.

Kahramanın canı **300**'dür. Mana ilk oyuncuda 4, ikincide 5 ile başlar, en fazla 10 olur. Kurallar, savaş günlüğü ve kullanılmış kartlar sağ üstteki **MENÜ** içindedir.

Deste kaydındaki **EL** düğmesi diğer akışa geçirir: çekilen her kart okutulur ve el ekranda görünür.

## 1v1 düello

1. 50 kartı karıştırın, herkes 5 kart çeksin.
2. Her raund kartını okut, gizlice taktik seç.
3. 3 raund kazanan maçı alır. En fazla 5 raund oynanır.

**Saldırı > Odak > Savunma > Saldırı**

Taktiği kazanan **%50 fazla hasar** verir ve **ilk vuruşu** yapar. İlk vuruş öldürürse karşılık gelmez. İki kart aynı anda düşerse raundu taktiği kazanan alır.

## Yetenekler

Her kartın bir yeteneği vardır. Etkisi moda göre değişir.

| Yetenek | Üçe Üç | Çoklu Kart | 1v1 düello |
|---|---|---|---|
| **KALKAN** | Savunurken rakip önce ona saldırmak zorunda | Rakip önce ona saldırmak zorunda | Aldığı hasar %15 azalır |
| **HÜCUM** | Maçtaki ilk saldırısı iki kat | Oynandığı tur saldırır | İlk çarpışmada %10 fazla hasar |
| **CAN ÇALMA** | Verdiği hasarın %75'i kadar can kazanır | Verdiği hasarın yarısı kadar kahramanını iyileştirir | Verdiği hasarın %30'u kadar can kazanır |
| **BARİYER** | Aldığı ilk vuruşu yok sayar | Aldığı ilk vuruşu yok sayar | Aldığı ilk vuruşu yok sayar |
| **ZEHİR** | Vurduğu kart, sırası gelince 30 can kaybeder | Kartlara 15 ek hasar | Her vuruşta 10 ek hasar |

Bütün kartların listesi oyunda **KART KOLEKSİYONU**'nda ve [hızlı başvuru sayfasındadır](docs/hizli-basvuru.html).

## Geliştirme

### Klasörler

| Yol | İçinde ne var |
|---|---|
| `Assets/Scripts/Core` | Oyun kuralları, bilgisayar rakip, kamera ve kart tanıma |
| `Assets/Scripts/Vision` | Kartın yerini bulan hızlı görüntü işleme (Burst) |
| `Assets/Scripts/Online` | Oda, Relay bağlantısı, kamera görüntüsü gönderimi |
| `Assets/Scripts/UI`, `Assets/UI/Scripts` | Ekranlar ve ortak arayüz parçaları |
| `Assets/Scripts/Data`, `Assets/Resources/Cards` | Kart verileri |
| `Assets/CardFaces` | 50 kartın görselleri |
| `Assets/Editor` | Android derlemesi, kart şablonu üretimi, testler |

### Kart tanıma nasıl çalışır
1. `VisualCardFinder` karede karta benzeyen yerleri bulur.
2. `VisualCardMatcher` bu yerleri 50 kartın şablonuyla karşılaştırır. Emin olmadığı kartı ikinci bir karede doğrular.
3. `VisualCardLocator` bulunan kartı izler, sonraki kareler daha hızlı okunur.
4. `WebCamArucoManager` kamerayı yönetir ve okumayı arka planda yürütür.

Bir kart görselini değiştirirsen **Arcane Duel > Deneysel > Görsel şablonları yenile** menüsünü çalıştır. Yoksa kart yeni hâliyle tanınmaz.

### Testler
Unity'de **Window > General > Test Runner > EditMode > Run All**. Kurallar, bağlantı ve kart tanıma sınanır; kamera gerekmez.

Kamerasız denemek için ana menüde **GELİŞTİRİCİ > HIZLI TEST** ekranını kullan. Telefon düzenini bilgisayarda görmek için **Arcane Duel > Android > Mobil ekran önizlemesini aç-kapat** menüsünü seç.

### Komut satırından APK
```powershell
& "C:\Program Files\Unity\Hub\Editor\6000.6.4f1\Editor\Unity.exe" -batchmode -projectPath . -executeMethod CardGame.Editor.ArcaneAndroidBuild.BuildFromCommandLine -apkOutput ArcaneDuel.apk
```
Önce projeyi Unity'de kapat.

### Denge için playtest kaydı
Biten her fiziksel Çoklu Kart maçı, Unity'nin `persistentDataPath` klasöründeki `playtest-log.csv` dosyasına yazılır. Kayıt yalnızca cihazda kalır.

- Reddedilen tarama çoksa: ışığa, kamera açısına ve zemine bak.
- Geri alma çoksa: `MultiCardTable` içindeki `PlayHoldSeconds` ve `HeroHoldSeconds` sürelerini uzat.
- Maç uzunsa: `MultiCardRules.HeroHealth` değerini düşür.
