// YA-NEC: pulsante «Esporta per YA-PROP» nella fascia dei Diagrammi, visibile da Lobi, Terreno reale e tutte le altre voci (richiesta di
// IC8TEM del 23/12/2026: l'esportazione del lobo stava in fondo alla colonna del Terreno reale e non si trovava).
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Avalonia.Controls;
using Avalonia.Platform.Storage;
using YaNec.Engine;

namespace YaNec
{
    public partial class MainWindow
    {
        Button BottoneYaProp()
        {
            Button b = Btn("Esporta per YA-PROP", true);
            ToolTip.SetTip(b, "Salva il diagramma intero dell'antenna in file da importare in YA-PROP, uno per banda. Le altre bande, armoniche comprese, si calcolano con lo stesso modello.");
            b.Click += (s, e) => EsportaPerYaProp();
            return b;
        }

        /// <summary>Nome dell'antenna: quello del file del modello, altrimenti il primo commento CM; e' il nome che si vede in YA-PROP.</summary>
        static string NomeAntenna(RunResult r)
        {
            string n = r == null || r.Model == null ? "" : Path.GetFileNameWithoutExtension(r.Model.FileName ?? "");
            if (n.Length == 0 && r != null && r.Model != null) n = r.Model.Comments.Select(c => (c ?? "").Trim()).FirstOrDefault(c => c.Length > 0) ?? "";
            n = n.Replace(';', ',').Replace('\r', ' ').Replace('\n', ' ').Trim();
            return n.Length == 0 ? "antenna" : n.Length > 60 ? n.Substring(0, 60).Trim() : n;
        }

        /// <summary>Finestrella con il nome da dare all'antenna e le bande da calcolare; null = annullato.</summary>
        async System.Threading.Tasks.Task<Tuple<string, List<int>>> ChiediEsportaYaProp(string proposto, int banda)
        {
            Tuple<string, List<int>> esito = null;
            TextBox t = new TextBox { Text = proposto, MaxLength = 60, MinWidth = 340 };
            Button ok = Btn("Esporta", true), no = Btn("Annulla", false), tutte = Btn("Tutte le bande", false);
            StackPanel riga = new StackPanel { Orientation = Avalonia.Layout.Orientation.Horizontal, HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Right };
            riga.Children.Add(no); riga.Children.Add(ok);
            StackPanel p = new StackPanel { Margin = new Avalonia.Thickness(16), Spacing = 8 };
            p.Children.Add(new TextBlock { Text = Lang.T("Nome dell'antenna: e' quello che si vede in YA-PROP. Usa lo stesso nome per tutte le bande della stessa antenna."), TextWrapping = Avalonia.Media.TextWrapping.Wrap, MaxWidth = 400 });
            p.Children.Add(t);
            p.Children.Add(new TextBlock { Text = Lang.T("Bande da calcolare, armoniche comprese:"), TextWrapping = Avalonia.Media.TextWrapping.Wrap, MaxWidth = 400 });
            WrapPanel wb = new WrapPanel { MaxWidth = 400 };
            List<CheckBox> cb = new List<CheckBox>();
            for (int i = 0; i < Engine.EsportaYaProp.Bande.Length; i++) { CheckBox c = new CheckBox { Content = Engine.EsportaYaProp.Bande[i], IsChecked = i == banda, Width = 76 }; cb.Add(c); wb.Children.Add(c); }
            p.Children.Add(wb); p.Children.Add(tutte); p.Children.Add(riga);
            Window w = new Window { Title = Lang.T("Esporta per YA-PROP"), Content = p, SizeToContent = SizeToContent.WidthAndHeight, CanResize = false, WindowStartupLocation = WindowStartupLocation.CenterOwner, Icon = Icon, Background = Background };
            Action conferma = () =>
            {
                string n = (t.Text ?? "").Replace(';', ',').Trim(); List<int> l = Enumerable.Range(0, cb.Count).Where(i => cb[i].IsChecked == true).ToList();
                if (n.Length > 0 && l.Count > 0) { esito = Tuple.Create(n, l); w.Close(); }
            };
            ok.Content = Lang.T("Esporta"); no.Content = Lang.T("Annulla"); tutte.Content = Lang.T("Tutte le bande");
            ok.Click += (s, e) => conferma(); no.Click += (s, e) => w.Close(); tutte.Click += (s, e) => { foreach (CheckBox c in cb) c.IsChecked = true; };
            t.KeyDown += (s, e) => { if (e.Key == Avalonia.Input.Key.Enter) conferma(); };
            w.Opened += (s, e) => { t.Focus(); t.SelectAll(); };
            await w.ShowDialog(this);
            return esito;
        }

        bool esportaYaPropInCorso;

        async void EsportaPerYaProp()
        {
            RunResult r = run;
            if (esportaYaPropInCorso) return;
            if (r == null || r.Engine == null || r.Model == null) { Status(Lang.T("Calcola prima il modello: il diagramma da esportare viene dal NEC."), true); return; }
            esportaYaPropInCorso = true;
            try
            {
                int banda = Engine.EsportaYaProp.Banda(r.FreqMHz);
                // centro dell'antenna: la prima sorgente, altrimenti la media dei segmenti (come nel Terreno reale)
                SegmentGeometry sg = r.Geometry;
                double z = 0;
                int seg = r.Sources.Count > 0 ? r.Sources[0].Segment - 1 : -1;
                if (sg != null && seg >= 0 && seg < sg.N) z = sg.CenterZ(seg);
                else if (sg != null && sg.N > 0) { for (int i = 0; i < sg.N; i++) z += sg.CenterZ(i); z /= sg.N; }
                bool suolo = r.Model.Ground.Kind != GroundKind.FreeSpace;
                Tuple<string, List<int>> q = await ChiediEsportaYaProp(NomeAntenna(r), banda);
                if (q == null) return;
                string nome = q.Item1, baseNome = string.Concat(nome.Split(Path.GetInvalidFileNameChars()));
                Func<double, string> file = f => baseNome + "_" + f.ToString("0.000", System.Globalization.CultureInfo.InvariantCulture) + "MHz.yaprop.csv";
                Func<int, double> freq = b => b == banda ? r.FreqMHz : Engine.EsportaYaProp.BandeMHz[b];

                IStorageFile uno = null; IStorageFolder cart = null;
                if (q.Item2.Count == 1)
                    uno = await StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
                    {
                        Title = Lang.T("Esporta per YA-PROP"), DefaultExtension = "csv", SuggestedFileName = file(freq(q.Item2[0])),
                        FileTypeChoices = new[] { new FilePickerFileType("CSV") { Patterns = new[] { "*.csv" } } }
                    });
                else
                {
                    IReadOnlyList<IStorageFolder> d = await StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions { Title = Lang.T("Cartella per i file di YA-PROP") });
                    if (d.Count > 0) cart = d[0];
                    if (cart != null)
                    {
                        string via = cart.TryGetLocalPath();
                        foreach (int b in q.Item2)
                        {
                            string v = via == null ? null : Path.Combine(via, file(freq(b)));
                            if (v != null && File.Exists(v)) { if (!await SalvaConNome.ChiediSovrascrivi(this, v)) return; break; }   // una domanda sola per tutta l'antenna
                        }
                    }
                }
                if (uno == null && cart == null) return;

                double phi = await System.Threading.Tasks.Task.Run(() => Engine.EsportaYaProp.AzimutZero(r));
                List<string> fatte = new List<string>(), errori = new List<string>();
                foreach (int b in q.Item2)
                {
                    double f = freq(b);
                    Status(Lang.F("Esporta per YA-PROP: calcolo {0}…", Engine.EsportaYaProp.Bande[b]));
                    try
                    {
                        RunResult rb = b == banda ? r : null;
                        string testo = await System.Threading.Tasks.Task.Run(() =>
                        {
                            if (rb == null) rb = Engine.EsportaYaProp.Calcola(r.Model, f);
                            return Engine.EsportaYaProp.Crea(rb.Engine, nome, f, phi, z, suolo, rb.Swr);
                        });
                        IStorageFile fl = uno ?? await cart.CreateFileAsync(file(f));
                        if (fl == null) throw new IOException(file(f));
                        using (Stream st = await fl.OpenWriteAsync())
                        {
                            try { st.SetLength(0); } catch (NotSupportedException) { }
                            using (StreamWriter w = new StreamWriter(st)) w.Write(testo);
                        }
                        fatte.Add(Engine.EsportaYaProp.Bande[b] + " (" + Lang.T("ROS") + " " + (rb.Swr > 99 ? ">99" : FN(rb.Swr, 1)) + ")");
                    }
                    catch (Exception ex) { errori.Add(Engine.EsportaYaProp.Bande[b] + ": " + ex.Message); }
                }
                string esito = fatte.Count == 0 ? "" : Lang.F("File per YA-PROP pronti: {0}", string.Join(", ", fatte));
                Status((esito + " " + string.Join("; ", errori)).Trim(), errori.Count > 0);
            }
            catch (Exception ex) { Status(Lang.T("Esporta per YA-PROP") + ": " + ex.Message, true); }
            finally { esportaYaPropInCorso = false; }
        }
    }
}
