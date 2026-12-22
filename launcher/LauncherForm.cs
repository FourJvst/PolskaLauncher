using System.Diagnostics;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Net.Sockets;
using CmlLib.Core;
using CmlLib.Core.Auth.Microsoft;
using CmlLib.Core.Installer.Forge;
using CmlLib.Core.Installer.NeoForge;
using CmlLib.Core.ModLoaders.FabricMC;
using CmlLib.Core.ProcessBuilder;

namespace MinecraftClient;

internal sealed class LauncherForm : Form
{
    private static LauncherTheme _currentTheme = LauncherTheme.Violet;
    private static Color CanvasColor => _currentTheme switch
    {
        LauncherTheme.Ocean => Color.FromArgb(4, 7, 12),
        LauncherTheme.Forest => Color.FromArgb(4, 9, 7),
        _ => Color.FromArgb(9, 10, 15)
    };
    private static Color SidebarColor => _currentTheme switch
    {
        LauncherTheme.Ocean => Color.FromArgb(7, 12, 20),
        LauncherTheme.Forest => Color.FromArgb(8, 17, 13),
        _ => Color.FromArgb(16, 17, 23)
    };
    private static Color CardColor => _currentTheme switch
    {
        LauncherTheme.Ocean => Color.FromArgb(12, 19, 29),
        LauncherTheme.Forest => Color.FromArgb(14, 26, 20),
        _ => Color.FromArgb(23, 24, 36)
    };
    private static Color SecondaryColor => _currentTheme switch
    {
        LauncherTheme.Ocean => Color.FromArgb(16, 25, 38),
        LauncherTheme.Forest => Color.FromArgb(18, 33, 25),
        _ => Color.FromArgb(29, 30, 43)
    };
    private static Color BorderColor => Color.FromArgb(39, 40, 56);
    private static Color SuccessColor => Color.FromArgb(54, 211, 153);
    private static Color ErrorColor => Color.FromArgb(248, 113, 113);
    private static Color MutedColor => _currentTheme switch
    {
        LauncherTheme.Ocean => Color.FromArgb(145, 157, 174),
        LauncherTheme.Forest => Color.FromArgb(150, 170, 158),
        _ => Color.FromArgb(146, 146, 165)
    };
    internal static Color AccentColor => _currentTheme switch
    {
        LauncherTheme.Ocean => Color.FromArgb(48, 145, 245),
        LauncherTheme.Forest => Color.FromArgb(50, 190, 125),
        _ => Color.FromArgb(139, 92, 246)
    };
    private static Color AccentSoftColor => _currentTheme switch
    {
        LauncherTheme.Ocean => Color.FromArgb(20, 42, 68),
        LauncherTheme.Forest => Color.FromArgb(20, 52, 39),
        _ => Color.FromArgb(48, 36, 76)
    };
    internal static Color BlueAccentColor => _currentTheme switch
    {
        LauncherTheme.Ocean => Color.FromArgb(125, 190, 255),
        LauncherTheme.Forest => Color.FromArgb(135, 225, 175),
        _ => Color.FromArgb(167, 139, 250)
    };

    private const int WmNcLButtonDown = 0x00A1;
    private const int HtCaption = 0x0002;
    private const int DwmWindowCornerPreference = 33;
    private const int DwmRoundCorners = 2;

    [DllImport("user32.dll")]
    private static extern bool ReleaseCapture();

    [DllImport("user32.dll")]
    private static extern IntPtr SendMessage(IntPtr handle, int message, IntPtr wParam, IntPtr lParam);

    [DllImport("dwmapi.dll", PreserveSig = true)]
    private static extern int DwmSetWindowAttribute(
        IntPtr hwnd, int attribute, ref int value, int valueSize);

    private readonly ProfileStore _profileStore = new();
    private readonly SkinLibrary _skinLibrary = new();
    private readonly MinecraftLauncher _versionCatalog = new();
    private readonly Dictionary<string, Panel> _pages = new(StringComparer.Ordinal);
    private readonly List<Button> _navigationButtons = [];
    private readonly Button _maximizeButton = new();
    private readonly ComboBox _profileSelector = new();
    private readonly Label _activeProfileDetails = new();
    private readonly Label _profileName = new();
    private readonly Label _statusLabel = new();
    private readonly Label _modsProfileLabel = new();
    private readonly ListBox _profileList = new();
    private readonly ListBox _serverList = new();
    private readonly Label _serverStatus = new();
    private readonly Dictionary<string, Image> _profileIcons = new(StringComparer.Ordinal);
    private readonly HashSet<string> _invalidProfileIcons = new(StringComparer.Ordinal);
    private readonly ListBox _modsList = new();
    private readonly Button _toggleModButton = new();
    private readonly Button _checkModUpdatesButton = new();
    private readonly SkinPreview3D _skinPreview = new();
    private readonly SkinPreview3D _playSkinPreview = new();
    private readonly Label _skinFileLabel = new();
    private readonly ComboBox _skinModelSelector = new();
    private readonly ComboBox _savedSkinsSelector = new();
    private readonly LaunchButton _launchButton = new();
    private readonly Button _heroLaunchButton = new();
    private readonly Button _loginButton = new();
    private readonly System.Windows.Forms.Timer _pageTimer = new() { Interval = 16 };
    private readonly Stopwatch _pageClock = new();
    private Panel? _transitionPage;
    private readonly ToolTip _accountToolTip = new();
    private readonly CancellationTokenSource _closing = new();
    private CancellationTokenSource? _accountHeadLoad;
    private readonly ActivityStrip _progressBar = new();
    private readonly CheckBox _showGameConsole = new();
    private readonly CheckBox _showDiscordActivity = new();
    private readonly CheckBox _showDiscordServer = new();
    private readonly CheckBox _startWithWindows = new();
    private readonly CheckBox _minimizeOnGameStart = new();
    private readonly ComboBox _startMode = new();
    private readonly ComboBox _themeSelector = new();
    private readonly ComboBox _introAnimationSelector = new();
    private readonly TextBox _javaPath = new();
    private readonly Button _chooseJavaButton = new();
    private readonly Button _automaticJavaButton = new();
    private readonly Label _discordStatus = new();
    private readonly Label _homeProfileValue = new();
    private readonly Label _homeVersionValue = new();
    private readonly Label _homeModsValue = new();
    private readonly Label _homeRecentValue = new();
    private readonly Label _homeAccountValue = new();
    private readonly Label _homeAccountHint = new();
    private readonly Label _accountStatusValue = new();
    private readonly PictureBox _homeAvatar = new();
    private readonly Button _homeLaunchButton = new();
    private readonly Label _releaseTitle = new();
    private readonly TextBox _releaseNotes = new();
    private readonly Button _releasePageButton = new();
    private PlayStagePanel? _playStage;
    private DiscordPresence? _discordPresence;
    private int _discordGeneration;
    private readonly Dictionary<Guid, (string Version, long Started)> _runningGames = [];
    private readonly Dictionary<Guid, string> _runningGameProfiles = [];
    private readonly Dictionary<Guid, ServerPresenceBridge> _serverBridges = [];
    private readonly Dictionary<Guid, BadgeBridge> _badgeBridges = [];
    private readonly Dictionary<Guid, string> _gameServers = [];
    private readonly System.Windows.Forms.Timer _introTimer = new() { Interval = 16 };
    private readonly Stopwatch _introClock = new();
    private LauncherState _state = new();
    private List<string> _versions = [];
    private CmlLib.Core.Auth.MSession? _session;
    private string? _selectedSkinPath;
    private string? _selectedSkinName;
    private bool _refreshingProfiles;
    private bool _refreshingSettings;
    private bool _refreshingSkinLibrary;
    private bool _busy;
    private string _activePageName = "home";

    public LauncherForm()
    {
        Text = "ZERO CLIENT";
        StartPosition = FormStartPosition.CenterScreen;
        FormBorderStyle = FormBorderStyle.None;
        MinimumSize = new Size(1050, 680);
        Size = new Size(1200, 760);
        BackColor = CanvasColor;
        ForeColor = Color.White;
        Font = new Font("Segoe UI", 10);
        AutoScaleMode = AutoScaleMode.Dpi;
        _state = _profileStore.Load();
        _state.FavoriteServers ??= [];
        _state.RecentProfileIds ??= [];
        _currentTheme = _state.Theme;
        WindowState = _state.StartFullscreen ? FormWindowState.Maximized : FormWindowState.Normal;
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                 ControlStyles.ResizeRedraw, true);

        BuildShell();
        BuildPages();
        _profileSelector.SelectedIndexChanged += (_, _) => SelectActiveProfile();
        _profileList.SelectedIndexChanged += (_, _) => SelectActiveProfileFromList();
        _loginButton.Click += async (_, _) => await AuthenticateAsync();
        _launchButton.Click += async (_, _) => await LaunchSelectedProfileAsync();
        Resize += (_, _) => UpdateMaximizeButton();
        Load += async (_, _) => await InitializeAsync();
        Shown += async (_, _) => await CheckForLauncherUpdateAsync();

        if (_state.IntroAnimation == LauncherIntroAnimation.Fade && SystemInformation.UIEffectsEnabled)
        {
            Opacity = 0.08;
            _introTimer.Tick += (_, _) => AnimateOpening();
            Shown += (_, _) =>
            {
                _introClock.Restart();
                _introTimer.Start();
            };
        }
    }

    private void AnimateOpening()
    {
        double progress = Math.Min(1, _introClock.Elapsed.TotalMilliseconds / 700);
        double eased = 1 - Math.Pow(1 - progress, 3);
        Opacity = 0.08 + 0.92 * eased;
        if (progress >= 1)
        {
            _introTimer.Stop();
            _introClock.Stop();
        }
    }

    private async Task CheckForLauncherUpdateAsync()
    {
        UpdateProgressForm? window = null;
        bool finished = false;
        var progress = new Progress<LauncherUpdateProgress>(update =>
        {
            if (finished || IsDisposed || Disposing) return;
            if (window is null)
            {
                window = new UpdateProgressForm();
                window.Show(this);
            }
            if (!window.IsDisposed) window.ShowProgress(update);
        });
        try
        {
            var result = await LauncherUpdater.CheckAndDownloadAsync(
                _closing.Token, progress: progress, releaseFound: ShowReleaseNotes);
            if (result == LauncherUpdateResult.NotApplicable && _releasePageButton.Tag is null)
            {
                try
                {
                    ShowReleaseNotes(await LauncherUpdater.GetLatestReleaseAsync(_closing.Token));
                }
                catch (Exception exception) when (exception is HttpRequestException or IOException or
                                                   InvalidDataException or System.Text.Json.JsonException or
                                                   TaskCanceledException)
                {
                    Trace.TraceWarning("Release-Änderungen konnten nicht geladen werden: {0}", exception.Message);
                    _releaseTitle.Text = "Release-Änderungen nicht verfügbar";
                    _releaseNotes.Text = "Die GitHub-Releaseinformationen konnten nicht geladen werden.";
                }
            }
            if (result == LauncherUpdateResult.Ready && !IsDisposed)
            {
                if (window is { IsDisposed: false }) window.ShowCompleted();
                SetStatus("Launcher-Update heruntergeladen. Es wird beim nächsten Start installiert.");
            }
        }
        catch (OperationCanceledException) when (_closing.IsCancellationRequested)
        {
        }
        catch (Exception exception) when (exception is HttpRequestException or IOException or
                                           UnauthorizedAccessException or InvalidDataException or
                                           InvalidOperationException or System.Text.Json.JsonException or
                                           TaskCanceledException)
        {
            Trace.TraceWarning("Launcher-Update: {0}", exception.Message);
            if (!IsDisposed && !_closing.IsCancellationRequested)
            {
                if (_releasePageButton.Tag is null)
                {
                    _releaseTitle.Text = "Release-Änderungen nicht verfügbar";
                    _releaseNotes.Text = "Die GitHub-Releaseinformationen konnten nicht geladen werden.";
                }
                if (window is { IsDisposed: false }) window.ShowFailure(exception.Message);
                SetStatus("Launcher-Update konnte nicht geprüft oder heruntergeladen werden.");
            }
        }
        finally
        {
            finished = true;
        }
    }

    private void ShowReleaseNotes(LauncherUpdater.ReleaseInfo release)
    {
        if (IsDisposed || Disposing) return;
        _releaseTitle.Text = string.IsNullOrWhiteSpace(release.Name)
            ? $"ZERO CLIENT {release.Version.ToString(3)}"
            : release.Name;
        string notes = release.Body?.Trim() ?? "";
        if (notes.Length == 0) notes = "Für diese Version wurden keine Änderungsnotizen bereitgestellt.";
        if (notes.Length > 8000) notes = notes[..7997].TrimEnd() + "...";
        _releaseNotes.Text = notes;
        _releasePageButton.Tag = release.ReleasePageUrl;
        _releasePageButton.Enabled = true;
    }

    private void OpenReleasePage()
    {
        if (_releasePageButton.Tag is not Uri uri) return;
        try
        {
            Process.Start(new ProcessStartInfo(uri.AbsoluteUri) { UseShellExecute = true });
        }
        catch (Exception exception) when (exception is InvalidOperationException or
                                           System.ComponentModel.Win32Exception or
                                           UnauthorizedAccessException)
        {
            ShowError("Release-Seite konnte nicht geöffnet werden", exception);
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing && !IsDisposed)
        {
            _closing.Cancel();
            _closing.Dispose();
            _loginButton.Image?.Dispose();
            foreach (var icon in _profileIcons.Values) icon.Dispose();
            _profileIcons.Clear();
            _accountToolTip.Dispose();
            _introTimer.Dispose();
            _pageTimer.Dispose();
            _discordPresence?.Dispose();
            StopServerBridges();
            foreach (var bridge in _badgeBridges.Values) bridge.Dispose();
            _badgeBridges.Clear();
        }
        base.Dispose(disposing);
    }

    private void BuildShell()
    {
        var sidebar = new Panel
        {
            Dock = DockStyle.Left,
            Width = 220,
            BackColor = SidebarColor,
            Padding = new Padding(14, 18, 14, 16)
        };

        var brand = new Panel
        {
            Dock = DockStyle.Top,
            Height = 92
        };
        brand.Controls.Add(new Label
        {
            Text = "ZERO",
            ForeColor = Color.White,
            Font = new Font("Segoe UI Black", 22, FontStyle.Bold),
            AutoSize = true,
            Location = new Point(4, 3)
        });
        brand.Controls.Add(new Label
        {
            Text = "CLIENT",
            ForeColor = BlueAccentColor,
            Font = new Font("Segoe UI Semibold", 9, FontStyle.Bold),
            AutoSize = true,
            Location = new Point(5, 39)
        });
        brand.Controls.Add(new Label
        {
            Text = "MINECRAFT LAUNCHER",
            ForeColor = MutedColor,
            Font = new Font("Segoe UI", 7, FontStyle.Bold),
            AutoSize = true,
            Location = new Point(6, 62)
        });

        var nav = new Panel { Dock = DockStyle.Top, Height = 392 };
        AddNavigationButton(nav, "Home", "home");
        AddNavigationButton(nav, "Play", "launch");
        AddNavigationButton(nav, "Mods", "mods");
        AddNavigationButton(nav, "Cosmetics", "skins");
        AddNavigationButton(nav, "Accounts", "accounts");
        AddNavigationButton(nav, "Profiles", "profiles");
        AddNavigationButton(nav, "Settings", "settings");

        _loginButton.Text = "Microsoft anmelden";
        _loginButton.Dock = DockStyle.Top;
        _loginButton.Height = 52;
        StyleButton(_loginButton, isPrimary: false);
        _loginButton.AutoEllipsis = true;
        _loginButton.TextImageRelation = TextImageRelation.ImageBeforeText;
        _loginButton.Margin = new Padding(0, 2, 0, 0);
        var accountArea = new Panel { Dock = DockStyle.Bottom, Height = 116, Padding = new Padding(0, 0, 0, 4) };
        var accountContent = new Panel { Dock = DockStyle.Fill };
        accountArea.Controls.Add(new Label
        {
            Text = "DEIN MINECRAFT-KONTO",
            Dock = DockStyle.Top,
            Height = 24,
            ForeColor = MutedColor,
            Font = new Font("Segoe UI", 8, FontStyle.Bold),
            TextAlign = ContentAlignment.MiddleLeft
        });
        accountArea.Controls.Add(accountContent);
        accountContent.Controls.Add(_loginButton);
        var versionLabel = new Label
        {
            Text = $"ZERO CLIENT  ·  {Application.ProductVersion}",
            Dock = DockStyle.Bottom,
            Height = 24,
            ForeColor = MutedColor,
            Font = new Font("Segoe UI", 8),
            TextAlign = ContentAlignment.MiddleLeft
        };
        accountContent.Controls.Add(versionLabel);

        sidebar.Controls.Add(accountArea);
        sidebar.Controls.Add(nav);
        sidebar.Controls.Add(brand);

        var content = new Panel { Dock = DockStyle.Fill, BackColor = CanvasColor };
        var header = new TableLayoutPanel
        {
            Dock = DockStyle.Top,
            Height = 64,
            Padding = new Padding(24, 8, 16, 8),
            ColumnCount = 3,
            RowCount = 1,
            BackColor = CanvasColor
        };
        header.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 34));
        header.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 66));
        header.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 138));
        header.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

        var headerBrand = new Panel { Dock = DockStyle.Fill };
        headerBrand.Controls.Add(new Label
        {
            Text = "Welcome back.",
            ForeColor = Color.White,
            Font = new Font("Segoe UI Semibold", 15, FontStyle.Bold),
            Location = new Point(0, 4),
            AutoSize = true
        });
        headerBrand.Controls.Add(new Label
        {
            Text = "Ready for your next adventure?",
            ForeColor = MutedColor,
            Font = new Font("Segoe UI", 8),
            Location = new Point(1, 31),
            AutoSize = true
        });
        headerBrand.MouseDown += BeginWindowDrag;
        foreach (Control child in headerBrand.Controls)
        {
            child.MouseDown += BeginWindowDrag;
        }

        header.Controls.Add(headerBrand, 0, 0);
        var search = new TextBox
        {
            Dock = DockStyle.Fill,
            PlaceholderText = "Suche nach Mods, Servern oder mehr...",
            BackColor = SecondaryColor,
            ForeColor = Color.White,
            BorderStyle = BorderStyle.FixedSingle,
            Margin = new Padding(12, 5, 12, 5)
        };
        search.KeyDown += (_, e) =>
        {
            if (e.KeyCode != Keys.Enter || search.Text.Trim().Length == 0) return;
            e.SuppressKeyPress = true;
            NavigateTo("mods");
            SetStatus($"Mod-Suche: {search.Text.Trim()}");
        };
        header.Controls.Add(search, 1, 0);
        var windowButtons = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            FlowDirection = FlowDirection.LeftToRight,
            WrapContents = false,
            Margin = new Padding(0),
            Padding = new Padding(0, 4, 0, 0),
            BackColor = CanvasColor
        };
        windowButtons.Controls.Add(CreateWindowButton("—", () => WindowState = FormWindowState.Minimized));
        _maximizeButton.Text = "□";
        ConfigureWindowButton(_maximizeButton, ToggleMaximize);
        windowButtons.Controls.Add(_maximizeButton);
        windowButtons.Controls.Add(CreateWindowButton("×", Close, true));
        header.Controls.Add(windowButtons, 2, 0);

        var pageHost = new Panel { Dock = DockStyle.Fill, Padding = new Padding(14, 10, 14, 14) };
        foreach (var name in new[] { "home", "launch", "profiles", "servers", "mods", "packs", "skins", "accounts", "settings", "info" })
        {
            var page = new Panel { Dock = DockStyle.Fill, Visible = false, BackColor = CanvasColor };
            _pages.Add(name, page);
            pageHost.Controls.Add(page);
        }

        var bottomBar = new TableLayoutPanel
        {
            Dock = DockStyle.Bottom,
            Height = 72,
            Padding = new Padding(24, 8, 24, 8),
            ColumnCount = 4,
            RowCount = 1,
            BackColor = CanvasColor
        };
        bottomBar.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 58));
        bottomBar.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 20));
        bottomBar.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 230));
        bottomBar.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 174));
        bottomBar.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

        _statusLabel.Text = "ZERO CLIENT wird vorbereitet …";
        _statusLabel.Dock = DockStyle.Fill;
        _statusLabel.ForeColor = MutedColor;
        _statusLabel.TextAlign = ContentAlignment.MiddleLeft;
        _statusLabel.AutoEllipsis = true;
        bottomBar.Controls.Add(_statusLabel, 0, 0);

        var ready = new Label
        {
            Text = "●  Spielbereit",
            Dock = DockStyle.Fill,
            ForeColor = SuccessColor,
            Font = new Font("Segoe UI Semibold", 9, FontStyle.Bold),
            TextAlign = ContentAlignment.MiddleCenter
        };
        bottomBar.Controls.Add(ready, 1, 0);

        _profileSelector.DropDownStyle = ComboBoxStyle.DropDownList;
        _profileSelector.FlatStyle = FlatStyle.Flat;
        _profileSelector.BackColor = SecondaryColor;
        _profileSelector.ForeColor = Color.White;
        _profileSelector.Font = new Font("Segoe UI Semibold", 10, FontStyle.Bold);
        _profileSelector.Dock = DockStyle.Fill;
        _profileSelector.Margin = new Padding(0, 8, 10, 8);
        _profileSelector.AccessibleName = "Minecraft-Version";
        bottomBar.Controls.Add(_profileSelector, 2, 0);

        _launchButton.Text = "SPIEL STARTEN";
        _launchButton.Dock = DockStyle.Fill;
        _launchButton.Margin = new Padding(0, 6, 0, 6);
        _launchButton.Enabled = false;
        bottomBar.Controls.Add(_launchButton, 3, 0);

        content.Controls.Add(bottomBar);
        content.Controls.Add(pageHost);
        content.Controls.Add(header);
        Controls.Add(content);
        Controls.Add(sidebar);
    }

    private void AddNavigationButton(Control parent, string text, string pageName)
    {
        string symbol = pageName switch
        {
            "home" => "⌂",
            "launch" => "✦",
            "profiles" => "▣",
            "servers" => "◎",
            "mods" => "▦",
            "packs" => "◇",
            "skins" => "◉",
            "accounts" => "●",
            "settings" => "⚙",
            _ => "•"
        };
        var button = new Button
        {
            Text = $"{symbol}    {text}",
            Tag = pageName,
            Dock = DockStyle.Top,
            Height = 48,
            TextAlign = ContentAlignment.MiddleLeft,
            Padding = new Padding(12, 0, 0, 0),
            Font = new Font("Segoe UI Semibold", 10, FontStyle.Bold),
            FlatStyle = FlatStyle.Flat,
            BackColor = SidebarColor,
            ForeColor = MutedColor,
            Cursor = Cursors.Hand
        };
        button.FlatAppearance.BorderSize = 0;
        button.FlatAppearance.MouseOverBackColor = AccentSoftColor;
        button.MouseEnter += (_, _) =>
        {
            button.BackColor = AccentSoftColor;
            button.ForeColor = BlueAccentColor;
        };
        button.MouseLeave += (_, _) =>
        {
            bool selected = string.Equals(button.Tag as string, _activePageName, StringComparison.Ordinal);
            button.BackColor = selected ? AccentSoftColor : SidebarColor;
            button.ForeColor = selected ? Color.White : MutedColor;
        };
        button.Click += (_, _) => NavigateTo(pageName);
        _navigationButtons.Add(button);
        parent.Controls.Add(button);
        parent.Controls.SetChildIndex(button, 0);
    }

    private void BuildPages()
    {
        BuildHomePage();
        BuildPlayPage();
        BuildProfilesPage();
        BuildServersPage();
        BuildModsPage();
        BuildPacksPage();
        BuildSkinsPage();
        BuildSettingsPage();
        BuildInfoPage();
        BuildAccountsPage();
        NavigateTo("home");
    }

    private static Button CreateWindowButton(string text, Action click, bool close = false)
    {
        var button = new Button { Text = text };
        ConfigureWindowButton(button, click, close);
        return button;
    }

    private static void ConfigureWindowButton(Button button, Action click, bool close = false)
    {
        button.Size = new Size(36, 34);
        button.Margin = new Padding(2, 0, 2, 0);
        button.FlatStyle = FlatStyle.Flat;
        button.FlatAppearance.BorderSize = 0;
        button.FlatAppearance.MouseOverBackColor = close
            ? ErrorColor
            : SecondaryColor;
        button.BackColor = CanvasColor;
        button.ForeColor = Color.White;
        button.Font = new Font("Segoe UI", close ? 16 : 12, FontStyle.Regular);
        button.Cursor = Cursors.Hand;
        button.Click += (_, _) => click();
    }

    private void ToggleMaximize()
    {
        WindowState = WindowState == FormWindowState.Maximized
            ? FormWindowState.Normal
            : FormWindowState.Maximized;
        UpdateMaximizeButton();
    }

    private void UpdateMaximizeButton()
    {
        if (_maximizeButton.IsDisposed) return;
        _maximizeButton.Text = WindowState == FormWindowState.Maximized ? "❐" : "□";
    }

    private void BeginWindowDrag(object? sender, MouseEventArgs e)
    {
        if (e.Button != MouseButtons.Left) return;
        ReleaseCapture();
        SendMessage(Handle, WmNcLButtonDown, (IntPtr)HtCaption, IntPtr.Zero);
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        int cornerPreference = DwmRoundCorners;
        try
        {
            _ = DwmSetWindowAttribute(Handle, DwmWindowCornerPreference, ref cornerPreference, sizeof(int));
        }
        catch (DllNotFoundException)
        {
        }
        catch (EntryPointNotFoundException)
        {
        }
    }

    protected override void WndProc(ref Message message)
    {
        const int WmNcHitTest = 0x0084;
        if (message.Msg == WmNcHitTest && WindowState != FormWindowState.Maximized)
        {
            const int resizeBorder = 6;
            Point point = PointToClient(Cursor.Position);
            bool left = point.X <= resizeBorder;
            bool right = point.X >= ClientSize.Width - resizeBorder;
            bool top = point.Y <= resizeBorder;
            bool bottom = point.Y >= ClientSize.Height - resizeBorder;
            int hit = (left, right, top, bottom) switch
            {
                (true, _, true, _) => 13,
                (_, true, true, _) => 14,
                (true, _, _, true) => 16,
                (_, true, _, true) => 17,
                (true, _, _, _) => 10,
                (_, true, _, _) => 11,
                (_, _, true, _) => 12,
                (_, _, _, true) => 15,
                _ => 1
            };
            if (hit != 1)
            {
                message.Result = (IntPtr)hit;
                return;
            }
        }

        base.WndProc(ref message);
    }

    private static Image LoadBrandLogo()
    {
        using Stream stream = typeof(LauncherForm).Assembly.GetManifestResourceStream(
            "MinecraftClient.Assets.ZeroClientLogo.png") ??
            throw new InvalidOperationException("Das eingebettete ZERO CLIENT-Logo fehlt.");
        using var source = Image.FromStream(stream);
        return new Bitmap(source);
    }

    private void BuildHomePage()
    {
        var page = _pages["home"];
        AddPageHeading(page, "Your Minecraft hub", "Your next adventure starts here.");

        var dashboard = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            Padding = new Padding(8, 4, 8, 8),
            BackColor = CanvasColor,
            ColumnCount = 1,
            RowCount = 2,
            Margin = new Padding(0)
        };
        dashboard.RowStyles.Add(new RowStyle(SizeType.Percent, 54));
        dashboard.RowStyles.Add(new RowStyle(SizeType.Percent, 46));

        var hero = CreateCard(225);
        hero.Dock = DockStyle.Fill;
        hero.Margin = new Padding(0, 0, 0, 14);
        hero.Padding = new Padding(24);
        var heroLayout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            BackColor = CardColor,
            ColumnCount = 2,
            RowCount = 1
        };
        heroLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 63));
        heroLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 37));
        heroLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

        var heroCopy = new Panel { Dock = DockStyle.Fill, BackColor = CardColor };
        heroCopy.Controls.Add(new Label
        {
            Text = "ZERO CLIENT",
            ForeColor = BlueAccentColor,
            Font = new Font("Segoe UI Semibold", 9, FontStyle.Bold),
            Location = new Point(0, 4),
            AutoSize = true
        });
        heroCopy.Controls.Add(new Label
        {
            Text = "Your Minecraft experience starts here.",
            ForeColor = Color.White,
            Font = new Font("Segoe UI Semibold", 20, FontStyle.Bold),
            Location = new Point(0, 32),
            Size = new Size(460, 64)
        });
        heroCopy.Controls.Add(new Label
        {
            Text = "A launcher built around your worlds, profiles and favorite mods.",
            ForeColor = MutedColor,
            Font = new Font("Segoe UI", 9),
            Location = new Point(2, 105),
            Size = new Size(450, 42)
        });
        _homeAvatar.Size = new Size(42, 42);
        _homeAvatar.Location = new Point(2, 148);
        _homeAvatar.SizeMode = PictureBoxSizeMode.Zoom;
        _homeAvatar.BackColor = SecondaryColor;
        using (var avatarPath = CardPanel.CreateRoundedPath(new Rectangle(0, 0, 42, 42), 21))
        {
            _homeAvatar.Region = new Region(avatarPath);
        }
        heroCopy.Controls.Add(_homeAvatar);
        var accountDetail = new Label
        {
            Text = "Minecraft account",
            ForeColor = MutedColor,
            Font = new Font("Segoe UI", 8),
            Location = new Point(56, 148),
            Size = new Size(290, 20)
        };
        heroCopy.Controls.Add(accountDetail);
        _homeAccountHint.Text = "Sign in to sync your Minecraft profile.";
        _homeAccountHint.ForeColor = Color.White;
        _homeAccountHint.Font = new Font("Segoe UI Semibold", 9, FontStyle.Bold);
        _homeAccountHint.Location = new Point(56, 167);
        _homeAccountHint.Size = new Size(330, 20);
        heroCopy.Controls.Add(_homeAccountHint);
        heroLayout.Controls.Add(heroCopy, 0, 0);

        var launchDetails = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            BackColor = SecondaryColor,
            Padding = new Padding(18),
            ColumnCount = 1,
            RowCount = 5
        };
        launchDetails.RowStyles.Add(new RowStyle(SizeType.Absolute, 26));
        launchDetails.RowStyles.Add(new RowStyle(SizeType.Absolute, 40));
        launchDetails.RowStyles.Add(new RowStyle(SizeType.Absolute, 27));
        launchDetails.RowStyles.Add(new RowStyle(SizeType.Absolute, 24));
        launchDetails.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        launchDetails.Controls.Add(CardCaption("ACTIVE PROFILE", 0, 0), 0, 0);
        _homeProfileValue.Text = "Loading profile…";
        _homeProfileValue.ForeColor = Color.White;
        _homeProfileValue.Font = new Font("Segoe UI Semibold", 13, FontStyle.Bold);
        _homeProfileValue.Dock = DockStyle.Fill;
        launchDetails.Controls.Add(_homeProfileValue, 0, 1);
        _homeVersionValue.ForeColor = MutedColor;
        _homeVersionValue.Dock = DockStyle.Fill;
        launchDetails.Controls.Add(_homeVersionValue, 0, 2);
        var readyLabel = new Label
        {
            Text = "●  Installation ready",
            ForeColor = SuccessColor,
            Dock = DockStyle.Fill,
            Font = new Font("Segoe UI", 8, FontStyle.Bold)
        };
        launchDetails.Controls.Add(readyLabel, 0, 3);
        _homeLaunchButton.Text = "PLAY NOW";
        _homeLaunchButton.Dock = DockStyle.Fill;
        _homeLaunchButton.Margin = new Padding(0, 7, 0, 0);
        StyleButton(_homeLaunchButton, true);
        _homeLaunchButton.Click += async (_, _) => await LaunchSelectedProfileAsync();
        launchDetails.Controls.Add(_homeLaunchButton, 0, 4);
        heroLayout.Controls.Add(launchDetails, 1, 0);
        hero.Controls.Add(heroLayout);
        dashboard.Controls.Add(hero, 0, 0);

        var lowerCards = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            BackColor = CanvasColor,
            ColumnCount = 3,
            RowCount = 1,
            Margin = new Padding(0)
        };
        lowerCards.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 38));
        lowerCards.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 32));
        lowerCards.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 30));
        lowerCards.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

        var newsCard = CreateCard(180);
        newsCard.Dock = DockStyle.Fill;
        newsCard.Margin = new Padding(0, 0, 12, 0);
        newsCard.Padding = new Padding(18);
        newsCard.Controls.Add(CardCaption("NEWS", 18, 16));
        newsCard.Controls.Add(new Label
        {
            Text = "Updates for your client",
            ForeColor = Color.White,
            Font = new Font("Segoe UI Semibold", 12, FontStyle.Bold),
            Location = new Point(18, 48),
            AutoSize = true
        });
        newsCard.Controls.Add(new Label
        {
            Text = "See the latest ZERO CLIENT improvements and release notes.",
            ForeColor = MutedColor,
            Location = new Point(18, 82),
            Size = new Size(245, 50)
        });
        var newsButton = new Button { Text = "VIEW UPDATES", Location = new Point(18, 142), Size = new Size(150, 34) };
        StyleButton(newsButton, false);
        newsButton.Click += (_, _) => NavigateTo("info");
        newsCard.Controls.Add(newsButton);
        lowerCards.Controls.Add(newsCard, 0, 0);

        var quickCard = CreateCard(180);
        quickCard.Dock = DockStyle.Fill;
        quickCard.Margin = new Padding(0, 0, 12, 0);
        quickCard.Padding = new Padding(18);
        quickCard.Controls.Add(CardCaption("QUICK ACCESS", 18, 16));
        AddHomeShortcut(quickCard, "MODS", "mods", new Point(18, 50));
        AddHomeShortcut(quickCard, "COSMETICS", "skins", new Point(136, 50));
        AddHomeShortcut(quickCard, "SERVERS", "servers", new Point(18, 99));
        AddHomeShortcut(quickCard, "PROFILES", "profiles", new Point(136, 99));
        lowerCards.Controls.Add(quickCard, 1, 0);

        var statsCard = CreateCard(180);
        statsCard.Dock = DockStyle.Fill;
        statsCard.Margin = new Padding(0);
        statsCard.Padding = new Padding(18);
        statsCard.Controls.Add(CardCaption("YOUR CLIENT", 18, 16));
        _homeModsValue.Location = new Point(18, 52);
        _homeModsValue.Size = new Size(200, 26);
        _homeModsValue.ForeColor = Color.White;
        _homeModsValue.Font = new Font("Segoe UI Semibold", 11, FontStyle.Bold);
        statsCard.Controls.Add(_homeModsValue);
        _homeRecentValue.Location = new Point(18, 88);
        _homeRecentValue.Size = new Size(200, 48);
        _homeRecentValue.ForeColor = MutedColor;
        _homeRecentValue.Font = new Font("Segoe UI", 8);
        statsCard.Controls.Add(_homeRecentValue);
        _homeAccountValue.Location = new Point(18, 144);
        _homeAccountValue.Size = new Size(200, 24);
        _homeAccountValue.ForeColor = BlueAccentColor;
        _homeAccountValue.Font = new Font("Segoe UI", 8, FontStyle.Bold);
        statsCard.Controls.Add(_homeAccountValue);
        lowerCards.Controls.Add(statsCard, 2, 0);

        dashboard.Controls.Add(lowerCards, 0, 1);
        page.Controls.Add(dashboard);
        RefreshHomeDashboard();
    }

    private void AddHomeShortcut(Control parent, string text, string pageName, Point location)
    {
        var button = new Button { Text = text, Location = location, Size = new Size(108, 38) };
        StyleButton(button, false);
        button.Click += (_, _) => NavigateTo(pageName);
        parent.Controls.Add(button);
    }

    private void RefreshHomeDashboard()
    {
        if (!_pages.ContainsKey("home")) return;
        var profile = GetActiveProfile();
        _homeProfileValue.Text = profile?.Name ?? "No profile selected";
        _homeVersionValue.Text = profile is null
            ? "Create a profile to get started."
            : $"Minecraft {profile.MinecraftVersion}  ·  {profile.Loader}  ·  {GetRamLabel(profile.MaximumRamMb)}";
        _homeModsValue.Text = $"{_modsList.Items.Count} installed mods";
        LauncherProfile? recent = GetProfilesByRecency().FirstOrDefault();
        _homeRecentValue.Text = recent is null
            ? "No recent activity yet."
            : $"Recent: {recent.Name}\r\n{recent.MinecraftVersion}";
        _homeAccountValue.Text = _session is null ? "Account not connected" : $"Signed in: {_session.Username}";
        _homeAccountHint.Text = _session is null
            ? "Sign in to sync your Minecraft profile."
            : $"Signed in as {_session.Username}.";
        _homeLaunchButton.Enabled = _launchButton.Enabled;
        _accountStatusValue.Text = _session is null
            ? "Not connected to a Minecraft account."
            : $"Signed in as {_session.Username}.";

        Image? existing = _homeAvatar.Image;
        _homeAvatar.Image = _loginButton.Image is null ? null : (Image)_loginButton.Image.Clone();
        existing?.Dispose();
    }

    private void BuildAccountsPage()
    {
        var page = _pages["accounts"];
        AddPageHeading(page, "Accounts", "Manage the Microsoft account used to launch Minecraft.");
        var card = CreateCard(230);
        card.Dock = DockStyle.Top;
        card.Margin = new Padding(8, 8, 8, 14);
        card.Padding = new Padding(24);
        card.Controls.Add(CardCaption("MICROSOFT ACCOUNT", 24, 20));
        _accountStatusValue.Text = "Not connected to a Minecraft account.";
        _accountStatusValue.ForeColor = Color.White;
        _accountStatusValue.Font = new Font("Segoe UI Semibold", 13, FontStyle.Bold);
        _accountStatusValue.Location = new Point(24, 62);
        _accountStatusValue.Size = new Size(700, 32);
        card.Controls.Add(_accountStatusValue);
        card.Controls.Add(new Label
        {
            Text = "Sign in with the Microsoft account that owns Minecraft Java Edition. Your account is only used for authentication and game launch.",
            ForeColor = MutedColor,
            Location = new Point(24, 104),
            Size = new Size(720, 48)
        });
        var signIn = new Button { Text = "Microsoft anmelden", Location = new Point(24, 166), Size = new Size(220, 42) };
        StyleButton(signIn, true);
        signIn.Click += async (_, _) => await AuthenticateAsync();
        card.Controls.Add(signIn);
        page.Controls.Add(card);
    }

    private void BuildPlayPage()
    {
        var page = _pages["launch"];
        var dashboard = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            BackColor = CanvasColor,
            ColumnCount = 1,
            RowCount = 2,
            Padding = new Padding(6)
        };
        dashboard.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        dashboard.RowStyles.Add(new RowStyle(SizeType.Absolute, 174));

        var stage = new PlayStagePanel
        {
            Dock = DockStyle.Fill,
            Margin = new Padding(0, 0, 0, 14)
        };
        _playStage = stage;
        var stageLayout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 1,
            BackColor = Color.Transparent,
            Padding = new Padding(26, 18, 26, 18)
        };
        stageLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        stageLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

        var heroText = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            BackColor = Color.Transparent,
            ColumnCount = 1,
            RowCount = 9,
            Margin = new Padding(0)
        };
        heroText.RowStyles.Add(new RowStyle(SizeType.Percent, 50));
        heroText.RowStyles.Add(new RowStyle(SizeType.Absolute, 25));
        heroText.RowStyles.Add(new RowStyle(SizeType.Absolute, 62));
        heroText.RowStyles.Add(new RowStyle(SizeType.Absolute, 38));
        heroText.RowStyles.Add(new RowStyle(SizeType.Absolute, 25));
        heroText.RowStyles.Add(new RowStyle(SizeType.Absolute, 23));
        heroText.RowStyles.Add(new RowStyle(SizeType.Absolute, 58));
        heroText.RowStyles.Add(new RowStyle(SizeType.Absolute, 5));
        heroText.RowStyles.Add(new RowStyle(SizeType.Percent, 50));
        heroText.Controls.Add(new Label
        {
            Dock = DockStyle.Fill,
            Text = "●   WILLKOMMEN ZURÜCK!",
            ForeColor = BlueAccentColor,
            Font = new Font("Segoe UI Semibold", 9, FontStyle.Bold),
            TextAlign = ContentAlignment.MiddleLeft
        }, 0, 1);
        heroText.Controls.Add(new Label
        {
            Text = "ZERO CLIENT",
            Dock = DockStyle.Fill,
            ForeColor = Color.White,
            Font = new Font("Segoe UI Black", 44, FontStyle.Bold),
            AutoEllipsis = true,
            TextAlign = ContentAlignment.MiddleLeft,
            UseCompatibleTextRendering = false
        }, 0, 2);
        heroText.Controls.Add(new Label
        {
            Text = "Bereit für dein nächstes Abenteuer?",
            Dock = DockStyle.Fill,
            ForeColor = Color.White,
            Font = new Font("Segoe UI Semibold", 20, FontStyle.Bold),
            AutoEllipsis = true,
            TextAlign = ContentAlignment.MiddleLeft
        }, 0, 3);
        _profileName.Dock = DockStyle.Fill;
        _profileName.ForeColor = Color.White;
        _profileName.Font = new Font("Segoe UI Semibold", 10, FontStyle.Bold);
        _profileName.AutoEllipsis = true;
        _profileName.TextAlign = ContentAlignment.MiddleLeft;
        heroText.Controls.Add(_profileName, 0, 4);
        _activeProfileDetails.Dock = DockStyle.Fill;
        _activeProfileDetails.ForeColor = BlueAccentColor;
        _activeProfileDetails.Font = new Font("Segoe UI Semibold", 10, FontStyle.Bold);
        _activeProfileDetails.TextAlign = ContentAlignment.MiddleLeft;
        _activeProfileDetails.AutoEllipsis = true;
        heroText.Controls.Add(_activeProfileDetails, 0, 5);
        var launchArea = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            Margin = new Padding(0),
            BackColor = Color.Transparent,
            ColumnCount = 1,
            RowCount = 1
        };
        launchArea.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        launchArea.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

        _heroLaunchButton.Text = "▶   Jetzt Spielen";
        _heroLaunchButton.Dock = DockStyle.Fill;
        _heroLaunchButton.Margin = new Padding(0, 4, 0, 4);
        _heroLaunchButton.MaximumSize = new Size(206, 0);
        _heroLaunchButton.Enabled = false;
        StyleActionButton(_heroLaunchButton, true);
        _heroLaunchButton.Click += async (_, _) => await LaunchSelectedProfileAsync();
        launchArea.Controls.Add(_heroLaunchButton, 0, 0);

        _profileSelector.DrawMode = DrawMode.OwnerDrawFixed;
        _profileSelector.ItemHeight = 25;
        _profileSelector.AccessibleName = "Aktives Minecraft-Profil";
        _profileSelector.DrawItem += DrawSelectedProfile;
        heroText.Controls.Add(launchArea, 0, 6);

        _progressBar.Dock = DockStyle.Fill;
        _progressBar.Margin = new Padding(0);
        _progressBar.Visible = false;
        heroText.Controls.Add(_progressBar, 0, 7);
        stageLayout.Controls.Add(heroText, 0, 0);

        stage.Controls.Add(stageLayout);
        dashboard.Controls.Add(stage, 0, 0);

        var shortcuts = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            Margin = new Padding(0),
            ColumnCount = 3,
            RowCount = 1,
            BackColor = CanvasColor
        };
        shortcuts.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 33.33f));
        shortcuts.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 33.33f));
        shortcuts.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 33.34f));
        var links = new[]
        {
            ("✦   TOP MODS", "Sodium · Performance", "mods"),
            ("✦   TOP MODS", "Iris Shaders · Grafik", "mods"),
            ("✦   TOP MODS", "Litematica · Building", "mods")
        };
        for (int i = 0; i < links.Length; i++)
        {
            var (text, description, destination) = links[i];
            var card = new CardPanel
            {
                Dock = DockStyle.Fill,
                BackColor = CardColor,
                Padding = new Padding(0),
                Margin = new Padding(0, 0, i == links.Length - 1 ? 0 : 12, 0)
            };
            var content = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                BackColor = Color.Transparent,
                ColumnCount = 1,
                RowCount = 3
            };
            content.RowStyles.Add(new RowStyle(SizeType.Absolute, 94));
            content.RowStyles.Add(new RowStyle(SizeType.Absolute, 34));
            content.RowStyles.Add(new RowStyle(SizeType.Absolute, 38));
            content.Controls.Add(new Label
            {
                Text = "MINECRAFT MOD",
                Dock = DockStyle.Fill,
                ForeColor = BlueAccentColor,
                Font = new Font("Segoe UI Semibold", 10, FontStyle.Bold),
                UseMnemonic = false,
                AutoEllipsis = true,
                TextAlign = ContentAlignment.BottomLeft,
                Padding = new Padding(12, 0, 12, 8)
            }, 0, 0);
            content.Controls.Add(new Label
            {
                Text = description,
                Dock = DockStyle.Fill,
                ForeColor = MutedColor,
                Font = new Font("Segoe UI", 9),
                AutoEllipsis = true,
                TextAlign = ContentAlignment.MiddleLeft,
                Padding = new Padding(12, 0, 12, 0)
            }, 0, 1);
            var button = new Button
            {
                Text = "↓",
                Dock = DockStyle.Fill,
                Margin = new Padding(12, 0, 12, 8)
            };
            StyleButton(button, false);
            button.Click += (_, _) => NavigateTo(destination);
            content.Controls.Add(button, 0, 2);
            card.Controls.Add(content);
            shortcuts.Controls.Add(card, i, 0);
        }
        dashboard.Controls.Add(shortcuts, 0, 1);

        page.Controls.Add(dashboard);
    }

    private void BuildInfoPage()
    {
        var page = _pages["info"];
        AddPageHeading(page, "Info", "Über ZERO CLIENT und die verwendeten Dienste.");
        var card = CreateCard(520);
        card.Dock = DockStyle.Fill;
        card.Margin = new Padding(8);
        card.Padding = new Padding(24);
        var layout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 8,
            BackColor = CardColor
        };
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 34));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 42));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 46));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 56));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 30));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 42));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 48));
        layout.Controls.Add(CardCaption("ZERO CLIENT", 0, 0), 0, 0);
        layout.Controls.Add(new Label
        {
            Text = "Minecraft Java Edition mit modernen Profilen und Mod-Management.",
            ForeColor = Color.White,
            Dock = DockStyle.Fill
        }, 0, 1);
        layout.Controls.Add(new Label
        {
            Text = "Spieler-Badges benötigen eine aktive Internetverbindung.",
            ForeColor = MutedColor,
            Dock = DockStyle.Fill
        }, 0, 2);
        layout.Controls.Add(new Label
        {
            Text = "Minecraft und Mojang sind Marken von Mojang Studios. ZERO CLIENT ist ein unabhängiger Launcher.",
            ForeColor = MutedColor,
            Dock = DockStyle.Fill
        }, 0, 3);
        _releaseTitle.Text = "Release-Änderungen werden geladen …";
        _releaseTitle.ForeColor = BlueAccentColor;
        _releaseTitle.Font = new Font("Segoe UI Semibold", 10, FontStyle.Bold);
        _releaseTitle.Dock = DockStyle.Fill;
        layout.Controls.Add(_releaseTitle, 0, 4);
        _releaseNotes.Multiline = true;
        _releaseNotes.ReadOnly = true;
        _releaseNotes.ScrollBars = ScrollBars.Vertical;
        _releaseNotes.BorderStyle = BorderStyle.FixedSingle;
        _releaseNotes.BackColor = SecondaryColor;
        _releaseNotes.ForeColor = Color.White;
        _releaseNotes.Font = new Font("Segoe UI", 9);
        _releaseNotes.Dock = DockStyle.Fill;
        _releaseNotes.Text = "Die neuesten Änderungen werden abgerufen.";
        layout.Controls.Add(_releaseNotes, 0, 5);
        _releasePageButton.Text = "Release im Browser öffnen";
        _releasePageButton.Dock = DockStyle.Fill;
        _releasePageButton.Margin = new Padding(0, 6, 0, 0);
        _releasePageButton.Enabled = false;
        StyleButton(_releasePageButton, isPrimary: false);
        _releasePageButton.Click += (_, _) => OpenReleasePage();
        layout.Controls.Add(_releasePageButton, 0, 6);
        var crashHelp = new Button
        {
            Text = "Crash-Hilfe für aktives Profil",
            Dock = DockStyle.Fill,
            Margin = new Padding(0, 8, 0, 0)
        };
        StyleButton(crashHelp, isPrimary: false);
        crashHelp.Click += (_, _) => AnalyzeProfileCrash();
        layout.Controls.Add(crashHelp, 0, 7);
        card.Controls.Add(layout);
        page.Controls.Add(card);
    }

    private void AnalyzeProfileCrash()
    {
        var profile = GetActiveProfile();
        if (profile is null)
        {
            MessageBox.Show(this, "Wähle zuerst ein Spielprofil aus.",
                "Crash-Hilfe", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }

        try
        {
            string result = CrashDiagnosticAnalyzer.Analyze(_profileStore.GetProfileDirectory(profile));
            MessageBox.Show(this, result, $"Crash-Hilfe — {profile.Name}",
                MessageBoxButtons.OK, MessageBoxIcon.Information);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or InvalidDataException)
        {
            ShowError("Crash-Analyse fehlgeschlagen", exception);
        }
    }

    private void BuildProfilesPage()
    {
        var page = _pages["profiles"];
        AddPageHeading(page, "Deine Profile", "Halte Versionen und Mod-Setups sauber voneinander getrennt.");

        var columns = CreatePageColumns(page, 68);
        var listCard = CreateCard(470);
        listCard.Dock = DockStyle.Fill;
        listCard.Margin = new Padding(0, 0, 14, 0);
        listCard.Padding = new Padding(20);
        var listLayout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 3,
            BackColor = CardColor
        };
        listLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 26));
        listLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 38));
        listLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        var listCaption = CardCaption("INSTALLATIONEN", 0, 0);
        listCaption.Dock = DockStyle.Fill;
        var listDescription = new Label
        {
            Text = "Jedes Profil hat eigene Mods. Zuletzt gestartete Profile erscheinen zuerst.",
            ForeColor = MutedColor,
            Dock = DockStyle.Fill
        };

        _profileList.DrawMode = DrawMode.OwnerDrawFixed;
        _profileList.ItemHeight = 58;
        _profileList.BackColor = SecondaryColor;
        _profileList.ForeColor = Color.White;
        _profileList.BorderStyle = BorderStyle.None;
        _profileList.Dock = DockStyle.Fill;
        _profileList.DrawItem += DrawProfileItem;
        listLayout.Controls.Add(listCaption, 0, 0);
        listLayout.Controls.Add(listDescription, 0, 1);
        listLayout.Controls.Add(_profileList, 0, 2);
        listCard.Controls.Add(listLayout);
        columns.Controls.Add(listCard, 0, 0);

        var actionsCard = CreateCard(470);
        actionsCard.Dock = DockStyle.Fill;
        actionsCard.Margin = new Padding(0);
        actionsCard.Padding = new Padding(20);
        var actionsLayout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 9,
            BackColor = CardColor
        };
        actionsLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 34));
        actionsLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 52));
        actionsLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 52));
        actionsLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 52));
        actionsLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 52));
        actionsLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 52));
        actionsLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 52));
        actionsLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        actionsLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 72));
        var actionCaption = CardCaption("PROFIL-AKTIONEN", 0, 0);
        actionCaption.Dock = DockStyle.Fill;
        var addButton = new Button { Text = "＋  Neues Profil", Dock = DockStyle.Fill, Margin = new Padding(0, 4, 0, 4) };
        StyleButton(addButton, true);
        addButton.Click += async (_, _) => await CreateProfileAsync();
        var deleteButton = new Button { Text = "Profil entfernen", Dock = DockStyle.Fill, Margin = new Padding(0, 4, 0, 4) };
        StyleButton(deleteButton, false);
        deleteButton.Click += (_, _) => DeleteSelectedProfile();
        var duplicateButton = new Button { Text = "Profil duplizieren", Dock = DockStyle.Fill, Margin = new Padding(0, 4, 0, 4) };
        StyleButton(duplicateButton, false);
        duplicateButton.Click += async (_, _) => await DuplicateSelectedProfileAsync();
        var exportButton = new Button { Text = "Profil exportieren", Dock = DockStyle.Fill, Margin = new Padding(0, 4, 4, 4) };
        StyleButton(exportButton, false);
        exportButton.Click += async (_, _) => await ExportSelectedProfileAsync();
        var importButton = new Button { Text = "Profil importieren", Dock = DockStyle.Fill, Margin = new Padding(4, 4, 0, 4) };
        StyleButton(importButton, false);
        importButton.Click += async (_, _) => await ImportProfileAsync();
        var packageButtons = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 2,
            RowCount = 1,
            BackColor = CardColor
        };
        packageButtons.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        packageButtons.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        packageButtons.Controls.Add(exportButton, 0, 0);
        packageButtons.Controls.Add(importButton, 1, 0);
        var rollbackButton = new Button { Text = "Rollback-Punkt wählen", Dock = DockStyle.Fill, Margin = new Padding(0, 4, 0, 4) };
        StyleButton(rollbackButton, false);
        rollbackButton.Click += async (_, _) => await RestoreProfileBackupAsync();
        var iconButton = new Button { Text = "Profilbild auswählen", Dock = DockStyle.Fill, Margin = new Padding(0, 4, 0, 4) };
        StyleButton(iconButton, false);
        iconButton.Click += (_, _) => ChooseProfileIcon();
        var actionDescription = new Label
        {
            Text = "Sicherungen enthalten Mods und Einstellungen, aber keine Spielwelten. Exportierte Welten lassen sich optional einschließen.",
            ForeColor = MutedColor,
            Dock = DockStyle.Fill
        };
        actionsLayout.Controls.Add(actionCaption, 0, 0);
        actionsLayout.Controls.Add(addButton, 0, 1);
        actionsLayout.Controls.Add(duplicateButton, 0, 2);
        actionsLayout.Controls.Add(packageButtons, 0, 3);
        actionsLayout.Controls.Add(rollbackButton, 0, 4);
        actionsLayout.Controls.Add(iconButton, 0, 5);
        actionsLayout.Controls.Add(deleteButton, 0, 6);
        actionsLayout.Controls.Add(new Panel { Dock = DockStyle.Fill, BackColor = CardColor }, 0, 7);
        actionsLayout.Controls.Add(actionDescription, 0, 8);
        actionsCard.Controls.Add(actionsLayout);
        columns.Controls.Add(actionsCard, 1, 0);
    }

    private void BuildServersPage()
    {
        var page = _pages["servers"];
        AddPageHeading(page, "Deine Server", "Speichere Favoriten, prüfe ihren Status und spring direkt ins Spiel.");
        var card = CreateCard(560);
        card.Dock = DockStyle.Fill;
        card.Margin = new Padding(8);
        card.Padding = new Padding(22);
        var layout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 4,
            BackColor = CardColor
        };
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 34));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 34));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 58));
        layout.Controls.Add(CardCaption("SERVER-FAVORITEN", 0, 0), 0, 0);
        layout.Controls.Add(new Label
        {
            Text = "Der Serverstatus ist nur eine Abfrage; zum Beitreten wird Minecraft gestartet.",
            ForeColor = MutedColor,
            Dock = DockStyle.Fill
        }, 0, 1);
        _serverList.Dock = DockStyle.Fill;
        _serverList.BackColor = SecondaryColor;
        _serverList.ForeColor = Color.White;
        _serverList.BorderStyle = BorderStyle.None;
        _serverList.IntegralHeight = false;
        _serverList.SelectedIndexChanged += (_, _) =>
            _serverStatus.Text = _serverList.SelectedItem is FavoriteServer server
                ? server.Address
                : "Füge einen Server hinzu, um loszulegen.";
        layout.Controls.Add(_serverList, 0, 2);

        var actions = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            FlowDirection = FlowDirection.LeftToRight,
            WrapContents = false,
            Padding = new Padding(0, 8, 0, 0),
            BackColor = CardColor
        };
        var add = new Button { Text = "＋ Server", Width = 125, Height = 40, Margin = new Padding(0, 0, 8, 0) };
        StyleButton(add, true);
        add.Click += (_, _) => AddFavoriteServer();
        var remove = new Button { Text = "Entfernen", Width = 115, Height = 40, Margin = new Padding(0, 0, 8, 0) };
        StyleButton(remove, false);
        remove.Click += (_, _) => RemoveFavoriteServer();
        var check = new Button { Text = "Status prüfen", Width = 140, Height = 40, Margin = new Padding(0, 0, 8, 0) };
        StyleButton(check, false);
        check.Click += async (_, _) => await CheckSelectedServerAsync();
        var join = new Button { Text = "▶  Jetzt beitreten", Width = 175, Height = 40 };
        StyleButton(join, true);
        join.Click += async (_, _) => await JoinSelectedServerAsync();
        actions.Controls.AddRange([add, remove, check, join]);
        layout.Controls.Add(actions, 0, 3);
        card.Controls.Add(layout);

        _serverStatus.Text = "Füge einen Server hinzu, um loszulegen.";
        _serverStatus.Dock = DockStyle.Bottom;
        _serverStatus.ForeColor = BlueAccentColor;
        _serverStatus.AutoEllipsis = true;
        _serverStatus.Height = 28;
        page.Controls.Add(card);
        page.Controls.Add(_serverStatus);
        RefreshServerList();
    }

    private void RefreshServerList()
    {
        string? selectedAddress = (_serverList.SelectedItem as FavoriteServer)?.Address;
        _serverList.BeginUpdate();
        _serverList.Items.Clear();
        foreach (FavoriteServer server in _state.FavoriteServers)
        {
            _serverList.Items.Add(server);
            if (string.Equals(server.Address, selectedAddress, StringComparison.OrdinalIgnoreCase))
                _serverList.SelectedItem = server;
        }
        _serverList.EndUpdate();
    }

    private static bool IsValidServerAddress(string? address)
    {
        if (string.IsNullOrWhiteSpace(address)) return false;
        try
        {
            _ = ServerEndpoint.Parse(address);
            return true;
        }
        catch (InvalidDataException)
        {
            return false;
        }
    }

    private void AddFavoriteServer()
    {
        if (_busy) return;
        using var dialog = new ServerFavoriteDialog();
        if (dialog.ShowDialog(this) != DialogResult.OK) return;
        FavoriteServer server = dialog.CreateFavorite();
        if (_state.FavoriteServers.Any(existing =>
                string.Equals(existing.Address, server.Address, StringComparison.OrdinalIgnoreCase)))
        {
            MessageBox.Show(this, "Dieser Server ist bereits gespeichert.", "Server vorhanden",
                MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }

        _state.FavoriteServers.Add(server);
        try
        {
            _profileStore.Save(_state);
            RefreshServerList();
            _serverList.SelectedItem = server;
            SetStatus($"Server „{server.Name}“ gespeichert.");
        }
        catch (Exception exception)
        {
            _state.FavoriteServers.Remove(server);
            ShowError("Server konnte nicht gespeichert werden", exception);
        }
    }

    private void RemoveFavoriteServer()
    {
        if (_busy || _serverList.SelectedItem is not FavoriteServer server) return;
        if (MessageBox.Show(this, $"„{server.Name}“ aus den Server-Favoriten entfernen?",
                "Server entfernen", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes)
            return;

        int index = _state.FavoriteServers.IndexOf(server);
        _state.FavoriteServers.Remove(server);
        try
        {
            _profileStore.Save(_state);
            RefreshServerList();
            _serverStatus.Text = "Server-Favorit entfernt.";
            SetStatus($"Server „{server.Name}“ entfernt.");
        }
        catch (Exception exception)
        {
            _state.FavoriteServers.Insert(Math.Clamp(index, 0, _state.FavoriteServers.Count), server);
            RefreshServerList();
            ShowError("Server-Favorit konnte nicht entfernt werden", exception);
        }
    }

    private async Task CheckSelectedServerAsync()
    {
        if (_busy || _serverList.SelectedItem is not FavoriteServer server) return;
        SetBusy(true, $"Prüfe {server.Name} …");
        server.Status = "Prüfe …";
        _serverList.Invalidate();
        try
        {
            ServerEndpoint endpoint = ServerEndpoint.Parse(server.Address);
            server.Status = await MinecraftServerPinger.PingAsync(endpoint, _closing.Token);
            _serverStatus.Text = $"{server.Name}: {server.Status}";
        }
        catch (OperationCanceledException) when (_closing.IsCancellationRequested)
        {
        }
        catch (Exception exception) when (exception is IOException or SocketException or
                                           InvalidDataException or System.Text.Json.JsonException or
                                           TaskCanceledException)
        {
            server.Status = "Offline";
            _serverStatus.Text = $"{server.Name}: Offline ({exception.Message})";
        }
        finally
        {
            if (!IsDisposed && !Disposing)
            {
                _serverList.Invalidate();
                SetBusy(false);
            }
        }
    }

    private async Task JoinSelectedServerAsync()
    {
        if (_serverList.SelectedItem is not FavoriteServer server)
        {
            SetStatus("Wähle zuerst einen Server aus.");
            return;
        }
        await LaunchSelectedProfileAsync(server.Address);
    }

    private void BuildModsPage()
    {
        var page = _pages["mods"];
        AddPageHeading(page, "Mods && Add-ons", "Importiere lokale Mods oder suche auf Modrinth.");

        var columns = CreatePageColumns(page, 68);
        var listCard = CreateCard(490);
        listCard.Dock = DockStyle.Fill;
        listCard.Margin = new Padding(0, 0, 14, 0);
        listCard.Padding = new Padding(20);
        var listLayout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 3,
            BackColor = CardColor
        };
        listLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 28));
        listLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 50));
        listLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        _modsProfileLabel.Text = "Aktives Profil: –";
        _modsProfileLabel.Dock = DockStyle.Fill;
        _modsProfileLabel.Font = new Font("Segoe UI Semibold", 11, FontStyle.Bold);

        var modsDescription = new Label
        {
            Text = "Mods sind ausführbarer Code. Deaktivierte Mods werden beim nächsten Start nicht geladen; andere Mods können davon abhängen.",
            ForeColor = MutedColor,
            Dock = DockStyle.Fill
        };

        _modsList.DrawMode = DrawMode.OwnerDrawFixed;
        _modsList.ItemHeight = 92;
        _modsList.BackColor = CardColor;
        _modsList.ForeColor = Color.White;
        _modsList.BorderStyle = BorderStyle.None;
        _modsList.IntegralHeight = false;
        _modsList.Dock = DockStyle.Fill;
        _modsList.DrawItem += DrawModItem;
        listLayout.Controls.Add(_modsProfileLabel, 0, 0);
        listLayout.Controls.Add(modsDescription, 0, 1);
        listLayout.Controls.Add(_modsList, 0, 2);
        listCard.Controls.Add(listLayout);
        columns.Controls.Add(listCard, 0, 0);

        var actionsCard = CreateCard(490);
        actionsCard.Dock = DockStyle.Fill;
        actionsCard.Margin = new Padding(0);
        actionsCard.Padding = new Padding(20);
        var actionsLayout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 9,
            BackColor = CardColor
        };
        actionsLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 34));
        actionsLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 52));
        actionsLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 52));
        actionsLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 52));
        actionsLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 52));
        actionsLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 52));
        actionsLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 52));
        actionsLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 52));
        actionsLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        var modsActionsCaption = CardCaption("MODS VERWALTEN", 0, 0);
        modsActionsCaption.Dock = DockStyle.Fill;

        var addButton = new Button { Text = "Mods importieren", Dock = DockStyle.Fill, Margin = new Padding(0, 4, 0, 4) };
        StyleButton(addButton, true);
        addButton.Click += async (_, _) => await ImportModsAsync();

        _toggleModButton.Dock = DockStyle.Fill;
        _toggleModButton.Margin = new Padding(0, 4, 0, 4);
        StyleButton(_toggleModButton, false);
        _toggleModButton.Click += async (_, _) => await ToggleSelectedModAsync();
        _modsList.SelectedIndexChanged += (_, _) => UpdateModToggle();
        UpdateModToggle();

        _checkModUpdatesButton.Text = "Updates & Kompatibilität prüfen";
        _checkModUpdatesButton.Dock = DockStyle.Fill;
        _checkModUpdatesButton.Margin = new Padding(0, 4, 0, 4);
        StyleButton(_checkModUpdatesButton, false);
        _checkModUpdatesButton.Click += async (_, _) => await CheckInstalledModUpdatesAsync();
        UpdateModToggle();

        var removeButton = new Button { Text = "Aus Liste entfernen", Dock = DockStyle.Fill, Margin = new Padding(0, 4, 0, 4) };
        StyleButton(removeButton, false);
        removeButton.Click += async (_, _) => await RemoveSelectedModAsync();

        var openFolderButton = new Button { Text = "Mods-Ordner öffnen", Dock = DockStyle.Fill, Margin = new Padding(0, 4, 0, 4) };
        StyleButton(openFolderButton, false);
        openFolderButton.Click += (_, _) => OpenModsFolder();

        var performancePackButton = new Button
        {
            Text = "Performance-Preset",
            Dock = DockStyle.Fill,
            Margin = new Padding(0, 4, 0, 4)
        };
        StyleButton(performancePackButton, true);
        performancePackButton.Click += async (_, _) => await InstallPerformancePackAsync();

        var searchModsButton = new Button
        {
            Text = "Modrinth durchsuchen",
            Dock = DockStyle.Fill,
            Margin = new Padding(0, 4, 0, 4)
        };
        StyleButton(searchModsButton, true);
        searchModsButton.Click += async (_, _) => await SearchAndInstallModAsync();

        var performanceHint = new Label
        {
            Text = "Modrinth-Ergebnisse werden anhand von Loader und Minecraft-Version gesucht.",
            ForeColor = BlueAccentColor,
            Dock = DockStyle.Fill
        };
        actionsLayout.Controls.Add(modsActionsCaption, 0, 0);
        actionsLayout.Controls.Add(searchModsButton, 0, 1);
        actionsLayout.Controls.Add(addButton, 0, 2);
        actionsLayout.Controls.Add(_toggleModButton, 0, 3);
        actionsLayout.Controls.Add(removeButton, 0, 4);
        actionsLayout.Controls.Add(openFolderButton, 0, 5);
        actionsLayout.Controls.Add(performancePackButton, 0, 6);
        actionsLayout.Controls.Add(_checkModUpdatesButton, 0, 7);
        actionsLayout.Controls.Add(performanceHint, 0, 8);
        actionsCard.Controls.Add(actionsLayout);
        columns.Controls.Add(actionsCard, 1, 0);
    }

    private void BuildPacksPage()
    {
        var page = _pages["packs"];
        AddPageHeading(page, "Packs && Shader", "Entdecke Modrinth-Inhalte für dein aktives Profil.");
        var columns = CreatePageColumns(page, 50);
        columns.Controls.Add(CreatePackCard(ModrinthProjectType.ResourcePack), 0, 0);
        columns.Controls.Add(CreatePackCard(ModrinthProjectType.Shader), 1, 0);
    }

    private Panel CreatePackCard(ModrinthProjectType type)
    {
        bool shader = type == ModrinthProjectType.Shader;
        var card = CreateCard(490);
        card.Dock = DockStyle.Fill;
        card.Margin = shader ? new Padding(0) : new Padding(0, 0, 14, 0);
        card.Padding = new Padding(20);
        var layout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 6,
            BackColor = CardColor
        };
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 38));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 105));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 52));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 52));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, shader ? 0 : 52));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        var caption = CardCaption(shader ? "SHADER" : "RESSOURCENPAKETE", 0, 0);
        caption.Dock = DockStyle.Fill;
        var description = new Label
        {
            Text = shader
                ? "Finde Shader für deine Minecraft-Version. Zum Verwenden benötigst du zusätzlich eine passende Shader-Mod, z. B. Iris oder OptiFine."
                : "Entdecke Texturen und Sounds für dein aktives Profil – auch mit Vanilla.",
            ForeColor = MutedColor,
            Dock = DockStyle.Fill
        };
        var search = new Button { Text = "Modrinth durchsuchen", Dock = DockStyle.Fill, Margin = new Padding(0, 4, 0, 4) };
        StyleButton(search, true);
        search.Click += async (_, _) => await SearchAndInstallPackAsync(type);
        var folder = new Button { Text = "Ordner öffnen", Dock = DockStyle.Fill, Margin = new Padding(0, 4, 0, 4) };
        StyleButton(folder, false);
        folder.Click += (_, _) => OpenPacksFolder(type);
        var hint = new Label
        {
            Text = "Nach der Installation musst du das Pack im Spiel selbst auswählen und aktivieren.",
            ForeColor = BlueAccentColor,
            Dock = DockStyle.Fill,
            Padding = new Padding(0, 12, 0, 0)
        };
        layout.Controls.Add(caption, 0, 0);
        layout.Controls.Add(description, 0, 1);
        layout.Controls.Add(search, 0, 2);
        layout.Controls.Add(folder, 0, 3);
        if (!shader)
        {
            var serverPacks = new Button { Text = "Server-Pack-Ordner öffnen", Dock = DockStyle.Fill, Margin = new Padding(0, 4, 0, 4) };
            StyleButton(serverPacks, false);
            serverPacks.Click += (_, _) => OpenServerPacksFolder();
            layout.Controls.Add(serverPacks, 0, 4);
        }

        layout.Controls.Add(hint, 0, 5);
        card.Controls.Add(layout);
        return card;
    }

    private void BuildSkinsPage()
    {
        var page = _pages["skins"];
        AddPageHeading(page, "Dein Skin", "Sieh dir deinen Skin in 3D an und verwalte deine Sammlung.");

        var columns = CreatePageColumns(page, 56);
        var previewCard = CreateCard(470);
        previewCard.Dock = DockStyle.Fill;
        previewCard.Margin = new Padding(0, 0, 14, 0);
        previewCard.Padding = new Padding(20);
        var previewLayout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 3,
            BackColor = CardColor
        };
        previewLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 30));
        previewLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        previewLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 40));
        var previewCaption = CardCaption("3D-VORSCHAU  ·  MIT DER MAUS DREHEN", 0, 0);
        previewCaption.Dock = DockStyle.Fill;
        _skinPreview.BackColor = SecondaryColor;
        _skinPreview.Dock = DockStyle.Fill;
        _skinPreview.Margin = new Padding(24, 8, 24, 8);
        previewLayout.Controls.Add(previewCaption, 0, 0);
        previewLayout.Controls.Add(_skinPreview, 0, 1);

        _skinFileLabel.Text = "Beispielmodell · Noch kein Skin ausgewählt";
        _skinFileLabel.ForeColor = MutedColor;
        _skinFileLabel.Dock = DockStyle.Fill;
        _skinFileLabel.AutoEllipsis = true;
        previewLayout.Controls.Add(_skinFileLabel, 0, 2);
        previewCard.Controls.Add(previewLayout);
        columns.Controls.Add(previewCard, 0, 0);

        var controlsCard = CreateCard(470);
        controlsCard.Dock = DockStyle.Fill;
        controlsCard.Margin = new Padding(0);
        controlsCard.Padding = new Padding(22);
        var controlsLayout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 9,
            BackColor = CardColor
        };
        controlsLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 30));
        controlsLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 35));
        controlsLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 40));
        controlsLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 30));
        controlsLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 40));
        controlsLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 52));
        controlsLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 52));
        controlsLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 25));
        controlsLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        var controlsCaption = CardCaption("SKIN STUDIO", 0, 0);
        controlsCaption.Dock = DockStyle.Fill;

        var skinDimensions = new Label
        {
            Text = "PNG · 64×64 oder 64×32 Pixel",
            ForeColor = MutedColor,
            Dock = DockStyle.Fill
        };

        _skinModelSelector.DropDownStyle = ComboBoxStyle.DropDownList;
        _skinModelSelector.Items.AddRange(["Steve (klassisch)", "Alex (schlank)"]);
        _skinModelSelector.SelectedIndex = 0;
        _skinModelSelector.BackColor = SecondaryColor;
        _skinModelSelector.ForeColor = Color.White;
        _skinModelSelector.Dock = DockStyle.Fill;
        _skinModelSelector.SelectedIndexChanged += (_, _) =>
        {
            bool slim = _skinModelSelector.SelectedIndex == 1;
            _skinPreview.Slim = slim;
            _playSkinPreview.Slim = slim;
        };

        var libraryCaption = CardCaption("GESPEICHERTE SKINS", 0, 0);
        libraryCaption.Dock = DockStyle.Fill;
        _savedSkinsSelector.DropDownStyle = ComboBoxStyle.DropDownList;
        _savedSkinsSelector.BackColor = SecondaryColor;
        _savedSkinsSelector.ForeColor = Color.White;
        _savedSkinsSelector.Dock = DockStyle.Fill;
        _savedSkinsSelector.SelectedIndexChanged += (_, _) => SelectSavedSkin();

        var selectButton = new Button { Text = "PNG auswählen", Dock = DockStyle.Fill, Margin = new Padding(0, 4, 0, 4) };
        StyleButton(selectButton, false);
        selectButton.Click += (_, _) => SelectSkin();

        var uploadButton = new Button { Text = "Skin verwenden", Dock = DockStyle.Fill, Margin = new Padding(0, 4, 0, 4) };
        StyleButton(uploadButton, true);
        uploadButton.Click += async (_, _) => await UploadSkinAsync();

        var packsButton = new Button { Text = "Ressourcenpacks & Shader", Dock = DockStyle.Fill, Margin = new Padding(0, 2, 0, 2) };
        StyleButton(packsButton, false);
        packsButton.Click += (_, _) => NavigateTo("packs");

        var skinPrivacy = new Label
        {
            Text = "Nach Bestätigung wird der Skin zum Minecraft-Konto hochgeladen und lokal gespeichert.",
            ForeColor = MutedColor,
            Dock = DockStyle.Fill
        };
        controlsLayout.Controls.Add(controlsCaption, 0, 0);
        controlsLayout.Controls.Add(skinDimensions, 0, 1);
        controlsLayout.Controls.Add(_skinModelSelector, 0, 2);
        controlsLayout.Controls.Add(libraryCaption, 0, 3);
        controlsLayout.Controls.Add(_savedSkinsSelector, 0, 4);
        controlsLayout.Controls.Add(selectButton, 0, 5);
        controlsLayout.Controls.Add(uploadButton, 0, 6);
        controlsLayout.Controls.Add(packsButton, 0, 7);
        controlsLayout.Controls.Add(skinPrivacy, 0, 8);
        controlsCard.Controls.Add(controlsLayout);
        columns.Controls.Add(controlsCard, 1, 0);
    }

    private void BuildSettingsPage()
    {
        var page = _pages["settings"];
        AddPageHeading(page, "Einstellungen", "Passe deinen Launcher an.");

        var columns = CreatePageColumns(page, 68);
        var card = CreateCard(560);
        card.Dock = DockStyle.Fill;
        card.Margin = new Padding(0, 0, 14, 0);
        card.AutoScroll = true;
        card.Controls.Add(CardCaption("SPIELKONSOLE", 22, 20));
        _showGameConsole.Text = "Konsole beim Minecraft-Start öffnen";
        _showGameConsole.ForeColor = Color.White;
        _showGameConsole.Font = new Font("Segoe UI Semibold", 11, FontStyle.Bold);
        _showGameConsole.Location = new Point(22, 58);
        _showGameConsole.Size = new Size(460, 36);
        _showGameConsole.Enabled = false;
        _showGameConsole.CheckedChanged += (_, _) => SaveConsoleSetting();
        card.Controls.Add(_showGameConsole);
        card.Controls.Add(new Label
        {
            Text = "Zeigt die Ausgaben von Minecraft und Mods in einem separaten Fenster. Die Änderung gilt beim nächsten Spielstart.",
            ForeColor = MutedColor,
            Location = new Point(24, 108),
            Size = new Size(430, 65)
        });
        card.Controls.Add(new Label
        {
            Text = "Logs können persönliche Informationen enthalten. Prüfe sie, bevor du sie teilst.",
            ForeColor = BlueAccentColor,
            Location = new Point(24, 184),
            Size = new Size(430, 55)
        });
        card.Controls.Add(CardCaption("SPIELER-BADGES", 22, 260));
        var redeemBadge = new Button { Text = "Badge-Code einlösen", Location = new Point(22, 300), Size = new Size(240, 40) };
        StyleButton(redeemBadge, true);
        redeemBadge.Click += async (_, _) => await RedeemBadgeCodeAsync();
        card.Controls.Add(redeemBadge);
        card.Controls.Add(new Label
        {
            Text = "Verknüpft UNC oder PolskaAdmin dauerhaft mit deinem Minecraft-Konto. Die Badges vergeben keine Adminrechte.",
            ForeColor = MutedColor,
            Location = new Point(24, 354),
            Size = new Size(430, 80)
        });
        card.Controls.Add(CardCaption("LAUNCHER-START", 22, 420));
        _startWithWindows.Text = "Beim Start von Windows automatisch starten";
        _startWithWindows.ForeColor = Color.White;
        _startWithWindows.Font = new Font("Segoe UI Semibold", 10, FontStyle.Bold);
        _startWithWindows.Location = new Point(22, 452);
        _startWithWindows.Size = new Size(450, 32);
        _startWithWindows.CheckedChanged += (_, _) => SaveStartupSetting();
        card.Controls.Add(_startWithWindows);
        card.Controls.Add(new Label
        {
            Text = "Fenster beim Launcher-Start:",
            ForeColor = MutedColor,
            Location = new Point(24, 492),
            Size = new Size(180, 24)
        });
        _startMode.DropDownStyle = ComboBoxStyle.DropDownList;
        _startMode.Items.AddRange(["Normal", "Vollbild"]);
        _startMode.Location = new Point(205, 488);
        _startMode.Size = new Size(220, 28);
        _startMode.SelectedIndexChanged += (_, _) => SaveWindowModeSetting();
        card.Controls.Add(_startMode);

        card.Controls.Add(CardCaption("JAVA-LAUFZEITUMGEBUNG", 22, 548));
        _javaPath.ReadOnly = true;
        _javaPath.PlaceholderText = "CmlLib wählt Java automatisch aus";
        _javaPath.BackColor = SecondaryColor;
        _javaPath.ForeColor = Color.White;
        _javaPath.BorderStyle = BorderStyle.FixedSingle;
        _javaPath.Location = new Point(22, 576);
        _javaPath.Size = new Size(480, 30);
        _javaPath.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
        _javaPath.Text = _state.JavaPath ?? "";
        card.Controls.Add(_javaPath);
        _chooseJavaButton.Text = "Java auswählen";
        _chooseJavaButton.Location = new Point(22, 614);
        _chooseJavaButton.Size = new Size(145, 36);
        StyleButton(_chooseJavaButton, false);
        _chooseJavaButton.Click += (_, _) => SelectJavaExecutable();
        card.Controls.Add(_chooseJavaButton);
        _automaticJavaButton.Text = "Automatisch";
        _automaticJavaButton.Location = new Point(175, 614);
        _automaticJavaButton.Size = new Size(145, 36);
        StyleButton(_automaticJavaButton, false);
        _automaticJavaButton.Click += (_, _) => SaveJavaPathSetting(null);
        card.Controls.Add(_automaticJavaButton);
        card.Controls.Add(new Label
        {
            Text = "Optional. Ohne Auswahl verwendet CmlLib die passende Java-Version.",
            ForeColor = MutedColor,
            Location = new Point(22, 656),
            Size = new Size(470, 32),
            Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right
        });
        columns.Controls.Add(card, 0, 0);

        var discordCard = CreateCard(300);
        discordCard.Dock = DockStyle.Fill;
        discordCard.Margin = new Padding(0);
        var discordLayout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            Padding = new Padding(22, 20, 22, 20),
            ColumnCount = 1,
            RowCount = 6,
            BackColor = CardColor
        };
        discordLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 38));
        discordLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 48));
        discordLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 100));
        discordLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 48));
        discordLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 115));
        discordLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        var discordCaption = CardCaption("DISCORD-AKTIVITÄT", 0, 0);
        discordCaption.Dock = DockStyle.Fill;
        discordLayout.Controls.Add(discordCaption, 0, 0);
        _showDiscordActivity.Text = "Discord-Aktivität anzeigen";
        _showDiscordActivity.ForeColor = Color.White;
        _showDiscordActivity.Font = new Font("Segoe UI Semibold", 11, FontStyle.Bold);
        _showDiscordActivity.Dock = DockStyle.Fill;
        _showDiscordActivity.Enabled = false;
        _showDiscordActivity.CheckedChanged += (_, _) => SaveDiscordSetting();
        discordLayout.Controls.Add(_showDiscordActivity, 0, 1);
        var discordDescription = new Label
        {
            Text = "Zeigt an, ob der Launcher geöffnet ist oder Minecraft läuft, inklusive Version und Spielzeit. Discord und der Launcher müssen geöffnet bleiben.",
            ForeColor = MutedColor,
            Dock = DockStyle.Fill
        };
        discordLayout.Controls.Add(discordDescription, 0, 2);
        _showDiscordServer.Text = "Server auf Discord anzeigen";
        _showDiscordServer.ForeColor = Color.White;
        _showDiscordServer.Font = new Font("Segoe UI Semibold", 10, FontStyle.Bold);
        _showDiscordServer.Dock = DockStyle.Fill;
        _showDiscordServer.Enabled = false;
        _showDiscordServer.CheckedChanged += (_, _) => SaveDiscordServerSetting();
        discordLayout.Controls.Add(_showDiscordServer, 0, 3);
        discordLayout.Controls.Add(new Label
        {
            Text = "Servername oder Adresse ist öffentlich sichtbar. Nur Minecraft 26.3 mit Mod-Loader; Aktivierung gilt ab dem nächsten Spielstart.",
            ForeColor = MutedColor,
            Dock = DockStyle.Fill
        }, 0, 4);
        _discordStatus.ForeColor = BlueAccentColor;
        _discordStatus.Dock = DockStyle.Fill;
        _discordStatus.Text = "Discord-Aktivität ausgeschaltet.";
        discordLayout.Controls.Add(_discordStatus, 0, 5);
        discordCard.Controls.Add(discordLayout);

        var appearanceCard = CreateCard(260);
        appearanceCard.Dock = DockStyle.Fill;
        appearanceCard.Margin = new Padding(0);
        appearanceCard.Controls.Add(CardCaption("AUSSEHEN & STARTEN", 22, 16));
        appearanceCard.Controls.Add(new Label
        {
            Text = "Theme (wird nach Neustart aktiv)",
            ForeColor = MutedColor,
            Location = new Point(22, 44),
            AutoSize = true
        });
        _themeSelector.DropDownStyle = ComboBoxStyle.DropDownList;
        _themeSelector.Items.AddRange(["Violett", "Ozean", "Wald"]);
        _themeSelector.Location = new Point(22, 64);
        _themeSelector.Size = new Size(200, 28);
        _themeSelector.SelectedIndexChanged += (_, _) => SaveThemeSetting();
        appearanceCard.Controls.Add(_themeSelector);
        var chooseBackground = new Button
        {
            Text = "Hintergrund auswählen",
            Location = new Point(22, 100),
            Size = new Size(210, 36)
        };
        StyleButton(chooseBackground, isPrimary: false);
        chooseBackground.Click += (_, _) => ChooseLauncherBackground();
        appearanceCard.Controls.Add(chooseBackground);
        var resetBackground = new Button
        {
            Text = "Zurücksetzen",
            Location = new Point(242, 100),
            Size = new Size(150, 36)
        };
        StyleButton(resetBackground, isPrimary: false);
        resetBackground.Click += (_, _) => ResetLauncherBackground();
        appearanceCard.Controls.Add(resetBackground);
        appearanceCard.Controls.Add(new Label
        {
            Text = "Startanimation",
            ForeColor = MutedColor,
            Location = new Point(22, 145),
            AutoSize = true
        });
        _introAnimationSelector.DropDownStyle = ComboBoxStyle.DropDownList;
        _introAnimationSelector.Items.AddRange(["Sanftes Einblenden", "Keine"]);
        _introAnimationSelector.Location = new Point(22, 165);
        _introAnimationSelector.Size = new Size(240, 28);
        _introAnimationSelector.SelectedIndexChanged += (_, _) => SaveIntroAnimationSetting();
        appearanceCard.Controls.Add(_introAnimationSelector);
        _minimizeOnGameStart.Text = "Launcher beim Minecraft-Start minimieren";
        _minimizeOnGameStart.ForeColor = Color.White;
        _minimizeOnGameStart.Font = new Font("Segoe UI Semibold", 9, FontStyle.Bold);
        _minimizeOnGameStart.Location = new Point(22, 205);
        _minimizeOnGameStart.Size = new Size(370, 30);
        _minimizeOnGameStart.CheckedChanged += (_, _) => SaveMinimizeOnGameStart();
        appearanceCard.Controls.Add(_minimizeOnGameStart);

        var settingsRightColumn = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 2,
            BackColor = CanvasColor,
            Margin = new Padding(0)
        };
        settingsRightColumn.RowStyles.Add(new RowStyle(SizeType.Absolute, 300));
        settingsRightColumn.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        settingsRightColumn.Controls.Add(discordCard, 0, 0);
        settingsRightColumn.Controls.Add(appearanceCard, 0, 1);
        columns.Controls.Add(settingsRightColumn, 1, 0);
    }

    private void SaveDiscordServerSetting()
    {
        if (_refreshingSettings || !_showDiscordServer.Enabled) return;
        bool previous = _state.ShowDiscordServer;
        _state.ShowDiscordServer = _showDiscordServer.Checked;
        try
        {
            _profileStore.Save(_state);
        }
        catch (Exception exception)
        {
            _state.ShowDiscordServer = previous;
            _refreshingSettings = true;
            _showDiscordServer.Checked = previous;
            _refreshingSettings = false;
            ShowError("Einstellung konnte nicht gespeichert werden", exception);
            return;
        }
        if (!_state.ShowDiscordServer)
        {
            StopServerBridges();
            UpdateDiscordGame();
        }
        SetStatus(_state.ShowDiscordServer
            ? "Serveranzeige für den nächsten Minecraft-26.3-Start mit Mod-Loader aktiviert."
            : "Serveranzeige ausgeschaltet.");
    }

    private void SaveMinimizeOnGameStart()
    {
        if (_refreshingSettings) return;
        bool previous = _state.MinimizeOnGameStart;
        _state.MinimizeOnGameStart = _minimizeOnGameStart.Checked;
        try
        {
            _profileStore.Save(_state);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or
                                           InvalidDataException or System.Text.Json.JsonException)
        {
            _state.MinimizeOnGameStart = previous;
            _refreshingSettings = true;
            _minimizeOnGameStart.Checked = previous;
            _refreshingSettings = false;
            ShowError("Einstellung konnte nicht gespeichert werden", exception);
            return;
        }
        SetStatus(_state.MinimizeOnGameStart
            ? "Der Launcher wird beim nächsten Minecraft-Start minimiert."
            : "Automatisches Minimieren ausgeschaltet.");
    }

    private void SaveThemeSetting()
    {
        if (_refreshingSettings || _themeSelector.SelectedIndex < 0) return;
        LauncherTheme previous = _state.Theme;
        _state.Theme = (LauncherTheme)_themeSelector.SelectedIndex;
        try
        {
            _profileStore.Save(_state);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or
                                           InvalidDataException or System.Text.Json.JsonException)
        {
            _state.Theme = previous;
            _refreshingSettings = true;
            _themeSelector.SelectedIndex = (int)previous;
            _refreshingSettings = false;
            ShowError("Theme konnte nicht gespeichert werden", exception);
            return;
        }
        SetStatus("Theme gespeichert. Es wird beim nächsten Launcher-Start angewendet.");
    }

    private void SaveIntroAnimationSetting()
    {
        if (_refreshingSettings || _introAnimationSelector.SelectedIndex < 0) return;
        LauncherIntroAnimation previous = _state.IntroAnimation;
        _state.IntroAnimation = (LauncherIntroAnimation)_introAnimationSelector.SelectedIndex;
        try
        {
            _profileStore.Save(_state);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or
                                           InvalidDataException or System.Text.Json.JsonException)
        {
            _state.IntroAnimation = previous;
            _refreshingSettings = true;
            _introAnimationSelector.SelectedIndex = (int)previous;
            _refreshingSettings = false;
            ShowError("Startanimation konnte nicht gespeichert werden", exception);
            return;
        }
        SetStatus("Startanimation gespeichert. Sie gilt beim nächsten Launcher-Start.");
    }

    private void ChooseLauncherBackground()
    {
        using var dialog = new OpenFileDialog
        {
            Title = "Launcher-Hintergrund auswählen",
            Filter = "Bilder|*.png;*.jpg;*.jpeg;*.bmp;*.gif|PNG|*.png|JPEG|*.jpg;*.jpeg|Bitmap|*.bmp|GIF|*.gif",
            CheckFileExists = true,
            Multiselect = false
        };
        if (dialog.ShowDialog(this) != DialogResult.OK) return;

        string? previous = _state.CustomBackgroundPath;
        try
        {
            if (_playStage is null) throw new InvalidOperationException("Die Startseite ist nicht bereit.");
            _playStage.SetBackground(dialog.FileName);
            string storedPath = CopyBackgroundToStorage(dialog.FileName);
            _playStage.SetBackground(storedPath);
            _state.CustomBackgroundPath = storedPath;
            _profileStore.Save(_state);
            SetStatus("Launcher-Hintergrund geändert.");
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or
                                           ArgumentException or InvalidDataException or OutOfMemoryException or InvalidOperationException or
                                           System.Runtime.InteropServices.ExternalException or
                                           System.Text.Json.JsonException)
        {
            _state.CustomBackgroundPath = previous;
            if (_playStage is not null)
            {
                try
                {
                    _playStage.SetBackground(previous);
                }
                catch (Exception restoreException) when (restoreException is IOException or
                                                           UnauthorizedAccessException or ArgumentException or
                                                           InvalidDataException or OutOfMemoryException or
                                                           System.Runtime.InteropServices.ExternalException)
                {
                    Trace.TraceWarning("Vorheriger Launcher-Hintergrund konnte nicht wiederhergestellt werden: {0}",
                        restoreException.Message);
                    _playStage.SetBackground(null);
                }
            }
            ShowError("Hintergrund konnte nicht geändert werden", exception);
        }
    }

    private string CopyBackgroundToStorage(string sourcePath)
    {
        string extension = Path.GetExtension(sourcePath).ToLowerInvariant();
        if (extension is not (".png" or ".jpg" or ".jpeg" or ".bmp" or ".gif"))
            throw new InvalidDataException("Dieses Bildformat wird nicht unterstützt.");
        string directory = Path.Combine(_profileStore.RootDirectory, "Appearance");
        Directory.CreateDirectory(directory);
        string destination = Path.Combine(directory, "launcher-background" + extension);
        string temporary = destination + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            File.Copy(sourcePath, temporary);
            File.Move(temporary, destination, true);
            return destination;
        }
        finally
        {
            if (File.Exists(temporary))
            {
                try
                {
                    File.Delete(temporary);
                }
                catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
                {
                    Trace.TraceWarning("Temporäres Hintergrundbild konnte nicht entfernt werden: {0}",
                        exception.Message);
                }
            }
        }
    }

    private void ResetLauncherBackground()
    {
        string? previous = _state.CustomBackgroundPath;
        try
        {
            if (_playStage is null) throw new InvalidOperationException("Die Startseite ist nicht bereit.");
            _playStage.SetBackground(null);
            _state.CustomBackgroundPath = null;
            _profileStore.Save(_state);
            SetStatus("Standardhintergrund wiederhergestellt.");
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or
                                           InvalidOperationException or System.Text.Json.JsonException)
        {
            _state.CustomBackgroundPath = previous;
            if (_playStage is not null)
            {
                try
                {
                    _playStage.SetBackground(previous);
                }
                catch (Exception restoreException) when (restoreException is IOException or
                                                           UnauthorizedAccessException or ArgumentException or
                                                           InvalidDataException or OutOfMemoryException or
                                                           System.Runtime.InteropServices.ExternalException)
                {
                    Trace.TraceWarning("Vorheriger Launcher-Hintergrund konnte nicht wiederhergestellt werden: {0}",
                        restoreException.Message);
                    _playStage.SetBackground(null);
                }
            }
            ShowError("Hintergrund konnte nicht zurückgesetzt werden", exception);
        }
    }

    private void StopServerBridges()
    {
        foreach (var bridge in _serverBridges.Values) bridge.Dispose();
        _serverBridges.Clear();
        _gameServers.Clear();
    }

    private void SaveDiscordSetting()
    {
        if (_refreshingSettings || !_showDiscordActivity.Enabled) return;
        bool previous = _state.ShowDiscordActivity;
        _state.ShowDiscordActivity = _showDiscordActivity.Checked;
        try
        {
            _profileStore.Save(_state);
        }
        catch (Exception exception)
        {
            _state.ShowDiscordActivity = previous;
            _refreshingSettings = true;
            _showDiscordActivity.Checked = previous;
            _refreshingSettings = false;
            ShowError("Einstellung konnte nicht gespeichert werden", exception);
            return;
        }
        UpdateDiscordSetting();
    }

    private void UpdateDiscordSetting()
    {
        int generation = ++_discordGeneration;
        _discordPresence?.Dispose();
        _discordPresence = null;
        if (!_state.ShowDiscordActivity)
        {
            StopServerBridges();
            _discordStatus.Text = "Discord-Aktivität ausgeschaltet.";
            return;
        }
        _discordStatus.Text = "Verbinde mit Discord …";
        _discordPresence = new DiscordPresence(message =>
        {
            if (!IsHandleCreated || IsDisposed || Disposing) return;
            try
            {
                BeginInvoke(() =>
                {
                    if (generation == _discordGeneration && !IsDisposed) _discordStatus.Text = message;
                });
            }
            catch (InvalidOperationException) when (!IsHandleCreated || IsDisposed || Disposing)
            {
            }
        });
        UpdateDiscordGame();
    }

    private void UpdateDiscordGame()
    {
        var game = _runningGames.LastOrDefault();
        _gameServers.TryGetValue(game.Key, out string? server);
        _discordPresence?.SetGame(game.Value.Version, game.Value.Version is null ? null : game.Value.Started, server);
    }

    private void UpdateGameServer(Guid gameId, string? server)
    {
        if (!_state.ShowDiscordActivity || !_state.ShowDiscordServer || !_serverBridges.ContainsKey(gameId)) return;
        string? cleaned = server is null ? null : string.Concat(server.EnumerateRunes()
            .Where(rune => !System.Text.Rune.IsControl(rune))
            .Take(70).Select(rune => rune.ToString())).Trim();
        if (string.IsNullOrWhiteSpace(cleaned))
        {
            if (!_gameServers.Remove(gameId)) return;
        }
        else
        {
            if (_gameServers.TryGetValue(gameId, out string? previous) && previous == cleaned) return;
            _gameServers[gameId] = cleaned;
        }
        UpdateDiscordGame();
    }

    private async Task RedeemBadgeCodeAsync()
    {
        if (_busy) return;
        if (_runningGames.Count > 0)
        {
            MessageBox.Show(this, "Bitte beende zuerst Minecraft, bevor du einen Badge-Code einlöst.",
                "Badge-Code", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }

        using var dialog = new Form
        {
            Text = "Badge-Code einlösen",
            StartPosition = FormStartPosition.CenterParent,
            FormBorderStyle = FormBorderStyle.FixedDialog,
            ClientSize = new Size(420, 160),
            MinimizeBox = false,
            MaximizeBox = false,
            ShowInTaskbar = false
        };
        var label = new Label
        {
            Text = "Gib deinen persönlichen Badge-Code ein:",
            AutoSize = true,
            Location = new Point(18, 18)
        };
        var input = new TextBox
        {
            Location = new Point(18, 52),
            Width = 382,
            MaxLength = 128,
            UseSystemPasswordChar = true
        };
        var accept = new Button { Text = "Einlösen", DialogResult = DialogResult.OK, Location = new Point(230, 105), Size = new Size(80, 30) };
        var cancel = new Button { Text = "Abbrechen", DialogResult = DialogResult.Cancel, Location = new Point(320, 105), Size = new Size(80, 30) };
        dialog.Controls.AddRange([label, input, accept, cancel]);
        dialog.AcceptButton = accept;
        dialog.CancelButton = cancel;
        if (dialog.ShowDialog(this) != DialogResult.OK) return;
        string code = input.Text.Trim();
        input.Clear();
        SetBusy(true, "Löse Badge-Code ein …");
        try
        {
            _session ??= await AuthenticateAsyncAndReturnSession();
            var service = await BadgeService.RegisterAsync(_session, _closing.Token);
            string badge = await service.RedeemAsync(code, _closing.Token);
            SetStatus($"Badge „{badge}“ wurde freigeschaltet.");
            MessageBox.Show(this, $"Badge „{badge}“ wurde deinem Minecraft-Konto zugeordnet.",
                "Badge freigeschaltet", MessageBoxButtons.OK, MessageBoxIcon.Information);
        }
        catch (OperationCanceledException) when (_closing.IsCancellationRequested) { }
        catch (Exception exception)
        {
            SetStatus("Badge-Code konnte nicht eingelöst werden.");
            ShowError("Badge-Code konnte nicht eingelöst werden", exception);
        }
        finally { SetBusy(false); }
    }

    private void SaveConsoleSetting()
    {
        if (_refreshingSettings || !_showGameConsole.Enabled)
        {
            return;
        }

        bool previous = _state.ShowGameConsole;
        _state.ShowGameConsole = _showGameConsole.Checked;
        try
        {
            _profileStore.Save(_state);
            SetStatus(_state.ShowGameConsole
                ? "Spielkonsole für den nächsten Start aktiviert."
                : "Spielkonsole für den nächsten Start deaktiviert.");
        }
        catch (Exception exception)
        {
            _state.ShowGameConsole = previous;
            _refreshingSettings = true;
            _showGameConsole.Checked = previous;
            _refreshingSettings = false;
            ShowError("Einstellung konnte nicht gespeichert werden", exception);
        }
    }

    private void SaveStartupSetting()
    {
        if (_refreshingSettings)
        {
            return;
        }

        bool previous = _state.StartWithWindows;
        _state.StartWithWindows = _startWithWindows.Checked;
        try
        {
            string executable = Environment.ProcessPath ?? "";
            using var key = Microsoft.Win32.Registry.CurrentUser.CreateSubKey(
                @"Software\Microsoft\Windows\CurrentVersion\Run");
            if (_state.StartWithWindows)
            {
                if (string.IsNullOrWhiteSpace(executable))
                    throw new InvalidOperationException("Der Launcher-Pfad konnte nicht ermittelt werden.");
                key?.SetValue("ZERO CLIENT", $"\"{executable}\"");
            }
            else
            {
                key?.DeleteValue("ZERO CLIENT", false);
            }
            _profileStore.Save(_state);
            SetStatus(_state.StartWithWindows
                ? "ZERO CLIENT startet jetzt automatisch mit Windows."
                : "Automatischer Windows-Start wurde deaktiviert.");
        }
        catch (Exception exception)
        {
            _state.StartWithWindows = previous;
            _refreshingSettings = true;
            _startWithWindows.Checked = previous;
            _refreshingSettings = false;
            ShowError("Windows-Start konnte nicht gespeichert werden", exception);
        }
    }

    private void SaveWindowModeSetting()
    {
        if (_refreshingSettings || _startMode.SelectedIndex < 0)
        {
            return;
        }

        bool previous = _state.StartFullscreen;
        _state.StartFullscreen = _startMode.SelectedIndex == 1;
        try
        {
            _profileStore.Save(_state);
            if (_state.StartFullscreen)
            {
                WindowState = FormWindowState.Maximized;
            }
            else
            {
                WindowState = FormWindowState.Normal;
                Size = new Size(1200, 760);
                CenterToScreen();
            }
            SetStatus(_state.StartFullscreen
                ? "Launcher startet künftig im Vollbildmodus."
                : "Launcher startet künftig im normalen Fenster.");
        }
        catch (Exception exception)
        {
            _state.StartFullscreen = previous;
            _refreshingSettings = true;
            _startMode.SelectedIndex = previous ? 1 : 0;
            _refreshingSettings = false;
            ShowError("Fenster-Modus konnte nicht gespeichert werden", exception);
        }
    }

    private void SelectJavaExecutable()
    {
        string? currentDirectory = string.IsNullOrWhiteSpace(_state.JavaPath)
            ? null
            : Path.GetDirectoryName(_state.JavaPath);
        using var dialog = new OpenFileDialog
        {
            Title = "Java für Minecraft auswählen",
            Filter = "Java-Programm (javaw.exe;java.exe)|javaw.exe;java.exe|Alle Dateien (*.*)|*.*",
            CheckFileExists = true,
            Multiselect = false,
            FileName = string.IsNullOrWhiteSpace(_state.JavaPath)
                ? ""
                : Path.GetFileName(_state.JavaPath),
            InitialDirectory = currentDirectory is not null && Directory.Exists(currentDirectory)
                ? currentDirectory
                : Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles)
        };
        if (dialog.ShowDialog(this) == DialogResult.OK)
        {
            SaveJavaPathSetting(dialog.FileName);
        }
    }

    private void SaveJavaPathSetting(string? path)
    {
        string? previous = _state.JavaPath;
        try
        {
            string? selectedPath = string.IsNullOrWhiteSpace(path) ? null : Path.GetFullPath(path);
            if (selectedPath is not null)
            {
                string fileName = Path.GetFileName(selectedPath);
                if (!string.Equals(fileName, "java.exe", StringComparison.OrdinalIgnoreCase) &&
                    !string.Equals(fileName, "javaw.exe", StringComparison.OrdinalIgnoreCase))
                {
                    throw new InvalidDataException("Wähle die Datei java.exe oder javaw.exe aus.");
                }
                if (!File.Exists(selectedPath))
                {
                    throw new FileNotFoundException("Die ausgewählte Java-Datei wurde nicht gefunden.", selectedPath);
                }
            }

            _state.JavaPath = selectedPath;
            _profileStore.Save(_state);
            _javaPath.Text = selectedPath ?? "";
            SetStatus(selectedPath is null
                ? "CmlLib wählt Java automatisch aus."
                : "Java-Pfad für Minecraft gespeichert.");
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or
                                           InvalidDataException or System.Text.Json.JsonException or
                                           ArgumentException or NotSupportedException)
        {
            _state.JavaPath = previous;
            _javaPath.Text = previous ?? "";
            ShowError("Java-Einstellung konnte nicht gespeichert werden", exception);
        }
    }

    private async Task InitializeAsync()
    {
        SetBusy(true, "Lade Minecraft-Versionen und Profile …");
        try
        {
            _state = _profileStore.Load();
            _state.FavoriteServers ??= [];
            _state.RecentProfileIds ??= [];
            if (_state.Profiles is null)
            {
                throw new InvalidDataException("Die Profildatei enthält keine gültige Profilliste.");
            }
            if (!Enum.IsDefined(_state.Theme) || !Enum.IsDefined(_state.IntroAnimation))
                throw new InvalidDataException("Die Profildatei enthält ungültige Darstellungseinstellungen.");
            if (_state.FavoriteServers.Any(server => server is null ||
                    string.IsNullOrWhiteSpace(server.Name) || server.Name.Length > 40 ||
                    server.Name.Any(char.IsControl) ||
                    !IsValidServerAddress(server.Address)))
                throw new InvalidDataException("Die Profildatei enthält einen ungültigen Server-Favoriten.");
            RefreshServerList();

            try
            {
                RefreshSkinLibrary(selectFirst: true);
            }
            catch (Exception exception)
            {
                ShowError("Skin-Sammlung konnte nicht geladen werden", exception);
            }

            _refreshingSettings = true;
            _showGameConsole.Checked = _state.ShowGameConsole;
            _showDiscordActivity.Checked = _state.ShowDiscordActivity;
            _showDiscordServer.Checked = _state.ShowDiscordServer;
            _startWithWindows.Checked = _state.StartWithWindows;
            _startMode.SelectedIndex = _state.StartFullscreen ? 1 : 0;
            _javaPath.Text = _state.JavaPath ?? "";
            _minimizeOnGameStart.Checked = _state.MinimizeOnGameStart;
            _themeSelector.SelectedIndex = (int)_state.Theme;
            _introAnimationSelector.SelectedIndex = (int)_state.IntroAnimation;
            _refreshingSettings = false;
            _showGameConsole.Enabled = true;
            _showDiscordActivity.Enabled = true;
            _showDiscordServer.Enabled = true;
            UpdateDiscordSetting();

            var availableVersions = await _versionCatalog.GetAllVersionsAsync();
            _versions = availableVersions
                .Where(version => string.Equals(
                    version.Type?.ToString(),
                    "release",
                    StringComparison.OrdinalIgnoreCase))
                .Select(version => version.Name)
                .Where(name => !string.IsNullOrWhiteSpace(name))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();

            if (_versions.Count == 0)
            {
                throw new InvalidOperationException("Es wurden keine Minecraft-Releases gefunden.");
            }

            if (_state.Profiles.Count == 0)
            {
                _state.Profiles.Add(new LauncherProfile
                {
                    Name = "Vanilla",
                    MinecraftVersion = _versions[0],
                    Loader = ModLoader.Vanilla
                });
            }

            if (_state.Profiles.Any(profile =>
                    string.IsNullOrWhiteSpace(profile.Name) ||
                    string.IsNullOrWhiteSpace(profile.MinecraftVersion) ||
                    !Enum.IsDefined(profile.Loader) ||
                    profile.PlayTimeSeconds < 0 ||
                    !_versions.Contains(profile.MinecraftVersion, StringComparer.OrdinalIgnoreCase)))
            {
                throw new InvalidDataException("Mindestens ein gespeichertes Profil enthält ungültige Einstellungen.");
            }

            if (_state.Profiles.Select(profile => profile.Id).Distinct(StringComparer.Ordinal).Count() !=
                _state.Profiles.Count)
            {
                throw new InvalidDataException("Die Profildatei enthält doppelte Profilkennungen.");
            }
            _state.RecentProfileIds = _state.RecentProfileIds
                .Where(id => !string.IsNullOrWhiteSpace(id) &&
                             _state.Profiles.Any(profile => profile.Id == id))
                .Distinct(StringComparer.Ordinal)
                .Take(8)
                .ToList();

            if (_state.Profiles.Select(profile => profile.Name)
                    .Distinct(StringComparer.OrdinalIgnoreCase)
                    .Count() != _state.Profiles.Count)
            {
                throw new InvalidDataException("Die Profildatei enthält doppelte Profilnamen.");
            }

            foreach (var profile in _state.Profiles)
            {
                _profileStore.GetProfileDirectory(profile);
            }

            if (_state.Profiles.All(profile => profile.Id != _state.ActiveProfileId))
            {
                _state.ActiveProfileId = _state.Profiles[0].Id;
            }

            _profileStore.Save(_state);
            if (!string.IsNullOrWhiteSpace(_state.CustomBackgroundPath))
            {
                try
                {
                    _playStage?.SetBackground(_state.CustomBackgroundPath);
                }
                catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or
                                                   ArgumentException or InvalidDataException or OutOfMemoryException or
                                                   System.Runtime.InteropServices.ExternalException)
                {
                    Trace.TraceWarning("Launcher-Hintergrund konnte nicht geladen werden: {0}", exception.Message);
                    MessageBox.Show(this,
                        "Das gespeicherte Hintergrundbild konnte nicht geladen werden. Der Standardhintergrund bleibt aktiv.\n\n" +
                        exception.Message,
                        "Hintergrundbild", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                }
            }
            RefreshProfiles();
            SetStatus($"{_versions.Count} Release-Versionen verfügbar.");
        }
        catch (Exception exception)
        {
            SetStatus("Launcher konnte nicht vollständig geladen werden.");
            ShowError("Initialisierung fehlgeschlagen", exception);
        }
        finally
        {
            SetBusy(false);
        }
    }

    private async Task AuthenticateAsync()
    {
        if (_busy)
        {
            return;
        }

        SetBusy(true, "Microsoft-Anmeldung wird geöffnet …");
        try
        {
            var loginHandler = JELoginHandlerBuilder.BuildDefault();
            _session = await loginHandler.Authenticate();
            UpdateAccountDisplay(_session);
            SetStatus($"Verbunden als {_session.Username}.");
        }
        catch (Exception exception)
        {
            SetStatus("Anmeldung fehlgeschlagen.");
            ShowError("Microsoft-Anmeldung fehlgeschlagen", exception);
        }
        finally
        {
            SetBusy(false);
        }
    }

    private async Task LaunchSelectedProfileAsync(string? serverAddress = null)
    {
        if (_busy)
        {
            return;
        }

        if (!string.IsNullOrWhiteSpace(_state.JavaPath) && !File.Exists(_state.JavaPath))
        {
            MessageBox.Show(this,
                "Die ausgewählte Java-Datei ist nicht mehr verfügbar. Wähle in den Einstellungen eine andere Java-Version oder aktiviere die automatische Auswahl.",
                "Java nicht gefunden", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }

        var profile = GetActiveProfile();
        if (profile is null)
        {
            SetStatus("Erstelle zuerst ein Spielprofil.");
            return;
        }
        if (_runningGameProfiles.Values.Contains(profile.Id, StringComparer.Ordinal))
        {
            MessageBox.Show(this, "Dieses Profil läuft bereits. Schließe Minecraft zuerst.",
                "Profil läuft", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }

        ServerEndpoint? joinServer = null;
        if (serverAddress is not null)
        {
            try
            {
                joinServer = ServerEndpoint.Parse(serverAddress);
            }
            catch (InvalidDataException exception)
            {
                MessageBox.Show(this, exception.Message, "Serveradresse ungültig",
                    MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
        }

        SetBusy(true, $"Bereite {profile.Name} vor …");
        _launchButton.IsLaunching = true;
        bool showGameConsole = _state.ShowGameConsole;
        try
        {
            await Task.Yield();
            if (IsDisposed || Disposing)
            {
                return;
            }
            _session ??= await AuthenticateAsyncAndReturnSession();
            SetStatus($"Erstelle Sicherungspunkt für {profile.Name} …");
            string? restorePoint = await Task.Run(() =>
                ProfileBackupStore.CreateRestorePoint(_profileStore, profile), _closing.Token);
            if (restorePoint is not null)
                SetStatus($"Sicherungspunkt erstellt. Bereite {profile.Name} vor …");

            var profilePath = new MinecraftPath(_profileStore.GetProfileDirectory(profile));
            var launcher = new MinecraftLauncher(profilePath);
            launcher.FileProgressChanged += (_, args) =>
                SetStatus($"{args.EventType}: {args.Name}");

            string versionToLaunch = profile.MinecraftVersion;
            switch (profile.Loader)
            {
                case ModLoader.Fabric:
                    SetStatus($"Installiere Fabric für Minecraft {profile.MinecraftVersion} …");
                    using (var httpClient = new HttpClient())
                    {
                        var installer = new FabricInstaller(httpClient);
                        versionToLaunch = await installer.Install(profile.MinecraftVersion, profilePath);
                    }
                    break;
                case ModLoader.Forge:
                    if (!profile.ForgeRedirectAcknowledged &&
                        MessageBox.Show(
                            this,
                            "Der Forge-Installer kann nach der ersten Installation eine externe Weiterleitungs-/Werbeseite öffnen. Möchtest du fortfahren?",
                            "Hinweis zur Forge-Installation",
                            MessageBoxButtons.YesNo,
                            MessageBoxIcon.Warning) != DialogResult.Yes)
                    {
                        SetStatus("Forge-Installation abgebrochen.");
                        return;
                    }

                    SetStatus($"Installiere Forge für Minecraft {profile.MinecraftVersion} …");
                    versionToLaunch = await new ForgeInstaller(launcher).Install(profile.MinecraftVersion);
                    if (!profile.ForgeRedirectAcknowledged)
                    {
                        profile.ForgeRedirectAcknowledged = true;
                        _profileStore.Save(_state);
                    }
                    break;
                case ModLoader.NeoForge:
                    SetStatus($"Installiere NeoForge für Minecraft {profile.MinecraftVersion} …");
                    versionToLaunch = await new NeoForgeInstaller(launcher).Install(profile.MinecraftVersion);
                    break;
            }

            if (profile.Loader != ModLoader.Vanilla)
            {
                List<string> unavailable;
                try
                {
                    unavailable = await PrepareRequiredModsAsync(profile, _profileStore.GetModsDirectory(profile));
                }
                finally
                {
                    if (!IsDisposed && !Disposing) RefreshModsList();
                }
                if (unavailable.Count > 0)
                {
                    string names = string.Join(", ", unavailable);
                    MessageBox.Show(this,
                        $"Für Minecraft {profile.MinecraftVersion} mit {profile.Loader} gibt es keine stabile Version von: {names}. " +
                        "Das Spiel wird ohne diese automatische Installation gestartet.",
                        "Mods nicht verfügbar", MessageBoxButtons.OK, MessageBoxIcon.Information);
                }
            }

            SetStatus($"Installiere bzw. starte Minecraft {versionToLaunch} …");
            var launchOptions = new MLaunchOption
            {
                Session = _session,
                MaximumRamMb = profile.MaximumRamMb > 0 ? profile.MaximumRamMb : 4096
            };
            if (!string.IsNullOrWhiteSpace(_state.JavaPath))
            {
                launchOptions.JavaPath = _state.JavaPath;
            }

            var process = await launcher.InstallAndBuildProcessAsync(versionToLaunch, launchOptions);
            if (joinServer is { } endpoint)
                process.StartInfo.Arguments += endpoint.ToLaunchArguments();
            if (RequiredLauncherMod.AppliesTo(profile))
            {
                process.StartInfo.UseShellExecute = false;
            }
            var gameId = Guid.NewGuid();
            ServerPresenceBridge? serverBridge = null;
            BadgeBridge? badgeBridge = null;
            if (RequiredLauncherMod.AppliesTo(profile) && _state.ShowDiscordActivity && _state.ShowDiscordServer)
            {
                try
                {
                    serverBridge = new ServerPresenceBridge(server =>
                    {
                        if (!IsHandleCreated || IsDisposed || Disposing) return;
                        try
                        {
                            BeginInvoke(() => UpdateGameServer(gameId, server));
                        }
                        catch (InvalidOperationException) when (!IsHandleCreated || IsDisposed || Disposing)
                        {
                        }
                    });
                    process.StartInfo.Environment["POLSKALAUNCHER_PRESENCE_PORT"] = serverBridge.Port.ToString(System.Globalization.CultureInfo.InvariantCulture);
                    process.StartInfo.Environment["POLSKALAUNCHER_PRESENCE_TOKEN"] = serverBridge.Secret;
                }
                catch (Exception exception) when (exception is System.Net.Sockets.SocketException or IOException or UnauthorizedAccessException)
                {
                    serverBridge?.Dispose();
                    serverBridge = null;
                    Trace.TraceWarning($"Serverstatus konnte nicht gestartet werden: {exception.Message}");
                    MessageBox.Show(this,
                        "Die Serveranzeige konnte nicht gestartet werden. Minecraft wird ohne Serveranzeige gestartet.",
                        "Discord-Serveranzeige", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                }
                catch
                {
                    serverBridge?.Dispose();
                    process.Dispose();
                    throw;
                }
            }
            if (RequiredLauncherMod.AppliesTo(profile))
            {
                try
                {
                    SetStatus("Verbinde den Badge-Dienst …");
                    var badgeService = await BadgeService.RegisterAsync(_session, _closing.Token);
                    badgeBridge = new BadgeBridge(badgeService, message =>
                    {
                        if (!IsHandleCreated || IsDisposed || Disposing) return;
                        try { BeginInvoke(() => SetStatus(message)); }
                        catch (InvalidOperationException) when (!IsHandleCreated || Disposing) { }
                    }, () => _gameServers.TryGetValue(gameId, out string? server) ? server : null);
                    process.StartInfo.Environment["POLSKALAUNCHER_BADGE_PORT"] =
                        badgeBridge.Port.ToString(System.Globalization.CultureInfo.InvariantCulture);
                    process.StartInfo.Environment["POLSKALAUNCHER_BADGE_TOKEN"] = badgeBridge.Secret;
                }
                catch (Exception exception) when (exception is HttpRequestException or IOException or
                                                   System.Text.Json.JsonException or TaskCanceledException &&
                                                   !_closing.IsCancellationRequested)
                {
                    badgeBridge?.Dispose();
                    badgeBridge = null;
                    Trace.TraceWarning("Badge-Dienst: {0}", exception.Message);
                    MessageBox.Show(this,
                        "Der Badge-Dienst konnte nicht verbunden werden. Minecraft startet ohne Spieler-Badges. " +
                        "Prüfe, ob der Dienst aktuell veröffentlicht und erreichbar ist.",
                        "Spieler-Badges", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                }
                catch
                {
                    badgeBridge?.Dispose();
                    serverBridge?.Dispose();
                    process.Dispose();
                    throw;
                }
            }
            Task? consoleCapture = null;
            if (showGameConsole)
            {
                process.StartInfo.UseShellExecute = false;
                process.StartInfo.RedirectStandardOutput = true;
                process.StartInfo.RedirectStandardError = true;
                var console = new GameConsoleForm(profile.Name);
                try
                {
                    console.Show(this);
                    if (!process.Start())
                    {
                        throw new InvalidOperationException("Der Minecraft-Prozess konnte nicht gestartet werden.");
                    }

                    consoleCapture = console.StartCapture(process);
                }
                catch
                {
                    console.Close();
                    badgeBridge?.Dispose();
                    serverBridge?.Dispose();
                    process.Dispose();
                    throw;
                }
            }
            else
            {
                try
                {
                    if (!process.Start())
                        throw new InvalidOperationException("Der Minecraft-Prozess konnte nicht gestartet werden.");
                }
                catch
                {
                    badgeBridge?.Dispose();
                    serverBridge?.Dispose();
                    process.Dispose();
                    throw;
                }
            }
            long gameStarted = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
            _runningGames.Add(gameId, (profile.MinecraftVersion, gameStarted));
            _runningGameProfiles.Add(gameId, profile.Id);
            RecordRecentProfile(profile.Id);
            if (_state.MinimizeOnGameStart) WindowState = FormWindowState.Minimized;
            UpdateModToggle();
            if (serverBridge is not null) _serverBridges.Add(gameId, serverBridge);
            if (badgeBridge is not null) _badgeBridges.Add(gameId, badgeBridge);
            UpdateDiscordGame();
            _ = ObserveGameAsync(process, gameId, profile.Id, gameStarted, consoleCapture);
            SetStatus($"{profile.Name} wurde gestartet.");
        }

        catch (Exception exception)
        {
            _launchButton.IsLaunching = false;
            SetStatus($"Start von {profile.Name} fehlgeschlagen.");
            ShowError("Minecraft konnte nicht gestartet werden", exception);
        }
        finally
        {
            _launchButton.IsLaunching = false;
            SetBusy(false);
        }
    }

    private async Task ObserveGameAsync(
        Process process, Guid gameId, string profileId, long startedAt, Task? consoleCapture)
    {
        try
        {
            await process.WaitForExitAsync().ConfigureAwait(false);
            long elapsedSeconds = Math.Max(0, DateTimeOffset.UtcNow.ToUnixTimeSeconds() - startedAt);
            Exception? playTimeError = null;
            try
            {
                _profileStore.RecordPlayTime(profileId, elapsedSeconds);
            }
            catch (Exception exception) when (exception is InvalidOperationException or IOException or
                                               UnauthorizedAccessException or OverflowException or
                                               System.Text.Json.JsonException)
            {
                playTimeError = exception;
                Trace.TraceError("Spielzeit konnte nicht gespeichert werden: {0}", exception);
            }
            if (IsHandleCreated && !IsDisposed && !Disposing)
            {
                try
                {
                    BeginInvoke(() => CompleteGameSession(gameId, profileId, playTimeError));
                }
                catch (InvalidOperationException) when (!IsHandleCreated || IsDisposed || Disposing)
                {
                }
            }
            if (consoleCapture is not null) await consoleCapture.ConfigureAwait(false);
        }
        catch (Exception exception) when (exception is InvalidOperationException or IOException or
                                           UnauthorizedAccessException or OverflowException or
                                           System.Text.Json.JsonException)
        {
            Trace.TraceError($"Minecraft-Prozessüberwachung: {exception}");
        }
        finally
        {
            process.Dispose();
        }
    }

    private void CompleteGameSession(Guid gameId, string profileId, Exception? playTimeError)
    {
        _runningGames.Remove(gameId);
        _runningGameProfiles.Remove(gameId);
        if (playTimeError is not null)
        {
            ShowError("Spielzeit konnte nicht gespeichert werden", playTimeError);
        }
        else
        {
            try
            {
                long savedPlayTime = _profileStore.Load().Profiles
                    .FirstOrDefault(candidate => candidate.Id == profileId)?.PlayTimeSeconds ?? 0;
                var profile = _state.Profiles.FirstOrDefault(candidate => candidate.Id == profileId);
                if (profile is not null) profile.PlayTimeSeconds = savedPlayTime;
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or
                                               InvalidDataException or System.Text.Json.JsonException)
            {
                ShowError("Spielzeit konnte nicht geladen werden", exception);
            }
        }
        UpdateModToggle();
        if (_serverBridges.Remove(gameId, out var bridge)) bridge.Dispose();
        if (_badgeBridges.Remove(gameId, out var badgeBridge)) badgeBridge.Dispose();
        _gameServers.Remove(gameId);
        UpdateDiscordGame();
        RefreshProfileDetails();
    }

    private async Task<CmlLib.Core.Auth.MSession> AuthenticateAsyncAndReturnSession()
    {
        SetStatus("Microsoft-Anmeldung wird geöffnet …");
        var loginHandler = JELoginHandlerBuilder.BuildDefault();
        _session = await loginHandler.Authenticate();
        UpdateAccountDisplay(_session);
        return _session;
    }

    private void UpdateAccountDisplay(CmlLib.Core.Auth.MSession session)
    {
        _accountHeadLoad?.Cancel();
        SetAccountHead(null);
        _loginButton.Text = $"Angemeldet: {session.Username}";
        _loginButton.AccessibleDescription = "Der Minecraft-Spielerkopf wird geladen.";
        _accountToolTip.SetToolTip(_loginButton, "Der Minecraft-Spielerkopf wird geladen.");
        RefreshHomeDashboard();

        var cancellation = CancellationTokenSource.CreateLinkedTokenSource(_closing.Token);
        _accountHeadLoad = cancellation;
        _ = LoadAccountHeadAsync(session, cancellation);
    }

    private async Task LoadAccountHeadAsync(
        CmlLib.Core.Auth.MSession session, CancellationTokenSource cancellation)
    {
        try
        {
            Bitmap head = await MinecraftAccountHead.LoadAsync(session.AccessToken ?? "", cancellation.Token);
            if (cancellation.IsCancellationRequested || IsDisposed || Disposing ||
                !ReferenceEquals(_accountHeadLoad, cancellation))
            {
                head.Dispose();
                return;
            }

            SetAccountHead(head);
            _loginButton.AccessibleDescription = $"Minecraft-Spielerkopf von {session.Username}.";
            _accountToolTip.SetToolTip(_loginButton, $"Angemeldet als {session.Username}.");
        }
        catch (OperationCanceledException) when (cancellation.IsCancellationRequested)
        {
        }
        catch (Exception exception) when (exception is HttpRequestException or IOException or
                                           InvalidDataException or System.Text.Json.JsonException or
                                           ArgumentException or System.Runtime.InteropServices.ExternalException or
                                           OperationCanceledException)
        {
            if (!IsDisposed && !Disposing && ReferenceEquals(_accountHeadLoad, cancellation))
            {
                _loginButton.Text = $"⚠ Angemeldet: {session.Username}";
                const string message = "Spielerkopf konnte nicht geladen werden. Erneut anmelden zum Wiederholen.";
                _loginButton.AccessibleDescription = message;
                _accountToolTip.SetToolTip(_loginButton, message);
            }
        }
        finally
        {
            if (ReferenceEquals(_accountHeadLoad, cancellation))
            {
                _accountHeadLoad = null;
            }
            cancellation.Dispose();
        }
    }

    private void SetAccountHead(Image? head)
    {
        Image? previous = _loginButton.Image;
        _loginButton.Image = head;
        previous?.Dispose();
        RefreshHomeDashboard();
    }

    private async Task<List<string>> PrepareRequiredModsAsync(LauncherProfile profile, string modsDirectory)
    {
        var unavailable = new List<string>();
        if (profile.Loader == ModLoader.Vanilla)
            return unavailable;

        if (RequiredLauncherMod.AppliesTo(profile))
        {
            SetStatus("Prüfe die erforderliche ZERO CLIENT-Mod …");
            RequiredLauncherMod.EnsureInstalled(profile, modsDirectory);
        }

        foreach (var (projectId, name) in new[]
                 {
                     (AutomaticRequiredMods.CommandKeysProjectId, "Command Keys"),
                     (AutomaticRequiredMods.UcUtilsProjectId, "UCUtils")
                 })
        {
            SetStatus($"Prüfe {name} und benötigte Abhängigkeiten …");
            if (!await AutomaticRequiredMods.EnsureInstalledAsync(
                    profile, modsDirectory, projectId, new Progress<string>(SetStatus), _closing.Token))
                unavailable.Add(name);
        }

        if (profile.Loader == ModLoader.Fabric && RequiredLauncherMod.AppliesTo(profile))
        {
            SetStatus("Prüfe Mod Menu und ModMenu Badges Lib …");
            if (!await AutomaticRequiredMods.EnsureInstalledAsync(
                    profile, modsDirectory, AutomaticRequiredMods.ModMenuBadgesProjectId,
                    new Progress<string>(SetStatus), _closing.Token))
                throw new InvalidOperationException(
                    $"Für Minecraft {profile.MinecraftVersion} mit Fabric ist keine stabile Version von ModMenu Badges Lib verfügbar.");
        }

        return unavailable;
    }

    private async Task CreateProfileAsync()
    {
        if (_versions.Count == 0 || _busy)
        {
            return;
        }

        using var dialog = new ProfileDialog(_versions);
        if (dialog.ShowDialog(this) != DialogResult.OK)
        {
            return;
        }

        var profile = dialog.CreateProfile();
        if (_state.Profiles.Any(existing =>
                string.Equals(existing.Name, profile.Name, StringComparison.OrdinalIgnoreCase)))
        {
            MessageBox.Show(this, "Ein Profil mit diesem Namen existiert bereits.", "Name bereits vergeben");
            return;
        }

        string? previousActiveId = _state.ActiveProfileId;
        string profileDirectory = _profileStore.GetProfileDirectory(profile);
        string stagingDirectory = profileDirectory + ".preparing-" + Guid.NewGuid().ToString("N");
        bool stagingCreated = false;
        bool saved = false;
        SetBusy(true, $"Bereite Profil „{profile.Name}“ vor …");
        try
        {
            if (Directory.Exists(profileDirectory) || Directory.Exists(stagingDirectory))
                throw new IOException("Der Spielordner für das neue Profil ist bereits vorhanden.");
            Directory.CreateDirectory(stagingDirectory);
            stagingCreated = true;
            List<string> unavailable = await PrepareRequiredModsAsync(profile, Path.Combine(stagingDirectory, "mods"));
            _closing.Token.ThrowIfCancellationRequested();
            Directory.Move(stagingDirectory, profileDirectory);
            stagingCreated = false;
            _state.Profiles.Add(profile);
            _state.ActiveProfileId = profile.Id;
            _profileStore.Save(_state);
            saved = true;
            RefreshProfiles();
            SetStatus($"Profil „{profile.Name}“ erstellt.");
            if (unavailable.Count > 0)
                MessageBox.Show(this,
                    $"Für Minecraft {profile.MinecraftVersion} mit {profile.Loader} gibt es keine stabile Version von: " +
                    $"{string.Join(", ", unavailable)}. Das Profil wurde ohne diese Mods erstellt.",
                    "Mods nicht verfügbar", MessageBoxButtons.OK, MessageBoxIcon.Information);
        }
        catch (OperationCanceledException) when (_closing.IsCancellationRequested)
        {
        }
        catch (Exception exception)
        {
            if (!saved)
            {
                _state.Profiles.Remove(profile);
                _state.ActiveProfileId = previousActiveId;
            }
            if (!IsDisposed && !Disposing)
            {
                SetStatus("Profil konnte nicht erstellt werden.");
                ShowError("Profil konnte nicht erstellt werden", exception);
            }
        }
        finally
        {
            if (stagingCreated)
            {
                try
                {
                    Directory.Delete(stagingDirectory, true);
                }
                catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
                {
                    Trace.TraceError("Temporärer Profilordner konnte nicht entfernt werden: {0}: {1}",
                        stagingDirectory, exception);
                    if (!IsDisposed && !Disposing)
                        ShowError($"Temporärer Profilordner konnte nicht entfernt werden: {stagingDirectory}", exception);
                }
            }
            if (!IsDisposed && !Disposing)
                SetBusy(false);
        }
    }

    private async Task DuplicateSelectedProfileAsync()
    {
        if (_busy || _profileList.SelectedItem is not LauncherProfile profile) return;
        if (_runningGameProfiles.Values.Contains(profile.Id, StringComparer.Ordinal))
        {
            MessageBox.Show(this, "Schließe Minecraft für dieses Profil, bevor du es duplizierst.",
                "Profil läuft", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }
        if (MessageBox.Show(this,
                "Das komplette Profil mit Mods, Einstellungen und Welten wird kopiert. " +
                "Schließe Minecraft für dieses Profil, auch wenn es mit einem anderen Launcher gestartet wurde. Fortfahren?",
                "Profil duplizieren", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes)
            return;

        SetBusy(true, $"Kopiere Profil „{profile.Name}“ …");
        try
        {
            var copy = await _profileStore.DuplicateAsync(_state, profile, _closing.Token);
            if (!IsDisposed && !Disposing)
            {
                RefreshProfiles();
                SetStatus($"Profil „{copy.Name}“ dupliziert.");
            }
        }
        catch (OperationCanceledException) when (_closing.IsCancellationRequested)
        {
        }
        catch (Exception exception)
        {
            if (!IsDisposed && !Disposing)
            {
                SetStatus("Profil konnte nicht dupliziert werden.");
                ShowError("Profil konnte nicht dupliziert werden", exception);
            }
        }
        finally
        {
            if (!IsDisposed && !Disposing) SetBusy(false);
        }
    }

    private async Task ExportSelectedProfileAsync()
    {
        if (_busy || _profileList.SelectedItem is not LauncherProfile profile) return;
        if (_runningGameProfiles.Values.Contains(profile.Id, StringComparer.Ordinal))
        {
            MessageBox.Show(this, "Schließe Minecraft für dieses Profil, bevor du es exportierst.",
                "Profil läuft", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }

        using var dialog = new SaveFileDialog
        {
            Title = "ZERO CLIENT-Profil exportieren",
            Filter = "ZERO CLIENT-Profil (*.zip)|*.zip",
            FileName = $"{MakeSafeFileName(profile.Name)}.zip",
            AddExtension = true,
            DefaultExt = "zip",
            OverwritePrompt = true
        };
        if (dialog.ShowDialog(this) != DialogResult.OK) return;
        DialogResult worldChoice = MessageBox.Show(this,
            "Sollen auch deine Spielwelten mit exportiert werden? Ohne Welten ist das Paket kleiner und teilt keine persönlichen Weltdaten.",
            "Spielwelten exportieren?", MessageBoxButtons.YesNoCancel, MessageBoxIcon.Question,
            MessageBoxDefaultButton.Button2);
        if (worldChoice == DialogResult.Cancel) return;

        SetBusy(true, $"Exportiere Profil „{profile.Name}“ …");
        try
        {
            string directory = _profileStore.GetProfileDirectory(profile);
            await Task.Run(() => ProfilePackageStore.Export(
                profile, directory, dialog.FileName, worldChoice == DialogResult.Yes));
            SetStatus($"Profilpaket gespeichert: {dialog.FileName}");
        }
        catch (Exception exception)
        {
            SetStatus("Profil konnte nicht exportiert werden.");
            ShowError("Profil konnte nicht exportiert werden", exception);
        }
        finally
        {
            if (!IsDisposed && !Disposing) SetBusy(false);
        }
    }

    private async Task ImportProfileAsync()
    {
        if (_busy) return;
        using var dialog = new OpenFileDialog
        {
            Title = "ZERO CLIENT-Profil importieren",
            Filter = "ZERO CLIENT-Profil (*.zip)|*.zip",
            CheckFileExists = true,
            Multiselect = false
        };
        if (dialog.ShowDialog(this) != DialogResult.OK) return;

        SetBusy(true, "Importiere Profil …");
        try
        {
            LauncherProfile imported = await Task.Run(() =>
                ProfilePackageStore.Import(dialog.FileName, _state, _profileStore));
            RefreshProfiles();
            SetStatus($"Profil „{imported.Name}“ importiert.");
        }
        catch (Exception exception)
        {
            SetStatus("Profil konnte nicht importiert werden.");
            ShowError("Profil konnte nicht importiert werden", exception);
        }
        finally
        {
            if (!IsDisposed && !Disposing) SetBusy(false);
        }
    }

    private async Task RestoreProfileBackupAsync()
    {
        if (_busy || _profileList.SelectedItem is not LauncherProfile profile) return;
        if (_runningGameProfiles.Values.Contains(profile.Id, StringComparer.Ordinal))
        {
            MessageBox.Show(this, "Beende Minecraft für dieses Profil, bevor du es wiederherstellst.",
                "Profil läuft", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }

        IReadOnlyList<string> backups = ProfileBackupStore.List(_profileStore, profile);
        if (backups.Count == 0)
        {
            MessageBox.Show(this, "Für dieses Profil gibt es noch keinen Sicherungspunkt. " +
                "ZERO CLIENT erstellt automatisch einen, sobald sich Mods oder Einstellungen ändern.",
                "Keine Sicherungen", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }

        using var dialog = new OpenFileDialog
        {
            Title = "Wiederherstellungspunkt auswählen",
            InitialDirectory = ProfileBackupStore.GetDirectory(_profileStore, profile),
            Filter = "ZERO CLIENT-Sicherung (*.zip)|*.zip",
            CheckFileExists = true,
            Multiselect = false
        };
        if (dialog.ShowDialog(this) != DialogResult.OK) return;
        string selectedBackup = Path.GetFullPath(dialog.FileName);
        if (!backups.Any(path => string.Equals(Path.GetFullPath(path), selectedBackup,
                StringComparison.OrdinalIgnoreCase)))
        {
            MessageBox.Show(this, "Wähle einen Sicherungspunkt aus dem ZERO CLIENT-Sicherungsordner.",
                "Sicherung nicht erkannt", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }
        if (MessageBox.Show(this,
                "Mods, Konfigurationen und Ressourcen dieses Profils werden auf den Sicherungsstand zurückgesetzt. " +
                "Spielwelten bleiben unangetastet. Vor dem Zurücksetzen wird der aktuelle Stand gesichert. Fortfahren?",
                "Profil zurücksetzen", MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes)
            return;

        SetBusy(true, $"Stelle Profil „{profile.Name}“ wieder her …");
        try
        {
            await Task.Run(() => ProfileBackupStore.Restore(
                selectedBackup, _profileStore, _state, profile));
            RefreshProfiles();
            SetStatus($"Sicherung für „{profile.Name}“ wiederhergestellt.");
        }
        catch (Exception exception)
        {
            SetStatus("Profil konnte nicht wiederhergestellt werden.");
            ShowError("Profil konnte nicht wiederhergestellt werden", exception);
        }
        finally
        {
            if (!IsDisposed && !Disposing) SetBusy(false);
        }
    }

    private static string MakeSafeFileName(string name)
    {
        foreach (char invalid in Path.GetInvalidFileNameChars())
            name = name.Replace(invalid, '_');
        return string.IsNullOrWhiteSpace(name) ? "ZERO-CLIENT-Profil" : name;
    }

    private void ChooseProfileIcon()
    {
        if (_busy || _profileList.SelectedItem is not LauncherProfile profile) return;
        using var dialog = new OpenFileDialog
        {
            Title = "Profilbild auswählen",
            Filter = "Bilder (*.png;*.jpg;*.jpeg;*.bmp)|*.png;*.jpg;*.jpeg;*.bmp"
        };
        if (dialog.ShowDialog(this) != DialogResult.OK) return;
        try
        {
            SaveProfileIcon(profile, dialog.FileName);
            _profileList.Invalidate();
            SetStatus($"Profilbild für „{profile.Name}“ gespeichert.");
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or
                                           InvalidDataException or ArgumentException or System.Runtime.InteropServices.ExternalException or
                                           OutOfMemoryException)
        {
            ShowError("Profilbild konnte nicht gespeichert werden", exception);
        }
    }

    private void SaveProfileIcon(LauncherProfile profile, string sourcePath)
    {
        if (new FileInfo(sourcePath).Length > 8 * 1024 * 1024)
            throw new InvalidDataException("Das Profilbild darf höchstens 8 MB groß sein.");
        using var bitmap = new Bitmap(128, 128);
        using (var stream = File.OpenRead(sourcePath))
        using (var image = Image.FromStream(stream, true, true))
        {
            if (image.Width > 8192 || image.Height > 8192)
                throw new InvalidDataException("Das Profilbild ist zu groß.");
            float scale = Math.Min(128f / image.Width, 128f / image.Height);
            float width = image.Width * scale;
            float height = image.Height * scale;
            using var graphics = Graphics.FromImage(bitmap);
            graphics.InterpolationMode = InterpolationMode.HighQualityBicubic;
            graphics.DrawImage(image, (128 - width) / 2, (128 - height) / 2, width, height);
        }
        string path = _profileStore.GetIconPath(profile);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        string temporary = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            bitmap.Save(temporary, System.Drawing.Imaging.ImageFormat.Png);
            File.Move(temporary, path, true);
        }
        finally
        {
            if (File.Exists(temporary)) File.Delete(temporary);
        }
        if (_profileIcons.Remove(profile.Id, out var previous)) previous.Dispose();
        _profileIcons.Add(profile.Id, new Bitmap(bitmap));
        _invalidProfileIcons.Remove(profile.Id);
    }

    private void LoadProfileIcon(LauncherProfile profile)
    {
        if (_profileIcons.ContainsKey(profile.Id) || _invalidProfileIcons.Contains(profile.Id)) return;
        string path = _profileStore.GetIconPath(profile);
        if (!File.Exists(path)) return;
        try
        {
            using var stream = File.OpenRead(path);
            using var image = Image.FromStream(stream, true, true);
            _profileIcons.Add(profile.Id, new Bitmap(image));
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or
                                           ArgumentException or System.Runtime.InteropServices.ExternalException or
                                           OutOfMemoryException)
        {
            _invalidProfileIcons.Add(profile.Id);
            ShowError($"Profilbild für „{profile.Name}“ konnte nicht geladen werden", exception);
        }
    }

    private void DeleteSelectedProfile()
    {
        if (_busy)
        {
            SetStatus("Bitte warte, bis der laufende Vorgang abgeschlossen ist.");
            return;
        }

        if (_profileList.SelectedItem is not LauncherProfile profile || _state.Profiles.Count <= 1)
        {
            MessageBox.Show(this, "Es muss mindestens ein Profil vorhanden sein.", "Profil kann nicht gelöscht werden");
            return;
        }

        if (MessageBox.Show(
                this,
                $"Profil „{profile.Name}“ aus der Liste entfernen? Der zugehörige Spielordner bleibt erhalten.",
                "Profil löschen",
                MessageBoxButtons.YesNo,
                MessageBoxIcon.Warning) != DialogResult.Yes)
        {
            return;
        }

        string? previousActiveId = _state.ActiveProfileId;
        List<string> previousRecentProfiles = _state.RecentProfileIds.ToList();
        _state.Profiles.Remove(profile);
        _state.RecentProfileIds.RemoveAll(id => id == profile.Id);
        _state.ActiveProfileId = _state.Profiles[0].Id;
        try
        {
            _profileStore.Save(_state);
        }
        catch (Exception exception)
        {
            _state.Profiles.Add(profile);
            _state.RecentProfileIds = previousRecentProfiles;
            _state.ActiveProfileId = previousActiveId;
            ShowError("Profil konnte nicht gelöscht werden", exception);
            return;
        }

        if (_profileIcons.Remove(profile.Id, out var icon)) icon.Dispose();
        _invalidProfileIcons.Remove(profile.Id);
        RefreshProfiles();
        SetStatus($"Profil „{profile.Name}“ entfernt. Dateien bleiben erhalten.");
    }

    private void SelectActiveProfile()
    {
        if (_refreshingProfiles || _profileSelector.SelectedItem is not LauncherProfile profile)
        {
            return;
        }

        SetActiveProfile(profile);
    }

    private void SelectActiveProfileFromList()
    {
        if (_refreshingProfiles || _profileList.SelectedItem is not LauncherProfile profile)
        {
            return;
        }

        SetActiveProfile(profile);
    }

    private void SetActiveProfile(LauncherProfile profile)
    {
        if (_state.ActiveProfileId == profile.Id)
        {
            RefreshProfileDetails();
            return;
        }

        string? previousActiveId = _state.ActiveProfileId;
        _state.ActiveProfileId = profile.Id;
        try
        {
            _profileStore.Save(_state);
        }
        catch (Exception exception)
        {
            _state.ActiveProfileId = previousActiveId;
            ShowError("Aktives Profil konnte nicht gespeichert werden", exception);
            return;
        }

        RefreshProfiles();
        SetStatus($"Aktives Profil: {profile.Name}.");
    }

    private void RecordRecentProfile(string profileId)
    {
        List<string> previous = _state.RecentProfileIds.ToList();
        _state.RecentProfileIds.RemoveAll(id => id == profileId);
        _state.RecentProfileIds.Insert(0, profileId);
        if (_state.RecentProfileIds.Count > 8)
            _state.RecentProfileIds.RemoveRange(8, _state.RecentProfileIds.Count - 8);
        try
        {
            _profileStore.Save(_state);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or
                                           InvalidDataException or System.Text.Json.JsonException)
        {
            _state.RecentProfileIds = previous;
            ShowError("Zuletzt gespielte Profile konnten nicht gespeichert werden", exception);
            return;
        }
        RefreshProfiles();
    }

    private List<LauncherProfile> GetProfilesByRecency()
    {
        var recentOrder = _state.RecentProfileIds
            .Select((id, index) => (id, index))
            .ToDictionary(item => item.id, item => item.index, StringComparer.Ordinal);
        return _state.Profiles
            .Select((profile, index) => (profile, index))
            .OrderBy(item => recentOrder.TryGetValue(item.profile.Id, out int recentIndex)
                ? recentIndex
                : int.MaxValue)
            .ThenBy(item => item.index)
            .Select(item => item.profile)
            .ToList();
    }

    private void RefreshProfiles()
    {
        _refreshingProfiles = true;
        _profileSelector.Items.Clear();
        _profileList.Items.Clear();
        List<LauncherProfile> profiles = GetProfilesByRecency();
        foreach (var profile in profiles)
        {
            LoadProfileIcon(profile);
            _profileSelector.Items.Add(profile);
            _profileList.Items.Add(profile);
        }

        int activeIndex = profiles.FindIndex(profile => profile.Id == _state.ActiveProfileId);
        if (activeIndex >= 0)
        {
            _profileSelector.SelectedIndex = activeIndex;
            _profileList.SelectedIndex = activeIndex;
        }
        _refreshingProfiles = false;

        RefreshProfileDetails();
        RefreshModsList();
        RefreshHomeDashboard();
    }

    private void RefreshProfileDetails()
    {
        var profile = GetActiveProfile();
        if (profile is null)
        {
            _profileName.Text = "Kein Profil ausgewählt";
            _activeProfileDetails.Text = "Erstelle zuerst ein Profil.";
            _modsProfileLabel.Text = "Aktives Profil: –";
            return;
        }

        string loader = profile.Loader.ToString();
        string versionDetails = $"Minecraft {profile.MinecraftVersion}  ·  {loader}  ·  {GetRamLabel(profile.MaximumRamMb)}  ·  {GetPlayTimeLabel(profile.PlayTimeSeconds)}";
        _profileName.Text = profile.Name;
        _activeProfileDetails.Text = versionDetails;
        _modsProfileLabel.Text = $"Aktives Profil: {profile.Name}  ·  {profile.MinecraftVersion}  ·  {loader}";
        _profileList.Invalidate();
    }

    private static string GetRamLabel(int maximumRamMb)
    {
        int ram = maximumRamMb > 0 ? maximumRamMb : 4096;
        return ram % 1024 == 0 ? $"{ram / 1024} GB RAM" : $"{ram / 1024d:0.#} GB RAM";
    }

    private static string GetPlayTimeLabel(long seconds)
    {
        long totalMinutes = Math.Max(0, seconds) / 60;
        long totalHours = totalMinutes / 60;
        return totalHours > 0
            ? $"Spielzeit {totalHours} Std. {totalMinutes % 60:00} Min."
            : $"Spielzeit {totalMinutes} Min.";
    }

    private void RefreshModsList()
    {
        _modsList.Items.Clear();
        var profile = GetActiveProfile();
        if (profile is null)
        {
            UpdateModToggle();
            return;
        }

        try
        {
            string modsDirectory = _profileStore.GetModsDirectory(profile);
            Directory.CreateDirectory(modsDirectory);
            var mods = ModManager.List(profile, modsDirectory);
            foreach (var mod in mods)
            {
                _modsList.Items.Add(mod);
            }
            if (mods.FirstOrDefault(mod => mod.MetadataError is not null) is ModListItem unreadable)
                SetStatus($"Mod konnte nicht geprüft werden: {unreadable.DisplayName}. Bitte im Mods-Ordner prüfen.");
        }
        catch (Exception exception)
        {
            SetStatus("Mods-Ordner konnte nicht gelesen werden.");
            ShowError("Mods konnten nicht geladen werden", exception);
        }
        _modsList.Invalidate();
        UpdateModToggle();
    }

    private void UpdateModToggle()
    {
        var item = _modsList.SelectedItem as ModListItem;
        var profile = GetActiveProfile();
        bool running = profile is not null &&
                       _runningGameProfiles.Values.Contains(profile.Id, StringComparer.Ordinal);
        _toggleModButton.Text = item is null ? "Mod aktivieren / deaktivieren" :
            !item.Enabled ? "Mod aktivieren" :
            item.MetadataError is not null ? "Mod konnte nicht geprüft werden" :
            item.Required ? "Pflicht-Mod · immer aktiv" : "Mod deaktivieren";
        _toggleModButton.Enabled = !_busy && !running && item is not null && (!item.Required || !item.Enabled);
        _checkModUpdatesButton.Enabled = !_busy && !running && profile is not null &&
            profile.Loader != ModLoader.Vanilla && _modsList.Items.Count > 0;
    }

    private async Task ToggleSelectedModAsync()
    {
        if (_busy)
        {
            SetStatus("Bitte warte, bis der laufende Vorgang abgeschlossen ist.");
            return;
        }
        var profile = GetActiveProfile();
        if (profile is null || _modsList.SelectedItem is not ModListItem item)
        {
            SetStatus("Wähle zuerst eine Mod-Datei aus.");
            return;
        }
        if (!EnsureProfileStopped(profile, "eine Mod änderst"))
        {
            return;
        }
        SetBusy(true, $"Sichere Profil „{profile.Name}“ …");
        try
        {
            if (!await CreateRestorePointBeforeChangesAsync(profile)) return;
            string directory = _profileStore.GetModsDirectory(profile);
            ModManager.SetEnabled(profile, directory, item.FileName, !item.Enabled);
            string newName = item.Enabled ? item.FileName + ".disabled" : item.DisplayName;
            RefreshModsList();
            for (int index = 0; index < _modsList.Items.Count; index++)
                if (_modsList.Items[index] is ModListItem mod &&
                    string.Equals(mod.FileName, newName, StringComparison.OrdinalIgnoreCase))
                    _modsList.SelectedIndex = index;
            SetStatus(item.Enabled ? "Mod deaktiviert." : "Mod aktiviert.");
        }
        catch (Exception exception)
        {
            ShowError("Mod konnte nicht geändert werden", exception);
        }
        finally
        {
            if (!IsDisposed && !Disposing) SetBusy(false);
        }
    }

    private async Task ImportModsAsync()
    {
        if (_busy)
        {
            SetStatus("Bitte warte, bis der laufende Vorgang abgeschlossen ist.");
            return;
        }

        var profile = GetActiveProfile();
        if (profile is null)
        {
            SetStatus("Erstelle zuerst ein Profil.");
            return;
        }
        if (!EnsureProfileStopped(profile, "Mods importierst")) return;

        using var dialog = new OpenFileDialog
        {
            Title = "Mod-Dateien auswählen",
            Filter = "Minecraft-Mods (*.jar)|*.jar",
            Multiselect = true
        };
        if (dialog.ShowDialog(this) != DialogResult.OK)
        {
            return;
        }

        SetBusy(true, $"Sichere Profil „{profile.Name}“ …");
        try
        {
            if (!await CreateRestorePointBeforeChangesAsync(profile)) return;
            string modsDirectory = _profileStore.GetModsDirectory(profile);
            Directory.CreateDirectory(modsDirectory);
            var existingMods = ModManager.List(profile, modsDirectory);
            int imported = 0;
            foreach (string sourcePath in dialog.FileNames)
            {
                if (RequiredLauncherMod.AppliesTo(profile) &&
                    string.Equals(Path.GetFileName(sourcePath), RequiredLauncherMod.FileName, StringComparison.OrdinalIgnoreCase))
                {
                    MessageBox.Show(this, "Diese Datei wird vom Launcher verwaltet und kann nicht ersetzt werden.",
                        "Erforderliche Mod", MessageBoxButtons.OK, MessageBoxIcon.Information);
                    continue;
                }

                string destinationPath = Path.Combine(modsDirectory, Path.GetFileName(sourcePath));
                if (existingMods.Any(item => item.Required &&
                        string.Equals(item.DisplayName, Path.GetFileName(sourcePath), StringComparison.OrdinalIgnoreCase)))
                {
                    MessageBox.Show(this, "Eine benötigte Mod kann nicht ersetzt werden.",
                        "Erforderliche Mod", MessageBoxButtons.OK, MessageBoxIcon.Information);
                    continue;
                }
                if (File.Exists(destinationPath + ".disabled"))
                {
                    MessageBox.Show(this, "Diese Mod ist deaktiviert. Aktiviere sie in der Mod-Liste, statt sie erneut zu importieren.",
                        "Mod bereits vorhanden", MessageBoxButtons.OK, MessageBoxIcon.Information);
                    continue;
                }
                if (string.Equals(
                        Path.GetFullPath(sourcePath),
                        Path.GetFullPath(destinationPath),
                        StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                if (File.Exists(destinationPath) &&
                    MessageBox.Show(
                        this,
                        $"{Path.GetFileName(sourcePath)} ist bereits vorhanden. Ersetzen?",
                        "Mod ersetzen",
                        MessageBoxButtons.YesNo,
                        MessageBoxIcon.Question) != DialogResult.Yes)
                {
                    continue;
                }

                File.Copy(sourcePath, destinationPath, true);
                imported++;
            }

            RefreshModsList();
            SetStatus(imported == 0 ? "Keine Mods importiert." : $"{imported} Mod(s) importiert.");
        }
        catch (Exception exception)
        {
            RefreshModsList();
            ShowError("Mod-Dateien konnten nicht importiert werden", exception);
        }
        finally
        {
            if (!IsDisposed && !Disposing) SetBusy(false);
        }
    }

    private async Task RemoveSelectedModAsync()
    {
        if (_busy)
        {
            SetStatus("Bitte warte, bis der laufende Vorgang abgeschlossen ist.");
            return;
        }

        var profile = GetActiveProfile();
        if (profile is null || _modsList.SelectedItem is not ModListItem selected)
        {
            SetStatus("Wähle zuerst eine Mod-Datei aus.");
            return;
        }
        if (!EnsureProfileStopped(profile, "eine Mod entfernst")) return;

        if (selected.Required)
        {
            MessageBox.Show(this, "Diese Mod ist für dieses Profil erforderlich und wird vom Launcher verwaltet.",
                "Erforderliche Mod", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }

        if (MessageBox.Show(
                this,
                $"„{selected.DisplayName}“ aus diesem Profil entfernen?",
                "Mod entfernen",
                MessageBoxButtons.YesNo,
                MessageBoxIcon.Question) != DialogResult.Yes)
        {
            return;
        }

        try
        {
            SetBusy(true, $"Sichere Profil „{profile.Name}“ …");
            if (!await CreateRestorePointBeforeChangesAsync(profile)) return;
            string directory = _profileStore.GetModsDirectory(profile);
            var current = ModManager.List(profile, directory).FirstOrDefault(item =>
                string.Equals(item.FileName, selected.FileName, StringComparison.OrdinalIgnoreCase)) ??
                throw new FileNotFoundException("Die ausgewählte Mod ist nicht mehr vorhanden.");
            if (current.Required)
                throw new InvalidOperationException("Diese Mod wird vom Launcher benötigt und kann nicht entfernt werden.");
            string path = Path.Combine(directory, current.FileName);
            if (File.Exists(path))
            {
                File.Delete(path);
            }

            RefreshModsList();
            SetStatus($"Mod „{selected.DisplayName}“ entfernt.");
        }
        catch (Exception exception)
        {
            ShowError("Mod konnte nicht entfernt werden", exception);
        }
        finally
        {
            if (!IsDisposed && !Disposing) SetBusy(false);
        }
    }

    private async Task<bool> CreateRestorePointBeforeChangesAsync(LauncherProfile profile)
    {
        try
        {
            string? path = await Task.Run(
                () => ProfileBackupStore.CreateRestorePoint(_profileStore, profile), _closing.Token);
            if (path is not null)
                SetStatus($"Sicherungspunkt erstellt: {Path.GetFileName(path)}");
            return true;
        }
        catch (OperationCanceledException) when (_closing.IsCancellationRequested)
        {
            return false;
        }
        catch (Exception exception)
        {
            SetStatus("Sicherungspunkt konnte nicht erstellt werden.");
            ShowError("Sicherungspunkt konnte nicht erstellt werden", exception);
            return false;
        }
    }

    private bool EnsureProfileStopped(LauncherProfile profile, string action)
    {
        if (!_runningGameProfiles.Values.Contains(profile.Id, StringComparer.Ordinal)) return true;
        MessageBox.Show(this, $"Schließe Minecraft für dieses Profil, bevor du {action}.",
            "Profil läuft", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        return false;
    }

    private void OpenModsFolder()
    {
        var profile = GetActiveProfile();
        if (profile is null)
        {
            SetStatus("Erstelle zuerst ein Profil.");
            return;
        }

        try
        {
            string directory = _profileStore.GetModsDirectory(profile);
            Directory.CreateDirectory(directory);
            Process.Start(new ProcessStartInfo { FileName = directory, UseShellExecute = true });
        }
        catch (Exception exception)
        {
            ShowError("Mods-Ordner konnte nicht geöffnet werden", exception);
        }
    }

    private string GetPacksDirectory(LauncherProfile profile, ModrinthProjectType type) =>
        Path.Combine(_profileStore.GetProfileDirectory(profile), type switch
        {
            ModrinthProjectType.ResourcePack => "resourcepacks",
            ModrinthProjectType.Shader => "shaderpacks",
            _ => throw new ArgumentOutOfRangeException(nameof(type))
        });

    private void OpenPacksFolder(ModrinthProjectType type)
    {
        var profile = GetActiveProfile();
        if (profile is null)
        {
            SetStatus("Erstelle zuerst ein Profil.");
            return;
        }

        try
        {
            string directory = GetPacksDirectory(profile, type);
            Directory.CreateDirectory(directory);
            Process.Start(new ProcessStartInfo { FileName = directory, UseShellExecute = true });
        }
        catch (Exception exception)
        {
            ShowError("Pack-Ordner konnte nicht geöffnet werden", exception);
        }
    }

    private void OpenServerPacksFolder()
    {
        var profile = GetActiveProfile();
        if (profile is null)
        {
            SetStatus("Erstelle zuerst ein Profil.");
            return;
        }

        try
        {
            string root = _profileStore.GetProfileDirectory(profile);
            // Ältere Versionen: server-resource-packs, neuere: downloads
            string directory = new[] { "downloads", "server-resource-packs" }
                .Select(name => Path.Combine(root, name))
                .FirstOrDefault(Directory.Exists) ?? root;
            Process.Start(new ProcessStartInfo { FileName = directory, UseShellExecute = true });
            SetStatus("Server-Packs sind Dateien ohne Endung. Kopiere sie in 'resourcepacks' und benenne sie in .zip um.");
        }
        catch (Exception exception)
        {
            ShowError("Server-Pack-Ordner konnte nicht geöffnet werden", exception);
        }
    }

    private async Task SearchAndInstallPackAsync(ModrinthProjectType type)
    {
        if (_busy) return;
        var profile = GetActiveProfile();
        if (profile is null)
        {
            SetStatus("Erstelle zuerst ein Profil.");
            return;
        }
        if (!EnsureProfileStopped(profile, "ein Pack installierst")) return;

        using var dialog = new ModrinthSearchDialog(profile, type);
        if (dialog.ShowDialog(this) != DialogResult.OK || dialog.SelectedMod is not ModrinthSearchResult selected)
            return;

        SetBusy(true, $"Prüfe {selected.Title} für {profile.Name} …");
        try
        {
            var client = new ModrinthClient();
            var pack = await client.ResolvePackAsync(selected.ProjectId, profile.MinecraftVersion, type, _closing.Token);
            string directory = GetPacksDirectory(profile, type);
            string destination = Path.Combine(directory, pack.FileName);
            if (File.Exists(destination))
            {
                await using var file = File.OpenRead(destination);
                string hash = Convert.ToHexString(await SHA512.HashDataAsync(file, _closing.Token));
                if (!string.Equals(hash, pack.Sha512, StringComparison.OrdinalIgnoreCase))
                    throw new IOException($"„{pack.FileName}“ ist bereits mit anderem Inhalt vorhanden und wird nicht überschrieben.");
                SetStatus("Dieses Pack ist bereits installiert.");
                MessageBox.Show(this, "Dieses Pack ist bereits im Profil vorhanden.",
                    "Bereits installiert", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            string requirements = type == ModrinthProjectType.Shader
                ? "\n\nShader benötigen eine passende Shader-Mod wie Iris oder OptiFine. " +
                  "Diese wird nicht automatisch installiert; die Kompatibilität wird nicht überprüft."
                : "";
            if (pack.RequiredDependencies.Count > 0)
                requirements += $"\n\nModrinth nennt {pack.RequiredDependencies.Count} erforderliche Abhängigkeit(en). " +
                                "Diese werden nicht automatisch installiert. Bitte prüfe die Projektseite.";
            string message = $"„{selected.Title}“ ({pack.VersionNumber}) für „{profile.Name}“ installieren?\n\n" +
                             $"Datei: {pack.FileName}\nMinecraft: {profile.MinecraftVersion}" + requirements +
                             "\n\nDas Pack muss im Spiel aktiviert werden. Andere Versionen oder Konflikte werden nicht erkannt.";
            if (MessageBox.Show(this, message, "Pack installieren", MessageBoxButtons.YesNo,
                    MessageBoxIcon.Question) != DialogResult.Yes)
            {
                SetStatus("Installation abgebrochen.");
                return;
            }

            if (!await CreateRestorePointBeforeChangesAsync(profile)) return;
            SetStatus($"Lade {selected.Title} herunter …");
            await client.InstallArchiveAsync(directory, pack, _closing.Token, new Progress<string>(SetStatus));
            SetStatus($"Pack für {profile.Name} installiert.");
        }
        catch (OperationCanceledException) when (_closing.IsCancellationRequested)
        {
        }
        catch (Exception exception)
        {
            SetStatus("Pack konnte nicht installiert werden.");
            ShowError("Modrinth-Installation fehlgeschlagen", exception);
        }
        finally
        {
            if (!IsDisposed) SetBusy(false);
        }
    }

    private async Task SearchAndInstallModAsync()
    {
        if (_busy)
        {
            return;
        }

        var profile = GetActiveProfile();
        if (profile is null || profile.Loader == ModLoader.Vanilla)
        {
            MessageBox.Show(this, "Für Modrinth-Mods benötigst du ein aktives Fabric-, Forge- oder NeoForge-Profil.",
                "Mod-Loader erforderlich", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }
        if (!EnsureProfileStopped(profile, "Mods installierst")) return;

        using var dialog = new ModrinthSearchDialog(profile);
        if (dialog.ShowDialog(this) != DialogResult.OK || dialog.SelectedMod is not ModrinthSearchResult selected)
        {
            return;
        }

        SetBusy(true, $"Prüfe {selected.Title} für {profile.Name} …");
        try
        {
            var client = new ModrinthClient();
            var plan = await client.ResolveModAsync(
                selected.ProjectId, profile.MinecraftVersion, profile.Loader, new Progress<string>(SetStatus));
            string modsDirectory = _profileStore.GetModsDirectory(profile);
            var toInstall = new List<ResolvedModrinthMod>();
            foreach (var mod in plan)
            {
                if (RequiredLauncherMod.AppliesTo(profile) &&
                    string.Equals(mod.FileName, RequiredLauncherMod.FileName, StringComparison.OrdinalIgnoreCase))
                {
                    throw new InvalidDataException("Die vom Launcher verwaltete Pflicht-Mod darf nicht ersetzt werden.");
                }

                string path = Path.Combine(modsDirectory, mod.FileName);
                if (File.Exists(path + ".disabled"))
                    throw new IOException($"„{mod.FileName}“ ist deaktiviert. Aktiviere die Mod in der Liste, statt sie erneut zu installieren.");
                if (File.Exists(path))
                {
                    await using var file = File.OpenRead(path);
                    string actualHash = Convert.ToHexString(await SHA512.HashDataAsync(file));
                    if (!string.Equals(actualHash, mod.Sha512, StringComparison.OrdinalIgnoreCase))
                    {
                        throw new IOException($"„{mod.FileName}“ ist bereits mit anderem Inhalt vorhanden. " +
                                              "Die Datei wird nicht überschrieben; prüfe sie im Mods-Ordner.");
                    }
                }
                else
                {
                    toInstall.Add(mod);
                }
            }

            if (toInstall.Count == 0)
            {
                SetStatus("Die Mod und ihre benötigten Dateien sind bereits vorhanden.");
                MessageBox.Show(this, "Die ausgewählte Mod und ihre benötigten Dateien sind bereits vorhanden.",
                    "Bereits installiert", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            string modList = string.Join(Environment.NewLine,
                toInstall.Select(mod => $"• {mod.DisplayName} ({mod.VersionNumber})"));
            string message = $"Für Profil „{profile.Name}“ ({profile.MinecraftVersion}, {profile.Loader}) " +
                             $"werden folgende Dateien installiert:{Environment.NewLine}{Environment.NewLine}{modList}" +
                             $"{Environment.NewLine}{Environment.NewLine}Bereits vorhandene Dateien mit identischer " +
                             "Prüfsumme bleiben erhalten. Andere installierte Versionen oder Mod-Konflikte können " +
                             "nicht vollständig erkannt werden. Bitte prüfe deine bestehenden Mods.";
            if (MessageBox.Show(this, message, "Mod und Abhängigkeiten installieren",
                    MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes)
            {
                SetStatus("Mod-Installation abgebrochen.");
                return;
            }

            if (!await CreateRestorePointBeforeChangesAsync(profile)) return;
            await client.InstallPackAsync(modsDirectory, toInstall, new Progress<string>(SetStatus), replaceExisting: false);
            RefreshModsList();
            SetStatus($"Mod für {profile.Name} installiert.");
        }
        catch (Exception exception)
        {
            SetStatus("Mod konnte nicht installiert werden.");
            ShowError("Modrinth-Installation fehlgeschlagen", exception);
        }
        finally
        {
            SetBusy(false);
        }
    }

    private async Task CheckInstalledModUpdatesAsync()
    {
        if (_busy)
        {
            SetStatus("Bitte warte, bis der laufende Vorgang abgeschlossen ist.");
            return;
        }

        var profile = GetActiveProfile();
        if (profile is null || profile.Loader == ModLoader.Vanilla)
        {
            SetStatus("Wähle ein Fabric-, Forge- oder NeoForge-Profil aus.");
            return;
        }
        if (!EnsureProfileStopped(profile, "Mods prüfst")) return;

        List<ModListItem> mods;
        try
        {
            mods = ModManager.List(profile, _profileStore.GetModsDirectory(profile)).ToList();
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or InvalidDataException)
        {
            ShowError("Mods konnten nicht geprüft werden", exception);
            return;
        }

        if (mods.Count == 0)
        {
            MessageBox.Show(this, "Im aktiven Profil sind keine Mods installiert.",
                "Mod-Updates", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }

        if (MessageBox.Show(this,
                "Für die Prüfung werden die SHA-512-Prüfsummen deiner Mod-Dateien an Modrinth gesendet, " +
                "um veröffentlichte Versionen und Kompatibilität nachzuschlagen. Die Dateien selbst und " +
                "Kontodaten werden nicht übertragen. Fortfahren?",
                "Modrinth-Prüfung bestätigen",
                MessageBoxButtons.YesNo,
                MessageBoxIcon.Question) != DialogResult.Yes)
        {
            SetStatus("Modprüfung abgebrochen.");
            return;
        }

        SetBusy(true, $"Prüfe {mods.Count} Mod-Dateien auf Modrinth …");
        var checks = new List<(ModListItem Item, ModrinthUpdateCheck? Result, string? Error)>();
        try
        {
            var client = new ModrinthClient();
            string directory = _profileStore.GetModsDirectory(profile);
            for (int index = 0; index < mods.Count; index++)
            {
                ModListItem item = mods[index];
                SetStatus($"Prüfe Mod {index + 1}/{mods.Count}: {item.DisplayName} …");
                try
                {
                    var result = await client.CheckInstalledModAsync(
                        Path.Combine(directory, item.FileName),
                        profile.MinecraftVersion,
                        profile.Loader,
                        _closing.Token);
                    checks.Add((item, result, null));
                }
                catch (OperationCanceledException) when (_closing.IsCancellationRequested)
                {
                    return;
                }
                catch (Exception exception) when (exception is HttpRequestException or IOException or
                                                   UnauthorizedAccessException or InvalidDataException or
                                                   System.Text.Json.JsonException or TaskCanceledException)
                {
                    Trace.TraceWarning("Modrinth-Prüfung für {0} fehlgeschlagen: {1}",
                        item.DisplayName, exception.Message);
                    checks.Add((item, null, "Prüfung fehlgeschlagen"));
                }
            }

            int updates = checks.Count(check => check.Result?.UpdateAvailable == true);
            int incompatible = checks.Count(check =>
                check.Result is { IsModrinth: true, CurrentCompatible: false });
            int unrecognized = checks.Count(check => check.Result is { IsModrinth: false });
            int failed = checks.Count(check => check.Error is not null);
            int noStableRelease = checks.Count(check =>
                check.Result is { IsModrinth: true, LatestCompatibleVersion: null });
            int upToDate = checks.Count(check =>
                check.Result is
                {
                    IsModrinth: true,
                    CurrentCompatible: true,
                    LatestCompatibleVersion: not null,
                    UpdateAvailable: false
                });
            var details = checks
                .Where(check => check.Error is not null || check.Result is { IsModrinth: false } ||
                                check.Result is { IsModrinth: true } result &&
                                (!result.CurrentCompatible || result.UpdateAvailable ||
                                 result.LatestCompatibleVersion is null))
                .Take(12)
                .Select(check =>
                {
                    string status;
                    if (check.Error is not null)
                        status = check.Error;
                    else if (check.Result is { IsModrinth: false })
                        status = "nicht auf Modrinth erkannt";
                    else if (check.Result is { IsModrinth: true } result && !result.CurrentCompatible)
                        status = result.LatestCompatibleVersion is null
                            ? $"INKOMPATIBEL ({result.CurrentVersion})"
                            : $"INKOMPATIBEL ({result.CurrentVersion}); kompatible Version: {result.LatestCompatibleVersion}";
                    else if (check.Result is { UpdateAvailable: true } update)
                        status = $"Update: {update.CurrentVersion} → {update.LatestCompatibleVersion}";
                    else if (check.Result is { IsModrinth: true, LatestCompatibleVersion: null } noStableRelease)
                        status = $"kompatibel ({noStableRelease.CurrentVersion}), kein stabiler Vergleich";
                    else
                        status = $"aktuell ({check.Result?.CurrentVersion})";
                    return $"• {check.Item.DisplayName}: {status}";
                })
                .ToArray();

            string summary = $"Geprüft: {checks.Count} · aktuell: {upToDate} · Updates: {updates} · " +
                             $"inkompatibel: {incompatible} · kein stabiler Release: {noStableRelease} · " +
                             $"nicht auf Modrinth: {unrecognized} · Fehler: {failed}";
            string report = details.Length == 0
                ? "Keine bekannten Inkompatibilitäten oder Modrinth-Updates gefunden."
                : string.Join(Environment.NewLine, details);
            int remaining = checks.Count(check => check.Error is not null ||
                check.Result is { IsModrinth: false } ||
                check.Result is { IsModrinth: true } result &&
                (!result.CurrentCompatible || result.UpdateAvailable ||
                 result.LatestCompatibleVersion is null)) - details.Length;
            if (remaining > 0) report += $"{Environment.NewLine}… und {remaining} weitere Einträge.";
            report += $"{Environment.NewLine}{Environment.NewLine}" +
                      "Nur auf Modrinth erkannte Mods können anhand der veröffentlichten Minecraft- und Loader-Versionen geprüft werden. " +
                      "Abhängigkeiten und Konflikte zwischen Mods werden nicht bewertet.";

            SetStatus($"Modprüfung abgeschlossen. Updates: {updates}, inkompatibel: {incompatible}.");
            MessageBox.Show(this, $"{summary}{Environment.NewLine}{Environment.NewLine}{report}",
                "Mod-Updates & Kompatibilität", MessageBoxButtons.OK,
                incompatible > 0 || noStableRelease > 0 || failed > 0
                    ? MessageBoxIcon.Warning
                    : MessageBoxIcon.Information);
        }
        finally
        {
            if (!IsDisposed && !Disposing) SetBusy(false);
        }
    }

    private async Task InstallPerformancePackAsync()
    {
        if (_busy)
        {
            return;
        }

        var profile = GetActiveProfile();
        if (profile is null)
        {
            SetStatus("Erstelle zuerst ein Modded-Profil.");
            return;
        }
        if (!EnsureProfileStopped(profile, "Performance-Mods installierst")) return;

        if (profile.Loader == ModLoader.Vanilla)
        {
            MessageBox.Show(
                this,
                "Das Performance-Preset benötigt ein Fabric-, Forge- oder NeoForge-Profil. Erstelle zuerst ein Profil mit Mod-Loader.",
                "Mod-Loader erforderlich",
                MessageBoxButtons.OK,
                MessageBoxIcon.Information);
            return;
        }

        SetBusy(true, $"Suche passende Performance-Mods für {profile.MinecraftVersion} …");
        try
        {
            var client = new ModrinthClient();
            var plan = await client.ResolvePerformancePackAsync(
                profile.MinecraftVersion,
                profile.Loader,
                new Progress<string>(SetStatus));
            string modsDirectory = _profileStore.GetModsDirectory(profile);
            var existingMods = ModManager.List(profile, modsDirectory);
            var installPlan = new List<ResolvedModrinthMod>();
            foreach (var mod in plan)
            {
                string path = Path.Combine(modsDirectory, mod.FileName);
                if (File.Exists(path + ".disabled"))
                    throw new IOException($"„{mod.FileName}“ ist deaktiviert. Aktiviere die Mod in der Liste, statt sie erneut zu installieren.");
                var existing = existingMods.FirstOrDefault(item =>
                    string.Equals(item.FileName, mod.FileName, StringComparison.OrdinalIgnoreCase));
                if (existing is { Required: true })
                {
                    await using var file = File.OpenRead(path);
                    string hash = Convert.ToHexString(await SHA512.HashDataAsync(file));
                    if (!string.Equals(hash, mod.Sha512, StringComparison.OrdinalIgnoreCase))
                        throw new IOException($"Die benötigte Mod „{mod.FileName}“ darf nicht ersetzt werden.");
                    continue;
                }
                installPlan.Add(mod);
            }
            if (installPlan.Count == 0)
            {
                SetStatus("Das Performance-Preset ist bereits vorhanden.");
                return;
            }
            string[] replacingFiles = installPlan
                .Select(mod => mod.FileName)
                .Where(fileName => File.Exists(Path.Combine(modsDirectory, fileName)))
                .ToArray();

            string modList = string.Join(
                Environment.NewLine,
                plan.Select(mod => $"• {mod.DisplayName} ({mod.VersionNumber})"));
            string replacementNotice = replacingFiles.Length == 0
                ? ""
                : $"{Environment.NewLine}{Environment.NewLine}Vorhandene Dateien werden ersetzt:{Environment.NewLine}" +
                  string.Join(Environment.NewLine, replacingFiles);

            if (MessageBox.Show(
                    this,
                    $"Folgende kompatible Mods werden aus Modrinth installiert:{Environment.NewLine}{Environment.NewLine}{modList}{replacementNotice}",
                    "Performance-Preset installieren",
                    MessageBoxButtons.YesNo,
                    MessageBoxIcon.Question) != DialogResult.Yes)
            {
                SetStatus("Installation des Performance-Presets abgebrochen.");
                return;
            }

            if (!await CreateRestorePointBeforeChangesAsync(profile)) return;
            await client.InstallPackAsync(modsDirectory, installPlan, new Progress<string>(SetStatus));
            RefreshModsList();
            SetStatus($"Performance-Preset für {profile.Name} installiert.");
        }
        catch (Exception exception)
        {
            SetStatus("Performance-Preset konnte nicht installiert werden.");
            ShowError("Modrinth-Preset fehlgeschlagen", exception);
        }
        finally
        {
            SetBusy(false);
        }
    }

    private void SelectSkin()
    {
        using var dialog = new OpenFileDialog
        {
            Title = "Minecraft-Skin auswählen",
            Filter = "PNG-Bild (*.png)|*.png",
            Multiselect = false
        };
        if (dialog.ShowDialog(this) != DialogResult.OK)
        {
            return;
        }

        try
        {
            ApplySkin(dialog.FileName, Path.GetFileNameWithoutExtension(dialog.FileName));
            _refreshingSkinLibrary = true;
            _savedSkinsSelector.SelectedIndex = -1;
            _refreshingSkinLibrary = false;
            SetStatus("Skin ist bereit zum Hochladen.");
        }
        catch (Exception exception)
        {
            ShowError("Skin-Datei ist ungültig", exception);
        }
    }

    private void ApplySkin(string path, string name)
    {
        SkinUploader.ValidateSkinFile(path);
        using var image = Image.FromFile(path);
        _skinPreview.SetSkin(image);
        _playSkinPreview.SetSkin(image);
        _selectedSkinPath = path;
        _selectedSkinName = name;
        _skinFileLabel.Text = name;
    }

    private void RefreshSkinLibrary(SavedSkin? selected = null, bool selectFirst = false, bool applySelection = true)
    {
        var saved = _skinLibrary.Load();
        _refreshingSkinLibrary = true;
        try
        {
            _savedSkinsSelector.Items.Clear();
            foreach (var skin in saved)
            {
                _savedSkinsSelector.Items.Add(skin);
            }
            int index = selected is null ? -1 : saved.ToList().FindIndex(skin => skin.Id == selected.Id);
            if (index < 0 && selectFirst && saved.Count > 0)
            {
                index = 0;
            }
            _savedSkinsSelector.SelectedIndex = index;
        }
        finally
        {
            _refreshingSkinLibrary = false;
        }

        if (applySelection && _savedSkinsSelector.SelectedItem is SavedSkin)
        {
            SelectSavedSkin();
        }
    }

    private void SelectSavedSkin()
    {
        if (_refreshingSkinLibrary || _savedSkinsSelector.SelectedItem is not SavedSkin skin)
        {
            return;
        }

        try
        {
            ApplySkin(_skinLibrary.GetPath(skin), skin.Name);
            _skinModelSelector.SelectedIndex = skin.Model == SkinModel.Slim ? 1 : 0;
            SetStatus($"Skin „{skin.Name}“ ausgewählt. Zum Wechseln „Skin verwenden“ drücken.");
        }
        catch (Exception exception)
        {
            _refreshingSkinLibrary = true;
            _savedSkinsSelector.SelectedIndex = -1;
            _refreshingSkinLibrary = false;
            ShowError("Gespeicherter Skin konnte nicht geladen werden", exception);
        }
    }

    private async Task UploadSkinAsync()
    {
        if (_busy)
        {
            return;
        }

        if (string.IsNullOrWhiteSpace(_selectedSkinPath))
        {
            SetStatus("Wähle zuerst eine Skin-PNG aus.");
            return;
        }

        string selectedPath = _selectedSkinPath;
        string selectedName = _selectedSkinName ?? Path.GetFileNameWithoutExtension(selectedPath);
        SkinModel model = _skinModelSelector.SelectedIndex == 1 ? SkinModel.Slim : SkinModel.Classic;

        if (_session is null)
        {
            await AuthenticateAsync();
            if (_session is null)
            {
                return;
            }
        }

        if (MessageBox.Show(
                this,
                $"Skin „{selectedName}“ ({(model == SkinModel.Slim ? "Alex" : "Steve")}) als aktiven Skin deines angemeldeten Minecraft-Kontos verwenden?",
                "Skin auf Konto hochladen",
                MessageBoxButtons.YesNo,
                MessageBoxIcon.Warning) != DialogResult.Yes)
        {
            return;
        }

        SetBusy(true, "Skin wird an Minecraft hochgeladen …");
        string? temporaryPath = null;
        bool temporaryCreated = false;
        try
        {
            string? accessToken = _session.AccessToken;
            if (string.IsNullOrWhiteSpace(accessToken))
            {
                throw new InvalidOperationException("Die Microsoft-Anmeldung ist abgelaufen. Bitte melde dich erneut an.");
            }

            temporaryPath = Path.Combine(Path.GetTempPath(), $"ZERO CLIENT-skin-{Guid.NewGuid():N}.png");
            using (var source = File.OpenRead(selectedPath))
            using (var destination = new FileStream(temporaryPath, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                temporaryCreated = true;
                await source.CopyToAsync(destination);
            }
            await SkinUploader.UploadAsync(accessToken, temporaryPath, model == SkinModel.Slim ? "slim" : "classic");
            UpdateAccountDisplay(_session);
            SavedSkin saved;
            try
            {
                saved = _skinLibrary.Save(temporaryPath, selectedName, model);
            }
            catch (Exception exception)
            {
                SetStatus("Skin hochgeladen, aber nicht lokal gespeichert.");
                ShowError("Skin hochgeladen – lokale Speicherung fehlgeschlagen", exception);
                return;
            }

            bool selectionUnchanged = string.Equals(_selectedSkinPath, selectedPath, StringComparison.OrdinalIgnoreCase) &&
                (_skinModelSelector.SelectedIndex == 1) == (model == SkinModel.Slim);
            try
            {
                var selection = selectionUnchanged ? saved : _savedSkinsSelector.SelectedItem as SavedSkin;
                RefreshSkinLibrary(selection, applySelection: selectionUnchanged);
            }
            catch (Exception exception)
            {
                SetStatus("Skin hochgeladen und gespeichert; die Sammlung konnte nicht aktualisiert werden.");
                ShowError("Skin-Sammlung konnte nicht aktualisiert werden", exception);
                return;
            }

            SetStatus("Skin wurde hochgeladen und lokal gespeichert.");
            MessageBox.Show(this, "Der Skin wurde deinem Minecraft-Konto zugewiesen und lokal gespeichert.", "Upload abgeschlossen");
        }
        catch (Exception exception)
        {
            SetStatus("Skin-Upload fehlgeschlagen.");
            ShowError("Skin konnte nicht hochgeladen werden", exception);
        }
        finally
        {
            if (temporaryCreated && temporaryPath is not null)
            {
                try
                {
                    File.Delete(temporaryPath);
                }
                catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
                {
                    ShowError("Temporäre Skin-Datei konnte nicht entfernt werden", exception);
                }
            }
            SetBusy(false);
        }
    }

    private void NavigateTo(string pageName)
    {
        if (!_pages.TryGetValue(pageName, out var selectedPage))
        {
            return;
        }

        foreach (var page in _pages.Values)
        {
            page.Visible = false;
        }

        _activePageName = pageName;
        selectedPage.Visible = true;
        selectedPage.BringToFront();
        AnimatePageIn(selectedPage);
        if (pageName == "home")
        {
            RefreshHomeDashboard();
        }
        foreach (var button in _navigationButtons)
        {
            bool selected = string.Equals(button.Tag as string, pageName, StringComparison.Ordinal);
            button.BackColor = selected ? AccentSoftColor : SidebarColor;
            button.ForeColor = selected ? Color.White : MutedColor;
        }
    }

    private void AnimatePageIn(Panel page)
    {
        _pageTimer.Stop();
        _transitionPage = page;
        _pageClock.Restart();
        page.SuspendLayout();
        page.Padding = new Padding(22);
        page.ResumeLayout();
        _pageTimer.Tick -= AnimatePageTick;
        _pageTimer.Tick += AnimatePageTick;
        _pageTimer.Start();
    }

    private void AnimatePageTick(object? sender, EventArgs e)
    {
        if (_transitionPage is null) return;
        double progress = Math.Min(1, _pageClock.Elapsed.TotalMilliseconds / 220);
        double eased = 1 - Math.Pow(1 - progress, 3);
        int padding = (int)Math.Round(22 - 8 * eased);
        _transitionPage.SuspendLayout();
        _transitionPage.Padding = new Padding(padding);
        _transitionPage.ResumeLayout();
        if (progress >= 1)
        {
            _pageTimer.Stop();
            _pageClock.Reset();
            _transitionPage.Padding = new Padding(14);
            _transitionPage = null;
        }
    }

    private static void AddPageHeading(Control page, string title, string subtitle)
    {
        var heading = new Panel
        {
            Dock = DockStyle.Top,
            Height = 90,
            Padding = new Padding(8, 1, 8, 0),
            BackColor = CanvasColor
        };
        heading.Controls.Add(new Label
        {
            Text = title,
            ForeColor = Color.White,
            Font = new Font("Segoe UI Semibold", 22, FontStyle.Bold),
            Location = new Point(0, 0),
            AutoSize = true
        });
        heading.Controls.Add(new Label
        {
            Text = subtitle,
            ForeColor = MutedColor,
            Font = new Font("Segoe UI", 9),
            Location = new Point(2, 42),
            AutoSize = true
        });
        page.Controls.Add(heading);
    }

    private static TableLayoutPanel CreatePageColumns(Control page, float leftColumnPercent)
    {
        var columns = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            Padding = new Padding(8, 8, 8, 12),
            BackColor = CanvasColor,
            ColumnCount = 2,
            RowCount = 1
        };
        columns.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, leftColumnPercent));
        columns.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100 - leftColumnPercent));
        columns.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        page.Controls.Add(columns);
        columns.BringToFront();
        return columns;
    }

    private static CardPanel CreateCard(int height) => new()
    {
        Height = height,
        Width = 810,
        Margin = new Padding(0, 0, 0, 14),
        BackColor = CardColor,
        Padding = new Padding(0)
    };

    private static Label CardCaption(string text, int x, int y) => new()
    {
        Text = text,
        ForeColor = MutedColor,
        Font = new Font("Segoe UI", 8, FontStyle.Bold),
        Location = new Point(x, y),
        AutoSize = true
    };

    private static void StyleButton(Button button, bool isPrimary)
    {
        button.FlatStyle = FlatStyle.Flat;
        button.FlatAppearance.BorderSize = isPrimary ? 0 : 1;
        button.FlatAppearance.BorderColor = BorderColor;
        button.FlatAppearance.MouseOverBackColor = isPrimary
            ? BlueAccentColor
            : SecondaryColor;
        button.FlatAppearance.MouseDownBackColor = isPrimary
            ? ControlPaint.Dark(AccentColor, 0.18f)
            : BorderColor;
        button.BackColor = isPrimary ? AccentColor : SecondaryColor;
        button.ForeColor = Color.White;
        button.Font = new Font("Segoe UI Semibold", 9, FontStyle.Bold);
        button.Cursor = Cursors.Hand;
    }

    private static void StyleActionButton(Button button, bool isPrimary)
    {
        Color normal = isPrimary ? AccentColor : SecondaryColor;
        Color hover = isPrimary ? BlueAccentColor : BorderColor;
        button.FlatStyle = FlatStyle.Flat;
        button.FlatAppearance.BorderSize = 0;
        button.FlatAppearance.MouseOverBackColor = hover;
        button.BackColor = normal;
        button.ForeColor = Color.White;
        button.Font = new Font("Segoe UI Semibold", 9, FontStyle.Bold);
        button.Cursor = Cursors.Hand;
        button.MouseEnter += (_, _) => button.BackColor = hover;
        button.MouseLeave += (_, _) => button.BackColor = normal;
    }

    private void DrawSelectedProfile(object? sender, DrawItemEventArgs e)
    {
        bool selected = (e.State & DrawItemState.Selected) != 0 && _profileSelector.DroppedDown;
        using var background = new SolidBrush(selected ? AccentSoftColor : _profileSelector.BackColor);
        e.Graphics.FillRectangle(background, e.Bounds);
        if (e.Index >= 0 && e.Index < _profileSelector.Items.Count)
        {
            var bounds = new Rectangle(e.Bounds.Left + 8, e.Bounds.Top, Math.Max(0, e.Bounds.Width - 12), e.Bounds.Height);
            TextRenderer.DrawText(e.Graphics, _profileSelector.GetItemText(_profileSelector.Items[e.Index]), _profileSelector.Font,
                bounds, _profileSelector.ForeColor, TextFormatFlags.Left | TextFormatFlags.VerticalCenter |
                TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
        }
        e.DrawFocusRectangle();
    }

    private void DrawProfileItem(object? sender, DrawItemEventArgs e)
    {
        e.DrawBackground();
        if (e.Index < 0 || e.Index >= _profileList.Items.Count)
        {
            return;
        }

        var profile = (LauncherProfile)_profileList.Items[e.Index]!;
        bool selected = (e.State & DrawItemState.Selected) != 0;
        using var brush = new SolidBrush(selected ? AccentSoftColor : SecondaryColor);
        using var titleFont = new Font("Segoe UI Semibold", 10, FontStyle.Bold);
        e.Graphics.FillRectangle(brush, e.Bounds);
        int textLeft = e.Bounds.Left + 14;
        if (_profileIcons.TryGetValue(profile.Id, out var icon))
        {
            e.Graphics.DrawImage(icon, new Rectangle(e.Bounds.Left + 8, e.Bounds.Top + 8, 42, 42));
            textLeft = e.Bounds.Left + 60;
        }
        TextRenderer.DrawText(
            e.Graphics,
            profile.Name,
            titleFont,
            new Rectangle(textLeft, e.Bounds.Top + 8, Math.Max(0, e.Bounds.Right - textLeft - 8), 20),
            Color.White, TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
        TextRenderer.DrawText(
            e.Graphics,
            $"{profile.MinecraftVersion}  ·  {profile.Loader}  ·  {GetPlayTimeLabel(profile.PlayTimeSeconds)}",
            Font,
            new Rectangle(textLeft, e.Bounds.Top + 31, Math.Max(0, e.Bounds.Right - textLeft - 8), 20),
            MutedColor, TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
        e.DrawFocusRectangle();
    }

    private void DrawModItem(object? sender, DrawItemEventArgs e)
    {
        e.DrawBackground();
        if (e.Index < 0 || e.Index >= _modsList.Items.Count)
        {
            return;
        }

        bool selected = (e.State & DrawItemState.Selected) != 0;
        e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
        var cardBounds = new Rectangle(e.Bounds.Left + 4, e.Bounds.Top + 5,
            e.Bounds.Width - 8, e.Bounds.Height - 10);
        using var path = CardPanel.CreateRoundedPath(cardBounds, 14);
        using var cardBrush = new LinearGradientBrush(
            cardBounds,
            selected ? AccentSoftColor : CardColor,
            selected ? SecondaryColor : SidebarColor,
            28f);
        e.Graphics.FillPath(cardBrush, path);
        using var border = new Pen(selected ? AccentColor : BorderColor, 1);
        e.Graphics.DrawPath(border, path);
        if (_modsList.Items[e.Index] is not ModListItem item) return;

        var preview = new Rectangle(cardBounds.Left + 14, cardBounds.Top + 13, 64, 64);
        using var previewPath = CardPanel.CreateRoundedPath(preview, 10);
        using var previewBrush = new LinearGradientBrush(
            preview, AccentColor, SecondaryColor, 35f);
        e.Graphics.FillPath(previewBrush, previewPath);
        using var previewBorder = new Pen(BlueAccentColor, 1);
        e.Graphics.DrawPath(previewBorder, previewPath);
        using var cube = new SolidBrush(Color.FromArgb(220, 245, 255));
        e.Graphics.FillPolygon(cube,
        [
            new Point(preview.Left + 21, preview.Top + 20),
            new Point(preview.Left + 43, preview.Top + 20),
            new Point(preview.Left + 50, preview.Top + 31),
            new Point(preview.Left + 28, preview.Top + 31)
        ]);
        e.Graphics.FillPolygon(cube,
        [
            new Point(preview.Left + 28, preview.Top + 31),
            new Point(preview.Left + 50, preview.Top + 31),
            new Point(preview.Left + 44, preview.Top + 47),
            new Point(preview.Left + 21, preview.Top + 47)
        ]);

        using var categoryFont = new Font("Segoe UI", 7, FontStyle.Bold);
        using var titleFont = new Font("Segoe UI Semibold", 11, FontStyle.Bold);
        using var descriptionFont = new Font("Segoe UI", 8);
        string state = item.MetadataError is not null ? "FEHLER" :
            item.Required ? (item.Enabled ? "PFLICHT" : "PFLICHT · AUS") :
            item.Enabled ? "AKTIV" : "AUS";
        TextRenderer.DrawText(e.Graphics, "LOKALE MOD", categoryFont,
            new Rectangle(preview.Right + 16, cardBounds.Top + 10, 150, 18),
            BlueAccentColor,
            TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine);
        TextRenderer.DrawText(e.Graphics, item.DisplayName, titleFont,
            new Rectangle(preview.Right + 16, cardBounds.Top + 29,
                Math.Max(0, cardBounds.Width - preview.Width - 48), 24),
            item.Enabled ? Color.White : MutedColor,
            TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis |
            TextFormatFlags.SingleLine);
        TextRenderer.DrawText(e.Graphics,
            item.MetadataError ?? "Minecraft-Mod für das aktive Profil",
            descriptionFont,
            new Rectangle(preview.Right + 16, cardBounds.Top + 55,
                Math.Max(0, cardBounds.Width - preview.Width - 48), 18),
            MutedColor,
            TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis |
            TextFormatFlags.SingleLine);
        TextRenderer.DrawText(e.Graphics, state, categoryFont,
            new Rectangle(cardBounds.Right - 98, cardBounds.Top + 14, 82, 20),
            item.Enabled ? AccentColor : MutedColor,
            TextFormatFlags.VerticalCenter | TextFormatFlags.HorizontalCenter |
            TextFormatFlags.EndEllipsis | TextFormatFlags.SingleLine);
        e.DrawFocusRectangle();
    }

    private LauncherProfile? GetActiveProfile() =>
        _state.Profiles.FirstOrDefault(profile => profile.Id == _state.ActiveProfileId);

    private void SetBusy(bool busy, string? status = null)
    {
        _busy = busy;
        _launchButton.Enabled = !busy && _versions.Count > 0 && GetActiveProfile() is not null;
        _heroLaunchButton.Enabled = _launchButton.Enabled;
        _homeLaunchButton.Enabled = _launchButton.Enabled;
        _loginButton.Enabled = !busy;
        _chooseJavaButton.Enabled = !busy;
        _automaticJavaButton.Enabled = !busy;
        _profileSelector.Enabled = !busy;
        _profileList.Enabled = !busy;
        UpdateModToggle();
        _progressBar.Visible = busy;
        UseWaitCursor = busy;
        if (status is not null)
        {
            SetStatus(status);
        }
    }

    private void SetStatus(string status)
    {
        if (InvokeRequired)
        {
            BeginInvoke(() => SetStatus(status));
            return;
        }

        _statusLabel.Text = status;
    }

    private void ShowError(string title, Exception exception)
    {
        MessageBox.Show(
            this,
            exception.Message,
            title,
            MessageBoxButtons.OK,
            MessageBoxIcon.Error);
    }
}

internal sealed class LaunchButton : Button
{
    private readonly System.Windows.Forms.Timer _animation = new() { Interval = 30 };
    private readonly Stopwatch _clock = new();
    private bool _isLaunching;
    private bool _hovered;
    private bool _pressed;

    public LaunchButton()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                 ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        Font = new Font("Segoe UI Semibold", 10, FontStyle.Bold);
        Cursor = Cursors.Hand;
        AccessibleName = "Spiel starten";
        _animation.Tick += (_, _) => Invalidate();
    }

    [System.ComponentModel.DesignerSerializationVisibility(
        System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    public bool IsLaunching
    {
        get => _isLaunching;
        set
        {
            if (_isLaunching == value)
            {
                return;
            }

            _isLaunching = value;
            AccessibleDescription = value ? "Das Spiel wird vorbereitet." : null;
            if (value)
            {
                _clock.Restart();
                _animation.Start();
            }
            else
            {
                _animation.Stop();
                _clock.Reset();
            }
            Invalidate();
        }
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        if (ClientSize.Width < 4 || ClientSize.Height < 4)
        {
            return;
        }

        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.Clear(Parent?.BackColor ?? BackColor);
        var bounds = new Rectangle(1, 1, Width - 3, Height - 3);
        int diameter = Math.Min(24, Math.Min(bounds.Width, bounds.Height));
        using var shape = new GraphicsPath();
        shape.AddArc(bounds.Left, bounds.Top, diameter, diameter, 180, 90);
        shape.AddArc(bounds.Right - diameter, bounds.Top, diameter, diameter, 270, 90);
        shape.AddArc(bounds.Right - diameter, bounds.Bottom - diameter, diameter, diameter, 0, 90);
        shape.AddArc(bounds.Left, bounds.Bottom - diameter, diameter, diameter, 90, 90);
        shape.CloseFigure();

        bool active = Enabled || IsLaunching;
        Color start = active ? ControlPaint.Light(LauncherForm.AccentColor, 0.18f) : Color.FromArgb(49, 45, 63);
        Color end = active ? ControlPaint.Dark(LauncherForm.AccentColor, 0.18f) : Color.FromArgb(35, 32, 45);
        if (Enabled && _hovered)
        {
            start = _pressed
                ? LauncherForm.AccentColor
                : ControlPaint.Light(LauncherForm.AccentColor, 0.3f);
        }
        using var background = new LinearGradientBrush(bounds, start, end, 0f);
        g.FillPath(background, shape);
        using var border = new Pen(active
            ? Color.FromArgb(165, LauncherForm.BlueAccentColor)
            : Color.FromArgb(70, 64, 84));
        g.DrawPath(border, shape);

        Color contentColor = active ? Color.White : Color.FromArgb(154, 146, 160);
        int iconX = 20;
        int centerY = Height / 2;
        if (IsLaunching)
        {
            using var track = new Pen(Color.FromArgb(75, 255, 255, 255), 2.5f);
            using var spinner = new Pen(contentColor, 2.5f) { StartCap = LineCap.Round, EndCap = LineCap.Round };
            var iconBounds = new Rectangle(iconX, centerY - 9, 18, 18);
            g.DrawEllipse(track, iconBounds);
            g.DrawArc(spinner, iconBounds, (float)(_clock.Elapsed.TotalMilliseconds * 0.3 % 360), 245);
        }
        else
        {
            using var icon = new SolidBrush(contentColor);
            g.FillPolygon(icon,
            [
                new Point(iconX + 3, centerY - 9),
                new Point(iconX + 3, centerY + 9),
                new Point(iconX + 18, centerY)
            ]);
        }

        var textBounds = new Rectangle(48, 0, Math.Max(0, Width - 58), Height);
        TextRenderer.DrawText(g, IsLaunching ? "WIRD GESTARTET" : Text, Font, textBounds, contentColor,
            TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine |
            TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
        if (Focused && ShowFocusCues)
        {
            ControlPaint.DrawFocusRectangle(g, Rectangle.Inflate(bounds, -5, -5));
        }
    }

    protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); _hovered = true; Invalidate(); }
    protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); _hovered = false; _pressed = false; Invalidate(); }
    protected override void OnMouseDown(MouseEventArgs e) { base.OnMouseDown(e); _pressed = true; Invalidate(); }
    protected override void OnMouseUp(MouseEventArgs e) { base.OnMouseUp(e); _pressed = false; Invalidate(); }
    protected override void OnEnabledChanged(EventArgs e) { base.OnEnabledChanged(e); _pressed = false; Invalidate(); }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _animation.Dispose();
        }
        base.Dispose(disposing);
    }
}

internal sealed class ActivityStrip : Control
{
    private readonly System.Windows.Forms.Timer _animation = new() { Interval = 30 };
    private readonly Stopwatch _clock = new();

    public ActivityStrip()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                 ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        _animation.Tick += (_, _) => Invalidate();
    }

    protected override void OnVisibleChanged(EventArgs e)
    {
        base.OnVisibleChanged(e);
        if (Visible)
        {
            _clock.Restart();
            _animation.Start();
        }
        else
        {
            _animation.Stop();
            _clock.Reset();
        }
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        if (Width < 1 || Height < 1)
        {
            return;
        }

        e.Graphics.Clear(Color.FromArgb(27, 23, 36));
        int segmentWidth = Math.Max(24, Width / 3);
        double position = _clock.Elapsed.TotalMilliseconds % 1500 / 1500;
        int left = (int)(position * (Width + segmentWidth)) - segmentWidth;
        using var brush = new LinearGradientBrush(
            new Rectangle(left, 0, segmentWidth, Height),
            LauncherForm.AccentColor, LauncherForm.BlueAccentColor, 0f);
        e.Graphics.FillRectangle(brush, left, 0, segmentWidth, Height);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _animation.Dispose();
        }
        base.Dispose(disposing);
    }
}

internal sealed class PlayStagePanel : Panel
{
    private Image _background;

    public PlayStagePanel()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                 ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        _background = LoadBackground();
    }

    private static Image LoadBackground()
    {
        using Stream stream = typeof(LauncherForm).Assembly.GetManifestResourceStream(
            "MinecraftClient.Assets.LauncherBackground.jpg") ??
            throw new InvalidOperationException("Das eingebettete Launcher-Hintergrundbild fehlt.");
        using var source = Image.FromStream(stream);
        return new Bitmap(source);
    }

    public void SetBackground(string? path)
    {
        Image next;
        if (string.IsNullOrWhiteSpace(path))
        {
            next = LoadBackground();
        }
        else
        {
            var file = new FileInfo(path);
            if (file.Length > 32L * 1024 * 1024)
                throw new InvalidDataException("Das Hintergrundbild darf höchstens 32 MB groß sein.");
            using var source = Image.FromFile(path);
            if (source.Width > 8192 || source.Height > 8192 ||
                (long)source.Width * source.Height > 64_000_000)
                throw new InvalidDataException("Die Auflösung des Hintergrundbilds ist zu groß.");
            next = new Bitmap(source);
        }
        var previous = _background;
        _background = next;
        previous.Dispose();
        Invalidate();
    }

    protected override void OnPaintBackground(PaintEventArgs e)
    {
        if (ClientSize.Width < 1 || ClientSize.Height < 1)
        {
            return;
        }

        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.Clear(Parent?.BackColor ?? Color.Black);
        var bounds = new Rectangle(0, 0, Width - 1, Height - 1);
        using var shape = CardPanel.CreateRoundedPath(bounds, 16);
        var graphicsState = g.Save();
        g.SetClip(shape, CombineMode.Intersect);
        float scale = Math.Max(ClientSize.Width / (float)_background.Width,
            ClientSize.Height / (float)_background.Height);
        int drawWidth = (int)Math.Round(_background.Width * scale);
        int drawHeight = (int)Math.Round(_background.Height * scale);
        var drawBounds = new Rectangle(
            (ClientSize.Width - drawWidth) / 2,
            (ClientSize.Height - drawHeight) / 2,
            drawWidth, drawHeight);
        g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
        g.DrawImage(_background, drawBounds);
        using var overlay = new SolidBrush(Color.FromArgb(90, 3, 2, 12));
        g.FillRectangle(overlay, ClientRectangle);
        g.Restore(graphicsState);
        using var border = new Pen(Color.FromArgb(95, LauncherForm.AccentColor));
        g.DrawPath(border, shape);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) _background.Dispose();
        base.Dispose(disposing);
    }
}

internal sealed class CardPanel : Panel
{
    [System.ComponentModel.DesignerSerializationVisibility(
        System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    public Color GradientStartColor { get; set; }

    [System.ComponentModel.DesignerSerializationVisibility(
        System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    public Color GradientEndColor { get; set; }

    [System.ComponentModel.DesignerSerializationVisibility(
        System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    public Color BorderColor { get; set; } = Color.FromArgb(39, 40, 56);

    public CardPanel()
    {
        SetStyle(
            ControlStyles.UserPaint |
            ControlStyles.AllPaintingInWmPaint |
            ControlStyles.OptimizedDoubleBuffer,
            true);
    }

    protected override void OnPaintBackground(PaintEventArgs e)
    {
        if (Width < 2 || Height < 2)
        {
            return;
        }
        e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
        e.Graphics.Clear(Parent?.BackColor ?? Color.Black);
        var bounds = new Rectangle(0, 0, Width - 1, Height - 1);
        using var path = CreateRoundedPath(bounds, 18);
        if (!GradientStartColor.IsEmpty && !GradientEndColor.IsEmpty)
        {
            using var brush = new LinearGradientBrush(bounds, GradientStartColor, GradientEndColor, 24f);
            e.Graphics.FillPath(brush, path);
        }
        else
        {
            using var brush = new SolidBrush(BackColor);
            e.Graphics.FillPath(brush, path);
        }

        using var border = new Pen(BorderColor, 1);
        e.Graphics.DrawPath(border, path);
    }

    internal static GraphicsPath CreateRoundedPath(Rectangle rectangle, int radius)
    {
        int diameter = radius * 2;
        var path = new GraphicsPath();
        path.AddArc(rectangle.X, rectangle.Y, diameter, diameter, 180, 90);
        path.AddArc(rectangle.Right - diameter, rectangle.Y, diameter, diameter, 270, 90);
        path.AddArc(rectangle.Right - diameter, rectangle.Bottom - diameter, diameter, diameter, 0, 90);
        path.AddArc(rectangle.X, rectangle.Bottom - diameter, diameter, diameter, 90, 90);
        path.CloseFigure();
        return path;
    }
}
