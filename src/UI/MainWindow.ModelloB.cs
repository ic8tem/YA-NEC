// YA-NEC 1.14.0 - due modelli insieme (idea di IU4XCX (IK4WMG) Andrea del 30/12/2026: «la cosa piu' bella sarebbe poter lavorare su due
// modelli contemporaneamente, che scrivessero il pattern sullo stesso diagramma hor/ver ... alzi e abbassi le due antenne per confrontare
// in tempo reale i lobi»; bozzetto B approvato da IC8TEM il 30/12/2026 22:29, doc/bozzetto-due-modelli.png).
//  - A e' il modello aperto (blu), B il secondo (arancio, linea piena), scelto con «Apri B...» o dai file recenti.
//  - «Quota B» con le frecce sposta B come la quota di A (cambia la variabile dell'altezza se c'e', altrimenti sposta tutto, formule pulite).
//  - Ogni calcolo di A ricalcola anche B; ogni sweep di A fa lo sweep di B sulle stesse frequenze (con «alla frequenza di A»).
//  - «stesso terreno di A» e «alla frequenza di A» accese di partenza; spente, B usa il terreno e la frequenza del suo file.
//  - «Scambia A e B»: B diventa il modello da modificare, A passa nella barra. B non si salva mai da solo.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Threading;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using YaNec.Controls;
using YaNec.Engine;

namespace YaNec
{
    public partial class MainWindow
    {
        NecModel modelloB;
        RunResult runB;
        List<SweepPoint> sweepB;
        bool bStessoTerreno = true, bStessaFreq = true;
        CancellationTokenSource ctsB;
        Button btnNomeB, btnScambiaB, btnTogliB;
        TextBox txtQuotaB;
        TextBlock lblRisB;
        Control quotaBCtl;
        public static readonly Color ColoreB = Color.Parse("#F07800");

        string NomeB { get { return modelloB == null ? "" : (string.IsNullOrEmpty(modelloB.FileName) ? Lang.T("modello") : Path.GetFileNameWithoutExtension(modelloB.FileName)); } }
        string NomeA { get { return model == null ? "" : (string.IsNullOrEmpty(model.FileName) ? Lang.T("modello") : Path.GetFileNameWithoutExtension(model.FileName)); } }

        /// <summary>Barra del modello B (pagina Diagrammi, sotto i risultati fissati).</summary>
        Control BarraModelloB()
        {
            WrapPanel w = new WrapPanel { Orientation = Orientation.Horizontal };
            w.Children.Add(new TextBlock { Text = "Modello B:", FontWeight = FontWeight.Bold, Foreground = Pal.B(ColoreB), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(2, 0, 6, 0) });
            btnNomeB = Btn("nessuno ▾", false);
            ToolTip.SetTip(btnNomeB, "Il secondo modello, disegnato in arancio sopra i lobi del modello aperto. Un clic sceglie B tra i file recenti.");
            MenuFlyout fl = new MenuFlyout { Placement = PlacementMode.BottomEdgeAlignedLeft };
            RiempiRecentiB(fl);
            btnNomeB.Click += (s, e) => RiempiRecentiB(fl);
            btnNomeB.Flyout = fl;
            w.Children.Add(btnNomeB);
            Button bApri = Btn("Apri B...", false);
            ToolTip.SetTip(bApri, "Apre un file come modello B, senza toccare il modello aperto (A).");
            bApri.Click += async (s, e) => await ApriBDialog();
            w.Children.Add(bApri);
            // quota B: come la quota di A
            StackPanel q = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0, 4, 0) };
            q.Children.Add(new TextBlock { Text = "Quota B", VerticalAlignment = VerticalAlignment.Center, Foreground = Pal.B(Pal.Fore), Margin = new Thickness(0, 0, 6, 0) });
            txtQuotaB = new TextBox { Width = 70, VerticalAlignment = VerticalAlignment.Center };
            ToolTip.SetTip(txtQuotaB, "Punto piu' basso del modello B sopra il suolo, in metri. Cambia la variabile dell'altezza se il file ne ha una, altrimenti sposta tutta l'antenna; poi si ricalcolano A e B.");
            txtQuotaB.KeyDown += (s, e) => { if (e.Key == Key.Enter) { QuotaBApplica(ParseNum(txtQuotaB.Text, double.NaN)); e.Handled = true; } };
            q.Children.Add(txtQuotaB);
            Button su = Btn("▲", false), giu = Btn("▼", false);
            su.Click += (s, e) => QuotaBPasso(+1);
            giu.Click += (s, e) => QuotaBPasso(-1);
            q.Children.Add(su); q.Children.Add(giu);
            q.Children.Add(new TextBlock { Text = "m", VerticalAlignment = VerticalAlignment.Center, Foreground = Pal.B(Pal.Fore), Margin = new Thickness(4, 0, 0, 0) });
            quotaBCtl = q;
            w.Children.Add(q);
            CheckBox cT = new CheckBox { Content = "stesso terreno di A", IsChecked = true, Margin = new Thickness(6, 0), VerticalAlignment = VerticalAlignment.Center };
            CheckBox cF = new CheckBox { Content = "alla frequenza di A", IsChecked = true, Margin = new Thickness(6, 0), VerticalAlignment = VerticalAlignment.Center };
            ToolTip.SetTip(cT, "B si calcola sul terreno scelto per A (consigliato per confrontare i lobi). Spenta: il terreno del file di B.");
            ToolTip.SetTip(cF, "B si calcola alla frequenza di A e con lo stesso sweep. Spenta: la frequenza del file di B (allora niente sweep di B).");
            cT.IsCheckedChanged += (s, e) => { bStessoTerreno = cT.IsChecked == true; CalcolaB(true); };
            cF.IsCheckedChanged += (s, e) => { bStessaFreq = cF.IsChecked == true; CalcolaB(true); };
            w.Children.Add(cT); w.Children.Add(cF);
            btnScambiaB = Btn("⇄ Scambia A e B", false);
            ToolTip.SetTip(btnScambiaB, "B diventa il modello aperto, da modificare con tabelle, Geometria e Ottimizzatore; A passa nella barra come B.");
            btnScambiaB.Click += async (s, e) => await ScambiaAB();
            btnTogliB = Btn("Togli B", false);
            btnTogliB.Click += (s, e) => TogliB();
            w.Children.Add(btnScambiaB); w.Children.Add(btnTogliB);
            lblRisB = new TextBlock { FontWeight = FontWeight.SemiBold, Foreground = Pal.B(ColoreB), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(10, 0, 0, 0), TextWrapping = TextWrapping.Wrap };
            w.Children.Add(lblRisB);
            AggiornaBarraB();
            return new Border
            {
                Child = w, Margin = new Thickness(0, 0, 0, 4), Padding = new Thickness(8, 4), CornerRadius = new CornerRadius(6),
                Background = Pal.B(Pal.A(28, ColoreB)), BorderBrush = Pal.B(ColoreB), BorderThickness = new Thickness(1.5)
            };
        }

        void AggiornaBarraB()
        {
            if (btnNomeB == null) return;
            bool c = modelloB != null;
            btnNomeB.Content = c ? Path.GetFileName(modelloB.FileName ?? NomeB).Replace("_", "__") + " ▾" : Lang.T("nessuno ▾");
            btnNomeB.Foreground = Pal.B(c ? ColoreB : Pal.Fore);
            btnScambiaB.IsEnabled = btnTogliB.IsEnabled = c;
            quotaBCtl.IsEnabled = c;
            if (c && !txtQuotaB.IsFocused)
            {
                double z = ZMinLibero(modelloB);
                txtQuotaB.Text = double.IsNaN(z) ? "" : FQ(z);
            }
            if (!c) { txtQuotaB.Text = ""; lblRisB.Text = ""; return; }
            lblRisB.Text = runB == null ? Lang.T("B: da calcolare") :
                Lang.F("B: {0} dBi · el. {1}° · ROS {2}", Fmt(runB.GmaxDbi, 2), Fmt(runB.ElevationOfMax, 0), runB.Swr >= 99 ? ">99" : Fmt(runB.Swr, 2));
        }

        void RiempiRecentiB(MenuFlyout fl)
        {
            fl.Items.Clear();
            List<string> l = Recenti();
            if (l.Count == 0) { fl.Items.Add(new MenuItem { Header = Lang.T("Nessun file recente"), IsEnabled = false }); return; }
            foreach (string p in l)
            {
                string path = p;
                bool c = File.Exists(path);
                MenuItem mi = new MenuItem { Header = Path.GetFileName(path).Replace("_", "__") + (c ? "" : "  (" + Lang.T("non trovato") + ")"), IsEnabled = c };
                ToolTip.SetTip(mi, path);
                mi.Click += (s2, e2) => CaricaB(path);
                fl.Items.Add(mi);
            }
        }

        async Task ApriBDialog()
        {
            try
            {
                IReadOnlyList<IStorageFile> files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
                {
                    Title = Lang.T("Apri il modello B"), AllowMultiple = false,
                    FileTypeFilter = new[]
                    {
                        new FilePickerFileType("Modelli NEC, MMANA, AutoEZ, EZNEC, YO, AO") { Patterns = new[] { "*.yanec", "*.nec", "*.NEC", "*.maa", "*.MAA", "*.weq", "*.WEQ", "*.ez", "*.EZ", "*.yag", "*.YAG", "*.ant", "*.ANT" } },
                        new FilePickerFileType("Tutti i file") { Patterns = new[] { "*" } }
                    }
                });
                if (files == null || files.Count == 0) return;
                string path = files[0].TryGetLocalPath();
                if (path != null) CaricaB(path);
            }
            catch (Exception ex) { Status("Errore nell'apertura di B: " + ex.Message, true); }
        }

        /// <summary>Legge un modello da file nei formati di «Apri modello» (stesse funzioni di LoadModelFile).</summary>
        NecModel LeggiModello(string path)
        {
            string ext = Path.GetExtension(path).ToLowerInvariant();
            List<MmanaWireInfo> wires;
            NecModel m;
            if (ext == ".yanec" || YanecFile.E(path)) m = YanecFile.Carica(path, (double)(numSegL.Value ?? 40), out wires);
            else if (ext == ".maa") m = MmanaImport.Load(path, (double)(numSegL.Value ?? 40), out wires);
            else if (ext == ".weq") m = EzImport.LoadWeq(path);
            else if (ext == ".ez") m = EzImport.LoadEz(path);
            else if (ext == ".yag") m = K6stiImport.LoadYag(path);
            else if (ext == ".ant") m = K6stiImport.LoadAnt(path);
            else m = NecModel.Load(path);
            if (string.IsNullOrEmpty(m.FileName)) m.FileName = path;
            return m;
        }

        void CaricaB(string path)
        {
            try
            {
                modelloB = LeggiModello(path);
                modelloB.FileName = path;
                runB = null; sweepB = null;
                Registro.Scrivi("AZIONE", "modello B: " + path);
                AggiungiRecente(path);
                Status(Lang.F("Modello B: {0}. Si calcola con A e si disegna in arancio nei diagrammi.", Path.GetFileName(path)));
                CalcolaB(true);
            }
            catch (Exception ex) { Status("Errore nel modello B: " + ex.Message, true); }
        }

        void TogliB()
        {
            if (ctsB != null) ctsB.Cancel();
            modelloB = null; runB = null; sweepB = null;
            Registro.Scrivi("AZIONE", "modello B tolto");
            AggiornaBarraB();
            ShowPatterns(); ShowSweep();
        }

        void QuotaBPasso(int verso)
        {
            if (modelloB == null) return;
            double z = ZMinLibero(modelloB);
            if (double.IsNaN(z)) return;
            double passo = modelloB.FreqMHz > 0 && modelloB.FreqMHz < 30 ? 1.0 : 0.01;
            if (quotaPassoScelta == 0) passo = 0.01; else if (quotaPassoScelta == 1) passo = 1.0;
            QuotaBApplica(Math.Round(z + verso * passo, 2));
        }

        void QuotaBApplica(double q)
        {
            if (modelloB == null) return;
            if (double.IsNaN(q)) { Status("Quota B non valida: scrivi i metri, per esempio 4,25.", true); return; }
            double z0 = ZMinLibero(modelloB);
            if (double.IsNaN(z0)) { Status("Quota B: la geometria di B non si costruisce.", true); return; }
            double dz = Math.Round(q, 2) - z0;
            if (Math.Abs(dz) < 0.0005) { AggiornaBarraB(); return; }
            try
            {
                string var;
                NecModel m = QuotaConVariabile(modelloB, dz, out var);
                if (m == null) m = TrasformaGeometria.Applica(modelloB, TrasformaGeometria.Sposta(0, 0, dz), null);
                m.FileName = modelloB.FileName;
                modelloB = m;
                Registro.Scrivi("AZIONE", "quota del modello B " + FQ(q) + " m" + (var != null ? " (variabile " + var + ")" : ""));
                CalcolaB(true);
            }
            catch (Exception ex) { Status("Quota B: " + ex.Message, true); }
        }

        /// <summary>Calcola B (e, se c'e' lo sweep di A e B e' alla stessa frequenza, anche lo sweep di B sulle stesse frequenze).</summary>
        async void CalcolaB(bool conSweep)
        {
            if (modelloB == null) { AggiornaBarraB(); return; }
            if (ctsB != null) ctsB.Cancel();
            CancellationTokenSource my = new CancellationTokenSource();
            ctsB = my;
            CancellationToken tok = my.Token;
            NecModel mB = modelloB.Clone();
            if (bStessoTerreno && model != null) { mB.Ground = model.Ground.Clone(); mB.GroundFlag = model.GroundFlag; }
            double f = bStessaFreq && model != null ? (run != null ? run.FreqMHz : ParseNum(txtFreq.Text, model.FreqMHz)) : modelloB.FreqMHz;
            List<double> fs = bStessaFreq && conSweep && sweep != null ? sweep.Select(p => p.F).ToList() : null;
            NecModel orig = modelloB;
            try
            {
                SegmentGeometry g = mB.BuildGeometry();
                RunResult r = await Task.Run(() => Analysis.Run(mB, g, f, 2.0, tok));
                if (tok.IsCancellationRequested || orig != modelloB) return;
                runB = r;
                sweepB = null;
                Registro.Scrivi("CALCOLO", string.Format(CultureInfo.InvariantCulture, "modello B {0:0.000} MHz: Z = {1:0.00} {2:+0.00;-0.00}j, Gmax {3:0.00} dBi, el {4:0.0}",
                    f, r.Zin.Real, r.Zin.Imaginary, r.GmaxDbi, r.ElevationOfMax));
                AggiornaBarraB();
                ShowPatterns();
                if (fs != null && fs.Count > 1)
                {
                    List<SweepPoint> sw = await Task.Run(() => Analysis.Sweep(mB, g, fs, r.ThetaMax, r.PhiMax, null, tok));
                    if (tok.IsCancellationRequested || orig != modelloB) return;
                    sweepB = sw;
                }
                ShowSweep();
            }
            catch (OperationCanceledException) { }
            catch (Exception ex)
            {
                if (orig != modelloB) return;
                runB = null; sweepB = null;
                AggiornaBarraB();
                lblRisB.Text = Lang.T("B: errore nel calcolo") + " (" + ex.Message + ")";
                ShowPatterns(); ShowSweep();
            }
        }

        async Task ScambiaAB()
        {
            if (modelloB == null || model == null) return;
            if (!await ChiediSeNonSalvato("Cosa faccio prima di scambiare A e B?", "apri")) return;
            NecModel a = model;
            NecModel b = modelloB;
            if (ctsB != null) ctsB.Cancel();
            modelloB = null; runB = null; sweepB = null;
            SetModel(b, null);
            SegnaSalvato();
            modelloB = a;
            Registro.Scrivi("AZIONE", "scambio dei modelli A e B: A = " + (b.FileName ?? "") + ", B = " + (a.FileName ?? ""));
            Status(Lang.F("Scambiati: ora A e' {0} e B e' {1}.", NomeA, NomeB));
            Calculate(true);
        }

        /// <summary>Tracce e nota di B nei diagrammi polari (chiamata da ShowPatterns dopo le tracce di A).</summary>
        void ModelloBNeiDiagrammi()
        {
            if (runB == null || modelloB == null || run == null) return;
            string n = "B " + NomeB;
            polAz.Traces.Add(new PolarTrace { Db = runB.AzCut, Color = ColoreB, Width = 2.2, Name = n });
            polEl.Traces.Add(new PolarTrace { Db = runB.ElCut, Color = ColoreB, Width = 2.2, Name = n });
            polAz.RefDb = polEl.RefDb = Math.Max(run.GmaxDbi, runB.GmaxDbi);
            foreach (PolarTrace t in polAz.Traces.Concat(polEl.Traces)) if (t.Db == run.AzCut || t.Db == run.ElCut) t.Name = "A " + NomeA;
            double z = ZMinLibero(modelloB);
            polAz.Notes = polAz.Notes.Concat(new[] { Lang.F("B {0}: {1} dBi, F/B {2} dB, F/S {3} dB, elevazione {4}°", NomeB, Fmt(runB.GmaxDbi, 2), Fmt(Nz(runB.FrontBack), 1),
                double.IsNaN(runB.FrontSide) ? "-" : Fmt(Nz(runB.FrontSide), 1), Fmt(runB.ElevationOfMax, 0)) + (double.IsNaN(z) ? "" : Lang.F(" (quota {0} m)", FQ(z))) }).ToArray();
        }

        /// <summary>Curve di B nello sweep e nella carta di Smith (stesse frequenze di A).</summary>
        void ModelloBNelloSweep(double[] x)
        {
            if (sweepB == null || modelloB == null) return;
            List<SweepPoint> ok = sweepB.Where(p => p.Ok).ToList();
            if (ok.Count < 2) return;
            double[] fx = ok.Select(p => p.F).ToArray();
            Func<Func<SweepPoint, double>, double[]> su = sel => { double[] fy = ok.Select(sel).ToArray(); return x.Select(v => Interpola(fx, fy, v)).ToArray(); };
            double z0 = model != null ? model.Z0 : 50;
            string n = "B " + NomeB;
            chSwr.Series.Add(new LineSeries { Name = n, Y = su(p => Math.Min(Analysis.Swr(p.Z, z0), 10)), Color = ColoreB, Width = 2.0 });
            chZ.Series.Add(new LineSeries { Name = "R " + n, Y = su(p => p.Z.Real), Color = ColoreB, Width = 1.8 });
            chZ.Series.Add(new LineSeries { Name = "X " + n, Y = su(p => p.Z.Imaginary), Color = Pal.A(160, ColoreB), Width = 1.4 });
            chGain.Series.Add(new LineSeries { Name = n, Y = su(p => p.GainFwd), Color = ColoreB, Width = 2.0 });
            chFb.Series.Add(new LineSeries { Name = "F/B " + n, Y = su(p => p.FrontBack), Color = ColoreB, Width = 1.8, Decimals = 1 });
            if (smith != null) smith.Fissate.Add(Tuple.Create(ok.Select(p => p.Z).ToArray(), ColoreB));
        }
    }
}
