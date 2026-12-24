using System.Text.Json;
using Inbox2Project.Models;

namespace Inbox2Project.OutlookBridge;

internal sealed class ContextPickerForm : Form
{
    private sealed record Entry(string Label, string Path, bool IsFolder = false)
    {
        public override string ToString() => Label;
    }

    private readonly ListBox choices = new() { Dock = DockStyle.Fill, IntegralHeight = false, HorizontalScrollbar = true };
    private readonly TextBox path = new() { Dock = DockStyle.Fill, PlaceholderText = "Paste a file or folder path" };
    private readonly Label status = new() { Dock = DockStyle.Fill, AutoEllipsis = true, UseMnemonic = false };
    private readonly Button accept = new() { Text = "Use file", AutoSize = true, Enabled = false };
    private readonly Button up = new() { Text = "Up", AutoSize = true, Enabled = false };
    private string? folder;
    private int generation;
    public string? SelectedPath { get; private set; }

    public ContextPickerForm(string? current, string? destination)
    {
        Text = "Choose project context";
        StartPosition = FormStartPosition.CenterParent;
        Font = new Font("Segoe UI", 10);
        ClientSize = new Size(650, 420);
        MinimumSize = new Size(510, 340);
        var projects = new Button { Text = "Saved projects", AutoSize = true };
        var go = new Button { Text = "Open path", AutoSize = true };
        var cancel = new Button { Text = "Cancel", AutoSize = true, DialogResult = DialogResult.Cancel };
        var panel = new TableLayoutPanel { Dock = DockStyle.Fill, Padding = new Padding(12), ColumnCount = 2, RowCount = 5 };
        panel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        panel.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        panel.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        panel.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        panel.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        panel.RowStyles.Add(new RowStyle(SizeType.Absolute, 46));
        panel.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        var navigation = new FlowLayoutPanel { AutoSize = true, Dock = DockStyle.Fill };
        navigation.Controls.AddRange([projects, up]);
        var buttons = new FlowLayoutPanel { AutoSize = true, Dock = DockStyle.Fill, FlowDirection = FlowDirection.RightToLeft };
        buttons.Controls.AddRange([cancel, accept]);
        panel.Controls.Add(navigation, 0, 0);
        panel.Controls.Add(path, 0, 1);
        panel.Controls.Add(go, 1, 1);
        panel.Controls.Add(choices, 0, 2);
        panel.Controls.Add(status, 0, 3);
        panel.Controls.Add(buttons, 0, 4);
        foreach (var control in new Control[] { navigation, choices, status, buttons }) panel.SetColumnSpan(control, 2);
        Controls.Add(panel);
        CancelButton = cancel;
        AcceptButton = accept;
        Shown += async (_, _) => await LoadProjectsAsync(current, destination);
        projects.Click += async (_, _) => await LoadProjectsAsync(current, destination);
        up.Click += async (_, _) => await OpenAsync(Path.GetDirectoryName(folder!)!);
        go.Click += async (_, _) => await OpenAsync(path.Text);
        path.KeyDown += async (_, e) =>
        {
            if (e.KeyCode != Keys.Enter) return;
            e.SuppressKeyPress = true;
            await OpenAsync(path.Text);
        };
        path.TextChanged += (_, _) =>
        {
            if (path.Focused)
            {
                generation++;
                accept.Enabled = path.TextLength > 0;
                accept.Text = "Open path";
            }
        };
        choices.SelectedIndexChanged += (_, _) =>
        {
            if (choices.SelectedItem is not Entry entry) return;
            path.Text = entry.Path;
            status.Text = entry.Path;
            accept.Enabled = true;
            accept.Text = entry.IsFolder ? "Open folder" : "Use file";
        };
        choices.DoubleClick += (_, _) => accept.PerformClick();
        accept.Click += async (_, _) => await OpenAsync(path.Text);
        FormClosed += (_, _) => generation++;
    }

    private static bool Supported(string file) =>
        Path.GetExtension(file).ToLowerInvariant() is ".yaml" or ".yml" or ".md" or ".txt" or ".json";

    private async Task LoadProjectsAsync(string? current, string? destination)
    {
        var version = ++generation;
        choices.Items.Clear();
        folder = null;
        up.Enabled = accept.Enabled = false;
        path.Text = current ?? destination ?? "";
        status.Text = "Finding project context files…";
        if (current != null) choices.Items.Add(new Entry("Current  ·  " + Path.GetFileName(current), current));
        try
        {
            var saved = await Task.Run(() =>
            {
                var file = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                    "Inbox2Project", "settings.json");
                return JsonSerializer.Deserialize<SettingsModel>(File.ReadAllText(file))?.SavedProjects ?? [];
            }).WaitAsync(TimeSpan.FromSeconds(5));
            if (version != generation) return;
            if (destination != null && !saved.Any(p => string.Equals(p.ProjectPath, destination, StringComparison.OrdinalIgnoreCase)))
                saved.Insert(0, new SavedProjectDefinition { Name = "Selected project", ProjectPath = destination });
            var pending = saved.Select(async project =>
            {
                string? found = null;
                try
                {
                    found = await Task.Run(() => EmailAssistant.FindContext(project.ProjectPath))
                        .WaitAsync(TimeSpan.FromSeconds(5));
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or TimeoutException or ArgumentException) { }
                if (version != generation) return;
                choices.Items.Add(found == null
                    ? new Entry(project.Name + "  ·  Browse folder", project.ProjectPath, true)
                    : new Entry(project.Name + "  ·  " + Path.GetFileName(found), found));
            });
            await Task.WhenAll(pending);
            if (version == generation && choices.SelectedIndex < 0)
                status.Text = "Choose a project or paste a file or folder path above.";
        }
        catch (Exception ex)
        {
            if (version == generation) status.Text = "Could not load projects. Paste a file path instead. " + ex.Message;
        }
    }

    private async Task OpenAsync(string value)
    {
        var version = ++generation;
        var location = value.Trim().Trim('"');
        status.Text = "Checking path…";
        try
        {
            if (!Path.IsPathFullyQualified(location)) throw new IOException("Enter a full file or folder path.");
            location = Path.GetFullPath(location);
            var entries = await Task.Run(() =>
            {
                if (File.Exists(location))
                {
                    if (!Supported(location)) throw new IOException("Choose a YAML, Markdown, text or JSON file.");
                    return null;
                }
                return new DirectoryInfo(location).EnumerateFileSystemInfos()
                    .Where(item => item is DirectoryInfo || Supported(item.Name))
                    .OrderByDescending(item => item is DirectoryInfo)
                    .ThenBy(item => item.Name, StringComparer.CurrentCultureIgnoreCase)
                    .Select(item => new Entry((item is DirectoryInfo ? "[Folder]  " : "") + item.Name,
                        item.FullName, item is DirectoryInfo)).ToArray();
            }).WaitAsync(TimeSpan.FromSeconds(6));
            if (version != generation) return;
            if (entries == null)
            {
                SelectedPath = location;
                DialogResult = DialogResult.OK;
                return;
            }
            folder = Path.TrimEndingDirectorySeparator(location);
            path.Text = folder;
            up.Enabled = Path.GetDirectoryName(folder) != null;
            choices.Items.Clear();
            choices.Items.AddRange(entries);
            accept.Enabled = false;
            status.Text = "Choose a YAML, Markdown, text or JSON file.";
        }
        catch (Exception ex)
        {
            if (version == generation) status.Text = ex is TimeoutException
                ? "This location is taking too long. Try another path or saved project." : ex.Message;
        }
    }
}
