using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Windows.Forms;

namespace BelgeTarayici
{
    /// <summary>Birden çok PDF dosyasını seçip tek PDF'e birleştirir.</summary>
    public sealed class BirlestirForm : Form
    {
        readonly List<string> _dosyalar = new List<string>();
        ListView _liste;
        Button _ekle, _ekleCok, _cikar, _yukari, _asagi, _birlestir;
        Label _durum;

        public string Bildirim { get; private set; }

        public BirlestirForm(string varsayilanKlasor)
        {
            Text = "PDF Birleştir";
            ClientSize = new Size(640, 460);
            StartPosition = FormStartPosition.CenterParent;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MinimizeBox = false;
            MaximizeBox = false;
            Build();
            if (!string.IsNullOrEmpty(varsayilanKlasor) && Directory.Exists(varsayilanKlasor)) BaslangicKlasoru = varsayilanKlasor;
        }

        public string BaslangicKlasoru { get; private set; }

        void Build()
        {
            _liste = new ListView
            {
                Left = 10, Top = 10, Width = 620, Height = 340,
                View = View.Details, FullRowSelect = true, HideSelection = false,
                GridLines = true, HeaderStyle = ColumnHeaderStyle.Clickable
            };
            _liste.Columns.Add("Dosya", 420);
            _liste.Columns.Add("Boyut", 90, HorizontalAlignment.Right);
            _liste.Columns.Add("Sayfa", 60, HorizontalAlignment.Right);
            Controls.Add(_liste);

            int y = 358;
            _ekle = new Button { Text = "Ekle…", Left = 10, Top = y, Width = 90 };
            _ekle.Click += delegate { Ekle(false); };
            _ekleCok = new Button { Text = "Klasör…", Left = 106, Top = y, Width = 90 };
            _ekleCok.Click += delegate { Ekle(true); };
            _cikar = new Button { Text = "Çıkar", Left = 202, Top = y, Width = 70 };
            _cikar.Click += delegate { Cikar(); };
            _yukari = new Button { Text = "▲", Left = 278, Top = y, Width = 36 };
            _yukari.Click += delegate { Tasi(-1); };
            _asagi = new Button { Text = "▼", Left = 318, Top = y, Width = 36 };
            _asagi.Click += delegate { Tasi(1); };
            Controls.AddRange(new Control[] { _ekle, _ekleCok, _cikar, _yukari, _asagi });

            _birlestir = new Button { Text = "Birleştir…", Left = 470, Top = y, Width = 160, Height = 30, Font = new Font("Segoe UI", 9, FontStyle.Bold) };
            _birlestir.Click += delegate { Birlestir(); };
            Controls.Add(_birlestir);

            _durum = new Label { Left = 10, Top = y + 36, Width = 620, Height = 34, ForeColor = Color.DimGray };
            Controls.Add(_durum);

            _liste.DoubleClick += delegate { Birlestir(); };
            AcceptButton = _birlestir;
        }

        void Ekle(bool klasor)
        {
            if (klasor)
            {
                using (var dlg = new FolderBrowserDialog { Description = "PDF klasörü" })
                {
                    if (!string.IsNullOrEmpty(BaslangicKlasoru)) dlg.SelectedPath = BaslangicKlasoru;
                    if (dlg.ShowDialog(this) != DialogResult.OK) return;
                    var dosyalar = Directory.GetFiles(dlg.SelectedPath, "*.pdf");
                    Array.Sort(dosyalar);
                    foreach (var d in dosyalar) EkleDosya(d);
                }
            }
            else
            {
                using (var dlg = new OpenFileDialog
                {
                    Title = "Birleştirilecek PDF dosyaları",
                    Filter = "PDF dosyaları (*.pdf)|*.pdf|Tüm dosyalar (*.*)|*.*",
                    Multiselect = true
                })
                {
                    if (dlg.ShowDialog(this) != DialogResult.OK) return;
                    foreach (var d in dlg.FileNames) EkleDosya(d);
                }
            }
            ListeyiYenile();
        }

        void EkleDosya(string yol)
        {
            if (_dosyalar.Contains(yol)) return;
            _dosyalar.Add(yol);
        }

        void Cikar()
        {
            foreach (ListViewItem li in _liste.SelectedItems)
            {
                int i = li.Index;
                if (i >= 0 && i < _dosyalar.Count) _dosyalar.RemoveAt(i);
            }
            ListeyiYenile();
        }

        void Tasi(int yon)
        {
            if (_liste.SelectedItems.Count != 1) return;
            int i = _liste.SelectedItems[0].Index;
            int j = i + yon;
            if (i < 0 || j < 0 || j >= _dosyalar.Count) return;
            string t = _dosyalar[i];
            _dosyalar.RemoveAt(i);
            _dosyalar.Insert(j, t);
            ListeyiYenile();
            for (int k = 0; k < _liste.Items.Count; k++)
                if (_liste.Items[k].Tag as string == t) { _liste.Items[k].Selected = true; break; }
        }

        void ListeyiYenile()
        {
            int secili = _liste.SelectedItems.Count == 1 ? _liste.SelectedItems[0].Index : -1;
            _liste.Items.Clear();
            for (int i = 0; i < _dosyalar.Count; i++)
            {
                string yol = _dosyalar[i];
                var li = new ListViewItem((i + 1) + ".  " + Path.GetFileName(yol));
                li.SubItems.Add(Boyut(yol));
                li.SubItems.Add(SayfaSayisi(yol));
                li.Tag = yol;
                _liste.Items.Add(li);
            }
            if (secili >= 0 && secili < _liste.Items.Count) _liste.Items[secili].Selected = true;
            _durum.Text = _dosyalar.Count + " dosya seçildi";
            _birlestir.Enabled = _dosyalar.Count >= 1;
        }

        static string Boyut(string yol)
        {
            try
            {
                long b = new FileInfo(yol).Length;
                if (b >= 1024 * 1024) return (b / 1024.0 / 1024.0).ToString("0.0", CultureInfo.InvariantCulture) + " MB";
                if (b >= 1024) return (b / 1024.0).ToString("0", CultureInfo.InvariantCulture) + " KB";
                return b.ToString(CultureInfo.InvariantCulture) + " B";
            }
            catch { return "?"; }
        }

        static string SayfaSayisi(string yol)
        {
            try
            {
                var b = new PdfBelge();
                b.Yuke(yol);
                return b.Sayfalar().Count.ToString(CultureInfo.InvariantCulture);
            }
            catch { return "?"; }
        }

        void Birlestir()
        {
            if (_dosyalar.Count == 0) return;
            using (var dlg = new SaveFileDialog
            {
                Title = "Birleşik PDF",
                Filter = "PDF dosyası (*.pdf)|*.pdf",
                FileName = "Birlesik_" + Donusum.TurkceTarih(DateTime.Now) + ".pdf",
                InitialDirectory = _dosyalar.Count > 0 ? Path.GetDirectoryName(_dosyalar[0]) : null
            })
            {
                if (dlg.ShowDialog(this) != DialogResult.OK) return;
                Cursor = Cursors.WaitCursor;
                try
                {
                    PdfBirlestirici.Birlestir(_dosyalar, dlg.FileName, null);
                    Bildirim = "Birleştirildi: " + dlg.FileName;
                    MessageBox.Show(this, "Oluşturuldu:\r\n" + dlg.FileName, "PDF Birleştir",
                        MessageBoxButtons.OK, MessageBoxIcon.Information);
                    DialogResult = DialogResult.OK;
                    Close();
                }
                catch (Exception ex)
                {
                    _durum.ForeColor = Color.Red;
                    _durum.Text = "Birleştirilemedi: " + ex.Message;
                    MessageBox.Show(this, "Birleştirilemedi:\r\n" + ex.Message, "Hata", MessageBoxButtons.OK, MessageBoxIcon.Error);
                }
                finally { Cursor = Cursors.Default; }
            }
        }
    }
}