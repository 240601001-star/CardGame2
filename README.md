# CardGame2
Kamera ve OpenCV ile fiziksel kartları gerçek zamanlı tanıyan etkileşimli kart oyunu

## Nasıl oynanır

Başlamadan önce her oyuncu için [docs/hizli-basvuru.html](docs/hizli-basvuru.html) sayfasını yazdırın: mana ve yetenek kartlarda basılı değildir.

### Üçe üç (3 kart, uzaktan da oynanır)
1. İki oyuncu da toplam gücü en fazla 12 olan 3 kart seçer (kameraya göstererek; istersen **LİSTEDEN SEÇ**). Takımlar birlikte açılır.
2. Sırası gelen, yaşayan her kartına bir emir verir: **SALDIR** (hedef seç), **SAVUN** (rakibin turunda yarım hasar + karşılık) veya **ODAKLAN** (sonraki saldırı 2,5 kat; vurulursa bozulur).
3. **EMİRLERİ UYGULA** ile sıra karşıya geçer. Üç kartı da düşen kaybeder. Kartın üstüne gelince yeteneği yazar.

Emirler kartla da verilir: kartını kameraya **dik** tutarsan saldırır, **yan** çevirirsen savunur, **ters** çevirirsen odaklanır. Düğmeler de çalışır.

Uzaktan oynamak için biri **ODA AÇ** der, çıkan kodu gönderir; diğeri **KODLA KATIL** ile girer. Bağlantı Unity Relay üzerinden şifreli kurulur; bunun için projenin Unity Cloud panelinde Relay'in açık olması gerekir. Karşı tarafa kart numaraları ve emirler gider. Kamera görüntün yalnızca maç içinde **GÖRÜNTÜMÜ PAYLAŞ** dersen gider; başta kapalıdır, takım seçerken gönderilmez ve oda kapanınca yeniden kapanır. Rakibin görüntüsüne dokununca büyür. İki cihaz da her hamleyi kendi kurallarıyla denetler; ikisinde de oyunun aynı sürümü olmalıdır.

### Çoklu kart (20'şer kartlık deste)
1. Desteleri bir kez kaydedin (kartları toplu göstermek yeterli), sonra karıştırın. Herkes 4 kart çeker.
2. Turunda 1 kart çek. **Okutmana gerek yok**, kart elinde gizli kalır.
3. Kartını kameraya göster: seçilir. **1 saniye tutmaya devam et: oynanır.**
4. Saldırmak için masadaki hazır kartını göster, kaldır, sonra **rakip kartı göster**. Kahramana saldırmak için kendi kartını 1,5 saniye tut.
5. Turu bitir: düğme veya `T`. Yanlış okuma ya da hamle: GERİ AL veya `Z`. Kurallar, savaş günlüğü, kullanılmış kartlar, kamera ve yeni maç sağ üstteki **MENÜ** içindedir.

Deste kaydı ekranındaki **EL** düğmesi eski akışa döner: her çekilen kart okutulur, el ekranda görünür, ekran elden ele geçer.

### 1v1 düello
50 kartı karıştırın, herkes 5 kart çeksin. Her raund kartını okut, gizlice taktik seç. Taktiği kazanan **%50 fazla hasar** verir ve **ilk vuruşu** yapar; ilk vuruş öldürürse karşılık gelmez. İki kart aynı anda düşerse taktiği kazanan alır. 3 raund kazanan maçı alır.

## Playtest

Biten her fiziksel çoklu kart maçı süre, tur, geri alma ve reddedilen tarama sayısıyla Unity'nin `persistentDataPath` klasöründeki `playtest-log.csv` dosyasına yazılır (yalnızca yerelde). İlk maçlarda şunlara bakın:

- Reddedilen tarama çoksa: ışık, kamera açısı veya kart zemini sorunlu.
- Geri alma çoksa: `MultiCardTable` içindeki `PlayHoldSeconds` / `HeroHoldSeconds` kısa kalıyor.
- Maç uzun geliyorsa: `MultiCardRules.HeroHealth` değerini düşürün.
