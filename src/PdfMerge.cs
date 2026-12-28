using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;

namespace BelgeTarayici
{
    /// <summary>Birden çok PDF'in sayfalarını tek dosyada birleştirir.</summary>
    public static class PdfBirlestirici
    {
        sealed class Kopya
        {
            public PdfBelge Kaynak;
            public Dictionary<int, int> Esleme = new Dictionary<int, int>();
        }

        static List<PdfNesne> _yeni;
        static readonly Dictionary<PdfSozluk, byte[]> _veriEkle = new Dictionary<PdfSozluk, byte[]>();

        public static void Birlestir(IList<string> girdiler, string ciktiYolu, Action<int, string> ilerleme)
        {
            if (girdiler == null || girdiler.Count == 0) throw new HataAksiyonu("Birleştirilecek dosya yok.");
            foreach (string g in girdiler)
                if (!File.Exists(g)) throw new HataAksiyonu("Dosya bulunamadı: " + g);

            if (girdiler.Count == 1)
            {
                File.Copy(girdiler[0], ciktiYolu, true);
                return;
            }

            _yeni = new List<PdfNesne>();
            _yeni.Add(null);                        // 0: boş
            _yeni.Add(new PdfSozluk());             // 1: katalog
            int agacNo = YeniNumara();              // 2: sayfa ağacı
            var cocuklar = new List<PdfNesne>();

            for (int i = 0; i < girdiler.Count; i++)
            {
                string yol = girdiler[i];
                if (ilerleme != null) ilerleme(i, Path.GetFileName(yol));

                var belge = new PdfBelge();
                belge.Yuke(yol);

                List<int> sayfalar = belge.Sayfalar();
                if (sayfalar.Count == 0)
                    throw new HataAksiyonu("Sayfa bulunamadı: " + Path.GetFileName(yol));

                var kopya = new Kopya();
                kopya.Kaynak = belge;
                foreach (int sayfaNo in sayfalar)
                {
                    int yeniNo = KopyalaNesne(kopya, sayfaNo, true);
                    var sayfa = yeniNo > 0 ? _yeni[yeniNo] as PdfSozluk : null;
                    if (sayfa == null) continue;
                    sayfa.Koy("Parent", new PdfRef { Numara = agacNo, Surum = 0 });
                    cocuklar.Add(new PdfRef { Numara = yeniNo, Surum = 0 });
                }
            }

            var katalog = new PdfSozluk();
            katalog.Koy("Type", new PdfAd("Catalog"));
            katalog.Koy("Pages", new PdfRef { Numara = agacNo, Surum = 0 });
            _yeni[1] = katalog;

            var agac = new PdfSozluk();
            agac.Koy("Type", new PdfAd("Pages"));
            agac.Koy("Kids", new PdfDizi { Eleman = cocuklar });
            agac.Koy("Count", new PdfHam(cocuklar.Count.ToString(CultureInfo.InvariantCulture)));
            _yeni[agacNo] = agac;

            Yaz(ciktiYolu);
        }

        static int YeniNumara()
        {
            _yeni.Add(null);
            return _yeni.Count - 1;
        }

        /// <summary>Kaynak nesneyi ve eriştiği tüm alt nesneleri yeni belgeye kopyalar, yeni nesne numarasını döndürür.</summary>
        static int KopyalaNesne(Kopya kopya, int kaynakNo, bool sayfaKok)
        {
            int varolan;
            if (kopya.Esleme.TryGetValue(kaynakNo, out varolan)) return varolan;

            int yeniNo = YeniNumara();
            kopya.Esleme[kaynakNo] = yeniNo;
            var hedef = new PdfSozluk();
            _yeni[yeniNo] = hedef;                   // özyineleme (döngüsel referans) koruması

            var kaynak = kopya.Kaynak.Nesne(kaynakNo);
            var akis = kaynak as PdfAkis;
            PdfSozluk kaynakSozluk = akis != null ? akis.Sozluk : kaynak as PdfSozluk;
            if (kaynakSozluk == null) return yeniNo;

            bool sayfa = sayfaKok && kopya.Kaynak.AdAl(kaynakSozluk.Al("Type")) == "Page";

            foreach (var e in kaynakSozluk.Eleman)
            {
                string anahtar = e.Anahtar;
                if (sayfa && (anahtar == "Parent" || anahtar == "B" || anahtar == "StructParent")) continue;
                if (anahtar == "Length") continue;
                if (akis != null && (anahtar == "Filter" || anahtar == "DecodeParms")) continue;
                hedef.Koy(anahtar, Kopyala(kopya, e.Deger));
            }

            if (akis != null) AkisEkle(hedef, akis);
            return yeniNo;
        }

        static PdfNesne Kopyala(Kopya kopya, PdfNesne n)
        {
            var r = n as PdfRef;
            if (r != null) return new PdfRef { Numara = KopyalaNesne(kopya, r.Numara, false), Surum = 0 };

            var dizi = n as PdfDizi;
            if (dizi != null)
            {
                var yeni = new PdfDizi();
                foreach (var e in dizi.Eleman)
                {
                    var k = Kopyala(kopya, e);
                    if (k != null) yeni.Eleman.Add(k);
                }
                return yeni;
            }

            var ad = n as PdfAd;
            if (ad != null) return new PdfAd(ad.Ad);

            var ham = n as PdfHam;
            if (ham != null) return new PdfHam(ham.Metin);

            var sozluk = n as PdfSozluk;
            if (sozluk != null)
            {
                var yeni = new PdfSozluk();
                foreach (var e in sozluk.Eleman) yeni.Koy(e.Anahtar, Kopyala(kopya, e.Deger));
                return yeni;
            }
            return null;
        }

        /// <summary>Akış verisini süzgeç türüne göre çözer; görüntü süzgeçleri ham bırakılır.</summary>
        static void AkisEkle(PdfSozluk hedef, PdfAkis kaynak)
        {
            byte[] veri = kaynak.Veri;
            var filtreler = new List<string>();

            var diziFiltre = kaynak.Sozluk.Al("Filter") as PdfDizi;
            if (diziFiltre != null)
            {
                foreach (var f in diziFiltre.Eleman)
                {
                    var a = f as PdfAd;
                    if (a != null) filtreler.Add(a.Ad);
                }
            }
            else
            {
                var a = kaynak.Sozluk.Al("Filter") as PdfAd;
                if (a != null) filtreler.Add(a.Ad);
            }

            bool ham = false;
            foreach (var f in filtreler)
                if (f == "DCTDecode" || f == "JPXDecode" || f == "CCITTFaxDecode" || f == "JBIG2Decode") ham = true;

            if (!ham)
            {
                for (int i = filtreler.Count - 1; i >= 0; i--)
                {
                    string f = filtreler[i];
                    if (f == "FlateDecode") { veri = PdfBelge.ZlibCoz(veri); continue; }
                    if (f == "ASCIIHexDecode" || f == "ASCII85Decode" || f == "RunLengthDecode") continue;
                    // anlaşılmayan süzgeç: veriyi olduğu gibi bırak, süzgeci koru
                    veri = kaynak.Veri;
                    filtreler.Clear();
                    filtreler.Add(f);
                    break;
                }
            }

            hedef.Koy("Length", new PdfHam(veri.Length.ToString(CultureInfo.InvariantCulture)));
            if (filtreler.Count == 1) hedef.Koy("Filter", new PdfAd(filtreler[0]));
            else if (filtreler.Count > 1)
            {
                var d = new PdfDizi();
                foreach (var f in filtreler) d.Eleman.Add(new PdfAd(f));
                hedef.Koy("Filter", d);
            }
            _veriEkle[hedef] = veri;
        }

        static void Yaz(string yol)
        {
            var ms = new MemoryStream();
            byte[] bas = new byte[] {
                (byte)'%', (byte)'P', (byte)'D', (byte)'F', (byte)'-', (byte)'1', (byte)'.', (byte)'5', (byte)'\n',
                (byte)'%', 0xE2, 0xE3, 0xCF, 0xD3, (byte)'\n'
            };
            ms.Write(bas, 0, bas.Length);

            var ofsetler = new long[_yeni.Count];
            for (int no = 1; no < _yeni.Count; no++)
            {
                ofsetler[no] = ms.Length;
                var n = _yeni[no];
                if (n == null) continue;

                var sb = new StringBuilder();
                sb.Append(no).Append(" 0 obj\n");
                byte[] veri;
                if (_veriEkle.TryGetValue(n as PdfSozluk, out veri))
                {
                    sb.Append(PdfSerilestir.Yaz(n));
                    sb.Append("\nstream\n");
                    byte[] a = Encoding.ASCII.GetBytes(sb.ToString());
                    ms.Write(a, 0, a.Length);
                    ms.Write(veri, 0, veri.Length);
                    sb.Clear();
                    sb.Append("\nendstream\nendobj\n");
                }
                else
                {
                    sb.Append(PdfSerilestir.Yaz(n));
                    sb.Append("\nendobj\n");
                }
                byte[] b = Encoding.ASCII.GetBytes(sb.ToString());
                ms.Write(b, 0, b.Length);
            }

            long xref = ms.Length;
            var x = new StringBuilder();
            x.Append("xref\n0 ").Append(_yeni.Count).Append('\n');
            x.Append("0000000000 65535 f \n");
            for (int no = 1; no < _yeni.Count; no++)
                x.Append(ofsetler[no].ToString("0000000000", CultureInfo.InvariantCulture)).Append(" 00000 n \n");
            x.Append("trailer\n<< /Size ").Append(_yeni.Count).Append(" /Root 1 0 R >>\n");
            x.Append("startxref\n").Append(xref).Append("\n%%EOF\n");
            byte[] xb = Encoding.ASCII.GetBytes(x.ToString());
            ms.Write(xb, 0, xb.Length);

            string klasor = Path.GetDirectoryName(Path.GetFullPath(yol));
            if (!string.IsNullOrEmpty(klasor)) Directory.CreateDirectory(klasor);
            File.WriteAllBytes(yol, ms.ToArray());
        }
    }

    static class PdfSerilestir
    {
        public static string Yaz(PdfNesne n)
        {
            var sb = new StringBuilder();
            Duz(sb, n);
            return sb.ToString();
        }

        static void Duz(StringBuilder sb, PdfNesne n)
        {
            if (n == null) { sb.Append("null"); return; }

            var ad = n as PdfAd;
            if (ad != null) { sb.Append('/').Append(ad.Ad); return; }

            var ham = n as PdfHam;
            if (ham != null) { sb.Append(ham.Metin); return; }

            var refn = n as PdfRef;
            if (refn != null) { sb.Append(refn.Numara).Append(" 0 R"); return; }

            var dizi = n as PdfDizi;
            if (dizi != null)
            {
                sb.Append('[');
                for (int i = 0; i < dizi.Eleman.Count; i++)
                {
                    if (i > 0) sb.Append(' ');
                    Duz(sb, dizi.Eleman[i]);
                }
                sb.Append(']');
                return;
            }

            var soz = n as PdfSozluk;
            if (soz != null)
            {
                sb.Append("<< ");
                for (int i = 0; i < soz.Eleman.Count; i++)
                {
                    if (i > 0) sb.Append(' ');
                    sb.Append('/').Append(soz.Eleman[i].Anahtar).Append(' ');
                    Duz(sb, soz.Eleman[i].Deger);
                }
                sb.Append(" >>");
                return;
            }
            sb.Append("null");
        }
    }
}