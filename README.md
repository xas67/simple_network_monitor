# Ağ İzleyicisi (Simple Network Monitor)

Windows 11 için Wireshark'tan daha basit bir ağ izleyicisi.

- Bilgisayara **giren ve çıkan tüm TCP bağlantılarını** ve dinleyen TCP/UDP portlarını, hangi programın açtığıyla birlikte canlı gösterir.
- IP adreslerinin **hangi firmaya ait olduğunu** bulur ve satırları firmaya göre **renklendirir** (Google mavi, Amazon turuncu vb.). Renkler değiştirilebilir.
- İstenen **IP adresini veya aralığını engeller** (Windows Defender Güvenlik Duvarı kuralı olarak). Süreli engelleme (15 dk, 1 saat, 1 gün, 1 hafta) desteklenir.
- Tüm veriler (kurallar, firma renkleri, ayarlar) **ilk sürümden itibaren içe/dışa aktarılabilir**. Veri dosyaları sürüm numaralıdır; ileriki sürümler eski dosyaları otomatik yükseltir.
- Verilerin tutulacağı klasör **Ayarlar'dan seçilebilir**. Varsayılan: `Belgeler\NetMonitor`.
- Bağlantı geçmişi CSV olarak (Excel'de açılabilir) dışa aktarılabilir.

## Çalıştırma

### Hazır .exe (en kolayı)
GitHub'da **Actions → Derle ve test et** altındaki son başarılı çalışmadan `NetMonitor-win-x64` dosyasını indirin.
İçindeki `NetMonitor.exe` kurulum gerektirmez. Açılırken yönetici izni ister (engelleme için gerekli).

### Kaynaktan derleme
1. [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0) kurun.
2. **Yönetici olarak** bir PowerShell/Terminal açın ve depo klasöründe:

```powershell
dotnet run --project src/NetMonitor.App
```

Tek dosyalık .exe üretmek için:

```powershell
dotnet publish src/NetMonitor.App -c Release -r win-x64 --self-contained true `
  -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true `
  -p:EnableCompressionInSingleFile=true -o publish
```

Testler: `dotnet test`

## Kullanım

| Sekme | Ne yapar |
|---|---|
| **Bağlantılar** | Canlı bağlantı listesi. Satıra sağ tıklayıp adresi, /24 alt ağını veya firmanın aralığını engelleyebilirsiniz. Üstteki kutuyla program, IP, port, firma veya ASN'e göre filtrelenir. |
| **Engellenenler** | Elle IP/aralık ekleme (`1.2.3.4`, `1.2.3.0/24`, `1.2.3.10-1.2.3.50`, IPv6 de olur), kuralı açıp kapatma, silme. |
| **Firmalar ve Renkler** | Firma renkleri, AS adı eşleşme kelimeleri ve kendi tanımladığınız aralıklar. Tam firma bilgisi için **ASN veritabanını indir** düğmesine basın (iptoasn.com, ücretsiz, çevrimdışı çalışır). İndirmeden önce yalnızca yaklaşık 40 iyi bilinen aralık tanınır. |
| **Ayarlar** | Veri klasörü, içe/dışa aktarma, yenileme aralığı vb. |

### Veri klasörü
```
Belgeler\NetMonitor\
  settings.json        genel ayarlar
  block-rules.json     engelleme kuralları
  companies.json       firma renkleri ve kendi aralıklarınız
  ipdb\                ASN veritabanı
  Backups\             otomatik yedekler (içe aktarma öncesi, sürüm yükseltme öncesi, bozuk dosyalar)
```
Her dosya şu zarfla saklanır: `{ "format": "NetMonitor", "section": "...", "schemaVersion": 1, "data": { ... } }`.
Veri klasörünün yeri `%APPDATA%\NetMonitor\location.json` içinde tutulur.

Dışa aktarma `.nmbackup` dosyası üretir (içinde `manifest.json` ve her bölümün JSON'u olan bir zip). İçe aktarırken "birleştir" veya "yerine koy" seçilebilir; işlemden önce mevcut verinin otomatik yedeği alınır.

## Mimari (modüler)

```
src/
  NetMonitor.Core              Modeller, arayüzler, IP aralığı ayrıştırma, servisler
                               (engelleme listesi, bağlantı izleyici, ayarlar). Platformdan bağımsız.
  NetMonitor.Storage           JSON depolama, şema göçleri, içe/dışa aktarma (.nmbackup)
  NetMonitor.IpInfo            IP → firma/ASN çözümleme, renk eşleme, ASN veritabanı indirme
  NetMonitor.Platform.Windows  IP Helper API ile bağlantı listesi, netsh ile güvenlik duvarı
  NetMonitor.App               WPF arayüzü (MVVM)
tests/NetMonitor.Tests         Birim testleri (Linux/Windows'ta çalışır)
```

Her proje bir **modül** (`INetMonitorModule`) sunar ve kendi servislerini kaydeder. Uygulamanın hangi modüllerden oluştuğu tek bir yerde listelenir: `src/NetMonitor.App/Modules.cs`.

**Yeni özellik eklemek:**
1. Yeni bir modül sınıfı yazın (`ConfigureServices` içinde servislerinizi kaydedin).
2. Kalıcı verisi varsa bir `DataSection<T>` tanımlayıp `services.AddDataSection<...>()` ile kaydedin. Depolama, yedekleme ve içe/dışa aktarma onu otomatik tanır.
3. Modülü `ModuleCatalog`'a ekleyin.

**Veri yapısını değiştirmek:** Bölümün `CurrentVersion` değerini artırın ve `Migrations` listesine eski sürümden yenisine çeviren bir `DataMigration` ekleyin. Eski dosyalar ve eski yedekler açılırken otomatik yükseltilir; yükseltmeden önce orijinal dosya `Backups\migrations` altına kopyalanır.

**Başka bir izleme yöntemi** (ör. bayt sayımı için ETW veya paket içeriği için Npcap): `IConnectionProvider` arayüzünü uygulayan yeni bir sınıf yazıp `WindowsPlatformModule` içindeki kaydı değiştirmek yeterli.

## Bilinen sınırlar (v1)
- UDP bağlantısız olduğu için Windows yalnızca yerel portu verir; UDP'de uzak adres görünmez. (İleride ETW ile eklenebilir.)
- Bağlantı başına veri miktarı (bayt) henüz gösterilmiyor.
- Engelleme kuralları Windows Güvenlik Duvarı'nda kalıcıdır; program kapalıyken de geçerlidir. Süreli kuralların süresi program açıldığında/açıkken kontrol edilir.
- Kurallar Güvenlik Duvarı'nda `NetMonitor_Block_...` adıyla, `NetMonitor` grubunda görünür.
