namespace MinecraftClient;

internal sealed class ProfileDialog : Form
{
    private readonly TextBox _nameInput = new();
    private readonly ComboBox _versionInput = new();
    private readonly ComboBox _loaderInput = new();
    private readonly ComboBox _ramInput = new();

    public ProfileDialog(IReadOnlyList<string> versions)
    {
        Text = "ZERO CLIENT · Neues Profil";
        StartPosition = FormStartPosition.CenterParent;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = false;
        ShowInTaskbar = false;
        ClientSize = new Size(480, 430);
        BackColor = Color.FromArgb(5, 5, 10);
        ForeColor = Color.White;
        Font = new Font("Segoe UI", 10);

        var title = new Label
        {
            Text = "PROFIL ERSTELLEN",
            ForeColor = Color.White,
            Font = new Font("Segoe UI Semibold", 20, FontStyle.Bold),
            Dock = DockStyle.Top,
            Height = 76,
            Padding = new Padding(28, 17, 0, 0),
            BackColor = Color.FromArgb(10, 9, 17)
        };

        _nameInput.Text = "Mein Profil";
        _nameInput.MaxLength = 32;
        _nameInput.Dock = DockStyle.Fill;
        _nameInput.BackColor = Color.FromArgb(18, 16, 28);
        _nameInput.ForeColor = Color.White;
        _nameInput.BorderStyle = BorderStyle.FixedSingle;

        _versionInput.DropDownStyle = ComboBoxStyle.DropDownList;
        _versionInput.Items.AddRange(versions.Cast<object>().ToArray());
        _versionInput.SelectedIndex = 0;
        _versionInput.Dock = DockStyle.Fill;
        _versionInput.BackColor = Color.FromArgb(18, 16, 28);
        _versionInput.ForeColor = Color.White;

        _loaderInput.DropDownStyle = ComboBoxStyle.DropDownList;
        _loaderInput.Items.AddRange(Enum.GetValues<ModLoader>().Cast<object>().ToArray());
        _loaderInput.SelectedItem = ModLoader.Vanilla;
        _loaderInput.Dock = DockStyle.Fill;
        _loaderInput.BackColor = Color.FromArgb(18, 16, 28);
        _loaderInput.ForeColor = Color.White;

        _ramInput.DropDownStyle = ComboBoxStyle.DropDownList;
        _ramInput.Items.AddRange(["2 GB", "3 GB", "4 GB", "6 GB", "8 GB", "10 GB", "12 GB", "16 GB"]);
        _ramInput.SelectedItem = "4 GB";
        _ramInput.Dock = DockStyle.Fill;
        _ramInput.BackColor = Color.FromArgb(18, 16, 28);
        _ramInput.ForeColor = Color.White;

        var fields = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 8,
            Padding = new Padding(28, 8, 28, 14)
        };
        fields.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        fields.RowStyles.Add(new RowStyle(SizeType.Absolute, 25));
        fields.RowStyles.Add(new RowStyle(SizeType.Absolute, 38));
        fields.RowStyles.Add(new RowStyle(SizeType.Absolute, 25));
        fields.RowStyles.Add(new RowStyle(SizeType.Absolute, 38));
        fields.RowStyles.Add(new RowStyle(SizeType.Absolute, 25));
        fields.RowStyles.Add(new RowStyle(SizeType.Absolute, 38));
        fields.RowStyles.Add(new RowStyle(SizeType.Absolute, 25));
        fields.RowStyles.Add(new RowStyle(SizeType.Absolute, 38));
        fields.Controls.Add(FieldLabel("Profilname"), 0, 0);
        fields.Controls.Add(_nameInput, 0, 1);
        fields.Controls.Add(FieldLabel("Minecraft-Version"), 0, 2);
        fields.Controls.Add(_versionInput, 0, 3);
        fields.Controls.Add(FieldLabel("Mod-Loader"), 0, 4);
        fields.Controls.Add(_loaderInput, 0, 5);
        fields.Controls.Add(FieldLabel("RAM für diese Instanz"), 0, 6);
        fields.Controls.Add(_ramInput, 0, 7);

        var createButton = new Button
        {
            Text = "PROFIL ERSTELLEN",
            FlatStyle = FlatStyle.Flat,
            BackColor = Color.FromArgb(139, 53, 255),
            ForeColor = Color.White,
            Font = new Font("Segoe UI Semibold", 10, FontStyle.Bold),
            Dock = DockStyle.Fill
        };
        createButton.FlatAppearance.BorderSize = 0;
        createButton.FlatAppearance.MouseOverBackColor = Color.FromArgb(158, 80, 255);
        createButton.Cursor = Cursors.Hand;
        createButton.Click += (_, _) =>
        {
            if (string.IsNullOrWhiteSpace(_nameInput.Text))
            {
                MessageBox.Show(this, "Gib einen Profilnamen ein.", "Profilname fehlt");
                _nameInput.Focus();
                return;
            }

            DialogResult = DialogResult.OK;
            Close();
        };

        var footer = new Panel
        {
            Dock = DockStyle.Bottom,
            Height = 78,
            Padding = new Padding(28, 8, 28, 18)
        };
        footer.Controls.Add(createButton);

        Controls.Add(fields);
        Controls.Add(footer);
        Controls.Add(title);
        AcceptButton = createButton;
    }

    public LauncherProfile CreateProfile()
    {
        if (_versionInput.SelectedItem is not string version ||
            _loaderInput.SelectedItem is not ModLoader loader)
        {
            throw new InvalidOperationException("Profil-Version oder Mod-Loader fehlt.");
        }

        return new LauncherProfile
        {
            Name = _nameInput.Text.Trim(),
            MinecraftVersion = version,
            Loader = loader,
            MaximumRamMb = ParseRamMb(_ramInput.SelectedItem as string)
        };
    }

    private static int ParseRamMb(string? selection) =>
        selection switch
        {
            "2 GB" => 2048,
            "3 GB" => 3072,
            "4 GB" => 4096,
            "6 GB" => 6144,
            "8 GB" => 8192,
            "10 GB" => 10240,
            "12 GB" => 12288,
            "16 GB" => 16384,
            _ => 4096
        };

    private static Label FieldLabel(string text) => new()
    {
        Text = text,
        ForeColor = Color.FromArgb(148, 143, 160),
        Dock = DockStyle.Fill,
        TextAlign = ContentAlignment.MiddleLeft
    };
}
