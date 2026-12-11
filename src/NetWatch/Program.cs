using System.Threading;

namespace NetWatch;

internal static class Program
{
    private const string MutexName = @"Local\NetWatch.SingleInstance";
    private const string ShowEventName = @"Local\NetWatch.ShowWindow";

    [STAThread]
    private static void Main(string[] args)
    {
        ApplicationConfiguration.Initialize();

        if (args.Any(a => string.Equals(a, "--reset-network", StringComparison.OrdinalIgnoreCase)))
        {
            NetworkActions.RunElevatedReset();
            return;
        }

        using var mutex = new Mutex(initiallyOwned: true, MutexName, out bool isFirstInstance);
        if (!isFirstInstance)
        {
            SignalExistingInstance();
            return;
        }

        AppIdentity.Initialize();

        Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
        Application.ThreadException += (_, e) => LogCrash(e.Exception);
        AppDomain.CurrentDomain.UnhandledException += (_, e) => LogCrash(e.ExceptionObject as Exception);

        bool startMinimized = args.Any(a =>
            string.Equals(a, "--minimized", StringComparison.OrdinalIgnoreCase));

        using var app = new TrayApp(startMinimized);
        Application.Run(app);
    }

    private static void SignalExistingInstance()
    {
        for (int attempt = 0; attempt < 15; attempt++)
        {
            try
            {
                using var handle = EventWaitHandle.OpenExisting(ShowEventName);
                handle.Set();
                return;
            }
            catch (WaitHandleCannotBeOpenedException)
            {
                Thread.Sleep(200);
            }
            catch
            {
                return;
            }
        }
    }

    private static void LogCrash(Exception? exception)
    {
        if (exception is null) return;

        try
        {
            AppPaths.EnsureInitialized();
            DataStore.AppendEvent(DateTime.Now, $"Unhandled error: {exception}");
        }
        catch
        {
            // ignored
        }
    }
}
