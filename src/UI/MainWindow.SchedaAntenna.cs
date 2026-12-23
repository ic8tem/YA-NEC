// YA-NEC 1.11.0 - linguetta "Scheda PDF" (bozzetto approvato da IC8TEM il 05/12/2026 15:05: «via: il bozzetto va bene. compila e pubblica»).
// A sinistra le opzioni (dati, fili originali, vista 3D, disegno quotato con progressive da 0 e lunghezze, unita', correzione del boom con
// le scelte del calcolatore, angoli E e H a -3 dB, seconda polarizzazione, stack), a destra l'anteprima: gli stessi disegni (SkiaSharp)
// vanno nell'anteprima e, vettoriali, nel PDF. Fori sul boom in ordine dalla coda, con l'avviso dei fori a meno di 1 cm tra i bordi
// (richiesta IC8TEM 05/12/2026 15:04).
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using SkiaSharp;
using YaNec.Engine;

namespace YaNec
{
    public partial class MainWindow
    {
        class BloccoScheda { public float H; public Action<SKCanvas, SKRect> D; public string Nome = ""; }

        static readonly uint[] ColoriSerie = { 0xFF185FA5, 0xFF993C1D, 0xFF3B6D11, 0xFF534AB7 };
        static uint ColSerie(int i) { return ColoriSerie[Math.Max(0, i) % ColoriSerie.Length]; }

        StackPanel scAnteprima; TextBlock scStato, scInfoPol; ComboBox scUnita, scPasso, scAlim, scMont, scRad;
        CheckBox scDati, scFili, sc3D, scAngoli, scProg, scDelta, scLung, scAltra, scCorr, scQuadro, scStack;
        TextBox scBoom, scDist, scSoglia;
        SchedaAntenna scSa; NecModel scModello, scBase; SegmentGeometry scGeo, scBaseGeo; StackInfo scStackInfo;
        readonly Dictionary<string, RunResult> scCalcoli = new Dictionary<string, RunResult>();
        CancellationTokenSource scCts;
        bool scCarica;

        Control BuildSchedaPage()
        {
            StackPanel sx = new StackPanel { Spacing = 3, Margin = new Thickness(10) };
            Func<string, TextBlock> fam = t => new TextBlock { Text = t, FontWeight = FontWeight.SemiBold, Foreground = Pal.B(Pal.Muted), Margin = new Thickness(0, 8, 0, 2) };
            Func<string, bool, CheckBox> chk = (t, v) => { var c = new CheckBox { Content = t, IsChecked = v, FontSize = 12.5 }; c.IsCheckedChanged += (s, e) => { if (!scCarica) SchedaRidisegna(); }; return c; };
            Func<string[], int, double, ComboBox> cb = (it, sel, w) => { var c = new ComboBox { ItemsSource = it, SelectedIndex = sel, Width = w, FontSize = 12 }; c.SelectionChanged += (s, e) => { if (!scCarica) SchedaRidisegna(); }; return c; };
            Func<string, double, TextBox> tb = (t, w) => { var x = new TextBox { Text = t, Width = w, FontSize = 12, Padding = new Thickness(4, 2) }; x.LostFocus += (s, e) => { if (!scCarica) SchedaRidisegna(); }; return x; };
            Func<Control[], WrapPanel> riga = cs => { var w = new WrapPanel(); foreach (var c in cs) { c.Margin = new Thickness(0, 0, 6, 2); c.VerticalAlignment = VerticalAlignment.Center; w.Children.Add(c); } return w; };
            Func<string, TextBlock> et = t => new TextBlock { Text = t, VerticalAlignment = VerticalAlignment.Center, FontSize = 12.5 };

            sx.Children.Add(new TextBlock { Text = "Cosa mettere nella scheda", FontSize = 15, FontWeight = FontWeight.SemiBold, Foreground = Pal.B(Pal.Fore) });
            sx.Children.Add(fam("Contenuto"));
            sx.Children.Add(scDati = chk("Dati principali e peculiarità", true));
            sx.Children.Add(scFili = chk("Fili originali (tabella NEC)", true));
            sx.Children.Add(sc3D = chk("Vista 3D", true));
            sx.Children.Add(scAngoli = chk("Angoli (diagrammi E e H, −3 dB)", true));
            sx.Children.Add(fam("Disegno quotato"));
            sx.Children.Add(scProg = chk("progressive da 0", true));
            sx.Children.Add(scDelta = chk("distanza dal foro prima", true));
            sx.Children.Add(scLung = chk("lunghezze degli elementi", true));
            scUnita = cb(SchedaAntenna.Unita, 0, 90);
            scPasso = cb(new[] { "1 mm", "0,5 mm", "0,1 mm" }, 0, 90);
            sx.Children.Add(riga(new Control[] { et("unità"), scUnita }));
            sx.Children.Add(riga(new Control[] { et("arrotonda"), scPasso }));
            sx.Children.Add(fam("Polarizzazioni"));
            scInfoPol = new TextBlock { TextWrapping = TextWrapping.Wrap, FontSize = 12, Foreground = Pal.B(Pal.Fore) };
            sx.Children.Add(new Border { Background = Pal.B(Pal.A(40, Pal.Accent)), CornerRadius = new CornerRadius(6), Padding = new Thickness(6, 4), Child = scInfoPol });
            scAlim = new ComboBox { Width = 220, FontSize = 12 };
            scAlim.SelectionChanged += (s, e) => { if (!scCarica) SchedaCalcola(); };
            ToolTip.SetTip(scAlim, "Quale serie di elementi e' alimentata nel calcolo: come nel file, l'altra polarizzazione (la sorgente si sposta sul suo radiatore, l'altra serie resta passiva sul boom) o tutte e due sfasate di 90 gradi (circolare).");
            sx.Children.Add(riga(new Control[] { et("alimentata"), scAlim }));
            sx.Children.Add(scAltra = chk("calcolo e diagrammi dell'altra", true));
            scAltra.IsCheckedChanged += (s, e) => { if (!scCarica) SchedaCalcola(); };
            sx.Children.Add(fam("Correzione del boom"));
            sx.Children.Add(scCorr = chk("misure «da tagliare»", false));
            scMont = cb(SchedaAntenna.Montaggi, 1, 220);
            sx.Children.Add(scMont);
            scBoom = tb("25", 50); scQuadro = chk("quadro", false); scDist = tb("0", 40);
            sx.Children.Add(riga(new Control[] { et("boom Ø"), scBoom, et("mm"), scQuadro }));
            sx.Children.Add(riga(new Control[] { et("sopra il boom: distanza"), scDist, et("mm") }));
            scRad = cb(new[] { "radiatori non corretti", "radiatori corretti" }, 0, 220);
            sx.Children.Add(scRad);
            ToolTip.SetTip(scMont, "Stesse formule del calcolatore Correzione del boom: DL6WU con il fit di G3SEK, meta' per gli elementi isolati, boom quadro x 1,18 (SM5BSZ), staffa conduttiva 0,65 (DG7YBN).");
            sx.Children.Add(fam("Fori sul boom"));
            scSoglia = tb("10", 40);
            sx.Children.Add(riga(new Control[] { et("avviso sotto"), scSoglia, et("mm tra i bordi") }));
            sx.Children.Add(fam("Stack"));
            sx.Children.Add(scStack = chk("quote e diagramma dello stack", true));
            Button bAgg = Btn("Aggiorna l'anteprima", false);
            bAgg.Click += (s, e) => { scModello = null; AggiornaScheda(); };
            Button bPdf = Btn("Salva la scheda PDF…", true);
            bPdf.Click += async (s, e) => await SalvaSchedaPdf();
            bAgg.Margin = new Thickness(0, 12, 0, 4); bPdf.HorizontalAlignment = HorizontalAlignment.Stretch; bAgg.HorizontalAlignment = HorizontalAlignment.Stretch;
            sx.Children.Add(bAgg); sx.Children.Add(bPdf);
            scStato = new TextBlock { TextWrapping = TextWrapping.Wrap, FontSize = 12, Foreground = Pal.B(Pal.Muted), Margin = new Thickness(0, 6, 0, 0) };
            sx.Children.Add(scStato);

            scAnteprima = new StackPanel { Spacing = 8, Margin = new Thickness(12), HorizontalAlignment = HorizontalAlignment.Center };
            Grid g = new Grid { ColumnDefinitions = new ColumnDefinitions("270,*") };
            Border sinistra = new Border { Background = Pal.B(Pal.Panel), BorderBrush = Pal.B(Pal.Border), BorderThickness = new Thickness(0, 0, 1, 0), Child = new ScrollViewer { Content = sx } };
            g.Children.Add(sinistra);
            ScrollViewer dx = new ScrollViewer { Content = scAnteprima, HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Auto };
            Grid.SetColumn(dx, 1);
            g.Children.Add(dx);
            return g;
        }

        // ------------------------------------------------------------------------------------------ dati e calcoli
        double SchedaFreq() { return run != null && ReferenceEquals(run.Model, model) ? run.FreqMHz : (model != null ? model.FreqMHz : 144.3); }

        /// <summary>Alla prima apertura e quando il modello cambia: elementi, serie, menu dell'alimentazione, calcoli.</summary>
        void AggiornaScheda()
        {
            if (scAnteprima == null) return;
            if (model == null || geo == null) { scSa = null; scModello = null; scAnteprima.Children.Clear(); scAnteprima.Children.Add(new TextBlock { Text = "Apri un modello: la scheda si prepara qui.", Foreground = Pal.B(Pal.Muted) }); return; }
            if (ReferenceEquals(scModello, model) && ReferenceEquals(scGeo, geo))
            {
                if (run != null && ReferenceEquals(run.Model, model) && (!scCalcoli.ContainsKey("file") || !ReferenceEquals(scCalcoli["file"], run))) { scCalcoli.Clear(); SchedaCalcola(); }
                else SchedaRidisegna();
                return;
            }
            scModello = model; scGeo = geo;
            scCalcoli.Clear();
            scStackInfo = null;
            try { scStackInfo = StackDetect.Detect(model); if (scStackInfo != null && scStackInfo.Copies < 2) scStackInfo = null; } catch { scStackInfo = null; }
            try
            {
                scBase = scStackInfo != null ? StackDetect.BaseAntenna(model, scStackInfo) : model;
                scBaseGeo = ReferenceEquals(scBase, model) ? geo : scBase.BuildGeometry();
                scSa = SchedaAntenna.Analizza(scBase, scBaseGeo);
            }
            catch (Exception ex) { scSa = null; Registro.Scrivi("ERRORE", "scheda PDF: " + ex.Message); }
            scCarica = true;
            var voci = new List<string>();
            int sel = 0;
            if (scSa != null)
            {
                for (int i = 0; i < scSa.Serie.Count; i++) voci.Add(scSa.Serie[i].Nome + (scSa.Serie[i].Alimentata ? " (come nel file)" : ""));
                if (scSa.Serie.Count >= 2) voci.Add(scSa.Serie[0].Nome + " e " + scSa.Serie[1].Nome + ", 90° (circolare)");
                sel = Math.Max(0, scSa.Serie.FindIndex(x => x.Alimentata));
                var se = scSa.Serie;
                string spost = se.Count >= 2 ? string.Format(CultureInfo.CurrentCulture, ", {0} spostata di {1:0} mm", se[1].Nome, (se[1].El[0].Pos - se[0].El[0].Pos) * 1000) : "";
                double lam = 299.792458 / SchedaFreq();
                if (se.Count >= 2)
                {
                    double d = Math.Abs(se[1].El[0].Pos - se[0].El[0].Pos), q = d / lam;
                    string fr = Math.Abs(q - 0.25) < 0.01 ? " (λ/4)" : Math.Abs(q - 0.125) < 0.01 ? " (λ/8)" : Math.Abs(q) < 0.002 ? " (stesso piano)" : "";
                    spost += fr;
                }
                scInfoPol.Text = (se.Count >= 2 ? "Modello con " + se.Count + " polarizzazioni: " : "Una polarizzazione: ") + string.Join(", ", se.Select(x => x.El.Count + " elementi " + x.Nome)) + spost +
                    (scStackInfo != null ? ". Stack di " + scStackInfo.Copies + " antenne: la sorgente si mette su ogni antenna." : ".");
            }
            else scInfoPol.Text = "Non trovo un boom con elementi diritti di traverso: la scheda ha i dati, i fili e la vista 3D.";
            scAlim.ItemsSource = voci;
            scAlim.SelectedIndex = voci.Count > 0 ? sel : -1;
            scAlim.IsEnabled = voci.Count > 1;
            scStack.IsEnabled = scStackInfo != null || (ssUltimo != null && ssUltimo.Proposta != null);
            scCarica = false;
            Registro.Scrivi("AZIONE", "scheda PDF: " + (scSa == null ? "nessun boom riconosciuto" : scSa.Serie.Count + " serie, " + scSa.Fori.Count + " fori"));
            SchedaCalcola();
        }

        string ChiaveAlim(int sel) { return scSa == null || sel < 0 ? "file" : sel >= scSa.Serie.Count ? "circ" : (scSa.Serie[sel].Alimentata && scSa.Serie.Count(x => x.Alimentata) == 1 ? "file" : "serie" + sel); }

        /// <summary>Calcoli NEC che mancano (alimentazione scelta e, se chiesto, le altre serie), in sottofondo; poi l'anteprima.</summary>
        void SchedaCalcola()
        {
            if (model == null || geo == null) return;
            var serve = new List<string> { ChiaveAlim(scAlim.SelectedIndex) };
            if (scSa != null && scAltra.IsChecked == true && serve[0] != "circ")
                for (int i = 0; i < scSa.Serie.Count; i++) { string k = ChiaveAlim(i); if (!serve.Contains(k)) serve.Add(k); }
            if (run != null && ReferenceEquals(run.Model, model) && !scCalcoli.ContainsKey("file")) scCalcoli["file"] = run;
            var mancano = serve.Where(k => !scCalcoli.ContainsKey(k)).ToList();
            SchedaRidisegna();
            if (mancano.Count == 0) return;
            if (scCts != null) scCts.Cancel();
            scCts = new CancellationTokenSource();
            CancellationToken ct = scCts.Token;
            NecModel m0 = model; SegmentGeometry g0 = geo; SchedaAntenna sa = scSa; double f = SchedaFreq();
            StackInfo si0 = scStackInfo; NecModel b0 = scBase; SegmentGeometry bg0 = scBaseGeo;
            scStato.Text = "calcolo in corso: " + string.Join(", ", mancano.Select(NomeCalcolo)) + "...";
            Task.Run(() =>
            {
                var res = new Dictionary<string, RunResult>();
                foreach (string k in mancano)
                {
                    ct.ThrowIfCancellationRequested();
                    int quale = k == "circ" ? -1 : k == "file" ? 0 : int.Parse(k.Substring(5), CultureInfo.InvariantCulture);
                    NecModel mm = k == "file" ? m0 : si0 != null ? sa.ModelloAlimentatoStack(m0, si0, b0, bg0, quale) : sa.ModelloAlimentato(m0, g0, quale);
                    res[k] = Analysis.Run(mm, ReferenceEquals(mm, m0) ? g0 : mm.BuildGeometry(), f, 2.0, ct);
                }
                return res;
            }, ct).ContinueWith(t =>
            {
                Dispatcher.UIThread.Post(() =>
                {
                    if (t.IsCanceled || ct.IsCancellationRequested) return;
                    if (t.Exception != null) { scStato.Text = "Calcolo non riuscito: " + t.Exception.GetBaseException().Message; return; }
                    if (!ReferenceEquals(m0, model)) return;
                    foreach (var kv in t.Result) scCalcoli[kv.Key] = kv.Value;
                    Registro.Scrivi("CALCOLO", "scheda PDF: " + string.Join(", ", t.Result.Select(kv => NomeCalcolo(kv.Key) + " " + kv.Value.GmaxDbi.ToString("0.00", CultureInfo.InvariantCulture) + " dBi")));
                    SchedaRidisegna();
                });
            });
        }

        string NomeCalcolo(string k)
        {
            if (scSa == null || k == "file") { var fs = scSa?.Serie.FirstOrDefault(x => x.Alimentata); return (fs != null ? fs.Nome + " " : "") + "(come nel file)"; }
            if (k == "circ") return "circolare";
            int i; if (int.TryParse(k.Substring(5), NumberStyles.Integer, CultureInfo.InvariantCulture, out i) && i < scSa.Serie.Count) return "alimentata " + scSa.Serie[i].Nome;
            return k;
        }

        double ScNum(TextBox t, double def) { double v; return double.TryParse((t.Text ?? "").Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out v) ? v : def; }

        // ------------------------------------------------------------------------------------------ blocchi (anteprima e PDF)
        List<BloccoScheda> BlocchiScheda()
        {
            var l = new List<BloccoScheda>();
            if (model == null) return l;
            double f = SchedaFreq(), lam = 299.792458 / f;
            int un = Math.Max(0, scUnita.SelectedIndex);
            double passo = scPasso.SelectedIndex == 2 ? 0.1 : scPasso.SelectedIndex == 1 ? 0.5 : 1;
            string u = SchedaAntenna.Unita[un];
            Func<double, string> F = m => SchedaAntenna.Fmt(m, un, passo, lam);
            var sa = scSa;
            if (sa != null)
            {
                if (scCorr.IsChecked == true) sa.Correggi(f, ScNum(scBoom, 25), scQuadro.IsChecked == true, Math.Max(0, scMont.SelectedIndex), ScNum(scDist, 0), scRad.SelectedIndex == 1);
                else sa.TogliCorrezione();
                sa.CalcolaFori(Math.Max(0, ScNum(scSoglia, 10)) / 1000.0);
            }
            string chiave = ChiaveAlim(scAlim.SelectedIndex);
            RunResult rp; scCalcoli.TryGetValue(chiave, out rp);
            string nome = string.IsNullOrEmpty(model.FileName) ? "modello" : Path.GetFileNameWithoutExtension(model.FileName);

            // intestazione e dati principali
            l.Add(Blocco(54, (c, r) =>
            {
                using (var p = SchedaPdf.P(15, true)) c.DrawText(nome, r.Left, r.Top + 16, p);
                string sotto = f.ToString("0.###", CultureInfo.CurrentCulture) + " MHz" + (sa != null ? " · boom " + F(sa.Lunghezza) + " " + u + " · " + sa.Elementi.Count() + " elementi" + (scStackInfo != null ? " × " + scStackInfo.Copies + " antenne" : "") + (sa.Elementi.Select(x => Math.Round(x.Diam * 1000, 1)).Distinct().Count() == 1 ? " Ø " + (sa.Elementi.First().Diam * 1000).ToString("0.#", CultureInfo.CurrentCulture) + " mm" : "") : "")
                    + " · " + (model.Ground == null || model.Ground.Kind == GroundKind.FreeSpace ? "spazio libero" : "terreno " + (model.Ground.Name ?? "")) + " · Z0 " + model.Z0.ToString("0", CultureInfo.CurrentCulture) + " Ω";
                using (var p = SchedaPdf.P(9.5f, false, false, 0xFF5D6862)) c.DrawText(sotto, r.Left, r.Top + 32, p);
                using (var p = SchedaPdf.P(8.5f, false, false, 0xFF5D6862)) c.DrawText("YA-NEC " + AppPaths.Version + " · " + DateTime.Now.ToString("dd/MM/yyyy", CultureInfo.CurrentCulture), r.Right - 120, r.Top + 16, p);
                using (var ln = new SKPaint { Color = new SKColor(0xFF1F6F5C), StrokeWidth = 1 }) c.DrawLine(r.Left, r.Top + 42, r.Right, r.Top + 42, ln);
            }, "Intestazione"));
            if (scDati.IsChecked == true)
            {
                var riq = new List<string[]>();
                if (rp != null)
                {
                    riq.Add(new[] { "Guadagno", rp.GmaxDbi.ToString("0.00", CultureInfo.CurrentCulture) + " dBi" });
                    riq.Add(new[] { "F/B · F/R", rp.FrontBack.ToString("0.0", CultureInfo.CurrentCulture) + " · " + rp.FrontRear.ToString("0.0", CultureInfo.CurrentCulture) + " dB" });
                    riq.Add(new[] { "Z · ROS", ZScheda(rp.Zin) + " · " + rp.Swr.ToString("0.00", CultureInfo.CurrentCulture) });
                    riq.Add(new[] { "−3 dB az · el", rp.HpbwAz.ToString("0.0", CultureInfo.CurrentCulture) + "° · " + rp.HpbwEl.ToString("0.0", CultureInfo.CurrentCulture) + "°" });
                }
                else riq.Add(new[] { "Calcolo", "in corso..." });
                string titR = "Alimentata: " + NomeCalcolo(chiave);
                l.Add(Blocco(58, (c, r) => Riquadri(c, r, titR, riq), "Dati principali"));
                // altre serie
                if (sa != null && chiave != "circ" && scAltra.IsChecked == true)
                    for (int i = 0; i < sa.Serie.Count; i++)
                    {
                        string k = ChiaveAlim(i);
                        if (k == chiave) continue;
                        RunResult ri; scCalcoli.TryGetValue(k, out ri);
                        var rq = new List<string[]>();
                        if (ri != null)
                        {
                            rq.Add(new[] { "Guadagno", ri.GmaxDbi.ToString("0.00", CultureInfo.CurrentCulture) + " dBi" });
                            rq.Add(new[] { "F/B · F/R", ri.FrontBack.ToString("0.0", CultureInfo.CurrentCulture) + " · " + ri.FrontRear.ToString("0.0", CultureInfo.CurrentCulture) + " dB" });
                            rq.Add(new[] { "Z · ROS", ZScheda(ri.Zin) + " · " + ri.Swr.ToString("0.00", CultureInfo.CurrentCulture) });
                            rq.Add(new[] { "−3 dB az · el", ri.HpbwAz.ToString("0.0", CultureInfo.CurrentCulture) + "° · " + ri.HpbwEl.ToString("0.0", CultureInfo.CurrentCulture) + "°" });
                        }
                        else rq.Add(new[] { "Calcolo", "in corso..." });
                        string tt = "Alimentata " + sa.Serie[i].Nome + (scStackInfo != null ? " su ogni antenna" : "") + " (le altre serie passive sul boom)";
                        uint col = ColSerie(i);
                        l.Add(Blocco(58, (c, r) => Riquadri(c, r, tt, rq, col), "Dati " + sa.Serie[i].Nome));
                    }
                // peculiarita'
                var pec = new List<string>();
                if (rp != null)
                {
                    pec.Add("efficienza " + rp.Efficiency.ToString("0.0", CultureInfo.CurrentCulture) + " %");
                    if (model.Ground == null || model.Ground.Kind == GroundKind.FreeSpace) pec.Add("AGT " + Math.Pow(10, rp.AgtDb / 10).ToString("0.000", CultureInfo.CurrentCulture) + " (" + rp.AgtDb.ToString("0.00", CultureInfo.CurrentCulture) + " dB)");
                    pec.Add("massimo a azimut " + rp.PhiMax.ToString("0", CultureInfo.CurrentCulture) + "°, elevazione " + rp.ElevationOfMax.ToString("0", CultureInfo.CurrentCulture) + "°");
                    pec.Add(rp.Geometry.N + " segmenti");
                    if (rp.Warnings.Count > 0) pec.Add(rp.Warnings.Count + " avvisi del calcolo (linguetta Avvisi)");
                }
                if (model.Leeson) pec.Add("correzione di Leeson dei tubi a gradini");
                if (sa != null && sa.Elementi.Any(x => x.DiamVaria)) pec.Add("elementi a tubi telescopici");
                if (sa != null && sa.Serie.Count >= 2) pec.Add(sa.Serie.Count + " polarizzazioni sullo stesso boom");
                if (sa != null) pec.Add(sa.Avvisi.Count == 0 ? "nessun foro troppo vicino" : sa.Avvisi.Count + (sa.Avvisi.Count == 1 ? " foro troppo vicino" : " fori troppo vicini"));
                if (pec.Count > 0) l.Add(BloccoTesto("Peculiarità: " + string.Join(" · ", pec) + ".", 9.5f, 0xFF3A4440));
            }
            // avvisi dei fori, in alto
            if (sa != null && sa.Avvisi.Count > 0) l.Add(BloccoAvviso("⚠ " + string.Join("; ", sa.Avvisi) + "."));
            if (sc3D.IsChecked == true) l.Add(Blocco(AltezzaVista3D(), (c, r) => Vista3D(c, r, sa), "Vista 3D"));
            if (sa != null && (scProg.IsChecked == true || scLung.IsChecked == true || scDelta.IsChecked == true))
            {
                bool corr = scCorr.IsChecked == true;
                l.Add(BloccoTesto("Disegno quotato (" + u + "), in scala lungo il boom: " + (scLung.IsChecked == true ? (corr ? "lunghezze da tagliare sopra" : "lunghezze degli elementi sopra") : "") + (scProg.IsChecked == true ? ", progressive da 0 sotto" : "") + (sa.Serie.Count > 1 ? "; i pallini sono i fori delle altre serie." : "."), 9, 0xFF5D6862));
                for (int i = 0; i < sa.Serie.Count; i++)
                {
                    int ii = i;
                    string tit = (sa.AsseV == 2 && Math.Abs(sa.Serie[i].Angolo) < 10 ? "Vista dall'alto: serie " : Math.Abs(sa.Serie[i].Angolo - 90) < 10 ? "Vista di lato: serie " : "Serie ") + sa.Serie[i].Nome + (sa.Serie[i].Alimentata ? " (alimentata nel file)" : "");
                    l.Add(Blocco(190, (c, r) => DisegnoSerie(c, r, sa, ii, tit, F, corr), "Disegno " + sa.Serie[i].Nome));
                }
                // tabella dei fori
                var tab = new List<string[]>();
                var col = new List<string> { "n.", "elemento", "pol.", "filo", "progressiva" };
                if (scDelta.IsChecked == true) { col.Add("dal foro prima"); col.Add("bordo libero"); }
                if (scLung.IsChecked == true) col.Add("lungh. NEC");
                if (corr) { col.Add("corr. boom"); col.Add("da tagliare"); }
                col.Add("Ø mm");
                tab.Add(col.ToArray());
                var rosse = new HashSet<int>();
                for (int i = 0; i < sa.Fori.Count; i++)
                {
                    var fo = sa.Fori[i];
                    var rr = new List<string> { (i + 1).ToString(CultureInfo.CurrentCulture), fo.E.Nome, sa.Serie[fo.E.Serie].Nome, string.Join("+", fo.E.Tag), F(fo.Prog) };
                    if (scDelta.IsChecked == true) { rr.Add(i == 0 ? "—" : F(fo.Delta)); rr.Add(i == 0 ? "—" : F(fo.Libero)); }
                    if (scLung.IsChecked == true) rr.Add(F(fo.E.Lung));
                    if (corr) { rr.Add(fo.E.Corr == 0 ? (fo.E.Nome == "DE" ? "radiatore" : "0") : "+" + SchedaAntenna.Fmt(fo.E.Corr, un, un == 0 ? 0.1 : passo, lam)); rr.Add(F(fo.E.Lung + fo.E.Corr)); }
                    rr.Add((fo.E.Diam * 1000).ToString("0.#", CultureInfo.CurrentCulture) + (fo.E.DiamVaria ? "*" : ""));
                    tab.Add(rr.ToArray());
                    if (fo.Avviso) rosse.Add(i + 1);
                }
                string titTab = "Fori sul boom, in ordine dalla coda (" + sa.Fori.Count + ")" + (corr ? string.Format(CultureInfo.CurrentCulture, " · correzione: boom {0} {1:0.#} mm, {2}", scQuadro.IsChecked == true ? "quadro" : "tondo", ScNum(scBoom, 25), SchedaAntenna.Montaggi[Math.Max(0, scMont.SelectedIndex)]) : "");
                l.Add(BloccoTesto(titTab, 10.5f, 0xFF1F6F5C, true));
                l.AddRange(BlocchiTabella(tab, rosse, 2));
                if (sa.Elementi.Any(x => x.DiamVaria)) l.Add(BloccoTesto("* elemento a tubi di diametri diversi: il diametro e' quello al centro, dove passa il boom.", 8.5f, 0xFF5D6862));
            }
            if (scAngoli.IsChecked == true)
            {
                if (rp != null) l.Add(Blocco(228, (c, r) => Polari(c, r, rp, "Angoli · alimentata " + NomeCalcolo(chiave).Replace("alimentata ", ""), sa != null && chiave.StartsWith("serie") ? sa.Serie[int.Parse(chiave.Substring(5), CultureInfo.InvariantCulture)].Angolo : (sa != null ? sa.Serie.Where(x => x.Alimentata).Select(x => x.Angolo).DefaultIfEmpty(0).First() : 0), ColSerie(sa == null ? 0 : chiave.StartsWith("serie") ? int.Parse(chiave.Substring(5), CultureInfo.InvariantCulture) : Math.Max(0, sa.Serie.FindIndex(x => x.Alimentata)))), "Angoli"));
                if (sa != null && chiave != "circ" && scAltra.IsChecked == true)
                    for (int i = 0; i < sa.Serie.Count; i++)
                    {
                        string k = ChiaveAlim(i);
                        RunResult ri;
                        if (k == chiave || !scCalcoli.TryGetValue(k, out ri)) continue;
                        double ang = sa.Serie[i].Angolo; uint colr = ColSerie(i);
                        string tt = "Angoli · alimentata " + sa.Serie[i].Nome + " (con le altre serie sul boom)";
                        l.Add(Blocco(228, (c, r) => Polari(c, r, ri, tt, ang, colr), "Angoli " + sa.Serie[i].Nome));
                    }
            }
            if (scStack.IsChecked == true && scStack.IsEnabled) { var bs = BloccoStack(F, u); if (bs != null) l.Add(bs); }
            if (scFili.IsChecked == true && geo != null)
            {
                var fili = sa != null && scStackInfo == null ? sa.Fili : MmanaExport.Wires(geo);
                var tf = new List<string[]> { new[] { "filo", "seg.", "X1 m", "Y1 m", "Z1 m", "X2 m", "Y2 m", "Z2 m", "Ø mm" } };
                foreach (var w in fili)
                    tf.Add(new[] { w.Tag.ToString(CultureInfo.InvariantCulture), w.NSeg.ToString(CultureInfo.InvariantCulture), N4(w.X1), N4(w.Y1), N4(w.Z1), N4(w.X2), N4(w.Y2), N4(w.Z2), (2000 * w.R).ToString("0.##", CultureInfo.CurrentCulture) });
                l.Add(BloccoTesto("Fili originali del modello (" + fili.Count + ")", 10.5f, 0xFF1F6F5C, true));
                l.AddRange(BlocchiTabella(tf, null, 0));
            }
            l.Add(BloccoTesto("Calcolato con YA-NEC (NEC-2 in C#), " + (rp != null ? "diagramma a 2 gradi affinato sul massimo. " : "") + "Correzione del boom: DL6WU con il fit di G3SEK, SM5BSZ (boom quadro), DG7YBN (staffa). ic8tem.github.io", 8, 0xFF5D6862));
            return l;
        }

        static string N4(double v) { return v.ToString("0.0000", CultureInfo.InvariantCulture); }
        static string ZScheda(System.Numerics.Complex z) { return z.Real.ToString("0.0", CultureInfo.CurrentCulture) + (z.Imaginary >= 0 ? "+j" : "−j") + Math.Abs(z.Imaginary).ToString("0.0", CultureInfo.CurrentCulture); }

        static BloccoScheda Blocco(float h, Action<SKCanvas, SKRect> d, string nome) { return new BloccoScheda { H = h, D = d, Nome = nome }; }

        static List<string> APezzi(string testo, float size, bool bold, float larg)
        {
            var righe = new List<string>();
            using (var p = SchedaPdf.P(size, bold))
            {
                string riga = "";
                foreach (string w in testo.Split(' '))
                {
                    string prova = riga.Length == 0 ? w : riga + " " + w;
                    if (p.MeasureText(prova) > larg && riga.Length > 0) { righe.Add(riga); riga = w; } else riga = prova;
                }
                righe.Add(riga);
            }
            return righe;
        }

        static BloccoScheda BloccoTesto(string testo, float size, uint colore, bool bold = false)
        {
            var righe = APezzi(testo, size, bold, SchedaPdf.Larghezza);
            return Blocco(righe.Count * (size + 4) + 2, (c, r) =>
            {
                using (var p = SchedaPdf.P(size, bold, false, colore)) for (int i = 0; i < righe.Count; i++) c.DrawText(righe[i], r.Left, r.Top + size + i * (size + 4), p);
            }, "Testo");
        }

        static BloccoScheda BloccoAvviso(string testo)
        {
            var righe = APezzi(testo, 9.5f, false, SchedaPdf.Larghezza - 12);
            float h = righe.Count * 13 + 8;
            return Blocco(h, (c, r) =>
            {
                using (var f = new SKPaint { Color = new SKColor(0xFFFCEBEB), IsAntialias = true }) c.DrawRoundRect(new SKRect(r.Left, r.Top, r.Right, r.Top + h), 4, 4, f);
                using (var p = SchedaPdf.P(9.5f, false, false, 0xFF791F1F)) for (int i = 0; i < righe.Count; i++) c.DrawText(righe[i], r.Left + 6, r.Top + 15 + 13 * i, p);
            }, "Avvisi");
        }

        /// <summary>Tabella a pezzi di 40 righe (ogni pezzo ripete l'intestazione); colSerie: colonna da colorare con la serie (-1 nessuna).</summary>
        List<BloccoScheda> BlocchiTabella(List<string[]> righe, HashSet<int> rosse, int colSerie)
        {
            var l = new List<BloccoScheda>();
            if (righe.Count < 2) return l;
            int nc = righe[0].Length;
            float[] larg = new float[nc];
            using (var p = SchedaPdf.P(9, false, true))
                for (int j = 0; j < nc; j++) larg[j] = righe.Max(x => j < x.Length ? p.MeasureText(x[j] ?? "") : 0) + 10;
            float tot = larg.Sum(), k = SchedaPdf.Larghezza / Math.Max(tot, 1);
            for (int a = 1; a < righe.Count; a += 40)
            {
                int da = a, n = Math.Min(40, righe.Count - a);
                l.Add(Blocco(14 * (n + 1) + 4, (c, r) =>
                {
                    for (int i = -1; i < n; i++)
                    {
                        int ri = i < 0 ? 0 : da + i;
                        string[] rr = righe[ri];
                        float yy = r.Top + 14 * (i + 1) + 11;
                        if (i < 0) using (var f = new SKPaint { Color = new SKColor(0xFFE9ECE9) }) c.DrawRect(r.Left, yy - 11, r.Width, 14, f);
                        else if (rosse != null && rosse.Contains(ri)) using (var f = new SKPaint { Color = new SKColor(0xFFF7C1C1) }) c.DrawRect(r.Left, yy - 11, r.Width, 14, f);
                        else if (i % 2 == 1) using (var f = new SKPaint { Color = new SKColor(0xFFF4F6F4) }) c.DrawRect(r.Left, yy - 11, r.Width, 14, f);
                        float x = r.Left;
                        for (int j = 0; j < nc && j < rr.Length; j++)
                        {
                            float w = larg[j] * k;
                            uint colore = i < 0 ? 0xFF5D6862 : 0xFF1D2420;
                            if (i >= 0 && j == colSerie && scSa != null) { int si = scSa.Serie.FindIndex(s => s.Nome == rr[j]); if (si >= 0) colore = ColSerie(si); }
                            using (var p = SchedaPdf.P(9, i < 0, i >= 0 && j > 2, colore))
                            {
                                string s = rr[j] ?? "";
                                if (j < 3 || i < 0 && j < 3) c.DrawText(s, x + 3, yy, p);
                                else c.DrawText(s, x + w - 3 - p.MeasureText(s), yy, p);
                            }
                            x += w;
                        }
                    }
                }, "Tabella"));
            }
            return l;
        }

        static void Riquadri(SKCanvas c, SKRect r, string titolo, List<string[]> v, uint colore = 0xFF1F6F5C)
        {
            using (var p = SchedaPdf.P(10, true, false, colore)) c.DrawText(titolo, r.Left, r.Top + 11, p);
            float w = (r.Width - 6 * (v.Count - 1)) / Math.Max(1, v.Count);
            for (int i = 0; i < v.Count; i++)
            {
                var b = new SKRect(r.Left + i * (w + 6), r.Top + 16, r.Left + i * (w + 6) + w, r.Top + 54);
                using (var f = new SKPaint { Color = new SKColor(0xFFF1F3F1), IsAntialias = true }) c.DrawRoundRect(b, 4, 4, f);
                using (var p = SchedaPdf.P(8.5f, false, false, 0xFF5D6862)) c.DrawText(v[i][0], b.Left + 5, b.Top + 12, p);
                using (var p = SchedaPdf.P(12, true)) c.DrawText(v[i][1], b.Left + 5, b.Top + 30, p);
            }
        }

        // ------------------------------------------------------------------------------------------ disegni
        static void TestoRuotato(SKCanvas c, string s, float x, float y, float gradi, SKPaint p)
        {
            c.Save(); c.Translate(x, y); c.RotateDegrees(gradi); c.DrawText(s, 0, 0, p); c.Restore();
        }

        /// <summary>Una serie lungo il boom, in scala: elementi con le lunghezze sopra (ruotate), progressive sotto, fori delle altre serie a pallini.</summary>
        void DisegnoSerie(SKCanvas c, SKRect r, SchedaAntenna sa, int si, string titolo, Func<double, string> F, bool corr)
        {
            var se = sa.Serie[si];
            uint col = ColSerie(si);
            using (var p = SchedaPdf.P(9.5f, true, false, col)) c.DrawText(titolo, r.Left, r.Top + 10, p);
            float x0 = r.Left + 8, x1 = r.Right - 30, yb = r.Top + 100;   // spazio per le quote ruotate sotto il titolo
            double L = Math.Max(sa.Lunghezza, 1e-3);
            Func<double, float> X = pos => x0 + (float)((pos - sa.Coda) / L) * (x1 - x0);
            double lmax = sa.Elementi.Max(e => e.Lung);
            float sy = 38f / (float)(lmax / 2);
            using (var pb = new SKPaint { Color = new SKColor(0xFF888780), StrokeWidth = 3.5f, IsAntialias = true }) c.DrawLine(X(sa.Coda) - 5, yb, X(sa.Testa) + 5, yb, pb);
            foreach (var e in sa.Elementi.Where(x => x.Serie != si))
                using (var pd = new SKPaint { Color = new SKColor(ColSerie(e.Serie)), IsAntialias = true }) c.DrawCircle(X(e.Pos), yb, 2.4f, pd);
            using (var pe = new SKPaint { Color = new SKColor(col), StrokeWidth = 1.6f, IsAntialias = true, PathEffect = si > 0 ? SKPathEffect.CreateDash(new[] { 4f, 2f }, 0) : null })
            using (var pl = SchedaPdf.P(7.5f, false, false, col))
            using (var pp = SchedaPdf.P(7.5f, false, false, 0xFF5D6862))
                foreach (var e in se.El)
                {
                    float x = X(e.Pos), h = (float)(e.Lung / 2) * sy;
                    c.DrawLine(x, yb - h, x, yb + h, pe);
                    if (scLung.IsChecked == true) TestoRuotato(c, e.Nome + " " + F(e.Lung + (corr ? e.Corr : 0)), x + 2, yb - h - 2, -60, pl);
                    if (scProg.IsChecked == true) TestoRuotato(c, F(e.Pos - sa.Coda), x + 2, yb + h + 4, 60, pp);
                }
        }

        // stessa proiezione della vista 3D
        static SKPoint Proietta(double x, double y, double z)
        {
            double az = 35 * Math.PI / 180, el = 25 * Math.PI / 180;
            double sx = x * Math.Cos(az) - y * Math.Sin(az), d = x * Math.Sin(az) + y * Math.Cos(az);
            return new SKPoint((float)sx, (float)-(z * Math.Cos(el) - d * Math.Sin(el)));
        }

        /// <summary>Altezza del riquadro 3D secondo il formato dell'antenna (niente spazio vuoto sopra e sotto).</summary>
        float AltezzaVista3D()
        {
            if (geo == null) return 120;
            var fili = MmanaExport.Wires(geo);
            if (fili.Count == 0) return 120;
            var pts = fili.SelectMany(w => new[] { Proietta(w.X1, w.Y1, w.Z1), Proietta(w.X2, w.Y2, w.Z2) }).ToList();
            float dx = Math.Max(pts.Max(p => p.X) - pts.Min(p => p.X), 1e-6f), dy = pts.Max(p => p.Y) - pts.Min(p => p.Y);
            return Math.Max(130, Math.Min(330, (SchedaPdf.Larghezza - 20) * dy / dx + 40));
        }

        /// <summary>Vista 3D in assonometria (azimut 35°, elevazione 25°): elementi colorati per serie, gli altri fili in grigio, sorgenti in rosso.</summary>
        void Vista3D(SKCanvas c, SKRect r, SchedaAntenna sa)
        {
            var fili = MmanaExport.Wires(geo);
            if (fili.Count == 0) return;
            Func<double, double, double, SKPoint> pr = Proietta;
            var pts = fili.SelectMany(w => new[] { pr(w.X1, w.Y1, w.Z1), pr(w.X2, w.Y2, w.Z2) }).ToList();
            float mnx = pts.Min(p => p.X), mxx = pts.Max(p => p.X), mny = pts.Min(p => p.Y), mxy = pts.Max(p => p.Y);
            float k = Math.Min((r.Width - 20) / Math.Max(mxx - mnx, 1e-6f), (r.Height - 30) / Math.Max(mxy - mny, 1e-6f));
            float ox = r.Left + (r.Width - (mxx - mnx) * k) / 2 - mnx * k, oy = r.Top + 18 + (r.Height - 20 - (mxy - mny) * k) / 2 - mny * k;
            using (var p = SchedaPdf.P(9.5f, true, false, 0xFF1F6F5C)) c.DrawText("Vista 3D", r.Left, r.Top + 10, p);
            using (var f = new SKPaint { Color = new SKColor(0xFFF7F8F7) }) c.DrawRect(new SKRect(r.Left, r.Top + 14, r.Right, r.Bottom), f);
            var tagSerie = sa != null ? sa.SerieDeiFili(model, scStackInfo) : new Dictionary<int, int>();
            // boom
            if (sa != null)
                for (int cp = 0; cp < (scStackInfo != null ? scStackInfo.Copies : 1); cp++)   // un boom per ogni antenna dello stack
                {
                    double[] a = (double[])sa.CentroBoom.Clone(), b = (double[])sa.CentroBoom.Clone();
                    a[sa.AsseBoom] = sa.Coda - 0.03; b[sa.AsseBoom] = sa.Testa + 0.03;
                    if (scStackInfo != null) for (int q = 0; q < 3; q++) { a[q] += scStackInfo.Offset[cp][q]; b[q] += scStackInfo.Offset[cp][q]; }
                    SKPoint pa = pr(a[0], a[1], a[2]), pb2 = pr(b[0], b[1], b[2]);
                    using (var pb = new SKPaint { Color = new SKColor(0xFFB4B2A9), StrokeWidth = 3, IsAntialias = true }) c.DrawLine(ox + pa.X * k, oy + pa.Y * k, ox + pb2.X * k, oy + pb2.Y * k, pb);
                }
            var fed = new HashSet<int>(model.Sources.Select(s => s.Tag));
            foreach (var w in fili)
            {
                int si; uint col = tagSerie.TryGetValue(w.Tag, out si) ? ColSerie(si) : 0xFF888780;
                SKPoint a = pr(w.X1, w.Y1, w.Z1), b = pr(w.X2, w.Y2, w.Z2);
                using (var pw = new SKPaint { Color = new SKColor(col), StrokeWidth = 1.4f, IsAntialias = true }) c.DrawLine(ox + a.X * k, oy + a.Y * k, ox + b.X * k, oy + b.Y * k, pw);
                if (fed.Contains(w.Tag)) using (var ps = new SKPaint { Color = new SKColor(0xFFE24B4A), IsAntialias = true }) c.DrawCircle(ox + (a.X + b.X) / 2 * k, oy + (a.Y + b.Y) / 2 * k, 3, ps);
            }
            using (var p = SchedaPdf.P(8, false, false, 0xFF5D6862)) c.DrawText("pallino rosso: sorgente nel file" + (sa != null && sa.Serie.Count > 1 ? " · colori: " + string.Join(", ", sa.Serie.Select((s, i) => s.Nome)) : ""), r.Left + 4, r.Bottom - 4, p);
        }

        /// <summary>Due diagrammi polari (azimut ed elevazione) con la scala scelta nei Diagrammi (1.12.0; prima lineare 40 dB), con l'apertura a -3 dB.
        /// Piano E e piano H secondo l'orientamento degli elementi (H: azimut = E; V: elevazione = E).</summary>
        static void Polari(SKCanvas c, SKRect r, RunResult rr, string titolo, double angSerie, uint col)
        {
            using (var p = SchedaPdf.P(9.5f, true, false, col)) c.DrawText(titolo, r.Left, r.Top + 10, p);
            bool h = angSerie < 10 || angSerie > 170, v = Math.Abs(angSerie - 90) < 10;
            string tAz = "Azimut" + (h ? " (piano E)" : v ? " (piano H)" : ""), tEl = "Elevazione" + (v ? " (piano E)" : h ? " (piano H)" : "");
            float rad = Math.Min(r.Width / 4 - 14, (r.Height - 60) / 2);
            for (int q = 0; q < 2; q++)
            {
                float cx = r.Left + r.Width / 4 + q * r.Width / 2, cy = r.Top + 22 + rad;
                using (var pg = new SKPaint { Color = new SKColor(0xFFD3D1C7), Style = SKPaintStyle.Stroke, StrokeWidth = 0.6f, IsAntialias = true })
                {
                    // 1.12.0: la scala scelta nei Diagrammi (prima sempre lineare a 40 dB)
                    foreach (KeyValuePair<double, string> an in ScalaPolare.Anelli(scalaDiag, rr.GmaxDbi, scalaDiagAmp))
                        c.DrawCircle(cx, cy, rad * (float)ScalaPolare.Rho(scalaDiag, ScalaPolare.Esterno(scalaDiag, rr.GmaxDbi) - an.Key, rr.GmaxDbi, scalaDiagAmp), pg);
                    for (int a = 0; a < 360; a += 30) c.DrawLine(cx, cy, cx + rad * (float)Math.Sin(a * Math.PI / 180), cy - rad * (float)Math.Cos(a * Math.PI / 180), pg);
                }
                double[] d = q == 0 ? rr.AzCut : rr.ElCut;
                if (d == null) continue;
                using (var path = new SKPath())
                {
                    bool primo = true;
                    for (int k = 0; k < d.Length; k++)
                    {
                        double g = d[k];
                        if (g < -900) { primo = true; continue; }
                        double rho = ScalaPolare.Rho(scalaDiag, g, rr.GmaxDbi, scalaDiagAmp);
                        double ang = q == 0 ? (k - rr.PhiMax) * Math.PI / 180 : (90 - (k <= 180 ? k : k - 360)) * Math.PI / 180;   // avanti in alto (azimut), avanti a destra (elevazione)
                        float x = cx + rad * (float)(rho * Math.Sin(ang)), y = cy - rad * (float)(rho * Math.Cos(ang));
                        if (primo) { path.MoveTo(x, y); primo = false; } else path.LineTo(x, y);
                    }
                    if (q == 0) path.Close();
                    using (var pl = new SKPaint { Color = new SKColor(col), Style = SKPaintStyle.Stroke, StrokeWidth = 1.4f, IsAntialias = true }) c.DrawPath(path, pl);
                }
                double hp = q == 0 ? rr.HpbwAz : rr.HpbwEl;
                using (var p = SchedaPdf.P(8.5f, true, false, 0xFF3A4440)) c.DrawText(q == 0 ? tAz : tEl, cx - rad, r.Top + 22 + 2 * rad + 12, p);
                using (var p = SchedaPdf.P(8.5f, false, false, 0xFF5D6862)) c.DrawText("−3 dB: " + (hp > 0 && hp < 360 ? hp.ToString("0.0", CultureInfo.CurrentCulture) + "°" : "—") + " · " + TestoAnelli(rr.GmaxDbi), cx - rad, r.Top + 22 + 2 * rad + 24, p);
            }
        }

        /// <summary>1.12.0: scritta degli anelli della Scheda PDF secondo la scala dei Diagrammi.</summary>
        static string TestoAnelli(double gmax)
        {
            List<string> v = new List<string>();
            foreach (KeyValuePair<double, string> an in ScalaPolare.Anelli(scalaDiag, gmax, scalaDiagAmp)) v.Add(an.Value.Replace("-", "−"));
            string unita = ScalaPolare.Assoluta(scalaDiag) ? " dBi" : scalaDiag == ScalaPolare.Campo ? " E/Emax" : scalaDiag == ScalaPolare.Potenza ? " P/Pmax" : " dB";
            return "anelli " + string.Join(", ", v) + unita;
        }

        /// <summary>Stack: dal modello (copie uguali) o dalla distanza proposta in Rumore/GT/Stack; vista di fronte con le quote.</summary>
        BloccoScheda BloccoStack(Func<double, string> F, string u)
        {
            int righe, col; double dv, dh, hb = double.NaN; string fonte;
            if (scStackInfo != null)
            {
                righe = Math.Max(1, scStackInfo.Rows); col = Math.Max(1, scStackInfo.Cols);
                dv = scStackInfo.SpacingV; dh = scStackInfo.SpacingH; hb = scStackInfo.BaseHeight;
                fonte = "stack nel modello: " + scStackInfo.Copies + " antenne";
            }
            else if (ssUltimo != null && ssUltimo.Proposta != null)
            {
                bool hf = !double.IsNaN(ssUltimo.QuotaBase);
                righe = hf ? ssN : (ssCalc != null ? ssCalc.I("righe") : 2); col = hf ? 1 : (ssCalc != null ? ssCalc.I("col") : 1);
                dv = ssUltimo.Proposta.Dv; dh = ssUltimo.Proposta.Dh; if (hf) hb = ssUltimo.QuotaBase;
                fonte = string.Format(CultureInfo.CurrentCulture, "distanza proposta in Rumore/GT/Stack ({0}): G {1:0.00} dBi, G/T {2:0.00} dB/K", ssUltimo.Criterio, ssUltimo.Proposta.G, ssUltimo.Proposta.Gt);
            }
            else return null;
            righe = Math.Max(1, righe); col = Math.Max(1, col);
            int rr0 = righe, cc0 = col; double dv0 = dv, dh0 = dh, hb0 = hb; string fo = fonte;
            // antenna vista di fronte: per ogni serie il riflettore (elemento piu' lungo) con il suo orientamento, in scala
            var aste = new List<Tuple<double, double, uint>>();   // mezza lunghezza, angolo, colore
            if (scSa != null)
                for (int i = 0; i < scSa.Serie.Count; i++) aste.Add(Tuple.Create(scSa.Serie[i].El.Max(e => e.Lung) / 2, scSa.Serie[i].Angolo, ColSerie(i)));
            else aste.Add(Tuple.Create(0.5, 0.0, ColSerie(0)));
            double mezza = aste.Max(x => x.Item1);
            return Blocco(220, (c, r) =>
            {
                using (var p = SchedaPdf.P(9.5f, true, false, 0xFF1F6F5C)) c.DrawText("Stack " + rr0 + " × " + cc0 + " · " + fo, r.Left, r.Top + 10, p);
                double dvv = rr0 > 1 && !double.IsNaN(dv0) ? dv0 : 0, dhh = cc0 > 1 && !double.IsNaN(dh0) ? dh0 : 0;
                double W = dhh * (cc0 - 1) + 2 * mezza, H = dvv * (rr0 - 1) + 2 * mezza;
                float zonaW = r.Width - 200, zonaH = r.Height - 50;
                float k = (float)Math.Min(zonaW / Math.Max(W, 0.1), zonaH / Math.Max(H, 0.1));
                float cx0 = r.Left + 50 + (zonaW - (float)W * k) / 2 + (float)mezza * k, cyb = r.Top + 22 + (zonaH + (float)H * k) / 2 - (float)mezza * k;
                using (var pq = new SKPaint { Color = new SKColor(0xFF5D6862), StrokeWidth = 0.8f, IsAntialias = true })
                using (var pt = SchedaPdf.P(8.5f, false, false, 0xFF3A4440))
                {
                    for (int i = 0; i < rr0; i++)
                        for (int j = 0; j < cc0; j++)
                        {
                            float x = cx0 + (float)(j * dhh) * k, y = cyb - (float)(i * dvv) * k;
                            foreach (var a in aste)
                            {
                                float ex = (float)(a.Item1 * Math.Cos(a.Item2 * Math.PI / 180)) * k, ey = (float)(a.Item1 * Math.Sin(a.Item2 * Math.PI / 180)) * k;
                                using (var pa = new SKPaint { Color = new SKColor(a.Item3), StrokeWidth = 2, IsAntialias = true }) c.DrawLine(x - ex, y + ey, x + ex, y - ey, pa);
                            }
                            using (var pc = new SKPaint { Color = new SKColor(0xFF888780), IsAntialias = true }) c.DrawCircle(x, y, 3, pc);
                        }
                    if (rr0 > 1 && dvv > 0)
                    {
                        float x = cx0 - (float)mezza * k - 16;
                        c.DrawLine(x, cyb, x, cyb - (float)dvv * k, pq);
                        c.DrawLine(x - 4, cyb, x + 4, cyb, pq); c.DrawLine(x - 4, cyb - (float)dvv * k, x + 4, cyb - (float)dvv * k, pq);
                        TestoRuotato(c, F(dvv) + " " + u, x - 5, cyb - (float)dvv * k / 2 + 20, -90, pt);
                    }
                    if (cc0 > 1 && dhh > 0)
                    {
                        float y = cyb + (float)mezza * k + 14;
                        c.DrawLine(cx0, y, cx0 + (float)dhh * k, y, pq);
                        c.DrawLine(cx0, y - 4, cx0, y + 4, pq); c.DrawLine(cx0 + (float)dhh * k, y - 4, cx0 + (float)dhh * k, y + 4, pq);
                        string tq = F(dhh) + " " + u;
                        c.DrawText(tq, cx0 + (float)dhh * k / 2 - pt.MeasureText(tq) / 2, y + 12, pt);
                    }
                    float xt = r.Right - 145;
                    c.DrawText("vista di fronte (dal lobo), in scala", xt, r.Top + 34, pt);
                    if (rr0 > 1 && dvv > 0) c.DrawText("verticale: " + F(dvv) + " " + u, xt, r.Top + 50, pt);
                    if (cc0 > 1 && dhh > 0) c.DrawText("orizzontale: " + F(dhh) + " " + u, xt, r.Top + 64, pt);
                    if (!double.IsNaN(hb0)) c.DrawText("riga in basso: " + hb0.ToString("0.00", CultureInfo.CurrentCulture) + " m dal suolo", xt, r.Top + 78, pt);
                    if (mezza > 0)
                    {
                        double aria = dhh > 0 ? dhh - 2 * aste.Where(x => Math.Abs(Math.Cos(x.Item2 * Math.PI / 180)) > 0.5).Select(x => x.Item1 * Math.Abs(Math.Cos(x.Item2 * Math.PI / 180))).DefaultIfEmpty(0).Max() : double.NaN;
                        if (!double.IsNaN(aria)) c.DrawText("tra le punte affiancate: " + F(Math.Max(0, aria)) + " " + u, xt, r.Top + 92, pt);
                    }
                }
            }, "Stack");
        }

        // ------------------------------------------------------------------------------------------ anteprima e PDF
        void SchedaRidisegna()
        {
            if (scAnteprima == null) return;
            scAnteprima.Children.Clear();
            List<BloccoScheda> bl;
            try { bl = BlocchiScheda(); }
            catch (Exception ex) { scAnteprima.Children.Add(new TextBlock { Text = "Anteprima non riuscita: " + ex.Message, Foreground = Pal.B(Pal.Muted) }); Registro.Scrivi("ERRORE", "scheda PDF: " + ex); return; }
            const float scala = 1.6f;
            int wpx = (int)(SchedaPdf.Larghezza * scala) + 24;
            var foglio = new StackPanel { Spacing = 4, Background = Brushes.White, Width = wpx / 1.6 * 1.25 + 20 };
            foreach (var b in bl)
            {
                try
                {
                    int hpx = (int)Math.Ceiling(b.H * scala) + 2;
                    using (var bmp = new SKBitmap(wpx, hpx))
                    using (var cv = new SKCanvas(bmp))
                    {
                        cv.Clear(SKColors.White);
                        cv.Scale(scala);
                        b.D(cv, new SKRect(8, 0, 8 + SchedaPdf.Larghezza, b.H));
                        using (var img = SKImage.FromBitmap(bmp))
                        using (var data = img.Encode(SKEncodedImageFormat.Png, 100))
                        {
                            var ms = new MemoryStream(data.ToArray());
                            foglio.Children.Add(new Image { Source = new Bitmap(ms), Width = wpx / 1.6 * 1.25, Height = hpx / 1.6 * 1.25, Stretch = Stretch.Fill });
                        }
                    }
                }
                catch (Exception ex) { foglio.Children.Add(new TextBlock { Text = b.Nome + ": " + ex.Message, Foreground = Brushes.DarkRed }); }
            }
            scAnteprima.Children.Add(new Border { Background = Brushes.White, BorderBrush = Pal.B(Pal.Border), BorderThickness = new Thickness(1), Padding = new Thickness(10), Child = foglio });
            bool attesa = model != null && !scCalcoli.ContainsKey(ChiaveAlim(scAlim.SelectedIndex)) && (scStato.Text ?? "").StartsWith("calcolo");
            if (!attesa)
                scStato.Text = (scSa != null && scSa.Avvisi.Count > 0 ? "⚠ " + scSa.Avvisi.Count + (scSa.Avvisi.Count == 1 ? " foro troppo vicino. " : " fori troppo vicini. ") : "") + bl.Count + " parti nella scheda.";
        }

        async Task SalvaSchedaPdf()
        {
            if (model == null) { Status("Apri prima un modello."); return; }
            try
            {
                var bl = BlocchiScheda();
                string nome = string.IsNullOrEmpty(model.FileName) ? "Antenna" : Path.GetFileNameWithoutExtension(model.FileName);
                var pdf = new SchedaPdf("Scheda dell'antenna", "YA-NEC " + AppPaths.Version + " - " + nome);
                foreach (var b in bl) pdf.Disegno(b.H, b.D);
                IStorageFile fl = await StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
                {
                    Title = "Salva la scheda PDF dell'antenna",
                    SuggestedFileName = "Scheda " + nome + ".pdf",
                    DefaultExtension = "pdf",
                    FileTypeChoices = new[] { new FilePickerFileType("PDF") { Patterns = new[] { "*.pdf" } } }
                });
                if (fl == null) return;
                using (Stream st = await fl.OpenWriteAsync()) pdf.Scrivi(st);
                Registro.Scrivi("AZIONE", "scheda PDF dell'antenna: " + fl.Name + ", " + bl.Count + " parti");
                Status("Scheda PDF salvata: " + fl.Name);
            }
            catch (Exception ex) { Status("Errore nella scheda PDF: " + ex.Message, true); }
        }

        /// <summary>Per le prove (riga di comando e autotest): la scheda del modello aperto in un file, senza finestre.</summary>
        internal int SchedaSuFile(string percorso)
        {
            var bl = BlocchiScheda();
            var pdf = new SchedaPdf("Scheda dell'antenna", "YA-NEC " + AppPaths.Version);
            foreach (var b in bl) pdf.Disegno(b.H, b.D);
            using (var st = File.Create(percorso)) pdf.Scrivi(st);
            return bl.Count;
        }
    }
}
