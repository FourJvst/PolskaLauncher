using System.Diagnostics;
using System.Text;

namespace MinecraftClient;

internal sealed class GameConsoleForm : Form
{
    private const int MaximumCharacters = 200_000;
    private readonly TextBox _output = new();
    private readonly System.Windows.Forms.Timer _updateTimer = new() { Interval = 150 };
    private readonly object _pendingLock = new();
    private readonly StringBuilder _pending = new();
    private bool _acceptOutput = true;

    public GameConsoleForm(string profileName)
    {
        Text = $"Minecraft-Konsole · {profileName}";
        StartPosition = FormStartPosition.CenterParent;
        Size = new Size(900, 560);
        MinimumSize = new Size(540, 320);
        BackColor = Color.FromArgb(14, 16, 22);
        ForeColor = Color.White;
        Font = new Font("Segoe UI", 10);

        var heading = new Label
        {
            Text = "MINECRAFT-KONSOLE  ·  Ausgaben können persönliche Informationen enthalten.",
            Dock = DockStyle.Top,
            Height = 48,
            Padding = new Padding(16, 14, 0, 0),
            ForeColor = Color.FromArgb(156, 165, 180)
        };
        _output.Dock = DockStyle.Fill;
        _output.Multiline = true;
        _output.ReadOnly = true;
        _output.ScrollBars = ScrollBars.Both;
        _output.WordWrap = false;
        _output.BackColor = Color.FromArgb(21, 24, 32);
        _output.ForeColor = Color.FromArgb(225, 228, 235);
        _output.BorderStyle = BorderStyle.None;
        _output.Font = new Font("Consolas", 9);
        _output.ShortcutsEnabled = true;
        Controls.Add(_output);
        Controls.Add(heading);
        _updateTimer.Tick += (_, _) => FlushOutput();
        _updateTimer.Start();
        FormClosed += (_, _) =>
        {
            lock (_pendingLock)
            {
                _acceptOutput = false;
                _pending.Clear();
            }
            _updateTimer.Dispose();
        };
    }

    public Task StartCapture(Process process)
    {
        Append("[PolskaLauncher] Minecraft wurde gestartet." + Environment.NewLine);
        return ObserveAsync(process);
    }

    private async Task ObserveAsync(Process process)
    {
        try
        {
            Task output = ReadStreamAsync(process.StandardOutput, false);
            Task error = ReadStreamAsync(process.StandardError, true);
            await Task.WhenAll(output, error, process.WaitForExitAsync()).ConfigureAwait(false);
            Append($"{Environment.NewLine}[PolskaLauncher] Minecraft wurde beendet (Code {process.ExitCode}).{Environment.NewLine}");
        }
        catch (Exception exception) when (exception is IOException or InvalidOperationException)
        {
            Trace.TraceError($"Minecraft-Konsole: {exception}");
            Append($"{Environment.NewLine}[PolskaLauncher] Konsolenausgabe konnte nicht gelesen werden: {exception.Message}{Environment.NewLine}");
        }
    }

    private async Task ReadStreamAsync(StreamReader reader, bool isError)
    {
        var buffer = new char[4096];
        while (true)
        {
            int count = await reader.ReadAsync(buffer).ConfigureAwait(false);
            if (count == 0)
            {
                return;
            }

            string text = new(buffer, 0, count);
            Append(isError ? $"[stderr] {text}" : text);
        }
    }

    private void Append(string text)
    {
        lock (_pendingLock)
        {
            if (!_acceptOutput)
            {
                return;
            }

            _pending.Append(text);
            if (_pending.Length > MaximumCharacters)
            {
                _pending.Remove(0, _pending.Length - MaximumCharacters);
            }
        }
    }

    private void FlushOutput()
    {
        string text;
        lock (_pendingLock)
        {
            if (_pending.Length == 0)
            {
                return;
            }

            text = _pending.ToString();
            _pending.Clear();
        }

        int excess = _output.TextLength + text.Length - MaximumCharacters;
        if (excess > 0)
        {
            _output.Select(0, excess);
            _output.SelectedText = "";
        }

        _output.AppendText(text);
    }
}
