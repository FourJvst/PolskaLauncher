namespace MinecraftClient;

internal sealed class UpdateProgressForm : Form
{
    private readonly Label _message = new();
    private readonly ProgressBar _progress = new();
    private readonly Button _closeButton = new();
    private bool _finished;

    public UpdateProgressForm()
    {
        Text = "PolskaLauncher · Update";
        StartPosition = FormStartPosition.CenterParent;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = false;
        ShowInTaskbar = false;
        ControlBox = false;
        ClientSize = new Size(480, 200);
        BackColor = Color.FromArgb(10, 15, 13);
        ForeColor = Color.White;
        Font = new Font("Segoe UI", 10);

        _message.SetBounds(24, 20, 432, 83);
        _message.Text = "Das Update wird vorbereitet. Bitte den Launcher geöffnet lassen.";
        _progress.SetBounds(24, 108, 432, 22);
        _progress.Maximum = 100;
        _closeButton.SetBounds(324, 150, 132, 32);
        _closeButton.Text = "Schließen";
        _closeButton.Enabled = false;
        _closeButton.Click += (_, _) => Close();
        Controls.AddRange([_message, _progress, _closeButton]);
    }

    public void ShowProgress(LauncherUpdateProgress update)
    {
        if (_finished) return;
        int percent = (int)(update.Downloaded * 100 / update.Total);
        _progress.Value = percent;
        _message.Text = percent == 100
            ? $"Version {update.Version.ToString(3)} wird überprüft. Bitte den Launcher geöffnet lassen."
            : $"Version {update.Version.ToString(3)} wird heruntergeladen: {percent}%\n" +
              $"{update.Downloaded / 1000000.0:F1} / {update.Total / 1000000.0:F1} MB\n" +
              "Bitte den Launcher geöffnet lassen.";
    }

    public void ShowCompleted()
    {
        _progress.Value = 100;
        Finish("Update heruntergeladen und überprüft.\nSchließe den Launcher und starte ihn erneut, um es zu installieren.");
    }

    public void ShowFailure(string message) =>
        Finish("Das Update konnte nicht heruntergeladen werden.\n" + message + "\nBeim nächsten Start wird es erneut versucht.");

    private void Finish(string message)
    {
        _finished = true;
        _message.Text = message;
        _closeButton.Enabled = true;
        ControlBox = true;
    }
}
