// YA-NEC 1.15.0 - Avvisi: prova di convergenza (idea di Beppe IZ1BLH; bozzetto approvato da IC8TEM il 02/01/2027 13:15,
// doc/bozzetto-convergenza.png). Motore in Engine/Convergenza.cs.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using YaNec.Engine;

namespace YaNec
{
    public partial class MainWindow
    {
        Grid convTab;
        Border convVerdetto;
        TextBlock convVerdettoTxt, convStato;
        Button convUsa;
        GraficoConvergenza convGrafico;
        CheckBox convAuto;
        CancellationTokenSource convCts;
        Convergenza.Esito convUltimo;
        NecModel convModello;

        Control BuildConvergenzaPanel()
        {
            StackPanel sp = new StackPanel { Spacing = 6 };
            sp.Children.Add(Nota("Rifà il calcolo con 20, 40, 80 e 160 segmenti per λ (e 320 se serve) e guarda quanto cambiano impedenza, guadagno e F/B: se cambiano ancora, il modello non è affidabile. Idea di Beppe IZ1BLH."));
            convTab = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,Auto,Auto,Auto,Auto,Auto,Auto,Auto") };
            convGrafico = new GraficoConvergenza { Width = 560, Height = 170, Margin = new Thickness(16, 0, 0, 0), VerticalAlignment = VerticalAlignment.Top };
            WrapPanel riga = new WrapPanel();
            riga.Children.Add(convTab);
            riga.Children.Add(convGrafico);
            sp.Children.Add(riga);
            convVerdettoTxt = new TextBlock { TextWrapping = TextWrapping.Wrap, FontWeight = FontWeight.SemiBold };
            convVerdetto = new Border { Child = convVerdettoTxt, Padding = new Thickness(10, 6), CornerRadius = new CornerRadius(6), BorderThickness = new Thickness(1.5), IsVisible = false, MaxWidth = 1200, HorizontalAlignment = HorizontalAlignment.Left };
            sp.Children.Add(convVerdetto);
            Button b = Btn("Esegui la prova", true);
            b.Click += (s, e) => EseguiConvergenza();
            convUsa = Btn("Usa 80 segmenti per λ", false);
            convUsa.IsEnabled = false;
            ToolTip.SetTip(convUsa, "Risegmenta tutti i fili del modello aperto con i segmenti per λ consigliati dalla prova (sorgenti e carichi restano allo stesso punto del filo). Si può annullare.");
            convUsa.Click += (s, e) => UsaSegmentiConvergenza();
            convAuto = new CheckBox { Content = "Rifai la prova dopo ogni calcolo (più lento)", IsChecked = cfg.Get("convergenza_auto", "0") == "1", VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0) };
            convAuto.IsCheckedChanged += (s, e) => cfg.Set("convergenza_auto", convAuto.IsChecked == true ? "1" : "0");
            WrapPanel w = new WrapPanel(); w.Children.Add(b); w.Children.Add(convUsa); w.Children.Add(convAuto);
            sp.Children.Add(w);
            convStato = Nota("");
            sp.Children.Add(convStato);
            sp.Children.Add(Nota("Controllo del diametro: lunghezza del segmento ≥ 2,5 diametri (limite del thin-wire NEC-2; sotto serve il kernel esteso EK) e ≤ λ/10; si segnalano i fili fuori limite. " +
                "Soglie: variazione di Z 2 %, di guadagno 0,2 dB. La prova usa lo stesso terreno e la stessa frequenza del calcolo."));
            MostraConvergenza(null);
            return Pannello("Prova di convergenza (segmenti)", sp);
        }

        void MostraConvergenza(Convergenza.Esito e)
        {
            if (convTab == null) return;
            convTab.Children.Clear(); convTab.RowDefinitions.Clear();
            int r = 0;
            Action<string[], Color?[], bool> riga = (c, col, h) =>
            {
                convTab.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
                for (int j = 0; j < c.Length; j++)
                {
                    TextBlock t = new TextBlock { Text = c[j], FontWeight = h ? FontWeight.SemiBold : FontWeight.Normal };
                    if (col != null && col[j].HasValue) { t.Foreground = Pal.B(col[j].Value); t.FontWeight = FontWeight.SemiBold; }
                    Border bd = new Border { Child = t, Padding = new Thickness(8, 4), Background = h ? Pal.B(Pal.Panel2) : null, BorderBrush = Pal.B(Pal.Border), BorderThickness = new Thickness(0, 0, 1, 1) };
                    Grid.SetColumn(bd, j); Grid.SetRow(bd, r); convTab.Children.Add(bd);
                }
                r++;
            };
            riga(new[] { Lang.T("Segmenti per λ"), Lang.T("Segmenti"), Lang.T("Segmento / diametro"), Lang.T("Impedenza (Ω)"), Lang.T("Variazione Z"), Lang.T("Guadagno"), Lang.T("Variazione G"), "F/B" }, null, true);
            if (e == null)
            {
                riga(new[] { Lang.T("(premi «Esegui la prova»)"), "-", "-", "-", "-", "-", "-", "-" }, null, false);
                convGrafico.Passi = null; convGrafico.InvalidateVisual();
                return;
            }
            Color ar = Color.Parse("#C86E00");
            foreach (Convergenza.Passo p in e.Passi)
            {
                string nome = p.SegLambda == 0 ? Lang.T("modello aperto") : p.Nome;
                if (p.Errore != null) { riga(new[] { nome, p.Segmenti.ToString(CultureInfo.CurrentCulture), FN(p.SegDiam, 1), p.Errore, "", "", "", "" }, new Color?[] { null, null, null, Pal.Red, null, null, null, null }, false); continue; }
                string z = FN(p.Z.Real, 1) + (p.Z.Imaginary >= 0 ? " + j" : " − j") + FN(Math.Abs(p.Z.Imaginary), 1);
                Color? cz = double.IsNaN(p.DZ) ? (Color?)null : p.DZ <= Convergenza.SogliaZ ? Pal.Green : ar;
                Color? cg = double.IsNaN(p.DG) ? (Color?)null : p.DG <= Convergenza.SogliaG ? Pal.Green : ar;
                Color? cd = !double.IsNaN(p.SegDiam) && p.SegDiam < 2.5 ? Pal.Red : (Color?)null;
                riga(new[] { nome, p.Segmenti.ToString(CultureInfo.CurrentCulture), FN(p.SegDiam, 1), z,
                    double.IsNaN(p.DZ) ? "—" : FN(p.DZ, 1) + " %", FN(p.G, 2) + " dBi", double.IsNaN(p.DG) ? "—" : FN(p.DG, 2) + " dB", FN(Nz(p.Fb), 1) + " dB" },
                    new[] { (Color?)null, null, cd, null, cz, null, cg, null }, false);
            }
            convGrafico.Passi = e.Passi.Where(p => p.SegLambda > 0 && p.Errore == null).ToList();
            convGrafico.InvalidateVisual();
        }

        async void EseguiConvergenza()
        {
            if (model == null || convTab == null) return;
            convCts?.Cancel(); convCts = new CancellationTokenSource();
            CancellationToken ct = convCts.Token;
            NecModel m = model;
            double f = run != null ? run.FreqMHz : model.FreqMHz;
            convStato.Text = Lang.T("calcolo in corso…");
            convStato.Foreground = Pal.B(Pal.Muted);
            try
            {
                Convergenza.Esito e = await Task.Run(() => Convergenza.Esegui(m, f, ct), ct);
                if (ct.IsCancellationRequested || m != model) return;
                convUltimo = e; convModello = m;
                MostraConvergenza(e);
                convVerdetto.IsVisible = true;
                string extra = "";
                if (e.FiliCorti > 0) extra += " " + Lang.F("Con {0} segmenti per λ {1} segmenti sono più corti di 2,5 diametri: serve il kernel esteso (EK).", e.Consigliati, e.FiliCorti);
                if (e.FiliLunghi > 0) extra += " " + Lang.F("Nel modello aperto {0} segmenti sono più lunghi di λ/10.", e.FiliLunghi);
                if (!e.Convergente && e.Consigliati >= 320) extra += " " + Lang.T("Anche con 320 segmenti per λ non converge: controlla diametri, giunzioni e fili vicini (Controlla...).");
                string v = e.UltSL == 0 ? Lang.T("Prova non completa: servono almeno due passi calcolati.") : e.Convergente
                    ? Lang.F("Convergente: da {0} segmenti per λ in su Z cambia meno del 2 % e il guadagno meno di 0,2 dB (ultimo passo: {1} %, {2} dB).", e.Consigliati, FN(e.UltDZ, 1), FN(e.UltDG, 2))
                    : Lang.F("Non ancora convergente: da {0} a {1} segmenti per λ l'impedenza cambia del {2} % e il guadagno di {3} dB (soglie 2 % e 0,2 dB).", e.PenSL, e.UltSL, FN(e.UltDZ, 1), FN(e.UltDG, 2));
                convVerdettoTxt.Text = v + extra;
                Color c = e.Convergente ? Pal.Green : Color.Parse("#C86E00");
                convVerdetto.BorderBrush = Pal.B(c);
                convVerdetto.Background = Pal.B(Pal.A(30, c));
                convVerdettoTxt.Foreground = Pal.B(e.Convergente ? Pal.Fore : Color.Parse("#9A5200"));
                convUsa.Content = Lang.F("Usa {0} segmenti per λ", e.Consigliati);
                convUsa.IsEnabled = e.Consigliati > 0;
                convStato.Text = "";
                Registro.Scrivi("CALCOLO", "prova di convergenza: " + string.Join("; ", e.Passi.Select(p => (p.SegLambda == 0 ? "aperto" : p.SegLambda + "/λ") + " " +
                    (p.Errore ?? string.Format(CultureInfo.InvariantCulture, "Z {0:0.00}{1:+0.00;-0.00}j G {2:0.00}", p.Z.Real, p.Z.Imaginary, p.G)))) + " -> " + e.Verdetto);
            }
            catch (OperationCanceledException) { }
            catch (Exception ex) { convStato.Text = Lang.T("Prova di convergenza non riuscita: ") + ex.Message; convStato.Foreground = Pal.B(Pal.Red); }
        }

        void UsaSegmentiConvergenza()
        {
            if (convUltimo == null || model == null || convModello != model || convUltimo.Consigliati <= 0) return;
            double f = run != null ? run.FreqMHz : model.FreqMHz;
            NecModel m = Convergenza.Risegmenta(model, f, convUltimo.Consigliati);
            m.FileName = model.FileName;
            Registro.Scrivi("AZIONE", "segmentazione dalla prova di convergenza: " + convUltimo.Consigliati + " segmenti per lambda");
            GeoMetti(m, true);
            Status(Lang.F("{0} segmenti per λ dalla prova di convergenza. \"Annulla\" torna indietro.", convUltimo.Consigliati));
        }
    }

    /// <summary>Grafico di R e X al variare dei segmenti per lambda (scala logaritmica in x).</summary>
    public class GraficoConvergenza : Control
    {
        public List<Convergenza.Passo> Passi;

        public override void Render(DrawingContext ctx)
        {
            Rect b = new Rect(Bounds.Size);
            ctx.DrawRectangle(Pal.B(Pal.Panel), Pal.P(Pal.Border, 1), b);
            Draw.Text(ctx, Lang.T("Z al variare dei segmenti per λ"), 8, 4, 11, Pal.Muted);
            if (Passi == null || Passi.Count < 2) return;
            double x0 = 44, x1 = b.Width - 24, y0 = 24, y1 = b.Height - 22;
            double vmin = Passi.Min(p => Math.Min(p.Z.Real, p.Z.Imaginary)), vmax = Passi.Max(p => Math.Max(p.Z.Real, p.Z.Imaginary));
            if (vmax - vmin < 1e-6) { vmax += 1; vmin -= 1; }
            double pad = (vmax - vmin) * 0.1; vmin -= pad; vmax += pad;
            double lmin = Math.Log(Passi[0].SegLambda), lmax = Math.Log(Passi[Passi.Count - 1].SegLambda);
            Func<int, double> px = s => x0 + (Math.Log(s) - lmin) / Math.Max(1e-9, lmax - lmin) * (x1 - x0);
            Func<double, double> py = v => y1 - (v - vmin) / (vmax - vmin) * (y1 - y0);
            for (int k = 0; k <= 4; k++)
            {
                double v = vmin + (vmax - vmin) * k / 4;
                ctx.DrawLine(Pal.P(Pal.ChartGrid, 0.6), new Point(x0, py(v)), new Point(x1, py(v)));
                Draw.Text(ctx, v.ToString("0.#", CultureInfo.CurrentCulture), 4, py(v) - 7, 10, Pal.Muted);
            }
            foreach (Convergenza.Passo p in Passi) Draw.TextC(ctx, p.SegLambda.ToString(CultureInfo.CurrentCulture), px(p.SegLambda), y1 + 10, 10, Pal.Muted);
            Color cr = Color.Parse("#1967D2"), cx = Color.Parse("#9640C8");
            foreach (var serie in new[] { Tuple.Create("R", cr, (Func<Convergenza.Passo, double>)(p => p.Z.Real)), Tuple.Create("X", cx, (Func<Convergenza.Passo, double>)(p => p.Z.Imaginary)) })
            {
                Point? prev = null;
                foreach (Convergenza.Passo p in Passi)
                {
                    Point q = new Point(px(p.SegLambda), py(serie.Item3(p)));
                    if (prev.HasValue) ctx.DrawLine(Pal.P(serie.Item2, 2.2), prev.Value, q);
                    ctx.DrawEllipse(Pal.B(serie.Item2), null, q, 3.5, 3.5);
                    prev = q;
                }
                Draw.Text(ctx, serie.Item1, prev.Value.X + 6, prev.Value.Y - 8, 11, serie.Item2, FontWeight.Bold);
            }
        }
    }
}
