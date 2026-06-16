using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;

namespace WebiWabber;

internal static class Program
{
    private static AppConfig _config = AppConfig.Default;
    private static volatile bool _loopEnabled;
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        WriteIndented = true,
    };

    [STAThread]
    private static void Main()
    {
        try
        {
            Console.OutputEncoding = System.Text.Encoding.UTF8;
        }
        catch (IOException)
        {
            // Некоторые терминалы не поддерживают смену кодировки — это не критично.
        }

        Console.Title = "WebiWabber";

        LoadConfig();
        ValidateScreenSize();

        PrintBanner();

        if (!TryParseVirtualKey(_config.TriggerKey, out _) || !TryParseVirtualKey(_config.CaptureKey, out _))
        {
            Console.WriteLine($"Проверь TriggerKey/CaptureKey в config.json (сейчас: {_config.TriggerKey}, {_config.CaptureKey}).");
            PauseAndExit(1);
            return;
        }

        Console.WriteLine($"Готово. Нажми {_config.TriggerKey} — отправить webi wabo гифку.");
        Console.WriteLine($"Нажми {_config.LoopKey} — вкл/выкл Loop (бесконечная отправка).");
        Console.WriteLine($"Нажми {_config.CaptureKey} — показать координаты курсора (для настройки config.json).");
        Console.WriteLine("Discord должен быть развёрнут на весь экран, чат открыт, фокус в окне Discord.");
        Console.WriteLine();

        RunKeyPollingLoop();
    }

    private static void LoadConfig()
    {
        var configPath = Path.Combine(AppContext.BaseDirectory, "config.json");
        if (!File.Exists(configPath))
        {
            File.WriteAllText(configPath, JsonSerializer.Serialize(AppConfig.Default, JsonOptions));
            _config = AppConfig.Default;
            return;
        }

        try
        {
            var json = File.ReadAllText(configPath);
            _config = JsonSerializer.Deserialize<AppConfig>(json, JsonOptions) ?? AppConfig.Default;
        }
        catch (Exception ex)
        {
            Console.WriteLine($"Ошибка чтения config.json: {ex.Message}. Используются значения по умолчанию.");
            _config = AppConfig.Default;
        }
    }

    private static void ValidateScreenSize()
    {
        var screen = GetPrimaryScreenSize();
        if (screen.Width != _config.ScreenWidth || screen.Height != _config.ScreenHeight)
        {
            Console.WriteLine(
                $"Внимание: разрешение экрана {screen.Width}x{screen.Height}, " +
                $"ож рассчитан на {_config.ScreenWidth}x{_config.ScreenHeight}.");
            Console.WriteLine("Если клики промахиваются — поправь координаты в config.json (клавиша F9).");
            Console.WriteLine();
        }
    }

    private static void PrintBanner()
    {
        Console.WriteLine("========================================");
        Console.WriteLine("           WebiWabber v1.0");
        Console.WriteLine("   Discord GIF -> Избранное -> 1-я гифка");
        Console.WriteLine("========================================");
        Console.WriteLine();
    }

    private static void RunKeyPollingLoop()
    {
        var triggerWasDown = false;
        var captureWasDown = false;
        var loopWasDown = false;

        while (true)
        {
            var triggerDown = IsKeyPressed(_config.TriggerKey);
            if (triggerDown && !triggerWasDown && !_loopEnabled)
            {
                RunWabberSequence();
            }

            triggerWasDown = triggerDown;

            var loopDown = IsKeyPressed(_config.LoopKey);
            if (loopDown && !loopWasDown)
            {
                ToggleLoop();
            }

            loopWasDown = loopDown;

            var captureDown = IsKeyPressed(_config.CaptureKey);
            if (captureDown && !captureWasDown)
            {
                LogCursorPosition();
            }

            captureWasDown = captureDown;

            Thread.Sleep(40);
        }
    }

    private static void ToggleLoop()
    {
        _loopEnabled = !_loopEnabled;

        if (_loopEnabled)
        {
            Console.WriteLine($"[{DateTime.Now:HH:mm:ss}] Loop ВКЛ — жми {_config.LoopKey} ещё раз чтобы выключить.");
            _ = Task.Run(LoopWorker);
            return;
        }

        Console.WriteLine($"[{DateTime.Now:HH:mm:ss}] Loop ВЫКЛ.");
    }

    private static void LoopWorker()
    {
        while (_loopEnabled)
        {
            RunWabberSequence();
            Thread.Sleep(_config.LoopDelayMs);
        }
    }

    private static bool IsKeyPressed(string keyName)
    {
        if (!TryParseVirtualKey(keyName, out var vk))
        {
            return false;
        }

        return (GetAsyncKeyState((int)vk) & 0x8000) != 0;
    }

    private static void RunWabberSequence()
    {
        Console.WriteLine($"[{DateTime.Now:HH:mm:ss}] Отправляю webi wabo...");

        try
        {
            if (!TryFocusDiscord())
            {
                Console.WriteLine("Discord не найден — убедись, что он открыт.");
            }

            Thread.Sleep(200);

            ClickAt(_config.GifButton.X, _config.GifButton.Y);
            Thread.Sleep(_config.DelayAfterGifMs);

            ClickAt(_config.Favorites.X, _config.Favorites.Y);
            Thread.Sleep(_config.DelayAfterFavoritesMs);

            ClickAt(_config.FirstGif.X, _config.FirstGif.Y);

            Console.WriteLine($"[{DateTime.Now:HH:mm:ss}] Готово.");
        }
        catch (Exception ex)
        {
            Console.WriteLine($"[{DateTime.Now:HH:mm:ss}] Ошибка: {ex.Message}");
        }
    }

    private static bool TryFocusDiscord()
    {
        var discordWindow = FindDiscordWindow();
        if (discordWindow == IntPtr.Zero)
        {
            return false;
        }

        ShowWindow(discordWindow, SW_RESTORE);
        Thread.Sleep(50);
        return SetForegroundWindow(discordWindow);
    }

    private static IntPtr FindDiscordWindow()
    {
        IntPtr found = IntPtr.Zero;

        EnumWindows((hWnd, _) =>
        {
            if (!IsWindowVisible(hWnd))
            {
                return true;
            }

            var title = GetWindowTitle(hWnd);
            if (string.IsNullOrWhiteSpace(title))
            {
                return true;
            }

            if (title.Contains("Discord", StringComparison.OrdinalIgnoreCase)
                && !title.Contains("WebiWabber", StringComparison.OrdinalIgnoreCase))
            {
                found = hWnd;
                return false;
            }

            return true;
        }, IntPtr.Zero);

        return found;
    }

    private static string GetWindowTitle(IntPtr hWnd)
    {
        var builder = new StringBuilder(512);
        _ = GetWindowText(hWnd, builder, builder.Capacity);
        return builder.ToString();
    }

    private static void LogCursorPosition()
    {
        if (!GetCursorPos(out var point))
        {
            return;
        }

        Console.WriteLine($"Курсор: X={point.X}, Y={point.Y}  (вставь в config.json)");
    }

    private static void ClickAt(int x, int y)
    {
        SetCursorPos(x, y);
        Thread.Sleep(_config.DelayBetweenClicksMs);

        var inputs = new INPUT[2];
        inputs[0] = new INPUT
        {
            type = INPUT_MOUSE,
            U = new InputUnion
            {
                mi = new MOUSEINPUT
                {
                    dwFlags = MOUSEEVENTF_LEFTDOWN,
                },
            },
        };
        inputs[1] = new INPUT
        {
            type = INPUT_MOUSE,
            U = new InputUnion
            {
                mi = new MOUSEINPUT
                {
                    dwFlags = MOUSEEVENTF_LEFTUP,
                },
            },
        };

        var sent = SendInput(2, inputs, Marshal.SizeOf<INPUT>());
        if (sent != 2)
        {
            throw new InvalidOperationException($"SendInput вернул {sent} вместо 2.");
        }
    }

    private static (int Width, int Height) GetPrimaryScreenSize()
    {
        return (GetSystemMetrics(SM_CXSCREEN), GetSystemMetrics(SM_CYSCREEN));
    }

    private static bool TryParseVirtualKey(string keyName, out uint virtualKey)
    {
        virtualKey = 0;
        if (string.IsNullOrWhiteSpace(keyName))
        {
            return false;
        }

        if (Enum.TryParse<ConsoleKey>(keyName.Trim(), ignoreCase: true, out var consoleKey))
        {
            virtualKey = (uint)consoleKey;
            return true;
        }

        return false;
    }

    private static void PauseAndExit(int code)
    {
        Console.WriteLine("Нажми Enter для выхода...");
        Console.ReadLine();
        Environment.Exit(code);
    }

    private const int INPUT_MOUSE = 0;
    private const uint MOUSEEVENTF_LEFTDOWN = 0x0002;
    private const uint MOUSEEVENTF_LEFTUP = 0x0004;
    private const int SM_CXSCREEN = 0;
    private const int SM_CYSCREEN = 1;

    private const int SW_RESTORE = 9;

    [DllImport("user32.dll")]
    private static extern short GetAsyncKeyState(int vKey);

    private delegate bool EnumWindowsProc(IntPtr hWnd, IntPtr lParam);

    [DllImport("user32.dll")]
    private static extern bool EnumWindows(EnumWindowsProc lpEnumFunc, IntPtr lParam);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetWindowText(IntPtr hWnd, StringBuilder lpString, int nMaxCount);

    [DllImport("user32.dll")]
    private static extern bool IsWindowVisible(IntPtr hWnd);

    [DllImport("user32.dll")]
    private static extern bool SetForegroundWindow(IntPtr hWnd);

    [DllImport("user32.dll")]
    private static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool SetCursorPos(int x, int y);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool GetCursorPos(out POINT lpPoint);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern uint SendInput(uint nInputs, INPUT[] pInputs, int cbSize);

    [DllImport("user32.dll")]
    private static extern int GetSystemMetrics(int nIndex);

    [StructLayout(LayoutKind.Sequential)]
    private struct POINT
    {
        public int X;
        public int Y;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct INPUT
    {
        public int type;
        public InputUnion U;
    }

    [StructLayout(LayoutKind.Explicit)]
    private struct InputUnion
    {
        [FieldOffset(0)] public MOUSEINPUT mi;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MOUSEINPUT
    {
        public int dx;
        public int dy;
        public uint mouseData;
        public uint dwFlags;
        public uint time;
        public IntPtr dwExtraInfo;
    }
}

internal sealed class AppConfig
{
    public static AppConfig Default { get; } = new()
    {
        ScreenWidth = 1920,
        ScreenHeight = 1080,
        GifButton = new PointConfig { X = 1310, Y = 967 },
        Favorites = new PointConfig { X = 1153, Y = 619 },
        FirstGif = new PointConfig { X = 1132, Y = 679 },
        DelayAfterGifMs = 600,
        DelayAfterFavoritesMs = 700,
        DelayBetweenClicksMs = 80,
        LoopDelayMs = 1800,
        TriggerKey = "F8",
        CaptureKey = "F9",
        LoopKey = "L",
    };

    public int ScreenWidth { get; set; }
    public int ScreenHeight { get; set; }
    public PointConfig GifButton { get; set; } = new();
    public PointConfig Favorites { get; set; } = new();
    public PointConfig FirstGif { get; set; } = new();
    public int DelayAfterGifMs { get; set; } = 450;
    public int DelayAfterFavoritesMs { get; set; } = 550;
    public int DelayBetweenClicksMs { get; set; } = 80;
    public int LoopDelayMs { get; set; } = 1800;
    public string TriggerKey { get; set; } = "F8";
    public string CaptureKey { get; set; } = "F9";
    public string LoopKey { get; set; } = "L";
}

internal sealed class PointConfig
{
    public int X { get; set; }
    public int Y { get; set; }
}
