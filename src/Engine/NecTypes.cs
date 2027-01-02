// YA-NEC - tipi del modello NEC2 (schede, sorgenti, carichi, terreno)
// Motore derivato da nec2c di Neoklis Kyriazis 5B4AZ (traduzione in C del NEC2 di LLNL), GPL-3.0.
using System;
using System.Collections.Generic;
using System.Numerics;

namespace YaNec.Engine
{
    public class NecException : Exception
    {
        public NecException(string m) : base(m) { }
    }

    /// <summary>Scheda di geometria (GW, GA, GH, GM, GR, GS, GX, GC...) come letta dal file.</summary>
    public class GeomCard
    {
        public string Id = "GW";
        public int I1, I2;
        public double F1, F2, F3, F4, F5, F6, F7;
        // scheda GC che segue un GW con raggio 0 (filo rastremato)
        public bool HasGc;
        public double GcRdel = 1, GcRad1, GcRad2;
        // testo originale dei campi (puo' contenere variabili ed espressioni SY): I1, I2, F1..F7 e per GC rdel, rad1, rad2
        public string[] Src;
        public string[] GcSrc;

        // 1.15.0 (correzione): la copia ha i suoi testi. Prima Src e GcSrc erano condivisi con l'originale, e il test AGT (che raddoppia i
        // segmenti su una copia, e parte da solo all'apertura degli Avvisi) riscriveva il numero dei segmenti anche nel modello aperto
        public GeomCard Clone()
        {
            GeomCard c = (GeomCard)MemberwiseClone();
            if (Src != null) c.Src = (string[])Src.Clone();
            if (GcSrc != null) c.GcSrc = (string[])GcSrc.Clone();
            return c;
        }
    }

    /// <summary>Scheda di controllo (EX, LD, FR, GN, RP, EK, KH, ...).</summary>
    public class ControlCard
    {
        public string Id = "";
        public int I1, I2, I3, I4;
        public double F1, F2, F3, F4, F5, F6;
        /// <summary>1.11.4: i campi come scritti nel file (anche espressioni con le variabili SY), dal primo intero in poi.</summary>
        public string[] Src;
        public ControlCard Clone() { return (ControlCard)MemberwiseClone(); }
    }

    public enum GroundKind { FreeSpace = 0, Perfect = 1, Real = 2 }

    public class GroundSpec
    {
        public GroundKind Kind = GroundKind.FreeSpace;
        public double Epsr = 13;        // costante dielettrica relativa
        public double Sigma = 0.005;    // conducibilita' S/m
        public bool Sommerfeld;         // true = GN 2 (Sommerfeld/Norton), false = GN 0 (coefficiente di riflessione)
        public bool MiniNec;            // GN 3 di 4nec2 ("MiniNec ground"): correnti e impedenza su terreno perfetto, campo lontano con er e sigma
        // 0.4.30 (proposta da cocoaNEC 3 accettata da IC8TEM il 14/11/2026 22:33): schermo di radiali del NEC-2 (GN con NRADL), solo con
        // il terreno a coefficiente di riflessione (GN 0): numero di radiali, lunghezza (m) e raggio dei fili (m) dello schermo
        public int Nradl;
        public double SchermoL, SchermoR;
        public string Name = "";
        /// <summary>0.5.0: solaio in calcestruzzo (0 no, 1 VHF-UHF ITU-R P.2040, 2 HF Perotoni): er e sigma si ricalcolano a ogni frequenza (Engine/TerreniEdifici.cs).</summary>
        public int Calcestruzzo;
        public GroundSpec Clone() { return (GroundSpec)MemberwiseClone(); }
    }

    /// <summary>Carico LD: tipo 0 RLC serie, 1 RLC parallelo, 2 serie per metro, 3 parallelo per metro, 4 impedenza, 5 conducibilita' del filo.</summary>
    public class LoadSpec
    {
        public int Type, Tag, From, To;
        public double F1, F2, F3;
        public bool DaIsolante;   // 1.5.6: LD 2 nato dal LD 7 (filo isolato): non e' una bobina, la Struttura 3D non lo disegna
        /// <summary>1.6.0: impedenza in funzione della frequenza (MHz) per i carichi LD 4 ricavati da stub a una porta e carichi di Laplace
        /// importati da EZNEC: il motore la valuta a ogni frequenza al posto di F1 + jF2. Solo nel calcolo, non si scrive nel file.</summary>
        public Func<double, Complex> Zf;
        /// <summary>1.11.4: F1..F3 come scritti nel file quando c'e' un'espressione con le variabili SY, altrimenti null.</summary>
        public string[] Src;
        public LoadSpec Clone() { return (LoadSpec)MemberwiseClone(); }
    }

    /// <summary>Sorgente di tensione EX 0 sul segmento Seg (1 = primo) dei segmenti con il tag Tag.</summary>
    /// <summary>Linea di trasmissione (TL) o rete a due porte (NT) tra due segmenti.
    /// TL: F1 = Z0 (negativa = linea incrociata), F2 = lunghezza in m (0 = distanza tra i centri dei segmenti),
    /// F3+jF4 e F5+jF6 = ammettenze in parallelo alle due estremita' (S). NT: F1..F6 = Y11, Y12, Y22 (parti reali e immaginarie).</summary>
    public class NetworkSpec
    {
        public bool IsTl = true;
        public int Tag1, Seg1, Tag2, Seg2;
        public double F1, F2, F3, F4, F5, F6;
        /// <summary>1.11.4: F1..F6 come scritti nel file quando c'e' un'espressione con le variabili SY (TL 1 1 5 1 75 LCAVO/VF), altrimenti null:
        /// si ricalcolano con le variabili e si riscrivono cosi' nel file.</summary>
        public string[] Src;
        public NetworkSpec Clone() { return (NetworkSpec)MemberwiseClone(); }
    }

    public class SourceSpec
    {
        public int Tag, Seg;
        public Complex V = Complex.One;
        public bool Qds;     // EX 5: sorgente di tensione a discontinuita' di pendenza della corrente (qdsrc di NEC-2), dalla 0.4.2
        /// <summary>1.5 (prova .weq di IC8TEM, 18/11/2026): sorgente accesa solo alle frequenze per cui la condizione e' vera (formule «mark out»
        /// di AutoEZ, es. =IF(AND(Freq>=14, Freq<=14.35), "", "X")); null = sempre accesa. Una sorgente spenta e' filo continuo, come in EZNEC.</summary>
        public Func<double, bool> AttivaA;
        public string AttivaTesto;
        public bool Attiva(double fmhz) { try { return AttivaA == null || AttivaA(fmhz); } catch { return true; } }
        public SourceSpec Clone() { return (SourceSpec)MemberwiseClone(); }
    }

    /// <summary>Geometria a segmenti (coordinate in metri) dopo la connessione dei fili.</summary>
    public class SegmentGeometry
    {
        public int N;
        public double[] X1, Y1, Z1, X2, Y2, Z2, Bi;
        public int[] Tag, Icon1, Icon2;
        public int GroundFlag;   // I1 della scheda GE
        // simmetria dell'ultima scheda GX o GR (0.4.2): SymNop copie di SymNp segmenti; SymPiani = piani riflessi nell'ordine
        // dei bit della copia ("z", "y", "x" come reflc di nec2c), vuoto per la rotazione attorno a z. Il motore la usa solo
        // dopo averla verificata sui segmenti (Nec2Engine.Simmetria).
        public int SymNp, SymNop;
        public string SymPiani = "";
        // 1.5.9: superfici (patch SP/SM/SC) in metri: centro, versori tangenti t1 e t2, area (m2), segno (psalp: -1 sulle copie riflesse)
        public int M;
        public double[] PX, PY, PZ, T1X, T1Y, T1Z, T2X, T2Y, T2Z, PArea, PSalp;

        public double CenterX(int i) { return (X1[i] + X2[i]) / 2; }
        public double CenterY(int i) { return (Y1[i] + Y2[i]) / 2; }
        public double CenterZ(int i) { return (Z1[i] + Z2[i]) / 2; }
        public double Length(int i)
        {
            double dx = X2[i] - X1[i], dy = Y2[i] - Y1[i], dz = Z2[i] - Z1[i];
            return Math.Sqrt(dx * dx + dy * dy + dz * dz);
        }

        /// <summary>Numero del segmento (1 = primo) dell'mx-esimo segmento con tag itag; itag 0 = segmento mx assoluto.</summary>
        public int SegNo(int itagi, int mx)
        {
            if (mx <= 0)
                throw new NecException("Il numero del segmento nel gruppo dello stesso tag non puo' essere zero.");
            if (itagi == 0) return mx;
            int icnt = 0;
            for (int i = 0; i < N; i++)
            {
                if (Tag[i] != itagi) continue;
                icnt++;
                if (icnt == mx) return i + 1;
            }
            throw new NecException("Nessun segmento con tag " + itagi + " e posizione " + mx + ".");
        }

        public int CountTag(int tag)
        {
            int c = 0;
            for (int i = 0; i < N; i++) if (Tag[i] == tag) c++;
            return c;
        }
    }
}
