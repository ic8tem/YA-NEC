// YA-NEC - Geometria > Copia > inserisci doppia polarizzazione, linguetta «Distanza migliore».
// 1.11.2 (bozzetto approvato da IC8TEM il 10/12/2026 13:00, «si procedi»): distanza lungo il boom da lambda/8 a lambda/4 e calcolo
// della distanza migliore con il carico pari all'impedenza dell'antenna sul radiatore spento (metodo di IC8TEM).
// Migliorie di Claude approvate nel bozzetto: scelta del carico (coniugato, Z0) e isolamento tra i due connettori.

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
using Avalonia.Threading;
using YaNec.Engine;

namespace YaNec
{
    public partial class MainWindow
    {
        double geoDpFraz = 0.125;          // distanza lungo il boom in lambda (da 1/8 a 1/4)
        int geoDpVista, geoDpCarico;       // linguetta: 0 Inserisci, 1 Distanza migliore; carico: 0 Z, 1 coniugato, 2 Z0
        string geoDpBoomS = "30", geoDpIsoS = "12";
        SchedaAntenna.EsitoDistanza geoDpEsito;
        NecModel geoDpEsitoModello;
        CancellationTokenSource geoDpCts;
        const int GeoDpPassi = 11;

        double GeoDpLambda() { return 299.792458 / (model != null && model.FreqMHz > 0 ? model.FreqMHz : 144.3); }

        /// <summary>Riga «Distanza lungo il boom»: cursore da lambda/8 a lambda/4 e millimetri scritti a mano (tenuti nell'intervallo).</summary>
        Control GeoDpRigaDistanza()
        {
            double lam = GeoDpLambda();
            StackPanel r = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6 };
            Slider sl = new Slider { Minimum = 0.125, Maximum = 0.25, Value = geoDpFraz, Width = 220, SmallChange = 0.005, LargeChange = 0.025, VerticalAlignment = VerticalAlignment.Center };
            TextBlock lv = new TextBlock { FontWeight = FontWeight.SemiBold, Foreground = Pal.B(Pal.Fore), VerticalAlignment = VerticalAlignment.Center, MinWidth = 70 };
            TextBox mm = new TextBox { Width = 80, Margin = new Thickness(2), FontFamily = Pal.Mono, VerticalAlignment = VerticalAlignment.Center };
            bool interno = false;
            Action scrivi = () =>
            {
                interno = true;
                lv.Text = geoDpFraz.ToString("0.000", CultureInfo.CurrentCulture) + " λ";
                mm.Text = (geoDpFraz * lam * 1000).ToString("0", CultureInfo.CurrentCulture);
                sl.Value = geoDpFraz;
                interno = false;
            };
            sl.PropertyChanged += (s, e) =>
            {
                if (e.Property != Slider.ValueProperty || interno) return;
                geoDpFraz = Math.Round(sl.Value / 0.005) * 0.005;
                scrivi(); GeoAnteprima();
            };
            mm.LostFocus += (s, e) =>
            {
                double v; if (!double.TryParse((mm.Text ?? "").Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out v)) { scrivi(); return; }
                geoDpFraz = Math.Max(0.125, Math.Min(0.25, v / 1000 / lam));
                scrivi(); GeoAnteprima();
            };
            mm.KeyDown += (s, e) => { if (e.Key == Avalonia.Input.Key.Enter) Focus(); };
            scrivi();
            r.Children.Add(Lbl("λ/8")); r.Children.Add(sl); r.Children.Add(Lbl("λ/4"));
            r.Children.Add(lv); r.Children.Add(mm); r.Children.Add(Lbl("mm"));
            return r;
        }

        /// <summary>Contenuto della linguetta «Distanza migliore».</summary>
        void GeoDpPannelloDistanza(StackPanel p)
        {
            p.Children.Add(GeoRiga("Carico sul radiatore spento", Scelta(new[] { "Z dell'antenna (R + jX)", "coniugato (R − jX)", "Z0 del cavo" }, geoDpCarico, k => { geoDpCarico = k; })));
            p.Children.Add(Nota("Da λ/8 a λ/4 in " + GeoDpPassi + " passi. Per ogni distanza alimento una serie e al centro del radiatore dell'altra, spento, metto un carico (LD 4) pari all'impedenza dell'antenna calcolata da sola; poi il contrario. "
                + "Perdita = guadagno dell'antenna da sola meno guadagno con l'altra serie montata, la peggiore delle due polarizzazioni. Isolamento = potenza che finisce nel carico rispetto a quella in ingresso. "
                + "Scelta: la perdita piu' piccola; a pari merito (0,01 dB) la distanza piu' corta."));
            TextBlock stato = new TextBlock { Foreground = Pal.B(Pal.Muted), FontSize = 13, TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center };
            StackPanel risultati = new StackPanel { Spacing = 6 };
            Button calc = Btn("Calcola", true);
            Button usa = Btn("Usa questa", false);
            usa.IsVisible = false;
            StackPanel bt = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Margin = new Thickness(0, 4, 0, 0) };
            bt.Children.Add(calc); bt.Children.Add(usa); bt.Children.Add(stato);
            p.Children.Add(bt);
            p.Children.Add(risultati);

            Action mostra = () =>
            {
                risultati.Children.Clear();
                var es = geoDpEsito;
                if (es == null || !ReferenceEquals(geoDpEsitoModello, model)) { usa.IsVisible = false; return; }
                risultati.Children.Add(GeoDpTabella(es));
                risultati.Children.Add(new GraficoDistanzaDoppia { Esito = es, Height = 190, Margin = new Thickness(0, 4, 0, 0) });
                if (!string.IsNullOrEmpty(es.Nota)) risultati.Children.Add(Nota(es.Nota));
                if (es.Migliore >= 0)
                {
                    var b = es.Righe[es.Migliore];
                    usa.Content = string.Format(CultureInfo.CurrentCulture, "Usa questa ({0:0.000} λ, {1:0} mm)", b.Frazione, b.DistM * 1000);
                    usa.IsVisible = true;
                }
            };
            usa.Click += (s, e) =>
            {
                var es = geoDpEsito; if (es == null || es.Migliore < 0) return;
                geoDpFraz = es.Righe[es.Migliore].Frazione;
                geoDpVista = 0;
                struttDestraHost.Content = GeoPannello("Copia");
                GeoAnteprima();
            };
            calc.Click += (s, e) =>
            {
                if (model == null) return;
                double boom = GeoNum(geoDpBoom, 30), iso = GeoNum(geoDpIso, 12);
                if (boom < 0 || iso < 0) { stato.Text = "boom e isolatore non possono essere negativi"; return; }
                double sp = (iso + boom / 2) / 1000.0;
                if (geoDpCts != null) geoDpCts.Cancel();
                geoDpCts = new CancellationTokenSource();
                CancellationToken ct = geoDpCts.Token;
                NecModel m0 = model; bool destra = geoDpDestra; int carico = geoDpCarico;
                stato.Text = "calcolo in corso...";
                calc.IsEnabled = false;
                Task.Run(() => SchedaAntenna.DistanzaMigliore(m0, sp, destra, carico, GeoDpPassi, ct,
                    (a, b) => Dispatcher.UIThread.Post(() => { if (!ct.IsCancellationRequested) stato.Text = "calcolo " + a + " di " + b + "..."; })), ct)
                .ContinueWith(t => Dispatcher.UIThread.Post(() =>
                {
                    calc.IsEnabled = true;
                    if (t.IsCanceled || ct.IsCancellationRequested) return;
                    if (t.Exception != null) { stato.Text = "Calcolo non riuscito: " + t.Exception.GetBaseException().Message; return; }
                    if (!ReferenceEquals(m0, model)) { stato.Text = "il modello e' cambiato: ricalcola"; return; }
                    geoDpEsito = t.Result; geoDpEsitoModello = m0;
                    var es = t.Result;
                    stato.Text = string.Format(CultureInfo.CurrentCulture, "Z dell'antenna da sola: {0} {1:0.0} {2} j{3:0.0} ohm", es.NomeOrig, es.ZOrig.Real, es.ZOrig.Imaginary < 0 ? "−" : "+", Math.Abs(es.ZOrig.Imaginary));
                    Registro.Scrivi("CALCOLO", "distanza migliore doppia polarizzazione: " + (es.Migliore >= 0
                        ? string.Format(CultureInfo.InvariantCulture, "{0:0.000} lambda ({1:0} mm), perdita {2:0.00} dB, isolamento {3:0} dB", es.Righe[es.Migliore].Frazione, es.Righe[es.Migliore].DistM * 1000, es.Righe[es.Migliore].PerditaDb, es.Righe[es.Migliore].IsolDb)
                        : "nessuna distanza calcolabile"));
                    mostra();
                }));
            };
            mostra();
        }

        Control GeoDpTabella(SchedaAntenna.EsitoDistanza es)
        {
            string[] tit = { "distanza", "G " + es.NomeOrig + " (dBi)", "G " + es.NomeNuova + " (dBi)", "F/B peggiore", "ROS peggiore", "isolamento", "perdita max" };
            Grid g = new Grid { ColumnDefinitions = new ColumnDefinitions("1.6*,*,*,*,*,*,*") };
            for (int i = 0; i <= es.Righe.Count + 1; i++) g.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
            Action<int, int, string, bool, bool> cella = (r, c, t, testa, evid) =>
            {
                var tb = new TextBlock { Text = t, FontSize = 12.5, FontFamily = testa ? FontFamily.Default : Pal.Mono, Foreground = Pal.B(testa ? Pal.Muted : evid ? Pal.Green : Pal.Fore), HorizontalAlignment = c == 0 ? HorizontalAlignment.Left : HorizontalAlignment.Right, Margin = new Thickness(4, 2) };
                var bo = new Border { Child = tb, Background = evid ? Pal.B(Pal.OkBg) : Brushes.Transparent };
                Grid.SetRow(bo, r); Grid.SetColumn(bo, c); g.Children.Add(bo);
            };
            for (int c = 0; c < tit.Length; c++) cella(0, c, tit[c], true, false);
            // riga dell'antenna da sola, per confronto
            cella(1, 0, "da sola", true, false);
            cella(1, 1, es.GrifOrig.ToString("0.00", CultureInfo.CurrentCulture), false, false);
            cella(1, 2, es.GrifNuova.ToString("0.00", CultureInfo.CurrentCulture), false, false);
            for (int k = 0; k < es.Righe.Count; k++)
            {
                var x = es.Righe[k]; bool ev = k == es.Migliore; int r = k + 2;
                cella(r, 0, string.Format(CultureInfo.CurrentCulture, "{0:0.000} λ · {1:0} mm", x.Frazione, x.DistM * 1000), false, ev);
                if (x.Errore != null)
                {
                    var te = new TextBlock { Text = x.Errore, FontSize = 12.5, Foreground = Pal.B(Pal.Red), HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(4, 2) };
                    Grid.SetRow(te, r); Grid.SetColumn(te, 1); Grid.SetColumnSpan(te, 6); g.Children.Add(te);
                    continue;
                }
                cella(r, 1, x.GOrig.ToString("0.00", CultureInfo.CurrentCulture), false, ev);
                cella(r, 2, x.GNuova.ToString("0.00", CultureInfo.CurrentCulture), false, ev);
                cella(r, 3, x.FbPeggiore.ToString("0.0", CultureInfo.CurrentCulture) + " dB", false, ev);
                cella(r, 4, x.RosPeggiore.ToString("0.00", CultureInfo.CurrentCulture), false, ev);
                cella(r, 5, double.IsNaN(x.IsolDb) ? "-" : x.IsolDb.ToString("0", CultureInfo.CurrentCulture) + " dB", false, ev);
                cella(r, 6, x.PerditaDb.ToString("0.00", CultureInfo.CurrentCulture) + " dB", false, ev);
            }
            return GeoBox(g);
        }
    }

    /// <summary>1.11.2: guadagno delle due polarizzazioni (scala a sinistra) e isolamento (tratteggiato, scala a destra) in funzione della distanza.</summary>
    public class GraficoDistanzaDoppia : Control
    {
        public SchedaAntenna.EsitoDistanza Esito;

        public override void Render(DrawingContext dc)
        {
            base.Render(dc);
            var es = Esito; if (es == null) return;
            var righe = es.Righe.Where(x => x.Errore == null).ToList();
            if (righe.Count < 2) return;
            double W = Bounds.Width, H = Bounds.Height, l = 48, r = 48, t = 10, b = 26;
            double pw = W - l - r, ph = H - t - b; if (pw < 50 || ph < 40) return;
            dc.FillRectangle(Pal.B(Pal.ChartBg), new Rect(0, 0, W, H));
            double gmin = righe.Min(x => Math.Min(x.GOrig, x.GNuova)), gmax = Math.Max(righe.Max(x => Math.Max(x.GOrig, x.GNuova)), Math.Max(es.GrifOrig, es.GrifNuova));
            if (gmax - gmin < 0.2) { double c = (gmax + gmin) / 2; gmin = c - 0.1; gmax = c + 0.1; }
            double pad = (gmax - gmin) * 0.1; gmin -= pad; gmax += pad;
            var iso = righe.Where(x => !double.IsNaN(x.IsolDb)).ToList();
            double imin = iso.Count > 0 ? iso.Min(x => x.IsolDb) - 2 : -40, imax = iso.Count > 0 ? iso.Max(x => x.IsolDb) + 2 : 0;
            Func<double, double> X = fr => l + (fr - 0.125) / 0.125 * pw;
            Func<double, double> Yg = v => t + (gmax - v) / (gmax - gmin) * ph;
            Func<double, double> Yi = v => t + (imax - v) / (imax - imin) * ph;
            var griglia = new Pen(Pal.B(Pal.ChartGrid), 1);
            var testo = Pal.B(Pal.ChartText);
            Action<string, double, double, bool> scrivi = (s, x, y, destra) =>
            {
                var ft = new FormattedText(s, CultureInfo.CurrentCulture, FlowDirection.LeftToRight, Typeface.Default, 11, testo);
                dc.DrawText(ft, new Point(destra ? x : x - ft.Width, y - ft.Height / 2));
            };
            for (int i = 0; i <= 4; i++)
            {
                double y = t + ph * i / 4;
                dc.DrawLine(griglia, new Point(l, y), new Point(l + pw, y));
                scrivi((gmax - (gmax - gmin) * i / 4).ToString("0.00", CultureInfo.CurrentCulture), l - 4, y, false);
                scrivi((imax - (imax - imin) * i / 4).ToString("0", CultureInfo.CurrentCulture), l + pw + 4, y, true);
            }
            foreach (double fr in new[] { 0.125, 0.15, 0.175, 0.2, 0.225, 0.25 })
            {
                dc.DrawLine(griglia, new Point(X(fr), t), new Point(X(fr), t + ph));
                var ft = new FormattedText(fr.ToString("0.000", CultureInfo.CurrentCulture) + " λ", CultureInfo.CurrentCulture, FlowDirection.LeftToRight, Typeface.Default, 11, testo);
                dc.DrawText(ft, new Point(X(fr) - ft.Width / 2, t + ph + 6));
            }
            if (es.Migliore >= 0)
            {
                double xm = X(es.Righe[es.Migliore].Frazione);
                dc.DrawLine(new Pen(Pal.B(Pal.Green), 2), new Point(xm, t), new Point(xm, t + ph));
            }
            Action<Func<SchedaAntenna.RigaDistanza, double>, Func<double, double>, Color, bool> linea = (val, Y, col, tratt) =>
            {
                var pen = new Pen(new SolidColorBrush(col), 2) { DashStyle = tratt ? new DashStyle(new double[] { 4, 3 }, 0) : null };
                var pts = righe.Where(x => !double.IsNaN(val(x))).Select(x => new Point(X(x.Frazione), Y(val(x)))).ToList();
                for (int i = 1; i < pts.Count; i++) dc.DrawLine(pen, pts[i - 1], pts[i]);
                foreach (var pt in pts) dc.DrawEllipse(new SolidColorBrush(col), null, pt, 2.5, 2.5);
            };
            linea(x => x.GOrig, Yg, Pal.Accent, false);
            linea(x => x.GNuova, Yg, Pal.Orange, false);
            linea(x => x.IsolDb, Yi, Pal.Violet, true);
            var f1 = new FormattedText("— G " + es.NomeOrig, CultureInfo.CurrentCulture, FlowDirection.LeftToRight, Typeface.Default, 11, new SolidColorBrush(Pal.Accent));
            dc.DrawText(f1, new Point(l + 6, t + 2));
            var f2 = new FormattedText("— G " + es.NomeNuova, CultureInfo.CurrentCulture, FlowDirection.LeftToRight, Typeface.Default, 11, new SolidColorBrush(Pal.Orange));
            dc.DrawText(f2, new Point(l + 60, t + 2));
            var f3 = new FormattedText("- - isolamento (dB, a destra)", CultureInfo.CurrentCulture, FlowDirection.LeftToRight, Typeface.Default, 11, new SolidColorBrush(Pal.Violet));
            dc.DrawText(f3, new Point(l + 114, t + 2));
        }
    }
}
