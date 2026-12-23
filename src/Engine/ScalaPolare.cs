// YA-NEC 1.12.0 - scale dei diagrammi polari (bozzetto approvato da IC8TEM il 22/12/2026: «le varie tipologie di diagramma devono essere
// utilizzabili tutte, quindi vanno nelle opzioni, ed aggiunte» → «bozzetto approvato»). Una sola regola per i Diagrammi, la Scheda PDF e le
// immagini: dal guadagno in dBi al raggio (0 = centro, 1 = cerchio esterno), gli anelli con le loro scritte e la riga sotto il diagramma.
//   0 ARRL logaritmica, dB rispetto al massimo (0,89 ogni 2 dB, ARRL Antenna Book) - quella di sempre, resta la predefinita
//   1 lineare in dB rispetto al massimo, 40 / 30 / 20 dB al centro
//   2 dBi assoluti, logaritmica come in 4nec2: anello esterno = massimo arrotondato al dB intero sopra, scritte in dBi
//   3 dBi assoluti, lineare: come la 1 ma con le scritte in dBi
//   4 campo E/Emax (lineare in ampiezza), 5 potenza P/Pmax (lineare in potenza)
using System;
using System.Collections.Generic;
using System.Globalization;

namespace YaNec.Engine
{
    public static class ScalaPolare
    {
        public const int Arrl = 0, LinDb = 1, DbiLog = 2, DbiLin = 3, Campo = 4, Potenza = 5;

        /// <summary>Le voci della scelta «Scala» (stesso ordine dei codici, con le tre ampiezze della lineare in dB).</summary>
        public static readonly string[] Voci = { "Logaritmica ARRL", "Lineare in dB", "Lineare in dB (30 dB)", "Lineare in dB (20 dB)", "dBi assoluti, logaritmica (come 4nec2)", "dBi assoluti, lineare", "Campo E/Emax", "Potenza P/Pmax" };

        /// <summary>Dalla voce scelta (0-7) al tipo di scala e all'ampiezza in dB della lineare.</summary>
        public static void DaVoce(int voce, out int tipo, out double ampiezza)
        {
            ampiezza = 40;
            switch (voce)
            {
                case 1: tipo = LinDb; break;
                case 2: tipo = LinDb; ampiezza = 30; break;
                case 3: tipo = LinDb; ampiezza = 20; break;
                case 4: tipo = DbiLog; break;
                case 5: tipo = DbiLin; break;
                case 6: tipo = Campo; break;
                case 7: tipo = Potenza; break;
                default: tipo = Arrl; break;
            }
        }

        public static bool Assoluta(int tipo) { return tipo == DbiLog || tipo == DbiLin; }

        /// <summary>Valore dell'anello esterno: il massimo per le scale relative, il massimo arrotondato al dB intero sopra per quelle in dBi.</summary>
        public static double Esterno(int tipo, double gmax)
        {
            if (Assoluta(tipo)) return Math.Ceiling(gmax - 1e-9);
            return gmax;
        }

        /// <summary>Raggio relativo (0..1) del guadagno g (dBi) con il massimo gmax.</summary>
        public static double Rho(int tipo, double g, double gmax, double ampiezza)
        {
            double d = Esterno(tipo, gmax) - g;
            if (d < 0) d = 0;
            switch (tipo)
            {
                case LinDb:
                case DbiLin: return Math.Max(0, 1 - d / Math.Max(1, ampiezza));
                case Campo: return Math.Pow(10, -d / 20);
                case Potenza: return Math.Pow(10, -d / 10);
                default: return Math.Pow(0.89, d / 2.0);
            }
        }

        /// <summary>Anelli: attenuazione dal cerchio esterno (dB) e scritta.</summary>
        public static List<KeyValuePair<double, string>> Anelli(int tipo, double gmax, double ampiezza)
        {
            List<KeyValuePair<double, string>> l = new List<KeyValuePair<double, string>>();
            CultureInfo cc = CultureInfo.CurrentCulture;
            double est = Esterno(tipo, gmax);
            switch (tipo)
            {
                case Campo:
                    foreach (double v in new[] { 1.0, 0.8, 0.6, 0.4, 0.2 }) l.Add(new KeyValuePair<double, string>(-20 * Math.Log10(v), v.ToString("0.0", cc)));
                    break;
                case Potenza:
                    foreach (double v in new[] { 1.0, 0.75, 0.5, 0.25 }) l.Add(new KeyValuePair<double, string>(-10 * Math.Log10(v), v.ToString("0.##", cc)));
                    break;
                case LinDb:
                case DbiLin:
                    for (double d = 0; d < ampiezza - 1e-9; d += 10)
                        l.Add(new KeyValuePair<double, string>(d, tipo == DbiLin ? (est - d).ToString("0", cc) : (d == 0 ? "0" : "-" + d.ToString("0", cc))));
                    break;
                default:
                    foreach (double d in new double[] { 0, 3, 6, 10, 20, 30 })
                        l.Add(new KeyValuePair<double, string>(d, tipo == DbiLog ? (est - d).ToString("0", cc) : (d == 0 ? "0" : "-" + d.ToString("0", cc))));
                    break;
            }
            return l;
        }

        /// <summary>Riga sotto il diagramma (testo italiano, tradotto da chi la mostra).</summary>
        public static string Descrizione(int tipo, double ampiezza, out string arg)
        {
            arg = ampiezza.ToString("0", CultureInfo.InvariantCulture);
            switch (tipo)
            {
                case LinDb: return "scala lineare in dB ({0} dB)";
                case DbiLog: return "scala log, dBi assoluti (come 4nec2)";
                case DbiLin: return "scala lineare, dBi assoluti ({0} dB)";
                case Campo: return "campo E/Emax, lineare in ampiezza";
                case Potenza: return "potenza P/Pmax, lineare";
                default: return "scala log ARRL, dB rispetto al massimo";
            }
        }

        /// <summary>Prove per l'autotest: punti noti di ogni scala.</summary>
        public static List<Tuple<string, bool, string>> Prove()
        {
            List<Tuple<string, bool, string>> r = new List<Tuple<string, bool, string>>();
            double g = 14.3;
            bool arrl = Math.Abs(Rho(Arrl, g, g, 40) - 1) < 1e-12 && Math.Abs(Rho(Arrl, g - 2, g, 40) - 0.89) < 1e-12;
            bool lin = Math.Abs(Rho(LinDb, g - 10, g, 40) - 0.75) < 1e-12 && Math.Abs(Rho(LinDb, g - 10, g, 20) - 0.5) < 1e-12;
            bool dbi = Esterno(DbiLog, g) == 15 && Math.Abs(Rho(DbiLog, 13, g, 40) - 0.89) < 1e-12 && Anelli(DbiLin, g, 40)[1].Value == "5";
            bool campo = Math.Abs(Rho(Campo, g - 6.0206, g, 40) - 0.5) < 1e-4 && Math.Abs(Rho(Potenza, g - 3.0103, g, 40) - 0.5) < 1e-4;
            r.Add(Tuple.Create("Scale dei diagrammi", arrl && lin && dbi && campo,
                "ARRL 0,89 ogni 2 dB " + (arrl ? "si" : "NO") + "; lineare 40/20 dB " + (lin ? "si" : "NO") + "; dBi assoluti (esterno 15 dBi per 14,3) " + (dbi ? "si" : "NO") + "; campo 0,5 a -6 dB e potenza 0,5 a -3 dB " + (campo ? "si" : "NO")));
            return r;
        }
    }
}
