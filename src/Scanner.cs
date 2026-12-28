using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;
using System.Text;
using System.Threading;
using System.Runtime.InteropServices;

namespace BelgeTarayici
{
    public enum TaraModu { OnYuz = 0, CiftYuz = 1, ArkaYuz = 2 }

    public enum RenkModu { Renkli = 1, Gri = 2, SiyahBeyaz = 4 }

    public sealed class Cihaz
    {
        public string DeviceId;
        public string Ad;
        public int Tur;      // 1 = scanner
        public override string ToString() { return Ad; }
    }

    public sealed class TaramaAyarlari
    {
        public string CihazId;
        public TaraModu Mod = TaraModu.CiftYuz;
        public RenkModu Renk = RenkModu.Renkli;
        public int Dpi = 300;
        public int SayfaGenislikPx;    // 0 = sürücü kararına bırak
        public int SayfaYukseklikPx;
        public int JpegKalite = 82;
        public string GeciciKlasor;
    }

    public sealed class SayfaBilgi
    {
        public string DosyaYolu;
        public int Genislik;
        public int Yukseklik;
        public int Dpi = 300;
        public int Bilesen = 3;         // 1 = gri, 3 = renk
        public bool Ikili = false;      // 1-bit siyah-beyaz
        public double SayfaGenislikPt = 595.276;   // A4
        public double SayfaYukseklikPt = 841.89;
        public int Donme = 0;           // 0 / 180
    }

    public sealed class TaramaOlayi : EventArgs
    {
        public int SayfaNo;
        public string DosyaYolu;
        public string Mesaj;
        public bool Bitti;
        public bool Iptal;
    }

    /// <summary>WIA (Windows Image Acquisition) otomasyon katmanı üzerinden ADF tarama.</summary>
    public sealed class WiaTarayici : IDisposable
    {
        // WIA biçim tanımlayıcıları
        const string FMT_JPEG = "{B96B3CAE-0728-11D3-9D7B-0000F81EF32E}";
        const string FMT_PNG   = "{B96B3CAF-0728-11D3-9D7B-0000F81EF32E}";

        // Belge besleme seçim bayrakları (bu sürücünün kabul ettiği değerler: 0,1,4,5,8,9,12,13)
        const int DHS_FEEDER = 1;
        const int DHS_DUPLEX = 4;
        const int DHS_FRONT_FIRST = 8;
        const int DHS_FEEDER_DUPLEX_FRONT_FIRST = DHS_FEEDER | DHS_DUPLEX | DHS_FRONT_FIRST; // 13

        const int WIA_ERROR_NO_DOCUMENT = unchecked((int)0x80210003);

        object _dm, _dev, _item;
        readonly List<IDisposable> _serbest = new List<IDisposable>();

        public bool Baglandi { get { return _item != null; } }

        public string CihazAdi
        {
            get { return _dev == null ? "" : MetinAl(_dev, "Name"); }
        }

        public static List<Cihaz> Cihazlari()
        {
            var liste = new List<Cihaz>();
            object dm = YeniYonetici();
            try
            {
                dynamic d = dm;
                int adet = Convert.ToInt32(d.DeviceInfos.Count);
                for (int i = 1; i <= adet; i++)
                {
                    dynamic di = d.DeviceInfos.Item(i);
                    Cihaz c = new Cihaz();
                    try { c.DeviceId = Convert.ToString(di.DeviceID); } catch { continue; }
                    try { c.Ad = Convert.ToString(di.Properties.Item("Name").Value); } catch { c.Ad = c.DeviceId; }
                    try { c.Tur = Convert.ToInt32(di.Type); } catch { c.Tur = 0; }
                    liste.Add(c);
                }
            }
            finally { SerbestBirak(dm); }
            return liste;
        }

        static void SerbestBirak(object o)
        {
            try { if (o != null) Marshal.ReleaseComObject(o); } catch { }
        }

        static object YeniYonetici()
        {
            Type t = Type.GetTypeFromProgID("WIA.DeviceManager");
            if (t == null) throw new InvalidOperationException("WIA servisine erişilemiyor.");
            return Activator.CreateInstance(t);
        }

        public void Baglan(string deviceId)
        {
            Kapat();
            object dm = YeniYonetici();
            dynamic d = dm;
            object dev = null;
            int adet = Convert.ToInt32(d.DeviceInfos.Count);
            for (int i = 1; i <= adet; i++)
            {
                dynamic di = d.DeviceInfos.Item(i);
                string id;
                try { id = Convert.ToString(di.DeviceID); } catch { continue; }
                if (!string.Equals(id, deviceId, StringComparison.OrdinalIgnoreCase)) continue;
                dev = di.Connect();
                break;
            }
            if (dev == null)
                throw new InvalidOperationException("Tarayıcıya bağlanılamadı. Cihaz kapalı olabilir veya WIA üzerinden erişilemiyor.");

            _dm = dm; _serbest.Add(new ComSerbestBirak(dm));
            _dev = dev; _serbest.Add(new ComSerbestBirak(dev));

            dynamic dv = dev;
            if (Convert.ToInt32(dv.Items.Count) < 1)
                throw new InvalidOperationException("Tarayıcıda tarama öğesi bulunamadı.");
            _item = dv.Items.Item(1);
            _serbest.Add(new ComSerbestBirak(_item));
        }

        // ---- Cihaz yetenekleri -------------------------------------------------

        public int YetenekBesleyici() { return _dev == null ? 0 : OzelInt(_dev, "Document Handling Capabilities", 0) & DHS_FEEDER; }
        public int YetenekCiftYuz() { return _dev == null ? 0 : OzelInt(_dev, "Document Handling Capabilities", 0) & DHS_DUPLEX; }

        public string DurumMetni()
        {
            if (_dev == null) return "Bağlı değil";
            int s = OzelInt(_dev, "Document Handling Status", 0);
            var parcalar = new List<string>();
            if ((s & 1) != 0) parcalar.Add("besleyici hazır");
            if ((s & 2) != 0) parcalar.Add("besleyici hazır değil");
            if ((s & 4) != 0) parcalar.Add("çift yüz hazır");
            if ((s & 8) != 0) parcalar.Add("çift yüz uygun değil");
            return parcalar.Count == 0 ? "durum: " + s : string.Join(", ", parcalar.ToArray());
        }

        static int OzelInt(object cihaz, string ad, int varsayilan)
        {
            try { return Convert.ToInt32(((dynamic)cihaz).Properties.Item(ad).Value); }
            catch { return varsayilan; }
        }

        static string MetinAl(object cihaz, string ad)
        {
            try { return Convert.ToString(((dynamic)cihaz).Properties.Item(ad).Value); }
            catch { return ""; }
        }

        static void Ayarla(object item, string ad, object deger)
        {
            ((dynamic)item).Properties.Item(ad).Value = deger;
        }

        // ---- Tarama ------------------------------------------------------------

        /// <summary>Ayarları uygular ve besleyicideki tüm sayfaları tarar.</summary>
        public void Tara(TaramaAyarlari a, Action<TaramaOlayi> bildir, CancellationToken iptal)
        {
            if (_item == null) throw new InvalidOperationException("Önce tarayıcıya bağlanın.");

            dynamic item = _item;
            dynamic dev = _dev;

            // Önce çözünürlük, sonra ölçü: sürücü çözünürlük değişince ölçüyü orantılı ölçekliyor.
            Ayarla(item, "Horizontal Resolution", a.Dpi);
            Ayarla(item, "Vertical Resolution", a.Dpi);
            if (a.SayfaGenislikPx > 0) Ayarla(item, "Horizontal Extent", a.SayfaGenislikPx);
            if (a.SayfaYukseklikPx > 0) Ayarla(item, "Vertical Extent", a.SayfaYukseklikPx);
            Ayarla(item, "Current Intent", (int)a.Renk);

            int dhSelect = (a.Mod == TaraModu.OnYuz) ? DHS_FEEDER : DHS_FEEDER_DUPLEX_FRONT_FIRST;
            try { Ayarla(dev, "Document Handling Select", dhSelect); }
            catch (Exception ex) { throw new HataAksiyonu("Belge besleme modu ayarlanamadı: " + ex.Message); }
            Ayarla(dev, "Pages", 0);   // 0 = tüm sayfalar

            if (!string.IsNullOrEmpty(a.GeciciKlasor)) Directory.CreateDirectory(a.GeciciKlasor);

            int no = 0;
            bool iptalEdildi = false;

            while (true)
            {
                if (iptal.IsCancellationRequested) { iptalEdildi = true; break; }

                no++;
                string geciciBmp = Path.Combine(a.GeciciKlasor, string.Format(CultureInfo.InvariantCulture, "ham_{0:0000}.bmp", no));

                dynamic img;
                try
                {
                    img = item.Transfer(FMT_JPEG);
                }
                catch (Exception ex)
                {
                    int hr = HResultAl(ex);
                    if (hr == WIA_ERROR_NO_DOCUMENT || BelgeKalmadi(ex))
                    {
                        if (no == 1)
                            throw new HataAksiyonu("Belge besleyicide kağıt bulunamadı.\r\nKağıtları ADF'e yerleştirip tekrar deneyin.");
                        no--;
                        break;
                    }
                    if (no == 1) throw new HataAksiyonu("Tarama başlatılamadı: " + TemizHata(ex));
                    throw new HataAksiyonu("Sayfa " + no + " alınamadı: " + TemizHata(ex));
                }

                if (img == null) { no--; break; }

                try { img.SaveFile(geciciBmp); }
                catch (Exception ex)
                {
                    no--;
                    if (BelgeKalmadi(ex)) break;
                    throw new HataAksiyonu("Sayfa kaydedilemedi: " + TemizHata(ex));
                }

                SayfaBilgi sb = new SayfaBilgi();
                sb.DosyaYolu = Path.Combine(a.GeciciKlasor, string.Format(CultureInfo.InvariantCulture, "sayfa_{0:0000}", no) + Donusum.Uzanti(a.Renk));
                Donusum.BmpDonustur(geciciBmp, sb.DosyaYolu, a.Renk, a.JpegKalite, sb);
                try { File.Delete(geciciBmp); } catch { }

                if (sb.Dpi != a.Dpi) sb.Dpi = a.Dpi;
                if (bildir != null) bildir(new TaramaOlayi { SayfaNo = no, DosyaYolu = sb.DosyaYolu, Mesaj = "Sayfa " + no });
            }

            if (bildir != null)
                bildir(new TaramaOlayi { Bitti = true, Iptal = iptalEdildi, SayfaNo = no, Mesaj = iptalEdildi ? "İptal edildi" : "Tarama tamamlandı" });
        }

        static bool BelgeKalmadi(Exception ex)
        {
            string m = TemizHata(ex).ToLowerInvariant();
            return m.Contains("no document") || m.Contains("belge kalmad") || m.Contains("no more") || m.Contains("besleyicide belge");
        }

        static int HResultAl(Exception ex)
        {
            Exception e = ex;
            while (e.InnerException != null) e = e.InnerException;
            return e.HResult;
        }

        public static string TemizHata(Exception ex)
        {
            Exception e = ex;
            while (e.InnerException != null) e = e.InnerException;
            return e.Message;
        }

        public void Kapat()
        {
            for (int i = _serbest.Count - 1; i >= 0; i--)
            {
                try { _serbest[i].Dispose(); } catch { }
            }
            _serbest.Clear();
            _item = null; _dev = null; _dm = null;
        }

        // Tanı ve test için: sürücüye tek tek özellik yazar/okur.
        public void AyarlaOlcu(int dpi, int genislikPx, int yukseklikPx)
        {
            Ayarla(_item, "Horizontal Resolution", dpi);
            Ayarla(_item, "Vertical Resolution", dpi);
            if (genislikPx > 0) Ayarla(_item, "Horizontal Extent", genislikPx);
            if (yukseklikPx > 0) Ayarla(_item, "Vertical Extent", yukseklikPx);
        }

        public void AyarlaRenk(RenkModu renk)
        {
            Ayarla(_item, "Current Intent", (int)renk);
        }

        public string Oku(string ad)
        {
            try { return Convert.ToString(((dynamic)_item).Properties.Item(ad).Value); }
            catch { return "?"; }
        }

        public void Dispose() { Kapat(); }

        sealed class ComSerbestBirak : IDisposable
        {
            readonly object _o;
            public ComSerbestBirak(object o) { _o = o; }
            public void Dispose()
            {
                try
                {
                    if (_o != null && Marshal2.ReleaseComObject(_o) == 0) { }
                }
                catch { }
            }
        }

        static class Marshal2
        {
            public static int ReleaseComObject(object o)
            {
                try { return System.Runtime.InteropServices.Marshal.ReleaseComObject(o); }
                catch { return 0; }
            }
        }
    }

    public sealed class HataAksiyonu : Exception
    {
        public HataAksiyonu(string m) : base(m) { }
    }

    // ---- Görüntü dönüşümleri -------------------------------------------------

    public static class Donusum
    {
        public const string IkiliUzanti = ".bt1";
        public static string Uzanti(RenkModu r) { return r == RenkModu.SiyahBeyaz ? IkiliUzanti : ".jpg"; }

        static ImageCodecInfo JpegKodek()
        {
            foreach (ImageCodecInfo c in ImageCodecInfo.GetImageEncoders())
                if (string.Equals(c.MimeType, "image/jpeg", StringComparison.OrdinalIgnoreCase)) return c;
            throw new InvalidOperationException("JPEG kodlayıcı bulunamadı.");
        }

        /// <summary>WIA'nın ürettiği BMP'yi istenen renk kipinde PDF'e gömülebilir hale getirir.</summary>
        public static void BmpDonustur(string bmpYol, string hedefYol, RenkModu renk, int kalite, SayfaBilgi sb)
        {
            using (var kaynak = new Bitmap(bmpYol))
            using (var duz = new Bitmap(kaynak.Width, kaynak.Height, PixelFormat.Format24bppRgb))
            {
                using (Graphics g = Graphics.FromImage(duz))
                {
                    g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.NearestNeighbor;
                    g.DrawImage(kaynak, new Rectangle(0, 0, duz.Width, duz.Height));
                }

                sb.Genislik = duz.Width;
                sb.Yukseklik = duz.Height;

                if (renk == RenkModu.SiyahBeyaz)
                {
                    Ikilestir(duz);
                    IkiliKaydet(duz, hedefYol);
                    sb.Bilesen = 1;
                    sb.Ikili = true;
                    return;
                }

                // GDI+ JPEG kodlayıcısında renk matrisi yok; gri tonlamayı piksel düzeyinde
                // uygulayıp RGB olarak kaydediyoruz (kanallar eşit olduğu için JPEG'de
                // renk farkı oluşmaz ve dosya boyutu pratikte aynı kalır).
                if (renk == RenkModu.Gri) GriYap(duz);

                ImageCodecInfo kodek = JpegKodek();
                var ep = new EncoderParameters(1);
                ep.Param[0] = new EncoderParameter(System.Drawing.Imaging.Encoder.Quality, (long)kalite);
                duz.Save(hedefYol, kodek, ep);
                sb.Bilesen = 3;
            }
        }

        /// <summary>BT.601 luma ile kanalları eşitler.</summary>
        static void GriYap(Bitmap bmp)
        {
            Rectangle r = new Rectangle(0, 0, bmp.Width, bmp.Height);
            BitmapData veri = bmp.LockBits(r, ImageLockMode.ReadWrite, PixelFormat.Format24bppRgb);
            unsafe
            {
                byte* p = (byte*)veri.Scan0;
                int satir = veri.Stride;
                for (int y = 0; y < veri.Height; y++)
                {
                    byte* s = p + y * satir;
                    for (int x = 0; x < bmp.Width; x++)
                    {
                        byte g = (byte)((s[0] * 77 + s[1] * 150 + s[2] * 29) >> 8);
                        s[0] = g; s[1] = g; s[2] = g;
                        s += 3;
                    }
                }
            }
            bmp.UnlockBits(veri);
        }

        static void Ikilestir(Bitmap bmp)
        {
            Rectangle r = new Rectangle(0, 0, bmp.Width, bmp.Height);
            BitmapData veri = bmp.LockBits(r, ImageLockMode.ReadWrite, PixelFormat.Format24bppRgb);
            try
            {
                int esik = 128;
                unsafe
                {
                    byte* p = (byte*)veri.Scan0;
                    int satir = veri.Stride;
                    for (int y = 0; y < veri.Height; y++)
                    {
                        byte* s = p + y * satir;
                        for (int x = 0; x < veri.Width; x++)
                        {
                            // ortalama (yeşil ağırlıklı) -> siyah/beyaz
                            int v = (s[0] * 77 + s[1] * 150 + s[2] * 29) >> 8;
                            byte o = v >= esik ? (byte)255 : (byte)0;
                            s[0] = o; s[1] = o; s[2] = o;
                            s += 3;
                        }
                    }
                }
            }
            finally { bmp.UnlockBits(veri); }
        }

        /// <summary>1-bit ikili görüntü yazar. Başlık: "BTAR1" + int32 genişlik + int32 yükseklik, sonra satır başına sıkıştırılmış bitler.</summary>
        static void IkiliKaydet(Bitmap bmp, string yol)
        {
            int satirBayt = (bmp.Width + 7) / 8;
            byte[] ham = new byte[satirBayt * bmp.Height];
            Rectangle r = new Rectangle(0, 0, bmp.Width, bmp.Height);
            BitmapData veri = bmp.LockBits(r, ImageLockMode.ReadOnly, PixelFormat.Format24bppRgb);
            unsafe
            {
                byte* p = (byte*)veri.Scan0;
                int satir = veri.Stride;
                fixed (byte* taban = ham)
                {
                    for (int y = 0; y < bmp.Height; y++)
                    {
                        byte* s = p + y * satir;
                        byte* h = taban + y * satirBayt;
                        for (int x = 0; x < bmp.Width; x++)
                        {
                            int v = (s[0] * 77 + s[1] * 150 + s[2] * 29) >> 8;
                            if (v < 128) h[x >> 3] |= (byte)(0x80 >> (x & 7));
                            s += 3;
                        }
                    }
                }
            }
            bmp.UnlockBits(veri);

            using (var fs = new FileStream(yol, FileMode.Create, FileAccess.Write))
            using (var bw = new BinaryWriter(fs))
            {
                bw.Write(IkiliSihir);
                bw.Write(bmp.Width);
                bw.Write(bmp.Height);
                bw.Write(ham);
            }
        }

        static readonly byte[] IkiliSihir = new byte[] { (byte)'B', (byte)'T', (byte)'A', (byte)'R', 1 };

        public static byte[] IkiliVeriOku(string yol)
        {
            byte[] tum = File.ReadAllBytes(yol);
            var ham = new byte[Math.Max(0, tum.Length - 13)];
            Array.Copy(tum, 13, ham, 0, ham.Length);
            return ham;
        }

        static Image IkiliOnizleme(string yol, int en)
        {
            byte[] tum = File.ReadAllBytes(yol);
            if (tum.Length < 13) throw new InvalidDataException("Geçersiz ikili görüntü.");
            int w = BitConverter.ToInt32(tum, 5);
            int h = BitConverter.ToInt32(tum, 9);
            int satirBayt = (w + 7) / 8;
            byte[] ham = new byte[satirBayt * h];
            Array.Copy(tum, 13, ham, 0, Math.Min(ham.Length, tum.Length - 13));

            using (var kaynak = new Bitmap(w, h, PixelFormat.Format24bppRgb))
            {
                Rectangle r = new Rectangle(0, 0, w, h);
                BitmapData veri = kaynak.LockBits(r, ImageLockMode.WriteOnly, PixelFormat.Format24bppRgb);
                unsafe
                {
                    byte* p = (byte*)veri.Scan0;
                    int satir = veri.Stride;
                    fixed (byte* taban = ham)
                    {
                        for (int y = 0; y < h; y++)
                        {
                            byte* s = p + y * satir;
                            byte* hb = taban + y * satirBayt;
                            for (int x = 0; x < w; x++)
                            {
                                byte o = (hb[x >> 3] & (0x80 >> (x & 7))) != 0 ? (byte)255 : (byte)0;
                                s[0] = o; s[1] = o; s[2] = o; s += 3;
                            }
                        }
                    }
                }
                kaynak.UnlockBits(veri);

                double oran = (double)en / w;
                int boy = Math.Max(1, (int)Math.Round(h * oran));
                var hedef = new Bitmap(en, boy, PixelFormat.Format24bppRgb);
                using (Graphics g = Graphics.FromImage(hedef))
                {
                    g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
                    g.Clear(Color.White);
                    g.DrawImage(kaynak, new Rectangle(0, 0, en, boy));
                }
                kaynak.Dispose();
                return hedef;
            }
        }

        /// <summary>Küçük önizleme görüntüsü üretir.</summary>
        public static Image Onizleme(string yol, int en)
        {
            if (yol.EndsWith(IkiliUzanti, StringComparison.OrdinalIgnoreCase))
                return IkiliOnizleme(yol, en);
            using (var src = new Bitmap(yol))
            {
                double oran = (double)en / src.Width;
                int boy = Math.Max(1, (int)Math.Round(src.Height * oran));
                var hedef = new Bitmap(en, boy, PixelFormat.Format24bppRgb);
                using (Graphics g = Graphics.FromImage(hedef))
                {
                    g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
                    g.Clear(Color.White);
                    g.DrawImage(src, new Rectangle(0, 0, en, boy));
                }
                return hedef;
            }
        }


        public static string TurkceTarih(DateTime d)
        {
            return d.ToString("yyyy-MM-dd_HH-mm-ss", CultureInfo.InvariantCulture);
        }

        public static string Bayt(string s)
        {
            var sb = new StringBuilder();
            foreach (char c in Encoding.ASCII.GetBytes(s))
            {
                if ((c >= 32 && c <= 126) && c != '%' && c != '\\' && c != '(' && c != ')' && c != '#' && c != '/')
                    sb.Append(c);
                else
                    sb.Append('#').Append(((int)c).ToString("X2", CultureInfo.InvariantCulture));
            }
            return sb.ToString();
        }
    }
}
