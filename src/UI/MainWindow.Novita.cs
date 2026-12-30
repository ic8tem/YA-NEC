// YA-NEC 1.13.0 - segnalazioni di Andrea IU4XCX girate da IC8TEM il 30/12/2026:
//  - «sarebbe carino avere un dettagliato changelog quando il sw effettua l'autoaggiornamento»: al primo avvio di una versione nuova
//    si mostrano le note delle versioni installate (le stesse della pagina delle versioni su GitHub). Le note vengono da
//    data/aggiornamenti/novita.md, scritto dall'aggiornamento automatico prima del riavvio; se manca (aggiornamento da winget, Homebrew,
//    pacchetto) si leggono da GitHub. Senza rete non si mostra niente.
//  - «sarebbe carino avere una "recent" degli ultimi file aperti»: pulsante «Recenti ▾» accanto ad «Apri modello...», ultimi 10 file
//    aperti o salvati, salvati in config.ini (chiave recenti, percorsi separati da |).
using System;
using System.Collections.Generic;
using System.IO;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;

namespace YaNec
{
    public partial class MainWindow
    {
        public const int MaxRecenti = 10;

        // ---------------------------------------------------------------- file recenti
        List<string> Recenti()
        {
            List<string> l = new List<string>();
            foreach (string p in (cfg.Get("recenti", "") ?? "").Split('|'))
                if (p.Trim().Length > 0 && !l.Exists(x => string.Equals(x, p.Trim(), StringComparison.OrdinalIgnoreCase))) l.Add(p.Trim());
            return l;
        }

        /// <summary>Mette il file in cima all'elenco dei recenti (non gli esempi del programma ne' le copie dell'aggiornamento).</summary>
        void AggiungiRecente(string path)
        {
            try
            {
                if (string.IsNullOrEmpty(path) || ProveAutomatiche) return;
                string full = Path.GetFullPath(path);
                if (full.StartsWith(Path.GetFullPath(AppPaths.ModelsDir), StringComparison.OrdinalIgnoreCase)) return;
                if (full.StartsWith(Path.GetFullPath(Path.Combine(AppPaths.DataDir, "aggiornamenti")), StringComparison.OrdinalIgnoreCase)) return;
                List<string> l = Recenti();
                l.RemoveAll(x => string.Equals(x, full, StringComparison.OrdinalIgnoreCase));
                l.Insert(0, full);
                if (l.Count > MaxRecenti) l.RemoveRange(MaxRecenti, l.Count - MaxRecenti);
                cfg.Set("recenti", string.Join("|", l));
            }
            catch (Exception ex) { Registro.Scrivi("ERRORE", "file recenti: " + ex.Message); }
        }

        void RiempiRecenti(MenuFlyout fl)
        {
            fl.Items.Clear();
            List<string> l = Recenti();
            if (l.Count == 0) { fl.Items.Add(new MenuItem { Header = Lang.T("Nessun file recente"), IsEnabled = false }); return; }
            int n = 0;
            foreach (string p in l)
            {
                string path = p;
                bool c = File.Exists(path);
                n++;
                // "_" nei menu e' il tasto di scelta rapida: si raddoppia, altrimenti delta_loop.nec diventa deltaloop.nec
                MenuItem mi = new MenuItem { Header = ((n < 10 ? n + "  " : "") + Path.GetFileName(path)).Replace("_", "__") + (c ? "" : "  (" + Lang.T("non trovato") + ")"), IsEnabled = c };
                ToolTip.SetTip(mi, path);
                mi.Click += async (s2, e2) =>
                {
                    if (!await ChiediSeNonSalvato("Cosa faccio prima di aprire il file?", "apri")) return;
                    EsempiVuoto();
                    LoadModelFile(path);
                };
                fl.Items.Add(mi);
            }
            fl.Items.Add(new Separator());
            MenuItem sv = new MenuItem { Header = Lang.T("Svuota l'elenco") };
            sv.Click += (s2, e2) => { cfg.Set("recenti", ""); Registro.Scrivi("AZIONE", "file recenti: elenco svuotato"); };
            fl.Items.Add(sv);
        }

        Button PulsanteRecenti()
        {
            Button b = Btn("Recenti ▾", false);
            ToolTip.SetTip(b, "Gli ultimi file aperti o salvati: un clic riapre il file.");
            MenuFlyout fl = new MenuFlyout { Placement = PlacementMode.BottomEdgeAlignedLeft };
            // il menu si riempie subito e a ogni clic: un MenuFlyout vuoto non si apre (prova del 30/12/2026 sull'anteprima)
            RiempiRecenti(fl);
            b.Click += (s, e) => RiempiRecenti(fl);
            b.Flyout = fl;
            return b;
        }

        // ---------------------------------------------------------------- novita' dopo l'aggiornamento
        /// <summary>Al primo avvio di una versione nuova mostra le note delle versioni tra quella di prima e questa.</summary>
        async void MostraNovitaSeAggiornato(string agg)
        {
            try
            {
                string prima = cfg.Get("versione_avviata", "") ?? "";
                // la prima volta (aggiornamento fatto da una versione che non segnava la chiave) la versione di prima e' in applicato.txt
                if (prima.Length == 0 && agg != null)
                {
                    Match m = Regex.Match(agg, @"aggiornato da (\S+) a ");
                    if (m.Success) prima = m.Groups[1].Value;
                }
                cfg.Set("versione_avviata", AppPaths.Version);
                Version vp = Aggiornamento.Ver(prima), va = Aggiornamento.Ver(AppPaths.Version);
                if (vp == null || va == null || vp >= va || ProveAutomatiche) return;
                if (cfg.Get("novita_dopo_aggiornamento", "1") == "0") return;
                string note = null;
                string f = Path.Combine(AppPaths.DataDir, "aggiornamenti", "novita.md");
                if (File.Exists(f))
                {
                    string[] r = File.ReadAllText(f).Split('\n', 2);
                    if (r.Length == 2 && Aggiornamento.Ver(r[0]) == va) note = r[1];
                    try { File.Delete(f); } catch { }
                }
                if (note == null) note = await NoteDaGitHub(va.ToString());
                if (string.IsNullOrWhiteSpace(note)) { Registro.Scrivi("AGGIORNAMENTO", "novita' della " + va + ": note non disponibili"); return; }
                string testo = SezioniNovita(note, vp, va);
                if (testo.Length == 0) return;
                Registro.Scrivi("AGGIORNAMENTO", "novita' mostrate: dalla " + vp + " alla " + va);
                await FinestraNovita(vp.ToString(), va.ToString(), testo);
            }
            catch (Exception ex) { Registro.Scrivi("ERRORE", "novita' dopo l'aggiornamento: " + ex.Message); }
        }

        static async Task<string> NoteDaGitHub(string ver)
        {
            try
            {
                using (HttpClient http = new HttpClient { Timeout = TimeSpan.FromSeconds(20) })
                {
                    http.DefaultRequestHeaders.UserAgent.ParseAdd(AppPaths.AppName + "/" + AppPaths.Version);
                    http.DefaultRequestHeaders.Accept.ParseAdd("application/vnd.github+json");
                    string json = await http.GetStringAsync("https://api.github.com/repos/" + Aggiornamento.Repository + "/releases/tags/v" + ver);
                    using (JsonDocument d = JsonDocument.Parse(json))
                        return d.RootElement.TryGetProperty("body", out JsonElement b) && b.ValueKind == JsonValueKind.String ? b.GetString() : null;
                }
            }
            catch (Exception ex) { Registro.Scrivi("AGGIORNAMENTO", "note della " + ver + " da GitHub non lette: " + ex.Message); return null; }
        }

        /// <summary>Dalle note della release tiene le sezioni «Novità della x.y.z» con prima &lt; x.y.z &lt;= adesso (al massimo 8),
        /// in testo semplice: titoli, punti elenco, senza ** e `.</summary>
        public static string SezioniNovita(string md, Version prima, Version adesso)
        {
            StringBuilder sb = new StringBuilder();
            bool dentro = false; int sezioni = 0;
            Regex titolo = new Regex(@"^\*\*Novit\S*\s+della\s+(\d+(?:\.\d+)+)\*\*", RegexOptions.IgnoreCase);
            foreach (string r0 in md.Replace("\r", "").Split('\n'))
            {
                string r = r0.TrimEnd();
                Match m = titolo.Match(r);
                if (m.Success)
                {
                    Version v = Aggiornamento.Ver(m.Groups[1].Value);
                    dentro = v != null && v > prima && v <= adesso && sezioni < 8;
                    if (dentro) { if (sb.Length > 0) sb.Append('\n'); sb.Append("■ ").Append(Lang.F("Novità della {0}", m.Groups[1].Value)).Append('\n'); sezioni++; }
                    continue;
                }
                if (r.StartsWith("**") || r.StartsWith("|") || r.StartsWith("#") || r.StartsWith("---")) { dentro = false; continue; }
                if (!dentro || r.Trim().Length == 0) continue;
                string t = r.Replace("**", "").Replace("`", "").Replace("*", "");
                if (t.TrimStart().StartsWith("- ")) t = "   • " + t.TrimStart().Substring(2);
                sb.Append(t).Append('\n');
            }
            return sb.ToString().TrimEnd();
        }

        async Task FinestraNovita(string prima, string adesso, string testo)
        {
            Window w = new Window
            {
                Title = Lang.F("Novità di YA-NEC {0}", adesso), Width = 720, Height = 560, MinWidth = 420, MinHeight = 300,
                WindowStartupLocation = WindowStartupLocation.CenterOwner, Background = Pal.B(Pal.Panel), ShowInTaskbar = false, Icon = Icon
            };
            DockPanel root = new DockPanel();
            StackPanel testa = new StackPanel { Margin = new Thickness(20, 18, 20, 8) };
            testa.Children.Add(new TextBlock { Text = Lang.F("YA-NEC è aggiornato: dalla {0} alla {1}", prima, adesso), FontSize = 17, FontWeight = FontWeight.Bold, Foreground = Pal.B(Pal.Fore), TextWrapping = TextWrapping.Wrap });
            testa.Children.Add(new TextBlock { Text = Lang.T("Ecco che cosa cambia (note della pagina delle versioni su GitHub, in italiano):"), FontSize = 13, Foreground = Pal.B(Pal.Muted), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 4, 0, 0) });
            DockPanel.SetDock(testa, Dock.Top);
            root.Children.Add(testa);
            CheckBox ck = new CheckBox { Content = "Mostra le novità dopo ogni aggiornamento", IsChecked = cfg.Get("novita_dopo_aggiornamento", "1") != "0", VerticalAlignment = VerticalAlignment.Center };
            ck.IsCheckedChanged += (s, e) => cfg.Set("novita_dopo_aggiornamento", ck.IsChecked == true ? "1" : "0");
            Button bGh = Btn("Tutte le versioni su GitHub", false);
            bGh.Click += (s, e) => AboutWindow.OpenUrl("https://github.com/" + Aggiornamento.Repository + "/releases");
            Button bOk = Btn("Chiudi", true);
            bOk.MinWidth = 90;
            bOk.Click += (s, e) => w.Close();
            DockPanel barra = new DockPanel { LastChildFill = false };
            barra.Children.Add(ck);
            StackPanel dx = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10, Children = { bGh, bOk } };
            DockPanel.SetDock(dx, Dock.Right);
            barra.Children.Add(dx);
            Border b = new Border { Background = Pal.B(Pal.Panel2), BorderBrush = Pal.B(Pal.Border), BorderThickness = new Thickness(0, 1, 0, 0), Padding = new Thickness(16, 10), Child = barra };
            DockPanel.SetDock(b, Dock.Bottom);
            root.Children.Add(b);
            SelectableTextBlock corpo = new SelectableTextBlock { Text = testo, FontSize = 13.5, Foreground = Pal.B(Pal.Fore), TextWrapping = TextWrapping.Wrap, LineHeight = 20 };
            root.Children.Add(new ScrollViewer { Content = corpo, Margin = new Thickness(20, 4, 12, 12), Padding = new Thickness(0, 0, 8, 0) });
            w.Content = root;
            w.KeyDown += (s, e) => { if (e.Key == Avalonia.Input.Key.Escape || e.Key == Avalonia.Input.Key.Enter) w.Close(); };
            await w.ShowDialog(this);
        }
    }
}
