// YA-NEC: «Esporta per YA-PROP» (richiesta di IC8TEM del 23/12/2026). Un file solo con il diagramma intero dell'antenna alla frequenza calcolata:
// tutte le direzioni e tutte le elevazioni, anche sotto l'orizzonte, con le due polarizzazioni e la fase. E' il campo diretto delle correnti
// (senza l'immagine nel suolo): il suolo e il terreno li aggiunge YA-PROP, che cosi' puo' puntare l'antenna, tenerla fissa o cambiarne il posto.
using System;
using System.Globalization;
using System.Numerics;
using System.Text;

namespace YaNec.Engine
{
    public static class EsportaYaProp
    {
        public const int PassoAz = 5, PassoEl = 2;

        /// <summary>
        /// Testo del file. Azimut relativo al massimo dell'antenna (0 = avanti, orario visto dall'alto). Campo normalizzato: |theta|^2 + |phi|^2 = guadagno
        /// lineare di potenza. Fase riferita al centro dell'antenna, alto altezzaM; suolo = false se il modello e' in spazio libero (l'altezza la mette YA-PROP).
        /// </summary>
        public static string Crea(Nec2Engine eng, string titolo, double fMHz, double phiMax, double altezzaM, bool suolo)
        {
            CultureInfo ci = CultureInfo.InvariantCulture;
            double kk = 2 * Math.PI * fMHz / 299.792458, r = Math.Sqrt(eng.GainConstant);
            StringBuilder sb = new StringBuilder();
            sb.Append("# YA-NEC per YA-PROP 1\n");
            sb.Append("# antenna: ").Append((titolo ?? "").Replace('\r', ' ').Replace('\n', ' ').Trim()).Append('\n');
            sb.Append("# MHz: ").Append(fMHz.ToString("0.######", ci)).Append('\n');
            sb.Append("# altezza_m: ").Append(altezzaM.ToString("0.###", ci)).Append('\n');
            sb.Append("# suolo: ").Append(suolo ? "si" : "no").Append('\n');
            sb.Append("azimut;elevazione;theta_re;theta_im;phi_re;phi_im\n");
            for (int az = 0; az < 360; az += PassoAz)
                for (int el = -90; el <= 90; el += PassoEl)
                {
                    Complex t, p;
                    // nel NEC phi gira in senso antiorario visto dall'alto, l'azimut in senso orario
                    eng.FfldDiretto((90 - el) * Math.PI / 180, (phiMax - az) * Math.PI / 180, out t, out p);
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
