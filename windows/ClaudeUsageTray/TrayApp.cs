using Microsoft.Win32;
using System.Globalization;

namespace ClaudeUsageTray;

/// <summary>
/// Two tray icons next to the clock: the 5-hour limit and the weekly limit, each as a percentage.
/// Hover shows details with reset times; right-click opens the menu.
/// </summary>
internal sealed class TrayApp : ApplicationContext
{
    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string RunValue = "ClaudeUsageTray";

    private readonly Config _config = Config.Load();
    private readonly UsageClient _client;
    private readonly NotifyIcon _sessionIcon;
    private readonly NotifyIcon _weekIcon;
    private readonly System.Windows.Forms.Timer _timer = new();
    private readonly ToolStripMenuItem _statusItem = new() { Enabled = false };
    private readonly ToolStripMenuItem _autostartItem;
    private Usage? _last;
    private string? _error;
    private bool _busy;

    public TrayApp()
    {
        _client = new UsageClient(_config);

        var menu = new ContextMenuStrip();
        menu.Items.Add(_statusItem);
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add("Aktualisieren", null, async (_, _) => await RefreshAsync());
        menu.Items.Add("Nutzung auf claude.ai öffnen", null, (_, _) => OpenUrl("https://claude.ai/settings/usage"));
        menu.Items.Add("Zugangsschlüssel …", null, (_, _) => EditToken());
        _autostartItem = new ToolStripMenuItem("Mit Windows starten", null, (_, _) => ToggleAutostart())
            { Checked = IsAutostart() };
        menu.Items.Add(_autostartItem);
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add("Beenden", null, (_, _) => ExitThread());

        // Added in reverse order: Windows places the newest icon closest to the clock,
        // so this ends up as  [5h] [Woche]  ← clock.
        _weekIcon = NewIcon(menu);
        _sessionIcon = NewIcon(menu);

        _timer.Interval = Math.Max(1, _config.RefreshMinutes) * 60_000;
        _timer.Tick += async (_, _) => await RefreshAsync();
        _timer.Start();

        SystemEvents.PowerModeChanged += OnPowerModeChanged;
        SystemEvents.DisplaySettingsChanged += (_, _) => Render();

        Render();
        _ = RefreshAsync();
    }

    private NotifyIcon NewIcon(ContextMenuStrip menu)
    {
        var icon = new NotifyIcon { ContextMenuStrip = menu, Visible = true };
        icon.MouseClick += (_, e) => { if (e.Button == MouseButtons.Left) ShowBalloon(); };
        icon.MouseDoubleClick += async (_, e) => { if (e.Button == MouseButtons.Left) await RefreshAsync(); };
        return icon;
    }

    private async void OnPowerModeChanged(object? sender, PowerModeChangedEventArgs e)
    {
        if (e.Mode != PowerModes.Resume) return;
        await Task.Delay(TimeSpan.FromSeconds(10)); // give the network time to come back
        await RefreshAsync();
    }

    private async Task RefreshAsync()
    {
        if (_busy) return;
        _busy = true;
        try
        {
            _last = await _client.FetchAsync();
            _error = null;
        }
        catch (Exception ex)
        {
            _error = ex is HttpRequestException or TaskCanceledException
                ? "Keine Verbindung: " + ex.Message
                : ex.Message;
        }
        finally
        {
            _busy = false;
            Render();
        }
    }

    private void Render()
    {
        SetIcon(_sessionIcon, _last?.Session, "5h");
        SetIcon(_weekIcon, _last?.Week, "Woche");

        _statusItem.Text = _error != null
            ? "Fehler: " + Shorten(_error, 80)
            : _last != null
                ? $"Stand {_last.FetchedAt.LocalDateTime:HH:mm} · Quelle: {_client.TokenSource}"
                : "Wird geladen …";
    }

    private void SetIcon(NotifyIcon ni, UsageWindow? w, string name)
    {
        string text;
        double? bar = null;
        Color color = Color.White;

        if (_last == null)
        {
            text = _error != null ? "!" : "…";
            if (_error != null) color = Color.FromArgb(0xF0, 0x50, 0x50);
        }
        else if (w == null)
        {
            text = "–";
        }
        else
        {
            text = Math.Round(w.Percent).ToString(CultureInfo.InvariantCulture);
            bar = w.Percent;
            color = IconRenderer.ColorFor(w.Percent);
        }

        var old = ni.Icon;
        ni.Icon = IconRenderer.Render(text, bar, color);
        old?.Dispose();

        // Tooltip is limited to 127 characters.
        string tip = $"Claude {name}: " + (w != null ? $"{w.Percent:0} %{ResetText(w)}" : "–");
        if (_error != null) tip += "\n⚠ " + _error;
        else if (_last?.WeekOpus is { } opus && ReferenceEquals(ni, _weekIcon)) tip += $"\nOpus/Woche: {opus.Percent:0} %";
        ni.Text = Shorten(tip, 127);
    }

    private void ShowBalloon()
    {
        string body = _error != null && _last == null
            ? _error
            : string.Join("\n", new[]
              {
                  Line("5 Stunden", _last?.Session),
                  Line("Woche", _last?.Week),
                  _last?.WeekOpus != null ? Line("Woche (Opus)", _last.WeekOpus) : null,
                  _error != null ? "⚠ " + _error : null,
              }.Where(s => s != null));

        _sessionIcon.ShowBalloonTip(5000, "Claude-Nutzung", body, ToolTipIcon.None);

        static string Line(string name, UsageWindow? w) =>
            w == null ? $"{name}: –" : $"{name}: {w.Percent:0} %{ResetText(w)}";
    }

    private static string ResetText(UsageWindow w)
    {
        if (w.ResetsAt is not { } r) return "";
        var local = r.ToLocalTime();
        var left = r - DateTimeOffset.Now;
        string rel = left.TotalMinutes < 1 ? "gleich"
            : left.TotalHours < 1 ? $"in {left.Minutes} min"
            : left.TotalDays < 1 ? $"in {(int)left.TotalHours} h {left.Minutes:00} min"
            : $"{local:ddd HH:mm}";
        return $" · Reset {rel}";
    }

    private void EditToken()
    {
        string? input = Prompt(
            "Leer lassen, um automatisch den Token von Claude Code zu verwenden\n" +
            "(%USERPROFILE%\\.claude\\.credentials.json).\n\n" +
            "Alternativ den claude.ai-Cookie „sessionKey“ (sk-ant-sid…) einfügen:\n" +
            "claude.ai im Browser → F12 → Anwendung → Cookies → sessionKey.",
            _config.Token);
        if (input == null) return;

        _config.Token = input.Trim();
        _config.OrgId = null;
        _config.Save();
        _last = null;
        _error = null;
        Render();
        _ = RefreshAsync();
    }

    private static string? Prompt(string message, string value)
    {
        using var form = new Form
        {
            Text = "Claude Usage – Zugangsschlüssel",
            FormBorderStyle = FormBorderStyle.FixedDialog,
            StartPosition = FormStartPosition.CenterScreen,
            MinimizeBox = false,
            MaximizeBox = false,
            ShowInTaskbar = true,
            TopMost = true,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            Padding = new Padding(12),
        };
        var layout = new TableLayoutPanel { ColumnCount = 1, AutoSize = true, Dock = DockStyle.Fill };
        var label = new Label { Text = message, AutoSize = true, MaximumSize = new Size(520, 0) };
        var box = new TextBox { Text = value, Width = 520, UseSystemPasswordChar = true };
        var show = new CheckBox { Text = "Anzeigen", AutoSize = true };
        show.CheckedChanged += (_, _) => box.UseSystemPasswordChar = !show.Checked;
        var buttons = new FlowLayoutPanel { FlowDirection = FlowDirection.RightToLeft, AutoSize = true, Dock = DockStyle.Fill };
        var ok = new Button { Text = "OK", DialogResult = DialogResult.OK, AutoSize = true };
        var cancel = new Button { Text = "Abbrechen", DialogResult = DialogResult.Cancel, AutoSize = true };
        buttons.Controls.AddRange([cancel, ok]);
        layout.Controls.AddRange([label, box, show, buttons]);
        form.Controls.Add(layout);
        form.AcceptButton = ok;
        form.CancelButton = cancel;
        return form.ShowDialog() == DialogResult.OK ? box.Text : null;
    }

    private static bool IsAutostart()
    {
        using var key = Registry.CurrentUser.OpenSubKey(RunKey);
        return key?.GetValue(RunValue) is string;
    }

    private void ToggleAutostart()
    {
        using var key = Registry.CurrentUser.CreateSubKey(RunKey);
        if (IsAutostart()) key.DeleteValue(RunValue, false);
        else key.SetValue(RunValue, $"\"{Environment.ProcessPath}\"");
        _autostartItem.Checked = IsAutostart();
    }

    private static void OpenUrl(string url)
    {
        try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(url) { UseShellExecute = true }); }
        catch { /* no browser */ }
    }

    private static string Shorten(string s, int max) => s.Length <= max ? s : s[..(max - 1)] + "…";

    protected override void ExitThreadCore()
    {
        _timer.Stop();
        SystemEvents.PowerModeChanged -= OnPowerModeChanged;
        _sessionIcon.Visible = false;
        _weekIcon.Visible = false;
        _sessionIcon.Dispose();
        _weekIcon.Dispose();
        base.ExitThreadCore();
    }
}
