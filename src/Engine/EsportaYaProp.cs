// YA-NEC: «Esporta per YA-PROP» (richiesta di IC8TEM del 23/12/2026). Un file solo con il diagramma intero dell'antenna alla frequenza calcolata:
// tutte le direzioni e tutte le elevazioni, anche sotto l'orizzonte, con le due polarizzazioni e la fase. E' il campo diretto delle correnti
// (senza l'immagine nel suolo): il suolo e il terreno li aggiunge YA-PROP, che cosi' puo' puntare l'antenna, tenerla fissa o cambiarne il posto.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Numerics;
using System.Text;
using System.Threading;

namespace YaNec.Engine
{
    public static class EsportaYaProp
    {
        public const int PassoAz = 5, PassoEl = 2;

        // bande di YA-PROP e frequenze a cui si calcolano (quelle delle sue previsioni)
        public static readonly string[] Bande = { "160m", "80m", "60m", "40m", "30m", "20m", "17m", "15m", "12m", "10m" };
        public static readonly double[] BandeMHz = { 1.84, 3.573, 5.357, 7.074, 10.136, 14.074, 18.1, 21.074, 24.915, 28.074 };

        /// <summary>Indice della banda, -1 se la frequenza e' lontana da tutte (stessa regola di YA-PROP).</summary>
        public static int Banda(double mhz)
        {
            int k = 0;
            for (int i = 1; i < BandeMHz.Length; i++) if (Math.Abs(Math.Log(mhz / BandeMHz[i])) < Math.Abs(Math.Log(mhz / BandeMHz[k]))) k = i;
            return Math.Abs(Math.Log(mhz / BandeMHz[k])) < 0.12 ? k : -1;
        }

        /// <summary>
        /// Lo stesso modello a un'altra frequenza (richiesta di IC8TEM del 23/12/2026: i lobi delle armoniche per le antenne multibanda). I segmenti
        /// che lassu' sarebbero piu' lunghi di lambda/10 si infittiscono; il modello aperto non cambia.
        /// </summary>
        public static RunResult Calcola(NecModel modello, double mhz, CancellationToken ct = default(CancellationToken))
        {
            NecModel m = modello.Clone();
            SegOptions o = new SegOptions { Giunzioni = false };
            List<SegIssue> l = SegCheck.Check(m, mhz, o).FindAll(i => i.Card >= 0 && i.NewN > 0);
            if (l.Exists(i => i.Problema == "segmento troppo lungo" && i.Fuori == "minimo"))
            {
                foreach (SegIssue i in l) i.Sel = true;
                NecModel fitto = SegCheck.Correct(m, mhz, o, l);
                fitto.Z0 = m.Z0; fitto.Leeson = m.Leeson; fitto.GiunzioniNec4 = m.GiunzioniNec4;
                m = fitto;
            }
            return Analysis.Run(m, m.BuildGeometry(), mhz, 5, ct);
        }

        /// <summary>
        /// Azimut zero del file, uguale per tutte le bande di un'antenna: il massimo del campo diretto fra 5 e 40 gradi di elevazione. Il massimo
        /// assoluto non serve: con un filo basso sta allo zenit e il suo azimut non vuol dire niente.
        /// </summary>
        public static double AzimutZero(RunResult r)
        {
            double meglio = -1, phi = r.PhiMax;
            for (int k = 0; k < 360; k += 2)
            {
                double p = 0;
                for (int el = 5; el <= 40; el += 5)
                {
                    Complex t, f; r.Engine.FfldDiretto((90 - el) * Math.PI / 180, (r.PhiMax + k) * Math.PI / 180, out t, out f);
                    p += t.Real * t.Real + t.Imaginary * t.Imaginary + f.Real * f.Real + f.Imaginary * f.Imaginary;
                }
                if (p > meglio * 1.001) { meglio = p; phi = r.PhiMax + k; }
            }
            return Analysis.Norm360(phi);
        }

        /// <summary>
        /// Testo del file. Azimut relativo a phiZero (vedi AzimutZero; orario visto dall'alto). Campo normalizzato: |theta|^2 + |phi|^2 = guadagno
        /// lineare di potenza. Fase riferita al centro dell'antenna, alto altezzaM; suolo = false se il modello e' in spazio libero (l'altezza la mette YA-PROP).
        /// </summary>
        public static string Crea(Nec2Engine eng, string titolo, double fMHz, double phiZero, double altezzaM, bool suolo, double ros = double.NaN)
        {
            CultureInfo ci = CultureInfo.InvariantCulture;
            double kk = 2 * Math.PI * fMHz / 299.792458, r = Math.Sqrt(eng.GainConstant);
            StringBuilder sb = new StringBuilder();
            sb.Append("# YA-NEC per YA-PROP 1\n");
            sb.Append("# antenna: ").Append((titolo ?? "").Replace('\r', ' ').Replace('\n', ' ').Trim()).Append('\n');
            sb.Append("# MHz: ").Append(fMHz.ToString("0.######", ci)).Append('\n');
            sb.Append("# altezza_m: ").Append(altezzaM.ToString("0.###", ci)).Append('\n');
            sb.Append("# suolo: ").Append(suolo ? "si" : "no").Append('\n');
            sb.Append("# phi_nec: ").Append(phiZero.ToString("0.#", ci)).Append('\n');
            if (!double.IsNaN(ros)) sb.Append("# ros: ").Append(Math.Min(999, ros).ToString("0.##", ci)).Append('\n');
            sb.Append("azimut;elevazione;theta_re;theta_im;phi_re;phi_im\n");
            for (int az = 0; az < 360; az += PassoAz)
                for (int el = -90; el <= 90; el += PassoEl)
                {
                    Complex t, p;
                    // nel NEC phi gira in senso antiorario visto dall'alto, l'azimut in senso orario
                    eng.FfldDiretto((90 - el) * Math.PI / 180, (phiZero - az) * Math.PI / 180, out t, out p);
                    Complex z = r * Complex.FromPolarCoordinates(1, -kk * altezzaM * Math.Sin(el * Math.PI / 180));
                    t *= z; p *= z;
                    sb.Append(az).Append(';').Append(el);
                    foreach (double v in new[] { t.Real, t.Imaginary, p.Real, p.Imaginary }) sb.Append(';').Append((Math.Abs(v) < 5e-6 ? 0 : v).ToString("0.#####", ci));
                    sb.Append('\n');
                }
            return sb.ToString();
        }
    }
}
