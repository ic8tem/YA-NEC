// YA-NEC 1.10.4 - Ricerca nel manuale (bozzetto approvato da IC8TEM il 04/12/2026 00:15, «Sì tutti, compila e pubblica»).
// Tutto sul PC, senza rete: indice per paragrafo dei tre documenti tecnici (Manuale d'uso, Manuale di calcolo, Citazioni) e delle
// funzioni del programma (calcolatori, strumenti, linguette); punteggio BM25 (Robertson e Sparck Jones, Okapi) con il titolo che pesa
// tre volte; parole senza maiuscole e accenti, ridotte alla radice (trappola, trappole, trappolato); sinonimi radioamatoriali in
// italiano e inglese (ROS/SWR, guadagno/gain...); per le altre lingue dell'interfaccia le parole si riportano all'italiano con le
// traduzioni dei testi del programma (data/lingue).
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;

namespace YaNec.Engine
{
    public class RicercaManuale
    {
        public class Voce
        {
            public int Doc = -1;              // 0 uso, 1 calcolo, 2 citazioni; -1 = funzione del programma
            public string Chiave = "";        // titolo del paragrafo (senza #) o prima cella della citazione o chiave della funzione
            public string Percorso = "";      // capitolo › paragrafo
            public string Titolo = "";
            public string Testo = "";
            public string Tipo = "";          // funzioni: "calc" o "tab"
            public string Descrizione;        // funzioni: testo da mostrare (Testo ha anche le parole in piu' per cercare)
            internal Dictionary<string, int> Tf = new Dictionary<string, int>();
            internal HashSet<string> NelTitolo = new HashSet<string>();
            internal int Lunghezza;
        }

        public class Risultato
        {
            public Voce V;
            public double Punti;
            public string Frammento = "";
            public List<string> Parole = new List<string>();   // parole del testo da evidenziare
        }

        readonly List<Voce> voci = new List<Voce>();
        readonly Dictionary<string, int> df = new Dictionary<string, int>();
        double lunghezzaMedia = 1;
        // parola (radice) di un'altra lingua -> radici italiane, dai testi tradotti dell'interfaccia
        readonly Dictionary<string, HashSet<string>> estere = new Dictionary<string, HashSet<string>>();

        // sinonimi: ogni gruppo vale come una sola parola (radici)
        static readonly string[][] Sinonimi =
        {
            new[] { "ros", "swr", "vswr", "stazionarie", "onde stazionarie" },
            new[] { "guadagno", "gain", "dbi", "dbd" },
            new[] { "rapporto avanti indietro", "f/b", "fb", "front to back", "avanti indietro" },
            new[] { "rapporto avanti retro", "f/r", "front to rear" },
            new[] { "trappola", "trap", "trappolato" },
            new[] { "radiale", "radial", "contrappeso", "counterpoise" },
            new[] { "dipolo", "dipole" },
            new[] { "direttore", "director" },
            new[] { "riflettore", "reflector" },
            new[] { "radiatore", "driven", "alimentato", "eccitatore" },
            new[] { "boom", "culla", "braccio" },
            new[] { "elemento", "element" },
            new[] { "impedenza", "impedance", "resistenza di radiazione" },
            new[] { "adattamento", "matching", "match", "accordo", "taratura" },
            new[] { "balun", "unun", "un-un", "simmetrizzatore" },
            new[] { "choke", "strozzatore", "impeditore" },
            new[] { "cavo", "coassiale", "coax", "linea", "feedline" },
            new[] { "terreno", "ground", "suolo", "massa" },
            new[] { "lobo", "diagramma", "pattern", "radiazione" },
            new[] { "frequenza", "frequency", "banda", "band" },
            new[] { "verticale", "vertical", "ground plane", "gp" },
            new[] { "loop", "anello", "spira", "quad", "delta loop" },
            new[] { "tromba", "horn", "illuminatore", "feed", "feeder" },
            new[] { "parabola", "dish", "riflettore parabolico" },
            new[] { "ottimizzatore", "optimizer", "ottimizzazione", "optimize" },
            new[] { "segmento", "segment", "segmentazione" },
            new[] { "filo", "wire", "fili" },
            new[] { "correnti", "current", "corrente" },
            new[] { "rumore", "noise", "g/t", "temperatura d'antenna" },
            new[] { "stack", "accoppiamento", "allineamento", "stacking", "schiera" },
            new[] { "carico", "load", "bobina", "coil", "induttanza" },
            new[] { "condensatore", "capacitor", "capacita'" },
            new[] { "vento", "wind", "carico del vento" },
            new[] { "lingua", "language", "traduzione" },
            new[] { "aggiornamento", "update", "versione" },
            new[] { "manuale", "manual", "guida" },
            new[] { "tabella", "table" },
            new[] { "immagine", "image", "foto", "pdf", "scansione", "ocr" },
            new[] { "yagi", "beam", "direttiva", "direttive" },
            new[] { "moxon", "hexbeam", "hex beam" },
            new[] { "efficienza", "efficiency", "rendimento", "perdite", "losses" },
            new[] { "larghezza di banda", "bandwidth", "banda passante" },
            new[] { "smith", "carta di smith" },
            new[] { "nec", "nec2", "nec-2", "metodo dei momenti", "mom" },
            new[] { "mmana", "maa" },
        };
        readonly Dictionary<string, int> gruppo = new Dictionary<string, int>();   // radice -> gruppo di sinonimi
        // sinonimi di piu' parole (rapporto avanti indietro, front to back): radici in fila -> gruppo; nel testo diventano la parola "#g<n>"
        readonly List<KeyValuePair<string[], int>> frasi = new List<KeyValuePair<string[], int>>();

        static readonly HashSet<string> Vuote = new HashSet<string>(new[]
        {
            "il", "lo", "la", "i", "gli", "le", "un", "uno", "una", "di", "del", "della", "dei", "delle", "degli", "dello", "da", "dal", "dalla",
            "in", "nel", "nella", "nei", "nelle", "con", "su", "sul", "sulla", "per", "tra", "fra", "e", "ed", "o", "a", "al", "alla", "ai", "agli",
            "che", "si", "non", "come", "piu", "anche", "se", "ma", "sono", "e'", "è", "questo", "questa", "quello", "quella", "cosa", "dove", "quando",
            "the", "a", "an", "of", "to", "in", "on", "for", "and", "or", "is", "are", "with", "how", "what", "where", "my", "do", "does", "it",
        });

        /// <summary>Testo senza accenti, in minuscolo; apostrofo e accento finale italiano (e' = è) tolti.</summary>
        public static string Normalizza(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            string d = s.ToLowerInvariant().Normalize(NormalizationForm.FormD);
            StringBuilder sb = new StringBuilder(d.Length);
            foreach (char c in d)
                if (CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark) sb.Append(c);
            return sb.ToString().Normalize(NormalizationForm.FormC);
        }

        /// <summary>Parole (lettere e cifre; "f/b", "g/t" e "un-un" restano intere), senza le parole vuote.</summary>
        public static List<string> Parole(string s, bool tieniVuote = false)
        {
            var l = new List<string>();
            string n = Normalizza(s);
            StringBuilder w = new StringBuilder();
            for (int i = 0; i <= n.Length; i++)
            {
                char c = i < n.Length ? n[i] : ' ';
                bool unisci = (c == '/' || c == '-') && w.Length > 0 && w.Length <= 3 && i + 1 < n.Length && char.IsLetterOrDigit(n[i + 1]);
                if (char.IsLetterOrDigit(c) || unisci) w.Append(c);
                else
                {
                    if (w.Length > 0) { string p = w.ToString(); if (tieniVuote || !Vuote.Contains(p)) l.Add(p); w.Clear(); }
                }
            }
            return l;
        }

        /// <summary>Radice leggera, italiano e inglese: trappola, trappole, trappolato -> trappol; dipoles -> dipol.</summary>
        public static string Radice(string p)
        {
            if (p.Length <= 3 || p.Any(char.IsDigit) || p.Contains('/')) return p;
            string[] suff = { "azioni", "azione", "amenti", "amento", "mente", "zioni", "zione", "ature", "atura", "ando", "endo", "ing",
                              "ato", "ata", "ati", "ate", "ito", "ita", "iti", "ite", "are", "ere", "ire", "ers", "er", "es", "ed" };
            foreach (string s in suff)
                if (p.Length - s.Length >= 4 && p.EndsWith(s, StringComparison.Ordinal)) { p = p.Substring(0, p.Length - s.Length); break; }
            while (p.Length > 4 && "aeiouys".IndexOf(p[p.Length - 1]) >= 0) p = p.Substring(0, p.Length - 1);
            return p;
        }

        public RicercaManuale()
        {
            for (int g = 0; g < Sinonimi.Length; g++)
                foreach (string s in Sinonimi[g])
                {
                    var pp = Parole(s);
                    if (pp.Count == 1) gruppo[Radice(pp[0])] = g;
                    else if (pp.Count > 1) frasi.Add(new KeyValuePair<string[], int>(pp.Select(Radice).ToArray(), g));
                }
            frasi.Sort((x, y) => y.Key.Length.CompareTo(x.Key.Length));
        }

        /// <summary>Le frasi di sinonimi presenti in una fila di radici: (inizio, lunghezza, gruppo), la piu' lunga per prima.</summary>
        List<int[]> FrasiIn(List<string> r)
        {
            var l = new List<int[]>();
            for (int i = 0; i < r.Count; i++)
                foreach (var f in frasi)
                    if (i + f.Key.Length <= r.Count && !f.Key.Where((x, k) => r[i + k] != x).Any()) { l.Add(new[] { i, f.Key.Length, f.Value }); break; }
            return l;
        }

        public int Numero { get { return voci.Count; } }

        /// <summary>Indicizza un documento in markdown: un paragrafo per titolo (#, ##, ###, ####); nelle citazioni anche ogni riga
        /// di tabella che comincia con un codice (| C12 | ...).</summary>
        public void AggiungiDocumento(int doc, string[] righe, string nomeDoc)
        {
            string cap = "", titolo = nomeDoc, chiave = "";
            var testo = new StringBuilder();
            Action chiudi = () =>
            {
                if (testo.Length == 0 && chiave.Length == 0) return;
                Aggiungi(new Voce { Doc = doc, Chiave = chiave, Titolo = titolo, Percorso = nomeDoc + (cap.Length > 0 && cap != titolo ? " › " + cap : "") + " › " + titolo, Testo = testo.ToString() });
                testo.Clear();
            };
            foreach (string r0 in righe)
            {
                string r = r0.TrimEnd();
                if (r.StartsWith("#"))
                {
                    chiudi();
                    string t = r.TrimStart('#').Trim();
                    if (r.StartsWith("## ") || r.StartsWith("# ")) cap = t;
                    titolo = t; chiave = t;
                    continue;
                }
                if (doc == 2 && r.StartsWith("|"))
                {
                    string[] celle = r.Trim().Trim('|').Split('|');
                    string c0 = celle[0].Trim();
                    if (c0.Length > 0 && char.IsLetter(c0[0]) && c0.Length <= 6 && c0.Skip(1).All(char.IsDigit))
                    {
                        Aggiungi(new Voce { Doc = doc, Chiave = c0, Titolo = c0, Percorso = nomeDoc + " › " + cap + " › " + c0, Testo = string.Join(" · ", celle.Skip(1).Select(x => x.Trim())) });
                        continue;
                    }
                }
                testo.AppendLine(r);
            }
            chiudi();
        }

        /// <summary>Funzione del programma (calcolatore, strumento, linguetta): si apre con «Vai alla funzione».</summary>
        public void AggiungiFunzione(string tipo, string chiave, string titolo, string descrizione, string percorso, string cercaAnche = null)
        {
            Aggiungi(new Voce { Doc = -1, Tipo = tipo, Chiave = chiave, Titolo = titolo, Descrizione = descrizione ?? "", Testo = (descrizione ?? "") + "\n" + (cercaAnche ?? ""), Percorso = percorso });
        }

        void Aggiungi(Voce v)
        {
            var rt = Parole(v.Titolo).Select(Radice).ToList();
            foreach (string p in rt) v.NelTitolo.Add(p);
            foreach (var f in FrasiIn(rt)) v.NelTitolo.Add("#g" + f[2]);
            var tutte = rt.Concat(Parole(v.Testo).Select(Radice)).ToList();
            foreach (var f in FrasiIn(tutte).ToList()) tutte.Add("#g" + f[2]);
            foreach (string p in tutte) { int c; v.Tf.TryGetValue(p, out c); v.Tf[p] = c + 1; }
            v.Lunghezza = tutte.Count;
            foreach (string p in v.Tf.Keys) { int c; df.TryGetValue(p, out c); df[p] = c + 1; }
            voci.Add(v);
            lunghezzaMedia = voci.Average(x => (double)Math.Max(1, x.Lunghezza));
        }

        /// <summary>Testi dell'interfaccia (italiano -> altra lingua): le parole dell'altra lingua portano alle radici italiane.</summary>
        public void AggiungiTraduzioni(IEnumerable<KeyValuePair<string, string>> itAltro)
        {
            // 1.10.4 (prova dell'interfaccia): una parola straniera porta solo alle parole italiane che stanno con lei in almeno meta'
            // delle traduzioni (SWR -> ROS, non -> «sotto» di «ROS sotto 2»); le parole con sinonimi o gia' nel manuale non si toccano
            foreach (var kv in itAltro)
            {
                if (string.IsNullOrEmpty(kv.Key) || string.IsNullOrEmpty(kv.Value) || kv.Key.Length > 60 || kv.Key == kv.Value) continue;
                var it = Parole(kv.Key).Select(Radice).Where(x => x.Length >= 3).Distinct().ToList();
                var al = Parole(kv.Value).Select(Radice).Where(x => x.Length >= 3).Distinct().ToList();
                if (it.Count == 0 || al.Count == 0 || it.Count > 5 || al.Count > 6) continue;
                foreach (string a in al)
                {
                    if (it.Contains(a) || gruppo.ContainsKey(a) || (df.ContainsKey(a) && df[a] > 2)) continue;
                    Dictionary<string, int> c;
                    if (!coppie.TryGetValue(a, out c)) coppie[a] = c = new Dictionary<string, int>();
                    int n; volte.TryGetValue(a, out n); volte[a] = n + 1;
                    foreach (string i in it) { int k; c.TryGetValue(i, out k); c[i] = k + 1; }
                    if (n == 0) primaLunghezza[a] = it.Count;
                }
            }
            estere.Clear();
            foreach (var kv in coppie)
            {
                int n = volte[kv.Key];
                if (n == 1 && primaLunghezza[kv.Key] > 3) continue;
                var h = new HashSet<string>(kv.Value.Where(x => x.Value * 2 >= n).OrderByDescending(x => x.Value).Take(4).Select(x => x.Key));
                if (h.Count > 0) estere[kv.Key] = h;
            }
        }
        readonly Dictionary<string, Dictionary<string, int>> coppie = new Dictionary<string, Dictionary<string, int>>();
        readonly Dictionary<string, int> volte = new Dictionary<string, int>(), primaLunghezza = new Dictionary<string, int>();

        /// <summary>Le parole della domanda con i loro sostituti (radice -> peso): sinonimi 0,9, traduzioni 0,6.</summary>
        List<Dictionary<string, double>> Domanda(string q)
        {
            var l = new List<Dictionary<string, double>>();
            var rq = Parole(q).Select(Radice).ToList();
            var fr = FrasiIn(rq);
            for (int i = 0; i < rq.Count; i++)
            {
                string r = rq[i];
                var d = new Dictionary<string, double>();
                int g = -1;
                var f = fr.FirstOrDefault(x => x[0] == i);
                if (f != null) { g = f[2]; d["#g" + g] = 1.0; i += f[1] - 1; }
                else
                {
                    d[r] = 1.0;
                    int g1;
                    if (gruppo.TryGetValue(r, out g1)) { g = g1; d["#g" + g] = 0.9; }
                }
                if (g >= 0)
                    foreach (string s in Sinonimi[g])
                    {
                        var pp = Parole(s);
                        if (pp.Count == 1) { string rs = Radice(pp[0]); if (!d.ContainsKey(rs)) d[rs] = 0.9; }
                    }
                HashSet<string> h;
                if (f == null && estere.TryGetValue(r, out h)) foreach (string it in h) if (!d.ContainsKey(it)) d[it] = 0.6;
                l.Add(d);
            }
            return l;
        }

        /// <summary>I risultati migliori (funzioni prima, se pertinenti, poi i paragrafi).</summary>
        public List<Risultato> Cerca(string q, int quanti = 30)
        {
            var dom = Domanda(q);
            var ris = new List<Risultato>();
            if (dom.Count == 0) return ris;
            double N = voci.Count, k1 = 1.4, b = 0.7;
            foreach (Voce v in voci)
            {
                double punti = 0; int trovate = 0;
                var evid = new List<string>();
                foreach (var parola in dom)
                {
                    double migliore = 0;
                    foreach (var kv in parola)
                    {
                        int tf;
                        bool titolo = v.NelTitolo.Contains(kv.Key);
                        v.Tf.TryGetValue(kv.Key, out tf);
                        if (tf == 0 && !titolo)
                        {
                            // inizio di parola (scrivendo: "trap" trova "trappola"), solo con almeno 4 lettere
                            if (kv.Key.Length < 4 || kv.Value < 1.0) continue;
                            foreach (var t in v.Tf) if (t.Key.StartsWith(kv.Key, StringComparison.Ordinal)) { tf = t.Value; break; }
                            if (tf == 0) continue;
                        }
                        int n; df.TryGetValue(kv.Key, out n); n = Math.Max(1, n);
                        double idf = Math.Log(1 + (N - n + 0.5) / (n + 0.5));
                        double s = idf * tf * (k1 + 1) / (tf + k1 * (1 - b + b * v.Lunghezza / lunghezzaMedia));
                        if (titolo) s += 2.0 * idf;   // il titolo pesa tre volte
                        s *= kv.Value;
                        if (s > migliore) migliore = s;
                        if (kv.Key.StartsWith("#g")) { int gg; if (int.TryParse(kv.Key.Substring(2), out gg)) foreach (var fz in frasi) if (fz.Value == gg) evid.AddRange(fz.Key); }
                        else evid.Add(kv.Key);
                    }
                    if (migliore > 0) { punti += migliore; trovate++; }
                }
                if (trovate == 0) continue;
                punti *= (double)trovate / dom.Count;            // chi ha tutte le parole sta sopra
                if (trovate == dom.Count && dom.Count > 1) punti *= 1.3;
                if (v.Doc < 0) punti *= 1.2;
                ris.Add(new Risultato { V = v, Punti = punti, Parole = evid.Distinct().ToList() });
            }
            ris = ris.OrderByDescending(r => r.Punti).Take(quanti).ToList();
            foreach (var r in ris) r.Frammento = r.V.Descrizione ?? Frammento(r.V.Testo, r.Parole);
            return ris;
        }

        /// <summary>Il pezzo di testo (circa 160 caratteri) intorno alla riga con piu' parole cercate.</summary>
        static string Frammento(string testo, List<string> radici)
        {
            string migliore = "", n; int best = -1;
            foreach (string r0 in testo.Split('\n'))
            {
                string r = r0.Trim().Replace("**", "").Replace("`", "");
                if (r.Length == 0 || r.StartsWith("![") || r.StartsWith("|---")) continue;
                n = Normalizza(r);
                int c = radici.Count(x => n.Contains(x));
                if (c > best) { best = c; migliore = r; }
            }
            if (migliore.Length <= 170) return migliore;
            string nm = Normalizza(migliore);
            int p = radici.Select(x => nm.IndexOf(x, StringComparison.Ordinal)).Where(x => x >= 0).DefaultIfEmpty(0).Min();
            int da = Math.Max(0, Math.Min(p - 50, migliore.Length - 170));
            return (da > 0 ? "..." : "") + migliore.Substring(da, Math.Min(170, migliore.Length - da)) + (da + 170 < migliore.Length ? "..." : "");
        }

        /// <summary>Prove dell'autotest su un piccolo manuale di prova (e, se c'e', sul manuale vero).</summary>
        public static List<Tuple<string, bool, string>> Prove(string cartellaManuale)
        {
            var l = new List<Tuple<string, bool, string>>();
            var rm = new RicercaManuale();
            rm.AggiungiDocumento(0, new[]
            {
                "# Manuale", "## 12. Adattamento", "### 12.3 Balun e choke", "Il balun 1:1 per il dipolo; il choke sul cavo coassiale.",
                "## 28. Calcolatori", "### 28.21 Dipolo trappolato multibanda", "Le trappole e il balun con il ROS medio piu' basso.",
                "### 28.5 Yagi", "Guadagno, rapporto avanti indietro e lunghezza del boom.",
            }, "Manuale d'uso");
            rm.AggiungiFunzione("calc", "trapmulti", "Dipolo trappolato multibanda (2-5 bande)", "trappole, balun, bande", "Calcolatori › Dipoli");
            rm.AggiungiTraduzioni(new[] { new KeyValuePair<string, string>("Trappola", "Trap"), new KeyValuePair<string, string>("Dipolo trappolato multibanda (2-5 bande)", "Multiband trap dipole (2-5 bands)") });
            Func<string, string> primo = q => { var r = rm.Cerca(q); return r.Count == 0 ? "-" : r[0].V.Chiave; };
            string a = primo("swr balun dipolo"), b = primo("trappole"), c = primo("front to back"), d = primo("multiband trap dipole"), e = primo("guadagno");
            l.Add(Tuple.Create("Ricerca nel manuale: sinonimi, radici, inglese", a == "trapmulti" || a == "28.21 Dipolo trappolato multibanda",
                "swr balun dipolo -> " + a + "; trappole -> " + b + "; front to back -> " + c + "; multiband trap dipole -> " + d + "; guadagno -> " + e));
            bool ok2 = (b == "trapmulti" || b.StartsWith("28.21")) && c == "28.5 Yagi" && (d == "trapmulti" || d.StartsWith("28.21")) && e == "28.5 Yagi";
            l.Add(Tuple.Create("Ricerca nel manuale: risultati attesi", ok2, "trappole " + b + ", front to back " + c + ", multiband trap dipole " + d + ", guadagno " + e));
            try
            {
                var vera = new RicercaManuale();
                string[] nomi = { "Manuale.md", "Calcolo.md", "Citazioni.md" };
                for (int i = 0; i < 3; i++)
                {
                    string f = System.IO.Path.Combine(cartellaManuale, nomi[i]);
                    if (System.IO.File.Exists(f)) vera.AggiungiDocumento(i, System.IO.File.ReadAllLines(f), nomi[i]);
                }
                var sw = System.Diagnostics.Stopwatch.StartNew();
                var r = vera.Cerca("swr balun dipolo trappolato");
                double ms = sw.Elapsed.TotalMilliseconds;
                bool ok = vera.Numero > 100 && r.Count > 0 && r.Take(5).Any(x => x.V.Chiave.Contains("trappolato multibanda"));
                l.Add(Tuple.Create("Ricerca nel manuale vero", ok, vera.Numero + " paragrafi; primo: " + (r.Count > 0 ? r[0].V.Percorso : "-") + "; " + ms.ToString("0.0", CultureInfo.InvariantCulture) + " ms"));
            }
            catch (Exception ex) { l.Add(Tuple.Create("Ricerca nel manuale vero", false, ex.Message)); }
            return l;
        }
    }
}
