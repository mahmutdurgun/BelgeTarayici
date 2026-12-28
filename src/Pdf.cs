using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Text;

namespace BelgeTarayici
{
    /// <summary>Görüntüleri bağımsız bir PDF dosyasına yazar (harici bağımlılık yok).</summary>
    public static class PdfYazici
    {
        static string N(double d) { return d.ToString("0.####", CultureInfo.InvariantCulture); }

        public static void Yaz(string ciktiYolu, IList<SayfaBilgi> sayfalar, string baslik)
        {
            if (sayfalar == null || sayfalar.Count == 0) throw new HataAksiyonu("PDF için sayfa yok.");

            // Nesne numaraları: 1=katalog, 2=sayfa ağacı, sonra her sayfa için 3 nesne
            int n = sayfalar.Count;
            int[] sayfaNo = new int[n];
            int[] icerikNo = new int[n];
            int[] gorselNo = new int[n];
            int sonraki = 3;
            for (int i = 0; i < n; i++)
            {
                sayfaNo[i] = sonraki++;
                icerikNo[i] = sonraki++;
                gorselNo[i] = sonraki++;
            }
            int bilgiNo = sonraki++;

            var cikti = new MemoryStream();
            byte[] imza = new byte[] {
                (byte)'%', (byte)'P', (byte)'D', (byte)'F', (byte)'-', (byte)'1', (byte)'.', (byte)'5', (byte)'\n',
                (byte)'%', 0xE2, 0xE3, 0xCF, 0xD3, (byte)'\n'
            };
            cikti.Write(imza, 0, imza.Length);

            var ofsetler = new long[bilgiNo + 1];

            Ofset(cikti, ofsetler, 1);
            Yaz(cikti, "1 0 obj\n<< /Type /Catalog /Pages 2 0 R >>\nendobj\n");

            Ofset(cikti, ofsetler, 2);
            var cocuklar = new StringBuilder();
            for (int i = 0; i < n; i++)
            {
                if (i > 0) cocuklar.Append(' ');
                cocuklar.Append(sayfaNo[i]).Append(" 0 R");
            }
            Yaz(cikti, "2 0 obj\n<< /Type /Pages /Kids [" + cocuklar + "] /Count " + n + " >>\nendobj\n");

            for (int i = 0; i < n; i++)
            {
                SayfaBilgi sb = sayfalar[i];

                Ofset(cikti, ofsetler, sayfaNo[i]);
                Yaz(cikti, string.Format(CultureInfo.InvariantCulture,
                    "{0} 0 obj\n<< /Type /Page /Parent 2 0 R /MediaBox [0 0 {1} {2}] /Rotate {3} /Resources << /XObject << /Im0 {4} 0 R >> /ProcSet [/PDF /ImageC /ImageB] >> /Contents {5} 0 R >>\nendobj\n",
                    sayfaNo[i], N(sb.SayfaGenislikPt), N(sb.SayfaYukseklikPt), sb.Donme, gorselNo[i], icerikNo[i]));

                byte[] icerik = Encoding.ASCII.GetBytes(
                    string.Format(CultureInfo.InvariantCulture, "q\n{0} 0 0 {1} 0 0 cm\n/Im0 Do\nQ\n", N(sb.SayfaGenislikPt), N(sb.SayfaYukseklikPt)));
                Ofset(cikti, ofsetler, icerikNo[i]);
                Yaz(cikti, string.Format(CultureInfo.InvariantCulture, "{0} 0 obj\n<< /Length {1} >>\nstream\n", icerikNo[i], icerik.Length));
                cikti.Write(icerik, 0, icerik.Length);
                Yaz(cikti, "\nendstream\nendobj\n");

                byte[] veri;
                string suzgec, renkUzayi;
                if (sb.Ikili)
                {
                    veri = IkiliSikistir(IkiliVeri(sb.DosyaYolu));
                    suzgec = "/Filter /FlateDecode";
                    renkUzayi = "/ColorSpace /DeviceGray /BitsPerComponent 1";
                }
                else
                {
                    veri = File.ReadAllBytes(sb.DosyaYolu);
                    suzgec = "/Filter /DCTDecode";
                    renkUzayi = sb.Bilesen == 1 ? "/ColorSpace /DeviceGray /BitsPerComponent 8"
                                               : "/ColorSpace /DeviceRGB /BitsPerComponent 8";
                }

                Ofset(cikti, ofsetler, gorselNo[i]);
                Yaz(cikti, string.Format(CultureInfo.InvariantCulture,
                    "{0} 0 obj\n<< /Type /XObject /Subtype /Image /Width {1} /Height {2} {3} {4} /Length {5} >>\nstream\n",
                    gorselNo[i], sb.Genislik, sb.Yukseklik, renkUzayi, suzgec, veri.Length));
                cikti.Write(veri, 0, veri.Length);
                Yaz(cikti, "\nendstream\nendobj\n");
            }

            string tarih = "D:" + DateTime.Now.ToString("yyyyMMddHHmmss", CultureInfo.InvariantCulture) + "+00'00'";
            Ofset(cikti, ofsetler, bilgiNo);
            Yaz(cikti, string.Format(CultureInfo.InvariantCulture,
                "{0} 0 obj\n<< /Title ({1}) /Producer (Belge Tarayici) /Creator (Belge Tarayici) /CreationDate ({2}) /ModDate ({2}) >>\nendobj\n",
                bilgiNo, PdfMetin(baslik), tarih));

            long xref = cikti.Position;
            Yaz(cikti, "xref\n0 " + (bilgiNo + 1) + "\n");
            Yaz(cikti, "0000000000 65535 f \n");
            for (int i = 1; i <= bilgiNo; i++)
                Yaz(cikti, ofsetler[i].ToString("0000000000", CultureInfo.InvariantCulture) + " 00000 n \n");

            Yaz(cikti, string.Format(CultureInfo.InvariantCulture,
                "trailer\n<< /Size {0} /Root 1 0 R /Info {1} 0 R >>\nstartxref\n{2}\n%%EOF\n",
                bilgiNo + 1, bilgiNo, xref));

            string klasor = Path.GetDirectoryName(Path.GetFullPath(ciktiYolu));
            if (!string.IsNullOrEmpty(klasor)) Directory.CreateDirectory(klasor);
            File.WriteAllBytes(ciktiYolu, cikti.ToArray());
        }

        static void Yaz(MemoryStream s, string metin)
        {
            byte[] b = Encoding.ASCII.GetBytes(metin);
            s.Write(b, 0, b.Length);
        }

        static void Ofset(MemoryStream s, long[] ofsetler, int no)
        {
            ofsetler[no] = s.Position;
        }

        static byte[] IkiliVeri(string yol)
        {
            byte[] tum = File.ReadAllBytes(yol);
            int boy = Math.Min(tum.Length, 13);
            var ham = new byte[tum.Length - boy];
            Array.Copy(tum, boy, ham, 0, ham.Length);
            return ham;
        }

        static byte[] IkiliSikistir(byte[] veri)
        {
            using (var ms = new MemoryStream())
            {
                using (var ds = new DeflateStream(ms, CompressionMode.Compress, true))
                    ds.Write(veri, 0, veri.Length);
                return ms.ToArray();
            }
        }

        static string PdfMetin(string s)
        {
            var sb = new StringBuilder();
            foreach (char c in s)
            {
                if (c == '(' || c == ')' || c == '\\') sb.Append('\\').Append(c);
                else if (c < 32) sb.Append(' ');
                else sb.Append(c);
            }
            return sb.ToString();
        }
    }
}