// YA-NEC 1.15.0 - prova di convergenza (idea di Beppe IZ1BLH del 02/01/2027: «una cosa che nessun sw ha ma che i professionisti fanno sono
// i test di convergenza al variare ad esempio del numero di segmenti. Molte volte capita di avere modelli che danno risultati che variano al
// variare del numero di segmenti»; e «fondamentale il controllo della segmentazione del diametro / lambda»). Bozzetto approvato da IC8TEM
// il 02/01/2027 13:15.
// Il modello si rifa' con 20, 40, 80 e 160 segmenti per lambda (e 320 se 160 non basta), stesso terreno e stessa frequenza; per ogni passo
// impedenza, guadagno massimo, F/B e il rapporto tra lunghezza del segmento e diametro del filo (limite 2,5 del thin-wire NEC-2).
// Convergente se, tra gli ultimi due passi, Z cambia meno del 2 % e il guadagno meno di 0,2 dB (soglie della linguetta Impostazioni).
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Numerics;
using System.Threading;

namespace YaNec.Engine
{
    public static class Convergenza
    {
        public const double SogliaZ = 2.0, SogliaG = 0.2, MaxSegmenti = 4000;

        public class Passo
        {
            public string Nome;
            public int SegLambda;            // 0 = il modello com'e'
            public int Segmenti;
            public double SegDiam = double.NaN;   // minimo (lunghezza del segmento / diametro) tra i fili
            public Complex Z;
            public double G = double.NaN, Fb = double.NaN, DZ = double.NaN, DG = double.NaN;
            public string Errore;
        }

        public class Esito
        {
            public List<Passo> Passi = new List<Passo>();
            public bool Convergente;
            public int Consigliati;          // segmenti per lambda consigliati (il primo passo da cui converge, o l'ultimo provato)
            public string Verdetto = "";
            public int FiliCorti;            // fili con segmento sotto 2,5 diametri al passo consigliato
            public int FiliLunghi;           // fili con segmento sopra lambda/10 nel modello aperto
            public int PenSL, UltSL;         // ultimi due passi confrontati (per il verdetto tradotto)
            public double UltDZ = double.NaN, UltDG = double.NaN;
        }

        /// <summary>Copia del modello con tutti i fili GW a circa n segmenti per lambda (numero dispari, almeno 3); sorgenti e carichi
        /// restano nello stesso punto del filo (stessa regola del test AGT).</summary>
        public static NecModel Risegmenta(NecModel m0, double f, int perLambda)
        {
            NecModel m = m0.Clone();
            double lam = 299.792458 / Math.Max(1e-9, f);
            double segL = lam / perLambda;
            Dictionary<int, int[]> nn = new Dictionary<int, int[]>();
            foreach (GeomCard g in m.Geometry)
            {
                if (g.Id != "GW" || g.I2 <= 0) continue;
                double L = Math.Sqrt((g.F4 - g.F1) * (g.F4 - g.F1) + (g.F5 - g.F2) * (g.F5 - g.F2) + (g.F6 - g.F3) * (g.F6 - g.F3));
                int n0 = g.I2;
                int n = Math.Max(3, (int)Math.Ceiling(L / segL)) | 1;
                if (n0 == 1 && L < segL) n = 1;                       // filo corto di un solo segmento (sorgente, ponticello): resta com'e'
                g.I2 = n;
                if (g.Src != null && g.Src.Length > 1) g.Src[1] = n.ToString(CultureInfo.InvariantCulture);
                if (!nn.ContainsKey(g.I1)) nn[g.I1] = new[] { n0, n };
            }
            Func<int, int, int> nuovo = (tag, s0) =>
            {
                int[] q; if (s0 <= 0 || !nn.TryGetValue(tag, out q)) return s0;
                return Math.Max(1, Math.Min(q[1], (int)Math.Round((s0 - 0.5) / q[0] * q[1] + 0.5)));
            };
            foreach (SourceSpec s in m.Sources) s.Seg = nuovo(s.Tag, s.Seg);
            foreach (LoadSpec ld in m.Loads) { ld.From = nuovo(ld.Tag, ld.From); ld.To = nuovo(ld.Tag, ld.To); }
            return m;
        }

        static double MinSegDiam(SegmentGeometry g, out int corti)
        {
            double min = double.MaxValue; corti = 0;
            for (int i = 0; i < g.N; i++)
            {
                double dx = g.X2[i] - g.X1[i], dy = g.Y2[i] - g.Y1[i], dz = g.Z2[i] - g.Z1[i];
                double l = Math.Sqrt(dx * dx + dy * dy + dz * dz), d = 2 * g.Bi[i];
                if (d <= 0) continue;
                double r = l / d;
                if (r < 2.5) corti++;
                min = Math.Min(min, r);
            }
            return min == double.MaxValue ? double.NaN : min;
        }

        public static Esito Esegui(NecModel m0, double f, CancellationToken ct)
        {
            Esito e = new Esito();
            Func<string, int, NecModel, Passo> calcola = (nome, spl, m) =>
            {
                Passo p = new Passo { Nome = nome, SegLambda = spl };
                try
                {
                    SegmentGeometry g = m.BuildGeometry();
                    p.Segmenti = g.N;
                    int c; p.SegDiam = MinSegDiam(g, out c);
                    if (g.N > MaxSegmenti) { p.Errore = "oltre " + MaxSegmenti + " segmenti: non calcolato"; return p; }
                    RunResult r = Analysis.Run(m, g, f, 10.0, ct);
                    p.Z = r.Zin; p.G = r.GmaxDbi; p.Fb = r.FrontBack;
                }
                catch (OperationCanceledException) { throw; }
                catch (Exception ex) { p.Errore = ex.Message; }
                return p;
            };
            e.Passi.Add(calcola("modello aperto", 0, m0));
            int[] passi = { 20, 40, 80, 160 };
            Passo prec = null;
            foreach (int spl in passi)
            {
                ct.ThrowIfCancellationRequested();
                Passo p = calcola(spl.ToString(CultureInfo.InvariantCulture), spl, Risegmenta(m0, f, spl));
                Differenze(prec, p);
                e.Passi.Add(p);
                if (p.Errore == null) prec = p;
            }
            if (!Giudica(e) && prec != null && prec.SegLambda == 160)
            {
                Passo p = calcola("320", 320, Risegmenta(m0, f, 320));
                Differenze(prec, p);
                e.Passi.Add(p);
                Giudica(e);
            }
            // fili lunghi (segmento oltre lambda/10) nel modello aperto, fili corti al passo consigliato
            try
            {
                SegmentGeometry g0 = m0.BuildGeometry();
                double lam = 299.792458 / f;
                for (int i = 0; i < g0.N; i++)
                {
                    double dx = g0.X2[i] - g0.X1[i], dy = g0.Y2[i] - g0.Y1[i], dz = g0.Z2[i] - g0.Z1[i];
                    if (Math.Sqrt(dx * dx + dy * dy + dz * dz) > lam / 10) e.FiliLunghi++;
                }
                if (e.Consigliati > 0) { int c; MinSegDiam(Risegmenta(m0, f, e.Consigliati).BuildGeometry(), out c); e.FiliCorti = c; }
            }
            catch { }
            return e;
        }

        static void Differenze(Passo a, Passo b)
        {
            if (a == null || b == null || a.Errore != null || b.Errore != null) return;
            double za = Complex.Abs(a.Z);
            b.DZ = za > 0 ? Complex.Abs(b.Z - a.Z) / za * 100 : double.NaN;
            b.DG = Math.Abs(b.G - a.G);
        }

        /// <summary>Convergente se tra due passi successivi Z cambia meno del 2 % e il guadagno meno di 0,2 dB; consiglia il primo passo da cui
        /// tutti i successivi restano entro le soglie.</summary>
        static bool Giudica(Esito e)
        {
            List<Passo> ok = e.Passi.FindAll(p => p.SegLambda > 0 && p.Errore == null);
            e.Convergente = false; e.Consigliati = ok.Count > 0 ? ok[ok.Count - 1].SegLambda : 0;
            if (ok.Count < 2) { e.Verdetto = "Prova non completa: servono almeno due passi calcolati."; return false; }
            Passo ult = ok[ok.Count - 1];
            e.PenSL = ok[ok.Count - 2].SegLambda; e.UltSL = ult.SegLambda; e.UltDZ = ult.DZ; e.UltDG = ult.DG;
            bool zOk = !double.IsNaN(ult.DZ) && ult.DZ <= SogliaZ, gOk = !double.IsNaN(ult.DG) && ult.DG <= SogliaG;
            if (zOk && gOk)
            {
                e.Convergente = true;
                int primo = ok.Count - 1;
                while (primo - 1 >= 1 && ok[primo - 1].DZ <= SogliaZ && ok[primo - 1].DG <= SogliaG) primo--;
                e.Consigliati = ok[primo - 1].SegLambda;
                e.Verdetto = string.Format(CultureInfo.CurrentCulture, "Convergente: da {0} segmenti per λ in su Z cambia meno del {1:0} % e il guadagno meno di {2:0.0} dB (ultimo passo: {3:0.0} %, {4:0.00} dB).",
                    e.Consigliati, SogliaZ, SogliaG, ult.DZ, ult.DG);
                return true;
            }
            Passo pen = ok[ok.Count - 2];
            e.Verdetto = string.Format(CultureInfo.CurrentCulture, "Non ancora convergente: da {0} a {1} segmenti per λ {2}{3}.",
                pen.SegLambda, ult.SegLambda,
                zOk ? "" : string.Format(CultureInfo.CurrentCulture, "l'impedenza cambia del {0:0.0} % (soglia {1:0} %)", ult.DZ, SogliaZ),
                gOk ? string.Format(CultureInfo.CurrentCulture, "; il guadagno e' stabile ({0:0.00} dB)", ult.DG) : string.Format(CultureInfo.CurrentCulture, "{0}il guadagno cambia di {1:0.00} dB (soglia {2:0.0} dB)", zOk ? "" : " e ", ult.DG, SogliaG));
            return false;
        }
    }
}
