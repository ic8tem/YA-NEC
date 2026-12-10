// YA-NEC 1.11.0 - Scheda PDF dell'antenna: dati per la linguetta "Scheda PDF" (bozzetto approvato da IC8TEM il 05/12/2026 15:05,
// «via: il bozzetto va bene», con il modello 11 el. 144 MHz doppia polarizzazione). Dal modello: asse del boom, elementi (anche a piu'
// fili), serie di elementi per orientamento (H, V, +45, -45: la seconda polarizzazione), elemento alimentato, fori sul boom in ordine
// dalla coda con la distanza dal foro prima e lo spazio libero tra i bordi (avviso sotto la soglia, 10 mm di base: richiesta IC8TEM
// 05/12/2026 15:04), correzione del boom con le stesse formule del calcolatore (DL6WU/G3SEK, SM5BSZ, DG7YBN), unita' di misura.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Numerics;

namespace YaNec.Engine
{
    public class ElementoScheda
    {
        public int Serie;
        public string Nome = "";
        public double Pos, Lung, Diam;            // m: posizione lungo il boom (coordinata del modello), lunghezza totale, diametro al centro
        public bool DiamVaria;                    // tubi a gradini
        public bool Alimentato;
        public List<int> Tag = new List<int>();
        public double Corr;                       // m: correzione del boom (0 se non scelta)
        public double[] A = new double[3], B = new double[3];   // estremi (per la vista 3D)
    }

    public class SerieScheda
    {
        public string Nome = "";
        public double Angolo;                     // gradi, 0..180, dall'asse orizzontale perpendicolare al boom
        public bool Alimentata;
        public List<ElementoScheda> El = new List<ElementoScheda>();
    }

    public class ForoScheda
    {
        public ElementoScheda E;
        public double Prog, Delta = double.NaN, Libero = double.NaN;   // m
        public bool Avviso;
    }

    public class SchedaAntenna
    {
        static readonly CultureInfo CI = CultureInfo.InvariantCulture;
        public static readonly string[] Unita = { "mm", "cm", "m", "pollici", "λ" };
        public static readonly string[] Montaggi = { "passante conduttivo", "passante isolato", "sopra il boom, isolato", "sopra il boom, staffa" };

        public int AsseBoom;                      // 0 x, 1 y, 2 z
        public int AsseU = 1, AsseV = 2;          // assi perpendicolari al boom (U orizzontale se possibile)
        public double[] CentroBoom = new double[3];
        public List<SerieScheda> Serie = new List<SerieScheda>();
        public List<ForoScheda> Fori = new List<ForoScheda>();
        public List<string> Avvisi = new List<string>();
        public double Coda, Testa;                // m: prima e ultima posizione
        public int AltriFili;                     // fili che non sono elementi (boom, alimentazione, radiali...)
        public List<MmanaExport.Wire> Fili = new List<MmanaExport.Wire>();

        public double Lunghezza { get { return Testa - Coda; } }
        public IEnumerable<ElementoScheda> Elementi { get { return Serie.SelectMany(s => s.El); } }

        static double C(MmanaExport.Wire w, int a, bool fine) { return a == 0 ? (fine ? w.X2 : w.X1) : a == 1 ? (fine ? w.Y2 : w.Y1) : (fine ? w.Z2 : w.Z1); }

        /// <summary>Elementi e serie dal modello; null se non si riconosce un boom con almeno due elementi.</summary>
        public static SchedaAntenna Analizza(NecModel m, SegmentGeometry g)
        {
            if (g == null || g.N == 0) return null;
            var s = new SchedaAntenna();
            s.Fili = MmanaExport.Wires(g);
            if (s.Fili.Count < 2) return null;
            // asse del boom: quello lungo cui i centri dei fili si spargono di piu', tra i fili che lo attraversano di traverso
            double best = -1;
            for (int a = 0; a < 3; a++)
            {
                var c = s.Fili.Where(w => Math.Abs(C(w, a, true) - C(w, a, false)) < 0.3 * Lung(w)).Select(w => (C(w, a, true) + C(w, a, false)) / 2).ToList();
                if (c.Count < 2) continue;
                double sp = c.Max() - c.Min();
                if (sp > best) { best = sp; s.AsseBoom = a; }
            }
            if (best <= 0) return null;
            int ab = s.AsseBoom;
            // U orizzontale (x o y), V verticale (z) se il boom e' orizzontale
            if (ab == 0) { s.AsseU = 1; s.AsseV = 2; } else if (ab == 1) { s.AsseU = 0; s.AsseV = 2; } else { s.AsseU = 0; s.AsseV = 1; }
            // elementi: fili di traverso, raggruppati per posizione sul boom (3 mm) e orientamento (5 gradi)
            var gruppi = new Dictionary<string, List<MmanaExport.Wire>>();
            var ordine = new List<string>();
            foreach (var w in s.Fili)
            {
                double l = Lung(w);
                if (l <= 0 || Math.Abs(C(w, ab, true) - C(w, ab, false)) > 0.3 * l) { s.AltriFili++; continue; }
                double pos = (C(w, ab, true) + C(w, ab, false)) / 2;
                double du = C(w, s.AsseU, true) - C(w, s.AsseU, false), dv = C(w, s.AsseV, true) - C(w, s.AsseV, false);
                double ang = Math.Atan2(dv, du) * 180 / Math.PI; if (ang < 0) ang += 180; if (ang >= 177.5) ang -= 180;
                string key = Math.Round(pos / 0.003).ToString(CI) + "|" + Math.Round(ang / 5).ToString(CI);
                List<MmanaExport.Wire> lw;
                if (!gruppi.TryGetValue(key, out lw)) { gruppi[key] = lw = new List<MmanaExport.Wire>(); ordine.Add(key); }
                lw.Add(w);
            }
            // centro del boom: media dei centri degli elementi sugli assi U e V
            var tutti = gruppi.Values.SelectMany(x => x).ToList();
            if (tutti.Count == 0) return null;
            s.CentroBoom[s.AsseU] = tutti.Average(w => (C(w, s.AsseU, true) + C(w, s.AsseU, false)) / 2);
            s.CentroBoom[s.AsseV] = tutti.Average(w => (C(w, s.AsseV, true) + C(w, s.AsseV, false)) / 2);
            var fed = new HashSet<int>((m?.Sources ?? new List<SourceSpec>()).Select(x => x.Tag));
            foreach (string key in ordine)
            {
                var lw = gruppi[key];
                double du = 0, dv = 0;
                foreach (var w in lw) { double a = C(w, s.AsseU, true) - C(w, s.AsseU, false), b = C(w, s.AsseV, true) - C(w, s.AsseV, false); if (a * du + b * dv < 0) { a = -a; b = -b; } du += a; dv += b; }
                double n = Math.Sqrt(du * du + dv * dv); du /= n; dv /= n;
                double ang = Math.Atan2(dv, du) * 180 / Math.PI; if (ang < 0) ang += 180; if (ang >= 177.5) ang -= 180;
                // estensione lungo la direzione dell'elemento
                double mn = double.MaxValue, mx = double.MinValue;
                foreach (var w in lw)
                    foreach (bool f in new[] { false, true })
                    {
                        double t = C(w, s.AsseU, f) * du + C(w, s.AsseV, f) * dv;
                        mn = Math.Min(mn, t); mx = Math.Max(mx, t);
                    }
                var e = new ElementoScheda { Pos = lw.Average(w => (C(w, ab, true) + C(w, ab, false)) / 2), Lung = mx - mn };
                // diametro del filo piu' vicino al boom
                var centrale = lw.OrderBy(w => DistanzaDalBoom(s, w)).First();
                e.Diam = 2 * centrale.R;
                e.DiamVaria = lw.Any(w => Math.Abs(w.R - centrale.R) > 1e-6);
                e.Tag = lw.Select(w => w.Tag).Distinct().ToList();
                e.Alimentato = e.Tag.Any(fed.Contains);
                double cu = s.CentroBoom[s.AsseU], cv = s.CentroBoom[s.AsseV];
                e.A[ab] = e.Pos; e.B[ab] = e.Pos;
                e.A[s.AsseU] = cu + du * (mn - (cu * du + cv * dv)); e.A[s.AsseV] = cv + dv * (mn - (cu * du + cv * dv));
                e.B[s.AsseU] = cu + du * (mx - (cu * du + cv * dv)); e.B[s.AsseV] = cv + dv * (mx - (cu * du + cv * dv));
                var se = s.Serie.FirstOrDefault(x => Math.Abs(x.Angolo - ang) < 5 || Math.Abs(Math.Abs(x.Angolo - ang) - 180) < 5);
                if (se == null) { se = new SerieScheda { Angolo = ang }; s.Serie.Add(se); }
                se.El.Add(e);
            }
            s.Serie = s.Serie.Where(x => x.El.Count > 0).OrderByDescending(x => x.El.Count).ThenBy(x => x.Angolo).ToList();
            if (!s.Serie.Any(x => x.El.Count >= 2)) return null;
            for (int i = 0; i < s.Serie.Count; i++)
            {
                var se = s.Serie[i];
                se.El = se.El.OrderBy(x => x.Pos).ToList();
                foreach (var e in se.El) e.Serie = i;
                se.Alimentata = se.El.Any(x => x.Alimentato);
                se.Nome = NomeSerie(se.Angolo, ab == 2);
            }
            // nomi uguali per angoli diversi (non dovrebbe succedere): si aggiunge l'angolo
            foreach (var gr in s.Serie.GroupBy(x => x.Nome).Where(x => x.Count() > 1)) foreach (var se in gr) se.Nome += " " + se.Angolo.ToString("0", CI) + "°";
            // nomi degli elementi: riflettori prima del radiatore, radiatore DE, direttori D1..Dn
            int rifRad = -1;
            var fs = s.Serie.FirstOrDefault(x => x.Alimentata);
            if (fs != null) rifRad = fs.El.FindIndex(x => x.Alimentato);
            foreach (var se in s.Serie)
            {
                int r = se.El.FindIndex(x => x.Alimentato);
                if (r < 0) r = rifRad >= 0 && rifRad < se.El.Count ? rifRad : (se.El.Count > 1 ? 1 : 0);
                for (int i = 0; i < se.El.Count; i++)
                    se.El[i].Nome = i == r ? "DE" : i < r ? (r == 1 ? "REF" : "R" + (r - i)) : "D" + (i - r);
            }
            s.Coda = s.Elementi.Min(x => x.Pos); s.Testa = s.Elementi.Max(x => x.Pos);
            s.CalcolaFori(0.010);
            return s;
        }

        static double Lung(MmanaExport.Wire w) { double dx = w.X2 - w.X1, dy = w.Y2 - w.Y1, dz = w.Z2 - w.Z1; return Math.Sqrt(dx * dx + dy * dy + dz * dz); }

        static double DistanzaDalBoom(SchedaAntenna s, MmanaExport.Wire w)
        {
            double u = (C(w, s.AsseU, true) + C(w, s.AsseU, false)) / 2 - s.CentroBoom[s.AsseU], v = (C(w, s.AsseV, true) + C(w, s.AsseV, false)) / 2 - s.CentroBoom[s.AsseV];
            return u * u + v * v;
        }

        public static string NomeSerie(double ang, bool boomVerticale)
        {
            if (boomVerticale) return ang.ToString("0", CI) + "°";
            if (ang < 10 || ang > 170) return "H";
            if (Math.Abs(ang - 90) < 10) return "V";
            if (Math.Abs(ang - 45) < 10) return "+45°";
            if (Math.Abs(ang - 135) < 10) return "−45°";
            return ang.ToString("0", CI) + "°";
        }

        /// <summary>Correzione del boom (stesse formule del calcolatore): montaggio 0..3, boom e distanza in mm; i radiatori solo se scelto.</summary>
        public void Correggi(double fMHz, double boomMm, bool quadro, int montaggio, double distMm, bool radiatori)
        {
            double c = CorrezioneBoom(fMHz, boomMm, quadro, montaggio, distMm) / 1000.0;
            foreach (var e in Elementi) e.Corr = e.Nome == "DE" && !radiatori ? 0 : c;   // radiatori di solito isolati e alimentati a parte
        }

        public void TogliCorrezione() { foreach (var e in Elementi) e.Corr = 0; }

        /// <summary>Formula del calcolatore "Correzione del boom" (mm): DL6WU con il fit di G3SEK, boom quadro x 1,18 (SM5BSZ),
        /// passante isolato meta', sopra il boom isolato quasi nulla, staffa conduttiva 0,65 (DG7YBN).</summary>
        public static double CorrezioneBoom(double fMHz, double boomMm, bool quadro, int montaggio, double distMm)
        {
            double lam = 299.792458 / fMHz * 1000;
            double d = boomMm * (quadro ? 1.18 : 1.0), B = d / lam;
            double c = (25.195 * B - 229 * B * B) * d;
            switch (montaggio)
            {
                case 1: return c / 2;
                case 2: return distMm > 0 && distMm < d / 2 ? c * 0.25 * (1 - distMm / (d / 2)) : 0;
                case 3: return c * 0.65;
                default: return c;
            }
        }

        /// <summary>Fori in ordine dalla coda: distanza dal foro prima e spazio libero tra i bordi; avviso sotto la soglia (m).
        /// Due elementi alla stessa posizione (montaggio a croce sullo stesso piano) non danno avviso.</summary>
        public void CalcolaFori(double sogliaM)
        {
            Fori = Elementi.OrderBy(e => e.Pos).ThenBy(e => e.Serie).Select(e => new ForoScheda { E = e, Prog = e.Pos - Coda }).ToList();
            Avvisi.Clear();
            for (int i = 1; i < Fori.Count; i++)
            {
                var a = Fori[i - 1]; var b = Fori[i];
                b.Delta = b.Prog - a.Prog;
                b.Libero = b.Delta - (a.E.Diam + b.E.Diam) / 2;
                if (b.Delta > 0.0005 && b.Libero < sogliaM)
                {
                    b.Avviso = true;
                    Avvisi.Add(string.Format(CultureInfo.CurrentCulture, "fori {0} e {1}: {2:0} mm di boom tra i bordi di {3} {4} e {5} {6} (minimo {7:0} mm)",
                        i, i + 1, Math.Max(0, b.Libero) * 1000, a.E.Nome, Serie[a.E.Serie].Nome, b.E.Nome, Serie[b.E.Serie].Nome, sogliaM * 1000));
                }
            }
        }

        /// <summary>Misura in metri nell'unita' scelta: 0 mm, 1 cm, 2 m, 3 pollici, 4 lambda; passo in mm per mm/cm/m (1, 0,5, 0,1).</summary>
        public static string Fmt(double metri, int unita, double passoMm, double lambdaM)
        {
            if (double.IsNaN(metri)) return "—";
            switch (unita)
            {
                case 1: return (Math.Round(metri * 1000 / passoMm) * passoMm / 10).ToString(passoMm < 1 ? "0.00" : "0.0", CultureInfo.CurrentCulture);
                case 2: return (Math.Round(metri * 1000 / passoMm) * passoMm / 1000).ToString(passoMm < 1 ? "0.0000" : "0.000", CultureInfo.CurrentCulture);
                case 3: return (metri / 0.0254).ToString("0.00", CultureInfo.CurrentCulture);
                case 4: return lambdaM > 0 ? (metri / lambdaM).ToString("0.0000", CultureInfo.CurrentCulture) : "—";
                default: return (Math.Round(metri * 1000 / passoMm) * passoMm).ToString(passoMm < 1 ? "0.0" : "0", CultureInfo.CurrentCulture);
            }
        }

        /// <summary>Modello con la sorgente sul radiatore della serie scelta (le altre serie restano passive); serie -1 = le prime due,
        /// la seconda sfasata di 90 gradi (polarizzazione circolare). Il modello originale non cambia.</summary>
        /// <summary>Segmento del radiatore (DE) della serie piu' vicino al boom: indice globale nella geometria e numero del segmento nel filo
        /// (1 = primo). E' il punto dove va la sorgente, o il carico quando la serie e' spenta.</summary>
        public bool PuntoDE(int serie, SegmentGeometry g, out int best, out int seg)
        {
            best = -1; seg = 0;
            if (serie < 0 || serie >= Serie.Count) return false;
            var de = Serie[serie].El.FirstOrDefault(x => x.Nome == "DE");
            if (de == null) return false;
            double bd = double.MaxValue;
            for (int i = 0; i < g.N; i++)
            {
                if (!de.Tag.Contains(g.Tag[i])) continue;
                double[] mid = { (g.X1[i] + g.X2[i]) / 2, (g.Y1[i] + g.Y2[i]) / 2, (g.Z1[i] + g.Z2[i]) / 2 };
                double du = mid[AsseU] - CentroBoom[AsseU], dv = mid[AsseV] - CentroBoom[AsseV];
                double d = du * du + dv * dv;
                if (d < bd) { bd = d; best = i; }
            }
            if (best < 0) return false;
            seg = 1; for (int i = best - 1; i >= 0 && g.Tag[i] == g.Tag[best]; i--) seg++;
            return true;
        }

        public NecModel ModelloAlimentato(NecModel m, SegmentGeometry g, int serie)
        {
            NecModel c = m.Clone();
            c.Sources = new List<SourceSpec>();
            c.CurrentSources = false;
            var quali = serie >= 0 ? new[] { serie } : new[] { 0, 1 };
            for (int q = 0; q < quali.Length && quali[q] < Serie.Count; q++)
            {
                int best, seg;
                if (!PuntoDE(quali[q], g, out best, out seg)) continue;
                c.Sources.Add(new SourceSpec { Tag = g.Tag[best], Seg = seg, V = q == 0 ? Complex.One : Complex.ImaginaryOne });
            }
            if (c.Sources.Count == 0) return m;
            return c;
        }

        /// <summary>1.11.1 (IC8TEM 05/12/2026 17:31: «se faccio lo stack e ricalcolo l'altra polarizzazione, bisogna applicare la fonte
        /// per ogni antenna»): stack di antenne uguali; le sorgenti messe sull'antenna base (serie scelta, o circolare) si ripetono sul filo
        /// corrispondente di ogni copia, stesso segmento, stessa ampiezza e fase (antenne in fase come con cavi uguali e un divisore).</summary>
        public NecModel ModelloAlimentatoStack(NecModel tutto, StackInfo si, NecModel baseM, SegmentGeometry baseG, int serie)
        {
            NecModel mb = ModelloAlimentato(baseM, baseG, serie);
            if (ReferenceEquals(mb, baseM) || si == null) return tutto;
            NecModel c = tutto.Clone();
            c.Sources = new List<SourceSpec>();
            c.CurrentSources = false;
            int mm = si.WiresPerCopy;
            foreach (SourceSpec sp in mb.Sources)
            {
                int i = -1;
                for (int k = 0; k < mm; k++) if (tutto.Geometry[si.CardIndex[k]].I1 == sp.Tag) { i = k; break; }
                if (i < 0) continue;
                for (int cp = 0; cp < si.Copies; cp++)
                    c.Sources.Add(new SourceSpec { Tag = tutto.Geometry[si.CardIndex[cp * mm + i]].I1, Seg = sp.Seg, V = sp.V });
            }
            return c.Sources.Count == 0 ? tutto : c;
        }

        /// <summary>Serie di ogni filo del modello intero (anche le copie dello stack): per i colori della vista 3D.</summary>
        public Dictionary<int, int> SerieDeiFili(NecModel tutto, StackInfo si)
        {
            var d = new Dictionary<int, int>();
            var baseTag = new Dictionary<int, int>();
            foreach (var e in Elementi) foreach (int t in e.Tag) baseTag[t] = e.Serie;
            if (si == null) return baseTag;
            int mm = si.WiresPerCopy;
            for (int k = 0; k < mm; k++)
            {
                int s0; if (!baseTag.TryGetValue(tutto.Geometry[si.CardIndex[k]].I1, out s0)) continue;
                for (int cp = 0; cp < si.Copies; cp++) d[tutto.Geometry[si.CardIndex[cp * mm + k]].I1] = s0;
            }
            return d;
        }

        /// <summary>1.11.1 (bozzetto approvato da IC8TEM il 07/12/2026 13:27, «compila e pubblica»): «inserisci doppia polarizzazione»
        /// nella scheda Copia. Gli elementi della Yagi (una sola serie, H o V) si copiano girati di 90 gradi attorno all'asse del boom
        /// (passante per il centro degli elementi) e si spostano di «spost» di lato e in basso: e' l'elemento montato sul fianco del boom con
        /// lo stesso isolatore (spost = isolatore + meta' boom, 12 + 30/2 = 27 mm). Con l'originale verticale la copia orizzontale va sopra:
        /// di «spost» in alto e verso il centro. Sfalsamento lungo il boom (0, lambda/8, lambda/4 o a mano); sorgente: 0 nessuna sulla copia,
        /// 1 sulla copia al posto dell'originale, 2 tutte e due sfasate di 90 gradi (circolare).</summary>
        public static NecModel InserisciDoppia(NecModel m0, SegmentGeometry g0, double spostM, bool destra, double sfalsM, int sorgente, out string nota, out HashSet<int> nuovi)
        {
            nuovi = new HashSet<int>();
            var sa = Analizza(m0, g0);
            if (sa == null) throw new NecException("non trovo un boom con elementi diritti di traverso");
            if (sa.Serie.Count > 1) throw new NecException("il modello ha gia' " + sa.Serie.Count + " polarizzazioni (" + string.Join(", ", sa.Serie.Select(x => x.Nome)) + ")");
            var se = sa.Serie[0];
            bool orizz = se.Nome == "H", vert = se.Nome == "V";
            if (!orizz && !vert) throw new NecException("per ora la doppia polarizzazione si inserisce da elementi orizzontali o verticali (+), non a " + se.Nome);
            int ab = sa.AsseBoom;
            // verso la punta: dai riflettori ai direttori
            var de = se.El.FirstOrDefault(x => x.Nome == "DE") ?? se.El[0];
            double fsg = se.El.Where(x => x.Nome.StartsWith("D") && x.Nome != "DE").Select(x => x.Pos).DefaultIfEmpty(sa.Testa).Average() >= de.Pos ? 1 : -1;
            double[] f = new double[3]; f[ab] = fsg;
            double[] su = new double[3]; su[sa.AsseV] = 1;
            double[] dx = { f[1] * su[2] - f[2] * su[1], f[2] * su[0] - f[0] * su[2], f[0] * su[1] - f[1] * su[0] };   // destra guardando verso la punta
            double ls = destra ? 1 : -1;
            Affine a = TrasformaGeometria.Ruota(ab, 90, (double[])sa.CentroBoom.Clone());
            double[] t = new double[3];
            for (int i = 0; i < 3; i++) t[i] = orizz ? ls * dx[i] * spostM - su[i] * spostM : -ls * dx[i] * spostM + su[i] * spostM;
            t[ab] += sfalsM;
            a.T = t;
            var tags = new HashSet<int>(se.El.SelectMany(x => x.Tag));
            NecModel m = TrasformaGeometria.Copia(m0, a, tags, 1);
            var prima = new HashSet<int>(m0.Geometry.Select(x => x.I1));
            foreach (GeomCard gc in m.Geometry) if (gc.Id == "GW" && !prima.Contains(gc.I1)) nuovi.Add(gc.I1);
            string nuova = orizz ? "V" : "H";
            if (sorgente > 0)
            {
                var g2 = m.BuildGeometry();
                var sa2 = Analizza(m, g2);
                if (sa2 != null && sa2.Serie.Count == 2)
                {
                    int iNuova = sa2.Serie.FindIndex(x => x.Nome == nuova);
                    m = sa2.ModelloAlimentato(m, g2, sorgente == 1 ? iNuova : -1);
                }
            }
            nota = string.Format(CultureInfo.CurrentCulture, "{0} elementi {1} trovati (boom lungo {2}): + {3} fili nuovi {4}, tag {5}-{6}; spostati di {7:0.#} mm di lato ({8}) e {9:0.#} mm {10}, {11:0.#} mm lungo il boom; sorgente: {12}",
                se.El.Count, se.Nome, "XYZ"[ab], nuovi.Count, nuova, nuovi.Count > 0 ? nuovi.Min() : 0, nuovi.Count > 0 ? nuovi.Max() : 0,
                spostM * 1000, destra ? "a destra" : "a sinistra", spostM * 1000, orizz ? "in basso" : "in alto", sfalsM * 1000,
                sorgente == 0 ? "solo sull'originale" : sorgente == 1 ? "sulla nuova serie" : "tutte e due, 90° (circolare)");
            return m;
        }

        /// <summary>1.11.2: una riga della linguetta «Distanza migliore».</summary>
        public class RigaDistanza
        {
            public double Frazione, DistM, GOrig, GNuova, FbPeggiore, RosPeggiore, IsolDb, PerditaDb;
            public string Errore;
        }

        public class EsitoDistanza
        {
            public List<RigaDistanza> Righe = new List<RigaDistanza>();
            public string NomeOrig = "", NomeNuova = "";
            public Complex ZOrig, ZNuova;
            public double GrifOrig, GrifNuova, LambdaM;
            public int Migliore = -1;
            public string Nota = "";
        }

        /// <summary>1.11.2 (bozzetto approvato da IC8TEM il 10/12/2026 13:00, «si procedi»): distanza migliore lungo il boom tra le due
        /// polarizzazioni, da lambda/8 a lambda/4 in «passi» passi. Metodo di IC8TEM: per ogni distanza si alimenta una serie e al centro del
        /// radiatore dell'altra, spenta, si mette un carico LD 4 pari all'impedenza dell'antenna calcolata da sola (carico 0 = R + jX); poi il
        /// contrario. Perdita = guadagno dell'antenna da sola meno guadagno nella doppia, la peggiore delle due polarizzazioni; la migliore
        /// distanza e' quella con la perdita piu' piccola, a pari merito (0,01 dB) la piu' corta.
        /// Miglioria di Claude (approvata nel bozzetto): carico 1 = coniugato R - jX (ricevitore adattato), 2 = Z0 del cavo (R = Z0), e
        /// l'isolamento tra i due connettori: potenza nel carico (1/2 |I|^2 R) sulla potenza d'ingresso, il peggiore dei due versi.</summary>
        public static EsitoDistanza DistanzaMigliore(NecModel m0, double spostM, bool destra, int carico, int passi,
            System.Threading.CancellationToken ct, Action<int, int> avanz)
        {
            if (passi < 2) passi = 2;
            var es = new EsitoDistanza();
            double f = m0.FreqMHz > 0 ? m0.FreqMHz : 144.3;
            double lam = 299.792458 / f;
            es.LambdaM = lam;
            var g0 = m0.BuildGeometry();
            var sa0 = Analizza(m0, g0);
            if (sa0 == null) throw new NecException("non trovo un boom con elementi diritti di traverso");
            if (sa0.Serie.Count > 1) throw new NecException("il modello ha gia' due polarizzazioni: la distanza migliore si calcola partendo da una sola serie");
            es.NomeOrig = sa0.Serie[0].Nome;
            es.NomeNuova = es.NomeOrig == "H" ? "V" : "H";
            var origTags = new HashSet<int>(sa0.Serie[0].El.SelectMany(x => x.Tag));
            int tot = 2 + 2 * passi, fatti = 0;
            Action passo = () => { fatti++; if (avanz != null) avanz(fatti, tot); };

            // antenna di partenza da sola
            NecModel mO = Pronto(sa0.ModelloAlimentato(m0, g0, 0), null);
            var rO = Analysis.Run(mO, mO.BuildGeometry(), f, 2.0, ct);
            es.ZOrig = rO.Zin; es.GrifOrig = rO.GmaxDbi;
            passo();
            // nuova serie da sola (girata e spostata): in spazio libero uguale all'originale, sul terreno no
            try
            {
                string nn; HashSet<int> nv;
                NecModel mN = InserisciDoppia(m0, g0, spostM, destra, lam / 8, 1, out nn, out nv).Clone();
                mN.Geometry.RemoveAll(x => x.Id == "GW" && origTags.Contains(x.I1));
                mN.Loads.RemoveAll(x => origTags.Contains(x.Tag));
                mN.Sources.RemoveAll(x => origTags.Contains(x.Tag));
                mN = Pronto(mN, null);
                var rN = Analysis.Run(mN, mN.BuildGeometry(), f, 2.0, ct);
                es.ZNuova = rN.Zin; es.GrifNuova = rN.GmaxDbi;
            }
            catch (OperationCanceledException) { throw; }
            catch (Exception ex) { es.ZNuova = es.ZOrig; es.GrifNuova = es.GrifOrig; es.Nota = "nuova serie da sola non calcolabile (" + ex.Message + "): uso l'impedenza e il guadagno dell'originale"; }
            passo();

            for (int k = 0; k < passi; k++)
            {
                ct.ThrowIfCancellationRequested();
                var rg = new RigaDistanza { Frazione = 0.125 + 0.125 * k / (passi - 1) };
                rg.DistM = rg.Frazione * lam;
                try
                {
                    string nn; HashSet<int> nv;
                    NecModel md = InserisciDoppia(m0, g0, spostM, destra, rg.DistM, 0, out nn, out nv);
                    var g = md.BuildGeometry();
                    var sa = Analizza(md, g);
                    if (sa == null || sa.Serie.Count != 2) throw new NecException("le due serie non si riconoscono");
                    int iO = sa.Serie.FindIndex(x => x.Nome == es.NomeOrig), iN = 1 - iO;
                    if (iO < 0) throw new NecException("serie " + es.NomeOrig + " non trovata");
                    // fori a meno di 1 cm: elementi H e V allo stesso punto del boom si toccano, il calcolo non ha senso (prova del 10/12/2026
                    // sulla 10 el. DJ9BV: a 0,188 lambda un V cade sopra un H e il NEC da' 17 dBi); la distanza si esclude
                    if (sa.Avvisi.Count > 0) throw new NecException(sa.Avvisi.Count == 1 ? "un foro a meno di 1 cm da un altro: esclusa" : sa.Avvisi.Count + " fori a meno di 1 cm: esclusa");
                    // A: alimentata la serie di partenza, carico sulla nuova
                    double isoA, isoB;
                    var rA = ConCarico(sa, md, g, iO, iN, es.ZNuova, carico, f, ct, out isoA); passo();
                    var rB = ConCarico(sa, md, g, iN, iO, es.ZOrig, carico, f, ct, out isoB); passo();
                    rg.GOrig = rA.GmaxDbi; rg.GNuova = rB.GmaxDbi;
                    rg.FbPeggiore = Math.Min(rA.FrontBack, rB.FrontBack);
                    rg.RosPeggiore = Math.Max(rA.Swr, rB.Swr);
                    rg.IsolDb = Math.Max(isoA, isoB);
                    rg.PerditaDb = Math.Max(es.GrifOrig - rg.GOrig, es.GrifNuova - rg.GNuova);
                }
                catch (OperationCanceledException) { throw; }
                catch (Exception ex) { rg.Errore = ex.Message; rg.PerditaDb = double.NaN; fatti = 2 + 2 * (k + 1); if (avanz != null) avanz(fatti, tot); }
                es.Righe.Add(rg);
            }
            double pm = double.MaxValue;
            for (int k = 0; k < es.Righe.Count; k++)
            {
                double p = es.Righe[k].PerditaDb;
                if (double.IsNaN(p)) continue;
                if (p < pm - 0.01) { pm = p; es.Migliore = k; }
            }
            return es;
        }

        /// <summary>Modello pronto per il calcolo con un carico in piu': se i carichi del file sono spenti li tolgo e accendo solo il nostro.</summary>
        static NecModel Pronto(NecModel m, LoadSpec piu)
        {
            NecModel c = m.Clone();
            if (!c.UseLoads) { c.Loads.Clear(); c.UseLoads = true; }
            if (piu != null) c.Loads.Add(piu);
            return c;
        }

        static RunResult ConCarico(SchedaAntenna sa, NecModel md, SegmentGeometry g, int accesa, int spenta, Complex z, int carico, double f,
            System.Threading.CancellationToken ct, out double isoDb)
        {
            isoDb = double.NaN;
            int iL, sL;
            if (!sa.PuntoDE(spenta, g, out iL, out sL)) throw new NecException("radiatore della serie " + sa.Serie[spenta].Nome + " non trovato");
            double R = carico == 2 ? (md.Z0 > 0 ? md.Z0 : 50) : Math.Max(0, z.Real);
            double X = carico == 0 ? z.Imaginary : carico == 1 ? -z.Imaginary : 0;
            var ld = new LoadSpec { Type = 4, Tag = g.Tag[iL], From = sL, To = sL, F1 = R, F2 = X };
            NecModel m = Pronto(sa.ModelloAlimentato(md, g, accesa), ld);
            var gg = m.BuildGeometry();
            var r = Analysis.Run(m, gg, f, 2.0, ct);
            // stesso segmento nella geometria del modello alimentato (stessi fili)
            if (r.Engine != null && iL < gg.N && r.InputPower > 0)
            {
                double ia = Complex.Abs(r.Engine.SegmentCurrent(iL));
                double pl = 0.5 * ia * ia * R;
                isoDb = pl > 0 ? 10 * Math.Log10(pl / r.InputPower) : -99;
            }
            return r;
        }

        /// <summary>Prove dell'autotest su un modello di prova a doppia polarizzazione (5 + 5 elementi, la V spostata di 0,25 m).</summary>
        public static List<Tuple<string, bool, string>> Prove()
        {
            var r = new List<Tuple<string, bool, string>>();
            try
            {
                double[] pos = { -1.0, -0.6, -0.4, 0.1, 0.8 };
                double[] lun = { 1.04, 0.99, 0.95, 0.93, 0.91 };
                var sb = new System.Text.StringBuilder();
                int t = 1;
                for (int i = 0; i < 5; i++) sb.AppendLine(string.Format(CI, "GW {0} 11 {1} {2} 5 {1} {3} 5 0.005", t++, pos[i], -lun[i] / 2, lun[i] / 2));
                for (int i = 0; i < 5; i++) sb.AppendLine(string.Format(CI, "GW {0} 11 {1} 0 {2} {1} 0 {3} 0.005", t++, pos[i] + 0.25, 5 - lun[i] / 2, 5 + lun[i] / 2));
                // un foro troppo vicino: un direttore V spostato a 12 mm dal D2 H
                sb.AppendLine("GE 0\nEX 0 7 6 0 1 0\nFR 0 1 0 0 144.3 0\nEN");
                string nec = sb.ToString().Replace("GW 9 11 0.35 0 4.535 0.35 0 5.465", "GW 9 11 0.112 0 4.535 0.112 0 5.465");
                var m = NecModel.Parse(nec);
                var g = m.BuildGeometry();
                var s = Analizza(m, g);
                bool ok = s != null && s.AsseBoom == 0 && s.Serie.Count == 2 && s.Serie.All(x => x.El.Count == 5)
                    && s.Serie.Any(x => x.Nome == "H") && s.Serie.Any(x => x.Nome == "V" && x.Alimentata) && s.Fori.Count == 10;
                string d = s == null ? "non riconosciuta" : s.Serie.Count + " serie (" + string.Join(", ", s.Serie.Select(x => x.Nome + " " + x.El.Count + (x.Alimentata ? " alimentata" : ""))) + "), " + s.Fori.Count + " fori, boom " + Fmt(s.Lunghezza, 0, 1, 0) + " mm";
                if (s != null)
                {
                    var h = s.Serie.First(x => x.Nome == "H");
                    ok = ok && string.Join(" ", h.El.Select(x => x.Nome)) == "REF DE D1 D2 D3" && Math.Abs(h.El[0].Lung - 1.04) < 1e-9 && Math.Abs(h.El[0].Diam - 0.010) < 1e-9;
                    d += "; H: " + string.Join(" ", h.El.Select(x => x.Nome));
                    // avviso del foro a 12 mm (10 mm di elementi da 10 mm: 2 mm liberi)
                    ok = ok && s.Avvisi.Count == 1 && s.Fori.Count(x => x.Avviso) == 1;
                    d += "; avvisi " + s.Avvisi.Count + (s.Avvisi.Count > 0 ? " (" + s.Avvisi[0] + ")" : "");
                    // correzione: boom 25 mm passante isolato a 143,9 MHz = 3,37 mm; radiatori non corretti
                    s.Correggi(143.9, 25, false, 1, 0, false);
                    double c = s.Elementi.First(x => x.Nome == "REF").Corr * 1000;
                    ok = ok && Math.Abs(c - 3.367) < 0.01 && s.Elementi.Where(x => x.Nome == "DE").All(x => x.Corr == 0);
                    d += "; correzione " + c.ToString("0.00", CI) + " mm (radiatori 0)";
                    // sorgente spostata sulla H e circolare
                    int iH = s.Serie.IndexOf(h);
                    var mh = s.ModelloAlimentato(m, g, iH);
                    var mc = s.ModelloAlimentato(m, g, -1);
                    ok = ok && mh.Sources.Count == 1 && mh.Sources[0].Tag == 2 && mh.Sources[0].Seg == 6 && mc.Sources.Count == 2 && mc.Sources[1].V == Complex.ImaginaryOne && m.Sources[0].Tag == 7;
                    d += "; sorgente H: filo " + mh.Sources[0].Tag + " segmento " + mh.Sources[0].Seg + "; circolare: " + mc.Sources.Count + " sorgenti";
                    // stack 2 x 1 della stessa antenna: la sorgente sull'altra serie va su ogni antenna
                    var mst = StackDetect.Crea(m, 2, 1, 3.0, double.NaN, 0, null);
                    var si = StackDetect.Detect(mst);
                    var mb = StackDetect.BaseAntenna(mst, si);
                    var sbs = Analizza(mb, mb.BuildGeometry());
                    var ms = sbs.ModelloAlimentatoStack(mst, si, mb, mb.BuildGeometry(), sbs.Serie.FindIndex(x => x.Nome == "H"));
                    var tags = ms.Sources.Select(x => x.Tag).OrderBy(x => x).ToList();
                    var col = sbs.SerieDeiFili(mst, si);
                    bool okS = si != null && si.Copies == 2 && ms.Sources.Count == 2 && tags[0] == 2 && tags[1] == 12 && ms.Sources.All(x => x.Seg == 6) && col.Count == 20 && col[12] == col[2];
                    ok = ok && okS;
                    d += "; stack 2x1: sorgenti H sui fili " + string.Join(", ", tags) + (okS ? "" : " (atteso 2, 12)");
                    // inserisci doppia polarizzazione: dalla sola serie H, 27 mm a destra e in basso, 250 mm lungo il boom
                    var sbH = new System.Text.StringBuilder();
                    for (int i = 0; i < 5; i++) sbH.AppendLine(string.Format(CI, "GW {0} 11 {1} {2} 5 {1} {3} 5 0.005", i + 1, pos[i], -lun[i] / 2, lun[i] / 2));
                    sbH.AppendLine("GE 0\nEX 0 2 6 0 1 0\nFR 0 1 0 0 144.3 0\nEN");
                    var mH = NecModel.Parse(sbH.ToString());
                    string notaD; HashSet<int> nuoviD;
                    var md = InserisciDoppia(mH, mH.BuildGeometry(), 0.027, true, 0.25, 0, out notaD, out nuoviD);
                    var gv = md.Geometry.First(x => x.Id == "GW" && x.I1 == 6);
                    bool okD = nuoviD.Count == 5 && Math.Abs(gv.F1 - (-1.0 + 0.25)) < 1e-9 && Math.Abs(gv.F2 - (-0.027)) < 1e-9 && Math.Abs(gv.F5 - gv.F2) < 1e-9
                        && Math.Abs((gv.F3 + gv.F6) / 2 - (5 - 0.027)) < 1e-9 && Math.Abs(Math.Abs(gv.F6 - gv.F3) - 1.04) < 1e-9 && md.Sources.Count == 1 && md.Sources[0].Tag == 2;
                    var mdc = InserisciDoppia(mH, mH.BuildGeometry(), 0.027, true, 0.25, 2, out notaD, out nuoviD);
                    okD = okD && mdc.Sources.Count == 2 && mdc.Sources.Any(x => x.Tag == 7);
                    ok = ok && okD;
                    d += string.Format(CI, "; doppia polarizzazione: REF V in X {0:0.000} Y {1:0.000} Z {2:0.000}..{3:0.000}, circolare {4} sorgenti", gv.F1, gv.F2, gv.F3, gv.F6, mdc.Sources.Count);
                    // 1.11.2: distanza migliore da lambda/8 a lambda/4 (3 passi), carico = Z dell'antenna
                    var dm = DistanzaMigliore(mH, 0.027, true, 0, 3, System.Threading.CancellationToken.None, null);
                    // a 0,1875 lambda (389,7 mm) un V cade a 10,3 mm da un H (passo 0,4 m) e a lambda/4 (519,6 mm) a 19,6 mm (passo 0,5 m):
                    // con elementi da 10 mm restano 0,3 e 9,6 mm tra i bordi, sotto 1 cm: le due distanze si escludono
                    bool okM = dm.Righe.Count == 3 && dm.Righe[0].Errore == null && !double.IsNaN(dm.Righe[0].PerditaDb) && dm.Righe[0].IsolDb < -10
                        && dm.Righe[1].Errore != null && dm.Righe[2].Errore != null && dm.Migliore == 0
                        && dm.Migliore >= 0 && Math.Abs(dm.Righe[0].DistM - 299.792458 / 144.3 / 8) < 1e-9
                        && Complex.Abs(dm.ZNuova - dm.ZOrig) < 0.02 * Complex.Abs(dm.ZOrig) && dm.NomeNuova == "V";
                    ok = ok && okM;
                    d += string.Format(CI, "; distanza migliore: Z {0:0.0}{1:+0.0;-0.0}j, perdite {2}, isolamento {3}, scelta {4:0.000} lambda",
                        dm.ZOrig.Real, dm.ZOrig.Imaginary, string.Join("/", dm.Righe.Select(x => x.Errore != null ? "esclusa" : x.PerditaDb.ToString("0.00", CI))),
                        string.Join("/", dm.Righe.Select(x => x.Errore != null ? "-" : x.IsolDb.ToString("0", CI))), dm.Migliore >= 0 ? dm.Righe[dm.Migliore].Frazione : double.NaN);
                    ok = ok && Fmt(0.5194, 0, 1, 0) == "519" && Fmt(0.0047625, 3, 1, 0) == (0.1875).ToString("0.00", CultureInfo.CurrentCulture);
                }
                r.Add(Tuple.Create("Scheda PDF: elementi, serie, fori, correzione del boom", ok, d));
            }
            catch (Exception ex) { r.Add(Tuple.Create("Scheda PDF: elementi, serie, fori, correzione del boom", false, ex.Message)); }
            return r;
        }
    }
}
