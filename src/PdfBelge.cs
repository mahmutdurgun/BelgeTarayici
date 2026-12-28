using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Text;

namespace BelgeTarayici
{
    // =====================  Nesne modeli  =====================================

    abstract class PdfNesne { }

    sealed class PdfAd : PdfNesne
    {
        public string Ad;
        public PdfAd(string a) { Ad = a; }
    }

    /// <summary>Sayı, dizgi, onaltılık dizgi, true/false/null gibi değişmezler ham metin olarak tutulur.</summary>
    sealed class PdfHam : PdfNesne
    {
        public string Metin;
        public PdfHam(string m) { Metin = m; }
    }

    sealed class PdfDizi : PdfNesne
    {
        public List<PdfNesne> Eleman = new List<PdfNesne>();
    }

    sealed class PdfGirdi
    {
        public string Anahtar;
        public PdfNesne Deger;
        public PdfGirdi(string a, PdfNesne d) { Anahtar = a; Deger = d; }
    }

    sealed class PdfSozluk : PdfNesne
    {
        public List<PdfGirdi> Eleman = new List<PdfGirdi>();

        public PdfNesne Al(string ad)
        {
            for (int i = 0; i < Eleman.Count; i++) if (Eleman[i].Anahtar == ad) return Eleman[i].Deger;
            return null;
        }

        public void Koy(string ad, PdfNesne d)
        {
            for (int i = 0; i < Eleman.Count; i++)
                if (Eleman[i].Anahtar == ad) { Eleman[i].Deger = d; return; }
            Eleman.Add(new PdfGirdi(ad, d));
        }

        public bool Sil(string ad)
        {
            for (int i = 0; i < Eleman.Count; i++)
                if (Eleman[i].Anahtar == ad) { Eleman.RemoveAt(i); return true; }
            return false;
        }
    }

    sealed class PdfRef : PdfNesne
    {
        public int Numara;
        public int Surum;
    }

    sealed class PdfAkis : PdfNesne
    {
        public PdfSozluk Sozluk;
        public byte[] Veri;
    }

    // =====================  Okuyucu  =========================================

    sealed class PdfOkuyucu
    {
        readonly byte[] _d;
        public int Konum;
        public byte[] Dizi { get { return _d; } }

        public PdfOkuyucu(byte[] veri, int konum) { _d = veri; Konum = konum; }

        static readonly byte[] EndstreamKelim = Encoding.ASCII.GetBytes("endstream");

        static bool Esit(byte[] d, int i, byte[] s)
        {
            if (i < 0 || i + s.Length > d.Length) return false;
            for (int k = 0; k < s.Length; k++) if (d[i + k] != s[k]) return false;
            return true;
        }

        public bool Baslar(int konum, string s) { return Esit(_d, konum, Encoding.ASCII.GetBytes(s)); }

        public string Metin(int konum, int uzunluk)
        {
            if (konum < 0 || konum + uzunluk > _d.Length) return "";
            return Encoding.ASCII.GetString(_d, konum, uzunluk);
        }

        public int SayiOku()
        {
            AtlaBosluk();
            int bas = Konum;
            if (Konum < _d.Length && (_d[Konum] == '+' || _d[Konum] == '-')) Konum++;
            while (Konum < _d.Length && _d[Konum] >= '0' && _d[Konum] <= '9') Konum++;
            if (Konum == bas) return -1;
            int v;
            if (!int.TryParse(Metin(bas, Konum - bas), NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out v)) return -1;
            return v;
        }

        public void AtlaBosluk()
        {
            while (Konum < _d.Length)
            {
                byte c = _d[Konum];
                if (c == '%') { while (Konum < _d.Length && _d[Konum] != '\n' && _d[Konum] != '\r') Konum++; }
                else if (c == ' ' || c == '\r' || c == '\n' || c == '\t' || c == 0 || c == 12) Konum++;
                else break;
            }
        }

        public PdfNesne Nesne()
        {
            AtlaBosluk();
            if (Konum >= _d.Length) return null;
            byte c = _d[Konum];
            if (c == '/') return AdOku();
            if (c == '<')
            {
                if (Konum + 1 < _d.Length && _d[Konum + 1] == '<') return SozlukOku();
                return OnaltilikOku();
            }
            if (c == '(') return DiziOku();
            if (c == '[') return DiziOku();
            if (c == ']' || c == '>' || c == '}' || c == ')') { Konum++; return null; }
            if (Baslar(Konum, "true")) { Konum += 4; return new PdfAd("true"); }
            if (Baslar(Konum, "false")) { Konum += 5; return new PdfAd("false"); }
            if (Baslar(Konum, "null")) { Konum += 4; return new PdfAd("null"); }
            return SayiYaReferans();
        }

        PdfAd AdOku()
        {
            Konum++;
            var sb = new StringBuilder();
            while (Konum < _d.Length)
            {
                byte c = _d[Konum];
                if (c <= ' ' || c == '/' || c == '[' || c == ']' || c == '<' || c == '>' || c == '(' ||
                    c == ')' || c == '{' || c == '}' || c == '%') break;
                if (c == '#' && Konum + 2 < _d.Length)
                {
                    int v;
                    int.TryParse(Metin(Konum + 1, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out v);
                    sb.Append((char)v);
                    Konum += 3;
                    continue;
                }
                sb.Append((char)c);
                Konum++;
            }
            return new PdfAd(sb.ToString());
        }

        PdfNesne DiziOku()   // hem ( dizgisi hem [ dizisi için
        {
            if (_d[Konum] == '(') return DiziOkuParantez();
            Konum++;  // '['
            var dizi = new PdfDizi();
            while (true)
            {
                AtlaBosluk();
                if (Konum >= _d.Length) break;
                if (_d[Konum] == ']') { Konum++; break; }
                int once = Konum;
                var n = Nesne();
                if (n == null) { if (Konum <= once) Konum = once + 1; continue; }
                dizi.Eleman.Add(n);
            }
            return dizi;
        }

        PdfNesne DiziOkuParantez()
        {
            Konum++;  // '('
            var sb = new StringBuilder();
            int derinlik = 1;
            while (Konum < _d.Length)
            {
                byte c = _d[Konum++];
                if (c == '(') { derinlik++; sb.Append('('); }
                else if (c == ')') { derinlik--; if (derinlik == 0) break; sb.Append(')'); }
                else if (c == '\\')
                {
                    byte e = Konum < _d.Length ? _d[Konum++] : (byte)'\\';
                    if (e == 'n') sb.Append('\n');
                    else if (e == 'r') sb.Append('\r');
                    else if (e == 't') sb.Append('\t');
                    else if (e == 'b') sb.Append('\b');
                    else if (e == 'f') sb.Append('\f');
                    else if (e == '\n') { }
                    else if (e == '\r') { if (Konum < _d.Length && _d[Konum] == '\n') Konum++; }
                    else if (e >= '0' && e <= '7')
                    {
                        int v = e - '0';
                        for (int k = 0; k < 2 && Konum < _d.Length && _d[Konum] >= '0' && _d[Konum] <= '7'; k++)
                            v = v * 8 + (_d[Konum++] - '0');
                        sb.Append((char)v);
                    }
                    else sb.Append((char)e);
                }
                else sb.Append((char)c);
            }
            return new PdfHam("(" + sb.ToString() + ")");
        }

        PdfNesne OnaltilikOku()
        {
            Konum++;
            var sb = new StringBuilder();
            while (Konum < _d.Length)
            {
                byte c = _d[Konum++];
                if (c == '>') break;
                if (c != ' ' && c != '\r' && c != '\n' && c != '\t') sb.Append((char)c);
            }
            return new PdfHam("<" + sb.ToString() + ">");
        }

        PdfNesne SozlukOku()
        {
            Konum += 2;
            var s = new PdfSozluk();
            while (true)
            {
                AtlaBosluk();
                if (Konum >= _d.Length) break;
                if (Baslar(Konum, ">>")) { Konum += 2; break; }
                if (_d[Konum] != '/')
                {
                    int once = Konum;
                    if (Nesne() == null && Konum <= once) Konum = once + 1;
                    continue;
                }
                string anahtar = AdOku().Ad;
                var deger = Nesne();
                s.Eleman.Add(new PdfGirdi(anahtar, deger));
            }

            // Akış sözlüğü kapanıştan hemen sonra gelir: ">> stream ... endstream"
            int kaydet = Konum;
            AtlaBosluk();
            if (!Baslar(Konum, "stream")) { Konum = kaydet; return s; }

            Konum += 6;
            if (Konum < _d.Length && _d[Konum] == '\r') Konum++;
            if (Konum < _d.Length && _d[Konum] == '\n') Konum++;
            byte[] veri = EndstreamKadar();
            return new PdfAkis { Sozluk = s, Veri = veri };
        }

        int EndstreamSonu()
        {
            for (int i = Konum; i + EndstreamKelim.Length <= _d.Length; i++)
                if (Esit(_d, i, EndstreamKelim)) return i;
            return _d.Length;
        }

        byte[] EndstreamKadar()
        {
            int son = EndstreamSonu();
            if (son > Konum && _d[son - 1] == '\n') son--;
            if (son > Konum && _d[son - 1] == '\r') son--;
            int uz = son - Konum;
            if (uz < 0) uz = 0;
            var b = new byte[uz];
            Array.Copy(_d, Konum, b, 0, uz);
            Konum += uz;
            return b;
        }

        PdfNesne SayiYaReferans()
        {
            int bas = Konum;
            while (Konum < _d.Length)
            {
                byte c = _d[Konum];
                if (c == ' ' || c == '\r' || c == '\n' || c == '\t' || c == 0 || c == 12 ||
                    c == '/' || c == '[' || c == ']' || c == '<' || c == '>' || c == '(' || c == ')') break;
                Konum++;
            }
            string ham = Metin(bas, Konum - bas);
            if (ham.Length == 0) { Konum = bas + 1; return null; }
            if (!TamSayi(ham)) return new PdfHam(ham);

            int kaydet = Konum;
            AtlaBosluk();
            int b2 = Konum;
            while (Konum < _d.Length && _d[Konum] >= '0' && _d[Konum] <= '9') Konum++;
            if (Konum > b2)
            {
                string surum = Metin(b2, Konum - b2);
                AtlaBosluk();
                if (Konum < _d.Length && _d[Konum] == 'R')
                {
                    // "R" sonrası boşluk ya da herhangi bir ayırıcı gelebilir (örn. "0 R]", "0 R>>")
                    byte sonraki = Konum + 1 < _d.Length ? _d[Konum + 1] : (byte)' ';
                    if (AyiriciMi(sonraki))
                    {
                        Konum++;
                        int no, sr;
                        if (int.TryParse(ham, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out no) &&
                            int.TryParse(surum, NumberStyles.None, CultureInfo.InvariantCulture, out sr))
                            return new PdfRef { Numara = no, Surum = sr };
                    }
                }
            }
            Konum = kaydet;
            return new PdfHam(ham);
        }

        static bool TamSayi(string s)
        {
            if (s.Length == 0) return false;
            int i = 0;
            if (s[0] == '+' || s[0] == '-') i = 1;
            if (i >= s.Length) return false;
            for (; i < s.Length; i++) if (s[i] < '0' || s[i] > '9') return false;
            return true;
        }

        static bool AyiriciMi(byte c)
        {
            return c == 0 || c == ' ' || c == '\r' || c == '\n' || c == '\t' || c == 12 ||
                   c == '[' || c == ']' || c == '<' || c == '>' || c == '(' || c == ')' ||
                   c == '{' || c == '}' || c == '/' || c == '%';
        }
    }

    // =====================  Belge  ============================================

    sealed class PdfBelge
    {
        byte[] _veri;
        readonly Dictionary<int, long> _ofs = new Dictionary<int, long>();
        readonly Dictionary<int, int> _stmKap = new Dictionary<int, int>();
        readonly Dictionary<int, PdfNesne> _bellek = new Dictionary<int, PdfNesne>();
        readonly Dictionary<int, long> _stmIcinde = new Dictionary<int, long>();
        readonly Dictionary<int, byte[]> _stmVeri = new Dictionary<int, byte[]>();
        readonly HashSet<long> _gorulen = new HashSet<long>();

        public void Yuke(string yol)
        {
            _veri = File.ReadAllBytes(yol);
            bool tamam = false;
            try
            {
                int sx = StartxrefBul();
                if (sx >= 0) { XrefZinciri(sx); tamam = _ofs.Count > 0 || _stmKap.Count > 0; }
            }
            catch { tamam = false; }
            if (!tamam) TamTarama();
        }

        int StartxrefBul()
        {
            byte[] imza = Encoding.ASCII.GetBytes("startxref");
            int alt = Math.Max(0, _veri.Length - 65536);
            for (int i = _veri.Length - imza.Length - 4; i >= alt; i--)
            {
                if (!Esit(_veri, i, imza)) continue;
                var l = new PdfOkuyucu(_veri, i + imza.Length);
                l.AtlaBosluk();
                int bas = l.Konum;
                while (l.Konum < _veri.Length && _veri[l.Konum] >= '0' && _veri[l.Konum] <= '9') l.Konum++;
                long v;
                if (l.Konum > bas &&
                    long.TryParse(Encoding.ASCII.GetString(_veri, bas, l.Konum - bas), NumberStyles.None, CultureInfo.InvariantCulture, out v))
                    return (int)v;
            }
            return -1;
        }

        void XrefZinciri(int konum)
        {
            if (konum < 0 || konum >= _veri.Length) return;
            if (!_gorulen.Add(konum)) return;
            var l = new PdfOkuyucu(_veri, konum);
            l.AtlaBosluk();
            if (l.Baslar(l.Konum, "xref")) XrefTablo(l.Konum + 4);
            else XrefAkisi(l.Konum);
        }

        void XrefTablo(int p)
        {
            while (true)
            {
                var l = new PdfOkuyucu(_veri, p);
                l.AtlaBosluk();
                if (l.Baslar(l.Konum, "trailer"))
                {
                    var t = l.Nesne() as PdfSozluk;
                    if (t != null)
                    {
                        long? hibrit = SayiAl(t, "XRefStm");
                        if (hibrit.HasValue) XrefAkisi((int)hibrit.Value);
                        long? prev = SayiAl(t, "Prev");
                        if (prev.HasValue) XrefZinciri((int)prev.Value);
                    }
                    return;
                }
                int ilk = l.SayiOku();
                int son = l.SayiOku();
                if (ilk < 0 || son <= 0) return;
                p = l.Konum;
                for (int no = ilk; no < ilk + son; no++)
                {
                    var l2 = new PdfOkuyucu(_veri, p);
                    l2.AtlaBosluk();
                    int bas = l2.Konum;
                    while (l2.Konum < _veri.Length && _veri[l2.Konum] >= '0' && _veri[l2.Konum] <= '9') l2.Konum++;
                    long v;
                    if (l2.Konum > bas &&
                        long.TryParse(Encoding.ASCII.GetString(_veri, bas, l2.Konum - bas), NumberStyles.None, CultureInfo.InvariantCulture, out v)
                        && !_ofs.ContainsKey(no))
                        _ofs[no] = v;
                    p = l2.Konum;
                    while (p < _veri.Length && _veri[p] != '\n' && _veri[p] != '\r') p++;
                }
            }
        }

        void XrefAkisi(int p)
        {
            var l = new PdfOkuyucu(_veri, p);
            l.AtlaBosluk();
            int ilkNo = l.SayiOku();
            l.AtlaBosluk();
            var akis = l.Nesne() as PdfAkis;
            if (akis == null) return;
            var s = akis.Sozluk;
            if (s == null || ilkNo < 0) return;

            var wDizi = CozDizi(s, "W");
            if (wDizi == null || wDizi.Count < 3) return;
            int[] w = new int[3];
            for (int i = 0; i < 3; i++) w[i] = (int)CozSayi(wDizi[i]);
            int kayit = w[0] + w[1] + w[2];
            if (kayit <= 0) return;

            byte[] cap = SuzgecUygula(akis.Veri, s);
            if (cap == null) return;
            byte[] idx = IndeksCoz(s, w[0]);
            if (idx == null) return;

            int adet = idx.Length / kayit;
            int pos = 0;
            for (int i = 0; i < adet; i++)
            {
                int ofs = Kismi(idx, ref pos, w[0]);
                int tip = Kismi(idx, ref pos, w[1]);
                int no2 = Kismi(idx, ref pos, w[2]);
                int objeNo = ilkNo + i;
                if (tip == 1) { if (!_ofs.ContainsKey(objeNo)) _ofs[objeNo] = ofs; }
                else if (tip == 2) { if (!_stmKap.ContainsKey(objeNo)) _stmKap[objeNo] = no2; }
            }

            long? prev = SayiAl(s, "Prev");
            if (prev.HasValue) XrefZinciri((int)prev.Value);
        }

        static int Kismi(byte[] d, ref int pos, int adet)
        {
            int v = 0;
            for (int i = 0; i < adet; i++) v = (v << 8) | d[pos++];
            return v;
        }

        byte[] IndeksCoz(PdfSozluk s, int w0)
        {
            var idxDizi = CozDizi(s, "Index");
            if (idxDizi == null) return new byte[0];
            var p = new MemoryStream();
            for (int i = 0; i + 1 < idxDizi.Count; i += 2)
            {
                int ilk = (int)CozSayi(idxDizi[i]);
                int sayi = (int)CozSayi(idxDizi[i + 1]);
                for (int k = 0; k < sayi * w0; k++) p.WriteByte(0);
            }
            return p.ToArray();
        }

        // ---- Nesne erişimi ----

        public PdfNesne Nesne(int no)
        {
            PdfNesne n;
            if (_bellek.TryGetValue(no, out n)) return n;
            n = null;
            long ofs;
            if (_ofs.TryGetValue(no, out ofs)) n = OfsetteOku(ofs);
            if (n == null)
            {
                long konum;
                if (_stmIcinde.TryGetValue(no, out konum))
                {
                    var l = new PdfOkuyucu(_veri, (int)konum);
                    n = l.Nesne();
                }
            }
            _bellek[no] = n;
            return n;
        }

        void NesneAkislariniCoz()
        {
            if (_stmIcinde.Count > 0 && _stmKap.Count > 0) return;
            foreach (var kv in _stmKap)
            {
                if (_stmVeri.ContainsKey(kv.Value)) continue;
                long capOfs;
                if (!_ofs.TryGetValue(kv.Value, out capOfs)) continue;
                var akis = OfsetteOku(capOfs) as PdfAkis;
                if (akis != null) _stmVeri[kv.Value] = akis.Veri;
            }
            foreach (var kv in _stmKap)
            {
                byte[] veri;
                if (!_stmVeri.TryGetValue(kv.Value, out veri)) continue;
                var kap = Nesne(kv.Value) as PdfAkis;
                if (kap == null) continue;
                var t = CozDizi(kap.Sozluk, "Filter");
                bool sadeceFlate = true;
                if (t != null) foreach (var f in t) if (AdAl(f) != "FlateDecode") sadeceFlate = false;
                else sadeceFlate = false;
                if (!sadeceFlate) continue;

                byte[] duz;
                try { duz = ZlibCoz(veri); }
                catch { continue; }

                int adet = (int)CozSayi(kap.Sozluk.Al("N"));
                int ilk = (int)CozSayi(kap.Sozluk.Al("First"));
                var l = new PdfOkuyucu(duz, 0);
                for (int i = 0; i < adet; i++)
                {
                    int objeNo = l.SayiOku();
                    l.SayiOku();
                    l.AtlaBosluk();
                    if (objeNo > 0) _stmIcinde[objeNo] = ilk + l.Konum;
                }
            }
        }

        PdfNesne OfsetteOku(long ofs)
        {
            if (ofs < 0 || ofs >= _veri.Length) return null;
            var l = new PdfOkuyucu(_veri, (int)ofs);
            try
            {
                // Klasik xref tablosunda ofset "N G obj" dizisinin başına işaret eder.
                l.AtlaBosluk();
                if (l.SayiOku() < 0) return null;      // nesne numarası
                if (l.SayiOku() < 0) return null;      // nesil
                l.AtlaBosluk();
                if (!l.Baslar(l.Konum, "obj")) return null;
                l.Konum += 3;
                var n = l.Nesne();
                NesneAkislariniCoz();
                return n;
            }
            catch { return null; }
        }

        void TamTarama()
        {
            _ofs.Clear();
            _stmKap.Clear();
            _bellek.Clear();
            _gorulen.Clear();
            string s = Encoding.GetEncoding(28591).GetString(_veri);
            int p = 0;
            while (true)
            {
                p = s.IndexOf(" obj", p, StringComparison.Ordinal);
                if (p < 0) break;
                int geri = p - 1;
                while (geri >= 0 && s[geri] >= '0' && s[geri] <= '9') geri--;
                int no;
                if (int.TryParse(s.Substring(geri + 1, p - geri - 1), NumberStyles.None, CultureInfo.InvariantCulture, out no) && no > 0)
                    _ofs[no] = geri + 1;
                p += 4;
            }
        }

        // ---- Çözümleyiciler ----

        public PdfNesne Coz(PdfNesne n)
        {
            var r = n as PdfRef;
            return r == null ? n : Nesne(r.Numara);
        }

        public double CozSayi(PdfNesne n)
        {
            n = Coz(n);
            var h = n as PdfHam;
            if (h == null) return 0;
            double d;
            return double.TryParse(h.Metin, NumberStyles.Float, CultureInfo.InvariantCulture, out d) ? d : 0;
        }

        public string AdAl(PdfNesne n)
        {
            n = Coz(n);
            var a = n as PdfAd;
            return a == null ? "" : a.Ad;
        }

        public List<PdfNesne> CozDizi(PdfSozluk s, string anahtar)
        {
            if (s == null) return null;
            var d = Coz(s.Al(anahtar)) as PdfDizi;
            return d == null ? null : d.Eleman;
        }

        public PdfSozluk CozSozluk(PdfSozluk s, string anahtar)
        {
            if (s == null) return null;
            return Coz(s.Al(anahtar)) as PdfSozluk;
        }

        long? SayiAl(PdfSozluk s, string anahtar)
        {
            if (s == null) return null;
            var n = Coz(s.Al(anahtar));
            if (n == null) return null;
            double d = CozSayi(n);
            if (d == 0) return null;
            return (long)d;
        }

        // ---- Sayfa ağacı ----

        public List<int> Sayfalar()
        {
            var sonuc = new List<int>();
            NesneAkislariniCoz();
            var kok = Nesne(1) as PdfSozluk;
            if (kok != null)
            {
                var agac = kok.Al("Pages") as PdfRef;
                if (agac != null) Dus(agac.Numara, sonuc, new HashSet<int>());
            }
            if (sonuc.Count == 0) SayfalariTara(sonuc);
            return sonuc;
        }

        void Dus(int no, List<int> cikti, HashSet<int> gorulen)
        {
            if (no <= 0 || !gorulen.Add(no)) return;
            var dugum = Nesne(no) as PdfSozluk;
            if (dugum == null) return;

            var tur = AdAl(dugum.Al("Type"));
            var cocuklar = CozDizi(dugum, "Kids");
            if (tur == "Page" || (cocuklar == null && dugum.Al("Contents") != null))
            {
                cikti.Add(no);
                return;
            }
            if (cocuklar == null) return;
            foreach (var c in cocuklar)
            {
                var r = c as PdfRef;
                if (r != null) Dus(r.Numara, cikti, gorulen);
            }
        }

        void SayfalariTara(List<int> cikti)
        {
            NesneAkislariniCoz();
            var adaylar = new HashSet<int>(_ofs.Keys);
            foreach (var k in _stmKap.Keys) adaylar.Add(k);
            adaylar.Add(1);
            foreach (var no in adaylar)
            {
                var n = Nesne(no) as PdfSozluk;
                if (n != null && AdAl(n.Al("Type")) == "Page") cikti.Add(no);
            }
            cikti.Sort();
        }

        // ---- Süzgeçler ----

        byte[] SuzgecUygula(byte[] veri, PdfSozluk s)
        {
            var t = CozDizi(s, "Filter");
            var liste = new List<string>();
            if (t != null) foreach (var f in t) liste.Add(AdAl(f));
            for (int i = liste.Count - 1; i >= 0; i--)
            {
                string f = liste[i];
                if (f == "DCTDecode" || f == "JPXDecode" || f == "CCITTFaxDecode" || f == "JBIG2Decode") return null;
                if (f == "FlateDecode") veri = ZlibCoz(veri);
                else if (f == "ASCIIHexDecode") veri = HexCoz(veri);
                else if (f == "ASCII85Decode") veri = A85Coz(veri);
                else if (f == "RunLengthDecode") veri = RleCoz(veri);
                else throw new HataAksiyonu("Desteklenmeyen süzgeç: /" + f);
            }
            return veri;
        }

        public static byte[] ZlibCoz(byte[] v)
        {
            foreach (int ofs in new int[] { 0, 2 })
            {
                try
                {
                    using (var ms = new MemoryStream(v, ofs, v.Length - ofs))
                    using (var ds = new DeflateStream(ms, CompressionMode.Decompress))
                    using (var outp = new MemoryStream())
                    {
                        var tampon = new byte[65536];
                        int ok;
                        while ((ok = ds.Read(tampon, 0, tampon.Length)) > 0) outp.Write(tampon, 0, ok);
                        return outp.ToArray();
                    }
                }
                catch { }
            }
            return new byte[0];
        }

        static byte[] HexCoz(byte[] v)
        {
            var o = new List<byte>();
            int hi = -1;
            foreach (byte c in v)
            {
                if (c == '>') break;
                int d = HexDeger(c);
                if (d < 0) continue;
                if (hi < 0) hi = d; else { o.Add((byte)((hi << 4) | d)); hi = -1; }
            }
            return o.ToArray();
        }

        static int HexDeger(byte c)
        {
            if (c >= '0' && c <= '9') return c - '0';
            if (c >= 'a' && c <= 'f') return c - 'a' + 10;
            if (c >= 'A' && c <= 'F') return c - 'A' + 10;
            return -1;
        }

        static byte[] A85Coz(byte[] v)
        {
            var o = new List<byte>();
            uint tampon = 0; int bit = 0;
            int i = 0;
            if (v.Length >= 2 && v[0] == '<' && v[1] == '~') i = 2;
            for (; i < v.Length; i++)
            {
                byte c = v[i];
                if (c == '~') break;
                if (c == 'z' && bit == 0) { o.Add(0); o.Add(0); o.Add(0); o.Add(0); continue; }
                if (c < '!' || c > 'u') continue;
                tampon = (tampon << 5) | (uint)(c - '!');
                bit += 5;
                if (bit >= 8) { bit -= 8; o.Add((byte)((tampon >> bit) & 0xFF)); }
            }
            return o.ToArray();
        }

        static byte[] RleCoz(byte[] v)
        {
            var o = new List<byte>();
            int i = 0;
            while (i < v.Length)
            {
                int n = v[i++];
                if (n == 128) break;
                if (n < 128) { for (int k = 0; k <= n && i < v.Length; k++) o.Add(v[i++]); }
                else { byte b = v[i++]; for (int k = 0; k < 257 - n; k++) o.Add(b); }
            }
            return o.ToArray();
        }

        static bool Esit(byte[] d, int i, byte[] s)
        {
            if (i < 0 || i + s.Length > d.Length) return false;
            for (int k = 0; k < s.Length; k++) if (d[i + k] != s[k]) return false;
            return true;
        }
    }
}