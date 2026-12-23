// YA-NEC 1.11.6 - «Cerca alimentazione e adattamento» (bozzetto approvato da IC8TEM il 23/12/2026 15:09: "si, potresti farlo pure per le
// altre antenne semplici (dipoli e verticali)"). Nasce dalla delta loop di IC8TEM a 7,1 MHz a 20 cm dal solaio in calcestruzzo: con le
// coordinate fisse si cerca il segmento dove alimentare perche' la resistenza vada bene per il balun scelto (es. 4:1 su cavo da 50 ohm =
// 200 ohm lato antenna) e si annulla la reattanza con una bobina (antenna corta, X < 0) o un condensatore (antenna lunga, X > 0) in serie.
// Per ogni segmento ammesso: tre soluzioni NEC (inizio, centro e fine banda) con la sola sorgente spostata, gli stessi carichi e lo stesso
// terreno; l'elemento in serie si somma all'impedenza (equivale a un LD 0 sul segmento della sorgente). Nessun cambiamento al motore.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Numerics;
using System.Threading;
using System.Threading.Tasks;

namespace YaNec.Engine
{
    public class CercaAlimRiga
    {
        public int Tag, Seg;              // segmento della sorgente (Seg = 1 primo segmento del tag)
        public int Indice;                // indice nella geometria (0 = primo)
        public double X, Y, Z;            // centro del segmento (m)
        public string Pol = "";           // "V" verticale, "H" orizzontale (direzione del segmento)
        public Complex ZaInizio, ZaCentro, ZaFine;   // antenna sola
        public int Elemento;              // 0 nessuno, 1 bobina, 2 condensatore, 3 rete L
        public double LuH, CpF;
        // (miglioria di Claude, 23/12/2026: spigolo in basso della delta di IC8TEM, R 82 ohm col 4:1) rete L quando l'elemento in serie non basta:
        // reattanze alla frequenza centrale (positive = bobina, negative = condensatore); LatoParallelo 1 = sul balun, 2 = sull'antenna
        public double XsRete, XpRete; public int LatoParallelo; public double FcRete;
        /// <summary>Testo di un elemento di reattanza x (ohm) alla frequenza f (MHz): bobina in µH o condensatore in pF.</summary>
        public static string Testo(double x, double fmhz)
        {
            double w = 2 * Math.PI * fmhz * 1e6;
            return x >= 0 ? (x / w * 1e6).ToString("0.00", CultureInfo.CurrentCulture) + " µH" : (-1 / (w * x) * 1e12).ToString("0", CultureInfo.CurrentCulture) + " pF";
        }
        public double RosInizio, RosCentro, RosFine;
        public string Errore;
        public double Peggiore { get { return Math.Max(RosCentro, Math.Max(RosInizio, RosFine)); } }

        /// <summary>Impedenza con l'elemento in serie alla frequenza f (MHz).</summary>
        public Complex ConElemento(Complex za, double fmhz)
        {
            double w = 2 * Math.PI * fmhz * 1e6;
            if (Elemento == 1) return za + new Complex(0, w * LuH * 1e-6);
            if (Elemento == 2) return za + new Complex(0, -1.0 / (w * CpF * 1e-12));
            if (Elemento == 3) return CercaAlimentazione.ConRete(za, XsRete, XpRete, LatoParallelo, FcRete, fmhz);
            return za;
        }
    }

    public static class CercaAlimentazione
    {
        public const string VarBobina = "LBOB", VarCondensatore = "CBOB";
        /// <summary>Commento che segna il filo del morsetto aggiunto con la rete L (per toglierlo a una nuova ricerca).</summary>
        public const string SegnoMorsetto = "Morsetto della sorgente (Cerca alimentazione): filo ";

        /// <summary>Reattanza x (ohm, a fc) di una bobina (x > 0) o di un condensatore (x < 0) alla frequenza f.</summary>
        public static double Scala(double x, double fc, double f) { return x >= 0 ? x * f / fc : x * fc / f; }

        /// <summary>Impedenza vista dal balun con la rete L (serie xs, parallelo xp, a fc) davanti all'antenna za, alla frequenza f.</summary>
        public static Complex ConRete(Complex za, double xs, double xp, int lato, double fc, double f)
        {
            Complex js = new Complex(0, Scala(xs, fc, f)), jp = new Complex(0, Scala(xp, fc, f));
            if (lato == 1) { Complex zs = za + js; return zs * jp / (zs + jp); }
            Complex zq = za * jp / (za + jp);
            return zq + js;
        }

        /// <summary>Le soluzioni della rete L che portano za a zt (reale) alla frequenza centrale: serie, parallelo, lato del parallelo.</summary>
        public static List<double[]> SoluzioniRete(Complex za, double zt)
        {
            List<double[]> l = new List<double[]>();
            double r = za.Real, x = za.Imaginary;
            if (r > 0 && r < zt)
            {
                double q = Math.Sqrt(zt / r - 1);
                foreach (int sg in new[] { 1, -1 })
                {
                    double xs = sg * q * r - x, xp = -sg * zt / q;
                    l.Add(new[] { xs, xp, 1 });
                }
            }
            Complex y = 1 / za;
            double g = y.Real, b = y.Imaginary;
            if (g > 0 && g <= 1 / zt)
            {
                double bq = Math.Sqrt(Math.Max(0, g / zt - g * g));
                foreach (int sg in new[] { 1, -1 })
                {
                    double bn = sg * bq, bp = bn - b;
                    if (Math.Abs(bp) < 1e-12) continue;
                    double xp = -1 / bp;
                    Complex zq = 1 / new Complex(g, bn);
                    l.Add(new[] { -zq.Imaginary, xp, 2 });
                }
            }
            return l;
        }

        /// <summary>Perche' la ricerca non si puo' fare su questo modello (null = si puo').</summary>
        public static string NonPossibile(NecModel m)
        {
            if (m == null) return "Nessun modello aperto.";
            if (m.Sources.Count != 1) return "La ricerca vale per i modelli con una sola sorgente (questo ne ha " + m.Sources.Count + ").";
            if (m.Networks.Count > 0 || m.Trasformatori.Count > 0 || m.RetiL.Count > 0 || m.Stubs.Count > 0)
                return "Il modello ha linee, reti o trasformatori collegati: spostando la sorgente non resterebbero dove servono. Toglili e ripeti la ricerca.";
            return null;
        }

        /// <summary>Carichi del modello senza la bobina o il condensatore messi da una ricerca precedente.</summary>
        static bool DaRicerca(LoadSpec l)
        {
            if (l.Src == null) return false;
            foreach (string s in l.Src)
                if (s != null && (s.IndexOf(VarBobina, StringComparison.OrdinalIgnoreCase) >= 0 || s.IndexOf(VarCondensatore, StringComparison.OrdinalIgnoreCase) >= 0)) return true;
            return false;
        }

        public static NecModel SenzaAdattamento(NecModel m)
        {
            NecModel c = m.Clone();
            // morsetto e rete L di una ricerca precedente: la sorgente torna sul segmento dell'antenna
            int im = c.Comments.FindIndex(t => t.StartsWith(SegnoMorsetto, StringComparison.Ordinal));
            if (im >= 0)
            {
                int tg;
                if (int.TryParse(c.Comments[im].Substring(SegnoMorsetto.Length).Trim().Split(' ')[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out tg))
                {
                    ReteL q = c.RetiL.Find(x => x.Tag1 == tg);
                    if (q != null && c.Sources.Count == 1 && c.Sources[0].Tag == tg) { c.Sources[0].Tag = q.Tag2; c.Sources[0].Seg = q.Seg2; }
                    c.RetiL.RemoveAll(x => x.Tag1 == tg);
                    c.Geometry.RemoveAll(g => g.Id == "GW" && g.I1 == tg);
                }
                c.Comments.RemoveAt(im);
            }
            c.Loads.RemoveAll(DaRicerca);
            c.Variables.RemoveAll(v => string.Equals(v.Name, VarBobina, StringComparison.OrdinalIgnoreCase) || string.Equals(v.Name, VarCondensatore, StringComparison.OrdinalIgnoreCase));
            c.Reevaluate();
            return c;
        }

        /// <summary>Segmenti per tag: tag -> (primo indice, numero di segmenti).</summary>
        public static SortedDictionary<int, int> SegmentiPerTag(SegmentGeometry g)
        {
            SortedDictionary<int, int> d = new SortedDictionary<int, int>();
            for (int i = 0; i < g.N; i++) { int n; d.TryGetValue(g.Tag[i], out n); d[g.Tag[i]] = n + 1; }
            return d;
        }

        /// <param name="modo">0 automatico (bobina o condensatore, rete L se non basta), 1 solo bobina, 2 nessun elemento</param>
        public static List<CercaAlimRiga> Cerca(NecModel modello, double f1, double f2, double zt, int modo, ICollection<int> tags, double quotaMax, double rosMax,
                                               IProgress<int> prog, CancellationToken ct)
        {
            string no = NonPossibile(SenzaAdattamento(modello));
            if (no != null) throw new NecException(no);
            if (!(f2 > f1)) { double t = f1; f1 = Math.Min(t, f2); f2 = Math.Max(t, f2); if (f2 <= f1) f2 = f1 * 1.0001; }
            double fc = 0.5 * (f1 + f2);
            NecModel m = SenzaAdattamento(modello);
            double[] fr = { f1, fc, f2 };
            SegmentGeometry[] geo = new SegmentGeometry[3];
            for (int k = 0; k < 3; k++) geo[k] = Analysis.GeometriaDiCalcolo(m, fr[k]);
            SegmentGeometry g = geo[1];
            // candidati: segmenti dei tag scelti sotto la quota massima
            List<CercaAlimRiga> cand = new List<CercaAlimRiga>();
            Dictionary<int, int> cont = new Dictionary<int, int>();
            for (int i = 0; i < g.N; i++)
            {
                int tg = g.Tag[i], s;
                cont.TryGetValue(tg, out s); s++; cont[tg] = s;
                if (tags != null && !tags.Contains(tg)) continue;
                double zc = 0.5 * (g.Z1[i] + g.Z2[i]);
                if (zc > quotaMax + 1e-9) continue;
                double dx = g.X2[i] - g.X1[i], dy = g.Y2[i] - g.Y1[i], dz = g.Z2[i] - g.Z1[i];
                double len = Math.Sqrt(dx * dx + dy * dy + dz * dz);
                cand.Add(new CercaAlimRiga
                {
                    Tag = tg, Seg = s, Indice = i,
                    X = 0.5 * (g.X1[i] + g.X2[i]), Y = 0.5 * (g.Y1[i] + g.Y2[i]), Z = zc,
                    Pol = len > 0 && Math.Abs(dz) / len >= 0.5 ? "V" : "H"
                });
            }
            if (cand.Count == 0) throw new NecException("Nessun segmento da provare: controlla i fili scelti e la quota massima.");
            IList<LoadSpec> carichi = m.EffectiveLoads();
            Complex v0 = m.Sources[0].V;
            int fatti = 0;
            ParallelOptions po = new ParallelOptions { CancellationToken = ct, MaxDegreeOfParallelism = Analysis.ParallelismoPerMemoria(g.N) };
            Parallel.ForEach(cand, po, r =>
            {
                try
                {
                    Complex[] z = new Complex[3];
                    for (int k = 0; k < 3; k++)
                    {
                        ct.ThrowIfCancellationRequested();
                        Nec2Engine e = new Nec2Engine(geo[k]) { GiunzioniNec4 = m.GiunzioniNec4 };
                        e.Solve(fr[k], new List<SourceSpec> { new SourceSpec { Tag = r.Tag, Seg = r.Seg, V = v0 } }, carichi,
                            TerreniEdifici.Alla(m.Ground, fr[k]), m.ExtendedKernel, m.Rkh, null);
                        z[k] = e.Sources[0].Z;
                    }
                    r.ZaInizio = z[0]; r.ZaCentro = z[1]; r.ZaFine = z[2];
                    double w = 2 * Math.PI * fc * 1e6, x = z[1].Imaginary;
                    if (modo != 2 && x < -0.5) { r.Elemento = 1; r.LuH = -x / w * 1e6; }
                    else if (modo == 0 && x > 0.5) { r.Elemento = 2; r.CpF = 1.0 / (w * x) * 1e12; }
                    r.RosInizio = Analysis.Swr(r.ConElemento(z[0], f1), zt);
                    r.RosCentro = Analysis.Swr(r.ConElemento(z[1], fc), zt);
                    r.RosFine = Analysis.Swr(r.ConElemento(z[2], f2), zt);
                    if (modo == 0 && r.Peggiore > rosMax)
                    {
                        // (miglioria di Claude) la rete L migliore sulla banda, se fa meglio dell'elemento in serie
                        foreach (double[] so in SoluzioniRete(z[1], zt))
                        {
                            double a = Analysis.Swr(ConRete(z[0], so[0], so[1], (int)so[2], fc, f1), zt);
                            double c = Analysis.Swr(ConRete(z[1], so[0], so[1], (int)so[2], fc, fc), zt);
                            double b = Analysis.Swr(ConRete(z[2], so[0], so[1], (int)so[2], fc, f2), zt);
                            if (Math.Max(c, Math.Max(a, b)) < r.Peggiore - 1e-6)
                            {
                                r.Elemento = 3; r.XsRete = so[0]; r.XpRete = so[1]; r.LatoParallelo = (int)so[2]; r.FcRete = fc;
                                r.RosInizio = a; r.RosCentro = c; r.RosFine = b;
                            }
                        }
                    }
                }
                catch (OperationCanceledException) { throw; }
                catch (Exception ex) { r.Errore = ex.Message; r.RosInizio = r.RosCentro = r.RosFine = double.PositiveInfinity; }
                int d = Interlocked.Increment(ref fatti);
                if (prog != null) prog.Report(d);
            });
            // (miglioria di Claude, vista nella prova a schermo del 23/12/2026) prima i punti entro il limite con il solo elemento in serie, poi quelli
            // che chiedono la rete L, poi gli altri; in ogni gruppo per ROS al centro. Prima la rete L (ROS 1,00 al centro) passava davanti a
            // punti piu' semplici e migliori ai bordi della banda
            Func<CercaAlimRiga, int> gruppo = x => x.Errore != null ? 3 : x.Peggiore > rosMax ? 2 : x.Elemento == 3 ? 1 : 0;
            cand.Sort((a, b) => { int c = gruppo(a).CompareTo(gruppo(b)); if (c != 0) return c; c = a.RosCentro.CompareTo(b.RosCentro); return c != 0 ? c : a.Peggiore.CompareTo(b.Peggiore); });
            return cand;
        }

        /// <summary>Modello con la sorgente sul segmento della riga, l'elemento in serie come variabile SY (LBOB in µH o CBOB in pF)
        /// e Z0 uguale all'impedenza lato antenna del balun (cosi' il ROS mostrato e' quello sul cavo).</summary>
        public static NecModel Applica(NecModel modello, CercaAlimRiga r, double zt)
        {
            NecModel n = SenzaAdattamento(modello);
            Complex v0 = n.Sources.Count > 0 ? n.Sources[0].V : Complex.One;
            n.Sources = new List<SourceSpec> { new SourceSpec { Tag = r.Tag, Seg = r.Seg, V = v0 } };
            CultureInfo ic = CultureInfo.InvariantCulture;
            if (r.Elemento == 1)
            {
                n.Variables.Add(new SyVar { Name = VarBobina, Expr = Math.Round(r.LuH, 3).ToString("0.###", ic), Descr = "bobina in serie all'alimentazione (µH)" });
                n.Loads.Add(new LoadSpec { Type = 0, Tag = r.Tag, From = r.Seg, To = r.Seg, F1 = 0, F2 = Math.Round(r.LuH, 3) * 1e-6, F3 = 0, Src = new[] { "0", VarBobina + "/1000000", "0" } });
            }
            else if (r.Elemento == 2)
            {
                n.Variables.Add(new SyVar { Name = VarCondensatore, Expr = Math.Round(r.CpF, 1).ToString("0.#", ic), Descr = "condensatore in serie all'alimentazione (pF)" });
                n.Loads.Add(new LoadSpec { Type = 0, Tag = r.Tag, From = r.Seg, To = r.Seg, F1 = 0, F2 = 0, F3 = Math.Round(r.CpF, 1) * 1e-12, Src = new[] { "0", "0", VarCondensatore + "/1000000000000" } });
            }
            else if (r.Elemento == 3)
            {
                // (miglioria di Claude) rete L tra un morsetto lontano dall'antenna (filo di 10 cm, 1 segmento) e il segmento scelto,
                // come le reti L di EZNEC: la sorgente va sul morsetto
                int tg = 1;
                double xmax = double.NegativeInfinity, zmin = double.PositiveInfinity, xmin = double.PositiveInfinity;
                foreach (GeomCard g in n.Geometry)
                {
                    tg = Math.Max(tg, g.I1 + 1);
                    if (g.Id != "GW") continue;
                    xmax = Math.Max(xmax, Math.Max(g.F1, g.F4)); xmin = Math.Min(xmin, Math.Min(g.F1, g.F4)); zmin = Math.Min(zmin, Math.Min(g.F3, g.F6));
                }
                if (double.IsInfinity(xmax)) { xmax = 0; xmin = 0; zmin = 0; }
                // morsetto corto rispetto a lambda (al massimo lambda/200) e a 0,1 lambda dall'antenna: accoppiamento trascurabile, vista 3D raccolta
                double lam = 299.792458 / Math.Max(1e-6, r.FcRete);
                double lm = Math.Min(0.1, lam / 200), rm = Math.Min(0.001, lm / 20);
                double xm = xmax + Math.Max(0.5, 0.1 * lam), zm = Math.Max(1.0, zmin + 1.0);
                n.Geometry.Add(new GeomCard { Id = "GW", I1 = tg, I2 = 1, F1 = xm, F2 = 0, F3 = zm, F4 = xm, F5 = 0, F6 = zm + lm, F7 = rm });
                double w = 2 * Math.PI * r.FcRete * 1e6;
                ReteL q = new ReteL { Tag1 = tg, Seg1 = 1, Tag2 = r.Tag, Seg2 = r.Seg, LatoParallelo = r.LatoParallelo };
                if (r.XsRete > 0) q.Ls = r.XsRete / w; else if (r.XsRete < 0) q.Cs = -1 / (w * r.XsRete);
                if (r.XpRete > 0) q.Lp = r.XpRete / w; else q.Cp = -1 / (w * r.XpRete);
                n.RetiL.Add(q);
                n.Sources[0].Tag = tg; n.Sources[0].Seg = 1;
                n.Comments.Add(SegnoMorsetto + tg.ToString(CultureInfo.InvariantCulture) + " (rete L)");
            }
            n.Z0 = zt;
            n.Reevaluate();
            return n;
        }
    }
}
