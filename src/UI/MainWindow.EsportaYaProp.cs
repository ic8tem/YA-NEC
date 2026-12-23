// YA-NEC: pulsante «Esporta per YA-PROP» nella fascia dei Diagrammi, visibile da Lobi, Terreno reale e tutte le altre voci (richiesta di
// IC8TEM del 23/12/2026: l'esportazione del lobo stava in fondo alla colonna del Terreno reale e non si trovava).
using System;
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
            ToolTip.SetTip(b, "Salva il diagramma intero dell'antenna alla frequenza calcolata (tutte le direzioni, le due polarizzazioni e l'altezza) in un file da importare in YA-PROP: La mia stazione, Lobi di YA-NEC. Un file per ogni banda: cambia frequenza, ricalcola ed esporta di nuovo.");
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

        /// <summary>Finestrella con il nome da dare all'antenna; null = annullato.</summary>
        async System.Threading.Tasks.Task<string> ChiediNomeAntenna(string proposto)
        {
            string esito = null;
            TextBox t = new TextBox { Text = proposto, MaxLength = 60, MinWidth = 340 };
            Button ok = Btn("Esporta", true), no = Btn("Annulla", false);
            StackPanel riga = new StackPanel { Orientation = Avalonia.Layout.Orientation.Horizontal, HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Right };
            riga.Children.Add(no); riga.Children.Add(ok);
            StackPanel p = new StackPanel { Margin = new Avalonia.Thickness(16), Spacing = 8 };
            p.Children.Add(new TextBlock { Text = Lang.T("Nome dell'antenna: e' quello che si vede in YA-PROP. Usa lo stesso nome per tutte le bande della stessa antenna."), TextWrapping = Avalonia.Media.TextWrapping.Wrap, MaxWidth = 400 });
            p.Children.Add(t); p.Children.Add(riga);
            Window w = new Window { Title = Lang.T("Esporta per YA-PROP"), Content = p, SizeToContent = SizeToContent.WidthAndHeight, CanResize = false, WindowStartupLocation = WindowStartupLocation.CenterOwner, Icon = Icon, Background = Background };
            Action conferma = () => { string n = (t.Text ?? "").Replace(';', ',').Trim(); if (n.Length > 0) { esito = n; w.Close(); } };
            ok.Content = Lang.T("Esporta"); no.Content = Lang.T("Annulla");
            ok.Click += (s, e) => conferma(); no.Click += (s, e) => w.Close();
            t.KeyDown += (s, e) => { if (e.Key == Avalonia.Input.Key.Enter) conferma(); };
            w.Opened += (s, e) => { t.Focus(); t.SelectAll(); };
            await w.ShowDialog(this);
            return esito;
        }

        async void EsportaPerYaProp()
        {
            RunResult r = run;
            if (r == null || r.Engine == null || r.Model == null) { Status(Lang.T("Calcola prima il modello: il diagramma da esportare viene dal NEC."), true); return; }
            try
            {
                double mhz = r.FreqMHz;
                if (mhz < 1.7 || mhz > 30) { Status(Lang.T("YA-PROP usa i lobi da 160 a 10 m: calcola il modello su una di quelle bande."), true); return; }
                // centro dell'antenna: la prima sorgente, altrimenti la media dei segmenti (come nel Terreno reale)
                SegmentGeometry sg = r.Geometry;
                double z = 0;
                int seg = r.Sources.Count > 0 ? r.Sources[0].Segment - 1 : -1;
                if (sg != null && seg >= 0 && seg < sg.N) z = sg.CenterZ(seg);
                else if (sg != null && sg.N > 0) { for (int i = 0; i < sg.N; i++) z += sg.CenterZ(i); z /= sg.N; }
                bool suolo = r.Model.Ground.Kind != GroundKind.FreeSpace;
                string nome = await ChiediNomeAntenna(NomeAntenna(r));
                if (nome == null) return;
                IStorageFile fl = await StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
                {
                    Title = Lang.T("Esporta per YA-PROP"), DefaultExtension = "csv",
                    SuggestedFileName = string.Concat(nome.Split(Path.GetInvalidFileNameChars())) + "_" + mhz.ToString("0.000", System.Globalization.CultureInfo.InvariantCulture) + "MHz.yaprop.csv",
                    FileTypeChoices = new[] { new FilePickerFileType("CSV") { Patterns = new[] { "*.csv" } } }
                });
                if (fl == null) return;
                string testo = await System.Threading.Tasks.Task.Run(() => EsportaYaProp.Crea(r.Engine, nome, mhz, r.PhiMax, z, suolo));
                using (Stream st = await fl.OpenWriteAsync())
                {
                    try { st.SetLength(0); } catch (NotSupportedException) { }
                    using (StreamWriter w = new StreamWriter(st)) w.Write(testo);
                }
                Status(Lang.F("Esportato per YA-PROP: {0} ({1} MHz). Importalo in YA-PROP da «Lobi di YA-NEC…».", fl.Name, FN(mhz, 3)));
            }
            catch (Exception ex) { Status(Lang.T("Esporta per YA-PROP") + ": " + ex.Message, true); }
        }
    }
}
