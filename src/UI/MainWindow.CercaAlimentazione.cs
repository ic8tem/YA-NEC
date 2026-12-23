// YA-NEC 1.11.6 - «Cerca alimentazione e adattamento», alla lettera dal bozzetto approvato da IC8TEM il 23/12/2026 15:09 ("si, potresti
// farlo pure per le altre antenne semplici (dipoli e verticali). compila e pubblica"). Riquadro nell'Ottimizzatore (visibile quando il
// modello non e' una Yagi riconosciuta: loop, delta, quad, dipoli, verticali, filari) che apre la finestra: a sinistra banda, collegamento
// (balun e cavo), dove cercare e adattamento; a destra la tabella dei punti, il disegno con i punti trovati, la riga scelta con guadagno ed
// elevazione e i comandi Diagramma, Sweep, Applica al modello, Annulla. Calcolo in Engine/CercaAlimentazione.cs.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Numerics;
using System.Threading;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Shapes;
using Avalonia.Layout;
using Avalonia.Media;
using YaNec.Engine;

namespace YaNec
{
    public partial class MainWindow
    {
        Border cercaAlimBox;
        NecModel cercaAlimPrima;

        static readonly string[] CercaBalunNomi = { "1:1", "1,5:1", "2:1", "4:1", "6:1", "9:1" };
        static readonly double[] CercaBalunRapporti = { 1, 1.5, 2, 4, 6, 9 };

        Control PannelloCercaAlimentazione()
        {
            StackPanel sp = new StackPanel { Spacing = 4 };
            sp.Children.Add(new TextBlock { Text = "Cerca alimentazione e adattamento", FontSize = 15, FontWeight = FontWeight.Bold, Foreground = Pal.B(Pal.Fore) });
            sp.Children.Add(Nota("Per loop, delta, quad, dipoli e verticali: prova l'alimentazione in ogni segmento e calcola la bobina, il condensatore o la rete L che porta il ROS sotto il limite con il balun scelto. Le coordinate dei fili non cambiano."));
            Button b = Btn("Cerca alimentazione e adattamento…", true);
            b.Click += (s, e) => ApriCercaAlimentazione();
            sp.Children.Add(b);
            cercaAlimBox = new Border
            {
                Background = Pal.B(Pal.Panel), BorderBrush = Pal.B(Pal.Accent), BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(8),
                Padding = new Thickness(12, 10), Margin = new Thickness(0, 0, 0, 10), Child = sp
            };
            CercaAlimVisibile();
            return cercaAlimBox;
        }

        /// <summary>Il riquadro si vede quando il modello non e' una Yagi riconosciuta (per la Yagi c'e' l'Adattamento diretto a Z0).</summary>
        void CercaAlimVisibile()
        {
            if (cercaAlimBox == null) return;
            string perche;
            cercaAlimBox.IsVisible = model != null && !AdattaZ0.Riconosciuta(model, out perche);
        }

        void ApriCercaAlimentazione()
        {
            if (model == null) { Status("Nessun modello aperto.", true); return; }
            string no = CercaAlimentazione.NonPossibile(CercaAlimentazione.SenzaAdattamento(model));
            if (no != null) { Status(no, true); return; }
            NecModel m0 = model;
            CultureInfo cc = CultureInfo.CurrentCulture;
            Window w = new Window
            {
                Title = Lang.T("Cerca alimentazione e adattamento") + " — " + (string.IsNullOrEmpty(m0.FileName) ? "modello" : System.IO.Path.GetFileName(m0.FileName)),
                Width = Math.Min(1180, Math.Max(980, Bounds.Width - 80)), Height = 720, WindowStartupLocation = WindowStartupLocation.CenterOwner,
                Background = Pal.B(Pal.Panel), Icon = Icon
            };
            // ---------------- colonna di sinistra
            double fm = m0.FreqMHz;
            double mezza = Math.Max(0.001, Math.Round(fm * 0.0141, 3));
            TextBox tF1 = Tb(Fmt(fm - mezza, 3), 74), tF2 = Tb(Fmt(fm + mezza, 3), 74);
            TextBlock lCentro = Nota("");
            Action centro = () => lCentro.Text = Lang.F("Centro {0} MHz", Fmt(0.5 * (ParseNum(tF1.Text, fm) + ParseNum(tF2.Text, fm)), 3));
            tF1.TextChanged += (s, e) => centro(); tF2.TextChanged += (s, e) => centro(); centro();
            ComboBox cBalun = new ComboBox { ItemsSource = CercaBalunNomi, MinWidth = 80, Margin = new Thickness(3) };
            TextBox tCavo = Tb("50", 50);
            int ib = 0;
            for (int k = 0; k < CercaBalunRapporti.Length; k++) if (Math.Abs(m0.Z0 - 50 * CercaBalunRapporti[k]) < 0.5) ib = k;
            if (ib == 0 && Math.Abs(m0.Z0 - 50) > 0.5) tCavo.Text = Fmt(m0.Z0, 1);
            cBalun.SelectedIndex = ib;
            TextBlock lZt = Nota("");
            Func<double> zt = () => ParseNum(tCavo.Text, 50) * CercaBalunRapporti[Math.Max(0, cBalun.SelectedIndex)];
            Action aggZt = () => lZt.Text = Lang.F("antenna da adattare a {0} Ω", Fmt(zt(), 0));
            cBalun.SelectionChanged += (s, e) => aggZt(); tCavo.TextChanged += (s, e) => aggZt(); aggZt();
            TextBox tRos = Tb("1,7", 50);
            // fili
            SegmentGeometry g0 = Analysis.GeometriaDiCalcolo(CercaAlimentazione.SenzaAdattamento(m0), fm);
            SortedDictionary<int, int> perTag = CercaAlimentazione.SegmentiPerTag(g0);
            Dictionary<int, CheckBox> cTag = new Dictionary<int, CheckBox>();
            StackPanel fili = new StackPanel();
            foreach (KeyValuePair<int, int> kv in perTag)
            {
                CheckBox c = new CheckBox { Content = Lang.F("Filo {0} ({1} segmenti)", kv.Key, kv.Value), IsChecked = true, Margin = new Thickness(3, 0) };
                cTag[kv.Key] = c; fili.Children.Add(c);
            }
            double zMax = 0;
            for (int i = 0; i < g0.N; i++) zMax = Math.Max(zMax, Math.Max(g0.Z1[i], g0.Z2[i]));
            TextBox tQuota = Tb(Fmt(Math.Ceiling(zMax * 100) / 100, 2), 60);
            RadioButton rAuto = new RadioButton { Content = new TextBlock { Text = "Automatico (bobina, condensatore o rete L)", TextWrapping = TextWrapping.Wrap }, IsChecked = true, GroupName = "cercaAd", Margin = new Thickness(3, 0) };
            RadioButton rBob = new RadioButton { Content = new TextBlock { Text = "Solo bobina", TextWrapping = TextWrapping.Wrap }, GroupName = "cercaAd", Margin = new Thickness(3, 0) };
            RadioButton rNo = new RadioButton { Content = new TextBlock { Text = "Nessuno", TextWrapping = TextWrapping.Wrap }, GroupName = "cercaAd", Margin = new Thickness(3, 0) };
            CheckBox cDivisa = new CheckBox { Content = new TextBlock { Text = "Bobina divisa sui due rami", TextWrapping = TextWrapping.Wrap }, IsChecked = true, Margin = new Thickness(3, 0) };
            ToolTip.SetTip(cDivisa, "Solo per le indicazioni: la bobina si divide in due meta' uguali, una per ramo, cosi' l'antenna resta bilanciata. Il calcolo e' lo stesso.");
            Button bCerca = Btn(Lang.F("Cerca ({0} segmenti)", g0.N), true);
            bCerca.HorizontalAlignment = HorizontalAlignment.Stretch;
            ProgressBar pb = new ProgressBar { Height = 4, IsVisible = false, Minimum = 0, Maximum = 1 };
            Func<string, Control, Control> riga = (et, c) =>
            {
                WrapPanel wp = new WrapPanel { Margin = new Thickness(0, 1) };
                if (!string.IsNullOrEmpty(et)) wp.Children.Add(new TextBlock { Text = et, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 4, 0) });
                wp.Children.Add(c);
                return wp;
            };
            Func<string, string, TextBlock> titolo = (n, t) => new TextBlock { Text = n + "  " + Lang.T(t), FontWeight = FontWeight.SemiBold, Foreground = Pal.B(Pal.Fore), Margin = new Thickness(0, 10, 0, 2) };
            StackPanel sx = new StackPanel { Spacing = 2 };
            sx.Children.Add(titolo("1", "Banda"));
            WrapPanel wpF = new WrapPanel();
            wpF.Children.Add(new TextBlock { Text = "Da", VerticalAlignment = VerticalAlignment.Center }); wpF.Children.Add(tF1);
            wpF.Children.Add(new TextBlock { Text = "a", VerticalAlignment = VerticalAlignment.Center }); wpF.Children.Add(tF2);
            wpF.Children.Add(new TextBlock { Text = "MHz", VerticalAlignment = VerticalAlignment.Center, Foreground = Pal.B(Pal.Muted) });
            sx.Children.Add(wpF); sx.Children.Add(lCentro);
            sx.Children.Add(titolo("2", "Collegamento"));
            WrapPanel wpB = new WrapPanel();
            wpB.Children.Add(new TextBlock { Text = "Balun", VerticalAlignment = VerticalAlignment.Center }); wpB.Children.Add(cBalun);
            wpB.Children.Add(new TextBlock { Text = "cavo", VerticalAlignment = VerticalAlignment.Center }); wpB.Children.Add(tCavo);
            wpB.Children.Add(new TextBlock { Text = "Ω", VerticalAlignment = VerticalAlignment.Center });
            sx.Children.Add(wpB); sx.Children.Add(lZt);
            sx.Children.Add(riga("ROS massimo", tRos));
            sx.Children.Add(titolo("3", "Dove cercare"));
            sx.Children.Add(new ScrollViewer { Content = fili, MaxHeight = 150 });
            WrapPanel wpQ = new WrapPanel();
            wpQ.Children.Add(new TextBlock { Text = "Quota massima", VerticalAlignment = VerticalAlignment.Center }); wpQ.Children.Add(tQuota);
            wpQ.Children.Add(new TextBlock { Text = "m", VerticalAlignment = VerticalAlignment.Center });
            ToolTip.SetTip(tQuota, "Si provano solo i segmenti con il centro sotto questa quota (per esempio per alimentare dal tetto senza salire).");
            sx.Children.Add(wpQ);
            sx.Children.Add(titolo("4", "Adattamento"));
            sx.Children.Add(rAuto); sx.Children.Add(rBob); sx.Children.Add(rNo); sx.Children.Add(cDivisa);
            sx.Children.Add(new Border { Height = 8 });
            sx.Children.Add(bCerca); sx.Children.Add(pb);
            Border colSx = new Border { Width = 270, Padding = new Thickness(12, 4, 12, 10), BorderBrush = Pal.B(Pal.Border), BorderThickness = new Thickness(0, 0, 1, 0),
                Child = new ScrollViewer { Content = sx, HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled } };

            // ---------------- colonna di destra
            TextBlock lRis = Nota("Premi Cerca: i punti si ordinano per ROS al centro della banda.");
            Grid tab = new Grid { ColumnDefinitions = new ColumnDefinitions("80,60,64,*,56,56,56,40") };
            ScrollViewer svTab = new ScrollViewer { Content = tab, VerticalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Auto };
            Canvas disegno = new Canvas { Width = 200, Height = 170, Background = Pal.B(Pal.Panel2) };
            StackPanel det = new StackPanel { Spacing = 2, Margin = new Thickness(12, 0, 0, 0) };
            Button bDiag = Btn("Diagramma", false), bSweep = Btn("Sweep", false), bApplica = Btn("Applica al modello", true), bAnnulla = Btn("Annulla", false);
            bDiag.IsEnabled = bSweep.IsEnabled = bApplica.IsEnabled = false;
            bAnnulla.IsEnabled = cercaAlimPrima != null;
            ToolTip.SetTip(bApplica, "Sposta la sorgente (scheda EX) sul punto scelto e scrive la bobina o il condensatore come scheda LD con la variabile LBOB o CBOB; con la rete L aggiunge un morsetto e la rete. Z0 diventa l'impedenza lato antenna del balun.");
            ToolTip.SetTip(bDiag, "Applica al modello e apre i Diagrammi.");
            ToolTip.SetTip(bSweep, "Applica al modello e fa lo sweep sulla banda della ricerca.");
            ToolTip.SetTip(bAnnulla, "Rimette il modello di prima.");
            WrapPanel cmd = new WrapPanel { Margin = new Thickness(0, 6, 0, 0) };
            cmd.Children.Add(bDiag); cmd.Children.Add(bSweep); cmd.Children.Add(bApplica); cmd.Children.Add(bAnnulla);
            Grid basso = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*"), Margin = new Thickness(0, 10, 0, 0) };
            Border cornice = new Border { Child = disegno, BorderBrush = Pal.B(Pal.Border), BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(4), VerticalAlignment = VerticalAlignment.Top };
            basso.Children.Add(cornice);
            StackPanel detCmd = new StackPanel { Children = { det, cmd } };
            Grid.SetColumn(detCmd, 1); basso.Children.Add(detCmd);
            DockPanel colDx = new DockPanel { Margin = new Thickness(12, 8, 12, 10) };
            DockPanel.SetDock(lRis, Dock.Top); colDx.Children.Add(lRis);
            DockPanel.SetDock(basso, Dock.Bottom); colDx.Children.Add(basso);
            colDx.Children.Add(svTab);
            TextBlock piede = Nota("Applica scrive le schede EX e LD; la bobina diventa la variabile SY LBOB (µH), il condensatore CBOB (pF), che l'Ottimizzatore può poi rifinire. Annulla rimette il modello di prima.");
            piede.Margin = new Thickness(12, 4, 12, 6);
            DockPanel tutto = new DockPanel();
            DockPanel.SetDock(piede, Dock.Bottom); tutto.Children.Add(piede);
            DockPanel.SetDock(colSx, Dock.Left); tutto.Children.Add(colSx);
            tutto.Children.Add(colDx);
            w.Content = tutto;

            // ---------------- stato
            List<CercaAlimRiga> righe = null;
            CercaAlimRiga scelta = null;
            double rf1 = ParseNum(tF1.Text, fm), rf2 = ParseNum(tF2.Text, fm), rzt = 50, rosMax = 1.7;
            List<Border> righeUi = new List<Border>();
            CancellationTokenSource cts = null, ctsG = null;

            Func<CercaAlimRiga, string> adTesto = r =>
            {
                double fc = 0.5 * (rf1 + rf2);
                if (r.Elemento == 1) return Fmt(r.LuH, 2) + " µH";
                if (r.Elemento == 2) return Fmt(r.CpF, 0) + " pF";
                if (r.Elemento == 3) return Lang.T("rete L") + ": " + CercaAlimRiga.Testo(r.XsRete, fc) + " + " + CercaAlimRiga.Testo(r.XpRete, fc);
                return "—";
            };
            // disegno: vista di lato sulla direzione orizzontale principale (o dall'alto se l'antenna e' piatta)
            Action disegna = () =>
            {
                disegno.Children.Clear();
                SegmentGeometry g = g0;
                if (g.N == 0) return;
                double zmin = double.MaxValue, zmax = double.MinValue, sxx = 0, syy = 0, sxy = 0, mx = 0, my = 0;
                int np = 0;
                for (int i = 0; i < g.N; i++)
                {
                    foreach (double[] p in new[] { new[] { g.X1[i], g.Y1[i], g.Z1[i] }, new[] { g.X2[i], g.Y2[i], g.Z2[i] } })
                    { mx += p[0]; my += p[1]; np++; zmin = Math.Min(zmin, p[2]); zmax = Math.Max(zmax, p[2]); }
                }
                mx /= np; my /= np;
                for (int i = 0; i < g.N; i++)
                    foreach (double[] p in new[] { new[] { g.X1[i], g.Y1[i] }, new[] { g.X2[i], g.Y2[i] } })
                    { double dx = p[0] - mx, dy = p[1] - my; sxx += dx * dx; syy += dy * dy; sxy += dx * dy; }
                double ang = 0.5 * Math.Atan2(2 * sxy, sxx - syy), ux = Math.Cos(ang), uy = Math.Sin(ang);
                double spanH = 0;
                for (int i = 0; i < g.N; i++) spanH = Math.Max(spanH, Math.Abs((g.X1[i] - mx) * ux + (g.Y1[i] - my) * uy) * 2);
                bool dallAlto = zmax - zmin < 0.05 * Math.Max(spanH, 1e-6);
                Func<double, double, double, Point> pr0 = (x, y, z) => dallAlto ? new Point((x - mx) * ux + (y - my) * uy, (x - mx) * -uy + (y - my) * ux) : new Point((x - mx) * ux + (y - my) * uy, z);
                double a0 = double.MaxValue, a1 = double.MinValue, b0 = double.MaxValue, b1 = double.MinValue;
                for (int i = 0; i < g.N; i++)
                    foreach (Point p in new[] { pr0(g.X1[i], g.Y1[i], g.Z1[i]), pr0(g.X2[i], g.Y2[i], g.Z2[i]) })
                    { a0 = Math.Min(a0, p.X); a1 = Math.Max(a1, p.X); b0 = Math.Min(b0, p.Y); b1 = Math.Max(b1, p.Y); }
                double sc = Math.Min(180 / Math.Max(a1 - a0, 1e-6), 140 / Math.Max(b1 - b0, 1e-6));
                Func<Point, Point> pr = p => new Point(100 + (p.X - 0.5 * (a0 + a1)) * sc, 85 - (p.Y - 0.5 * (b0 + b1)) * sc);
                for (int i = 0; i < g.N; i++)
                {
                    Point p1 = pr(pr0(g.X1[i], g.Y1[i], g.Z1[i])), p2 = pr(pr0(g.X2[i], g.Y2[i], g.Z2[i]));
                    disegno.Children.Add(new Line { StartPoint = p1, EndPoint = p2, Stroke = Pal.B(Pal.Muted), StrokeThickness = 1.5 });
                }
                if (righe == null) return;
                foreach (CercaAlimRiga r in righe)
                {
                    if (r == scelta || r.Errore != null) continue;
                    bool ok = r.Peggiore <= rosMax;
                    if (!ok) continue;
                    Point p = pr(pr0(r.X, r.Y, r.Z));
                    Ellipse el = new Ellipse { Width = 7, Height = 7, Fill = Pal.B(Pal.Green) };
                    Canvas.SetLeft(el, p.X - 3.5); Canvas.SetTop(el, p.Y - 3.5); disegno.Children.Add(el);
                }
                if (scelta != null)
                {
                    Point p = pr(pr0(scelta.X, scelta.Y, scelta.Z));
                    Ellipse el = new Ellipse { Width = 12, Height = 12, Fill = Pal.B(Pal.Accent), Stroke = Pal.B(Pal.Fore), StrokeThickness = 1 };
                    Canvas.SetLeft(el, p.X - 6); Canvas.SetTop(el, p.Y - 6); disegno.Children.Add(el);
                }
            };
            Func<CercaAlimRiga, NecModel> modelloDi = r => CercaAlimentazione.Applica(m0, r, rzt);
            Action dettagli = null;
            dettagli = async () =>
            {
                det.Children.Clear();
                if (scelta == null) return;
                CercaAlimRiga r = scelta;
                double fc = 0.5 * (rf1 + rf2);
                det.Children.Add(new TextBlock { Text = Lang.F("Riga scelta: filo {0}, segmento {1}", r.Tag, r.Seg), FontWeight = FontWeight.SemiBold, Foreground = Pal.B(Pal.Fore) });
                det.Children.Add(new TextBlock { Text = Lang.F("Z a {0} MHz {1} (antenna sola {2})", Fmt(fc, 3), ZTesto(r.ConElemento(r.ZaCentro, fc)), ZTesto(r.ZaCentro)), Foreground = Pal.B(Pal.Fore), TextWrapping = TextWrapping.Wrap });
                if (r.Elemento == 1)
                    det.Children.Add(new TextBlock { Text = cDivisa.IsChecked == true ? Lang.F("Bobina {0} µH, cioè 2 × {1} µH sui due rami", Fmt(r.LuH, 2), Fmt(r.LuH / 2, 2)) : Lang.F("Bobina {0} µH in serie", Fmt(r.LuH, 2)), Foreground = Pal.B(Pal.Fore) });
                else if (r.Elemento == 2)
                    det.Children.Add(new TextBlock { Text = cDivisa.IsChecked == true ? Lang.F("Condensatore {0} pF, cioè 2 × {1} pF sui due rami", Fmt(r.CpF, 0), Fmt(r.CpF * 2, 0)) : Lang.F("Condensatore {0} pF in serie", Fmt(r.CpF, 0)), Foreground = Pal.B(Pal.Fore) });
                else if (r.Elemento == 3)
                    det.Children.Add(new TextBlock { Text = Lang.F("Rete L: {0} in serie verso l'antenna, {1} in parallelo {2}", CercaAlimRiga.Testo(r.XsRete, fc), CercaAlimRiga.Testo(r.XpRete, fc),
                        Lang.T(r.LatoParallelo == 1 ? "sul balun" : "sull'antenna")), Foreground = Pal.B(Pal.Fore), TextWrapping = TextWrapping.Wrap });
                TextBlock lG = new TextBlock { Text = Lang.T("Guadagno: calcolo…"), Foreground = Pal.B(Pal.Muted) };
                det.Children.Add(lG);
                if (r.Errore != null) { lG.Text = r.Errore; return; }
                if (ctsG != null) ctsG.Cancel();
                ctsG = new CancellationTokenSource();
                CancellationToken tk = ctsG.Token;
                try
                {
                    NecModel mr = modelloDi(r);
                    RunResult rr = await Task.Run(() => Analysis.Run(mr, Analysis.GeometriaDiCalcolo(mr, fc), fc, 5.0, tk));
                    if (scelta != r) return;
                    lG.Text = Lang.F("Guadagno {0} dBi a {1}° di elevazione, azimut {2}°", Fmt(rr.GmaxDbi, 2), Fmt(rr.ElevationOfMax, 0), Fmt(rr.PhiMax, 0));
                    lG.Foreground = Pal.B(Pal.Fore);
                }
                catch (OperationCanceledException) { }
                catch (Exception ex) { if (scelta == r) lG.Text = ex.GetBaseException().Message; }
            };
            Action<CercaAlimRiga> scegli = r =>
            {
                scelta = r;
                for (int i = 0; i < righeUi.Count; i++)
                    righeUi[i].Background = Pal.B(righe != null && i < righe.Count && righe[i] == r ? Pal.AccentSoft : Colors.Transparent);
                bDiag.IsEnabled = bSweep.IsEnabled = bApplica.IsEnabled = r != null && r.Errore == null;
                disegna();
                dettagli();
            };
            Action mostra = () =>
            {
                tab.Children.Clear(); tab.RowDefinitions.Clear(); righeUi.Clear();
                string[] h = { "Punto", "Quota", "R Ω", "Adattamento", Fmt(rf1, 3), Fmt(0.5 * (rf1 + rf2), 3), Fmt(rf2, 3), "Pol." };
                tab.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
                for (int j = 0; j < h.Length; j++)
                {
                    TextBlock t = new TextBlock { Text = h[j], Foreground = Pal.B(Pal.Muted), FontWeight = FontWeight.SemiBold, Margin = new Thickness(4, 2), HorizontalAlignment = j == 0 || j == 3 ? HorizontalAlignment.Left : HorizontalAlignment.Right };
                    if (j >= 4 && j <= 6) Lang.NonTradurre(t);
                    Grid.SetColumn(t, j); tab.Children.Add(t);
                }
                if (righe == null) return;
                int max = Math.Min(righe.Count, 300);
                for (int i = 0; i < max; i++)
                {
                    CercaAlimRiga r = righe[i];
                    int row = i + 1;
                    tab.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
                    Border sfondo = new Border { Background = Brushes.Transparent, Cursor = new Avalonia.Input.Cursor(Avalonia.Input.StandardCursorType.Hand) };
                    Grid.SetRow(sfondo, row); Grid.SetColumnSpan(sfondo, 8); tab.Children.Add(sfondo);
                    righeUi.Add(sfondo);
                    string[] v = r.Errore != null ? new[] { "F" + r.Tag + " s" + r.Seg, Fmt(r.Z, 1) + " m", "—", r.Errore, "", "", "", r.Pol } :
                        new[] { "F" + r.Tag + " s" + r.Seg, Fmt(r.Z, 1) + " m", Fmt(r.ZaCentro.Real, 0), adTesto(r), Fmt(r.RosInizio, 2), Fmt(r.RosCentro, 2), Fmt(r.RosFine, 2), r.Pol };
                    for (int j = 0; j < v.Length; j++)
                    {
                        bool verde = j >= 4 && j <= 6 && r.Errore == null && new[] { r.RosInizio, r.RosCentro, r.RosFine }[j - 4] <= rosMax;
                        TextBlock t = new TextBlock { Text = v[j], Margin = new Thickness(4, 2), FontFamily = j >= 1 && j != 3 ? Pal.Mono : FontFamily.Default, IsHitTestVisible = false,
                            Foreground = Pal.B(verde ? Pal.Green : Pal.Fore), HorizontalAlignment = j == 0 || j == 3 ? HorizontalAlignment.Left : HorizontalAlignment.Right, TextTrimming = TextTrimming.CharacterEllipsis };
                        if (j != 3 || r.Elemento != 3) Lang.NonTradurre(t);
                        Grid.SetRow(t, row); Grid.SetColumn(t, j); tab.Children.Add(t);
                    }
                    CercaAlimRiga rr = r;
                    sfondo.PointerPressed += (s, e) => scegli(rr);
                }
            };
            mostra();
            disegna();

            bCerca.Click += async (s, e) =>
            {
                if (cts != null) { cts.Cancel(); return; }
                double f1 = ParseNum(tF1.Text, fm), f2 = ParseNum(tF2.Text, fm);
                if (!(f1 > 0) || !(f2 > 0)) { lRis.Text = Lang.T("Frequenze non valide."); return; }
                if (f2 < f1) { double t = f1; f1 = f2; f2 = t; }
                double z = zt(), rm = ParseNum(tRos.Text, 1.7), qm = ParseNum(tQuota.Text, zMax);
                if (!(z > 0)) { lRis.Text = Lang.T("Impedenza del cavo non valida."); return; }
                if (!(rm > 1)) rm = 1.7;
                List<int> tags = new List<int>();
                foreach (KeyValuePair<int, CheckBox> kv in cTag) if (kv.Value.IsChecked == true) tags.Add(kv.Key);
                if (tags.Count == 0) { lRis.Text = Lang.T("Scegli almeno un filo."); return; }
                int modo = rAuto.IsChecked == true ? 0 : rBob.IsChecked == true ? 1 : 2;
                cts = new CancellationTokenSource();
                CancellationToken tk = cts.Token;
                int nCand = 0;
                for (int i = 0; i < g0.N; i++) if (tags.Contains(g0.Tag[i]) && 0.5 * (g0.Z1[i] + g0.Z2[i]) <= qm + 1e-9) nCand++;
                pb.Maximum = Math.Max(1, nCand); pb.Value = 0; pb.IsVisible = true;
                bCerca.Content = Lang.T("Ferma");
                lRis.Text = Lang.F("Calcolo di {0} punti…", nCand);
                Progress<int> prog = new Progress<int>(d => { pb.Value = d; });
                System.Diagnostics.Stopwatch sw = System.Diagnostics.Stopwatch.StartNew();
                try
                {
                    List<CercaAlimRiga> res;
                    using (Prestazioni.Misura("Cerca alimentazione e adattamento", nCand + " punti"))
                    using (Structure3DView.PausaAnimazione())
                        res = await Task.Run(() => CercaAlimentazione.Cerca(m0, f1, f2, z, modo, tags, qm, rm, prog, tk));
                    righe = res; rf1 = f1; rf2 = f2; rzt = z; rosMax = rm;
                    int buoni = res.FindAll(x => x.Errore == null && x.Peggiore <= rm).Count;
                    lRis.Text = Lang.F("Risultati: {0} punti su {1} restano entro ROS {2} su tutta la banda — ordinati per ROS al centro ({3} s)", buoni, res.Count, Fmt(rm, 2), Fmt(sw.Elapsed.TotalSeconds, 1));
                    Registro.Scrivi("AZIONE", string.Format(CultureInfo.InvariantCulture, "cerca alimentazione: {0}-{1} MHz, {2} ohm, ROS max {3}, modo {4}: {5} punti, {6} entro il limite", f1, f2, z, rm, modo, res.Count, buoni));
                    mostra();
                    scegli(res.Count > 0 && res[0].Errore == null ? res[0] : null);
                }
                catch (OperationCanceledException) { lRis.Text = Lang.T("Ricerca fermata."); }
                catch (Exception ex) { lRis.Text = ex.GetBaseException().Message; }
                finally { cts = null; pb.IsVisible = false; bCerca.Content = Lang.F("Cerca ({0} segmenti)", g0.N); }
            };
            Func<bool> applica = () =>
            {
                if (scelta == null || scelta.Errore != null || model == null) return false;
                if (model != m0 && model != null && cercaAlimPrima == null) { Status("Cerca alimentazione: il modello e' cambiato, ripeti la ricerca.", true); return false; }
                NecModel nuovo = modelloDi(scelta);
                if (cercaAlimPrima == null) cercaAlimPrima = m0;
                ottInAdatta = true;
                SetModel(nuovo, null);
                ottInAdatta = false;
                bAnnulla.IsEnabled = true;
                Registro.Scrivi("AZIONE", string.Format(CultureInfo.InvariantCulture, "cerca alimentazione applicata: filo {0} segmento {1}, elemento {2}, ROS {3:0.00}/{4:0.00}/{5:0.00}",
                    scelta.Tag, scelta.Seg, scelta.Elemento, scelta.RosInizio, scelta.RosCentro, scelta.RosFine));
                Status(Lang.F("Alimentazione spostata sul filo {0}, segmento {1}: ROS {2} al centro. Il file su disco non è cambiato: salvalo se vuoi tenerlo.", scelta.Tag, scelta.Seg, Fmt(scelta.RosCentro, 2)));
                return true;
            };
            bApplica.Click += (s, e) => { if (applica()) Calculate(true); };
            bDiag.Click += (s, e) => { if (applica()) { Calculate(true); SelectTab(1); } };
            bSweep.Click += (s, e) =>
            {
                if (!applica()) return;
                if (txtFreq != null) txtFreq.Text = Fmt(0.5 * (rf1 + rf2), 4);
                if (txtSpan != null) txtSpan.Text = Fmt((rf2 - rf1) * 1000.0, 1);
                Calculate(true);
                DoSweep();
            };
            bAnnulla.Click += (s, e) =>
            {
                if (cercaAlimPrima == null) return;
                ottInAdatta = true;
                SetModel(cercaAlimPrima, null);
                ottInAdatta = false;
                cercaAlimPrima = null;
                bAnnulla.IsEnabled = false;
                Registro.Scrivi("AZIONE", "cerca alimentazione annullata");
                Status("Cerca alimentazione annullata: il modello e' quello di prima.");
                Calculate(true);
            };
            w.KeyDown += (s, e) => { if (e.Key == Avalonia.Input.Key.Escape) w.Close(); };   // (miglioria di Claude) Esc chiude la finestra
            w.Closed += (s, e) => { if (cts != null) cts.Cancel(); if (ctsG != null) ctsG.Cancel(); };
            w.Show(this);
        }
    }
}
