# Belge Tarayıcı

Otomatik belge besleyicili (ADF) tarayıcılardan çok sayfalı PDF oluşturan küçük bir Windows uygulaması. C# ve Windows Forms ile yazılmıştır, harici kütüphane kullanmaz.

## Özellikler

- WIA üzerinden tek veya çift yüz tarama (çift yüz, tarayıcı destekliyorsa)
- Renkli, gri tonlu ve siyah-beyaz tarama
- 150–600 dpi çözünürlük; A4, A5, Letter ve Legal sayfa boyutları
- Taranan sayfaları önizleme, silme ve sıralama
- Sayfaları tek tek veya toplu olarak 180° döndürme
- Birden çok PDF dosyasını tek dosyada birleştirme

## İndirme

[BelgeTarayici.exe dosyasını indirin](https://github.com/mahmutdurgun/BelgeTarayici/releases/latest/download/BelgeTarayici.exe) ve çalıştırın. Kurulum gerekmez.

Dosya dijital olarak imzalı olmadığı için Windows ilk açılışta uyarı gösterebilir. İsterseniz programı aşağıdaki adımlarla kaynak koddan kendiniz derleyebilirsiniz.

## Gereksinimler

- 64 bit Windows
- .NET Framework 4.x
- WIA sürücüsü kurulu, belge besleyicili bir tarayıcı

## Derleme

```
derle.cmd
```

Betik, .NET Framework ile gelen `csc.exe` derleyicisini kullanır ve aynı klasörde `BelgeTarayici.exe` dosyasını oluşturur.

## Kullanım

1. `BelgeTarayici.exe` dosyasını çalıştırın ve tarayıcınızı seçin.
2. Kağıtları besleyiciye yerleştirip **TARA** düğmesine basın.
3. Gerekirse sayfaları silin veya sıralayın.
4. **PDF Oluştur** düğmesine basın.

Var olan dosyaları birleştirmek için **PDF Birleştir…** düğmesini kullanın.

## Lisans

[MIT](LICENSE)
