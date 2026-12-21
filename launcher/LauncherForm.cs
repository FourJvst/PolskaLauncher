using System.Diagnostics;
using System.Drawing.Drawing2D;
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
    private static readonly Color CanvasColor = Color.FromArgb(4, 5, 10);
    private static readonly Color SidebarColor = Color.FromArgb(7, 8, 15);
    private static readonly Color CardColor = Color.FromArgb(13, 14, 24);
    private static readonly Color MutedColor = Color.FromArgb(148, 143, 160);
    private static readonly Color AccentColor = Color.FromArgb(139, 53, 255);
    private static readonly Color AccentSoftColor = Color.FromArgb(44, 24, 74);
    private static readonly Color BlueAccentColor = Color.FromArgb(173, 105, 255);

    private readonly ProfileStore _profileStore = new();
    private readonly SkinLibrary _skinLibrary = new();
    private readonly MinecraftLauncher _versionCatalog = new();
    private readonly Dictionary<string, Panel> _pages = new(StringComparer.Ordinal);
    private readonly List<Button> _navigationButtons = [];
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
    private readonly SkinPreview3D _skinPreview = new();
    private readonly SkinPreview3D _playSkinPreview = new();
    private readonly Label _skinFileLabel = new();
    private readonly ComboBox _skinModelSelector = new();
    private readonly ComboBox _savedSkinsSelector = new();
    private readonly LaunchButton _launchButton = new();
    private readonly Button _heroLaunchButton = new();
    private readonly Button _loginButton = new();
    private readonly TextBox _friendName = new();
    private readonly TextBox _friendSearch = new();
    private readonly FlowLayoutPanel _friendsPanel = new();
    private readonly FlowLayoutPanel _friendRequestsPanel = new();
    private readonly FlowLayoutPanel _homeFriendsPanel = new();
    private readonly ChatHistoryControl _chatHistory = new();
    private readonly TextBox _chatInput = new();
    private readonly Label _chatPartnerLabel = new();
    private readonly Label _onlineFriendsLabel = new();
    private readonly PictureBox _friendProfileHead = new();
    private readonly Label _friendProfileName = new();
    private readonly Label _friendProfileStatus = new();
    private readonly Label _friendProfileActivity = new();
    private readonly Button _friendProfileMessage = new();
    private readonly Button _friendProfileRemove = new();
    private readonly System.Windows.Forms.Timer _chatTimer = new() { Interval = 5000 };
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
    private readonly ComboBox _startMode = new();
    private readonly Label _discordStatus = new();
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
    private BadgeService? _chatService;
    private bool _chatBusy;
    private long _chatCursor;
    private string? _selectedFriendUuid;
    private string? _selectedFriendName;
    private readonly List<BadgeService.ChatMessage> _chatMessages = [];
    private readonly Dictionary<string, Bitmap> _friendHeadCache = [];
    private readonly Dictionary<string, Task<Bitmap>> _friendHeadTasks = [];
    private bool _busy;

    public LauncherForm()
    {
        Text = "ZERO CLIENT";
        StartPosition = FormStartPosition.CenterScreen;
        MinimumSize = new Size(1080, 720);
        Size = new Size(1320, 850);
        BackColor = CanvasColor;
        ForeColor = Color.White;
        Font = new Font("Segoe UI", 10);
        AutoScaleMode = AutoScaleMode.Dpi;
        _state = _profileStore.Load();
        _state.FavoriteServers ??= [];
        WindowState = _state.StartFullscreen ? FormWindowState.Maximized : FormWindowState.Normal;
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                 ControlStyles.ResizeRedraw, true);

        BuildShell();
        BuildPages();
        _profileSelector.SelectedIndexChanged += (_, _) => SelectActiveProfile();
        _profileList.SelectedIndexChanged += (_, _) => SelectActiveProfileFromList();
        _loginButton.Click += async (_, _) => await AuthenticateAsync();
        _launchButton.Click += async (_, _) => await LaunchSelectedProfileAsync();
        Load += async (_, _) => await InitializeAsync();
        Shown += async (_, _) => await CheckForLauncherUpdateAsync();

        if (SystemInformation.UIEffectsEnabled)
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
            var result = await LauncherUpdater.CheckAndDownloadAsync(_closing.Token, progress: progress);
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
                if (window is { IsDisposed: false }) window.ShowFailure(exception.Message);
                SetStatus("Launcher-Update konnte nicht geprüft oder heruntergeladen werden.");
            }
        }
        finally
        {
            finished = true;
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
            foreach (var head in _friendHeadCache.Values) head.Dispose();
            _friendHeadCache.Clear();
            _accountToolTip.Dispose();
            _introTimer.Dispose();
            _chatTimer.Dispose();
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
            Width = 224,
            BackColor = SidebarColor,
            Padding = new Padding(14, 20, 14, 18)
        };

        var brand = new Panel
        {
            Dock = DockStyle.Top,
            Height = 108
        };
        var logoMark = new Label
        {
            Text = "P",
            ForeColor = Color.White,
            BackColor = AccentColor,
            Font = new Font("Segoe UI Black", 24, FontStyle.Bold),
            TextAlign = ContentAlignment.MiddleCenter,
            Location = new Point(2, 0),
            Size = new Size(54, 54)
        };
        brand.Controls.Add(logoMark);
        brand.Controls.Add(new Label
        {
            Text = "ZERO CLIENT",
            ForeColor = Color.White,
            Font = new Font("Segoe UI Black", 14, FontStyle.Bold),
            AutoSize = true,
            Location = new Point(64, 7)
        });
        brand.Controls.Add(new Label
        {
            Text = "MINECRAFT LAUNCHER",
            ForeColor = BlueAccentColor,
            Font = new Font("Segoe UI", 8, FontStyle.Bold),
            AutoSize = true,
            Location = new Point(65, 34)
        });
        brand.Controls.Add(new Label
        {
            Text = "PREMIUM EDITION",
            ForeColor = MutedColor,
            Font = new Font("Segoe UI", 7),
            AutoSize = true,
            Location = new Point(65, 54)
        });

        var nav = new Panel { Dock = DockStyle.Top, Height = 378 };
        AddNavigationButton(nav, "Home", "play");
        AddNavigationButton(nav, "Spielen", "profiles");
        AddNavigationButton(nav, "Server", "servers");
        AddNavigationButton(nav, "Mods", "mods");
        AddNavigationButton(nav, "Skins", "skins");
        AddNavigationButton(nav, "Einstellungen", "settings");
        AddNavigationButton(nav, "Info", "info");

        _loginButton.Text = "Microsoft anmelden";
        _loginButton.Dock = DockStyle.Bottom;
        _loginButton.Height = 54;
        StyleButton(_loginButton, isPrimary: false);
        _loginButton.AutoEllipsis = true;
        _loginButton.TextImageRelation = TextImageRelation.ImageBeforeText;
        var accountArea = new Panel { Dock = DockStyle.Bottom, Height = 92, Padding = new Padding(0, 0, 0, 4) };
        accountArea.Controls.Add(_loginButton);
        accountArea.Controls.Add(new Label
        {
            Text = "DEIN KONTO",
            Dock = DockStyle.Top,
            Height = 28,
            ForeColor = MutedColor,
            Font = new Font("Segoe UI", 8, FontStyle.Bold),
            TextAlign = ContentAlignment.MiddleLeft
        });

        sidebar.Controls.Add(accountArea);
        sidebar.Controls.Add(nav);
        sidebar.Controls.Add(brand);

        var content = new Panel { Dock = DockStyle.Fill, BackColor = CanvasColor };
        var header = new TableLayoutPanel
        {
            Dock = DockStyle.Top,
            Height = 74,
            Padding = new Padding(24, 10, 24, 10),
            ColumnCount = 2,
            RowCount = 1,
            BackColor = Color.FromArgb(10, 9, 17)
        };
        header.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 44));
        header.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 56));
        header.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

        var headerBrand = new Panel { Dock = DockStyle.Fill };
        headerBrand.Controls.Add(new Label
        {
            Text = "ZERO CLIENT",
            ForeColor = Color.White,
            Font = new Font("Segoe UI Semibold", 13, FontStyle.Bold),
            Location = new Point(0, 4),
            AutoSize = true
        });
        headerBrand.Controls.Add(new Label
        {
            Text = "Premium Minecraft Launcher",
            ForeColor = MutedColor,
            Font = new Font("Segoe UI", 8),
            Location = new Point(1, 31),
            AutoSize = true
        });

        header.Controls.Add(headerBrand, 0, 0);
        var search = new TextBox
        {
            Dock = DockStyle.Fill,
            PlaceholderText = "Suche nach Modpacks, Servern oder mehr...",
            BackColor = Color.FromArgb(18, 16, 28),
            ForeColor = Color.White,
            BorderStyle = BorderStyle.FixedSingle,
            Margin = new Padding(0, 5, 0, 5)
        };
        search.KeyDown += (_, e) =>
        {
            if (e.KeyCode != Keys.Enter || search.Text.Trim().Length == 0) return;
            e.SuppressKeyPress = true;
            NavigateTo("mods");
            SetStatus($"Mod-Suche: {search.Text.Trim()}");
        };
        header.Controls.Add(search, 1, 0);

        var pageHost = new Panel { Dock = DockStyle.Fill, Padding = new Padding(14) };
        foreach (var name in new[] { "play", "profiles", "servers", "mods", "packs", "skins", "chat", "settings", "info" })
        {
            var page = new Panel { Dock = DockStyle.Fill, Visible = false, BackColor = CanvasColor };
            _pages.Add(name, page);
            pageHost.Controls.Add(page);
        }

        var bottomBar = new TableLayoutPanel
        {
            Dock = DockStyle.Bottom,
            Height = 84,
            Padding = new Padding(24, 10, 24, 10),
            ColumnCount = 4,
            RowCount = 1,
            BackColor = Color.FromArgb(10, 9, 17)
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
            ForeColor = Color.FromArgb(75, 229, 130),
            Font = new Font("Segoe UI Semibold", 9, FontStyle.Bold),
            TextAlign = ContentAlignment.MiddleCenter
        };
        bottomBar.Controls.Add(ready, 1, 0);

        _profileSelector.DropDownStyle = ComboBoxStyle.DropDownList;
        _profileSelector.FlatStyle = FlatStyle.Flat;
        _profileSelector.BackColor = Color.FromArgb(18, 16, 28);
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
            "play" => "▶",
            "profiles" => "▣",
            "servers" => "◎",
            "mods" => "▦",
            "packs" => "◇",
            "skins" => "◉",
            "chat" => "☻",
            "settings" => "⚙",
            _ => "•"
        };
        var button = new Button
        {
            Text = $"{symbol}    {text}",
            Tag = pageName,
            Dock = DockStyle.Top,
            Height = 54,
            TextAlign = ContentAlignment.MiddleLeft,
            Padding = new Padding(12, 0, 0, 0),
            Font = new Font("Segoe UI Semibold", 10, FontStyle.Bold),
            FlatStyle = FlatStyle.Flat,
            BackColor = SidebarColor,
            ForeColor = MutedColor,
            Cursor = Cursors.Hand
        };
        button.FlatAppearance.BorderSize = 0;
        button.FlatAppearance.MouseOverBackColor = Color.FromArgb(53, 32, 84);
        button.MouseEnter += (_, _) =>
        {
            button.BackColor = Color.FromArgb(44, 24, 74);
            button.ForeColor = BlueAccentColor;
        };
        button.MouseLeave += (_, _) =>
        {
            button.BackColor = SidebarColor;
            button.ForeColor = MutedColor;
        };
        button.Click += (_, _) => NavigateTo(pageName);
        _navigationButtons.Add(button);
        parent.Controls.Add(button);
        parent.Controls.SetChildIndex(button, 0);
    }

    private void BuildPages()
    {
        BuildPlayPage();
        BuildProfilesPage();
        BuildServersPage();
        BuildModsPage();
        BuildPacksPage();
        BuildSkinsPage();
        BuildChatPage();
        BuildSettingsPage();
        BuildInfoPage();
        NavigateTo("play");
    }

    private static Image LoadBrandLogo()
    {
        using Stream stream = typeof(LauncherForm).Assembly.GetManifestResourceStream(
            "MinecraftClient.Assets.ZeroClientLogo.png") ??
            throw new InvalidOperationException("Das eingebettete ZERO CLIENT-Logo fehlt.");
        using var source = Image.FromStream(stream);
        return new Bitmap(source);
    }

    private void BuildPlayPage()
    {
        var page = _pages["play"];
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
        var stageLayout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 2,
            RowCount = 1,
            BackColor = Color.Transparent,
            Padding = new Padding(26, 18, 26, 18)
        };
        stageLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 72));
        stageLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 28));
        stageLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

        var heroText = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            BackColor = Color.Transparent,
            ColumnCount = 1,
            RowCount = 9,
            Margin = new Padding(0, 0, 14, 0)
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
            ForeColor = Color.FromArgb(196, 120, 255),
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
        StyleChatButton(_heroLaunchButton, true);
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

        stageLayout.Controls.Add(CreateHomeFriendsPanel(), 1, 0);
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
                ForeColor = Color.FromArgb(196, 120, 255),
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

    private CardPanel CreateHomeFriendsPanel()
    {
        var card = CreateChatCard();
        card.Margin = new Padding(0);
        var layout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 3,
            Padding = new Padding(16),
            BackColor = CardColor
        };
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 38));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 42));

        var caption = CardCaption("FREUNDE", 0, 0);
        caption.Dock = DockStyle.Fill;
        layout.Controls.Add(caption, 0, 0);
        ConfigureFriendPanel(_homeFriendsPanel);
        layout.Controls.Add(_homeFriendsPanel, 0, 1);
        var add = new Button
        {
            Text = "+   Freund hinzufügen",
            Dock = DockStyle.Fill,
            Margin = new Padding(0, 4, 0, 0)
        };
        StyleChatButton(add, false);
        add.Click += (_, _) => NavigateTo("chat");
        layout.Controls.Add(add, 0, 2);
        card.Controls.Add(layout);
        return card;
    }

    private void BuildInfoPage()
    {
        var page = _pages["info"];
        AddPageHeading(page, "Info", "Über ZERO CLIENT und die verwendeten Dienste.");
        var card = CreateCard(360);
        card.Dock = DockStyle.Fill;
        card.Margin = new Padding(8);
        card.Padding = new Padding(24);
        var layout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 5,
            BackColor = CardColor
        };
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 38));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 76));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 76));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 76));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        layout.Controls.Add(CardCaption("ZERO CLIENT", 0, 0), 0, 0);
        layout.Controls.Add(new Label
        {
            Text = "Minecraft Java Edition mit modernen Profilen, Mod-Management und integriertem Freundes-Chat.",
            ForeColor = Color.White,
            Dock = DockStyle.Fill
        }, 0, 1);
        layout.Controls.Add(new Label
        {
            Text = "Die Funktionen für Freunde und Spieler-Badges benötigen eine aktive Internetverbindung.",
            ForeColor = MutedColor,
            Dock = DockStyle.Fill
        }, 0, 2);
        layout.Controls.Add(new Label
        {
            Text = "Minecraft und Mojang sind Marken von Mojang Studios. ZERO CLIENT ist ein unabhängiger Launcher.",
            ForeColor = MutedColor,
            Dock = DockStyle.Fill
        }, 0, 3);
        card.Controls.Add(layout);
        page.Controls.Add(card);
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
            Text = "Jedes Profil hat einen eigenen Spielordner und eigene Mods.",
            ForeColor = MutedColor,
            Dock = DockStyle.Fill
        };

        _profileList.DrawMode = DrawMode.OwnerDrawFixed;
        _profileList.ItemHeight = 58;
        _profileList.BackColor = Color.FromArgb(18, 16, 28);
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
        _serverList.BackColor = Color.FromArgb(18, 16, 28);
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
            RowCount = 8,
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
        actionsLayout.Controls.Add(performanceHint, 0, 7);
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
        _skinPreview.BackColor = Color.FromArgb(18, 16, 28);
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
        _skinModelSelector.BackColor = Color.FromArgb(20, 18, 30);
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
        _savedSkinsSelector.BackColor = Color.FromArgb(20, 18, 30);
        _savedSkinsSelector.ForeColor = Color.White;
        _savedSkinsSelector.Dock = DockStyle.Fill;
        _savedSkinsSelector.SelectedIndexChanged += (_, _) => SelectSavedSkin();

        var selectButton = new Button { Text = "PNG auswählen", Dock = DockStyle.Fill, Margin = new Padding(0, 4, 0, 4) };
        StyleButton(selectButton, false);
        selectButton.Click += (_, _) => SelectSkin();

        var uploadButton = new Button { Text = "Skin verwenden", Dock = DockStyle.Fill, Margin = new Padding(0, 4, 0, 4) };
        StyleButton(uploadButton, true);
        uploadButton.Click += async (_, _) => await UploadSkinAsync();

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
        controlsLayout.Controls.Add(skinPrivacy, 0, 8);
        controlsCard.Controls.Add(controlsLayout);
        columns.Controls.Add(controlsCard, 1, 0);
    }

    private void BuildChatPage()
    {
        var page = _pages["chat"];
        AddPageHeading(page, "Freunde", "Schreibe privat und verwalte deine Minecraft-Freunde.");

        var layout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 3,
            RowCount = 1,
            Padding = new Padding(8),
            BackColor = CanvasColor
        };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 286));
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 252));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

        var friendsCard = CreateChatCard();
        var friendsLayout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 6,
            Padding = new Padding(18),
            BackColor = CardColor
        };
        friendsLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 92));
        friendsLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 38));
        friendsLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 126));
        friendsLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 38));
        friendsLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        friendsLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 52));

        var friendsTop = new Panel
        {
            Dock = DockStyle.Fill,
            BackColor = CardColor,
            Padding = new Padding(0)
        };
        var friendsCaption = CardCaption("FREUNDE", 0, 0);
        friendsCaption.Location = new Point(0, 2);
        friendsCaption.AutoSize = true;
        _onlineFriendsLabel.Text = "0 online";
        _onlineFriendsLabel.ForeColor = Color.FromArgb(75, 229, 130);
        _onlineFriendsLabel.Font = new Font("Segoe UI", 8);
        _onlineFriendsLabel.Location = new Point(170, 2);
        _onlineFriendsLabel.AutoSize = true;
        _onlineFriendsLabel.TextAlign = ContentAlignment.MiddleRight;
        friendsCaption.Controls.Add(_onlineFriendsLabel);
        friendsTop.Controls.Add(friendsCaption);

        _friendSearch.PlaceholderText = "Suche nach Freunden...";
        _friendSearch.Visible = true;
        _friendSearch.BorderStyle = BorderStyle.FixedSingle;
        _friendSearch.BackColor = Color.FromArgb(24, 22, 34);
        _friendSearch.ForeColor = Color.White;
        _friendSearch.Font = new Font("Segoe UI", 9);
        _friendSearch.Location = new Point(0, 38);
        _friendSearch.Size = new Size(250, 34);
        _friendSearch.TextChanged += (_, _) => FilterFriends();
        friendsTop.Controls.Add(_friendSearch);
        friendsLayout.Controls.Add(friendsTop, 0, 0);

        var addLayout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 2,
            RowCount = 1,
            Margin = new Padding(0),
            BackColor = CardColor
        };
        addLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        addLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 118));
        addLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        _friendName.PlaceholderText = "Minecraft-Spielername";
        _friendName.Dock = DockStyle.Fill;
        _friendName.Margin = new Padding(0, 4, 8, 4);
        addLayout.Controls.Add(_friendName, 0, 0);
        var addFriend = new Button { Text = "Hinzufügen", Dock = DockStyle.Fill, Margin = new Padding(0, 4, 0, 4) };
        StyleChatButton(addFriend, true);
        addFriend.Click += async (_, _) => await AddFriendAsync();
        addLayout.Controls.Add(addFriend, 1, 0);
        var requestsCaption = CardCaption("ANFRAGEN", 0, 0);
        requestsCaption.Dock = DockStyle.Fill;
        friendsLayout.Controls.Add(requestsCaption, 0, 1);
        ConfigureFriendPanel(_friendRequestsPanel);
        friendsLayout.Controls.Add(_friendRequestsPanel, 0, 2);

        var friendListCaption = CardCaption("DEINE FREUNDE", 0, 0);
        friendListCaption.Dock = DockStyle.Fill;
        friendsLayout.Controls.Add(friendListCaption, 0, 3);
        ConfigureFriendPanel(_friendsPanel);
        friendsLayout.Controls.Add(_friendsPanel, 0, 4);
        friendsLayout.Controls.Add(addLayout, 0, 5);
        friendsCard.Controls.Add(friendsLayout);

        var chatCard = CreateChatCard();
        chatCard.Margin = new Padding(0);
        var chatLayout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 4,
            Padding = new Padding(18),
            BackColor = CardColor
        };
        chatLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 38));
        chatLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 46));
        chatLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        chatLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 52));
        var chatCaption = CardCaption("CHAT", 0, 0);
        chatCaption.Dock = DockStyle.Fill;
        chatLayout.Controls.Add(chatCaption, 0, 0);
        _chatPartnerLabel.Text = "Wähle einen Freund";
        _chatPartnerLabel.ForeColor = BlueAccentColor;
        _chatPartnerLabel.Font = new Font("Segoe UI Semibold", 11, FontStyle.Bold);
        _chatPartnerLabel.Dock = DockStyle.Fill;
        chatLayout.Controls.Add(_chatPartnerLabel, 0, 1);
        _chatHistory.BorderStyle = BorderStyle.None;
        _chatHistory.BackColor = Color.FromArgb(25, 22, 35);
        _chatHistory.ForeColor = Color.White;
        _chatHistory.Dock = DockStyle.Fill;
        _chatHistory.Margin = new Padding(0, 6, 0, 8);
        chatLayout.Controls.Add(_chatHistory, 0, 2);
        var inputLayout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 3,
            RowCount = 1,
            Margin = new Padding(0),
            BackColor = CardColor
        };
        inputLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        inputLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 42));
        inputLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 94));
        inputLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        _chatInput.PlaceholderText = "Nachricht schreiben...";
        _chatInput.Dock = DockStyle.Fill;
        _chatInput.Margin = new Padding(0, 4, 8, 4);
        inputLayout.Controls.Add(_chatInput, 0, 0);
        var emoji = new Button { Text = "☺", Dock = DockStyle.Fill, Margin = new Padding(0, 4, 8, 4) };
        StyleChatButton(emoji, false);
        var emojiMenu = new ContextMenuStrip();
        foreach (string symbol in new[] { "🙂", "😂", "❤", "🔥", "👍", "🎮" })
        {
            emojiMenu.Items.Add(symbol, null, (_, _) =>
            {
                _chatInput.SelectedText = symbol;
                _chatInput.Focus();
            });
        }
        emoji.Click += (_, _) => emojiMenu.Show(emoji, 0, emoji.Height);
        inputLayout.Controls.Add(emoji, 1, 0);
        var send = new Button { Text = "Senden", Dock = DockStyle.Fill, Margin = new Padding(0, 4, 0, 4) };
        StyleChatButton(send, true);
        send.Click += async (_, _) => await SendChatAsync();
        inputLayout.Controls.Add(send, 2, 0);
        chatLayout.Controls.Add(inputLayout, 0, 3);
        chatCard.Controls.Add(chatLayout);
        _chatInput.KeyDown += async (_, e) =>
        {
            if (e.KeyCode == Keys.Enter)
            {
                e.SuppressKeyPress = true;
                await SendChatAsync();
            }
        };

        layout.Controls.Add(friendsCard, 0, 0);
        layout.Controls.Add(chatCard, 1, 0);
        layout.Controls.Add(CreateProfileCard(), 2, 0);
        page.Controls.Add(layout);
        _chatTimer.Tick += async (_, _) => await RefreshChatAsync();
    }

    private CardPanel CreateProfileCard()
    {
        var card = CreateChatCard();
        card.Margin = new Padding(0);
        var layout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 8,
            Padding = new Padding(18),
            BackColor = CardColor
        };
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 38));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 132));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 38));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 26));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 48));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 48));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 48));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

        var caption = CardCaption("PROFIL", 0, 0);
        caption.Dock = DockStyle.Fill;
        layout.Controls.Add(caption, 0, 0);
        _friendProfileHead.SizeMode = PictureBoxSizeMode.Zoom;
        _friendProfileHead.BackColor = Color.FromArgb(20, 18, 30);
        _friendProfileHead.Size = new Size(112, 112);
        _friendProfileHead.Anchor = AnchorStyles.None;
        var headPanel = new Panel { Dock = DockStyle.Fill };
        headPanel.Controls.Add(_friendProfileHead);
        _friendProfileHead.Left = (headPanel.Width - _friendProfileHead.Width) / 2;
        _friendProfileHead.Top = 10;
        headPanel.Resize += (_, _) =>
        {
            _friendProfileHead.Left = (headPanel.Width - _friendProfileHead.Width) / 2;
        };
        layout.Controls.Add(headPanel, 0, 1);

        _friendProfileName.Text = "Freund auswählen";
        _friendProfileName.ForeColor = Color.White;
        _friendProfileName.Font = new Font("Segoe UI Semibold", 12, FontStyle.Bold);
        _friendProfileName.TextAlign = ContentAlignment.MiddleCenter;
        _friendProfileName.Dock = DockStyle.Fill;
        _friendProfileName.Margin = new Padding(0, 2, 0, 0);
        layout.Controls.Add(_friendProfileName, 0, 2);
        _friendProfileStatus.Text = "Kein Freund ausgewählt";
        _friendProfileStatus.ForeColor = MutedColor;
        _friendProfileStatus.TextAlign = ContentAlignment.MiddleCenter;
        _friendProfileStatus.Dock = DockStyle.Fill;
        _friendProfileStatus.Margin = new Padding(0, 0, 0, 4);
        layout.Controls.Add(_friendProfileStatus, 0, 3);

        _friendProfileMessage.Text = "Nachricht senden";
        StyleChatButton(_friendProfileMessage, true);
        _friendProfileMessage.Dock = DockStyle.Fill;
        _friendProfileMessage.Margin = new Padding(0, 4, 0, 4);
        _friendProfileMessage.Enabled = false;
        _friendProfileMessage.Click += (_, _) => FocusChatInput();
        layout.Controls.Add(_friendProfileMessage, 0, 4);
        var profileView = new Button { Text = "Profil ansehen", Dock = DockStyle.Fill };
        StyleChatButton(profileView, false);
        profileView.Margin = new Padding(0, 4, 0, 4);
        profileView.Click += (_, _) => OpenSelectedFriendProfile();
        layout.Controls.Add(profileView, 0, 5);
        _friendProfileRemove.Text = "Freund entfernen";
        StyleChatButton(_friendProfileRemove, false);
        _friendProfileRemove.Dock = DockStyle.Fill;
        _friendProfileRemove.Margin = new Padding(0, 4, 0, 4);
        _friendProfileRemove.Enabled = false;
        _friendProfileRemove.Click += async (_, _) => await RemoveSelectedFriendAsync();
        layout.Controls.Add(_friendProfileRemove, 0, 6);

        _friendProfileActivity.Text = "Letzte Aktivität";
        _friendProfileActivity.ForeColor = MutedColor;
        _friendProfileActivity.TextAlign = ContentAlignment.MiddleCenter;
        _friendProfileActivity.Dock = DockStyle.Fill;
        _friendProfileActivity.Margin = new Padding(0, 10, 0, 0);
        layout.Controls.Add(_friendProfileActivity, 0, 7);
        _friendProfileActivity.Font = new Font("Segoe UI", 8);
        card.Controls.Add(layout);
        return card;
    }

    private static CardPanel CreateChatCard() => new()
    {
        Dock = DockStyle.Fill,
        Margin = new Padding(0, 0, 12, 0),
        BackColor = CardColor,
        GradientStartColor = Color.FromArgb(31, 28, 43),
        GradientEndColor = Color.FromArgb(22, 20, 31),
        BorderColor = Color.FromArgb(92, 53, 135)
    };

    private static TableLayoutPanel CreateChatCardLayout() => new()
    {
        Dock = DockStyle.Fill,
        ColumnCount = 1,
        RowCount = 3,
        Padding = new Padding(18),
        BackColor = CardColor
    };

    private static void ConfigureFriendPanel(FlowLayoutPanel panel)
    {
        panel.Dock = DockStyle.Fill;
        panel.FlowDirection = FlowDirection.TopDown;
        panel.WrapContents = false;
        panel.AutoScroll = true;
        panel.BackColor = CardColor;
        panel.Padding = new Padding(0, 4, 0, 0);
    }

    private async Task EnsureChatServiceAsync()
    {
        if (_chatService is not null) return;
        if (_session is null)
            throw new InvalidOperationException("Bitte melde dich zuerst mit deinem Microsoft-Konto an.");
        _chatService = await BadgeService.RegisterAsync(_session, _closing.Token);
    }

    private async Task LoadFriendHeadAsync(ChatFriend friend, PictureBox target)
    {
        try
        {
            if (!_friendHeadCache.TryGetValue(friend.Uuid, out Bitmap? head))
            {
                if (!_friendHeadTasks.TryGetValue(friend.Uuid, out Task<Bitmap>? task))
                {
                    task = MinecraftAccountHead.LoadFriendAsync(friend.Uuid, _closing.Token);
                    _friendHeadTasks[friend.Uuid] = task;
                }
                head = await task;
                _friendHeadCache[friend.Uuid] = head;
            }
            if (IsDisposed || Disposing || target.IsDisposed) return;
            target.BeginInvoke(() =>
            {
                if (target.IsDisposed) return;
                target.Image?.Dispose();
                target.Image = new Bitmap(head);
            });
        }
        catch (Exception exception) when (exception is HttpRequestException or IOException or
                                           InvalidDataException or InvalidOperationException or
                                           TaskCanceledException)
        {
            Trace.TraceWarning("Minecraft-Skin-Avatar: {0}", exception.Message);
        }
    }

    private async Task RefreshChatAsync()
    {
        if (_chatBusy || IsDisposed || Disposing) return;
        _chatBusy = true;
        try
        {
            await EnsureChatServiceAsync();
            var list = await _chatService!.GetFriendsAsync(_closing.Token);
            var friends = (list.Friends ?? [])
                .Where(friend => !string.IsNullOrWhiteSpace(friend.Uuid) &&
                                 !string.IsNullOrWhiteSpace(friend.Username))
                .Select(friend => new ChatFriend(
                    friend.Uuid!, friend.Username!, friend.Online, friend.Server,
                    ParseLastSeen(friend.LastSeen)))
                .ToArray();
            var requests = (list.Requests ?? [])
                .Where(request => !string.IsNullOrWhiteSpace(request.Uuid) &&
                                  !string.IsNullOrWhiteSpace(request.Username))
                .Select(request => new ChatFriend(
                    request.Uuid!, request.Username!, request.Online, request.Server,
                    ParseLastSeen(request.LastSeen)))
                .ToArray();

            if (_selectedFriendUuid is not null &&
                friends.All(friend => friend.Uuid != _selectedFriendUuid))
            {
                _selectedFriendUuid = null;
                _selectedFriendName = null;
            }

            _friendsPanel.SuspendLayout();
            _friendsPanel.Controls.Clear();
            foreach (var friend in friends)
                _friendsPanel.Controls.Add(CreateFriendCard(friend));
            if (friends.Length == 0)
                _friendsPanel.Controls.Add(CreateEmptyChatCard("Noch keine Freunde",
                    "Sende oben eine Freundschaftsanfrage."));
            _friendsPanel.ResumeLayout();

            _homeFriendsPanel.SuspendLayout();
            _homeFriendsPanel.Controls.Clear();
            foreach (var friend in friends)
                _homeFriendsPanel.Controls.Add(CreateHomeFriendCard(friend));
            if (friends.Length == 0)
                _homeFriendsPanel.Controls.Add(CreateEmptyChatCard("Noch keine Freunde",
                    "Freunde findest du im Chat-Bereich."));
            _homeFriendsPanel.ResumeLayout();
            _onlineFriendsLabel.Text = $"{friends.Count(friend => friend.Online)} online";

            _friendRequestsPanel.SuspendLayout();
            _friendRequestsPanel.Controls.Clear();
            foreach (var request in requests)
                _friendRequestsPanel.Controls.Add(CreateFriendRequestCard(request));
            if (requests.Length == 0)
                _friendRequestsPanel.Controls.Add(CreateEmptyChatCard("Keine offenen Anfragen",
                    "Neue Anfragen erscheinen hier."));
            _friendRequestsPanel.ResumeLayout();

            RefreshFriendCardSelection();
            if (_selectedFriendUuid is not null)
            {
                var selected = friends.FirstOrDefault(friend => friend.Uuid == _selectedFriendUuid);
                if (selected is not null)
                    _selectedFriendName = selected.Name;
            }
            RefreshChatHistory();
            RefreshProfileCard();

            var messages = await _chatService.PollChatAsync(_chatCursor, _closing.Token);
            foreach (var message in messages)
            {
                if (message.Id > _chatCursor) _chatCursor = message.Id;
                if (!_chatMessages.Any(existing => existing.Id == message.Id))
                    _chatMessages.Add(message);
            }
            RefreshChatHistory();
        }
        catch (Exception exception) when (exception is HttpRequestException or IOException or
                                           UnauthorizedAccessException or InvalidDataException or
                                           InvalidOperationException or System.Text.Json.JsonException or
                                           TaskCanceledException)
        {
            SetStatus("Freundes-Chat konnte nicht aktualisiert werden.");
            Trace.TraceWarning("ZERO CLIENT Chat: {0}", exception.Message);
        }
        finally
        {
            _chatBusy = false;
        }
    }

    private async Task AddFriendAsync()
    {
        string username = _friendName.Text.Trim();
        try
        {
            await EnsureChatServiceAsync();
            string state = await _chatService!.SendFriendRequestAsync(username, _closing.Token);
            SetStatus(state == "friends" ? "Du bist bereits mit diesem Spieler befreundet." :
                "Freundschaftsanfrage gesendet.");
            _friendName.Clear();
            await RefreshChatAsync();
        }
        catch (Exception exception) when (exception is HttpRequestException or IOException or
                                           UnauthorizedAccessException or InvalidDataException or
                                           InvalidOperationException or System.Text.Json.JsonException or
                                           TaskCanceledException)
        {
            SetStatus("Freundschaftsanfrage konnte nicht gesendet werden.");
            Trace.TraceWarning("ZERO CLIENT Chat: {0}", exception.Message);
        }
    }

    private async Task RespondToFriendRequestAsync(ChatFriend request, bool accept)
    {
        try
        {
            await EnsureChatServiceAsync();
            if (accept) await _chatService!.AcceptFriendAsync(request.Uuid, _closing.Token);
            else await _chatService!.RejectFriendAsync(request.Uuid, _closing.Token);
            await RefreshChatAsync();
        }
        catch (Exception exception) when (exception is HttpRequestException or IOException or
                                           UnauthorizedAccessException or InvalidDataException or
                                           InvalidOperationException or System.Text.Json.JsonException or
                                           TaskCanceledException)
        {
            SetStatus("Freundschaftsanfrage konnte nicht verarbeitet werden.");
            Trace.TraceWarning("ZERO CLIENT Chat: {0}", exception.Message);
        }
    }

    private async Task SendChatAsync()
    {
        if (_selectedFriendUuid is null || _chatInput.Text.Trim().Length == 0) return;
        string text = _chatInput.Text.Trim();
        try
        {
            await EnsureChatServiceAsync();
            string id = await _chatService!.SendChatAsync(_selectedFriendUuid, text, _closing.Token);
            _chatInput.Clear();
            if (long.TryParse(id, out long sentId) && sentId > _chatCursor)
                _chatCursor = sentId - 1;
            await RefreshChatAsync();
        }
        catch (Exception exception) when (exception is HttpRequestException or IOException or
                                           UnauthorizedAccessException or InvalidDataException or
                                           InvalidOperationException or System.Text.Json.JsonException or
                                           TaskCanceledException)
        {
            SetStatus("Nachricht konnte nicht gesendet werden.");
            Trace.TraceWarning("ZERO CLIENT Chat: {0}", exception.Message);
        }
    }

    private void SelectFriend(ChatFriend friend)
    {
        _selectedFriendUuid = friend.Uuid;
        _selectedFriendName = friend.Name;
        RefreshFriendCardSelection();
        RefreshChatHistory();
        RefreshProfileCard();
    }

    private CardPanel CreateFriendCard(ChatFriend friend)
    {
        var card = CreateFriendCardBase(68, 244);
        card.Tag = friend;
        card.Cursor = Cursors.Hand;
        var avatar = CreateFriendAvatar(friend);
        var name = new Label
        {
            Text = friend.Name,
            ForeColor = Color.White,
            Font = new Font("Segoe UI Semibold", 10, FontStyle.Bold),
            Location = new Point(58, 13),
            AutoSize = true
        };
        var status = new Label
        {
            Text = friend.Server is { Length: > 0 }
                ? $"●  {friend.Server}"
                : friend.Online ? "●  Online" : "●  Offline",
            ForeColor = friend.Online ? Color.FromArgb(91, 234, 145) : MutedColor,
            Font = new Font("Segoe UI", 8),
            Location = new Point(58, 38),
            AutoSize = true
        };
        card.Controls.Add(avatar);
        card.Controls.Add(name);
        card.Controls.Add(status);
        WireCardClick(card, () => SelectFriend(friend));
        return card;
    }

    private CardPanel CreateHomeFriendCard(ChatFriend friend)
    {
        var card = CreateFriendCardBase(68, 244);
        card.Tag = friend;
        card.Cursor = Cursors.Hand;
        var avatar = CreateFriendAvatar(friend);
        var name = new Label
        {
            Text = friend.Name,
            ForeColor = Color.White,
            Font = new Font("Segoe UI Semibold", 10, FontStyle.Bold),
            Location = new Point(58, 13),
            AutoSize = true
        };
        var status = new Label
        {
            Text = friend.Server is { Length: > 0 }
                ? $"●  {friend.Server}"
                : friend.Online ? "●  Online" : "●  Offline",
            ForeColor = friend.Online ? Color.FromArgb(75, 229, 130) : MutedColor,
            Font = new Font("Segoe UI", 8),
            Location = new Point(58, 38),
            AutoSize = true
        };
        card.Controls.Add(avatar);
        card.Controls.Add(name);
        card.Controls.Add(status);
        WireCardClick(card, () =>
        {
            NavigateTo("chat");
            SelectFriend(friend);
        });
        return card;
    }

    private CardPanel CreateFriendRequestCard(ChatFriend request)
    {
        var card = CreateFriendCardBase(112, 244);
        var avatar = CreateFriendAvatar(request);
        avatar.Location = new Point(14, 14);
        var name = new Label
        {
            Text = request.Name,
            ForeColor = Color.White,
            Font = new Font("Segoe UI Semibold", 10, FontStyle.Bold),
            Location = new Point(58, 14),
            AutoSize = true
        };
        var description = new Label
        {
            Text = "möchte dein Freund sein",
            ForeColor = MutedColor,
            Font = new Font("Segoe UI", 8),
            Location = new Point(58, 38),
            AutoSize = true
        };
        var accept = new Button
        {
            Text = "Annehmen",
            Location = new Point(14, 68),
            Size = new Size(112, 32)
        };
        var reject = new Button
        {
            Text = "Ablehnen",
            Location = new Point(132, 68),
            Size = new Size(108, 32)
        };
        StyleChatButton(accept, true);
        StyleChatButton(reject, false);
        accept.Click += async (_, _) => await RespondToFriendRequestAsync(request, true);
        reject.Click += async (_, _) => await RespondToFriendRequestAsync(request, false);
        card.Controls.Add(avatar);
        card.Controls.Add(name);
        card.Controls.Add(description);
        card.Controls.Add(accept);
        card.Controls.Add(reject);
        return card;
    }

    private static CardPanel CreateFriendCardBase(int height, int width)
    {
        var card = new CardPanel
        {
            Width = width,
            Height = height,
            Margin = new Padding(0, 0, 0, 8),
            Padding = new Padding(0),
            BackColor = CardColor,
            GradientStartColor = Color.FromArgb(38, 34, 52),
            GradientEndColor = Color.FromArgb(25, 23, 35),
            BorderColor = Color.FromArgb(64, 51, 84)
        };
        return card;
    }

    private PictureBox CreateFriendAvatar(ChatFriend friend)
    {
        string initial = friend.Name.Length == 0 ? "?" :
            friend.Name.Substring(0, 1).ToUpperInvariant();
        var avatar = new PictureBox
        {
            Image = CreateInitialAvatar(initial, 36),
            SizeMode = PictureBoxSizeMode.Zoom,
            BackColor = Color.FromArgb(86, 45, 140),
            Location = new Point(14, 14),
            Size = new Size(36, 36),
            Tag = friend.Uuid
        };
        _ = LoadFriendHeadAsync(friend, avatar);
        return avatar;
    }

    private static Bitmap CreateInitialAvatar(string initial, int size)
    {
        var bitmap = new Bitmap(size, size);
        using var graphics = Graphics.FromImage(bitmap);
        graphics.SmoothingMode = SmoothingMode.AntiAlias;
        using var background = new SolidBrush(Color.FromArgb(86, 45, 140));
        graphics.FillEllipse(background, 0, 0, size - 1, size - 1);
        using var font = new Font("Segoe UI Semibold", Math.Max(8, size / 3), FontStyle.Bold);
        TextRenderer.DrawText(graphics, initial, font, new Rectangle(0, 0, size, size),
            Color.White, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
        return bitmap;
    }

    private static CardPanel CreateEmptyChatCard(string title, string description)
    {
        var card = new CardPanel
        {
            Width = 244,
            Height = 82,
            Margin = new Padding(0, 0, 0, 8),
            BackColor = CardColor,
            GradientStartColor = Color.FromArgb(30, 27, 42),
            GradientEndColor = Color.FromArgb(22, 20, 31)
        };
        card.Controls.Add(new Label
        {
            Text = title,
            ForeColor = Color.White,
            Font = new Font("Segoe UI Semibold", 9, FontStyle.Bold),
            Location = new Point(14, 16),
            AutoSize = true
        });
        card.Controls.Add(new Label
        {
            Text = description,
            ForeColor = MutedColor,
            Font = new Font("Segoe UI", 8),
            Location = new Point(14, 44),
            AutoSize = true
        });
        return card;
    }

    private static void WireCardClick(Control control, Action action)
    {
        control.Click += (_, _) => action();
        foreach (Control child in control.Controls)
            WireCardClick(child, action);
    }

    private void RefreshFriendCardSelection()
    {
        foreach (Control control in _friendsPanel.Controls)
        {
            if (control is not CardPanel card || card.Tag is not ChatFriend friend) continue;
            bool selected = friend.Uuid == _selectedFriendUuid;
            card.GradientStartColor = selected
                ? Color.FromArgb(92, 51, 145)
                : Color.FromArgb(38, 34, 52);
            card.GradientEndColor = selected
                ? Color.FromArgb(52, 37, 79)
                : Color.FromArgb(25, 23, 35);
            card.Invalidate();
        }
    }

    private void FilterFriends()
    {
        string query = _friendSearch.Text.Trim();
        foreach (Control control in _friendsPanel.Controls)
        {
            if (control is not CardPanel card || card.Tag is not ChatFriend friend) continue;
            card.Visible = query.Length == 0 ||
                friend.Name.Contains(query, StringComparison.CurrentCultureIgnoreCase);
        }
    }

    private static DateTimeOffset? ParseLastSeen(string? value) =>
        DateTimeOffset.TryParse(value, out var timestamp) ? timestamp : null;

    private void RefreshProfileCard()
    {
        ChatFriend? friend = null;
        if (_selectedFriendUuid is not null)
        {
            foreach (Control control in _friendsPanel.Controls)
            {
                if (control is CardPanel card && card.Tag is ChatFriend candidate &&
                    candidate.Uuid == _selectedFriendUuid)
                {
                    friend = candidate;
                    break;
                }
            }
        }

        if (friend is null)
        {
            _friendProfileName.Text = "Freund auswählen";
            _friendProfileStatus.Text = "Kein Freund ausgewählt";
            _friendProfileActivity.Text = "Letzte Aktivität";
            _friendProfileHead.Image?.Dispose();
            _friendProfileHead.Image = CreateInitialAvatar("?", 112);
            _friendProfileMessage.Enabled = false;
            _friendProfileRemove.Enabled = false;
            return;
        }

        _friendProfileName.Text = friend.Name;
        _friendProfileStatus.Text = friend.Server is { Length: > 0 }
            ? $"Spielt auf {friend.Server}"
            : friend.Online ? "Online" : "Offline";
        _friendProfileStatus.ForeColor = friend.Online
            ? Color.FromArgb(75, 229, 130)
            : MutedColor;
        _friendProfileActivity.Text = friend.LastSeen is DateTimeOffset seen
            ? $"Letzte Aktivität · {FormatRelativeTime(seen)}"
            : "Letzte Aktivität · unbekannt";
        _friendProfileMessage.Enabled = true;
        _friendProfileRemove.Enabled = true;
        _friendProfileHead.Image?.Dispose();
        _friendProfileHead.Image = CreateInitialAvatar(friend.Name[..1].ToUpperInvariant(), 112);
        _ = LoadFriendHeadAsync(friend, _friendProfileHead);
    }

    private static string FormatRelativeTime(DateTimeOffset timestamp)
    {
        var elapsed = DateTimeOffset.UtcNow - timestamp.ToUniversalTime();
        if (elapsed < TimeSpan.FromMinutes(1)) return "gerade eben";
        if (elapsed < TimeSpan.FromHours(1)) return $"vor {(int)elapsed.TotalMinutes} Min.";
        if (elapsed < TimeSpan.FromDays(1)) return $"vor {(int)elapsed.TotalHours} Std.";
        return $"vor {(int)elapsed.TotalDays} Tagen";
    }

    private void FocusChatInput()
    {
        if (_selectedFriendUuid is null) return;
        _chatInput.Focus();
    }

    private void OpenSelectedFriendProfile()
    {
        if (_selectedFriendName is null) return;
        try
        {
            Process.Start(new ProcessStartInfo
            {
                FileName = $"https://namemc.com/profile/{Uri.EscapeDataString(_selectedFriendName)}",
                UseShellExecute = true
            });
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or
                                           InvalidOperationException or System.ComponentModel.Win32Exception)
        {
            SetStatus("Profil konnte nicht geöffnet werden.");
            Trace.TraceWarning("ZERO CLIENT Profil: {0}", exception.Message);
        }
    }

    private async Task RemoveSelectedFriendAsync()
    {
        if (_selectedFriendUuid is null || _selectedFriendName is null) return;
        if (MessageBox.Show(this,
                $"Möchtest du {_selectedFriendName} aus deiner Freundesliste entfernen?",
                "Freund entfernen", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes)
            return;
        try
        {
            await EnsureChatServiceAsync();
            await _chatService!.RemoveFriendAsync(_selectedFriendUuid, _closing.Token);
            _selectedFriendUuid = null;
            _selectedFriendName = null;
            await RefreshChatAsync();
        }
        catch (Exception exception) when (exception is HttpRequestException or IOException or
                                           UnauthorizedAccessException or InvalidDataException or
                                           InvalidOperationException or System.Text.Json.JsonException or
                                           TaskCanceledException)
        {
            SetStatus("Freund konnte nicht entfernt werden.");
            Trace.TraceWarning("ZERO CLIENT Chat: {0}", exception.Message);
        }
    }

    private void RefreshChatHistory()
    {
        _chatPartnerLabel.Text = _selectedFriendName is null
            ? "Wähle einen Freund"
            : $"Privat-Chat mit {_selectedFriendName}";
        string ownUuid = _chatService?.Uuid ?? "";
        var messages = _selectedFriendUuid is null
            ? []
            : _chatMessages
                .Where(message => message.Sender == _selectedFriendUuid ||
                                  message.Recipient == _selectedFriendUuid)
                .OrderBy(message => message.Id)
                .ToArray();
        _chatHistory.SetMessages(messages, ownUuid);
    }

    private void BuildSettingsPage()
    {
        var page = _pages["settings"];
        AddPageHeading(page, "Einstellungen", "Passe deinen Launcher an.");

        var columns = CreatePageColumns(page, 68);
        var card = CreateCard(560);
        card.Dock = DockStyle.Fill;
        card.Margin = new Padding(0, 0, 14, 0);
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
        columns.Controls.Add(discordCard, 1, 0);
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
                Size = new Size(1320, 850);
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

    private async Task InitializeAsync()
    {
        SetBusy(true, "Lade Minecraft-Versionen und Profile …");
        try
        {
            _state = _profileStore.Load();
            _state.FavoriteServers ??= [];
            if (_state.Profiles is null)
            {
                throw new InvalidDataException("Die Profildatei enthält keine gültige Profilliste.");
            }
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
            var process = await launcher.InstallAndBuildProcessAsync(
                versionToLaunch,
                new MLaunchOption
                {
                    Session = _session,
                    MaximumRamMb = profile.MaximumRamMb > 0 ? profile.MaximumRamMb : 4096
                });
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
        _state.Profiles.Remove(profile);
        _state.ActiveProfileId = _state.Profiles[0].Id;
        try
        {
            _profileStore.Save(_state);
        }
        catch (Exception exception)
        {
            _state.Profiles.Add(profile);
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

    private void RefreshProfiles()
    {
        _refreshingProfiles = true;
        _profileSelector.Items.Clear();
        _profileList.Items.Clear();
        foreach (var profile in _state.Profiles)
        {
            LoadProfileIcon(profile);
            _profileSelector.Items.Add(profile);
            _profileList.Items.Add(profile);
        }

        int activeIndex = _state.Profiles.FindIndex(profile => profile.Id == _state.ActiveProfileId);
        if (activeIndex >= 0)
        {
            _profileSelector.SelectedIndex = activeIndex;
            _profileList.SelectedIndex = activeIndex;
        }
        _refreshingProfiles = false;

        RefreshProfileDetails();
        RefreshModsList();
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
    }

    private void UpdateModToggle()
    {
        var item = _modsList.SelectedItem as ModListItem;
        bool running = GetActiveProfile() is LauncherProfile profile &&
                       _runningGameProfiles.Values.Contains(profile.Id, StringComparer.Ordinal);
        _toggleModButton.Text = item is null ? "Mod aktivieren / deaktivieren" :
            !item.Enabled ? "Mod aktivieren" :
            item.MetadataError is not null ? "Mod konnte nicht geprüft werden" :
            item.Required ? "Pflicht-Mod · immer aktiv" : "Mod deaktivieren";
        _toggleModButton.Enabled = !_busy && !running && item is not null && (!item.Required || !item.Enabled);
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
            await client.InstallArchiveAsync(directory, pack, _closing.Token);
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

        selectedPage.Visible = true;
        selectedPage.BringToFront();
        AnimatePageIn(selectedPage);
        foreach (var button in _navigationButtons)
        {
            bool selected = string.Equals(button.Tag as string, pageName, StringComparison.Ordinal);
            button.BackColor = selected ? AccentSoftColor : SidebarColor;
            button.ForeColor = selected ? BlueAccentColor : MutedColor;
        }
        if (pageName == "play")
        {
            _ = RefreshChatAsync();
        }
        if (pageName == "chat")
        {
            _chatTimer.Start();
            _ = RefreshChatAsync();
        }
        else
        {
            _chatTimer.Stop();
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
        button.FlatAppearance.BorderColor = Color.FromArgb(64, 51, 84);
        button.FlatAppearance.MouseOverBackColor = isPrimary
            ? Color.FromArgb(158, 80, 255)
            : Color.FromArgb(49, 45, 63);
        button.FlatAppearance.MouseDownBackColor = isPrimary
            ? Color.FromArgb(105, 39, 216)
            : Color.FromArgb(25, 23, 35);
        button.BackColor = isPrimary ? AccentColor : Color.FromArgb(17, 29, 22);
        button.ForeColor = Color.White;
        button.Font = new Font("Segoe UI Semibold", 9, FontStyle.Bold);
        button.Cursor = Cursors.Hand;
    }

    private static void StyleChatButton(Button button, bool isPrimary)
    {
        Color normal = isPrimary ? Color.FromArgb(139, 53, 255) : Color.FromArgb(35, 32, 45);
        Color hover = isPrimary ? Color.FromArgb(158, 80, 255) : Color.FromArgb(49, 45, 63);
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
        using var brush = new SolidBrush(selected ? AccentSoftColor : Color.FromArgb(18, 16, 28));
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
            selected ? Color.FromArgb(58, 35, 91) : Color.FromArgb(24, 21, 34),
            selected ? Color.FromArgb(35, 25, 55) : Color.FromArgb(17, 15, 25),
            28f);
        e.Graphics.FillPath(cardBrush, path);
        using var border = new Pen(selected ? Color.FromArgb(139, 53, 255) :
            Color.FromArgb(49, 44, 62), 1);
        e.Graphics.DrawPath(border, path);
        if (_modsList.Items[e.Index] is not ModListItem item) return;

        var preview = new Rectangle(cardBounds.Left + 14, cardBounds.Top + 13, 64, 64);
        using var previewPath = CardPanel.CreateRoundedPath(preview, 10);
        using var previewBrush = new LinearGradientBrush(
            preview, Color.FromArgb(139, 53, 255), Color.FromArgb(35, 25, 55), 35f);
        e.Graphics.FillPath(previewBrush, previewPath);
        using var previewBorder = new Pen(Color.FromArgb(184, 112, 255), 1);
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
        _loginButton.Enabled = !busy;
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

internal sealed record ChatFriend(
    string Uuid, string Name, bool Online, string? Server, DateTimeOffset? LastSeen)
{
    public override string ToString() => $"{Name} {(Online ? "• online" : "• offline")}";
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
        Color start = active ? Color.FromArgb(158, 80, 255) : Color.FromArgb(49, 45, 63);
        Color end = active ? Color.FromArgb(105, 39, 216) : Color.FromArgb(35, 32, 45);
        if (Enabled && _hovered)
        {
            start = _pressed ? Color.FromArgb(105, 39, 216) : Color.FromArgb(181, 112, 255);
        }
        using var background = new LinearGradientBrush(bounds, start, end, 0f);
        g.FillPath(background, shape);
        using var border = new Pen(active ? Color.FromArgb(165, 181, 112, 255) : Color.FromArgb(70, 64, 84));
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
            Color.FromArgb(105, 39, 216), Color.FromArgb(181, 112, 255), 0f);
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
    private readonly Image _background;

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
        return Image.FromStream(stream);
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
        using var border = new Pen(Color.FromArgb(95, 139, 53, 255));
        g.DrawPath(border, shape);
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
    public Color BorderColor { get; set; } = Color.FromArgb(64, 51, 84);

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
