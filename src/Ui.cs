using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows.Forms;

namespace BelgeTarayici
{
    public sealed class Ayarlar
    {
        public string CihazId = "";
        public TaraModu Mod = TaraModu.CiftYuz;
        public RenkModu Renk = RenkModu.Renkli;
        public int Dpi = 300;
        public string SayfaBoyutu = "A4";
        public int JpegKalite = 82;
        public string Klasor = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "Taramalar");
        public string DosyaAdi = "";
        public bool Dondur = false;

        // DosyaAdi kaydedilmez: her açılışta tarih damgalı yeni ad üretilir.
        static bool Kaydedilir(FieldInfo f) { return f != null && f.Name != "DosyaAdi"; }

        public static string Yol
        {
            get
            {
                string d = AppDomain.CurrentDomain.BaseDirectory;
                return Path.Combine(d, "Ayarlar.ini");
            }
        }

        public void Kaydet()
        {
            try
            {
                var s = new StringBuilder();
                foreach (var f in typeof(Ayarlar).GetFields(BindingFlags.Public | BindingFlags.Instance))
                {
                    if (!Kaydedilir(f)) continue;
                    object v = f.GetValue(this);
                    if (v is Enum) v = Convert.ToInt32(v, CultureInfo.InvariantCulture);
                    s.Append(f.Name).Append('=').Append(v == null ? "" : Convert.ToString(v, CultureInfo.InvariantCulture)).Append('\n');
                }
                File.WriteAllText(Yol, s.ToString(), System.Text.Encoding.UTF8);
            }
            catch { }
        }

        public void Yukle()
        {
            try
            {
                if (!File.Exists(Yol)) return;
                foreach (string satir in File.ReadAllLines(Yol, System.Text.Encoding.UTF8))
                {
                    int i = satir.IndexOf('=');
                    if (i <= 0) continue;
                    string ad = satir.Substring(0, i).Trim();
                    string deger = satir.Substring(i + 1);
                    var f = typeof(Ayarlar).GetField(ad, BindingFlags.Public | BindingFlags.Instance);
                    if (!Kaydedilir(f)) continue;
                    try
                    {
                        if (f.FieldType == typeof(string)) f.SetValue(this, deger);
                        else if (f.FieldType == typeof(int)) f.SetValue(this, int.Parse(deger, CultureInfo.InvariantCulture));
                        else if (f.FieldType == typeof(bool)) f.SetValue(this, bool.Parse(deger));
                        else if (f.FieldType == typeof(TaraModu)) f.SetValue(this, (TaraModu)int.Parse(deger, CultureInfo.InvariantCulture));
                        else if (f.FieldType == typeof(RenkModu)) f.SetValue(this, (RenkModu)int.Parse(deger, CultureInfo.InvariantCulture));
                    }
                    catch { }
                }
            }
            catch { }
        }
    }

    // ---- Sayfa listesi öğesi ----

    sealed class ListeOgesi
    {
        public SayfaBilgi Bilgi;
        public int No;          // listede görünen sıra

        public override string ToString()
        {
            return string.Format(CultureInfo.InvariantCulture, "{0}  ·  {1}×{2}  ·  {3} dpi  ·  {4}",
                No, Bilgi.Genislik, Bilgi.Yukseklik, Bilgi.Dpi,
                Bilgi.Ikili ? "S/B" : (Bilgi.Bilesen == 1 ? "gri" : "renk"));
        }
    }

    public static class Program
    {
        [DllImport("user32.dll")]
        static extern bool SetProcessDPIAware();

        [STAThread]
        public static void Main()
        {
            try { SetProcessDPIAware(); } catch { }
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.Run(new AnaForm());
        }
    }

    public sealed class AnaForm : Form
    {
        readonly Ayarlar _ayar = new Ayarlar();
        readonly List<ListeOgesi> _sayfalar = new List<ListeOgesi>();
        readonly List<string> _silinenDosyalar = new List<string>();
        WiaTarayici _tarayici;

        ComboBox _cihaz;
        Button _cihazYenile, _baglan;
        RadioButton _modOn, _modCift, _modArka;
        RadioButton _renkli, _gri, _sb;
        ComboBox _dpi, _boyut;
        TrackBar _kalite;
        Label _kaliteEtiket;
        CheckBox _dondur;
        TextBox _klasor, _dosyaAdi;
        Button _klasorSec, _klasorAc;
        Button _tara, _dur, _temizle, _pdfYap, _pdfAc, _birlestir;
        Label _durum;
        ProgressBar _ilerleme;
        ListView _liste;
        ImageList _resimler;
        Button _sil, _yukari, _asagi;
        CancellationTokenSource _iptal;
        Thread _isParcaci;
        string _sonCikti = "";

        const int OnizlemeEn = 116;
        const int OnizlemeBoy = 164;

        public AnaForm()
        {
            _ayar.Yukle();
            // Mod=ArkaYuz bu sürücüde doğrudan desteklenmiyor; güvenli varsayılan
            if (_ayar.Mod == TaraModu.ArkaYuz) _ayar.Mod = TaraModu.CiftYuz;
            if (string.IsNullOrEmpty(_ayar.DosyaAdi))
                _ayar.DosyaAdi = "Tarama_" + Donusum.TurkceTarih(DateTime.Now);

            Kur();
            DegerleriUygula();
            CihazlariYenile();
        }

void Kur()
        {
            Text = "Belge Tarayıcı — A4 PDF";
            ClientSize = new Size(1040, 680);
            MinimumSize = new Size(920, 640);
            StartPosition = FormStartPosition.CenterScreen;
            AutoScaleMode = AutoScaleMode.None;

            // Sol panel: dikey akışta yığılır, denetimlerin üst üste binmesini engeller
            var sol = new FlowLayoutPanel
            {
                Dock = DockStyle.Left,
                Width = 320,
                FlowDirection = FlowDirection.TopDown,
                WrapContents = false,
                AutoScroll = true,
                Padding = new Padding(10, 8, 6, 8)
            };
            var sag = new Panel { Dock = DockStyle.Fill, Padding = new Padding(8) };
            Controls.Add(sag);
            Controls.Add(sol);

            // ---- Tarayıcı ----
            sol.Controls.Add(Baslik("Tarayıcı"));
            _cihaz = new ComboBox { Width = 276, DropDownStyle = ComboBoxStyle.DropDownList };
            sol.Controls.Add(Satir(28, _cihaz));
            _cihazYenile = new Button { Text = "Yenile", Width = 86, Height = 28 };
            _cihazYenile.Click += delegate { CihazlariYenile(); };
            _baglan = new Button { Text = "Bağlan", Width = 86, Height = 28 };
            _baglan.Click += delegate { Baglan(true); };
            sol.Controls.Add(Satir(32, _cihazYenile, _baglan));
            _durum = new Label { Width = 296, Height = 32, ForeColor = Color.DimGray };
            sol.Controls.Add(Satir(34, _durum));

            // ---- Tarama Modu ----
            sol.Controls.Add(Baslik("Tarama Modu"));
            _modOn = new RadioButton { Text = "Ön yüz (tek taraflı)", Width = 250, Height = 20, Checked = true };
            _modCift = new RadioButton { Text = "Çift yüz (dupleks)", Width = 250, Height = 20 };
            _modArka = new RadioButton { Text = "Arka yüz", Width = 250, Height = 20 };
            _modArka.CheckedChanged += delegate { ArkaModuUyarisi(); };
            sol.Controls.Add(Dikey(66, _modOn, _modCift, _modArka));

            // ---- Renk ----
            sol.Controls.Add(Baslik("Renk"));
            _renkli = new RadioButton { Text = "Renkli", Width = 92, Height = 20, Checked = true };
            _gri = new RadioButton { Text = "Gri tonlu", Width = 100, Height = 20 };
            _sb = new RadioButton { Text = "Siyah - Beyaz", Width = 160, Height = 20 };
            sol.Controls.Add(Satir(24, _renkli, _gri));
            sol.Controls.Add(Satir(24, _sb));

            // ---- Çözünürlük / Sayfa Boyutu ----
            sol.Controls.Add(Baslik("Çözünürlük"));
            _dpi = new ComboBox { Width = 96, DropDownStyle = ComboBoxStyle.DropDownList };
            foreach (int d in new int[] { 150, 200, 300, 400, 600 }) _dpi.Items.Add(d.ToString(CultureInfo.InvariantCulture));
            _boyut = new ComboBox { Width = 168, DropDownStyle = ComboBoxStyle.DropDownList };
            foreach (string b in new string[] { "A4", "A5", "Letter", "Legal", "ADF varsayılan" })
                _boyut.Items.Add(b);
            _boyut.SelectedIndexChanged += delegate { OnizlemeleriYenile(); };
            sol.Controls.Add(Satir(28, _dpi, _boyut));

            // ---- JPEG Kalitesi ----
            sol.Controls.Add(Baslik("JPEG Kalitesi"));
            _kalite = new TrackBar { Width = 216, Minimum = 40, Maximum = 95, TickStyle = TickStyle.None };
            _kalite.ValueChanged += delegate { KaliteEtiketle(); };
            _kaliteEtiket = new Label { Width = 58, Height = 22, TextAlign = ContentAlignment.MiddleLeft };
            sol.Controls.Add(Satir(30, _kalite, _kaliteEtiket));

            _dondur = new CheckBox { Text = "Tüm sayfaları 180° döndür", Width = 270, Height = 22 };
            _dondur.CheckedChanged += delegate { TumunuDondur(); };
            sol.Controls.Add(Satir(26, _dondur));

            // ---- PDF Çıktısı ----
            sol.Controls.Add(Baslik("PDF Çıktısı"));
            _klasor = new TextBox { Width = 240, Left = 0 };
            _klasorSec = new Button { Text = "...", Width = 32, Height = 26 };
            _klasorSec.Click += delegate { KlasorSec(); };
            sol.Controls.Add(Satir(30, _klasor, _klasorSec));
            _dosyaAdi = new TextBox { Width = 240 };
            _klasorAc = new Button { Text = "Aç", Width = 32, Height = 26 };
            _klasorAc.Click += delegate { KlasoruAc(); };
            sol.Controls.Add(Satir(30, _dosyaAdi, _klasorAc));

            // ---- Butonlar ----
            _tara = new Button { Text = "TARA", Width = 150, Height = 40, Font = new Font("Segoe UI", 11, FontStyle.Bold) };
            _tara.Click += delegate { TaraBaslat(); };
            _dur = new Button { Text = "Durdur", Width = 86, Height = 40, Enabled = false };
            _dur.Click += delegate { if (_iptal != null) _iptal.Cancel(); };
            sol.Controls.Add(Satir(44, _tara, _dur));

            _pdfYap = new Button { Text = "PDF Oluştur", Width = 150, Height = 32 };
            _pdfYap.Click += delegate { PdfYap(); };
            _pdfAc = new Button { Text = "PDF'i Aç", Width = 86, Height = 32 };
            _pdfAc.Click += delegate { PdfAc(); };
            sol.Controls.Add(Satir(36, _pdfYap, _pdfAc));

            _birlestir = new Button { Text = "PDF Birleştir…", Width = 236, Height = 30 };
            _birlestir.Click += delegate { BirlestirPenceresi(); };
            sol.Controls.Add(Satir(34, _birlestir));
            _temizle = new Button { Text = "Listeyi Temizle", Width = 236, Height = 30 };
            _temizle.Click += delegate { ListeyiTemizle(true); };
            sol.Controls.Add(Satir(34, _temizle));

            // ---- Sağ: önizleme ----
            var listeKabuk = new Panel { Dock = DockStyle.Fill, BorderStyle = BorderStyle.FixedSingle, BackColor = Color.White };
            _liste = new ListView
            {
                Dock = DockStyle.Fill,
                View = View.LargeIcon,
                MultiSelect = true,
                LabelEdit = false,
                HideSelection = false,
                BorderStyle = BorderStyle.None
            };
            _resimler = new ImageList { ImageSize = new Size(OnizlemeEn, OnizlemeBoy), ColorDepth = ColorDepth.Depth32Bit };
            _liste.LargeImageList = _resimler;
            listeKabuk.Controls.Add(_liste);
            sag.Controls.Add(listeKabuk);

            var ara = new Panel { Dock = DockStyle.Top, Height = 40 };
            _sil = new Button { Text = "Sil", Width = 62, Left = 0, Top = 6, Height = 28 };
            _sil.Click += delegate { SeciliSil(); };
            _yukari = new Button { Text = "▲ Yukarı", Width = 78, Left = 68, Top = 6, Height = 28 };
            _yukari.Click += delegate { Tasi(-1); };
            _asagi = new Button { Text = "▼ Aşağı", Width = 78, Left = 150, Top = 6, Height = 28 };
            _asagi.Click += delegate { Tasi(1); };
            _don180 = new Button { Text = "180° Döndür", Width = 100, Left = 232, Top = 6, Height = 28 };
            _don180.Click += delegate { Dondur(180); };
            _don0 = new Button { Text = "0°", Width = 52, Left = 336, Top = 6, Height = 28 };
            _don0.Click += delegate { Dondur(0); };
            ara.Controls.AddRange(new Control[] { _sil, _yukari, _asagi, _don180, _don0 });
            sag.Controls.Add(ara);

            _ilerleme = new ProgressBar { Dock = DockStyle.Bottom, Height = 16, Style = ProgressBarStyle.Continuous };
            sag.Controls.Add(_ilerleme);
        }

        /// <summary>Denetimleri yan yana yerleştiren sabit yükseklikli satır paneline koyar.</summary>
        static Panel Satir(int yukseklik, params Control[] denetimler)
        {
            var p = new Panel { Width = 296, Height = yukseklik, Margin = new Padding(0) };
            int x = 0;
            foreach (var d in denetimler)
            {
                if (d == null) continue;
                d.Location = new Point(x, 0);
                x += d.Width + 4;
                p.Controls.Add(d);
            }
            return p;
        }

        /// <summary>Denetimleri alt alta (hizalı) yerleştiren satır paneline koyar.</summary>
        static Panel Dikey(int yukseklik, params Control[] denetimler)
        {
            var p = new Panel { Width = 296, Height = yukseklik, Margin = new Padding(0) };
            int y = 0;
            foreach (var d in denetimler)
            {
                if (d == null) continue;
                d.Location = new Point(0, y);
                y += d.Height;
                p.Controls.Add(d);
            }
            return p;
        }

        Button _don180, _don0;

        static Label Baslik(string metin)
        {
            return new Label
            {
                Text = metin,
                Width = 296,
                Height = 22,
                TextAlign = ContentAlignment.BottomLeft,
                Font = new Font("Segoe UI", 9, FontStyle.Bold),
                ForeColor = Color.FromArgb(40, 60, 90),
                Margin = new Padding(0, 10, 0, 2)
            };
        }

        void KaliteEtiketle()
        {
            _kaliteEtiket.Text = _kalite.Value.ToString(CultureInfo.InvariantCulture) + " %";
        }

        // ---- Ayarlar <-> arayüz ----

        void DegerleriUygula()
        {
            _modOn.Checked = _ayar.Mod == TaraModu.OnYuz;
            _modCift.Checked = _ayar.Mod == TaraModu.CiftYuz;
            _modArka.Checked = _ayar.Mod == TaraModu.ArkaYuz;
            _renkli.Checked = _ayar.Renk == RenkModu.Renkli;
            _gri.Checked = _ayar.Renk == RenkModu.Gri;
            _sb.Checked = _ayar.Renk == RenkModu.SiyahBeyaz;
            _dpi.SelectedItem = _ayar.Dpi.ToString(CultureInfo.InvariantCulture);
            _boyut.SelectedItem = _ayar.SayfaBoyutu;
            _kalite.Value = Math.Max(_kalite.Minimum, Math.Min(_kalite.Maximum, _ayar.JpegKalite));
            _dondur.Checked = _ayar.Dondur;
            _klasor.Text = _ayar.Klasor;
            _dosyaAdi.Text = _ayar.DosyaAdi;
            KaliteEtiketle();
        }

        void DegerleriAl()
        {
            _ayar.Mod = _modOn.Checked ? TaraModu.OnYuz : (_modArka.Checked ? TaraModu.ArkaYuz : TaraModu.CiftYuz);
            _ayar.Renk = _renkli.Checked ? RenkModu.Renkli : (_gri.Checked ? RenkModu.Gri : RenkModu.SiyahBeyaz);
            int d;
            if (int.TryParse(Convert.ToString(_dpi.SelectedItem), NumberStyles.None, CultureInfo.InvariantCulture, out d)) _ayar.Dpi = d;
            _ayar.SayfaBoyutu = Convert.ToString(_boyut.SelectedItem);
            _ayar.JpegKalite = _kalite.Value;
            _ayar.Dondur = _dondur.Checked;
            _ayar.Klasor = _klasor.Text;
            _ayar.DosyaAdi = _dosyaAdi.Text;
            if (_cihaz.SelectedItem is Cihaz) _ayar.CihazId = ((Cihaz)_cihaz.SelectedItem).DeviceId;
            _ayar.Kaydet();
        }

        void CihazlariYenile()
        {
            string secili = _ayar.CihazId;
            _cihaz.Items.Clear();
            List<Cihaz> liste;
            try { liste = WiaTarayici.Cihazlari(); }
            catch (Exception ex)
            {
                MessageBox.Show(this, "Tarayıcılar okunamadı:\r\n" + ex.Message, "Belge Tarayıcı", MessageBoxButtons.OK, MessageBoxIcon.Error);
                return;
            }
            int seciliIdx = -1;
            foreach (var c in liste)
            {
                _cihaz.Items.Add(c);
                if (c.DeviceId == secili) seciliIdx = _cihaz.Items.Count - 1;
            }
            if (_cihaz.Items.Count == 0)
            {
                _durum.Text = "WIA üzerinden erişilebilir tarayıcı bulunamadı.";
                return;
            }
            if (seciliIdx < 0) seciliIdx = 0;
            _cihaz.SelectedIndex = seciliIdx;
            _ayar.CihazId = ((Cihaz)_cihaz.SelectedItem).DeviceId;
            _ayar.Kaydet();
            Baglan(false);
        }

        void Baglan(bool gosterHata)
        {
            if (!(_cihaz.SelectedItem is Cihaz)) return;
            var c = (Cihaz)_cihaz.SelectedItem;
            if (_tarayici != null) { _tarayici.Dispose(); _tarayici = null; }
            try
            {
                _tarayici = new WiaTarayici();
                _tarayici.Baglan(c.DeviceId);
                _durum.Text = c.Ad + " — " + _tarayici.DurumMetni();
                _durum.ForeColor = (_tarayici.YetenekCiftYuz() != 0) ? Color.FromArgb(0, 110, 40) : Color.FromArgb(160, 70, 0);
                _modCift.Enabled = _modArka.Enabled = _tarayici.YetenekCiftYuz() != 0;
                if (!_modCift.Enabled) _modOn.Checked = true;
                _ayar.CihazId = c.DeviceId;
                _ayar.Kaydet();
            }
            catch (Exception ex)
            {
                _durum.Text = "Bağlanılamadı";
                if (gosterHata)
                    MessageBox.Show(this, ex.Message, "Bağlantı hatası", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }

        void ArkaModuUyarisi()
        {
            if (_modArka.Checked)
                MessageBox.Show(this,
                    "Bu sürücüde WIA üzerinden yalnızca arka yüz besleme modu yok.\r\n\r\n" +
                    "Çift yüz moduyla tarayıp sağdaki listeden ön yüzleri silmek en sağlıklı yol.",
                    "Arka yüz modu", MessageBoxButtons.OK, MessageBoxIcon.Information);
        }

        // ---- Ölçüler ----

        void SayfaOlculeri(out int genislikPx, out int yukseklikPx, out double wPt, out double hPt)
        {
            genislikPx = 0; yukseklikPx = 0;
            wPt = 595.276; hPt = 841.89;              // A4
            string s = Convert.ToString(_boyut.SelectedItem);
            double mmG, mmY;
            if (s == "A5") { mmG = 148; mmY = 210; }
            else if (s == "Letter") { mmG = 215.9; mmY = 279.4; }
            else if (s == "Legal") { mmG = 215.9; mmY = 355.6; }
            else if (s == "A4") { mmG = 210; mmY = 297; }
            else { return; }                          // ADF varsayılanı

            int dpi = 300;
            int.TryParse(Convert.ToString(_dpi.SelectedItem), NumberStyles.None, CultureInfo.InvariantCulture, out dpi);
            genislikPx = (int)Math.Round(mmG / 25.4 * dpi);
            yukseklikPx = (int)Math.Round(mmY / 25.4 * dpi);
            wPt = mmG / 25.4 * 72.0;
            hPt = mmY / 25.4 * 72.0;
        }

        // ---- Tarama ----

        void TaraBaslat()
        {
            if (_tarayici == null || !_tarayici.Baglandi)
            {
                MessageBox.Show(this, "Önce tarayıcıya bağlanın.", "Belge Tarayıcı", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            DegerleriAl();

            int gw, gy; double wpt, hpt;
            SayfaOlculeri(out gw, out gy, out wpt, out hpt);

            string gecici = Path.Combine(Path.GetTempPath(), "BelgeTarayici",
                Donusum.TurkceTarih(DateTime.Now) + "_" + Guid.NewGuid().ToString("N").Substring(0, 6));
            Directory.CreateDirectory(gecici);

            var a = new TaramaAyarlari
            {
                CihazId = _ayar.CihazId,
                Mod = _ayar.Mod,
                Renk = _ayar.Renk,
                Dpi = _ayar.Dpi,
                SayfaGenislikPx = gw,
                SayfaYukseklikPx = gy,
                JpegKalite = _ayar.JpegKalite,
                GeciciKlasor = gecici
            };

            SetCalisiyor(true);
            _ilerleme.Style = ProgressBarStyle.Marquee;
            _iptal = new CancellationTokenSource();

            var tarayici = _tarayici;
            _isParcaci = new Thread(delegate ()
            {
                try
                {
                    tarayici.Tara(a, delegate (TaramaOlayi e)
                    {
                        try
                        {
                            BeginInvoke((MethodInvoker)delegate { TaramaOlayiIsle(e, wpt, hpt); });
                        }
                        catch { }
                    }, _iptal.Token);
                }
                catch (Exception ex)
                {
                    try
                    {
                        BeginInvoke((MethodInvoker)delegate
                        {
                            _ilerleme.Style = ProgressBarStyle.Continuous;
                            _ilerleme.Value = 0;
                            SetCalisiyor(false);
                            _durum.ForeColor = Color.Firebrick;
                            _durum.Text = "Tarama durdu";
                            MessageBox.Show(this, ex.Message, "Tarama hatası", MessageBoxButtons.OK, MessageBoxIcon.Error);
                        });
                    }
                    catch { }
                }
            });
            _isParcaci.SetApartmentState(ApartmentState.STA);
            _isParcaci.IsBackground = true;
            _isParcaci.Start();
        }

        void TaramaOlayiIsle(TaramaOlayi e, double wpt, double hpt)
        {
            if (e.Bitti)
            {
                _ilerleme.Style = ProgressBarStyle.Continuous;
                _ilerleme.Value = 0;
                SetCalisiyor(false);
                _durum.Text = e.Mesaj + " — toplam " + _sayfalar.Count + " sayfa";
                if (_sayfalar.Count > 0) { _pdfYap.Focus(); }
                return;
            }
            var sb = new SayfaBilgi
            {
                DosyaYolu = e.DosyaYolu,
                Dpi = _ayar.Dpi,
                SayfaGenislikPt = wpt,
                SayfaYukseklikPt = hpt,
                Donme = _dondur.Checked ? 180 : 0
            };
            try
            {
                var img = OnizlemeUret(sb);
                OnizlemeyiDoldur(sb);
                ListeyeEkle(sb, img);
            }
            catch (Exception ex)
            {
                _durum.Text = "Önizleme oluşturulamadı: " + ex.Message;
            }
        }

        void OnizlemeyiDoldur(SayfaBilgi sb)
        {
            try
            {
                if (sb.DosyaYolu.EndsWith(Donusum.IkiliUzanti, StringComparison.OrdinalIgnoreCase))
                {
                    byte[] d = File.ReadAllBytes(sb.DosyaYolu);
                    sb.Genislik = BitConverter.ToInt32(d, 5);
                    sb.Yukseklik = BitConverter.ToInt32(d, 9);
                }
                else
                {
                    using (var b = new Bitmap(sb.DosyaYolu)) { sb.Genislik = b.Width; sb.Yukseklik = b.Height; }
                }
            }
            catch { }
        }

        void ListeyeEkle(SayfaBilgi sb, Image onizleme)
        {
            var oge = new ListeOgesi { Bilgi = sb, No = _sayfalar.Count + 1 };
            _sayfalar.Add(oge);
            _resimler.Images.Add(onizleme);
            var li = new ListViewItem(sb.DosyaYolu, _resimler.Images.Count - 1);
            li.Tag = oge;
            li.Text = string.Format(CultureInfo.InvariantCulture, "Sayfa {0}", oge.No);
            _liste.Items.Add(li);
            _liste.EnsureVisible(_liste.Items.Count - 1);
        }

        void SetCalisiyor(bool calisiyor)
        {
            _tara.Enabled = !calisiyor;
            _dur.Enabled = calisiyor;
            _pdfYap.Enabled = !calisiyor;
            _birlestir.Enabled = !calisiyor;
            _temizle.Enabled = !calisiyor;
            _cihaz.Enabled = !calisiyor;
            _baglan.Enabled = !calisiyor;
            _modOn.Enabled = !calisiyor;
            _modCift.Enabled = !calisiyor && _tarayici != null && _tarayici.YetenekCiftYuz() != 0;
            _modArka.Enabled = !calisiyor && _tarayici != null && _tarayici.YetenekCiftYuz() != 0;
            _dpi.Enabled = !calisiyor;
            _boyut.Enabled = !calisiyor;
            _kalite.Enabled = !calisiyor;
            _sil.Enabled = !calisiyor;
            _yukari.Enabled = !calisiyor;
            _asagi.Enabled = !calisiyor;
            _don180.Enabled = !calisiyor;
            _don0.Enabled = !calisiyor;
        }

        static Image OnizlemeUret(SayfaBilgi sb)
        {
            Image img = Donusum.Onizleme(sb.DosyaYolu, OnizlemeEn);
            if (sb.Donme == 180) img.RotateFlip(RotateFlipType.Rotate180FlipNone);
            return img;
        }

        void TumunuDondur()
        {
            foreach (var oge in _sayfalar) oge.Bilgi.Donme = _dondur.Checked ? 180 : 0;
            OnizlemeleriYenile();
        }

        void OnizlemeleriYenile()
        {
            int gw, gy; double wpt, hpt;
            SayfaOlculeri(out gw, out gy, out wpt, out hpt);
            _resimler.Images.Clear();
            _liste.Items.Clear();
            var yeniler = new List<ListeOgesi>();
            for (int i = 0; i < _sayfalar.Count; i++)
            {
                var oge = _sayfalar[i];
                oge.No = i + 1;
                oge.Bilgi.SayfaGenislikPt = wpt;
                oge.Bilgi.SayfaYukseklikPt = hpt;
                try
                {
                    var img = OnizlemeUret(oge.Bilgi);
                    _resimler.Images.Add(img);
                    var li = new ListViewItem(oge.Bilgi.DosyaYolu, _resimler.Images.Count - 1);
                    li.Tag = oge;
                    li.Text = string.Format(CultureInfo.InvariantCulture, "Sayfa {0}", oge.No);
                    _liste.Items.Add(li);
                    yeniler.Add(oge);
                }
                catch { }
            }
            _sayfalar.Clear();
            _sayfalar.AddRange(yeniler);
        }

        // ---- Liste işlemleri ----

        void SeciliSil()
        {
            if (_liste.SelectedItems.Count == 0) return;
            foreach (ListViewItem li in _liste.SelectedItems)
            {
                var oge = li.Tag as ListeOgesi;
                if (oge == null) continue;
                _silinenDosyalar.Add(oge.Bilgi.DosyaYolu);
                _sayfalar.Remove(oge);
            }
            for (int i = 0; i < _sayfalar.Count; i++) _sayfalar[i].No = i + 1;
            OnizlemeleriYenile();
            _durum.Text = _sayfalar.Count + " sayfa kaldı";
        }

        void Tasi(int yon)
        {
            if (_liste.SelectedItems.Count != 1) return;
            var oge = _liste.SelectedItems[0].Tag as ListeOgesi;
            if (oge == null) return;
            int i = _sayfalar.IndexOf(oge);
            int j = i + yon;
            if (i < 0 || j < 0 || j >= _sayfalar.Count) return;
            _sayfalar.RemoveAt(i);
            _sayfalar.Insert(j, oge);
            for (int k = 0; k < _sayfalar.Count; k++) _sayfalar[k].No = k + 1;
            OnizlemeleriYenile();
            for (int k = 0; k < _liste.Items.Count; k++)
                if (_liste.Items[k].Tag == oge) { _liste.Items[k].Selected = true; _liste.EnsureVisible(k); break; }
        }

        void Dondur(int aci)
        {
            if (_liste.SelectedItems.Count == 0) return;
            foreach (ListViewItem li in _liste.SelectedItems)
            {
                var oge = li.Tag as ListeOgesi;
                if (oge != null) oge.Bilgi.Donme = aci;
            }
            OnizlemeleriYenile();
        }

        void ListeyiTemizle(bool onay)
        {
            if (_sayfalar.Count == 0) return;
            if (onay)
            {
                var cevap = MessageBox.Show(this,
                    _sayfalar.Count + " sayfa silinsin mi? Geçici görüntü dosyaları da temizlenecek.",
                    "Temizle", MessageBoxButtons.YesNo, MessageBoxIcon.Question);
                if (cevap != DialogResult.Yes) return;
            }
            foreach (var o in _sayfalar) DosyaSil(o.Bilgi.DosyaYolu);
            foreach (var d in _silinenDosyalar) DosyaSil(d);
            _silinenDosyalar.Clear();
            _sayfalar.Clear();
            _liste.Items.Clear();
            _resimler.Images.Clear();
            _durum.Text = "Liste boş";
        }

        static void DosyaSil(string yol)
        {
            try { if (File.Exists(yol)) File.Delete(yol); } catch { }
        }

        // ---- PDF ----

        string CiktiYolu()
        {
            string ad = string.IsNullOrEmpty(_dosyaAdi.Text) ? "Tarama" : _dosyaAdi.Text.Trim();
            foreach (char g in Path.GetInvalidFileNameChars()) ad = ad.Replace(g, '_');
            if (!ad.EndsWith(".pdf", StringComparison.OrdinalIgnoreCase)) ad += ".pdf";
            return Path.Combine(string.IsNullOrEmpty(_klasor.Text) ? "." : _klasor.Text, ad);
        }

        void PdfYap()
        {
            if (_sayfalar.Count == 0)
            {
                MessageBox.Show(this, "Listede sayfa yok.", "Belge Tarayıcı", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            DegerleriAl();
            string yol = CiktiYolu();
            try
            {
                if (File.Exists(yol))
                {
                    var cevap = MessageBox.Show(this, yol + "\r\n\r\nDosya zaten var. Üzerine yazılsın mı?",
                        "PDF Oluştur", MessageBoxButtons.YesNo, MessageBoxIcon.Warning);
                    if (cevap != DialogResult.Yes) return;
                }
                string klasor = Path.GetDirectoryName(Path.GetFullPath(yol));
                if (!string.IsNullOrEmpty(klasor)) Directory.CreateDirectory(klasor);

                Cursor = Cursors.WaitCursor;
                var kopya = new List<SayfaBilgi>(_sayfalar.Count);
                foreach (var o in _sayfalar) kopya.Add(o.Bilgi);
                PdfYazici.Yaz(yol, kopya, Path.GetFileNameWithoutExtension(yol));

                _sonCikti = yol;
                _durum.Text = "PDF oluşturuldu: " + yol;
                var cevap2 = MessageBox.Show(this,
                    "PDF oluşturuldu:\r\n" + yol + "\r\n\r\nŞimdi açılsın mı?",
                    "Tamam", MessageBoxButtons.YesNo, MessageBoxIcon.Information);
                if (cevap2 == DialogResult.Yes) PdfAc();
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, "PDF oluşturulamadı:\r\n" + ex.Message, "Hata", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
            finally { Cursor = Cursors.Default; }
        }

        void PdfAc()
        {
            string yol = string.IsNullOrEmpty(_sonCikti) ? CiktiYolu() : _sonCikti;
            if (!File.Exists(yol))
            {
                MessageBox.Show(this, "Dosya bulunamadı:\r\n" + yol, "Belge Tarayıcı", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            try { ProcessStartInfo psi = new ProcessStartInfo(yol); psi.UseShellExecute = true; Process.Start(psi); }
            catch (Exception ex) { MessageBox.Show(this, ex.Message, "Açılamadı", MessageBoxButtons.OK, MessageBoxIcon.Warning); }
        }

        void KlasorSec()
        {
            using (var dlg = new FolderBrowserDialog())
            {
                dlg.SelectedPath = _klasor.Text;
                dlg.Description = "PDF'lerin kaydedileceği klasör";
                if (dlg.ShowDialog(this) == DialogResult.OK) _klasor.Text = dlg.SelectedPath;
            }
        }

        void KlasoruAc()
        {
            string k = _klasor.Text;
            try
            {
                if (!Directory.Exists(k)) Directory.CreateDirectory(k);
                ProcessStartInfo psi = new ProcessStartInfo(k); psi.UseShellExecute = true; Process.Start(psi);
            }
            catch (Exception ex) { MessageBox.Show(this, ex.Message, "Açılamadı", MessageBoxButtons.OK, MessageBoxIcon.Warning); }
        }

        void BirlestirPenceresi()
        {
            using (var f = new BirlestirForm(_ayar.Klasor))
            {
                if (f.ShowDialog(this) == DialogResult.OK) _durum.Text = f.Bildirim;
            }
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (_iptal != null) _iptal.Cancel();
            DegerleriAl();
            _ayar.Kaydet();
            if (_isParcaci != null && _isParcaci.IsAlive)
            {
                _isParcaci.Join(1500);
            }
            if (_tarayici != null) _tarayici.Dispose();
            ListeyiTemizle(false);
            base.OnFormClosing(e);
        }
    }
}