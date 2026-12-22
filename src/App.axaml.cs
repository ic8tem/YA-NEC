using System;
using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;

namespace YaNec
{
    public partial class App : Application
    {
        public override void Initialize()
        {
            AvaloniaXamlLoader.Load(this);
        }

        public override void OnFrameworkInitializationCompleted()
        {
            if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
            {
                Config cfg = new Config(System.IO.Path.Combine(AppPaths.DataDir, "config.ini"));
                int schema = (int)cfg.GetD("tema", 0);
                Pal.Load(schema);
                // 0.5.3: lingua dell'interfaccia (config.ini, chiave "lingua"; al primo avvio quella del sistema se c'e')
                Lang.Init(cfg.Get("lingua", ""));
                Lang.Installa();
                MainWindow mw = new MainWindow(cfg);
                desktop.MainWindow = mw;
                // 1.11.4 (segnalazione di Andrea IU4XCX, 22/12/2026): con YA-NEC associato ai .nec il doppio clic apriva il programma ma non
                // il file; ora il primo argomento che e' un file esistente si apre appena la finestra e' pronta
                string daAprire = null;
                if (desktop.Args != null)
                    foreach (string a in desktop.Args)
                        if (!string.IsNullOrEmpty(a) && !a.StartsWith("-", StringComparison.Ordinal) && System.IO.File.Exists(a)) { daAprire = a; break; }
                if (daAprire != null)
                {
                    string p = daAprire;
                    mw.Opened += (s, e) => Avalonia.Threading.Dispatcher.UIThread.Post(() => mw.ApriDallAvvio(p), Avalonia.Threading.DispatcherPriority.Background);
                }
            }
            base.OnFrameworkInitializationCompleted();
        }
    }
}
