// YA-NEC 1.10.4 - Casella «Cerca nel manuale» nella barra del titolo (bozzetto approvato da IC8TEM il 04/12/2026 00:15:
// «Sì tutti, compila e pubblica»): Ctrl+F da ogni linguetta, risultati mentre si scrive, Invio apre il primo, frecce per scegliere,
// Esc chiude; il clic apre il documento al paragrafo e lo evidenzia. Le funzioni (calcolatori, linguette) stanno in cima con «Vai alla funzione».
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using YaNec.Engine;


namespace YaNec
{
    public partial class MainWindow
    {
        RicercaManuale ricerca;
        TextBox casellaRicerca;
        Popup popRicerca;
        bool tastoRicerca;

        /// <summary>L'indice si fa alla prima ricerca (dopo che le linguette sono pronte) e si rifa' quando cambia la lingua.</summary>
        internal RicercaManuale IndiceRicerca()
        {
            if (ricerca != null) return ricerca;
            var r = new RicercaManuale();
            var sw = System.Diagnostics.Stopwatch.StartNew();
            for (int d = 0; d < 3; d++)
                try { if (File.Exists(DocPath(d))) r.AggiungiDocumento(d, File.ReadAllLines(DocPath(d)), Lang.T(DocTitolo[d])); } catch { }
            if (fasCalc != null)
                foreach (string[] v in fasCalc.Indice)
                {
                    string fam = FamigliaDi(v[0]) ?? v[3];
                    string perc = Lang.T("Calcolatori") + (string.IsNullOrEmpty(fam) ? "" : " › " + Lang.T(fam));
                    r.AggiungiFunzione("calc", v[0], Lang.T(v[1]), Lang.T(v[2]), perc, v[1] + " " + v[2]);
                    // le varianti della voce (Dipoli: mezz'onda, V invertita, trappolato multibanda...): si aprono gia' scelte
                    if (simpleCalcs != null)
                        foreach (SimpleCalc sc in simpleCalcs.FindAll(c => c.Group == v[0] && !string.IsNullOrEmpty(c.Variant)))
                            r.AggiungiFunzione("calc", sc.Key, Lang.T(sc.Variant), Lang.T(sc.Title), perc + " › " + Lang.T(v[1]), sc.Variant + " " + sc.Title + " " + v[1]);
                }
            foreach (var t in tabs)
                if (t.Tag is string tag)
                    r.AggiungiFunzione("tab", tag, Lang.T(tag), "", Lang.T("Linguetta"), tag);
            // parole dell'interfaccia in un'altra lingua -> italiano del manuale: la lingua scelta e l'inglese (sempre)
            try { if (Lang.Code != "it") r.AggiungiTraduzioni(Lang.Mappa); r.AggiungiTraduzioni(Lang.Inglese()); } catch { }
            Registro.Scrivi("CALCOLO", "ricerca nel manuale: indice di " + r.Numero + " voci in " + sw.ElapsedMilliseconds + " ms");
            ricerca = r;
            return r;
        }

        /// <summary>Apre un risultato: paragrafo del documento, citazione, calcolatore o linguetta.</summary>
        internal void ApriRisultato(RicercaManuale.Risultato r)
        {
            if (r == null) return;
            Registro.Scrivi("AZIONE", "ricerca nel manuale: apri " + r.V.Percorso);
            if (popRicerca != null) popRicerca.IsOpen = false;
            if (r.V.Doc >= 0) { ApriDocumento(r.V.Doc, r.V.Chiave); return; }
            if (r.V.Tipo == "calc") { ApriVoceCalc(r.V.Chiave); return; }
            for (int i = 0; i < tabs.Count; i++) if ((tabs[i].Tag as string) == r.V.Chiave) { SelectTab(i); break; }
        }

        /// <summary>Calcolatore o variante (come i rimandi tra calcolatori): linguetta, famiglia, voce, variante scelta.</summary>
        void ApriVoceCalc(string key)
        {
            SimpleCalc dest = simpleCalcs != null ? simpleCalcs.Find(c => c.Key == key) : null;
            string voce = dest != null && dest.Group != null ? dest.Group : key;
            calcVarianteVoluta = dest != null && dest.Group != null ? dest.Key : null;
            ritornoPer = null;
            calcPages.Remove(voce);
            for (int i = 0; i < tabs.Count; i++) if ((tabs[i].Tag as string) == "Calcolatori") { SelectTab(i); break; }
            if (fasCalc == null) return;
            bool gia = fasCalc.Current == voce;
            string fam = FamigliaDi(voce);
            if (fam != null) ApriFamigliaCalc(fam, voce); else fasCalc.Select(voce);
            if (gia) fasCalc.Select(voce);
        }

        /// <summary>Testo con le parole trovate in grassetto colorato.</summary>
        static void Evidenzia(InlineCollection ic, string testo, List<string> radici, IBrush normale, IBrush forte)
        {
            int i = 0;
            while (i < testo.Length)
            {
                int j = i;
                bool lettera = char.IsLetterOrDigit(testo[i]);
                while (j < testo.Length && char.IsLetterOrDigit(testo[j]) == lettera) j++;
                string pezzo = testo.Substring(i, j - i);
                string n = lettera ? RicercaManuale.Normalizza(pezzo) : "";
                bool trovata = lettera && radici.Any(x => x.Length >= 2 && (n.StartsWith(x, StringComparison.Ordinal) || (x.Length >= 4 && RicercaManuale.Radice(n) == x)));
                ic.Add(new Run(pezzo) { Foreground = trovata ? forte : normale, FontWeight = trovata ? FontWeight.Bold : FontWeight.Normal });
                i = j;
            }
        }

        /// <summary>Una riga di risultato: percorso (o «Vai alla funzione»), titolo, frammento con le parole evidenziate.</summary>
        internal Control RigaRisultato(RicercaManuale.Risultato r, bool scelta)
        {
            StackPanel sp = new StackPanel { Spacing = 1 };
            bool funz = r.V.Doc < 0;
            TextBlock per = new TextBlock { FontSize = 11.5, TextTrimming = TextTrimming.CharacterEllipsis, Foreground = Pal.B(funz ? Pal.Accent : Pal.Muted) };
            Lang.NonTradurre(per);   // prima del testo: i titoli del manuale restano come sono
            per.Text = funz ? "➜ " + Lang.T("Vai alla funzione") + " · " + r.V.Percorso : r.V.Percorso;
            sp.Children.Add(per);
            TextBlock tit = new TextBlock { FontSize = 13.5, FontWeight = FontWeight.SemiBold, TextWrapping = TextWrapping.Wrap, Inlines = new InlineCollection() };
            Evidenzia(tit.Inlines, r.V.Titolo, r.Parole, Pal.B(Pal.Fore), Pal.B(Pal.Accent));
            Lang.NonTradurre(tit);
            sp.Children.Add(tit);
            if (!string.IsNullOrWhiteSpace(r.Frammento))
            {
                TextBlock fr = new TextBlock { FontSize = 12, TextWrapping = TextWrapping.Wrap, MaxHeight = 34, Inlines = new InlineCollection() };
                Evidenzia(fr.Inlines, r.Frammento, r.Parole, Pal.B(Pal.Muted), Pal.B(Pal.Fore));
                Lang.NonTradurre(fr);
                sp.Children.Add(fr);
            }
            Border b = new Border
            {
                Child = sp, Padding = new Thickness(10, 5), CornerRadius = new CornerRadius(6), Cursor = new Cursor(StandardCursorType.Hand),
                Background = scelta ? Pal.B(Pal.A(50, Pal.Accent)) : Brushes.Transparent
            };
            b.PointerPressed += (s, e) => ApriRisultato(r);
            return b;
        }

        /// <summary>La casella nella barra del titolo con la tendina dei risultati.</summary>
        Control CasellaRicerca()
        {
            ricerca = null;   // lingua o colori cambiati: indice da rifare
            TextBox tb = new TextBox { Width = 250, Watermark = "🔍 " + Lang.T("Cerca nel manuale (Ctrl+F)"), VerticalAlignment = VerticalAlignment.Center, FontSize = 13, Padding = new Thickness(8, 3) };
            ToolTip.SetTip(tb, Lang.T("Cerca nel manuale d'uso, nel manuale di calcolo, nelle citazioni e tra le funzioni del programma. Parole in qualsiasi ordine, anche in inglese; Invio apre il primo risultato, le frecce scelgono, Esc chiude."));
            StackPanel lista = new StackPanel { Spacing = 1 };
            TextBlock piede = new TextBlock { FontSize = 11.5, Foreground = Pal.B(Pal.Muted), Margin = new Thickness(10, 4, 10, 2), TextWrapping = TextWrapping.Wrap };
            Popup pp = new Popup
            {
                PlacementTarget = tb, Placement = PlacementMode.BottomEdgeAlignedRight, IsLightDismissEnabled = true, VerticalOffset = 4,
                Child = new Border
                {
                    Width = 560, Background = Pal.B(Pal.Panel), BorderBrush = Pal.B(Pal.Accent), BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(8), Padding = new Thickness(4),
                    Child = new DockPanel { Children = { new Border { Child = piede, [DockPanel.DockProperty] = Dock.Bottom }, new ScrollViewer { MaxHeight = 520, Content = lista } } }
                }
            };
            List<RicercaManuale.Risultato> ris = new List<RicercaManuale.Risultato>();
            int scelto = 0;
            Action disegna = () =>
            {
                lista.Children.Clear();
                for (int i = 0; i < ris.Count; i++)
                {
                    // una riga sottile tra le funzioni e i paragrafi
                    if (i > 0 && ris[i - 1].V.Doc < 0 && ris[i].V.Doc >= 0)
                        lista.Children.Add(new Border { Height = 1, Background = Pal.B(Pal.Border), Margin = new Thickness(6, 3) });
                    lista.Children.Add(RigaRisultato(ris[i], i == scelto));
                }
            };
            Action cerca = () =>
            {
                string q = (tb.Text ?? "").Trim();
                if (q.Length < 2) { pp.IsOpen = false; return; }
                var sw = System.Diagnostics.Stopwatch.StartNew();
                var tutti = IndiceRicerca().Cerca(q, 40);
                // al massimo 4 funzioni in cima, poi i paragrafi in ordine di pertinenza
                ris = tutti.Where(x => x.V.Doc < 0).Take(4).Concat(tutti.Where(x => x.V.Doc >= 0).Take(25)).ToList();
                scelto = 0;
                piede.Text = ris.Count == 0 ? Lang.F("Nessun risultato per «{0}»", q)
                    : Lang.F("{0} risultati per «{1}»", ris.Count, q) + " · " + Lang.T("Invio apre, frecce scelgono, Esc chiude") + " · " + sw.ElapsedMilliseconds + " ms";
                disegna();
                pp.IsOpen = true;
            };
            DispatcherTimer attesa = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(180) };
            attesa.Tick += (s, e) => { attesa.Stop(); cerca(); };
            tb.TextChanged += (s, e) => { attesa.Stop(); attesa.Start(); };
            tb.AddHandler(KeyDownEvent, (s, e) =>
            {
                if (e.Key == Key.Enter) { attesa.Stop(); if (!pp.IsOpen) cerca(); if (ris.Count > 0) ApriRisultato(ris[Math.Min(scelto, ris.Count - 1)]); e.Handled = true; }
                else if (e.Key == Key.Down && ris.Count > 0) { scelto = Math.Min(ris.Count - 1, scelto + 1); disegna(); lista.Children.OfType<Border>().Where(x => x.Child != null).ElementAt(scelto).BringIntoView(); e.Handled = true; }
                else if (e.Key == Key.Up && ris.Count > 0) { scelto = Math.Max(0, scelto - 1); disegna(); lista.Children.OfType<Border>().Where(x => x.Child != null).ElementAt(scelto).BringIntoView(); e.Handled = true; }
                else if (e.Key == Key.Escape) { pp.IsOpen = false; e.Handled = true; }
            }, Avalonia.Interactivity.RoutingStrategies.Tunnel);
            tb.GotFocus += (s, e) => { if (ris.Count > 0 && (tb.Text ?? "").Trim().Length >= 2) pp.IsOpen = true; };
            casellaRicerca = tb;
            popRicerca = pp;
            if (!tastoRicerca)
            {
                tastoRicerca = true;
                AddHandler(KeyDownEvent, (s, e) =>
                {
                    if (e.Key == Key.F && e.KeyModifiers.HasFlag(KeyModifiers.Control) && casellaRicerca != null)
                    { casellaRicerca.Focus(); casellaRicerca.SelectAll(); e.Handled = true; }
                }, Avalonia.Interactivity.RoutingStrategies.Tunnel);
            }
            Grid g = new Grid { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 12, 0) };
            g.Children.Add(tb);
            g.Children.Add(pp);
            return g;
        }
    }
}
