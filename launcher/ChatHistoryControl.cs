using System.Drawing.Drawing2D;

namespace MinecraftClient;

internal sealed class ChatHistoryControl : Panel
{
    private readonly FlowLayoutPanel _messages = new()
    {
        Dock = DockStyle.Fill,
        FlowDirection = FlowDirection.TopDown,
        WrapContents = false,
        AutoScroll = true,
        BackColor = Color.FromArgb(19, 17, 27),
        Padding = new Padding(12, 10, 12, 10)
    };
    private long _lastMessageId;
    private bool _hasRendered;

    internal ChatHistoryControl()
    {
        BackColor = Color.FromArgb(19, 17, 27);
        BorderStyle = BorderStyle.None;
        Controls.Add(_messages);
        Resize += (_, _) => ResizeRows();
    }

    internal void SetMessages(IEnumerable<BadgeService.ChatMessage> messages, string ownUuid)
    {
        _messages.SuspendLayout();
        _messages.Controls.Clear();
        if (!messages.Any())
        {
            var empty = new Label
            {
                Text = "Noch keine Nachrichten",
                ForeColor = Color.FromArgb(148, 143, 160),
                Font = new Font("Segoe UI Semibold", 10, FontStyle.Bold),
                TextAlign = ContentAlignment.MiddleCenter,
                Dock = DockStyle.Top,
                Height = 72,
                Margin = new Padding(0)
            };
            _messages.Controls.Add(empty);
            _messages.ResumeLayout();
            return;
        }
        foreach (var message in messages)
        {
            bool outgoing = string.Equals(message.Sender, ownUuid, StringComparison.Ordinal);
            bool animate = _hasRendered && message.Id > _lastMessageId;
            var row = CreateRow(message, outgoing, animate);
            _messages.Controls.Add(row);
            _lastMessageId = Math.Max(_lastMessageId, message.Id);
        }
        _hasRendered = true;
        _messages.ResumeLayout();
        ResizeRows();
        ScrollToBottom();
    }

    private ChatMessageRow CreateRow(BadgeService.ChatMessage message, bool outgoing, bool animate)
    {
        var bubble = new ChatBubble(message.Text ?? "", outgoing,
            FormatTime(message.CreatedAt));
        var row = new ChatMessageRow
        {
            Width = Math.Max(120, _messages.ClientSize.Width - 28),
            Height = bubble.Height + 14,
            Margin = new Padding(0),
            BackColor = Color.Transparent
        };
        bubble.Location = outgoing
            ? new Point(row.Width - bubble.Width - 4, 4)
            : new Point(4, 4);
        row.Controls.Add(bubble);
        if (animate) bubble.AnimateIn();
        return row;
    }

    private void ResizeRows()
    {
        int width = Math.Max(120, _messages.ClientSize.Width - 28);
        foreach (Control control in _messages.Controls)
        {
            if (control is not ChatMessageRow row) continue;
            row.Width = width;
            if (row.Controls.Count == 0 || row.Controls[0] is not ChatBubble bubble) continue;
            bubble.Location = bubble.Outgoing
                ? new Point(row.Width - bubble.Width - 4, 4)
                : new Point(4, 4);
        }
    }

    private void ScrollToBottom()
    {
        if (_messages.Controls.Count == 0) return;
        _messages.ScrollControlIntoView(_messages.Controls[^1]);
        _messages.AutoScrollPosition = new Point(0, _messages.VerticalScroll.Maximum);
    }

    private static string FormatTime(string? createdAt)
    {
        if (DateTimeOffset.TryParse(createdAt, out var timestamp))
            return timestamp.ToLocalTime().ToString("HH:mm");
        return "";
    }

    private sealed class ChatMessageRow : Panel
    {
    }

    private sealed class ChatBubble : Panel
    {
        private System.Windows.Forms.Timer? _animation;
        internal bool Outgoing { get; }

        internal ChatBubble(string text, bool outgoing, string time)
        {
            Outgoing = outgoing;
            BackColor = Color.Transparent;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                     ControlStyles.OptimizedDoubleBuffer, true);
            var textLabel = new Label
            {
                Text = text,
                ForeColor = Color.White,
                Font = new Font("Segoe UI", 9),
                AutoSize = true,
                MaximumSize = new Size(360, 0),
                Location = new Point(12, 9)
            };
            Controls.Add(textLabel);
            var timeLabel = new Label
            {
                Text = outgoing && !string.IsNullOrEmpty(time) ? $"{time}  ✓✓" : time,
                ForeColor = outgoing ? Color.FromArgb(218, 194, 255) : Color.FromArgb(150, 146, 160),
                Font = new Font("Segoe UI", 7),
                AutoSize = true,
                Location = new Point(12, textLabel.Bottom + 5)
            };
            Controls.Add(timeLabel);
            Width = Math.Max(70, Math.Min(390, textLabel.Width + 24));
            Height = textLabel.Height + timeLabel.Height + 25;
            timeLabel.Left = Width - timeLabel.Width - 12;
        }

        internal void AnimateIn()
        {
            Point target = Location;
            int direction = Outgoing ? 1 : -1;
            Location = new Point(target.X + direction * 12, target.Y);
            int frame = 0;
            _animation = new System.Windows.Forms.Timer { Interval = 16 };
            _animation.Tick += (_, _) =>
            {
                frame++;
                double progress = Math.Min(1, frame / 8.0);
                double eased = 1 - Math.Pow(1 - progress, 3);
                int offset = (int)Math.Round(direction * 12 * (1 - eased));
                Location = new Point(target.X + offset, target.Y);
                if (progress >= 1)
                {
                    _animation.Stop();
                    _animation.Dispose();
                    _animation = null;
                }
            };
            _animation.Start();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            var bounds = new Rectangle(0, 0, Width - 1, Height - 1);
            using var path = CardPanel.CreateRoundedPath(bounds, 14);
            using var brush = new LinearGradientBrush(
                bounds,
                Outgoing ? Color.FromArgb(139, 53, 255) : Color.FromArgb(35, 33, 45),
                Outgoing ? Color.FromArgb(105, 39, 216) : Color.FromArgb(27, 25, 36),
                35f);
            e.Graphics.FillPath(brush, path);
            using var border = new Pen(
                Outgoing ? Color.FromArgb(165, 90, 255) : Color.FromArgb(55, 52, 68), 1);
            e.Graphics.DrawPath(border, path);
        }
    }
}
