using System.Net.Http.Json;
using System.Runtime.InteropServices;
using System.Text.Json;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Themes.Fluent;
using Avalonia.Threading;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Velopack;

namespace Recall;

public class App : Application
{
    [STAThread]
    public static void Main(string[] args)
    {
        VelopackApp.Build().Run();
        using var instance = new Mutex(true, "Recall.Desktop.Singleton", out bool first);
        if (!first)
            return;
        AppBuilder.Configure<App>().UseWin32().UseSkia().StartWithClassicDesktopLifetime(args);
    }

    public override void Initialize() => Styles.Add(new FluentTheme());

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            var store = new Store(
                Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                    "Recall"
                )
            );
            var window = new Shell(store);
            desktop.MainWindow = window;
            var menu = new NativeMenu();
            var tray = new TrayIcon
            {
                Icon = new WindowIcon(Path.Combine(AppContext.BaseDirectory, "icon.ico")),
                ToolTipText = "Recall",
                Menu = menu,
                IsVisible = true,
            };
            void Show()
            {
                window.Show();
                window.WindowState = WindowState.Normal;
                window.Activate();
            }
            tray.Clicked += (_, _) => Show();
            var open = new NativeMenuItem("Open Recall");
            open.Click += (_, _) => Show();
            menu.Add(open);
            var toggle = new NativeMenuItem("Toggle auto-accept");
            toggle.Click += (_, _) => window.Toggle();
            menu.Add(toggle);
            var panic = new NativeMenuItem("Pause immediately");
            panic.Click += (_, _) => window.Emergency();
            menu.Add(panic);
            var compact = new NativeMenuItem("Compact mode");
            compact.Click += (_, _) => window.Compact();
            menu.Add(compact);
            bool quitting = false;
            var exit = new NativeMenuItem("Quit");
            exit.Click += (_, _) =>
            {
                quitting = true;
                desktop.Shutdown();
            };
            menu.Add(exit);
            void Translate()
            {
                open.Header = L.T("Open Recall");
                toggle.Header = L.T("Toggle auto-accept");
                panic.Header = L.T("Pause immediately");
                compact.Header = L.T("Compact mode");
                exit.Header = L.T("Quit");
                tray.ToolTipText = "Recall";
            }
            window.LanguageChanged += Translate;
            Translate();
            TrayIcon.SetIcons(this, new TrayIcons { tray });
            window.Closing += (_, e) =>
            {
                if (
                    !quitting
                    && window.CloseToTray
                    && e.CloseReason == WindowCloseReason.WindowClosing
                )
                {
                    e.Cancel = true;
                    window.Hide();
                }
            };
            desktop.ShutdownMode = Avalonia.Controls.ShutdownMode.OnMainWindowClose;
            var builder = Host.CreateEmptyApplicationBuilder(new());
            builder.Services.AddSingleton(window.Gate);
            builder.Services.AddSingleton<Action<Frame, string>>(
                (f, n) =>
                    Dispatcher.UIThread.Post(() =>
                    {
                        try
                        {
                            window.Refresh(f, n);
                            tray.ToolTipText =
                                "Recall · "
                                + L.T(f.Phase)
                                + " · "
                                + L.T(window.Gate.Enabled ? "Auto-accept on" : "Auto-accept off");
                        }
                        catch (Exception ex)
                        {
                            window.Report(ex);
                        }
                    })
            );
            builder.Services.AddHostedService<MonitorService>();
            var host = builder.Build();
            host.Start();
            desktop.Exit += (_, _) =>
            {
                tray.Dispose();
                host.StopAsync(TimeSpan.FromSeconds(4)).GetAwaiter().GetResult();
                host.Dispose();
                window.Cleanup();
            };
        }
        base.OnFrameworkInitializationCompleted();
    }
}

public static class Alerts
{
    static readonly HttpClient client = new(new HttpClientHandler { AllowAutoRedirect = false })
    {
        Timeout = TimeSpan.FromSeconds(5),
    };

    [DllImport("winmm.dll", CharSet = CharSet.Unicode)]
    static extern bool PlaySound(string name, IntPtr module, uint flags);

    public static void Local(Preferences p, string message)
    {
        if (p.Audio && OperatingSystem.IsWindows())
        {
            if (
                Path.IsPathFullyQualified(p.Sound)
                && !p.Sound.StartsWith(@"\\")
                && p.Sound.EndsWith(".wav", StringComparison.OrdinalIgnoreCase)
                && File.Exists(p.Sound)
            )
                PlaySound(p.Sound, 0, 0x20001);
            else
                PlaySound("SystemNotification", 0, 0x10001);
        }
        if (!p.Desktop)
            return;
        var toast = new Window
        {
            Width = 380,
            Height = 105,
            ShowInTaskbar = false,
            ShowActivated = false,
            Topmost = true,
            CanResize = false,
            SystemDecorations = SystemDecorations.None,
            Content = new TextBlock
            {
                Text = "RECALL     /     " + L.T("Live") + "\n\n" + message,
                Margin = new(18),
                TextWrapping = Avalonia.Media.TextWrapping.Wrap,
            },
        };
        if ((toast.Screens.All.ElementAtOrDefault(p.Monitor) ?? toast.Screens.Primary) is { } s)
            toast.Position = new(
                s.WorkingArea.Right - (int)(400 * s.Scaling),
                s.WorkingArea.Bottom - (int)(125 * s.Scaling)
            );
        toast.Show();
        DispatcherTimer.RunOnce(toast.Close, TimeSpan.FromSeconds(5));
    }

    public static async Task Send(string text)
    {
        var url = Environment.GetEnvironmentVariable("RECALL_DISCORD_WEBHOOK");
        var bot = Environment.GetEnvironmentVariable("RECALL_TELEGRAM_TOKEN");
        var chat = Environment.GetEnvironmentVariable("RECALL_TELEGRAM_CHAT");
        async Task Post(string endpoint, object payload)
        {
            using var res = await client.PostAsJsonAsync(endpoint, payload);
            res.EnsureSuccessStatusCode();
        }
        var tasks = new List<Task>();
        if (
            Uri.TryCreate(url, UriKind.Absolute, out var u)
            && u.Scheme == "https"
            && u.Host == "discord.com"
            && u.AbsolutePath.StartsWith("/api/webhooks/")
        )
            tasks.Add(
                Post(
                    u.AbsoluteUri,
                    new { content = text, allowed_mentions = new { parse = Array.Empty<string>() } }
                )
            );
        if (!string.IsNullOrWhiteSpace(bot) && !string.IsNullOrWhiteSpace(chat))
            tasks.Add(
                Post($"https://api.telegram.org/bot{bot}/sendMessage", new { chat_id = chat, text })
            );
        if (tasks.Count == 0)
            throw new InvalidOperationException("No notification destination");
        await Task.WhenAll(tasks);
    }

    public static void WriteOverlay(Store store, Preferences p, Session s)
    {
        var target = store.PathFor("status.js");
        var payload = new
        {
            enabled = p.Overlay,
            score = Session.Score(s.Recent),
            rank = p.Streamer ? "" : L.Rank(s.Current.Rank),
            phase = L.T(s.Current.Phase),
            timer = s.Queued != null ? s.Elapsed + "s" : "",
            color = p.Accent,
        };
        File.WriteAllText(target + ".tmp", "render(" + JsonSerializer.Serialize(payload) + ")");
        File.Move(target + ".tmp", target, true);
    }
}
