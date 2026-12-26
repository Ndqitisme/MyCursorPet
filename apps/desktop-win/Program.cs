using MyCursorPet.App;
using MyCursorPet.Core;
using MyCursorPet.Native;

namespace MyCursorPet;

internal static class Program
{
    private const string SingleInstanceMutexName = "Local\\MyCursorPet_Windows_SingleInstance_v1";

    [STAThread]
    private static int Main(string[] args)
    {
        // CLI subcommands (never fall through into GUI System Tray on CLI args!)
        if (args.Length > 0)
        {
            EnsureCliConsoleOutput();
            string cmd = args[0].ToLowerInvariant();

            if (cmd is "--help" or "-h" or "/?")
            {
                PrintHelp();
                Console.Out.Flush();
                return 0;
            }

            if (cmd == "--logictest")
            {
                string? testsPath = args.Length > 1 ? args[1] : null;
                int code = LogicTestRunner.Run(testsPath);
                Console.Out.Flush();
                Console.Error.Flush();
                return code;
            }

            if (cmd == "--smoke-test")
            {
                int code = SmokeTestRunner.Run(args[1..]);
                Console.Out.Flush();
                Console.Error.Flush();
                return code;
            }

            if (cmd == "--test-studio-server")
            {
                int code = LocalStudioServer.RunSelfTest();
                Console.Out.Flush();
                Console.Error.Flush();
                return code;
            }

            if (cmd == "--restore-cursor")
            {
                int code = CursorManager.RunCliRestore();
                Console.Out.Flush();
                return code;
            }

            if (cmd == "--watchdog")
            {
                if (args.Length < 2 || !int.TryParse(args[1], out int parentPid))
                {
                    Console.Error.WriteLine("[ERROR] Usage: MyCursorPet --watchdog <parentPid> [sessionId]");
                    Console.Error.Flush();
                    return 2;
                }
                string? sessionId = args.Length >= 3 ? args[2] : null;
                int code = CursorManager.RunWatchdog(parentPid, sessionId);
                Console.Out.Flush();
                return code;
            }

            Console.Error.WriteLine($"[ERROR] Unknown argument '{args[0]}'. Run 'MyCursorPet --help' for supported options.");
            Console.Error.Flush();
            return 2;
        }

        // Standard GUI System Tray launch (enforce single instance)
        using var mutex = new Mutex(initiallyOwned: true, SingleInstanceMutexName, out bool createdNew);
        if (!createdNew)
            return 0;

        // Layer (c) Startup Recovery: restore OS cursors if a prior session crashed in Replace Mode
        bool recoveredStale = CursorManager.RestoreIfStaleLockOnStartup();

        using var cursorManager = new CursorManager();

        // Layer (a): Process exit & unhandled exception absolute cursor restoration hooks
        AppDomain.CurrentDomain.ProcessExit += (_, _) => cursorManager.RestoreSystemCursors(force: false);
        AppDomain.CurrentDomain.UnhandledException += (_, _) => cursorManager.RestoreSystemCursors(force: true);
        Console.CancelKeyPress += (_, _) => cursorManager.RestoreSystemCursors(force: false);

        using var context = new TrayAppContext(cursorManager, recoveredStale);
        context.Run();
        return 0;
    }

    private static void PrintHelp()
    {
        Console.WriteLine("MyCursorPet Windows (Native Win32 Layered Overlay + RawInput)");
        Console.WriteLine("Usage:");
        Console.WriteLine("  MyCursorPet                                     Launch System Tray overlay app");
        Console.WriteLine("  MyCursorPet --logictest [path-to-tests.json]    Run 39 Golden Test Vectors headless");
        Console.WriteLine("  MyCursorPet --smoke-test [--duration-ms 3000] [--skin <id>] [--size 64] [--act <id>] [--toy] [--dump-frame <png>] [--dump-after-ms 200] [--pointer-script <file> <csv>]");
        Console.WriteLine("  MyCursorPet --test-studio-server                Verify loopback Studio HTTP server");
        Console.WriteLine("  MyCursorPet --restore-cursor                    Restore OS cursors (SPI_SETCURSORS)");
        Console.WriteLine("  MyCursorPet --watchdog <pid> [sessionId]        Internal Replace Mode crash watchdog");
        Console.WriteLine("  MyCursorPet --help | -h                         Show this help message");
    }

    private static void EnsureCliConsoleOutput()
    {
        if (!Console.IsOutputRedirected && !Console.IsErrorRedirected)
        {
            Win32Interop.AttachConsole(Win32Interop.ATTACH_PARENT_PROCESS);
        }
    }
}
