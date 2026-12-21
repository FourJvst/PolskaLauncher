using System.Diagnostics;
using System.Drawing.Drawing2D;

namespace MinecraftClient;

internal sealed class ModrinthSearchDialog : Form
{
    private readonly ModrinthClient _client = new();
    private readonly LauncherProfile _profile;
    private readonly ModrinthProjectType _type;
    private readonly CancellationTokenSource _closing = new();
    private readonly TextBox _query = new();
    private readonly ListBox _results = new();
    private readonly Label _description = new();
    private readonly Label _status = new();
    private readonly Button _search = new();
    private readonly Button _previous = new();
    private readonly Button _next = new();
    private readonly Button _select = new();
    private readonly Dictionary<string, Bitmap> _icons = new(StringComparer.Ordinal);
    private readonly Font _titleFont = new("Segoe UI Semibold", 10, FontStyle.Bold);
    private readonly Font _detailFont = new("Segoe UI", 9);
    private CancellationTokenSource? _iconLoad;
    private string _currentQuery = "";
    private int _offset;
    private int _total;
    private bool _searching;

    public ModrinthSearchDialog(LauncherProfile profile) : this(profile, ModrinthProjectType.Mod) { }

    public ModrinthSearchDialog(LauncherProfile profile, ModrinthProjectType type)
    {
        _profile = profile;
        _type = type;
        string title = type switch
        {
            ModrinthProjectType.Mod => "Mods",
            ModrinthProjectType.ResourcePack => "Ressourcenpakete",
            ModrinthProjectType.Shader => "Shader",
            _ => throw new ArgumentOutOfRangeException(nameof(type))
        };
        Text = $"Modrinth · {title} suchen";
        StartPosition = FormStartPosition.CenterParent;
        MinimumSize = new Size(630, 500);
        Size = new Size(780, 600);
        BackColor = Color.FromArgb(5, 5, 10);
        ForeColor = Color.White;
        Font = new Font("Segoe UI", 10);
        ShowInTaskbar = false;

        var layout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            Padding = new Padding(20),
            ColumnCount = 1,
            RowCount = 6
        };
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 55));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 44));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 65));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 30));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 48));
        layout.Controls.Add(new Label
        {
            Dock = DockStyle.Fill,
            Text = $"{title} für {profile.Name}  ·  Minecraft {profile.MinecraftVersion}" +
                   (type == ModrinthProjectType.Mod ? $"  ·  {profile.Loader}" : ""),
            ForeColor = Color.FromArgb(173, 105, 255),
            AutoEllipsis = true,
            TextAlign = ContentAlignment.MiddleLeft
        }, 0, 0);

        var searchRow = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1 };
        searchRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        searchRow.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 110));
        _query.Dock = DockStyle.Fill;
        _query.PlaceholderText = type switch
        {
            ModrinthProjectType.Mod => "Mod suchen, z. B. Sodium",
            ModrinthProjectType.ResourcePack => "Ressourcenpaket suchen",
            _ => "Shader suchen"
        };
        _query.BackColor = Color.FromArgb(18, 16, 28);
        _query.ForeColor = Color.White;
        _query.KeyDown += async (_, e) =>
        {
            if (e.KeyCode == Keys.Enter && !_searching)
            {
                e.SuppressKeyPress = true;
                await SearchAsync(0, _query.Text);
            }
        };
        StyleButton(_search, "Suchen");
        _search.Click += async (_, _) => await SearchAsync(0, _query.Text);
        searchRow.Controls.Add(_query, 0, 0);
        searchRow.Controls.Add(_search, 1, 0);
        layout.Controls.Add(searchRow, 0, 1);

        _results.Dock = DockStyle.Fill;
        _results.BackColor = Color.FromArgb(13, 14, 24);
        _results.ForeColor = Color.White;
        _results.BorderStyle = BorderStyle.None;
        _results.IntegralHeight = false;
        _results.DrawMode = DrawMode.OwnerDrawFixed;
        _results.ItemHeight = (int)Math.Round(118 * DeviceDpi / 96d);
        _results.DrawItem += DrawResult;
        _results.SelectedIndexChanged += (_, _) =>
        {
            _description.Text = (_results.SelectedItem as ModrinthSearchResult)?.Description ?? "";
            UpdateButtons();
        };
        _results.DoubleClick += (_, _) => SelectResult();
        layout.Controls.Add(_results, 0, 2);

        _description.Dock = DockStyle.Fill;
        _description.ForeColor = Color.FromArgb(190, 186, 205);
        _description.AutoEllipsis = true;
        _description.Padding = new Padding(0, 6, 0, 0);
        layout.Controls.Add(_description, 0, 3);
        _status.Dock = DockStyle.Fill;
        _status.ForeColor = Color.FromArgb(148, 143, 160);
        _status.AutoEllipsis = true;
        layout.Controls.Add(_status, 0, 4);

        var buttons = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 4, RowCount = 1 };
        buttons.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 110));
        buttons.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 110));
        buttons.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        buttons.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 165));
        StyleButton(_previous, "Zurück");
        StyleButton(_next, "Weiter");
        StyleButton(_select, type == ModrinthProjectType.Mod ? "Mod auswählen" : "Pack auswählen");
        _previous.Click += async (_, _) => await SearchAsync(Math.Max(0, _offset - 20), _currentQuery);
        _next.Click += async (_, _) => await SearchAsync(_offset + 20, _currentQuery);
        _select.Click += (_, _) => SelectResult();
        buttons.Controls.Add(_previous, 0, 0);
        buttons.Controls.Add(_next, 1, 0);
        buttons.Controls.Add(_select, 3, 0);
        layout.Controls.Add(buttons, 0, 5);
        Controls.Add(layout);
        UpdateButtons();
        Shown += async (_, _) => await SearchAsync(0, "");
    }

    public ModrinthSearchResult? SelectedMod { get; private set; }

    private async Task SearchAsync(int offset, string query)
    {
        if (_searching)
        {
            return;
        }

        _searching = true;
        CancellationToken closingToken = _closing.Token;
        _iconLoad?.Cancel();
        ClearIcons();
        UpdateButtons();
        _status.Text = "Suche auf Modrinth …";
        try
        {
            var page = _type == ModrinthProjectType.Mod
                ? await _client.SearchModsAsync(query, _profile.MinecraftVersion, _profile.Loader, offset, closingToken)
                : await _client.SearchPacksAsync(query, _profile.MinecraftVersion, _type, offset, closingToken);
            if (closingToken.IsCancellationRequested || IsDisposed || Disposing)
            {
                return;
            }
            _currentQuery = query;
            _offset = offset;
            _total = page.TotalHits;
            _results.Items.Clear();
            _results.Items.AddRange(page.Hits.Cast<object>().ToArray());
            _description.Text = "";
            _status.Text = page.Hits.Count == 0
                ? "Keine passenden Projekte gefunden."
                : $"Ergebnisse {offset + 1}–{offset + page.Hits.Count} von {_total}. Die Version wird vor der Installation geprüft.";
            if (closingToken.IsCancellationRequested || IsDisposed || Disposing)
            {
                return;
            }
            var iconLoad = new CancellationTokenSource();
            _iconLoad = iconLoad;
            _ = LoadIconsAsync(page.Hits, iconLoad);
        }
        catch (OperationCanceledException) when (closingToken.IsCancellationRequested)
        {
        }
        catch (Exception exception) when (exception is HttpRequestException or IOException or
                                           InvalidDataException or System.Text.Json.JsonException or OperationCanceledException)
        {
            if (!IsDisposed && !Disposing)
            {
                _status.Text = "Suche fehlgeschlagen. Bitte erneut versuchen.";
                MessageBox.Show(this, exception.Message, "Modrinth-Suche fehlgeschlagen",
                    MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }
        finally
        {
            _searching = false;
            if (!IsDisposed && !Disposing)
            {
                UpdateButtons();
            }
        }
    }

    private async Task LoadIconsAsync(IReadOnlyList<ModrinthSearchResult> hits, CancellationTokenSource cancellation)
    {
        int failures = 0;
        try
        {
            await Task.WhenAll(hits.Where(hit => !string.IsNullOrWhiteSpace(hit.IconUrl)).Select(async hit =>
            {
                try
                {
                    Bitmap icon = await ModrinthIconLoader.LoadAsync(hit.IconUrl!, cancellation.Token);
                    if (cancellation.IsCancellationRequested || IsDisposed || Disposing ||
                        !ReferenceEquals(_iconLoad, cancellation))
                    {
                        icon.Dispose();
                        return;
                    }

                    if (_icons.TryGetValue(hit.ProjectId, out var previous))
                    {
                        previous.Dispose();
                    }
                    _icons[hit.ProjectId] = icon;
                    _results.Invalidate();
                }
                catch (OperationCanceledException) when (cancellation.IsCancellationRequested)
                {
                }
                catch (Exception exception) when (exception is HttpRequestException or IOException or InvalidDataException or
                                                   FormatException or NotSupportedException or ArgumentException or InvalidOperationException or
                                                   System.Runtime.InteropServices.COMException or OperationCanceledException)
                {
                    Trace.TraceWarning($"Modrinth-Bild konnte nicht geladen werden: {exception.Message}");
                    failures++;
                }
            }));

            if (failures > 0 && !cancellation.IsCancellationRequested && !IsDisposed && !Disposing &&
                ReferenceEquals(_iconLoad, cancellation))
            {
                string imageKind = _type == ModrinthProjectType.Mod ? "Mod-Bild" : "Bild";
                _status.Text = $"{failures} {imageKind}(er) konnten nicht geladen werden. · " + _status.Text;
            }
        }
        finally
        {
            if (ReferenceEquals(_iconLoad, cancellation))
            {
                _iconLoad = null;
            }
            cancellation.Dispose();
        }
    }

    private void DrawResult(object? sender, DrawItemEventArgs e)
    {
        if (e.Index < 0 || e.Index >= _results.Items.Count ||
            _results.Items[e.Index] is not ModrinthSearchResult mod)
        {
            return;
        }

        bool selected = (e.State & DrawItemState.Selected) != 0;
        e.Graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
        var card = Rectangle.Inflate(e.Bounds, -4, -5);
        using var path = CardPanel.CreateRoundedPath(card, 14);
        using var background = new LinearGradientBrush(
            card,
            selected ? Color.FromArgb(57, 34, 91) : Color.FromArgb(24, 22, 34),
            selected ? Color.FromArgb(35, 25, 55) : Color.FromArgb(17, 15, 25),
            28f);
        e.Graphics.FillPath(background, path);
        using var border = new Pen(selected ? Color.FromArgb(139, 53, 255) :
            Color.FromArgb(49, 44, 62), 1);
        e.Graphics.DrawPath(border, path);
        int padding = Math.Max(8, e.Bounds.Height / 10);
        int imageSize = e.Bounds.Height - padding * 2;
        var imageBounds = new Rectangle(card.X + padding, e.Bounds.Y + padding, imageSize, imageSize);
        if (_icons.TryGetValue(mod.ProjectId, out var icon))
        {
            e.Graphics.DrawImage(icon, imageBounds);
        }
        else
        {
            using var placeholder = new LinearGradientBrush(
                imageBounds, Color.FromArgb(139, 53, 255), Color.FromArgb(38, 25, 65), 35f);
            e.Graphics.FillRectangle(placeholder, imageBounds);
            TextRenderer.DrawText(e.Graphics, mod.Title[..1].ToUpperInvariant(), _titleFont, imageBounds,
                Color.FromArgb(214, 180, 255),
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
        }

        int textX = imageBounds.Right + padding;
        int textWidth = Math.Max(0, card.Right - textX - padding);
        int titleHeight = Math.Max(20, e.Bounds.Height / 4);
        var titleBounds = new Rectangle(textX, imageBounds.Top, textWidth, titleHeight);
        var detailsBounds = new Rectangle(textX, titleBounds.Bottom, textWidth, titleHeight);
        var descriptionBounds = new Rectangle(textX, detailsBounds.Bottom, textWidth,
            Math.Max(0, imageBounds.Bottom - detailsBounds.Bottom));
        const TextFormatFlags singleLine = TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix;
        TextRenderer.DrawText(e.Graphics, mod.Title, _titleFont, titleBounds, Color.White, singleLine);
        TextRenderer.DrawText(e.Graphics, $"von {mod.Author}  ·  {mod.Downloads:N0} Downloads",
            _detailFont, detailsBounds, Color.FromArgb(173, 105, 255), singleLine);
        TextRenderer.DrawText(e.Graphics, mod.Description, _detailFont, descriptionBounds,
            Color.FromArgb(190, 186, 205),
            TextFormatFlags.WordBreak | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
        e.DrawFocusRectangle();
    }

    private void ClearIcons()
    {
        foreach (var icon in _icons.Values)
        {
            icon.Dispose();
        }
        _icons.Clear();
        _results.Invalidate();
    }

    protected override void OnDpiChanged(DpiChangedEventArgs e)
    {
        base.OnDpiChanged(e);
        _results.ItemHeight = (int)Math.Round(118 * e.DeviceDpiNew / 96d);
    }

    private void SelectResult()
    {
        if (!_searching && _results.SelectedItem is ModrinthSearchResult result)
        {
            SelectedMod = result;
            DialogResult = DialogResult.OK;
            Close();
        }
    }

    private void UpdateButtons()
    {
        _search.Enabled = !_searching;
        _previous.Enabled = !_searching && _offset > 0;
        _next.Enabled = !_searching && _offset + 20 < _total;
        _select.Enabled = !_searching && _results.SelectedItem is ModrinthSearchResult;
    }

    private static void StyleButton(Button button, string text)
    {
        button.Text = text;
        button.Dock = DockStyle.Fill;
        button.Margin = new Padding(4);
        button.FlatStyle = FlatStyle.Flat;
        button.BackColor = Color.FromArgb(139, 53, 255);
        button.ForeColor = Color.White;
        button.FlatAppearance.BorderColor = Color.FromArgb(158, 80, 255);
        button.FlatAppearance.MouseOverBackColor = Color.FromArgb(158, 80, 255);
        button.Cursor = Cursors.Hand;
    }

    protected override void OnFormClosed(FormClosedEventArgs e)
    {
        _closing.Cancel();
        _iconLoad?.Cancel();
        base.OnFormClosed(e);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing && !IsDisposed)
        {
            _closing.Cancel();
            _iconLoad?.Cancel();
            ClearIcons();
            _titleFont.Dispose();
            _detailFont.Dispose();
            _closing.Dispose();
        }
        base.Dispose(disposing);
    }
}
