using System;
using System.IO;
using System.Threading;
using System.Windows;
using GlassDeck.Core;

namespace GlassDeck.App
{
    internal static class Program
    {
        [STAThread]
        public static void Main(string[] args)
        {
            bool portable = false;
            bool peek = false;
            string explicitConfig = null;
            for (int i = 0; i < args.Length; i++)
            {
                string a = args[i];
                if (a == "--portable") portable = true;
                else if (a == "--peek") peek = true;
                else if (a == "--config" && i + 1 < args.Length) explicitConfig = args[++i];
                else if (a.StartsWith("--config=", StringComparison.Ordinal))
                    explicitConfig = a.Substring("--config=".Length);
            }

            bool createdNew;
            Mutex mutex = new Mutex(true, "GlassDeck.SingleInstance", out createdNew);
            EventWaitHandle peekSignal = new EventWaitHandle(
                false, EventResetMode.AutoReset, "GlassDeck.PeekSignal");
            if (!createdNew)
            {
                // Second launch: ask the resident instance to show Peek, then leave.
                try { peekSignal.Set(); } catch { }
                return;
            }

            string configPath = ConfigStore.ResolvePath(explicitConfig, portable);
            bool isFirstRun = !File.Exists(configPath);

            Application app = new Application();
            app.ShutdownMode = ShutdownMode.OnExplicitShutdown;

            AppController controller = new AppController(configPath, isFirstRun);

            Thread signalThread = new Thread(delegate()
            {
                while (true)
                {
                    try { peekSignal.WaitOne(); }
                    catch { return; }
                    try
                    {
                        app.Dispatcher.BeginInvoke(new Action(delegate { controller.ShowPeek(); }));
                    }
                    catch { return; }
                }
            });
            signalThread.IsBackground = true;
            signalThread.Start();

            controller.Start(peek);
            app.Run();

            try { mutex.ReleaseMutex(); } catch { }
            GC.KeepAlive(mutex);
            GC.KeepAlive(peekSignal);
        }
    }
}
