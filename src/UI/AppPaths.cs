// YA-NEC - cartelle del programma e impostazioni: tutto nella cartella "data" accanto al programma (niente AppData)
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;

namespace YaNec
{
    public static class AppPaths
    {
        public const string AppName = "YA-NEC";
        public const string Author = "a cura di Costantino IC8TEM";
        public static readonly string Version = ReadVersion();

        static string ReadVersion()
        {
            try
            {
                System.Reflection.AssemblyInformationalVersionAttribute a = (System.Reflection.AssemblyInformationalVersionAttribute)Attribute.GetCustomAttribute(
                    typeof(AppPaths).Assembly, typeof(System.Reflection.AssemblyInformationalVersionAttribute));
                string v = a != null ? a.InformationalVersion : typeof(AppPaths).Assembly.GetName().Version.ToString(3);
                int i = v.IndexOf('+');
                return i > 0 ? v.Substring(0, i) : v;
            }
            catch { return "0.0.0"; }
        }

        public static string Title { get { return AppName + " " + Version + " - " + Author; } }

        // cartella del programma (su Mac quella che contiene YA-NEC.app)
        public static string AppDir
        {
            get
            {
                string b = AppContext.BaseDirectory.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
                int i = b.IndexOf(".app" + Path.DirectorySeparatorChar + "Contents", StringComparison.OrdinalIgnoreCase);
                if (i > 0) return Path.GetDirectoryName(b.Substring(0, i + 4)) ?? b;
                return b;
            }
        }

        static string dataDir;
        public static string DataDir
        {
            get
            {
                if (dataDir != null) return dataDir;
                dataDir = Path.Combine(AppDir, "data");
                try { Directory.CreateDirectory(dataDir); } catch { }
                return dataDir;
            }
        }

        // 0.4.30 (IC8TEM 14/11/2026 23:14, "per questo applicativo non voglio dati in appdata"): i file temporanei vanno in data\tmp
        // accanto al programma, non in %TEMP% (che su Windows e' dentro AppData\Local)
        public static string TempDir
        {
            get
            {
                string d = Path.Combine(DataDir, "tmp");
                try { Directory.CreateDirectory(d); } catch { }
                return d;
            }
        }

        public static string ModelsDir
        {
            get
            {
                string d = Path.Combine(DataDir, "modelli");
                try { Directory.CreateDirectory(d); } catch { }
                return d;
            }
        }
    }

    // impostazioni chiave=valore in data/config.ini
    // 1.11.3 (IC8TEM, 18/12/2026, «Copia di sicurezza»): il file si scrive prima in un file temporaneo e poi prende il posto del vecchio
    // con un solo passo, tenendo l'ultima versione buona in config.ini.bak. Se config.ini si rovina (crash o mancanza di corrente durante
    // il salvataggio) all'avvio si riparte dalla copia, e il registro lo dice.
    public class Config
    {
        readonly string path;
        readonly Dictionary<string, string> v = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        /// <summary>Cosa e' successo all'ultima lettura: null se tutto bene, altrimenti la frase per il registro.</summary>
        public string Ripristino { get; private set; }

        public Config(string p)
        {
            path = p;
            Dictionary<string, string> letto;
            if (Leggi(p, out letto)) { Copia(letto); return; }
            // file mancante = prima volta o impostazioni cancellate apposta: si parte da quelle di base, senza riprendere la copia
            if (!File.Exists(p)) return;
            try { File.Copy(p, p + ".rovinato", true); } catch { }
            Dictionary<string, string> copia;
            if (Leggi(p + ".bak", out copia))
            {
                Copia(copia);
                try { File.Delete(p); } catch { }   // cosi' il salvataggio qui sotto non mette il file rovinato al posto della copia buona
                Ripristino = "config.ini rovinato: impostazioni riprese dalla copia di sicurezza config.ini.bak (il file rovinato resta in config.ini.rovinato)";
                Save();
            }
            else Ripristino = "config.ini rovinato e nessuna copia di sicurezza: si riparte dalle impostazioni di base (il file rovinato resta in config.ini.rovinato)";
            try { Registro.Scrivi("AVVISO", Ripristino); } catch { }
        }

        void Copia(Dictionary<string, string> d) { foreach (var kv in d) v[kv.Key] = kv.Value; }

        /// <summary>Legge un file di impostazioni. Falso se manca, e' vuoto, ha caratteri nulli (scrittura interrotta) o nessuna riga chiave=valore.</summary>
        static bool Leggi(string f, out Dictionary<string, string> d)
        {
            d = null;
            try
            {
                if (!File.Exists(f)) return false;
                string t = File.ReadAllText(f);
                if (t.Length == 0 || t.IndexOf('\0') >= 0) return false;
                var r = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                foreach (string line in t.Split('\n'))
                {
                    int eq = line.IndexOf('=');
                    if (eq > 0) r[line.Substring(0, eq).Trim()] = line.Substring(eq + 1).Trim();
                }
                if (r.Count == 0) return false;
                d = r; return true;
            }
            catch { return false; }
        }

        public string Get(string k, string def) { string s; return v.TryGetValue(k, out s) ? s : def; }

        public double GetD(string k, double def)
        {
            double d;
            return double.TryParse(Get(k, ""), NumberStyles.Float, CultureInfo.InvariantCulture, out d) ? d : def;
        }

        // 0.5.0 (piu' finestre di YA-NEC aperte insieme): prima di scrivere si rilegge il file, cosi' una finestra non cancella le scelte
        // salvate nel frattempo da un'altra; vince l'ultima scelta fatta per ogni chiave (1.11.3: un file rovinato non si rilegge)
        public void Set(string k, string val)
        {
            Dictionary<string, string> letto;
            if (Leggi(path, out letto)) Copia(letto);
            v[k] = val;
            Save();
        }
        public void SetD(string k, double d) { Set(k, d.ToString("R", CultureInfo.InvariantCulture)); }

        void Save()
        {
            string tmp = path + "." + Environment.ProcessId + ".tmp";
            try
            {
                StringBuilder sb = new StringBuilder();
                foreach (KeyValuePair<string, string> kv in v) sb.AppendLine(kv.Key + "=" + kv.Value);
                using (var fs = new FileStream(tmp, FileMode.Create, FileAccess.Write, FileShare.None))
                using (var w = new StreamWriter(fs, new UTF8Encoding(false)))
                {
                    w.Write(sb.ToString());
                    w.Flush();
                    fs.Flush(true);   // sul disco, non solo nella cache, prima di sostituire il file buono
                }
                Exception ultimo = null;
                for (int i = 0; i < 5; i++)   // un'altra finestra di YA-NEC puo' tenere il file aperto per un attimo
                {
                    try
                    {
                        if (File.Exists(path)) File.Replace(tmp, path, path + ".bak", true);
                        else File.Move(tmp, path);
                        return;
                    }
                    catch (Exception ex) { ultimo = ex; System.Threading.Thread.Sleep(40); }
                }
                // sistemi dove File.Replace non e' possibile: copia di sicurezza a mano e sostituzione
                try { if (File.Exists(path)) File.Copy(path, path + ".bak", true); File.Move(tmp, path, true); }
                catch { try { Registro.Scrivi("AVVISO", "impostazioni non salvate: " + (ultimo != null ? ultimo.Message : "")); } catch { } }
            }
            catch { }
            finally { try { if (File.Exists(tmp)) File.Delete(tmp); } catch { } }
        }

        /// <summary>Prove dell'autotest: salvataggio, copia di sicurezza e ripresa da un file rovinato (cartella temporanea).</summary>
        public static List<Tuple<string, bool, string>> Prove()
        {
            var r = new List<Tuple<string, bool, string>>();
            string dir = Path.Combine(Path.GetTempPath(), "yanec-prova-config-" + Environment.ProcessId);
            try
            {
                Directory.CreateDirectory(dir);
                string f = Path.Combine(dir, "config.ini");
                var c = new Config(f); c.Set("lingua", "it"); c.Set("tema", "1");
                bool ok1 = File.Exists(f) && File.Exists(f + ".bak") && new Config(f).Get("tema", "") == "1" && Directory.GetFiles(dir, "*.tmp").Length == 0;
                File.WriteAllText(f, "lingua=i\0\0\0");   // scrittura interrotta: caratteri nulli
                var c2 = new Config(f);
                bool ok2 = c2.Get("lingua", "") == "it" && c2.Ripristino != null && File.Exists(f + ".rovinato") && new Config(f).Ripristino == null;
                File.WriteAllText(f, ""); File.Delete(f + ".bak");
                var c3 = new Config(f);
                bool ok3 = c3.Get("lingua", "base") == "base" && c3.Ripristino != null;
                r.Add(Tuple.Create("Impostazioni: copia di sicurezza", ok1 && ok2 && ok3,
                    "salvataggio con .bak " + (ok1 ? "OK" : "NO") + "; file rovinato ripreso dalla copia " + (ok2 ? "OK" : "NO") + "; senza copia impostazioni di base " + (ok3 ? "OK" : "NO")));
            }
            catch (Exception ex) { r.Add(Tuple.Create("Impostazioni: copia di sicurezza", false, ex.Message)); }
            finally { try { Directory.Delete(dir, true); } catch { } }
            return r;
        }
    }
}
