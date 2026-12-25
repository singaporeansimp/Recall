using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Threading;

namespace Recall;

public partial class Shell
{
    readonly LayoutTransformControl desktopRoot;
    public bool CloseToTray => prefs.CloseToTray;
    nint hwnd;

    [DllImport("user32.dll")]
    static extern bool RegisterHotKey(nint window, int id, uint flags, uint key);

    [DllImport("user32.dll")]
    static extern bool UnregisterHotKey(nint window, int id);

    [DllImport("winmm.dll", CharSet = CharSet.Unicode)]
    static extern int mciSendString(string command, nint output, int len, nint callback);

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct Balloon
    {
        public int Size;
        public nint Handle;
        public uint Id,
            Flags,
            Message;
        public nint Icon;

        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)]
        public string Tip;
        public uint State,
            Mask;

        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)]
        public string Body;
        public uint Timeout;

        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 64)]
        public string Title;
        public uint Info;
        public Guid Guid;
        public nint Extra;
    }

    [DllImport(
        "shell32.dll",
        CharSet = CharSet.Unicode,
        EntryPoint = "Shell_NotifyIconW",
        ExactSpelling = true
    )]
    static extern bool ShellNotify(uint operation, ref Balloon data);

    bool balloonAdded;

    bool WindowsNotice(string? text)
    {
        if (hwnd == 0)
            return false;
        var b = new Balloon
        {
            Size = Marshal.SizeOf<Balloon>(),
            Handle = hwnd,
            Id = 775,
            Flags = 16,
            Title = "Recall",
            Body = text ?? "",
            Tip = "Recall",
            Info = 17,
        };
        if (text == null)
        {
            if (balloonAdded)
                ShellNotify(2, ref b);
            return balloonAdded = false;
        }
        return balloonAdded = ShellNotify(balloonAdded ? 1u : 0u, ref b);
    }

    void Keys()
    {
        if (hwnd == 0)
            return;
        UnregisterHotKey(hwnd, 21);
        UnregisterHotKey(hwnd, 22);
        if (
            prefs.Hotkeys
            && (!RegisterHotKey(hwnd, 21, 0x4003, 0x52) || !RegisterHotKey(hwnd, 22, 0x4003, 0x50))
        )
        {
            UnregisterHotKey(hwnd, 21);
            UnregisterHotKey(hwnd, 22);
            notice.Text = "Shortcuts unavailable · choose tray controls";
        }
    }

    void InitDesktop()
    {
        Topmost = prefs.Pin;
        Width = Math.Clamp(prefs.WindowWidth, 860, 4096);
        Height = Math.Clamp(prefs.WindowHeight, 590, 2160);
        desktopRoot.LayoutTransform = new ScaleTransform(prefs.Zoom, prefs.Zoom);
        if (
            prefs.Left is int x
            && prefs.Top is int y
            && Screens.All.Any(s => s.WorkingArea.Contains(new PixelPoint(x + 80, y + 15)))
        )
            Position = new(x, y);
        if (
            OperatingSystem.IsWindows()
            && Avalonia.Application.Current?.ApplicationLifetime != null
        )
        {
            Win32Properties.AddWndProcHookCallback(
                this,
                (nint h, uint msg, nint key, nint extra, ref bool handled) =>
                {
                    if (msg == 0x312 && key is 21 or 22)
                    {
                        handled = true;
                        Dispatcher.UIThread.Post(() =>
                        {
                            if (key == 22)
                                Emergency();
                            else
                                Toggle();
                        });
                    }
                    return 0;
                }
            );
            Opened += (_, _) =>
            {
                hwnd = TryGetPlatformHandle()?.Handle ?? 0;
                Keys();
                if (prefs.Minimized)
                    Dispatcher.UIThread.Post(Hide);
            };
        }
        PositionChanged += (_, e) =>
        {
            if (WindowState == WindowState.Normal)
            {
                prefs.Left = e.Point.X;
                prefs.Top = e.Point.Y;
            }
        };
        SizeChanged += (_, e) =>
        {
            if (WindowState == WindowState.Normal)
            {
                prefs.WindowWidth = e.NewSize.Width;
                prefs.WindowHeight = e.NewSize.Height;
            }
        };
    }

    void EndDesktop()
    {
        if (hwnd != 0)
        {
            UnregisterHotKey(hwnd, 21);
            UnregisterHotKey(hwnd, 22);
            WindowsNotice(null);
        }
        widget?.Close();
        if (!restoring)
            try
            {
                store.Save(prefs);
            }
            catch (IOException) { }
    }

    public void Compact()
    {
        if (widget != null)
        {
            widget.Close();
            return;
        }
        compact = Text("", 15);
        widget = new Window
        {
            Title = "Recall mini",
            Width = 356,
            Height = 155,
            CanResize = false,
            Topmost = true,
            Content = new Border
            {
                Padding = new(13),
                Child = Col(
                    compact,
                    Row(Btn("Toggle", Toggle), Btn("Pause", Emergency), Btn("Open", () =>
                        {
                            Show();
                            Activate();
                        }))
                ),
            },
        };
        widget.Closed += (_, _) =>
        {
            widget = null;
            compact = null;
        };
        TickDesktop();
        widget.Show();
    }

    void DesktopSettings()
    {
        var screen = Choice(
            Screens.All.Select((x, i) => "Monitor " + (i + 1)),
            "Monitor " + (prefs.Monitor + 1)
        );
        var scale = Choice(
            ["80", "90", "100", "110", "120"],
            Math.Round(prefs.Zoom * 100).ToString()
        );
        Add(
            Card(
                Text("Desktop", 18),
                Row(Btn("Compact mode", Compact), screen, Btn("Move here", () =>
                    {
                        prefs.Monitor = int.Parse(Chosen(screen).Split(' ')[1]) - 1;
                        if (Screens.All.ElementAtOrDefault(prefs.Monitor) is { } s)
                            Position = new(s.WorkingArea.X + 24, s.WorkingArea.Y + 24);
                        Save();
                    })),
                Row(Text("Scale %"), scale, Btn("Apply", () =>
                    {
                        prefs.Zoom = double.Parse(Chosen(scale)) / 100;
                        desktopRoot.LayoutTransform = new ScaleTransform(prefs.Zoom, prefs.Zoom);
                        Save();
                    })),
                Check("Always on top", prefs.Pin, v => Topmost = prefs.Pin = v),
                Check("Close to tray", prefs.CloseToTray, v => prefs.CloseToTray = v),
                Check("Start hidden", prefs.Minimized, v => prefs.Minimized = v),
                Check("Show when League opens", prefs.ShowWithLeague, v =>
                    prefs.ShowWithLeague = v
                ),
                Check("Quit when League closes", prefs.QuitWithLeague, v =>
                    prefs.QuitWithLeague = v
                ),
                Check(
                    "Global shortcuts · Ctrl+Alt+R toggles, Ctrl+Alt+P pauses",
                    prefs.Hotkeys,
                    v =>
                    {
                        prefs.Hotkeys = v;
                        Keys();
                    }
                )
            )
        );
    }

    static readonly string[] Categories =
    [
        "Match found",
        "Match accepted",
        "Champion select",
        "Your turn to ban",
        "Your turn to pick",
        "Ten seconds remaining",
        "Bench favourite",
        "Back in queue",
        "Client disconnected",
        "Other",
    ];

    void SendLocal(string text, string? kind = null)
    {
        kind ??= text.Contains("on the bench")
            ? "Bench favourite"
            : Categories.FirstOrDefault(x => text.StartsWith(x, StringComparison.Ordinal))
                ?? "Other";
        var sound = prefs.Sounds.GetValueOrDefault(kind, new SoundRule());
        var file = string.IsNullOrWhiteSpace(sound.Path) ? prefs.Sound : sound.Path;
        bool play = prefs.Audio && sound.Enabled && sound.Volume > 0;
        if (
            play
            && OperatingSystem.IsWindows()
            && Path.IsPathFullyQualified(file)
            && !file.StartsWith(@"\\")
            && !file.Contains('"')
            && file.EndsWith(".wav", StringComparison.OrdinalIgnoreCase)
            && File.Exists(file)
        )
        {
            mciSendString("close recallwav", 0, 0, 0);
            if (mciSendString($"open \"{file}\" type waveaudio alias recallwav", 0, 0, 0) == 0)
            {
                mciSendString("setaudio recallwav volume to " + sound.Volume * 10, 0, 0, 0);
                play = mciSendString("play recallwav", 0, 0, 0) != 0;
            }
        }
        bool popup = prefs.Desktop && (!prefs.NativeAlerts || !WindowsNotice(text));
        Alerts.Local(
            new Preferences
            {
                Desktop = popup,
                Audio = play,
                Monitor = prefs.Monitor,
            },
            text
        );
    }

    void AudioSettings()
    {
        var kind = Choice(Categories, Categories[0], 240);
        var file = Input("Local WAV or blank for default", "", 320);
        var slider = new Slider
        {
            Minimum = 0,
            Maximum = 100,
            Width = 180,
        };
        var enabled = new CheckBox { Content = "Sound enabled" };
        void Load()
        {
            var rule = prefs.Sounds.GetValueOrDefault(Chosen(kind), new SoundRule());
            file.Text = rule.Path;
            slider.Value = rule.Volume;
            enabled.IsChecked = rule.Enabled;
        }
        kind.SelectionChanged += (_, _) => Load();
        Load();
        Add(
            Card(
                Text("Event sounds", 18),
                Check("Use Windows notifications when available", prefs.NativeAlerts, v =>
                    prefs.NativeAlerts = v
                ),
                Row(kind, file),
                Row(enabled, Text("WAV volume"), slider),
                Row(Btn("Save event", () =>
                    {
                        prefs.Sounds[Chosen(kind)] = new(
                            Val(file),
                            (int)slider.Value,
                            enabled.IsChecked == true
                        );
                        Save();
                    }), Btn("Test saved sound", () => SendLocal(Chosen(kind), Chosen(kind))))
            )
        );
    }
}
